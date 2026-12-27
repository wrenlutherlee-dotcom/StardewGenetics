using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;

namespace StardewGenetics.Base;

/// <summary>一条稳定科研成果事实；Commission/GeneEngineering 等未来来源可携带经配置校验的经验基数。</summary>
internal sealed record ResearchFact(ResearchKind Kind,string FactKey,int? BaseExperienceOverride=null);

/// <summary>一次可信成功事件产生的实践经验授予：按实际成功成果数量计数，事件键用于近期幂等。</summary>
internal sealed record PracticeGrant(PracticeKind Kind,int Count,string EventKey);

/// <summary>进度引擎输入：已解析归属、游戏日、事件日、科研事实与实践授予；不包含任何客户端自报经验。</summary>
internal sealed record ProgressionEventInput(
    string OwnerPlayerId,
    int EventDay,
    int CurrentDay,
    IReadOnlyList<ResearchFact> Facts,
    PracticeGrant? Practice);

/// <summary>进度计划结果；只有 Prepared 携带候选状态，其余状态均表示未修改任何科研进度且不得调用经验接口。</summary>
internal enum ProgressionPlanStatus
{
    NoChange=0,
    Prepared=1,
    Invalid=2,
    LimitReached=3,
    Unavailable=4
}

/// <summary>结算计划：注册候选状态与经验调用量分离，调用方必须先原子登记候选状态再执行唯一一次接口调用。</summary>
internal sealed class ProgressionPlan
{
    internal ProgressionPlanStatus Status {get;init;}=ProgressionPlanStatus.NoChange;
    internal string Error {get;init;}="";
    internal CodexSaveState? CandidateState {get;init;}
    internal IReadOnlyList<ResearchAwardRecord> NewAwards {get;init;}=Array.Empty<ResearchAwardRecord>();
    internal IReadOnlyList<string> AwardIdsToGrant {get;init;}=Array.Empty<string>();
    internal int ResearchExperience {get;init;}
    internal int PracticeExperience {get;init;}
    internal int TotalExperience {get;init;}
    internal bool ShouldCallSkill {get;init;}
    internal bool PracticeRecordAdded {get;init;}
    internal bool IsBackfill {get;init;}
    internal int BackfilledAwardCount {get;init;}
    internal int DeferredUnsettledCount {get;init;}
    internal int UnresolvableUnsettledCount {get;init;}

    internal static ProgressionPlan NoChange(string error="")=>new(){Status=ProgressionPlanStatus.NoChange,Error=error};
    internal static ProgressionPlan Fail(ProgressionPlanStatus status,string error)=>new(){Status=status,Error=error};
}

/// <summary>
/// B5.3 纯进度引擎：负责科研永久成果去重、实践经验累计/递减、归属与配置校验，
/// 并生成待登记候选状态；不直接访问 SpaceCore、游戏文件或任何远端写入入口。
/// </summary>
internal static class ProgressionEngine
{
    internal const int MaximumExperiencePerSettlement=1_000_000;
    internal const int MaximumFactsPerEvent=64;
    internal const int MaximumPracticeOutcomesPerEvent=1000;

