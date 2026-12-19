using System.Text.Json;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

internal sealed record FounderBootstrapReport(
    int Registered,
    JointCommitStatus? LastStatus,
    IReadOnlyList<InventoryScanIssue> Issues);

/// <summary>
/// 将背包内具有一致 item/seed 映射的未绑定种子登记为始祖，并通过现有联合事务写入物品身份。
/// 仅具有纯无性克隆规则且映射一致的收获物（如基础蘑菇）可登记；机器输入时允许为明确映射的
/// 未绑定收获物建立始祖身份，再进入同一加工消耗/克隆流程。
/// </summary>
internal sealed class SmapiFounderBootstrap
{
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly HostJointTransactionExecutor transactions;
    private readonly byte[] secret;
    private readonly CalculationRandom random;
    private readonly Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveFounderSource;

    internal SmapiFounderBootstrap(GeneticsCore core,HostSaveSession session,
        HostJointTransactionExecutor transactions,byte[] secret,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveFounderSource=null)
    {
        this.core=core;
        this.session=session;
        this.transactions=transactions;
        this.secret=secret.ToArray();
        this.resolveFounderSource=resolveFounderSource;
        random=new CalculationRandom(this.secret);
    }

    /// <summary>为机器输入中已映射但未绑定的收获物建立始祖身份；成功后返回真实绑定。</summary>
    internal bool TryRegisterMappedHarvestInput(Farmer player,int index,Item expected)
    {
        if(player==null||expected==null||index<0||index>=player.Items.Count||
            !ReferenceEquals(player.Items[index],expected)||SmapiBatchHook.IsManaged(expected)||
            !session.CanBeginTransaction)return false;
        var report=RegisterMappedPlayerItems(player,allowMappedHarvest:true,onlyIndex:index);
        return report.Issues.Count==0&&report.Registered==1&&
            report.LastStatus==JointCommitStatus.Committed&&
            player.Items[index]==expected&&SmapiBatchHook.IsManaged(expected);
    }

