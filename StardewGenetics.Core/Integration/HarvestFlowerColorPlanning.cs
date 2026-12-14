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
        var color=Plan(intent,outputId);
        if(color==null)return null;
        if(intent.Inventory.Changes.Any(c=>c.OutputFlowerColor!=null))return null;
        var changes=intent.Inventory.Changes.Select(c=>c.Before==null&&c.After?.MaterialId==outputId
            ?c with {OutputFlowerColor=color}:c).ToArray();
        return intent with {Inventory=intent.Inventory with {Changes=Array.AsReadOnly(changes)}};
    }

    /// <summary>Recompute the expected color before applying or recovering a flower harvest.</summary>
    public bool Validate(JointInventoryIntent intent,string outputId)
    {
        var expected=Plan(intent,outputId);
        if(expected==null)return false;
        var colored=intent.Inventory.Changes.Where(c=>c.OutputFlowerColor!=null).ToArray();
        return colored.Length==1&&colored[0].Before==null&&
            colored[0].After?.MaterialId==outputId&&colored[0].OutputFlowerColor==expected;
    }

    public FlowerColor? Plan(JointInventoryIntent intent,string outputId)
    {
        if(intent==null||string.IsNullOrWhiteSpace(outputId)||
            intent.Core.Id!=intent.Inventory.TransactionId||
            !intent.Core.Id.StartsWith("core.harvest.flower:",StringComparison.Ordinal)||
            !CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var snapshot)||snapshot==null)
            return null;
        var outputs=intent.Inventory.Changes.Where(change=>change.Before==null&&
            change.After!=null&&change.After.MaterialId==outputId).ToArray();
        if(outputs.Length!=1)return null;
        var state=restore(snapshot);
        if(state==null)return null;
        var material=state.Lifecycle.Find(outputId);
        if(material==null||material.Quantity!=outputs[0].After!.Quantity)return null;
        var plan=planning.PlanHarvest(outputId,FlowerColorSelection.Trigger,state.Lifecycle.Find);
        return plan==null?null:FlowerColorSelection.Select(plan);
    }
}