    internal static ProgressionPlan Plan(CodexSaveState? state,ProgressionConfig? config,
        GeneticsProfessionEffectConfig? professionEffects,bool settlementEnabled,bool gatewayAvailable,
        ProgressionEventInput? input,bool hasResearcher)
    {
        if(state==null||config==null||!config.Valid()||input==null||
            !ContributionIdentity.ValidToken(input.OwnerPlayerId)||input.EventDay<0||input.CurrentDay<0)
            return ProgressionPlan.Fail(ProgressionPlanStatus.Invalid,"invalid_input");
        if(professionEffects==null||!professionEffects.Valid())
            return ProgressionPlan.Fail(ProgressionPlanStatus.Invalid,"invalid_profession_effects");
        if(input.Facts==null||input.Facts.Count>MaximumFactsPerEvent)
            return ProgressionPlan.Fail(ProgressionPlanStatus.Invalid,"invalid_facts");
        if(settlementEnabled&&!gatewayAvailable)
            return ProgressionPlan.Fail(ProgressionPlanStatus.Unavailable,"skill_gateway_unavailable");
        CodexSaveState candidate;
        try
        {
            candidate=CodexSaveStateCodec.Normalize(state);
        }
        catch(InvalidOperationException)
        {
            return ProgressionPlan.Fail(ProgressionPlanStatus.Invalid,"invalid_state");
        }

        var newAwards=new List<ResearchAwardRecord>();
        var grantIds=new List<string>();
        var existingAwardIds=new HashSet<string>(candidate.ResearchAwards.Select(item=>item.AwardId),
            StringComparer.Ordinal);
        // 永久科研成果按稳定领域事实全农场去重：首次成果归实际发现者，新玩家加入不能重置或重复领取同一成果。
        var existingFactKeys=new HashSet<string>(candidate.ResearchAwards.Select(ResearchFactToken),
            StringComparer.Ordinal);
        int researchXp=0;
        try
        {
            foreach(var fact in input.Facts)
            {
                if(fact==null||!Enum.IsDefined(typeof(ResearchKind),fact.Kind)||
                    !ContributionIdentity.ValidToken(fact.FactKey))
                    return ProgressionPlan.Fail(ProgressionPlanStatus.Invalid,"invalid_research_fact");
                if(!TryResolveResearchBase(config.Research,fact,out int baseXp))
                    return ProgressionPlan.Fail(ProgressionPlanStatus.Invalid,"invalid_research_reward");
                if(!existingFactKeys.Add(ResearchFactToken(fact)))continue;
                string awardId=ResearchIdentity.CreateAwardId(input.OwnerPlayerId,fact.Kind,fact.FactKey);
                if(!existingAwardIds.Add(awardId))continue;
                if(candidate.ResearchAwards.Count+newAwards.Count>=CodexSaveStateCodec.MaximumResearchAwards)
                    return ProgressionPlan.Fail(ProgressionPlanStatus.LimitReached,"research_award_limit");
                int adjusted=GeneticsProfessionEffects.ResolveResearchExperience(baseXp,professionEffects,hasResearcher);
                var award=new ResearchAwardRecord
                {
                    AwardId=awardId,
                    PlayerId=input.OwnerPlayerId,
                    Kind=fact.Kind,
                    FactKey=fact.FactKey,
                    GameDay=input.CurrentDay,
                    RewardState=settlementEnabled&&adjusted>0
                        ?ResearchRewardState.Attempted
                        :ResearchRewardState.Unsettled
                };
                newAwards.Add(award);
                researchXp=checked(researchXp+adjusted);
                if(settlementEnabled&&adjusted>0)grantIds.Add(awardId);
            }

            int practiceXp=0;
            bool practiceRecordAdded=false;
            string? practiceLimit=null;
            var practice=input.Practice;
            if(practice!=null&&practice.Count>0)
            {
                if(!Enum.IsDefined(typeof(PracticeKind),practice.Kind)||
                    !ContributionIdentity.ValidToken(practice.EventKey)||
                    practice.Count<0||practice.Count>MaximumPracticeOutcomesPerEvent)
                    return ProgressionPlan.Fail(ProgressionPlanStatus.Invalid,"invalid_practice_grant");
                int perOutcome=ResolvePracticeBase(config.Practice,practice.Kind);
                int baseIncrement=checked(perOutcome*practice.Count);
                if(settlementEnabled&&baseIncrement>0)
                {
                    candidate.PracticeStates.RemoveAll(item=>item.GameDay<input.CurrentDay);
                    candidate.RecentPracticeEvents.RemoveAll(item=>item.GameDay<input.CurrentDay);
                    string eventId=ResearchIdentity.CreatePracticeEventId(input.OwnerPlayerId,practice.EventKey,
                        practice.Kind);
                    bool duplicate=candidate.RecentPracticeEvents.Any(item=>
                        string.Equals(item.EventId,eventId,StringComparison.Ordinal));
                    if(!duplicate&&input.EventDay==input.CurrentDay&&input.EventDay>=0)
                    {
                        var practiceState=candidate.PracticeStates.FirstOrDefault(item=>
                            string.Equals(item.PlayerId,input.OwnerPlayerId,StringComparison.Ordinal)&&
                            item.GameDay==input.CurrentDay);
                        if(practiceState==null&&
                            candidate.PracticeStates.Count>=CodexSaveStateCodec.MaximumPracticeStates)
                        {
                            practiceLimit="practice_state_limit";
                        }
                        else if(candidate.RecentPracticeEvents.Count>=CodexSaveStateCodec.MaximumRecentPracticeEvents)
                        {
                            practiceLimit="practice_event_limit";
                        }
                        else
                        {
                            int baseBefore=practiceState?.BaseAccumulated??0;
                            int pendingBefore=practiceState?.PendingUnits??0;
                            if(!PracticeAccumulator.TryAccrue(baseBefore,pendingBefore,baseIncrement,config.Practice,
                                out int newBase,out int newPending,out int awarded,out string accrualError))
                                return ProgressionPlan.Fail(ProgressionPlanStatus.Invalid,accrualError);
                            if(practiceState==null)
                            {
                                if(newBase>0)
                                {
                                    candidate.PracticeStates.Add(new PracticeStateRecord
                                    {
                                        PlayerId=input.OwnerPlayerId,
                                        GameDay=input.CurrentDay,
                                        BaseAccumulated=newBase,
                                        PendingUnits=newPending
                                    });
                                    practiceRecordAdded=true;
                                }
                            }
                            else if(practiceState.BaseAccumulated!=newBase||practiceState.PendingUnits!=newPending)
                            {
                                practiceState.BaseAccumulated=newBase;
                                practiceState.PendingUnits=newPending;
                                practiceRecordAdded=true;
                            }
                            candidate.RecentPracticeEvents.Add(new RecentPracticeEventRecord
                            {
                                EventId=eventId,
                                PlayerId=input.OwnerPlayerId,
                                GameDay=input.CurrentDay
                            });
                            practiceXp=checked(practiceXp+awarded);
                        }
                    }
                }
            }
            if(practiceLimit!=null&&newAwards.Count==0)
                return ProgressionPlan.Fail(ProgressionPlanStatus.LimitReached,practiceLimit);

            int totalXp=checked(researchXp+practiceXp);
            if(totalXp>MaximumExperiencePerSettlement)
                return ProgressionPlan.Fail(ProgressionPlanStatus.LimitReached,"experience_limit");
            bool changed=newAwards.Count>0||practiceRecordAdded;
            if(!changed)return ProgressionPlan.NoChange(practiceLimit??string.Empty);
            candidate.ResearchAwards.AddRange(newAwards);
            candidate.ResearchAwards.Sort((left,right)=>string.CompareOrdinal(left.AwardId,right.AwardId));
            candidate.PracticeStates.Sort((left,right)=>{
                int byPlayer=string.CompareOrdinal(left.PlayerId,right.PlayerId);
                return byPlayer!=0?byPlayer:left.GameDay.CompareTo(right.GameDay);
            });
            candidate.RecentPracticeEvents.Sort((left,right)=>string.CompareOrdinal(left.EventId,right.EventId));
            candidate=CodexSaveStateCodec.Normalize(candidate);
            return new ProgressionPlan
            {
                Status=ProgressionPlanStatus.Prepared,
                Error=practiceLimit??string.Empty,
                CandidateState=candidate,
                NewAwards=newAwards.AsReadOnly(),
                AwardIdsToGrant=grantIds.AsReadOnly(),
                ResearchExperience=researchXp,
                PracticeExperience=practiceXp,
                TotalExperience=totalXp,
                ShouldCallSkill=settlementEnabled&&totalXp>0,
                PracticeRecordAdded=practiceRecordAdded
            };
        }
        catch(OverflowException)
        {
            return ProgressionPlan.Fail(ProgressionPlanStatus.LimitReached,"overflow");
        }
    }

