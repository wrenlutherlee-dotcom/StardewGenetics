using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

internal sealed class B53FakeSkillGateway : ISkillExperienceGateway
{
    internal bool Available {get;set;}=true;
    internal bool Throw {get;set;}
    internal ExperienceApplyResult Result {get;set;}=ExperienceApplyResult.Applied;
    internal HashSet<string> ProfessionKeys {get;}=new(StringComparer.Ordinal);
    internal List<int> Calls {get;}=new();
    public bool IsAvailable=>Available;
    public bool HasProfession(string key)=>ProfessionKeys.Contains(key);
    public ExperienceApplyResult TryAddExperienceOnce(int amount)
    {
        Calls.Add(amount);
        if(Throw)throw new InvalidOperationException("simulated gateway exception");
        return Result;
    }
}

public sealed class B53ProgressionTests
{
    private const string Owner="1001";
    private const string OtherOwner="2002";

    private static (CodexSession Session,CodexSaveState State) Host(CodexSaveState? state=null)
    {
        var actual=state??new CodexSaveState();
        var session=new CodexSession();
        session.LoadHost(actual,true,"b53-session");
        return (session,actual);
    }

    private static ProgressionConfig EnabledConfig()
    {
        var config=ProgressionConfig.Default();
        config.RealExperienceSettlementEnabled=true;
        return config;
    }

    private static ProgressionEventInput FactsInput(string owner,int day,params ResearchFact[] facts)=>
        new(owner,day,day,facts, null);

    private static ProgressionEventInput PracticeInput(string owner,int day,string eventKey,PracticeKind kind,
        int count,int? eventDay=null,params ResearchFact[] facts)=>
        new(owner,eventDay??day,day,facts,new PracticeGrant(kind,count,eventKey));

    private static (ProgressionPlan Plan,ProgressionExecutionResult Execution) Run(CodexSession session,
        B53FakeSkillGateway? gateway,ProgressionConfig config,ProgressionEventInput input,bool hasResearcher=false,
        bool? gatewayAvailable=null,GeneticsProfessionEffectConfig? effects=null)
    {
        var plan=ProgressionEngine.Plan(session.State,config,effects??GeneticsSkillConfig.Default().Effects,
            config.RealExperienceSettlementEnabled,gatewayAvailable??(gateway?.IsAvailable??false),input,hasResearcher);
        var execution=plan.Status==ProgressionPlanStatus.Prepared
            ?ProgressionSettlementCoordinator.Execute(session,plan,gateway)
            :new ProgressionExecutionResult(CodexMutationResult.Invalid,false,false,null,false,"not_prepared");
        return (plan,execution);
    }

    private static string[] GroupLines(ProgressionOverview overview,int groupIndex)=>
        overview.Groups[groupIndex].Lines.SelectMany(line=>line.Split('\n')).ToArray();

    private static string AllOverviewText(ProgressionOverview overview)=>
        string.Join("\n",new[]{overview.Title,overview.SettlementStatus}.Concat(
            overview.Groups.SelectMany(group=>new[]{group.Header}.Concat(group.Lines))));

    private static string Json(params object?[] parts)=>JsonSerializer.Serialize(parts.Length==1?parts[0]:parts);

    private static Dictionary<string,object?> Address(string container,string slot)=>new()
    {
        ["AdapterId"]="stardew.inventory",["ContainerId"]=container,["SlotId"]=slot
    };

    private static Dictionary<string,object?> Slot(string materialId,string container,string slot,int quantity=1)=>new()
    {
        ["MaterialId"]=materialId,["Quantity"]=quantity,["Address"]=Address(container,slot)
    };

    private static Dictionary<string,object?> Change(string? beforeId,string? afterId,string container,string slot)=>
        new()
        {
            ["Address"]=Address(container,slot),
            ["Before"]=beforeId==null?null:Slot(beforeId,container,slot),
            ["After"]=afterId==null?null:Slot(afterId,container,slot)
        };

    private static string PlanJson(params Dictionary<string,object?>[] changes)=>
        JsonSerializer.Serialize(new {Changes=changes});

    private static string NurseryPayload(string owner,string sourceId,params (string Id,string Slot)[] outputs)
    {
        var changes=new List<Dictionary<string,object?>>
        {
            Change(sourceId,sourceId,"player:"+owner,"0")
        };
        foreach(var output in outputs)changes.Add(Change(null,output.Id,"player:"+owner,output.Slot));
        return JsonSerializer.Serialize(new {Kind="nursery",Plan=new {Changes=changes}});
    }

    private static string BatchStartPayload(string owner,string batchId)
    {
        var changes=new[]
        {
            Change("parent-1","parent-1","player:"+owner,"0"),
            Change(null,"parent-split","breeding","parent-split")
        };
        return JsonSerializer.Serialize(new
        {
            Kind="start",BatchId=batchId,RuleId="rule",Plan=new {Changes=changes}
        });
    }

    private static string ClonalPayload(int outputQuantity,string outputId)=>
        JsonSerializer.Serialize(new
        {
            outputQuantity,
            plan=new {Changes=new[]{Change(null,outputId,"stardew.machine:farm:1:2","1")}}
        });

    private static string HarvestPayload(long cycle,params string[] outputIds)
    {
        var changes=outputIds.Select((id,index)=>Change(null,id,"player:"+Owner,index.ToString())).ToArray();
        return JsonSerializer.Serialize(new
        {
            cycle,
            plan=new {Changes=changes}
        });
    }

    private static string MaturityPayload(string trigger,string ruleId,string locus,string from,string to)=>
        JsonSerializer.Serialize(new
        {
            cycle=2L,trigger,mutations=new[]
            {
                new {RuleId=ruleId,LocusId=locus,CopyIndex=0,From=from,To=to}
            }
        });

    [Fact]
    public void ResearchIdentitiesUseStableDomainSemanticsAndAvoidInstanceOrDisplayNames()
    {
        string species=ContributionIdentity.SpeciesReference("sp.a","schema",1);
        string trait=ContributionIdentity.TraitReference("sp.a","schema",1,"effect.yield");
        string allele=ContributionIdentity.AlleleReference("sp.a","schema",1,"locus","A");
        string genotype=ContributionIdentity.GenotypeReference("sp.a","schema",1,"KEY-HASH");
        string mutation=ContributionIdentity.MutationReference("sp.a","schema",1,"stardew.maturity","rule.a","locus","a","A");
        string stable=ContributionIdentity.StableVarietyReference("sp.a","schema",1,"KEY-HASH");
        string crossForward=ContributionIdentity.CrossSpeciesReference("sp.a","sp.b");
        string crossReverse=ContributionIdentity.CrossSpeciesReference("sp.b","sp.a");
        Assert.Equal(species,ContributionIdentity.SpeciesReference("sp.a","schema",1));
        Assert.NotEqual(species,ContributionIdentity.SpeciesReference("sp.a","schema",2));
        Assert.NotEqual(species,trait);
        Assert.NotEqual(allele,genotype);
        Assert.NotEqual(genotype,stable);
        Assert.NotEqual(mutation,genotype);
        Assert.Equal(crossForward,crossReverse);
        Assert.NotEqual(crossForward,ContributionIdentity.CrossSpeciesReference("sp.a","sp.c"));
        Assert.DoesNotContain("material-1",species,StringComparison.Ordinal);

        string award=ResearchIdentity.CreateAwardId(Owner,ResearchKind.Species,species);
        Assert.StartsWith("sgra1-",award,StringComparison.Ordinal);
        Assert.Equal(award,ResearchIdentity.CreateAwardId(Owner,ResearchKind.Species,species));
        Assert.NotEqual(award,ResearchIdentity.CreateAwardId(OtherOwner,ResearchKind.Species,species));
        Assert.NotEqual(award,ResearchIdentity.CreateAwardId(Owner,ResearchKind.Trait,species));
        Assert.NotEqual(award,ResearchIdentity.CreateAwardId(Owner,ResearchKind.Species,trait));
        string practice=ResearchIdentity.CreatePracticeEventId(Owner,"host-event",PracticeKind.Sexual);
        Assert.StartsWith("sgpe1-",practice,StringComparison.Ordinal);
        Assert.Equal(practice,ResearchIdentity.CreatePracticeEventId(Owner,"host-event",PracticeKind.Sexual));
        Assert.NotEqual(practice,ResearchIdentity.CreatePracticeEventId(Owner,"host-event",PracticeKind.Asexual));
        Assert.NotEqual(practice,ResearchIdentity.CreatePracticeEventId(OtherOwner,"host-event",PracticeKind.Sexual));

        foreach(var type in new[]{typeof(ResearchAwardRecord),typeof(PracticeStateRecord)})
        {
            var names=type.GetProperties().Select(property=>property.Name).ToArray();
            foreach(var forbidden in new[]{"Xp","Experience","Level","Profession"})
                Assert.DoesNotContain(names,name=>name.Contains(forbidden,StringComparison.OrdinalIgnoreCase));
        }

        var research=ProgressionConfig.Default().Research;
        Assert.True(ProgressionEngine.TryResolveResearchBase(research,new ResearchFact(ResearchKind.Commission,"commission|1",50),out int commission));
        Assert.Equal(50,commission);
        Assert.False(ProgressionEngine.TryResolveResearchBase(research,new ResearchFact(ResearchKind.Commission,"commission|1",49),out _));
        Assert.False(ProgressionEngine.TryResolveResearchBase(research,new ResearchFact(ResearchKind.Commission,"commission|1",501),out _));
        Assert.True(ProgressionEngine.TryResolveResearchBase(research,new ResearchFact(ResearchKind.GeneEngineering,"engineering|1",200),out int engineering));
        Assert.Equal(200,engineering);
        Assert.False(ProgressionEngine.TryResolveResearchBase(research,new ResearchFact(ResearchKind.GeneEngineering,"engineering|1",201),out _));
        Assert.False(ProgressionEngine.TryResolveResearchBase(research,new ResearchFact(ResearchKind.Species,"species|sp",50),out _));
    }