    /// <summary>
    /// 处理一次主机玩家背包快照；任一事务不确定时立即停止后续登记。
    /// populationName 为 null 时沿用原有默认初始化，显式未知群体在任何写入前明确拒绝。
    /// 可选来源上下文在候选生成前按物种解析为命名群落（或默认路径），解析失败不产生部分写入。
    /// </summary>
    internal FounderBootstrapReport RegisterMappedPlayerItems(Farmer player,
        bool allowMappedHarvest=false,int? onlyIndex=null,string? populationName=null,
        string? sourceType=null,string? sourceId=null)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !session.CanBeginTransaction||!core.RulesFrozen)
            return new(0,JointCommitStatus.Rejected,Array.Empty<InventoryScanIssue>());
        if(sourceType!=null||sourceId!=null)
        {
            if(!HostFounderSourceIdentifier.TryNormalizeOptional(sourceType,sourceId,out sourceType,out sourceId))
                return new(0,JointCommitStatus.Rejected,Array.Empty<InventoryScanIssue>());
        }
        // 背包变化极高频：不存在受管绑定或可登记未绑定映射候选时无需读取/恢复完整 Core 快照。
        if(!MayContainMappedBootstrapCandidate(player,allowMappedHarvest,onlyIndex))
            return new(0,null,Array.Empty<InventoryScanIssue>());

        var initialSnapshot=session.Store.Read();
        var saveId=initialSnapshot.SaveId;
        CoreSaveState? Restore(CoreSaveSnapshot value)=>
            core.TryRestoreSave(saveId,value,out var restored)?restored:null;
        var initialState=Restore(initialSnapshot);
        var initial=SmapiInventoryScanner.DiscoverUnboundPlayer(player,saveId,0,
            core.Bindings,id=>initialState?.Lifecycle.Find(id),id=>core.Definitions.TryGetSpecies(id,out _),core.Carriers);
        if(initial.Issues.Count!=0)return new(0,null,initial.Issues);

        // 普通种子沿用原始祖入口；仅具有纯无性克隆规则且映射一致的收获物
        // （如基础蘑菇）可在进入宿主库存时登记为始祖，有性作物产物不走此入口。
        var seedCandidates=initial.Candidates.Where(candidate=>
        {
            if(candidate.Item is not StardewValley.Object item||item.bigCraftable.Value)
                return false;
            if(onlyIndex!=null)
            {
                if(!int.TryParse(candidate.Address.SlotId,
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,out int candidateIndex)||
                    candidateIndex!=onlyIndex)return false;
            }
            var itemMap=core.Bindings.Find("stardew",candidate.QualifiedItemId,MaterialRoles.Item);
            if(item.Category==-74)
                return HostFounderCandidateSelection.IsEligibleSeed(
                    isSeed:true,itemMap,
                    core.Bindings.Find("stardew",candidate.QualifiedItemId,MaterialRoles.Seed),
                    candidate.SpeciesId);
            var harvestMap=core.Bindings.Find("stardew",candidate.QualifiedItemId,MaterialRoles.Harvest);
            var rules=core.ReproductionRules.ForSpecies(candidate.SpeciesId);
            bool clonalOnly=rules.Count>0&&rules.All(rule=>rule.Mode==ReproductionMode.Clonal);
            return HostFounderCandidateSelection.IsEligibleAsexualHarvest(
                isHarvestItem:true,itemMap,harvestMap,candidate.SpeciesId,
                clonalOnly||allowMappedHarvest);
        }).ToArray();

        HostFounderSourceRequest? SourceRequest(string speciesId)=>
            sourceType==null?null:new HostFounderSourceRequest(speciesId,sourceType,sourceId);
        // 解析、历史身份占用检查在任何候选写入前完成；结果仅为本次调用的临时内存状态。
        var candidatePlans=new List<(SmapiUnboundItemCandidate Candidate,string? Population,
            string MaterialId,string TransactionId,string Fingerprint)>(seedCandidates.Length);
        foreach(var candidate in seedCandidates)
        {
            var sourceRequest=SourceRequest(candidate.SpeciesId);
            var species=core.Definitions.TryGetSpecies(candidate.SpeciesId,out var definition)?definition:null;
            var initialization=HostFounderBootstrapPlanner.Plan(secret,saveId,
                core.EffectiveRuleFingerprint!,candidate.Address,candidate.SpeciesId,
                candidate.PhysicalFingerprint,candidate.Quantity,populationName,sourceRequest,species,
                resolveFounderSource,id=>initialState?.Lifecycle.Find(id),
                id=>initialState?.Lifecycle.FindCarrier(id),id=>session.Store.Find(id));
            if(initialization.Status==HostFounderPlanStatus.Rejected)
                return new(0,JointCommitStatus.Rejected,
                    new[]{new InventoryScanIssue(candidate.Address,initialization.ErrorCode!)});
            candidatePlans.Add((candidate,initialization.Population,
                initialization.MaterialId!,initialization.TransactionId!,initialization.Fingerprint!));
        }

        int registered=0;
        JointCommitStatus? lastStatus=null;
        long inventoryRevision=0;
        foreach(var candidatePlan in candidatePlans)
        {
            var initialCandidate=candidatePlan.Candidate;
            if(!session.CanBeginTransaction)break;
            var currentSnapshot=session.Store.Read();
            var currentState=Restore(currentSnapshot);
            if(currentState==null)return new(registered,JointCommitStatus.RecoveryRequired,
                new[]{new InventoryScanIssue(initialCandidate.Address,"save-state-unavailable")});

            var materialId=candidatePlan.MaterialId;
            var transactionId=candidatePlan.TransactionId;
            if(currentState.Lifecycle.Find(materialId)!=null||
                currentState.Lifecycle.FindCarrier(materialId)!=null||
                session.Store.Find(transactionId)!=null)
                return new(registered,JointCommitStatus.Rejected,
                    new[]{new InventoryScanIssue(initialCandidate.Address,"founder-core-prepare-rejected")});

            var container=SmapiItemContainer.Player(player,core.Bindings);
            var observations=container.Read();
            var observed=observations.SingleOrDefault(slot=>slot.Address==initialCandidate.Address);
            if(observed==null||observed.Binding!=null||
                observed.PhysicalFingerprint!=initialCandidate.PhysicalFingerprint||
                observed.Quantity!=initialCandidate.Quantity||
                observed.SpeciesId!=initialCandidate.SpeciesId)
                continue;

            if(!int.TryParse(observed.Address.SlotId,
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,out var itemIndex)||
                itemIndex<0||itemIndex>=player.Items.Count)
                continue;

            var scan=SmapiJointInventoryScanner.Scan(player,saveId,inventoryRevision,
                core.Bindings,currentState.Lifecycle.Find,out var jointObservations,null,
                currentState.Lifecycle.FindCarrier,core.InheritanceDefinitions);
            if(scan.Snapshot==null)return new(registered,JointCommitStatus.Rejected,scan.Issues);

            var nodeId=HostStableIdentity.Derive(secret,"founder-node",materialId);
            var familyId=HostStableIdentity.Derive(secret,"founder-family",materialId);
            var eventId=HostStableIdentity.Derive(secret,"founder-event",materialId);
            var transactionFingerprint=candidatePlan.Fingerprint;
            var resolvedPopulation=candidatePlan.Population;

            var plan=FounderInventoryPlan.Register(transactionId,scan.Snapshot,observed,materialId);
            if(plan==null)return new(registered,JointCommitStatus.Rejected,
                new[]{new InventoryScanIssue(observed.Address,"founder-plan-rejected")});
            var guard=PhysicalInventoryGuard.ForPlan(scan.Snapshot,plan,jointObservations);
            if(guard==null)return new(registered,JointCommitStatus.Rejected,
                new[]{new InventoryScanIssue(observed.Address,"founder-guard-rejected")});

            long day=Game1.stats.DaysPlayed;
            long tick=checked(day*10000L+Game1.timeOfDay);
            var time=new GeneticTime("stardew:"+saveId,tick);
            var founderRandom=random.Create(saveId,"founder",materialId,transactionFingerprint);
            Func<GeneticRecord,bool>? founderPredicate=null;
            if(player.Items[itemIndex] is ColoredObject colored)
            {
                // 花色只作为初始群体的精确表型约束，不允许按最近颜色猜测基因型。
                var observedColor=colored.color.Value;
                var flowerColor=new FlowerColor(observedColor.R,observedColor.G,observedColor.B);
                var flowerSelection=new FlowerFounderSelection(core.Validation,core.Phenotypes,core.Effects);
                var selected=flowerSelection.Select(core.InitialMaterials,observed.SpeciesId!,
                    flowerColor,founderRandom,resolvedPopulation);
                if(selected==null)continue;
                founderPredicate=candidate=>
                    candidate.Material.Identity.SpeciesId==selected.Material.Identity.SpeciesId&&
                    candidate.Material.Genes.Count==selected.Material.Genes.Count&&
                    candidate.Material.Genes.All(pair=>
                        selected.Material.Genes.TryGetValue(pair.Key,out var alleles)&&
                        pair.Value.SequenceEqual(alleles));
            }
            var preparedResult=new CoreTransactions(session.Store,Restore).Prepare(
                transactionId,transactionFingerprint,currentSnapshot.Revision,state=>
                {
                    try
                    {
                        var founder=core.InitialMaterials.CreateTrackedFounder(state,
                            observed.SpeciesId!,materialId,observed.Quantity,time,eventId,
                            nodeId,familyId,founderRandom,resolvedPopulation,HistoryLevel.Basic,founderPredicate);
                        return founder.Material.Kind==GeneticMaterialKind.Individual&&
                            founder.Material.Identity.SpeciesId==observed.SpeciesId;
                    }
                    catch(ArgumentException){return false;}
                    catch(InvalidOperationException){return false;}
                },out var prepared,new[]{
                    new GeneticEventDraft("core.material.founder.registered",materialId,
                        JsonSerializer.Serialize(new {
                            SpeciesId=observed.SpeciesId,
                            Address=observed.Address,
                            Quantity=observed.Quantity,
                            PhysicalFingerprint=observed.PhysicalFingerprint
                        }))
                });

            if(preparedResult.Status!=TransactionStatus.Prepared||prepared==null)
                return new(registered,JointCommitStatus.Rejected,
                    new[]{new InventoryScanIssue(observed.Address,"founder-core-prepare-rejected")});

            lastStatus=transactions.Execute(player,prepared,scan.Snapshot,plan,guard,
                _=>null,_=>true);
            if(lastStatus!=JointCommitStatus.Committed)
                return new(registered,lastStatus,Array.Empty<InventoryScanIssue>());
            registered++;
            inventoryRevision=checked(inventoryRevision+1);
        }
        return new(registered,lastStatus,Array.Empty<InventoryScanIssue>());
    }

    /// <summary>
    /// 仅按物品映射与无性规则预筛是否存在可能需要登记的新未绑定候选；
    /// 已绑定物品由各事务扫描路径核对，普通未映射物品不会成为始祖候选，可直接跳过完整 Core 恢复。
    /// </summary>
    private bool MayContainMappedBootstrapCandidate(Farmer player,bool allowMappedHarvest,int? onlyIndex)
    {
        if(player?.Items==null)return false;
        int start=0,end=player.Items.Count;
        if(onlyIndex!=null)
        {
            int index=onlyIndex.Value;
            if(index<0||index>=player.Items.Count)return false;
            start=index;
            end=index+1;
        }
        for(int index=start;index<end;index++)
        {
            var item=player.Items[index];
            if(item is not StardewValley.Object obj||obj.bigCraftable.Value||
                SmapiBatchHook.IsManaged(item))continue;
            string itemId=item.QualifiedItemId;
            var itemMap=core.Bindings.Find("stardew",itemId,MaterialRoles.Item);
            if(obj.Category==-74)
            {
                var seedMap=core.Bindings.Find("stardew",itemId,MaterialRoles.Seed);
                if(HostFounderCandidateSelection.IsEligibleSeed(true,itemMap,seedMap,
                    itemMap?.SpeciesId??string.Empty))return true;
                continue;
            }
            var harvestMap=core.Bindings.Find("stardew",itemId,MaterialRoles.Harvest);
            if(itemMap==null||harvestMap==null)continue;
            string species=harvestMap.SpeciesId??string.Empty;
            var rules=core.ReproductionRules.ForSpecies(species);
            bool clonalOnly=rules.Count>0&&rules.All(rule=>rule.Mode==ReproductionMode.Clonal);
            if(HostFounderCandidateSelection.IsEligibleAsexualHarvest(true,itemMap,harvestMap,
                species,clonalOnly||allowMappedHarvest))return true;
        }
        return false;
    }
}