    /// <summary>
    /// 为旧版本已登记但未结算的科研事实准备安全补发：只读取现有 ResearchAwards，
    /// 仅处理当前本地玩家、可确定基础值且尚未尝试的记录；不重新生成事实、不追溯实践记录。
    /// 候选状态先把选中记录标为 Attempted，调用方必须先持久化候选状态再调用一次 SpaceCore。
    /// </summary>
    internal static ProgressionPlan PlanResearchBackfill(CodexSaveState? state,ProgressionConfig? config,
        GeneticsProfessionEffectConfig? professionEffects,bool settlementEnabled,bool gatewayAvailable,
        string? ownerPlayerId,bool hasResearcher)
    {
        if(state==null||config==null||!config.Valid()||professionEffects==null||!professionEffects.Valid()||
            !ContributionIdentity.ValidToken(ownerPlayerId))
            return ProgressionPlan.Fail(ProgressionPlanStatus.Invalid,"invalid_input");
        if(!settlementEnabled)return ProgressionPlan.NoChange("settlement_disabled");
        if(!gatewayAvailable)return ProgressionPlan.Fail(ProgressionPlanStatus.Unavailable,"skill_gateway_unavailable");
        CodexSaveState candidate;
        try{candidate=CodexSaveStateCodec.Normalize(state);}
        catch(InvalidOperationException){return ProgressionPlan.Fail(ProgressionPlanStatus.Invalid,"invalid_state");}
        var grantIds=new List<string>();
        int deferred=0,unresolvable=0,xp=0;
        foreach(var award in candidate.ResearchAwards)
        {
            if(award==null||award.RewardState!=ResearchRewardState.Unsettled)continue;
            if(!string.Equals(award.PlayerId,ownerPlayerId,StringComparison.Ordinal))
            {
                deferred++;
                continue;
            }
            var fact=new ResearchFact(award.Kind,award.FactKey);
            if(!TryResolveResearchBase(config.Research,fact,out int baseXp)||baseXp<=0)
            {
                unresolvable++;
                continue;
            }
            int adjusted=GeneticsProfessionEffects.ResolveResearchExperience(baseXp,professionEffects,hasResearcher);
            if(adjusted<=0)
            {
                unresolvable++;
                continue;
            }
            if(grantIds.Count>0&&(long)xp+adjusted>MaximumExperiencePerSettlement)break;
            award.RewardState=ResearchRewardState.Attempted;
            grantIds.Add(award.AwardId);
            xp=checked(xp+adjusted);
        }
        if(grantIds.Count==0)
            return new ProgressionPlan
            {
                Status=ProgressionPlanStatus.NoChange,
                DeferredUnsettledCount=deferred,
                UnresolvableUnsettledCount=unresolvable
            };
        candidate=CodexSaveStateCodec.Normalize(candidate);
        return new ProgressionPlan
        {
            Status=ProgressionPlanStatus.Prepared,
            CandidateState=candidate,
            AwardIdsToGrant=grantIds.AsReadOnly(),
            ResearchExperience=xp,
            TotalExperience=xp,
            ShouldCallSkill=true,
            IsBackfill=true,
            BackfilledAwardCount=grantIds.Count,
            DeferredUnsettledCount=deferred,
            UnresolvableUnsettledCount=unresolvable
        };
    }