    [Fact]
    public void DefaultProgressionConfigMatchesApprovedSourcesTiersAndTechnologyMilestones()
    {
        var asset=BaseBreedingConfig.ParseSingle(File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),
            "assets","breeding.json")));
        var config=asset.Progression;
        Assert.True(config.Valid());
        Assert.True(config.RealExperienceSettlementEnabled);
        Assert.True(config.DailyPracticeSummaryEnabled);
        Assert.Equal(25,config.Research.Species);
        Assert.Equal(20,config.Research.Allele);
        Assert.Equal(40,config.Research.Trait);
        Assert.Equal(100,config.Research.Structure);
        Assert.Equal(150,config.Research.RareMutation);
        Assert.Equal(250,config.Research.CrossSpeciesHybrid);
        Assert.Equal(300,config.Research.StableVariety);
        Assert.Equal((50,500),(config.Research.CommissionMinimum,config.Research.CommissionMaximum));
        Assert.Equal((50,200),(config.Research.GeneEngineeringMinimum,config.Research.GeneEngineeringMaximum));
        Assert.Equal(5,config.Practice.Sexual);
        Assert.Equal(1,config.Practice.Asexual);
        Assert.Equal(2,config.Practice.Nursery);
        Assert.Equal(new[]{50,150},config.Practice.Thresholds);
        Assert.Equal(new[]{100,50,10},config.Practice.MultipliersPercent);
        Assert.Equal(10000,config.Practice.DailyBaseCap);
        var technology=config.Technology;
        Assert.Equal(0,technology.Codex);
        Assert.Equal(0,technology.Observation);
        Assert.Equal(0,technology.VanillaGenetics);
        Assert.Equal(1,technology.BreedingWorkbench);
        Assert.Equal(1,technology.ArtificialHybridization);
        Assert.Equal(2,technology.GeneBankRecipe);
        Assert.Equal(3,technology.VarietyResearch);
        Assert.Equal(5,technology.ProfessionTier1);
        Assert.Equal(5,technology.GeneEngineeringBasic);
        Assert.Equal(8,technology.GeneEngineeringAdvanced);
        Assert.Equal(10,technology.ProfessionTier2);
        Assert.Equal(0,TechnologyUnlockResolver.EffectiveWorkbenchUnlockLevel(config,false));
        Assert.Equal(1,TechnologyUnlockResolver.EffectiveWorkbenchUnlockLevel(config,true));
        foreach(int unused in new[]{4,7,9})
            Assert.DoesNotContain(Enum.GetValues<TechnologyKey>(),key=>config.Technology.LevelFor(key)==unused&&
                key is not (TechnologyKey.BreedingWorkbench or TechnologyKey.ArtificialHybridization));

        var clone=config.Clone();
        clone.Practice.Thresholds[0]=1;
        Assert.Equal(50,config.Practice.Thresholds[0]);
        Assert.True(ProgressionConfig.TryParse(JsonSerializer.Serialize(config),out var parsed));
        Assert.True(parsed!.Valid());
        Assert.False(ProgressionConfig.TryParse("{",out _));
        Assert.False(ProgressionConfig.TryParse("null",out _));

        var invalidCases=new List<Action<ProgressionConfig>>
        {
            c=>c.Research.Trait=-1,
            c=>c.Research.CommissionMinimum=501,
            c=>c.Research.GeneEngineeringMaximum=200_000,
            c=>c.Practice.Sexual=-1,
            c=>c.Practice.Thresholds=new(){50},
            c=>c.Practice.Thresholds=new(){50,50},
            c=>c.Practice.Thresholds=new(){150,50},
            c=>c.Practice.MultipliersPercent=new(){100,50},
            c=>c.Practice.MultipliersPercent=new(){100,10,50},
            c=>c.Practice.MultipliersPercent=new(){100,1001,10},
            c=>c.Practice.DailyBaseCap=0,
            c=>c.Technology.Codex=1,
            c=>c.Technology.Observation=1,
            c=>c.Technology.VarietyResearch=1,
            c=>c.Technology.ProfessionTier2=11,
            c=>c.Technology.BreedingWorkbench=11
        };
        foreach(var mutate in invalidCases)
        {
            var invalid=ProgressionConfig.Default();
            mutate(invalid);
            Assert.False(invalid.Valid());
        }
        var invalidPack=BaseBreedingConfig.Default();
        invalidPack.Progression.Practice.Thresholds[1]=10;
        Assert.False(invalidPack.Valid());

        var skill=GeneticsSkillConfig.Default();
        Assert.Equal(25,skill.Effects.ResearcherResearchExperienceBonusPercent);
        Assert.Equal(50,skill.Effects.SelectionBatchCapacityBonusPercent);
        foreach(int invalid in new[]{-1,101})
        {
            var bad=GeneticsSkillConfig.Default();
            bad.Effects.ResearcherResearchExperienceBonusPercent=invalid;
            Assert.False(bad.Valid());
            bad=GeneticsSkillConfig.Default();
            bad.Effects.SelectionBatchCapacityBonusPercent=invalid;
            Assert.False(bad.Valid());
        }
    }

    [Fact]
    public void ResearchSettlementHonorsClosedGateResearcherBonusAndNoRetroactiveClaim()
    {
        var (session,_)=Host();
        var gateway=new B53FakeSkillGateway();
        var closed=ProgressionConfig.Default();
        closed.RealExperienceSettlementEnabled=false;
        string species=ContributionIdentity.SpeciesReference("sp.parsnip","schema",1);
        string trait=ContributionIdentity.TraitReference("sp.parsnip","schema",1,"effect.yield");
        var closedPlan=Run(session,gateway,closed,FactsInput(Owner,4,new ResearchFact(ResearchKind.Species,species),
            new ResearchFact(ResearchKind.Trait,trait)));
        Assert.Equal(ProgressionPlanStatus.Prepared,closedPlan.Plan.Status);
        Assert.True(closedPlan.Execution.Registered);
        Assert.False(closedPlan.Execution.Called);
        Assert.False(closedPlan.Plan.ShouldCallSkill);
        Assert.Equal(65,closedPlan.Plan.TotalExperience); // computed for preview, never granted or claimed while disabled
        Assert.Empty(gateway.Calls);
        Assert.Equal(2,session.State!.ResearchAwards.Count);
        Assert.All(session.State.ResearchAwards,award=>Assert.Equal(ResearchRewardState.Unsettled,award.RewardState));
        Assert.Empty(session.State.PracticeStates);

        var enabled=EnabledConfig();
        var replay=Run(session,gateway,enabled,FactsInput(Owner,5,new ResearchFact(ResearchKind.Species,species),
            new ResearchFact(ResearchKind.Trait,trait)));
        Assert.Equal(ProgressionPlanStatus.NoChange,replay.Plan.Status);
        Assert.Empty(gateway.Calls);
        Assert.Equal(2,session.State.ResearchAwards.Count);

        var (enabledSession,_)=Host();
        string structure=ContributionIdentity.GenotypeReference("sp.parsnip","schema",1,"STRUCTURE-A");
        string mutation=ContributionIdentity.MutationReference("sp.parsnip","schema",1,"stardew.maturity","rule.rare",
            "GrowthRate","a","A");
        var researchPlan=Run(enabledSession,gateway,enabled,FactsInput(Owner,2,new ResearchFact(ResearchKind.Structure,structure),
            new ResearchFact(ResearchKind.RareMutation,mutation)));
        Assert.Equal(ProgressionPlanStatus.Prepared,researchPlan.Plan.Status);
        Assert.True(researchPlan.Execution.Registered);
        Assert.True(researchPlan.Execution.Called);
        Assert.Equal(ExperienceApplyResult.Applied,researchPlan.Execution.CallResult);
        Assert.True(researchPlan.Execution.MarkedGranted);
        Assert.Equal(new[]{250},gateway.Calls);
        Assert.Equal(250,researchPlan.Plan.TotalExperience);
        Assert.All(enabledSession.State!.ResearchAwards,award=>Assert.Equal(ResearchRewardState.Granted,award.RewardState));
        var replayResearch=Run(enabledSession,gateway,enabled,FactsInput(Owner,3,new ResearchFact(ResearchKind.Structure,structure),
            new ResearchFact(ResearchKind.RareMutation,mutation)));
        Assert.Equal(ProgressionPlanStatus.NoChange,replayResearch.Plan.Status);
        Assert.Single(gateway.Calls);
        var otherPlayerAttempt=Run(enabledSession,gateway,enabled,FactsInput(OtherOwner,4,
            new ResearchFact(ResearchKind.Structure,structure),new ResearchFact(ResearchKind.RareMutation,mutation)));
        Assert.Equal(ProgressionPlanStatus.NoChange,otherPlayerAttempt.Plan.Status);
        Assert.Single(gateway.Calls);
        Assert.Equal(2,enabledSession.State!.ResearchAwards.Count);
        Assert.All(enabledSession.State.ResearchAwards,award=>Assert.Equal(Owner,award.PlayerId));

        var (researcherSession,_)=Host();
        var researcherGateway=new B53FakeSkillGateway();
        string species2=ContributionIdentity.SpeciesReference("sp.tulip","schema",1);
        string trait2=ContributionIdentity.TraitReference("sp.tulip","schema",1,"effect.color");
        var withResearcher=Run(researcherSession,researcherGateway,enabled,
            PracticeInput(Owner,1,"event-research",PracticeKind.Sexual,1,
                facts:new[]{new ResearchFact(ResearchKind.Species,species2),new ResearchFact(ResearchKind.Trait,trait2)}),
            hasResearcher:true);
        Assert.Equal(81,withResearcher.Plan.ResearchExperience); // floor(25*1.25)=31, 40*1.25=50
        Assert.Equal(5,withResearcher.Plan.PracticeExperience); // practice unaffected
        Assert.Equal(86,withResearcher.Plan.TotalExperience);
        Assert.Equal(new[]{86},researcherGateway.Calls);
        Assert.Contains(researcherSession.State!.ResearchAwards,award=>award.Kind==ResearchKind.Species);
        Assert.Contains(researcherSession.State.ResearchAwards,award=>award.Kind==ResearchKind.Trait);
        Assert.Equal(5,Assert.Single(researcherSession.State.PracticeStates).BaseAccumulated);

        var (noResearcher,_)=Host();
        var plainGateway=new B53FakeSkillGateway();
        var plain=Run(noResearcher,plainGateway,enabled,
            FactsInput(Owner,1,new ResearchFact(ResearchKind.Species,species2),new ResearchFact(ResearchKind.Trait,trait2)));
        Assert.Equal(65,plain.Plan.ResearchExperience);
        Assert.Equal(new[]{65},plainGateway.Calls);

        var (hardcore,_)=Host(new CodexSaveState {Difficulty=ResearchDifficulty.Hardcore});
        var hardcorePlan=Run(hardcore,new B53FakeSkillGateway(),enabled,
            FactsInput(Owner,1,new ResearchFact(ResearchKind.Species,species2)));
        var (casual,_)=Host(new CodexSaveState {Difficulty=ResearchDifficulty.Casual});
        var casualPlan=Run(casual,new B53FakeSkillGateway(),enabled,
            FactsInput(Owner,1,new ResearchFact(ResearchKind.Species,species2)));
        Assert.Equal(casualPlan.Plan.ResearchExperience,hardcorePlan.Plan.ResearchExperience);
        Assert.Equal(25,hardcorePlan.Plan.ResearchExperience);
    }

    [Fact]
    public void ResearchSettlementFailsClosedOnGatewayUnavailableUncertainOrCapacity()
    {
        var enabled=EnabledConfig();
        string species=ContributionIdentity.SpeciesReference("sp.parsnip","schema",1);
        var input=FactsInput(Owner,1,new ResearchFact(ResearchKind.Species,species));

        var (unavailableSession,_)=Host();
        var unavailableGateway=new B53FakeSkillGateway {Available=false};
        var unavailable=Run(unavailableSession,unavailableGateway,enabled,input,
            gatewayAvailable:false);
        Assert.Equal(ProgressionPlanStatus.Unavailable,unavailable.Plan.Status);
        Assert.False(unavailable.Execution.Registered);
        Assert.Empty(unavailableGateway.Calls);
        Assert.Empty(unavailableSession.State!.ResearchAwards);
        Assert.Empty(unavailableSession.State.PracticeStates);

        foreach(bool throwGateway in new[]{false,true})
        {
            var (session,_)=Host();
            var gateway=new B53FakeSkillGateway {Result=ExperienceApplyResult.Uncertain,Throw=throwGateway};
            var first=Run(session,gateway,enabled,input);
            Assert.Equal(ProgressionPlanStatus.Prepared,first.Plan.Status);
            Assert.True(first.Execution.Registered);
            Assert.True(first.Execution.Called);
            Assert.Equal(ExperienceApplyResult.Uncertain,first.Execution.CallResult);
            Assert.False(first.Execution.MarkedGranted);
            Assert.Equal(ResearchRewardState.Attempted,Assert.Single(session.State!.ResearchAwards).RewardState);
            Assert.Single(gateway.Calls);
            var retry=Run(session,gateway,enabled,input);
            Assert.Equal(ProgressionPlanStatus.NoChange,retry.Plan.Status);
            Assert.Single(gateway.Calls);
            Assert.Equal(ResearchRewardState.Attempted,Assert.Single(session.State.ResearchAwards).RewardState);
        }

        var (full,_)=Host();
        var fullState=full.State!;
        for(int index=0;index<CodexSaveStateCodec.MaximumResearchAwards;index++)
        {
            fullState.ResearchAwards.Add(new ResearchAwardRecord
            {
                AwardId="existing-"+index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                PlayerId=OtherOwner,
                Kind=ResearchKind.Species,
                FactKey="fact-"+index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                GameDay=0,
                RewardState=ResearchRewardState.Unsettled
            });
        }
        var fullGateway=new B53FakeSkillGateway();
        string before=CodexSaveStateCodec.Encode(fullState);
        var fullPlan=Run(full,fullGateway,enabled,input);
        Assert.Equal(ProgressionPlanStatus.LimitReached,fullPlan.Plan.Status);
        Assert.Equal("research_award_limit",fullPlan.Plan.Error);
        Assert.Empty(fullGateway.Calls);
        Assert.Equal(before,CodexSaveStateCodec.Encode(fullState));

        var (invalidInput,_)=Host();
        var invalid=Run(invalidInput,new B53FakeSkillGateway(),enabled,FactsInput("bad player",1,
            new ResearchFact(ResearchKind.Species,species)));
        Assert.Equal(ProgressionPlanStatus.Invalid,invalid.Plan.Status);
        Assert.Empty(invalidInput.State!.ResearchAwards);

        var (readOnly,_)=Host();
        var readOnlySession=new CodexSession();
        var readOnlyState=new CodexSaveState();
        readOnlySession.LoadHost(readOnlyState,false,"ro");
        Assert.Equal(CodexMutationResult.DeniedUnavailable,readOnlySession.TryApplyProgression(new CodexSaveState()));
        var guest=new CodexSession();
        guest.LoadGuest();
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,guest.TryApplyProgression(new CodexSaveState()));
        Assert.False(guest.MarkResearchSettlementOutcome(new[]{"a"},true));
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,guest.PruneProgression(5));
    }

    [Fact]
    public void PracticeDecayMatchesApprovedBoundariesAndBatchEqualsSequential()
    {
        var config=EnabledConfig();
        var gateway=new B53FakeSkillGateway();
        var (session,_)=Host();
        var first=Run(session,gateway,config,PracticeInput("p50",1,"e50",PracticeKind.Sexual,10));
        Assert.True(first.Execution.Registered);
        Assert.Equal(50,first.Plan.PracticeExperience);
        Assert.Equal(50,Assert.Single(session.State!.PracticeStates).BaseAccumulated);

        var (secondSession,_)=Host();
        var secondGateway=new B53FakeSkillGateway();
        var second=Run(secondSession,secondGateway,config,PracticeInput("p150",1,"e150",PracticeKind.Sexual,30));
        Assert.Equal(100,second.Plan.PracticeExperience);
        Assert.Equal(new[]{100},secondGateway.Calls);

        var (thirdSession,_)=Host();
        var thirdGateway=new B53FakeSkillGateway();
        var third=Run(thirdSession,thirdGateway,config,PracticeInput("p300",1,"e300",PracticeKind.Sexual,60));
        Assert.Equal(115,third.Plan.PracticeExperience);
        Assert.Equal(300,Assert.Single(thirdSession.State!.PracticeStates).BaseAccumulated);
        Assert.Equal(0,Assert.Single(thirdSession.State.PracticeStates).PendingUnits);

        var (batchSession,_)=Host();
        var batchGateway=new B53FakeSkillGateway();
        var batch=Run(batchSession,batchGateway,config,PracticeInput("batch",1,"batch-all",PracticeKind.Sexual,30));
        var (seqSession,_)=Host();
        var seqGateway=new B53FakeSkillGateway();
        var seq1=Run(seqSession,seqGateway,config,PracticeInput("batch",1,"seq-1",PracticeKind.Sexual,10));
        var seq2=Run(seqSession,seqGateway,config,PracticeInput("batch",1,"seq-2",PracticeKind.Sexual,10));
        var seq3=Run(seqSession,seqGateway,config,PracticeInput("batch",1,"seq-3",PracticeKind.Sexual,10));
        Assert.Equal(batch.Plan.PracticeExperience,seq1.Plan.PracticeExperience+seq2.Plan.PracticeExperience+
            seq3.Plan.PracticeExperience);
        Assert.Equal(new[]{100},batchGateway.Calls);
        Assert.Equal(new[]{50,25,25},seqGateway.Calls);
        var batchState=Assert.Single(batchSession.State!.PracticeStates);
        var seqState=Assert.Single(seqSession.State!.PracticeStates);
        Assert.Equal((batchState.PlayerId,batchState.GameDay,batchState.BaseAccumulated,batchState.PendingUnits),
            (seqState.PlayerId,seqState.GameDay,seqState.BaseAccumulated,seqState.PendingUnits));
        Assert.Empty(batchSession.State.ResearchAwards);
        Assert.Empty(seqSession.State.ResearchAwards);
    }

    [Fact]
    public void PracticeUsesFixedPrecisionRejectsOutOfOrderAndSurvivesConfigChanges()
    {
        var config=EnabledConfig();
        var gateway=new B53FakeSkillGateway();
        var (session,_)=Host();
        Run(session,gateway,config,PracticeInput("1001",1,"base50",PracticeKind.Sexual,10));
        Assert.Equal(new[]{50},gateway.Calls);
        var one=Run(session,gateway,config,PracticeInput("1001",1,"a1",PracticeKind.Asexual,1));
        Assert.Equal(0,one.Plan.PracticeExperience);
        Assert.False(one.Execution.Called); // 0.5 XP carried, no per-event rounding up
        Assert.Equal(50,Assert.Single(session.State!.PracticeStates).PendingUnits);
        var two=Run(session,gateway,config,PracticeInput("1001",1,"a2",PracticeKind.Asexual,1));
        Assert.Equal(1,two.Plan.PracticeExperience);
        Assert.True(two.Execution.Called);
        Assert.Equal(new[]{50,1},gateway.Calls);
        Assert.Equal(0,Assert.Single(session.State!.PracticeStates).PendingUnits);
        Assert.Equal(52,Assert.Single(session.State.PracticeStates).BaseAccumulated);

        var changed=config.Clone();
        changed.Practice.MultipliersPercent=new(){100,20,10};
        Run(session,gateway,changed,PracticeInput("1001",1,"after-change",PracticeKind.Sexual,10));
        Assert.Equal(new[]{50,1,10},gateway.Calls); // 10 base at 20% = 2 XP? Wait base 50 -> 1000 units =10 XP
        Assert.Equal(102,Assert.Single(session.State!.PracticeStates).BaseAccumulated);

        var (fractional,_)=Host();
        var fracGateway=new B53FakeSkillGateway();
        Run(fractional,fracGateway,config,PracticeInput("1001",1,"to150",PracticeKind.Sexual,30));
        int expectedCalls=fracGateway.Calls.Count;
        for(int index=0;index<10;index++)
        {
            var step=Run(fractional,fracGateway,config,PracticeInput("1001",1,"tail-"+index,PracticeKind.Asexual,1));
            if(index<9)Assert.Equal(0,step.Plan.PracticeExperience);
            else Assert.Equal(1,step.Plan.PracticeExperience);
        }
        Assert.Equal(expectedCalls+1,fracGateway.Calls.Count);
        Assert.Equal(1,fracGateway.Calls[^1]);
        Assert.Equal(0,Assert.Single(fractional.State!.PracticeStates).PendingUnits);

        var before=CodexSaveStateCodec.Encode(session.State!);
        var (currentSession,_)=Host(session.State!);
        var expired=Run(currentSession,gateway,changed,PracticeInput("1001",5,"late",PracticeKind.Sexual,10,eventDay:4));
        Assert.Equal(ProgressionPlanStatus.NoChange,expired.Plan.Status);
        Assert.Equal(before,CodexSaveStateCodec.Encode(currentSession.State!));
        var future=Run(currentSession,gateway,changed,PracticeInput("1001",5,"future",PracticeKind.Sexual,10,eventDay:6));
        Assert.Equal(ProgressionPlanStatus.NoChange,future.Plan.Status);
        Assert.Equal(before,CodexSaveStateCodec.Encode(currentSession.State!));

        var duplicateGateway=new B53FakeSkillGateway();
        var duplicateState=new CodexSaveState();
        var (dupSession,_)=Host(duplicateState);
        Run(dupSession,duplicateGateway,config,PracticeInput("1001",3,"same",PracticeKind.Sexual,1));
        int callsAfterFirst=duplicateGateway.Calls.Count;
        string afterFirst=CodexSaveStateCodec.Encode(dupSession.State!);
        var duplicate=Run(dupSession,duplicateGateway,config,PracticeInput("1001",3,"same",PracticeKind.Sexual,1));
        Assert.Equal(ProgressionPlanStatus.NoChange,duplicate.Plan.Status);
        Assert.Equal(callsAfterFirst,duplicateGateway.Calls.Count);
        Assert.Equal(afterFirst,CodexSaveStateCodec.Encode(dupSession.State!));

        var (otherSession,_)=Host(dupSession.State!);
        var otherGateway=new B53FakeSkillGateway();
        var other=Run(otherSession,otherGateway,config,PracticeInput("2002",3,"same",PracticeKind.Sexual,1));
        Assert.Equal(5,other.Plan.PracticeExperience);
        Assert.Equal(new[]{5},otherGateway.Calls);
    }

    [Fact]
    public void PracticeCapacityDateRolloverRecentLimitAndReloadAreBoundedAndSafe()
    {
        var config=EnabledConfig();
        var gateway=new B53FakeSkillGateway();
        var (session,_)=Host();
        for(int player=0;player<CodexSaveStateCodec.MaximumPracticeStates;player++)
        {
            var result=Run(session,gateway,config,PracticeInput("p"+player,1,"cap-"+player,PracticeKind.Asexual,1));
            Assert.Equal(ProgressionPlanStatus.Prepared,result.Plan.Status);
        }
        string full=CodexSaveStateCodec.Encode(session.State!);
        int callsBefore=gateway.Calls.Count;
        var overflow=Run(session,gateway,config,PracticeInput("extra",1,"cap-extra",PracticeKind.Asexual,1));
        Assert.Equal(ProgressionPlanStatus.LimitReached,overflow.Plan.Status);
        Assert.Equal("practice_state_limit",overflow.Plan.Error);
        Assert.Equal(callsBefore,gateway.Calls.Count);
        Assert.Equal(full,CodexSaveStateCodec.Encode(session.State!));
        int callsBeforeResearch=gateway.Calls.Count;
        var researchAlongside=Run(session,gateway,config,PracticeInput("extra",1,"cap-extra-fact",
            PracticeKind.Asexual,1,facts:new[]
            {
                new ResearchFact(ResearchKind.Species,ContributionIdentity.SpeciesReference("sp.capacity","schema",1))
            }));
        Assert.Equal(ProgressionPlanStatus.Prepared,researchAlongside.Plan.Status);
        Assert.Equal("practice_state_limit",researchAlongside.Plan.Error);
        Assert.Single(researchAlongside.Plan.NewAwards);
        Assert.Equal(0,researchAlongside.Plan.PracticeExperience);
        Assert.Equal(callsBeforeResearch+1,gateway.Calls.Count);
        Assert.Equal(25,gateway.Calls[^1]);
        Assert.Equal(CodexSaveStateCodec.MaximumPracticeStates,session.State!.PracticeStates.Count);
        Assert.Single(session.State.ResearchAwards);
        var existingAgain=Run(session,gateway,config,PracticeInput("p0",1,"cap-p0-next",PracticeKind.Sexual,1));
        Assert.Equal(ProgressionPlanStatus.Prepared,existingAgain.Plan.Status);

        var (capSession,_)=Host();
        var capGateway=new B53FakeSkillGateway();
        for(int index=0;index<CodexSaveStateCodec.MaximumRecentPracticeEvents;index++)
        {
            var result=Run(capSession,capGateway,config,PracticeInput("1001",2,"recent-"+index,PracticeKind.Asexual,1));
            Assert.Equal(ProgressionPlanStatus.Prepared,result.Plan.Status);
        }
        int capCalls=capGateway.Calls.Count;
        string capBefore=CodexSaveStateCodec.Encode(capSession.State!);
        var recentOverflow=Run(capSession,capGateway,config,PracticeInput("1001",2,"recent-overflow",PracticeKind.Asexual,1));
        Assert.Equal(ProgressionPlanStatus.LimitReached,recentOverflow.Plan.Status);
        Assert.Equal("practice_event_limit",recentOverflow.Plan.Error);
        Assert.Equal(capCalls,capGateway.Calls.Count);
        Assert.Equal(capBefore,CodexSaveStateCodec.Encode(capSession.State!));
        // Day rollover prunes expired accumulators/recent events, never research awards.
        var day2=Run(capSession,capGateway,config,PracticeInput("1001",3,"day2",PracticeKind.Asexual,1));
        Assert.Equal(ProgressionPlanStatus.Prepared,day2.Plan.Status);
        Assert.Single(capSession.State!.PracticeStates);
        Assert.Equal(3,capSession.State.PracticeStates[0].GameDay);
        Assert.Single(capSession.State.RecentPracticeEvents);
        // Replaying an old-day event after cleanup cannot re-award.
        int day2Calls=capGateway.Calls.Count;
        var oldDay=Run(capSession,capGateway,config,PracticeInput("1001",3,"recent-0",PracticeKind.Asexual,1,eventDay:2));
        Assert.Equal(ProgressionPlanStatus.NoChange,oldDay.Plan.Status);
        Assert.Equal(day2Calls,capGateway.Calls.Count);

        // Reload preserves pending fractional units and event idempotency.
        var (reloadSession,_)=Host();
        var reloadGateway=new B53FakeSkillGateway();
        Run(reloadSession,reloadGateway,config,PracticeInput("1001",7,"before-reload",PracticeKind.Asexual,51));
        Assert.Equal(50,Assert.Single(reloadSession.State!.PracticeStates).PendingUnits);
        string encoded=CodexSaveStateCodec.Encode(reloadSession.State);
        Assert.True(CodexSaveStateCodec.TryDecode(encoded,out var decoded));
        var (continuedSession,_)=Host(decoded);
        var continuedGateway=new B53FakeSkillGateway();
        var duplicateAfterReload=Run(continuedSession,continuedGateway,config,
            PracticeInput("1001",7,"before-reload",PracticeKind.Asexual,1));
        Assert.Equal(ProgressionPlanStatus.NoChange,duplicateAfterReload.Plan.Status);
        Assert.Empty(continuedGateway.Calls);
        var afterReload=Run(continuedSession,continuedGateway,config,PracticeInput("1001",7,"after-reload",PracticeKind.Asexual,1));
        Assert.Equal(1,afterReload.Plan.PracticeExperience); // 50 carried units + 50 new units = 1 XP, no up-rounding
        Assert.Equal(0,Assert.Single(continuedSession.State!.PracticeStates).PendingUnits);
        Assert.Equal(52,Assert.Single(continuedSession.State.PracticeStates).BaseAccumulated);
    }

    [Fact]
    public void DailyPracticeCapStopsBaseAtConfiguredLimitButKeepsIdempotency()
    {
        var config=EnabledConfig();
        config.Practice.DailyBaseCap=60;
        var (session,_)=Host();
        var gateway=new B53FakeSkillGateway();
        var first=Run(session,gateway,config,PracticeInput("1001",1,"cap1",PracticeKind.Sexual,10)); // base 50 => 50 XP
        Assert.Equal(50,first.Plan.PracticeExperience);
        var second=Run(session,gateway,config,PracticeInput("1001",1,"cap2",PracticeKind.Sexual,4)); // +10 base at 50% => 5 XP (cap 60)
        Assert.Equal(5,second.Plan.PracticeExperience);
        Assert.Equal(60,Assert.Single(session.State!.PracticeStates).BaseAccumulated);
        string before=CodexSaveStateCodec.Encode(session.State!);
        var third=Run(session,gateway,config,PracticeInput("1001",1,"cap3",PracticeKind.Sexual,100));
        Assert.Equal(ProgressionPlanStatus.NoChange,third.Plan.Status);
        Assert.Equal(before,CodexSaveStateCodec.Encode(session.State!));
        Assert.Equal(new[]{50,5},gateway.Calls);
    }

    [Fact]
    public void EventReaderResolvesVerifiedOwnersAndExtractsOnlyRealResearchAndPracticeOutcomes()
    {
        Assert.Equal(Owner,ProgressionEventReader.ResolveOwner(Owner,"{}"));
        Assert.Null(ProgressionEventReader.ResolveOwner(null,"{}"));
        Assert.Null(ProgressionEventReader.ResolveOwner(Owner,BatchStartPayload(OtherOwner,"batch-x")));
        Assert.Null(ProgressionEventReader.ResolveOwner(Owner,
            JsonSerializer.Serialize(new
            {
                Plan=new
                {
                    Changes=new[]
                    {
                        Change("a","a","player:"+Owner,"0"),
                        Change("b","b","player:"+OtherOwner,"1")
                    }
                }
            })));
        Assert.Equal(Owner,ProgressionEventReader.ResolveOwner(Owner,BatchStartPayload(Owner,"batch-ok")));

        var env=new B4PredictionEnv();
        var record1=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var record2=env.Record(("A",new[]{"a","a"}),("B",new[]{"b","b"}));
        var lookup=B2TestSupport.TrackMaterial(env.Core,record1,"out-1",1,"b53-events");
        var out2=B2TestSupport.TrackMaterial(env.Core,record2,"out-2",1,"b53-events");
        TrackedMaterial? Find(string? id)=>id=="out-1"?lookup:id=="out-2"?out2:null;
        var batchInput=ProgressionEventReader.Read(CodexKnowledgeEvents.BreedingStartEventType,"batch-1",
            BatchStartPayload(Owner,"batch-1"),"tx-batch",0,Owner,3,3,KnowledgeEventResult.Empty,Find,
            env.Catalog,env.Core.Query,_=>new[]{"out-1","out-2"});
        Assert.NotNull(batchInput);
        Assert.Equal(Owner,batchInput!.OwnerPlayerId);
        Assert.Equal(2,batchInput.Practice!.Count);
        Assert.Equal(PracticeKind.Sexual,batchInput.Practice.Kind);
        Assert.Equal(2,batchInput.Facts.Count(fact=>fact.Kind==ResearchKind.Structure));
        var missingBatch=ProgressionEventReader.Read(CodexKnowledgeEvents.BreedingStartEventType,"batch-1",
            BatchStartPayload(Owner,"batch-1"),"tx-batch-2",0,Owner,3,3,KnowledgeEventResult.Empty,Find,
            env.Catalog,env.Core.Query,_=>null);
        Assert.NotNull(missingBatch);
        Assert.Null(missingBatch!.Practice);
        Assert.Empty(missingBatch.Facts);

        var nursery=ProgressionEventReader.Read(CodexKnowledgeEvents.NurseryEventType,"harvest-1",
            NurseryPayload(Owner,"harvest-1",("seedling-1","1"),("seedling-2","2")),"tx-nursery",0,Owner,2,2,
            KnowledgeEventResult.Empty,Find,env.Catalog,env.Core.Query,null);
        Assert.NotNull(nursery);
        Assert.Equal(2,nursery!.Practice!.Count);
        Assert.Equal(PracticeKind.Nursery,nursery.Practice.Kind);
        var timedPayload=JsonSerializer.Serialize(new
        {
            BatchId="nursery-batch",RuleId="host.breeding.nursery",SourceMaterialId="harvest-1",
            Plan=new {Changes=new[]{"seedling-1","seedling-2"}.Select(id=>new
            {
                Before=(object?)null,After=new
                {
                    Address=new {ContainerId="breeding",SlotId=id},
                    MaterialId=id,Quantity=1
                }
            }).ToArray()}
        });
        var timedNursery=ProgressionEventReader.Read(CodexKnowledgeEvents.NurseryEventType,"harvest-1",
            timedPayload,"tx-nursery-timed",0,Owner,2,2,KnowledgeEventResult.Empty,Find,
            env.Catalog,env.Core.Query,null);
        Assert.NotNull(timedNursery);
        Assert.Equal(PracticeKind.Nursery,timedNursery!.Practice!.Kind);
        Assert.Equal(2,timedNursery.Practice.Count);
        Assert.Null(ProgressionEventReader.Read(CodexKnowledgeEvents.NurseryEventType,"harvest-1",
            NurseryPayload(Owner,"harvest-1",("seedling-1","1")),"tx-nursery",0,OtherOwner,2,2,
            KnowledgeEventResult.Empty,Find,env.Catalog,env.Core.Query,null));

        var clonal=ProgressionEventReader.Read(GeneticEventTypes.ClonalPropagated,"clone-1",
            ClonalPayload(3,"clone-1"),"tx-clone",0,Owner,2,2,KnowledgeEventResult.Empty,Find,env.Catalog,
            env.Core.Query,null);
        Assert.NotNull(clonal);
        Assert.Equal(3,clonal!.Practice!.Count);
        Assert.Equal(PracticeKind.Asexual,clonal.Practice.Kind);

        long cycle=4;
        string sexualId=PollinationOffspringRegistration.MaterialId("plant-1",cycle);
        var offspring=B2TestSupport.TrackMaterial(env.Core,record1,sexualId,1,"b53-events");
        TrackedMaterial? FindHarvest(string? id)=>id==sexualId?offspring:null;
        var harvest=ProgressionEventReader.Read(GeneticEventTypes.Harvest,"plant-1",
            HarvestPayload(cycle,"harvest-a",sexualId),"tx-harvest",0,Owner,5,5,KnowledgeEventResult.Empty,
            FindHarvest,env.Catalog,env.Core.Query,null);
        Assert.NotNull(harvest);
        Assert.Equal(1,harvest!.Practice!.Count);
        Assert.Equal(PracticeKind.Sexual,harvest.Practice.Kind);
        Assert.Single(harvest.Facts,fact=>fact.Kind==ResearchKind.Structure);

        var (official,officialCatalog)=B2TestSupport.LoadOfficial();
        var hostSession=new CodexSession();
        var hostState=new CodexSaveState();
        hostSession.LoadHost(hostState,true,"b53-mutation");
        var parsnipRecord=official.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip"));
        var parsnip=B2TestSupport.TrackMaterial(official,parsnipRecord,"plant-mut",1,"b53-mutation");
        var mutation=officialCatalog.Mutations.First(item=>item.TriggerId=="stardew.maturity"&&
            item.Schema.Id==BaseOfficialContent.SchemaId);
        string maturePayload=MaturityPayload(mutation.TriggerId,mutation.Id,mutation.LocusId,mutation.From,mutation.To);
        TrackedMaterial? FindMutation(string? id)=>id=="plant-mut"?parsnip:null;
        var knowledge=CodexKnowledgeEvents.ProcessDetailed(hostSession,officialCatalog,official.Query,
            FindMutation,GeneticEventTypes.Maturity,"plant-mut",maturePayload);
        Assert.True(knowledge.Changed);
        Assert.Contains(knowledge.ResearchFacts,fact=>fact.Kind==ResearchKind.Species);
        Assert.Contains(knowledge.ResearchFacts,fact=>fact.Kind==ResearchKind.Trait);
        var matureInput=ProgressionEventReader.Read(GeneticEventTypes.Maturity,"plant-mut",maturePayload,
            "tx-maturity",0,Owner,6,6,knowledge,FindMutation,officialCatalog,official.Query,null);
        Assert.NotNull(matureInput);
        Assert.True(matureInput!.Facts.Any(fact=>fact.Kind==ResearchKind.RareMutation&&
            fact.FactKey.Contains(mutation.Id,StringComparison.Ordinal)),
            $"payload={maturePayload}; facts={string.Join(";",matureInput.Facts.Select(fact=>fact.Kind+":"+fact.FactKey))}");
        Assert.Contains(matureInput.Facts,fact=>fact.Kind==ResearchKind.Structure);
        Assert.Null(matureInput.Practice);

        string forgedPayload=MaturityPayload(mutation.TriggerId,"forged.rule",mutation.LocusId,mutation.From,mutation.To);
        var forged=ProgressionEventReader.Read(GeneticEventTypes.Maturity,"plant-mut",forgedPayload,"tx-forged",
            0,Owner,6,6,KnowledgeEventResult.Empty,FindMutation,officialCatalog,official.Query,null);
        Assert.NotNull(forged);
        Assert.DoesNotContain(forged!.Facts,fact=>fact.Kind==ResearchKind.RareMutation);
    }

    [Fact]
    public void KnowledgeEventsExposeFactsOnlyForRealNewDiscoveriesNotHoverOrderOrLegacy()
    {
        var env=new B4PredictionEnv();
        var record=env.Record(("A",new[]{"a","a"}),("B",new[]{"b","b"}));
        var tracked=B2TestSupport.TrackMaterial(env.Core,record,"plant-1",1,"b53-know");
        TrackedMaterial? Find(string? id)=>id=="plant-1"?tracked:null;

        var hoverState=new CodexSaveState();
        var hoverSession=new CodexSession();
        hoverSession.LoadHost(hoverState,true,"hover");
        Assert.Equal(CodexMutationResult.Applied,
            hoverSession.ObserveMaterial(tracked,ObserveMode.Observe,env.Catalog,env.Core.Query));
        Assert.Empty(hoverState.ResearchAwards);
        Assert.Empty(hoverState.PracticeStates);

        var freshState=new CodexSaveState();
        var freshSession=new CodexSession();
        freshSession.LoadHost(freshState,true,"fresh");
        var first=CodexKnowledgeEvents.ProcessDetailed(freshSession,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.Planting,"plant-1","{}");
        Assert.True(first.Changed);
        Assert.Contains(first.ResearchFacts,fact=>fact.Kind==ResearchKind.Species);
        Assert.DoesNotContain(first.ResearchFacts,fact=>fact.Kind==ResearchKind.Trait);
        var second=CodexKnowledgeEvents.ProcessDetailed(freshSession,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.Planting,"plant-1","{}");
        Assert.False(second.Changed);
        Assert.Empty(second.ResearchFacts);
        var mature=CodexKnowledgeEvents.ProcessDetailed(freshSession,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.Maturity,"plant-1","{}");
        Assert.False(mature.Changed);
        Assert.Empty(mature.ResearchFacts);
        var otherRecord=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","B"}));
        var otherTracked=B2TestSupport.TrackMaterial(env.Core,otherRecord,"plant-2",1,"b53-know");
        var other=CodexKnowledgeEvents.ProcessDetailed(freshSession,env.Catalog,env.Core.Query,
            id=>id=="plant-2"?otherTracked:null,GeneticEventTypes.Planting,"plant-2","{}");
        Assert.True(other.Changed);
        Assert.Contains(other.ResearchFacts,fact=>fact.Kind==ResearchKind.Trait);
        Assert.DoesNotContain(other.ResearchFacts,fact=>fact.Kind==ResearchKind.Species);
        Assert.Empty(freshState.ResearchAwards);
        Assert.Empty(freshState.Contributions);
        Assert.Empty(freshState.Detections);
        // R05：普通难度事件观察同步掌握基因型与等位基因；科研事实仍仅由真实新增发现产生。
        Assert.Equal(2,freshState.Genotypes.Count);
        Assert.NotEmpty(freshState.Alleles);
        Assert.Empty(freshState.ResearchAwards);
        Assert.Empty(freshState.Contributions);

        var encounterState=new CodexSaveState();
        encounterState.Species.Add(new SpeciesKnowledgeEntry
        {
            SpeciesId=B4PredictionEnv.SpeciesId,SchemaId=B4PredictionEnv.SchemaId,SchemaVersion=1,
            Level=KnowledgeLevel.Encountered
        });
        var encounterSession=new CodexSession();
        encounterSession.LoadHost(encounterState,true,"encounter");
        var encounter=CodexKnowledgeEvents.ProcessDetailed(encounterSession,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.Planting,"plant-1","{}");
        Assert.Contains(encounter.ResearchFacts,fact=>fact.Kind==ResearchKind.Species);

        var legacyState=new CodexSaveState();
        legacyState.Species.Add(new SpeciesKnowledgeEntry
        {
            SpeciesId=B4PredictionEnv.SpeciesId,SchemaId=B4PredictionEnv.SchemaId,SchemaVersion=1,
            Level=KnowledgeLevel.Observed
        });
        var legacySession=new CodexSession();
        legacySession.LoadHost(legacyState,true,"legacy");
        var legacy=CodexKnowledgeEvents.ProcessDetailed(legacySession,env.Catalog,env.Core.Query,Find,
            GeneticEventTypes.Planting,"plant-1","{}");
        // A legacy save may still learn newly observed ploidy, but never retroactively earns species/trait research facts.
        Assert.Empty(legacy.ResearchFacts);
    }

    [Fact]
    public void PersistenceMigrationCorruptionAndGuestPrivacyCoverProgressionExtension()
    {
        const string legacyV1="{\"Version\":1,\"Difficulty\":\"Normal\",\"Species\":[{\"SpeciesId\":\"sp.parsnip\",\"SchemaId\":\"schema.standard\",\"SchemaVersion\":1,\"Level\":\"Observed\",\"ObservedPloidies\":[2]}],\"Traits\":[],\"Alleles\":[],\"Genotypes\":[],\"Detections\":[]}";
        var store=new Dictionary<string,string>(StringComparer.Ordinal)
        {
            [CodexSaveMigration.LegacySaveDataKey]=legacyV1
        };
        var migrated=CodexSaveMigration.Load(
            ()=>store.TryGetValue(CodexSaveMigration.CurrentSaveDataKey,out var value)?value:null,
            ()=>store.TryGetValue(CodexSaveMigration.LegacySaveDataKey,out var value)?value:null,
            encoded=>store[CodexSaveMigration.CurrentSaveDataKey]=encoded,
            ()=>store.TryGetValue(CodexSaveMigration.CurrentSaveDataKey,out var value)?value:null);
        Assert.Equal(CodexLoadStatus.Migrated,migrated.Status);
        Assert.True(migrated.Writable);
        Assert.Empty(migrated.State.ResearchAwards);
        Assert.Empty(migrated.State.PracticeStates);
        Assert.Empty(migrated.State.RecentPracticeEvents);

        const string oldV2="{\"Version\":2,\"Difficulty\":\"Normal\",\"Species\":[],\"Traits\":[],\"Alleles\":[],\"Genotypes\":[],\"Detections\":[],\"Contributions\":[]}";
        Assert.True(CodexSaveStateCodec.TryDecode(oldV2,out var decodedOld));
        Assert.Empty(decodedOld!.ResearchAwards);
        Assert.Empty(decodedOld.PracticeStates);
        Assert.Empty(decodedOld.RecentPracticeEvents);
        string encodedOld=CodexSaveStateCodec.Encode(decodedOld);
        Assert.True(CodexSaveStateCodec.TryDecode(encodedOld,out var roundTrip));
        Assert.Equal(encodedOld,CodexSaveStateCodec.Encode(roundTrip!));

        var badStore=new Dictionary<string,string>(StringComparer.Ordinal)
        {
            [CodexSaveMigration.LegacySaveDataKey]=legacyV1,
            [CodexSaveMigration.CurrentSaveDataKey]=oldV2
        };
        int writes=0;
        var invalid=CodexSaveMigration.Load(
            ()=>badStore[CodexSaveMigration.CurrentSaveDataKey],
            ()=>badStore[CodexSaveMigration.LegacySaveDataKey],
            encoded=>{writes++;badStore[CodexSaveMigration.CurrentSaveDataKey]=encoded;},
            ()=>badStore[CodexSaveMigration.CurrentSaveDataKey]);
        Assert.Equal(CodexLoadStatus.LoadedCurrent,invalid.Status);
        // Corrupt progression field in current v2 fails closed and never overwrites.
        var corruptedStates=new[]
        {
            oldV2.Replace("\"Contributions\":[]","\"Contributions\":[],\"ResearchAwards\":[{\"AwardId\":\"a\",\"PlayerId\":\"1\",\"Kind\":\"Nope\",\"FactKey\":\"f\",\"GameDay\":1,\"RewardState\":\"Unsettled\"}]",StringComparison.Ordinal),
            oldV2.Replace("\"Contributions\":[]","\"Contributions\":[],\"PracticeStates\":[{\"PlayerId\":\"1\",\"GameDay\":1,\"BaseAccumulated\":5,\"PendingUnits\":100}]",StringComparison.Ordinal),
            oldV2.Replace("\"Contributions\":[]","\"Contributions\":[],\"RecentPracticeEvents\":[{\"EventId\":\"e\",\"PlayerId\":\"1\",\"GameDay\":-1}]",StringComparison.Ordinal),
            oldV2.Replace("\"Contributions\":[]","\"Contributions\":[],\"ResearchAwards\":[{\"AwardId\":\"a\",\"PlayerId\":\"1\",\"Kind\":\"Species\",\"FactKey\":\"f\",\"GameDay\":1,\"RewardState\":\"Unsettled\",\"Future\":1}]",StringComparison.Ordinal),
            oldV2.Replace("\"Contributions\":[]","\"Contributions\":[],\"ResearchAwards\":null",StringComparison.Ordinal)
        };
        foreach(var corrupted in corruptedStates)
        {
            Assert.False(CodexSaveStateCodec.TryDecode(corrupted,out _));
            var corruptStore=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                [CodexSaveMigration.CurrentSaveDataKey]=corrupted,
                [CodexSaveMigration.LegacySaveDataKey]=legacyV1
            };
            int corruptWrites=0;
            var result=CodexSaveMigration.Load(
                ()=>corruptStore[CodexSaveMigration.CurrentSaveDataKey],
                ()=>corruptStore[CodexSaveMigration.LegacySaveDataKey],
                _=>corruptWrites++,
                ()=>corruptStore[CodexSaveMigration.CurrentSaveDataKey]);
            Assert.Equal(CodexLoadStatus.CurrentInvalid,result.Status);
            Assert.False(result.Writable);
            Assert.Equal(0,corruptWrites);
            Assert.Equal(corrupted,corruptStore[CodexSaveMigration.CurrentSaveDataKey]);
            Assert.Equal(legacyV1,corruptStore[CodexSaveMigration.LegacySaveDataKey]);
        }

        var duplicateFactState=new CodexSaveState();
        duplicateFactState.ResearchAwards.Add(new ResearchAwardRecord
        {
            AwardId="award-a",PlayerId=Owner,Kind=ResearchKind.Species,FactKey="fact-same",GameDay=1,
            RewardState=ResearchRewardState.Granted
        });
        duplicateFactState.ResearchAwards.Add(new ResearchAwardRecord
        {
            AwardId="award-b",PlayerId=OtherOwner,Kind=ResearchKind.Species,FactKey="fact-same",GameDay=2,
            RewardState=ResearchRewardState.Unsettled
        });
        Assert.Throws<InvalidOperationException>(()=>CodexSaveStateCodec.Encode(duplicateFactState));

        var (host,_)=Host();
        var config=EnabledConfig();
        var gateway=new B53FakeSkillGateway();
        Run(host,gateway,config,PracticeInput(Owner,2,"event-persist",PracticeKind.Sexual,11,
            facts:new[]{new ResearchFact(ResearchKind.Species,ContributionIdentity.SpeciesReference("sp.persist","schema",1))}));
        Assert.Equal(77,Assert.Single(gateway.Calls)); // species 25 + practice 52 (base 55 => 50 + 2.5 floor)
        string awardId=host.State!.ResearchAwards[0].AwardId;
        string factKey=host.State.ResearchAwards[0].FactKey;
        string practiceEventId=host.State.RecentPracticeEvents[0].EventId;
        var snapshot=host.CreateHostSnapshot();
        Assert.NotNull(snapshot);
        Assert.DoesNotContain(awardId,snapshot!.StateJson,StringComparison.Ordinal);
        Assert.DoesNotContain(factKey,snapshot.StateJson,StringComparison.Ordinal);
        Assert.DoesNotContain(practiceEventId,snapshot.StateJson,StringComparison.Ordinal);
        Assert.Contains("\"ResearchAwards\":[]",snapshot.StateJson,StringComparison.Ordinal);
        Assert.Contains("\"PracticeStates\":[]",snapshot.StateJson,StringComparison.Ordinal);
        Assert.Contains("\"RecentPracticeEvents\":[]",snapshot.StateJson,StringComparison.Ordinal);
        var guest=new CodexSession();
        guest.LoadGuest();
        Assert.Equal(CodexMutationResult.Applied,guest.ApplyGuestSnapshot(snapshot));
        Assert.Empty(guest.State!.ResearchAwards);
        Assert.Empty(guest.State.PracticeStates);
        Assert.Empty(guest.State.RecentPracticeEvents);
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,
            guest.TryApplyProgression(guest.State));
        Assert.False(guest.MarkResearchSettlementOutcome(new[]{awardId},true));

        Assert.True(CodexSaveStateCodec.TryDecode(CodexSaveStateCodec.Encode(host.State),out var reloaded));
        Assert.Single(reloaded!.ResearchAwards);
        Assert.Equal(ResearchRewardState.Granted,reloaded.ResearchAwards[0].RewardState);
        Assert.Single(reloaded.PracticeStates);
        Assert.Equal(55,reloaded.PracticeStates[0].BaseAccumulated); // sexual 11*5=55
        Assert.Equal(50,reloaded.PracticeStates[0].PendingUnits);
        Assert.Single(reloaded.RecentPracticeEvents);
    }

    [Fact]
    public void ProfessionEffectsWireResearcherAndSelectionExpertAndKeepUnsafeEffectsInactive()
    {
        var effects=GeneticsSkillConfig.Default().Effects;
        Assert.Equal(31,GeneticsProfessionEffects.ResolveResearchExperience(25,effects,true));
        Assert.Equal(50,GeneticsProfessionEffects.ResolveResearchExperience(40,effects,true));
        Assert.Equal(25,GeneticsProfessionEffects.ResolveResearchExperience(25,effects,false));
        Assert.Equal(125,GeneticsProfessionEffects.ResolveResearchExperience(100,effects,true));
        var invalid=GeneticsSkillConfig.Default();
        invalid.Effects.ResearcherResearchExperienceBonusPercent=101;
        Assert.Equal(25,GeneticsProfessionEffects.ResolveResearchExperience(25,invalid.Effects,true));
        Assert.Equal(15,GeneticsProfessionEffects.ResolveBatchCapacity(10,effects,true));
        Assert.Equal(10,GeneticsProfessionEffects.ResolveBatchCapacity(10,effects,false));
        Assert.Equal(100,GeneticsProfessionEffects.ResolveBatchCapacity(80,effects,true));
        Assert.Equal(12,GeneticsProfessionEffects.ResolveBatchCapacity(10,effects,true,12));
        Assert.Equal(10,GeneticsProfessionEffects.ResolveBatchCapacity(10,invalid.Effects,true));
        Assert.Equal(0.75,effects.TraditionalBreedingCostMultiplier);
        Assert.Equal(1.25,effects.PropagationEfficiencyMultiplier);
        Assert.Equal(0.8,effects.NurseryResourceCostMultiplier);
        Assert.Equal(0.75,effects.GeneEngineeringCostMultiplier);
        Assert.Equal(1.0,effects.GeneticAnalysisEfficiencyMultiplier);

        var env=new B4PredictionEnv();
        var parent=B2TestSupport.TrackMaterial(env.Core,env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"})),
            "parent-many",15,"b53-cap");
        var items=new[]
        {
            B4ViewModelHarness.Item(0,"Seedling Pair",15,false,true,"parent-many",parent,
                qualifiedItemId:"(O)DemoB4Seedling")
        };
        var harness=new B4ViewModelHarness(env,null,items);
        harness.BatchCapacityResolver=baseMax=>GeneticsProfessionEffects.ResolveBatchCapacity(baseMax,effects,true);
        var vm=harness.Vm;
        vm.SelectPage(vm.Pages[1]);
        vm.SelectFirst(vm.Entries.Single(item=>item.Item.SlotIndex==0));
        vm.BatchQuantity=99;
        Assert.Equal(15,vm.BatchQuantity);
        Assert.Contains("15",vm.MaxAttemptsPreview);
        vm.StartBatch();
        Assert.Equal(15,harness.Operations.Requests.Last().Quantity);
        Assert.Equal(HostBreedingAction.StartSelfBatch,harness.Operations.Requests.Last().Action);

        var plainHarness=new B4ViewModelHarness(env,null,items);
        var plainVm=plainHarness.Vm;
        plainVm.SelectPage(plainVm.Pages[1]);
        plainVm.SelectFirst(plainVm.Entries.Single(item=>item.Item.SlotIndex==0));
        plainVm.BatchQuantity=99;
        Assert.Equal(10,plainVm.BatchQuantity);
    }

    [Fact]
    public void TechnologyUnlocksAreConfigurableSafeAtZeroAndNeverRevokeOldRecipeKnowledge()
    {
        var enabled=EnabledConfig();
        var disabled=ProgressionConfig.Default();
        Assert.True(TechnologyUnlockResolver.ShouldLearnWorkbenchRecipe(false,disabled,0,false));
        Assert.False(TechnologyUnlockResolver.ShouldLearnWorkbenchRecipe(false,enabled,0,true));
        Assert.True(TechnologyUnlockResolver.ShouldLearnWorkbenchRecipe(false,enabled,1,true));
        Assert.True(TechnologyUnlockResolver.ShouldLearnWorkbenchRecipe(true,enabled,0,true));
        Assert.Equal(0,TechnologyUnlockResolver.EffectiveWorkbenchUnlockLevel(enabled,false));
        Assert.Equal(1,TechnologyUnlockResolver.EffectiveWorkbenchUnlockLevel(enabled,true));
        var custom=EnabledConfig();
        custom.Technology.BreedingWorkbench=2;
        custom.Technology.ArtificialHybridization=3;
        custom.Technology.GeneBankRecipe=4;
        custom.Technology.VarietyResearch=4;
        Assert.True(custom.Valid());
        Assert.Equal(3,TechnologyUnlockResolver.EffectiveWorkbenchUnlockLevel(custom,true));
        Assert.False(TechnologyUnlockResolver.ShouldLearnWorkbenchRecipe(false,custom,2,true));
        Assert.True(TechnologyUnlockResolver.ShouldLearnWorkbenchRecipe(false,custom,3,true));
        var standard=EnabledConfig();
        Assert.True(TechnologyUnlockResolver.IsConfiguredUnlocked(standard.Technology,TechnologyKey.GeneBankRecipe,2));
        Assert.False(TechnologyUnlockResolver.IsConfiguredUnlocked(standard.Technology,TechnologyKey.GeneBankRecipe,1));
        Assert.True(TechnologyUnlockResolver.IsConfiguredUnlocked(standard.Technology,TechnologyKey.ProfessionTier1,5));
        Assert.True(TechnologyUnlockResolver.IsConfiguredUnlocked(standard.Technology,TechnologyKey.ProfessionTier2,10));
        foreach(var difficulty in GeneticsVisibility.All)
        {
            var state=new CodexSaveState {Difficulty=difficulty};
            Assert.Equal(difficulty==ResearchDifficulty.Hardcore,state.Difficulty==ResearchDifficulty.Hardcore);
            Assert.Equal(0,TechnologyUnlockResolver.EffectiveWorkbenchUnlockLevel(disabled,false));
            Assert.True(TechnologyUnlockResolver.ShouldLearnWorkbenchRecipe(false,disabled,0,false));
        }

        // Zero-level growth path: ordinary gameplay research XP without workbench reaches level 1 (100 XP).
        var config=EnabledConfig();
        var (session,_)=Host();
        var gateway=new B53FakeSkillGateway();
        var first=Run(session,gateway,config,FactsInput(Owner,1,
            new ResearchFact(ResearchKind.Species,ContributionIdentity.SpeciesReference("sp.one","schema",1)),
            new ResearchFact(ResearchKind.Trait,ContributionIdentity.TraitReference("sp.one","schema",1,"effect.a"))));
        var second=Run(session,gateway,config,FactsInput(Owner,1,
            new ResearchFact(ResearchKind.Species,ContributionIdentity.SpeciesReference("sp.two","schema",1)),
            new ResearchFact(ResearchKind.Trait,ContributionIdentity.TraitReference("sp.two","schema",1,"effect.b"))));
        int totalXp=gateway.Calls.Sum();
        Assert.Equal(130,totalXp);
        var curve=GeneticsSkillConfig.Default().ExperienceCurve;
        int level=0;
        while(level<curve.Count&&totalXp>=curve[level])level++;
        Assert.Equal(1,level);
        Assert.True(TechnologyUnlockResolver.ShouldLearnWorkbenchRecipe(false,config,level,true));
        Assert.False(TechnologyUnlockResolver.ShouldLearnWorkbenchRecipe(false,config,0,true));
        Assert.Equal(4,first.Plan.NewAwards.Count+second.Plan.NewAwards.Count);
    }

    [Fact]
    public void UnknownSkillLevelPreservesNativeRecipeKnowledgeWithoutAuthorizingTechnology()
    {
        var config=ProgressionConfig.Default();
        foreach(int? unknown in new int?[]{null,-1,11})
        {
            foreach(int required in new[]{0,1,5})
            {
                Assert.Equal(RecipeKnowledgeChange.None,
                    TechnologyUnlockResolver.ResolveRecipeKnowledge(false,unknown,required));
                Assert.Equal(RecipeKnowledgeChange.None,
                    TechnologyUnlockResolver.ResolveRecipeKnowledge(true,unknown,required));
            }
            Assert.False(TechnologyUnlockResolver.IsWorkbenchUnlocked(config,unknown));
            Assert.False(TechnologyUnlockResolver.IsGeneEngineeringBasicUnlocked(config,unknown));
        }
        Assert.Equal(RecipeKnowledgeChange.Learn,TechnologyUnlockResolver.ResolveRecipeKnowledge(false,1,1));
        Assert.Equal(RecipeKnowledgeChange.None,TechnologyUnlockResolver.ResolveRecipeKnowledge(true,1,1));
        Assert.Equal(RecipeKnowledgeChange.Remove,TechnologyUnlockResolver.ResolveRecipeKnowledge(true,0,1));
        Assert.Equal(RecipeKnowledgeChange.Remove,TechnologyUnlockResolver.ResolveRecipeKnowledge(true,4,5));
        Assert.Equal(RecipeKnowledgeChange.Learn,TechnologyUnlockResolver.ResolveRecipeKnowledge(false,5,5));
        Assert.Equal(RecipeKnowledgeChange.None,TechnologyUnlockResolver.ResolveRecipeKnowledge(true,5,5));
    }

    [Fact]
    public void AuthoritativeExperienceLevelFallbackRequiresCompleteValidCurve()
    {
        var curve=GeneticsSkillConfig.Default().ExperienceCurve;
        Assert.Equal<int?>(0,SkillProgressSnapshot.LevelFromExperience(99,curve));
        Assert.Equal<int?>(1,SkillProgressSnapshot.LevelFromExperience(100,curve));
        Assert.Equal<int?>(1,SkillProgressSnapshot.LevelFromExperience(215,curve));
        Assert.Equal<int?>(2,SkillProgressSnapshot.LevelFromExperience(380,curve));
        Assert.Equal<int?>(5,SkillProgressSnapshot.LevelFromExperience(2150,curve));
        Assert.Equal<int?>(10,SkillProgressSnapshot.LevelFromExperience(int.MaxValue,curve));
        Assert.Null(SkillProgressSnapshot.LevelFromExperience(-1,curve));
        Assert.Null(SkillProgressSnapshot.LevelFromExperience(215,null));
        Assert.Null(SkillProgressSnapshot.LevelFromExperience(215,curve.Take(9).ToArray()));
        var invalid=curve.ToArray();
        invalid[9]=invalid[8]; // 即使 XP 尚未到此处，完整曲线非法也不得授予任何技术。
        Assert.Null(SkillProgressSnapshot.LevelFromExperience(215,invalid));
    }

    [Fact]
    public void TechnologyPermissionsUseIndependentAuthoritativeLevelAndRecipeRepairPreservesUnknown()
    {
        string root=B2TestSupport.RepoRoot();
        string folder=Path.Combine(root,"StardewGenetics.Base");
        string entry=File.ReadAllText(Path.Combine(folder,"ModEntry.cs"));
        string adapter=File.ReadAllText(Path.Combine(folder,"Gameplay","SpaceCoreGeneticsSkillAdapter.cs"));
        string content=File.ReadAllText(Path.Combine(folder,"Gameplay","WorkbenchContent.cs"));
        string runtime=File.ReadAllText(Path.Combine(folder,"BreedingRuntime.cs"));
        Assert.Contains("GetApi<ISpaceCoreSkillProgressApi>(SpaceCoreModId)",adapter,StringComparison.Ordinal);
        Assert.Contains("progressApi.GetLevelForCustomSkill",adapter,StringComparison.Ordinal);
        Assert.Contains("SkillProgressSnapshot.LevelFromExperience",adapter,StringComparison.Ordinal);
        Assert.Contains("skillRegistrar.ReadLevel()",entry,StringComparison.Ordinal);
        Assert.DoesNotContain("skillRegistrar.ReadProgress()?.Level",entry,StringComparison.Ordinal);
        Assert.Contains("WorkbenchContent.SyncBreedingWorkbenchRecipe",runtime,StringComparison.Ordinal);
        Assert.Contains("TechnologyUnlockResolver.ResolveRecipeKnowledge",content,StringComparison.Ordinal);
        Assert.Contains("change==RecipeKnowledgeChange.Remove",content,StringComparison.Ordinal);
    }

    [Fact]
    public void NativeSkillRecipeConditionsFollowEffectiveTechnologyLevels()
    {
        var config=BaseBreedingConfig.Default();
        Assert.Equal("StardewGenetics.Base.genetics 1",
            WorkbenchContentResolver.BuildWorkbenchRecipe(config,"Bench",out _).Split('/')[4]);
        Assert.Equal("StardewGenetics.Base.genetics 5",
            EngineeringContent.BuildBlankCarrierRecipe(config,"Carrier",out _).Split('/')[4]);
        Assert.Equal("StardewGenetics.Base.genetics 5",
            EngineeringContent.BuildGeneWorkbenchRecipe(config,"Engineering",out _).Split('/')[4]);
        Assert.False(TechnologyUnlockResolver.IsWorkbenchUnlocked(config.Progression,null));
        Assert.False(TechnologyUnlockResolver.IsWorkbenchUnlocked(config.Progression,0));
        Assert.True(TechnologyUnlockResolver.IsWorkbenchUnlocked(config.Progression,1));
        Assert.False(EngineeringContent.IsRecipeUnlocked(config,4));
        Assert.True(EngineeringContent.IsRecipeUnlocked(config,5));

        config.Progression.Technology.BreedingWorkbench=2;
        config.Progression.Technology.ArtificialHybridization=2;
        config.Progression.Technology.GeneEngineeringBasic=6;
        Assert.True(config.Valid());
        Assert.Equal("StardewGenetics.Base.genetics 2",
            WorkbenchContentResolver.BuildWorkbenchRecipe(config,"Bench",out _).Split('/')[4]);
        Assert.Equal("StardewGenetics.Base.genetics 6",
            EngineeringContent.BuildGeneWorkbenchRecipe(config,"Engineering",out _).Split('/')[4]);
        Assert.False(TechnologyUnlockResolver.IsWorkbenchUnlocked(config.Progression,1));
        Assert.True(TechnologyUnlockResolver.IsWorkbenchUnlocked(config.Progression,2));

        // 经验关闭时的 Lv.0 仍由 Base 同步，避免把未知等级视为已解锁。
        config.Progression.RealExperienceSettlementEnabled=false;
        Assert.Equal("null",WorkbenchContentResolver.BuildWorkbenchRecipe(config,"Bench",out _).Split('/')[4]);
        Assert.True(TechnologyUnlockResolver.IsWorkbenchUnlocked(config.Progression,0));
        Assert.False(TechnologyUnlockResolver.IsWorkbenchUnlocked(config.Progression,null));
        // SpaceCore 某些版本的升级页用字符串包含匹配等级，10 会误命中 1。
        config.Progression.Technology.GeneEngineeringBasic=10;
        config.Progression.Technology.GeneEngineeringAdvanced=10;
        Assert.True(config.Valid());
        Assert.Equal("null",EngineeringContent.BuildGeneWorkbenchRecipe(config,"Engineering",out _).Split('/')[4]);
        Assert.False(EngineeringContent.IsRecipeUnlocked(config,1));
        Assert.True(EngineeringContent.IsRecipeUnlocked(config,10));
    }

    [Fact]
    public void TechnologyRecipeRepairIsRequestedAfterExperienceAndAppliedBeforeSaving()
    {
        string root=B2TestSupport.RepoRoot();
        string entry=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","ModEntry.cs"));
        string adapter=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","Gameplay","SpaceCoreGeneticsSkillAdapter.cs"));
        Assert.Contains("Game1.player.AddCustomSkillExperience(skillId,amount);",adapter,StringComparison.Ordinal);
        int write=adapter.IndexOf("Game1.player.AddCustomSkillExperience(skillId,amount);",StringComparison.Ordinal);
        int request=adapter.IndexOf("recipeSyncRequested=true;",write,StringComparison.Ordinal);
        int applied=adapter.IndexOf("return ExperienceApplyResult.Applied;",write,StringComparison.Ordinal);
        Assert.True(write<request&&request<applied);
        string saving=entry[entry.IndexOf("private void OnSaving(",StringComparison.Ordinal)..
            entry.IndexOf("private void OnBaseUpdateTicked(",StringComparison.Ordinal)];
        Assert.True(saving.IndexOf("codexRuntime?.OnSaving();",StringComparison.Ordinal)>=0);
        Assert.True(saving.IndexOf("breedingRuntime?.EnsureRecipeStateSynchronized();",StringComparison.Ordinal)>
            saving.IndexOf("codexRuntime?.OnSaving();",StringComparison.Ordinal));
        Assert.Contains("EnsureGeneEngineeringRecipesUnlocked();",saving,StringComparison.Ordinal);
        string update=entry[entry.IndexOf("private void OnBaseUpdateTicked(",StringComparison.Ordinal)..
            entry.IndexOf("private void OnInventoryChanged(",StringComparison.Ordinal)];
        Assert.Contains("skillRegistrar.TakeRecipeSyncRequest()",update,StringComparison.Ordinal);
        Assert.True(update.IndexOf("skillRegistrar.TakeRecipeSyncRequest()",StringComparison.Ordinal)>
            update.IndexOf("codexRuntime?.OnUpdateTicked();",StringComparison.Ordinal));
        Assert.Contains("breedingRuntime?.EnsureRecipeStateSynchronized();",update,StringComparison.Ordinal);
        Assert.Contains("EnsureGeneEngineeringRecipesUnlocked();",update,StringComparison.Ordinal);
    }

    [Fact]
    public void ResearchOverviewShowsActualStatusesWithoutLeakingPrivateOrHiddenIdentifiers()
    {
        var config=ProgressionConfig.Default();
        config.RealExperienceSettlementEnabled=false;
        var skill=GeneticsSkillConfig.Default();
        var text=B2TestSupport.EnglishText();
        var (session,_)=Host(new CodexSaveState {Difficulty=ResearchDifficulty.Hard});
        var gateway=new B53FakeSkillGateway();
        var closed=Run(session,gateway,config,FactsInput(Owner,1,
            new ResearchFact(ResearchKind.Species,ContributionIdentity.SpeciesReference("sp.visible","schema",1)),
            new ResearchFact(ResearchKind.RareMutation,ContributionIdentity.MutationReference("sp.visible","schema",1,
                "stardew.maturity","rule.hidden","locus.hidden","a","A"))));
        Assert.Equal(2,session.State!.ResearchAwards.Count);
        var enabled=EnabledConfig();
        Run(session,gateway,enabled,FactsInput(OtherOwner,2,
            new ResearchFact(ResearchKind.Trait,ContributionIdentity.TraitReference("sp.other","schema",1,"effect.other"))));
        Run(session,gateway,enabled,FactsInput(Owner,3,
            new ResearchFact(ResearchKind.Structure,ContributionIdentity.GenotypeReference("sp.visible","schema",1,"STRUCT-SECRET"))));
        var state=session.State!;
        // One owner award remains Attempted (simulated uncertain) to verify it is never shown as granted.
        var attempted=new ResearchAwardRecord
        {
            AwardId=ResearchIdentity.CreateAwardId(Owner,ResearchKind.StableVariety,
                ContributionIdentity.StableVarietyReference("sp.visible","schema",1,"STABLE-SECRET")),
            PlayerId=Owner,Kind=ResearchKind.StableVariety,
            FactKey=ContributionIdentity.StableVarietyReference("sp.visible","schema",1,"STABLE-SECRET"),
            GameDay=4,RewardState=ResearchRewardState.Attempted
        };
        state.ResearchAwards.Add(attempted);
        Assert.Equal(CodexMutationResult.Applied,session.TryApplyProgression(state));

        var progress=new SkillProgressSnapshot(6,3500,10,GeneticsSkillConfig.DefaultExperienceCurve);
        var active=new[]{"researcher","selection_expert"};
        var overview=ProgressionOverviewBuilder.Build(session,config,skill,text,Owner,progress,active);
        string all=AllOverviewText(overview);
        Assert.Contains("DISABLED",overview.SettlementStatus,StringComparison.Ordinal);
        Assert.Contains("Level 6 / 10",GroupLines(overview,0)[0],StringComparison.Ordinal);
        Assert.Contains("3500",GroupLines(overview,0)[1],StringComparison.Ordinal);
        Assert.Contains("3300",GroupLines(overview,0)[1],StringComparison.Ordinal);
        string professions=string.Join("\n",GroupLines(overview,1));
        Assert.Contains("Researcher [Active]",professions,StringComparison.Ordinal);
        Assert.Contains("Research XP +25%",professions,StringComparison.Ordinal);
        Assert.Contains("Selection Expert [Active]",professions,StringComparison.Ordinal);
        Assert.Contains("Experiment batch capacity +50%",professions,StringComparison.Ordinal);
        Assert.Contains("Breeder [Not selected]",professions,StringComparison.Ordinal);
        Assert.Contains("Nursery and artificial hybridization fees -25% (requires Breeder; not active)",
            professions,StringComparison.Ordinal);
        Assert.Contains("Propagation Expert [Not selected]",professions,StringComparison.Ordinal);
        Assert.Contains("Controlled clonal output +25%, nursery resource consumption -20% (requires Propagation Expert; not active)",
            professions,StringComparison.Ordinal);
        Assert.Contains("Gene Engineer [Not selected]",professions,StringComparison.Ordinal);
        Assert.Contains("total gold fee for genetic extraction and precision gene editing -25%",
            professions,StringComparison.Ordinal);
        Assert.Contains("Geneticist [Not selected]",professions,StringComparison.Ordinal);
        Assert.Contains("future commissions",professions,StringComparison.Ordinal);
        string technology=string.Join("\n",GroupLines(overview,2));
        Assert.Contains("[Unlocked] Codex (level 0)",technology,StringComparison.Ordinal);
        Assert.Contains("[Open] Breeding workbench at level 0",technology,StringComparison.Ordinal);
        Assert.Contains("configured level 1",technology,StringComparison.Ordinal);
        Assert.Contains("[Unlocked] Germplasm bank (level 0)",technology,StringComparison.Ordinal);
        Assert.Contains("[Unlocked] Variety registry (level 0)",technology,StringComparison.Ordinal);
        Assert.DoesNotContain("Germplasm bank recipe",technology,StringComparison.Ordinal);
        Assert.DoesNotContain("Variety research",technology,StringComparison.Ordinal);
        Assert.Contains("[Unlocked] Basic gene engineering (level 5)",technology,StringComparison.Ordinal);
        Assert.Contains("[Locked] Advanced gene engineering (requires level 8)",technology,StringComparison.Ordinal);
        Assert.Contains("[Native] Tier-1 profession available from level 5",technology,StringComparison.Ordinal);
        Assert.Contains("[Native] Tier-2 profession unlocks at level 10",technology,StringComparison.Ordinal);
        string personal=string.Join("\n",GroupLines(overview,3));
        Assert.Contains("Recorded research contributions: 4.",personal,StringComparison.Ordinal);
        Assert.DoesNotContain("other",personal,StringComparison.OrdinalIgnoreCase);
        string recent=string.Join("\n",GroupLines(overview,4));
        Assert.Contains("XP not granted",recent,StringComparison.Ordinal);
        Assert.Contains("XP settlement uncertain",recent,StringComparison.Ordinal);
        Assert.Contains("XP settled via SpaceCore",recent,StringComparison.Ordinal);
        Assert.DoesNotContain("awardId",recent,StringComparison.OrdinalIgnoreCase);

        foreach(var secret in new[]
                {
                    "sp.visible","sp.other","schema","rule.hidden","locus.hidden","STRUCT-SECRET","STABLE-SECRET",
                    "effect.other",attempted.AwardId,state.ResearchAwards[0].FactKey
                })
            Assert.DoesNotContain(secret,all,StringComparison.Ordinal);
        Assert.DoesNotContain("Mastered",all,StringComparison.OrdinalIgnoreCase);

        var enabledOverview=ProgressionOverviewBuilder.Build(session,enabled,skill,text,Owner,
            new SkillProgressSnapshot(0,0,10,GeneticsSkillConfig.DefaultExperienceCurve),Array.Empty<string>());
        Assert.Contains("ENABLED",enabledOverview.SettlementStatus,StringComparison.Ordinal);
        string enabledTech=string.Join("\n",GroupLines(enabledOverview,2));
        Assert.Contains("[Locked] Breeding workbench (requires level 1)",enabledTech,StringComparison.Ordinal);
        var unlocked=ProgressionOverviewBuilder.Build(session,enabled,skill,text,Owner,
            new SkillProgressSnapshot(1,100,10,GeneticsSkillConfig.DefaultExperienceCurve),Array.Empty<string>());
        Assert.Contains("[Unlocked] Breeding workbench (level 1)",string.Join("\n",GroupLines(unlocked,2)),
            StringComparison.Ordinal);

        var maxProgress=new SkillProgressSnapshot(10,20000,10,GeneticsSkillConfig.DefaultExperienceCurve);
        var maxOverview=ProgressionOverviewBuilder.Build(session,enabled,skill,text,Owner,maxProgress,active);
        Assert.Contains("Max level reached",GroupLines(maxOverview,0)[1],StringComparison.Ordinal);
        Assert.Contains("Native mastery is managed only by SpaceCore",GroupLines(maxOverview,0)[1],StringComparison.Ordinal);
        Assert.Contains("[Native] Tier-2 profession available from level 10",string.Join("\n",GroupLines(maxOverview,2)),
            StringComparison.Ordinal);

        var unavailable=ProgressionOverviewBuilder.Build(session,enabled,skill,text,Owner,null,null);
        Assert.Contains("unavailable",GroupLines(unavailable,0)[0],StringComparison.OrdinalIgnoreCase);
        Assert.Contains("unavailable",GroupLines(unavailable,1)[0],StringComparison.OrdinalIgnoreCase);

        var guest=new CodexSession();
        guest.LoadGuest();
        Assert.Equal(CodexMutationResult.Applied,guest.ApplyGuestSnapshot(session.CreateHostSnapshot()));
        var guestOverview=ProgressionOverviewBuilder.Build(guest,enabled,skill,text,Owner,
            new SkillProgressSnapshot(2,400,10,GeneticsSkillConfig.DefaultExperienceCurve),Array.Empty<string>());
        string guestAll=AllOverviewText(guestOverview);
        Assert.Contains("Guest view",guestAll,StringComparison.Ordinal);
        Assert.DoesNotContain("Recorded research contributions",guestAll,StringComparison.Ordinal);
        Assert.DoesNotContain("Stable variety",guestAll,StringComparison.Ordinal);
        Assert.Contains("private",guestAll,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Owner,guestAll,StringComparison.Ordinal);
        Assert.DoesNotContain(OtherOwner,guestAll,StringComparison.Ordinal);

        foreach(var difficulty in GeneticsVisibility.All)
        {
            state.Difficulty=difficulty;
            var d=ProgressionOverviewBuilder.Build(session,config,skill,text,Owner,progress,active);
            Assert.Equal(all,AllOverviewText(d));
        }

        var viewModel=new CodexViewModel(session,null,null,new BaseConfig(),text,progressionOverview:()=>
            ProgressionOverviewBuilder.Build(session,config,skill,text,Owner,progress,active));
        Assert.Equal(5,viewModel.ResearchOverviewGroups.Count);
        Assert.Contains("Research Overview",viewModel.ResearchOverviewTitle,StringComparison.Ordinal);
        Assert.Contains("Recent Contributions",viewModel.ResearchOverviewGroups[4].Title,StringComparison.Ordinal);
        Assert.All(viewModel.ResearchOverviewGroups[4].Lines,line=>Assert.False(string.IsNullOrWhiteSpace(line.Text)));
    }

    [Fact]
    public void LocalizationAndViewWiringExposeResearchOverviewAndKeepUnverifiedFeaturesMarked()
    {
        foreach(var fileName in new[]{"default.json","zh.json"})
        {
            using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"i18n",fileName)));
            var keys=document.RootElement.EnumerateObject().ToDictionary(property=>property.Name,
                property=>property.Value.GetString()??string.Empty,StringComparer.Ordinal);
            foreach(var key in new[]
                    {
                        "progression.overview.title","progression.overview.settlement.disabled",
                        "progression.overview.effect.breeder-inactive","progression.overview.effect.researcher-active",
                        "progression.overview.effect.selection-active","progression.overview.effect.propagation-active",
                        "progression.overview.effect.propagation-inactive",
                        "progression.overview.effect.gene-engineer","progression.overview.effect.geneticist",
                        "progression.overview.tech.line.planned","progression.overview.personal.guest",
                        "progression.overview.recent.guest","progression.research.kind.rare_mutation"
                    })
            {
                Assert.True(keys.TryGetValue(key,out var value)&&!string.IsNullOrWhiteSpace(value),fileName+":"+key);
                Assert.NotEqual(key,value);
            }
        }
        var view=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"assets","views","Codex.sml"));
        Assert.Contains("text={ResearchOverviewTitle}",view,StringComparison.Ordinal);
        Assert.Contains("text={ResearchOverviewSettlement}",view,StringComparison.Ordinal);
        Assert.Contains("*repeat={ResearchOverviewGroups}",view,StringComparison.Ordinal);
        Assert.Contains("*repeat={Lines}",view,StringComparison.Ordinal);
        Assert.Contains("text={Text}",view,StringComparison.Ordinal);

        string root=B2TestSupport.RepoRoot();
        string runtime=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","CodexRuntime.cs"));
        Assert.Contains("ProgressionEventReader.Read",runtime,StringComparison.Ordinal);
        Assert.Contains("ProgressionEngine.Plan",runtime,StringComparison.Ordinal);
        Assert.Contains("ProgressionSettlementCoordinator.Execute",runtime,StringComparison.Ordinal);
        Assert.Contains("SkillGateway",runtime,StringComparison.Ordinal);
        string engine=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","Gameplay","ProgressionEngine.cs"));
        Assert.Contains("TryApplyProgression(plan.CandidateState)",engine,StringComparison.Ordinal);
        Assert.Contains("TryAddExperienceOnce(plan.TotalExperience)",engine,StringComparison.Ordinal);
        Assert.Contains("MarkResearchSettlementOutcome(plan.AwardIdsToGrant,true)",engine,StringComparison.Ordinal);
        Assert.Contains("OverviewProvider",runtime,StringComparison.Ordinal);
        string entry=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","ModEntry.cs"));
        Assert.Contains("codexRuntime.SkillGateway=skillRegistrar",entry,StringComparison.Ordinal);
        Assert.Contains("ProgressionOverviewBuilder.Build",entry,StringComparison.Ordinal);
        Assert.Contains("ResolveBatchCapacity",entry,StringComparison.Ordinal);
        Assert.Contains("ResolveBatchOutputs",entry,StringComparison.Ordinal);
        string breeding=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","BreedingRuntime.cs"));
        Assert.Contains("WorkbenchContent.SyncBreedingWorkbenchRecipe",breeding,StringComparison.Ordinal);
        string workbench=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","Gameplay","WorkbenchContent.cs"));
        Assert.Contains("TechnologyUnlockResolver.ResolveRecipeKnowledge",workbench,StringComparison.Ordinal);
        Assert.Contains("RecipeKnowledgeChange.Learn",workbench,StringComparison.Ordinal);
        Assert.Contains("RecipeKnowledgeChange.Remove",workbench,StringComparison.Ordinal);
        Assert.Contains("batchCapacityResolver",breeding,StringComparison.Ordinal);
        string reader=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","Gameplay","ProgressionEngine.cs"));
        // Future gameplay facts stay contract-only: the production event reader never synthesizes them.
        int readerStart=reader.IndexOf("internal static class ProgressionEventReader",StringComparison.Ordinal);
        Assert.True(readerStart>0);
        string readerSource=reader[readerStart..];
        foreach(var future in new[]
                {
                    "ResearchKind.Allele","ResearchKind.CrossSpeciesHybrid","ResearchKind.StableVariety",
                    "ResearchKind.Commission","ResearchKind.GeneEngineering"
                })
            Assert.DoesNotContain(future,readerSource,StringComparison.Ordinal);
        string hostNetwork=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host","SmapiNetworkAdapter.cs"));
        Assert.Contains("RealRemoteWritesEnabled=false",hostNetwork,StringComparison.Ordinal);
    }

}
