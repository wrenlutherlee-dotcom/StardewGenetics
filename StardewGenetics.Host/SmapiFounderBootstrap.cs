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
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

internal sealed record FounderBootstrapReport(
    int Registered,
    JointCommitStatus? LastStatus,
    IReadOnlyList<InventoryScanIssue> Issues);

/// <summary>
/// 将背包内具有一致 item/seed 映射的未绑定种子登记为始祖，并通过现有联合事务写入物品身份。
/// 仅由主玩家存档加载后的初始化及背包变化事件调用；其他来源物品不会因 item 映射而自动成为种子始祖。
/// </summary>
internal sealed class SmapiFounderBootstrap
{
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly HostJointTransactionExecutor transactions;
    private readonly byte[] secret;
    private readonly CalculationRandom random;

    internal SmapiFounderBootstrap(GeneticsCore core,HostSaveSession session,
        HostJointTransactionExecutor transactions,byte[] secret)
    {
        this.core=core;
        this.session=session;
        this.transactions=transactions;
        this.secret=secret.ToArray();
        random=new CalculationRandom(this.secret);
    }

    /// <summary>处理一次主机玩家背包快照；任一事务不确定时立即停止后续登记。</summary>
    internal FounderBootstrapReport RegisterMappedPlayerItems(Farmer player)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !session.CanBeginTransaction||!core.RulesFrozen)
            return new(0,JointCommitStatus.Rejected,Array.Empty<InventoryScanIssue>());

        var saveId=session.Store.Read().SaveId;
        var initial=SmapiInventoryScanner.DiscoverUnboundPlayer(player,saveId,0,
            core.Bindings,id=>FindCurrent(id),id=>core.Definitions.TryGetSpecies(id,out _),core.Carriers);
        if(initial.Issues.Count!=0)return new(0,null,initial.Issues);

        // Founder registration is seed-only. Harvested produce and other item-role
        // materials must not silently become new founders merely because they share a species mapping.
        var seedCandidates=initial.Candidates.Where(candidate=>
            candidate.Item is StardewValley.Object seed&&seed.Category==-74&&
            HostFounderCandidateSelection.IsEligibleSeed(
                isSeed:true,
                core.Bindings.Find("stardew",candidate.QualifiedItemId,MaterialRoles.Item),
                core.Bindings.Find("stardew",candidate.QualifiedItemId,MaterialRoles.Seed),
                candidate.SpeciesId)).ToArray();

        int registered=0;
        JointCommitStatus? lastStatus=null;
        long inventoryRevision=0;
        foreach(var initialCandidate in seedCandidates)
        {
            if(!session.CanBeginTransaction)break;
            var currentSnapshot=session.Store.Read();
            CoreSaveState? Restore(CoreSaveSnapshot value)=>
                core.TryRestoreSave(saveId,value,out var restored)?restored:null;
            var currentState=Restore(currentSnapshot);
            if(currentState==null)return new(registered,JointCommitStatus.RecoveryRequired,
                new[]{new InventoryScanIssue(initialCandidate.Address,"save-state-unavailable")});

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
                core.Bindings,currentState.Lifecycle.Find,out var jointObservations);
            if(scan.Snapshot==null)return new(registered,JointCommitStatus.Rejected,scan.Issues);

            var materialId=HostStableIdentity.Derive(secret,"founder-material",saveId,
                observed.Address.AdapterId,observed.Address.ContainerId,observed.Address.SlotId,
                observed.SpeciesId!,observed.PhysicalFingerprint!,observed.Quantity.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
            var transactionId=HostStableIdentity.Derive(secret,"founder-transaction",materialId);
            var nodeId=HostStableIdentity.Derive(secret,"founder-node",materialId);
            var familyId=HostStableIdentity.Derive(secret,"founder-family",materialId);
            var eventId=HostStableIdentity.Derive(secret,"founder-event",materialId);
            var transactionFingerprint=HostStableIdentity.Fingerprint(
                "core.founder.registration.v1",saveId,core.EffectiveRuleFingerprint!,
                materialId,observed.SpeciesId!,observed.PhysicalFingerprint!,
                observed.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture));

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
                    flowerColor,founderRandom);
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
                            nodeId,familyId,founderRandom,HistoryLevel.Basic,founderPredicate);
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

    private TrackedMaterial? FindCurrent(string id)
    {
        var snapshot=session.Store.Read();
        return core.TryRestoreSave(snapshot.SaveId,snapshot,out var state)
            ?state!.Lifecycle.Find(id):null;
    }
}