    private static string ResearchFactToken(ResearchAwardRecord award)=>
        ((int)award.Kind).ToString(System.Globalization.CultureInfo.InvariantCulture)+"|"+award.FactKey;

    private static string ResearchFactToken(ResearchFact fact)=>
        ((int)fact.Kind).ToString(System.Globalization.CultureInfo.InvariantCulture)+"|"+fact.FactKey;

    internal static bool TryResolveResearchBase(ResearchExperienceConfig? research,ResearchFact fact,out int baseXp)
    {
        baseXp=0;
        if(research==null||fact==null||!research.Valid())return false;
        switch(fact.Kind)
        {
            case ResearchKind.Species:
                if(fact.BaseExperienceOverride.HasValue)return false;
                baseXp=research.Species;return true;
            case ResearchKind.Allele:
                if(fact.BaseExperienceOverride.HasValue)return false;
                baseXp=research.Allele;return true;
            case ResearchKind.Trait:
                if(fact.BaseExperienceOverride.HasValue)return false;
                baseXp=research.Trait;return true;
            case ResearchKind.Structure:
                if(fact.BaseExperienceOverride.HasValue)return false;
                baseXp=research.Structure;return true;
            case ResearchKind.RareMutation:
                if(fact.BaseExperienceOverride.HasValue)return false;
                baseXp=research.RareMutation;return true;
            case ResearchKind.CrossSpeciesHybrid:
                if(fact.BaseExperienceOverride.HasValue)return false;
                baseXp=research.CrossSpeciesHybrid;return true;
            case ResearchKind.StableVariety:
                if(fact.BaseExperienceOverride.HasValue)return false;
                baseXp=research.StableVariety;return true;
            case ResearchKind.Commission:
                if(!fact.BaseExperienceOverride.HasValue||fact.BaseExperienceOverride.Value<research.CommissionMinimum||
                    fact.BaseExperienceOverride.Value>research.CommissionMaximum)return false;
                baseXp=fact.BaseExperienceOverride.Value;return true;
            case ResearchKind.GeneEngineering:
                if(!fact.BaseExperienceOverride.HasValue||
                    fact.BaseExperienceOverride.Value<research.GeneEngineeringMinimum||
                    fact.BaseExperienceOverride.Value>research.GeneEngineeringMaximum)return false;
                baseXp=fact.BaseExperienceOverride.Value;return true;
            default:
                return false;
        }
    }

    internal static int ResolvePracticeBase(PracticeExperienceConfig? practice,PracticeKind kind)
    {
        if(practice==null||!practice.Valid())return 0;
        return kind switch
        {
            PracticeKind.Sexual=>practice.Sexual,
            PracticeKind.Asexual=>practice.Asexual,
            PracticeKind.Nursery=>practice.Nursery,
            _=>0
        };
    }

    /// <summary>描述科研类别稳定键，仅用于本地化与内部反馈；不包含任何实例 ID。</summary>
    internal static string KindKey(ResearchKind kind)=>kind switch
    {
        ResearchKind.Species=>"species",
        ResearchKind.Allele=>"allele",
        ResearchKind.Trait=>"trait",
        ResearchKind.Structure=>"structure",
        ResearchKind.RareMutation=>"rare_mutation",
        ResearchKind.CrossSpeciesHybrid=>"cross_species_hybrid",
        ResearchKind.StableVariety=>"stable_variety",
        ResearchKind.Commission=>"commission",
        ResearchKind.GeneEngineering=>"gene_engineering",
        _=>"unknown"
    };

    internal static bool IsMajorBreakthrough(ResearchKind kind)=>
        kind is ResearchKind.RareMutation or ResearchKind.CrossSpeciesHybrid or ResearchKind.StableVariety;
}

/// <summary>一次进度结算的执行结果；Registered 表示不可重复领取候选已登记，Called 表示至多一次接口调用已发起。</summary>
internal sealed record ProgressionExecutionResult(
    CodexMutationResult Registration,
    bool Registered,
    bool Called,
    ExperienceApplyResult? CallResult,
    bool MarkedGranted,
    string Error);

