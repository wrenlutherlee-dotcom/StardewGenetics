using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Core.Integration;

/// <summary>Preview exact flower color from the authoritative prepared harvest output.
/// Host must validate the joint intent and persist the selected effect with inventory application.</summary>
public sealed class HarvestFlowerColorPlanning
{
    private readonly PhenotypeEffectPlanning planning;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;

    public HarvestFlowerColorPlanning(PhenotypeEffectPlanning planning,
        Func<CoreSaveSnapshot,CoreSaveState?> restore)
    {
        this.planning=planning;
        this.restore=restore;
    }

    /// <summary>Bind a computed color to the new output; never accept a caller supplied color.</summary>
    public JointInventoryIntent? Bind(JointInventoryIntent intent,string outputId)
    {
        if(!TryRestoreIntent(intent,out var state,out var changes)||state==null)return null;
        var color=Plan(state,changes,outputId);
        if(color==null)return null;
        if(changes.Any(c=>c.OutputFlowerColor!=null))return null;
        var updated=changes.Select(c=>c.Before==null&&c.After?.MaterialId==outputId
            ?c with {OutputFlowerColor=color}:c).ToArray();
        return intent with {Inventory=intent.Inventory with {Changes=Array.AsReadOnly(updated)}};
    }

    /// <summary>Bind independently tracked harvest stacks to the same authoritative phenotype.</summary>
    public JointInventoryIntent? BindMany(JointInventoryIntent intent,IReadOnlyCollection<string> outputIds)
    {
        if(intent==null||outputIds==null||outputIds.Count<2||
            outputIds.Any(string.IsNullOrWhiteSpace)||
            outputIds.Distinct(StringComparer.Ordinal).Count()!=outputIds.Count||
            intent.Inventory.Changes.Any(c=>c.OutputFlowerColor!=null))return null;
        if(!TryRestoreIntent(intent,out var state,out var changes)||state==null)return null;
        var updated=changes.ToArray();
        foreach(var outputId in outputIds)
        {
            var color=Plan(state,changes,outputId);
            if(color==null)return null;
            var matches=updated.Select((change,index)=>(change,index)).Where(x=>
                x.change.Before==null&&x.change.After?.MaterialId==outputId).ToArray();
            if(matches.Length!=1)return null;
            var match=matches[0];
            updated[match.index]=match.change with {OutputFlowerColor=color};
        }
        return intent with {Inventory=intent.Inventory with {Changes=Array.AsReadOnly(updated)}};
    }

    /// <summary>Recompute every output color before applying or recovering a flower harvest.</summary>
    public bool ValidateMany(JointInventoryIntent intent,IReadOnlyCollection<string> outputIds)
    {
        if(intent==null||outputIds==null||outputIds.Count<2||
            outputIds.Distinct(StringComparer.Ordinal).Count()!=outputIds.Count)return false;
        var colored=intent.Inventory.Changes.Where(c=>c.OutputFlowerColor!=null).ToArray();
        if(colored.Length!=outputIds.Count)return false;
        if(!TryRestoreIntent(intent,out var state,out var changes)||state==null)return false;
        foreach(var outputId in outputIds)
        {
            var expected=Plan(state,changes,outputId);
            var actual=colored.Where(c=>c.Before==null&&c.After?.MaterialId==outputId).ToArray();
            if(expected==null||actual.Length!=1||actual[0].OutputFlowerColor!=expected)return false;
        }
        return true;
    }

    /// <summary>Recompute the expected color before applying or recovering a flower harvest.</summary>
    public bool Validate(JointInventoryIntent intent,string outputId)
    {
        if(!TryRestoreIntent(intent,out var state,out var changes)||state==null)return false;
        var expected=Plan(state,changes,outputId);
        if(expected==null)return false;
        var colored=changes.Where(c=>c.OutputFlowerColor!=null).ToArray();
        return colored.Length==1&&colored[0].Before==null&&
            colored[0].After?.MaterialId==outputId&&colored[0].OutputFlowerColor==expected;
    }

    public FlowerColor? Plan(JointInventoryIntent intent,string outputId)
    {
        if(!TryRestoreIntent(intent,out var state,out var changes)||state==null)return null;
        return Plan(state,changes,outputId);
    }

    private bool TryRestoreIntent(JointInventoryIntent intent,out CoreSaveState? state,
        out IReadOnlyList<InventorySlotChange> changes)
    {
        state=null;
        changes=Array.Empty<InventorySlotChange>();
        if(intent?.Core==null||intent.Inventory==null||
            intent.Core.Id!=intent.Inventory.TransactionId||
            !intent.Core.Id.StartsWith("core.harvest.flower:",StringComparison.Ordinal)||
            !CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var snapshot)||snapshot==null)
            return false;
        state=restore(snapshot);
        if(state==null)return false;
        changes=intent.Inventory.Changes;
        return changes!=null;
    }

    private FlowerColor? Plan(CoreSaveState state,IReadOnlyList<InventorySlotChange> changes,string outputId)
    {
        if(state==null||changes==null||string.IsNullOrWhiteSpace(outputId))return null;
        var outputs=changes.Where(change=>change.Before==null&&
            change.After!=null&&change.After.MaterialId==outputId).ToArray();
        if(outputs.Length!=1)return null;
        var material=state.Lifecycle.Find(outputId);
        if(material==null||material.Quantity!=outputs[0].After!.Quantity)return null;
        var plan=planning.PlanHarvest(outputId,FlowerColorSelection.Trigger,state.Lifecycle.Find);
        return plan==null?null:FlowerColorSelection.Select(plan);
    }
}