/// <summary>
/// 结算执行协调器（非通用事务引擎）：先原子登记候选状态，只有登记成功才发起唯一一次 SpaceCore 调用；
/// 不重试、不自动补发、不比较经验总值、不修改 SpaceCore 存档。运行期与自动化测试复用同一执行顺序。
/// </summary>
internal static class ProgressionSettlementCoordinator
{
    internal static ProgressionExecutionResult Execute(CodexSession? session,ProgressionPlan? plan,
        ISkillExperienceGateway? gateway,Func<bool>? persistBeforeSkill=null)
    {
        if(session==null||plan==null||plan.Status!=ProgressionPlanStatus.Prepared||plan.CandidateState==null)
            return new(CodexMutationResult.Invalid,false,false,null,false,"not_prepared");
        var registration=session.TryApplyProgression(plan.CandidateState);
        if(registration!=CodexMutationResult.Applied)
            return new(registration,false,false,null,false,"registration_failed");
        bool called=false;
        ExperienceApplyResult? callResult=null;
        bool marked=false;
        if(plan.ShouldCallSkill)
        {
            if(gateway==null)
                return new(CodexMutationResult.Applied,true,false,ExperienceApplyResult.Unavailable,false,
                    "gateway_missing_after_registration");
            if(persistBeforeSkill!=null)
            {
                bool persisted=false;
                try{persisted=persistBeforeSkill();}
                catch(Exception){persisted=false;}
                if(!persisted)
                    return new(CodexMutationResult.Applied,true,false,null,false,
                        "pre_settlement_persistence_failed");
            }
            called=true;
            try{callResult=gateway.TryAddExperienceOnce(plan.TotalExperience);}
            catch(Exception){callResult=ExperienceApplyResult.Uncertain;}
            if(callResult==ExperienceApplyResult.Applied)
                marked=session.MarkResearchSettlementOutcome(plan.AwardIdsToGrant,true);
        }
        return new(CodexMutationResult.Applied,true,called,callResult,marked,string.Empty);
    }
}

/// <summary>
/// 已提交事件到进度输入的适配器：解析宿主载荷中的玩家容器归属、科研结构/实际突变事实及实践成果计数。
/// 只读取已提交事件载荷；缺失归属、冲突归属或载荷不完整时不推断、不默认给主机。
/// </summary>
internal static class ProgressionEventReader
{
    internal static string CreateEventKey(string? transactionId,int index,string propertyType,string? subjectId)
    {
        string raw=string.Join("|",new[]
        {
            transactionId??string.Empty,
            index.ToString(CultureInfo.InvariantCulture),
            propertyType??string.Empty,
            subjectId??string.Empty
        });
        byte[] hash=SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return "host-"+Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// 解析事件归属：载荷存在明确 player:&lt;id&gt; 容器时要求唯一且与当前主机玩家候选一致；
    /// 无明确容器时仅接受调用方在提交上下文中取得的可信候选；缺失或冲突一律返回 null。
    /// </summary>
    internal static string? ResolveOwner(string? candidateOwnerId,string? payload)
    {
        if(!ContributionIdentity.ValidToken(candidateOwnerId))return null;
        var explicitPlayers=ReadExplicitPlayerIds(payload);
        if(explicitPlayers.Count==0)return candidateOwnerId;
        if(explicitPlayers.Count!=1)return null;
        string explicitOwner=explicitPlayers.First();
        return string.Equals(explicitOwner,candidateOwnerId,StringComparison.Ordinal)?explicitOwner:null;
    }

    internal static ProgressionEventInput? Read(
        string? eventType,string? subjectId,string? payload,string? transactionId,int eventIndex,
        string? candidateOwnerId,int eventDay,int currentDay,KnowledgeEventResult knowledge,
        Func<string?,TrackedMaterial?> findMaterial,GeneticsCatalog? catalog,IGeneticsQuery? query,
        Func<string,IReadOnlyList<string>?>? batchOutputs)
    {
        if(string.IsNullOrWhiteSpace(eventType)||string.IsNullOrWhiteSpace(subjectId)||
            string.IsNullOrWhiteSpace(payload)||payload.Length>CodexKnowledgeEvents.MaximumPayloadLength||
            findMaterial==null||catalog==null||!catalog.RulesFrozen||query==null||currentDay<0||eventDay<0)
            return null;
        string? owner=ResolveOwner(candidateOwnerId,payload);
        if(owner==null)return null;
        string eventKey=CreateEventKey(transactionId,eventIndex,eventType,subjectId);
        var facts=new List<ResearchFact>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        void AddFact(ResearchFact? fact)
        {
            if(fact==null)return;
            string key=((int)fact.Kind).ToString(CultureInfo.InvariantCulture)+"|"+fact.FactKey;
            if(seen.Add(key))facts.Add(fact);
        }
        if(knowledge?.ResearchFacts!=null)
        {
            foreach(var fact in knowledge.ResearchFacts)AddFact(fact);
        }
        PracticeGrant? practice=null;
        switch(eventType)
        {
            case GeneticEventTypes.Maturity:
            {
                var plant=findMaterial(subjectId);
                var mutations=ReadMutations(payload);
                if(plant!=null&&mutations.Count>0)
                {
                    var speciesIdentity=SpeciesIdentityOf(plant);
                    if(speciesIdentity!=null)
                    {
                        bool matched=false;
                        foreach(var mutation in mutations)
                        {
                            if(mutation.TriggerId.Length==0||mutation.RuleId.Length==0||mutation.LocusId.Length==0||
                                mutation.From.Length==0||mutation.To.Length==0)continue;
                            if(!MatchesRegisteredMutation(catalog,plant.Record.Material.Identity,mutation))continue;
                            matched=true;
                            AddFact(new ResearchFact(ResearchKind.RareMutation,ContributionIdentity.MutationReference(
                                speciesIdentity.Value.SpeciesId,speciesIdentity.Value.SchemaId,
                                speciesIdentity.Value.SchemaVersion,mutation.TriggerId,mutation.RuleId,
                                mutation.LocusId,mutation.From,mutation.To)));
                        }
                        if(matched)AddFact(TryStructureFact(plant,catalog,query));
                    }
                }
                break;
            }
            case CodexKnowledgeEvents.BreedingStartEventType:
            {
                var outputIds=batchOutputs?.Invoke(subjectId);
                if(outputIds!=null&&outputIds.Count>0&&outputIds.Count<=100)
                {
                    var distinct=outputIds.Where(id=>!string.IsNullOrWhiteSpace(id))
                        .Distinct(StringComparer.Ordinal).ToArray();
                    foreach(var outputId in distinct)
                        AddFact(TryStructureFact(findMaterial(outputId),catalog,query));
                    if(distinct.Length>0)
                        practice=new PracticeGrant(PracticeKind.Sexual,distinct.Length,eventKey);
                }
                break;
            }
            case GeneticEventTypes.Harvest:
            {
                if(CodexKnowledgeEvents.TryParseHarvestPayload(subjectId,payload,out _,out var sexualOffspringId)&&
                    !string.IsNullOrWhiteSpace(sexualOffspringId))
                {
                    AddFact(TryStructureFact(findMaterial(sexualOffspringId),catalog,query));
                    practice=new PracticeGrant(PracticeKind.Sexual,1,eventKey);
                }
                break;
            }
            case GeneticEventTypes.ClonalPropagated:
            {
                int quantity=ReadClonalOutputQuantity(payload,subjectId);
                if(quantity is >=1 and <=ProgressionEngine.MaximumPracticeOutcomesPerEvent)
                    practice=new PracticeGrant(PracticeKind.Asexual,quantity,eventKey);
                break;
            }
            case CodexKnowledgeEvents.NurseryEventType:
            {
                int count=CountNurseryOutputs(payload,owner,subjectId);
                if(count is >=1 and <=ProgressionEngine.MaximumPracticeOutcomesPerEvent)
                    practice=new PracticeGrant(PracticeKind.Nursery,count,eventKey);
                break;
            }
            case CodexKnowledgeEvents.GameteEngineeringEventType:
            {
                if(CodexKnowledgeEvents.TryParseGameteEngineeringOutputIds(payload,out var outputIds))
                    foreach(var outputId in outputIds)
                        AddFact(TryStructureFact(findMaterial(outputId),catalog,query));
                break;
            }
        }
        return new ProgressionEventInput(owner,eventDay,currentDay,facts.AsReadOnly(),practice);
    }

    private static ResearchFact? TryStructureFact(TrackedMaterial? material,GeneticsCatalog catalog,IGeneticsQuery query)
    {
        if(material?.Record?.Material==null||string.IsNullOrWhiteSpace(material.Record.MaterialId)||
            material.State is not ("core.active" or "core.stored"))return null;
        var identity=SpeciesIdentityOf(material);
        if(identity==null)return null;
        var schema=catalog.Schemas.FirstOrDefault(item=>item.Identity==material.Record.Material.Identity.Schema);
        if(schema==null)return null;
        try
        {
            if(query.Validate(material.Record).Count!=0)return null;
            string? signature=GenotypeSignature.Compute(material.Record,schema);
            if(string.IsNullOrWhiteSpace(signature))return null;
            return new ResearchFact(ResearchKind.Structure,ContributionIdentity.GenotypeReference(
                identity.Value.SpeciesId,identity.Value.SchemaId,identity.Value.SchemaVersion,signature));
        }
        catch(Exception)
        {
            return null;
        }
    }

    private static bool MatchesRegisteredMutation(GeneticsCatalog catalog,
        StardewGenetics.Core.Contracts.GeneticIdentity identity,MutationView mutation)
    {
        foreach(var rule in catalog.Mutations)
        {
            if(rule==null||!string.Equals(rule.Id,mutation.RuleId,StringComparison.Ordinal)||
                rule.Schema!=identity.Schema||
                !string.Equals(rule.TriggerId,mutation.TriggerId,StringComparison.Ordinal)||
                !string.Equals(rule.LocusId,mutation.LocusId,StringComparison.Ordinal)||
                !string.Equals(rule.From,mutation.From,StringComparison.Ordinal)||
                !string.Equals(rule.To,mutation.To,StringComparison.Ordinal))continue;
            if(rule.SpeciesId==null||string.Equals(rule.SpeciesId,identity.SpeciesId,StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static (string SpeciesId,string SchemaId,int SchemaVersion)? SpeciesIdentityOf(TrackedMaterial? material)
    {
        var identity=material?.Record?.Material?.Identity;
        if(identity==null||string.IsNullOrWhiteSpace(identity.SpeciesId)||identity.Schema==null||
            string.IsNullOrWhiteSpace(identity.Schema.Id)||identity.Schema.Version<=0)return null;
        return (identity.SpeciesId,identity.Schema.Id,identity.Schema.Version);
    }

    private static IReadOnlyList<string> ReadExplicitPlayerIds(string? payload)
    {
        var result=new List<string>();
        if(string.IsNullOrWhiteSpace(payload))return result;
        try
        {
            using var document=JsonDocument.Parse(payload);
            if(!TryGetPlan(document.RootElement,out var plan)||!TryGetChanges(plan,out var changes))
                return result;
            foreach(var change in changes.EnumerateArray())
            {
                if(change.ValueKind!=JsonValueKind.Object||
                    !change.TryGetProperty("Address",out var address)&&!change.TryGetProperty("address",out address)||
                    address.ValueKind!=JsonValueKind.Object)continue;
                string? container=ReadString(address,"ContainerId","containerId");
                if(container==null||!container.StartsWith("player:",StringComparison.Ordinal))continue;
                string suffix=container["player:".Length..];
                if(!long.TryParse(suffix,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out long parsed)||
                    parsed==long.MinValue)continue;
                string normalized=parsed.ToString(CultureInfo.InvariantCulture);
                if(!result.Contains(normalized,StringComparer.Ordinal))result.Add(normalized);
            }
        }
        catch(JsonException){}
        catch(InvalidOperationException){}
        catch(ArgumentException){}
        return result;
    }

    private static int ReadClonalOutputQuantity(string payload,string subjectId)
    {
        try
        {
            using var document=JsonDocument.Parse(payload);
            var root=document.RootElement;
            if(root.ValueKind!=JsonValueKind.Object)return 0;
            if(TryGetInt(root,"outputQuantity","OutputQuantity",out int direct)&&direct>0)return direct;
            if(!TryGetPlan(root,out var plan)||!TryGetChanges(plan,out var changes))return 0;
            foreach(var change in changes.EnumerateArray())
            {
                var after=ReadSlot(change,"After","after");
                if(after==null)continue;
                string? id=ReadString(after.Value,"MaterialId","materialId");
                if(!string.Equals(id,subjectId,StringComparison.Ordinal))continue;
                if(TryGetInt(after.Value,"Quantity","quantity",out int quantity)&&quantity>0)return quantity;
            }
        }
        catch(JsonException){}
        catch(InvalidOperationException){}
        catch(ArgumentException){}
        return 0;
    }

    private static int CountNurseryOutputs(string payload,string owner,string? subjectId)
    {
        int count=0;
        try
        {
            using var document=JsonDocument.Parse(payload);
            if(!TryGetPlan(document.RootElement,out var plan)||!TryGetChanges(plan,out var changes))return 0;
            string? sourceMaterialId=subjectId;
            if(document.RootElement.ValueKind==JsonValueKind.Object)
            {
                string? declared=ReadString(document.RootElement,"SourceMaterialId","sourceMaterialId");
                if(!string.IsNullOrWhiteSpace(declared))sourceMaterialId=declared;
            }
            string? batchId=ReadString(document.RootElement,"BatchId","batchId");
            bool timed=!string.IsNullOrWhiteSpace(batchId);
            if(timed&&ReadString(document.RootElement,"RuleId","ruleId")!="host.breeding.nursery")return 0;
            string container=timed?"breeding":"player:"+owner;
            var timedOutputs=new HashSet<string>(StringComparer.Ordinal);
            foreach(var change in changes.EnumerateArray())
            {
                if(change.ValueKind!=JsonValueKind.Object)continue;
                var before=ReadSlot(change,"Before","before");
                var after=ReadSlot(change,"After","after");
                if(after==null)continue;
                if(!after.Value.TryGetProperty("Address",out var address)&&
                    !after.Value.TryGetProperty("address",out address))continue;
                if(address.ValueKind!=JsonValueKind.Object||
                    !string.Equals(ReadString(address,"ContainerId","containerId"),container,StringComparison.Ordinal))
                    continue;
                string? materialId=ReadString(after.Value,"MaterialId","materialId");
                if(string.IsNullOrWhiteSpace(materialId))continue;
                int afterQuantity=ReadPositiveQuantity(after.Value)??1;
                if(timed)
                {
                    // The existing nursery event now records pending virtual outputs, not player slot additions.
                    if(before!=null||ReadPositiveQuantity(after.Value)!=1||
                        ReadString(address,"SlotId","slotId")!=materialId||materialId==sourceMaterialId||
                        !timedOutputs.Add(materialId))return 0;
                    count=checked(count+1);
                    continue;
                }
                if(before==null)
                {
                    // 空槽新增（含同槽多株堆叠）按 After 实际产物数量计数。
                    count=checked(count+afterQuantity);
                    continue;
                }
                string? beforeMaterialId=ReadString(before.Value,"MaterialId","materialId");
                if(!string.Equals(beforeMaterialId,materialId,StringComparison.Ordinal)&&
                    !string.IsNullOrWhiteSpace(sourceMaterialId)&&
                    string.Equals(beforeMaterialId,sourceMaterialId,StringComparison.Ordinal))
                {
                    // 来源材料被完全消耗后同槽替换为不同材料产物：按 After 幼苗实际数量统计，不能计算数量差。
                    count=checked(count+afterQuantity);
                    continue;
                }
                int beforeQuantity=ReadPositiveQuantity(before.Value)??0;
                if(afterQuantity>beforeQuantity)
                    count=checked(count+(afterQuantity-beforeQuantity));
            }
        }
        catch(JsonException){}
        catch(InvalidOperationException){}
        catch(ArgumentException){}
        catch(OverflowException){return 0;}
        return count;
    }

    private static int? ReadPositiveQuantity(JsonElement slot)
    {
        foreach(string name in new[]{"Quantity","quantity"})
        {
            if(!slot.TryGetProperty(name,out var value)||value.ValueKind!=JsonValueKind.Number||
                !value.TryGetInt32(out int quantity)||quantity<=0)continue;
            return quantity;
        }
        return null;
    }

    private static List<MutationView> ReadMutations(string payload)
    {
        var result=new List<MutationView>();
        try
        {
            using var document=JsonDocument.Parse(payload);
            var root=document.RootElement;
            if(root.ValueKind!=JsonValueKind.Object)return result;
            string trigger=ReadString(root,"trigger","Trigger")??string.Empty;
            if(!root.TryGetProperty("mutations",out var mutations)&&
                !root.TryGetProperty("Mutations",out mutations))return result;
            if(mutations.ValueKind!=JsonValueKind.Array)return result;
            int count=0;
            foreach(var item in mutations.EnumerateArray())
            {
                if(count++>=ProgressionEngine.MaximumFactsPerEvent)break;
                if(item.ValueKind!=JsonValueKind.Object)continue;
                string? rule=ReadString(item,"RuleId","ruleId","MutationRuleId","mutationRuleId");
                string? locus=ReadString(item,"LocusId","locusId");
                string? from=ReadString(item,"From","from");
                string? to=ReadString(item,"To","to");
                if(rule==null||locus==null||from==null||to==null)continue;
                result.Add(new MutationView(trigger,rule,locus,from,to));
            }
        }
        catch(JsonException){}
        catch(InvalidOperationException){}
        catch(ArgumentException){}
        return result;
    }

    private sealed record MutationView(string TriggerId,string RuleId,string LocusId,string From,string To);

    private static bool TryGetPlan(JsonElement root,out JsonElement plan)
    {
        plan=default;
        if(root.ValueKind!=JsonValueKind.Object)return false;
        if(root.TryGetProperty("plan",out plan)&&plan.ValueKind==JsonValueKind.Object)return true;
        if(root.TryGetProperty("Plan",out plan)&&plan.ValueKind==JsonValueKind.Object)return true;
        return false;
    }

    private static bool TryGetChanges(JsonElement plan,out JsonElement changes)
    {
        changes=default;
        return plan.ValueKind==JsonValueKind.Object&&
            (plan.TryGetProperty("Changes",out changes)&&changes.ValueKind==JsonValueKind.Array||
                plan.TryGetProperty("changes",out changes)&&changes.ValueKind==JsonValueKind.Array);
    }

    private static JsonElement? ReadSlot(JsonElement change,string upper,string lower)
    {
        if(change.ValueKind!=JsonValueKind.Object)return null;
        if(change.TryGetProperty(upper,out var value)&&value.ValueKind==JsonValueKind.Object)return value;
        if(change.TryGetProperty(lower,out value)&&value.ValueKind==JsonValueKind.Object)return value;
        return null;
    }

    private static bool TryGetInt(JsonElement obj,string upper,string lower,out int value)
    {
        value=0;
        if(obj.ValueKind!=JsonValueKind.Object)return false;
        if(!obj.TryGetProperty(upper,out var element)&&!obj.TryGetProperty(lower,out element))return false;
        return element.ValueKind==JsonValueKind.Number&&element.TryGetInt32(out value);
    }

    private static string? ReadString(JsonElement obj,params string[] names)
    {
        foreach(var name in names)
        {
            if(!obj.TryGetProperty(name,out var value)||value.ValueKind!=JsonValueKind.String)continue;
            string? text=value.GetString();
            if(!string.IsNullOrWhiteSpace(text))return text;
        }
        return null;
    }
}
