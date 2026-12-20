using System.Globalization;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>一条已预检收获意图的 Core 候选及花色规划结果。</summary>
internal sealed record HostHarvestIntentPlan(JointInventoryIntent Intent,
    IReadOnlyList<string> OutputIds,HarvestFlowerColorPlanning? Colors)
{
    /// <summary>将花色复核绑定到已通过物种映射预检的收获负载，拒绝替换负载后重算的指纹。</summary>
    internal bool ValidateEffects(JointInventoryIntent candidate)=>
        Colors==null||(candidate.Core.Fingerprint==Intent.Core.Fingerprint&&
            (OutputIds.Count>1?Colors.ValidateMany(candidate,OutputIds)
                :Colors.Validate(candidate,OutputIds[0])));
}

/// <summary>本地主机与远端田间收获共用的稳定产物身份、联合事务与花色规划逻辑。</summary>
internal static class HostHarvestPlanPreparation
{
    internal const string BindingAdapterId="stardew";

    internal static string DeriveOutputId(byte[] secret,string saveId,string parent,long cycle,int count,int index)
        =>count==1
            ?HostStableIdentity.Derive(secret,"harvest-material",saveId,parent,
                cycle.ToString(CultureInfo.InvariantCulture))
            :HostStableIdentity.Derive(secret,"harvest-material",saveId,parent,
                cycle.ToString(CultureInfo.InvariantCulture),index.ToString(CultureInfo.InvariantCulture));

    internal static HostHarvestIntentPlan? Prepare(GeneticsCore core,ICoreTransactionStore store,
        Func<CoreSaveSnapshot,CoreSaveState?> restore,string rulesRevision,long coreRevision,
        GeneticInventorySnapshot inventory,InventoryAddress plant,string adapterId,
        string plantObjectId,string harvestObjectId,IReadOnlyList<HarvestOutputRequest> outputs,
        long cycle,bool regrows,GeneticTime time,bool requiresFlowerColor,
        InventoryAddress? offspringOutput=null,string? offspringObjectId=null)
    {
        if(core==null||store==null||restore==null||outputs==null||outputs.Count==0)return null;
        var outputIds=outputs.Select(output=>output.IntoExistingStack
            ?output.MergedMaterialId??string.Empty:output.MaterialId).ToArray();
        if(outputIds.Any(string.IsNullOrWhiteSpace))return null;
        var preparation=new HarvestPreparation(store,restore,core.Bindings,core.Merge);
        HarvestFlowerColorPlanning? colors=null;
        JointInventoryIntent? intent;
        if(outputs.Count>1||offspringOutput!=null)
        {
            intent=preparation.PrepareMany(rulesRevision,coreRevision,inventory,plant,adapterId,
                plantObjectId,harvestObjectId,outputs,cycle,regrows,time,requiresFlowerColor,
                offspringOutput,offspringObjectId);
            if(intent!=null&&requiresFlowerColor)
            {
                colors=new HarvestFlowerColorPlanning(
                    new PhenotypeEffectPlanning(core.Phenotypes,core.Effects),restore);
                intent=outputIds.Length>1?colors.BindMany(intent,outputIds):colors.Bind(intent,outputIds[0]);
            }
        }
        else if(requiresFlowerColor)
        {
            colors=new HarvestFlowerColorPlanning(
                new PhenotypeEffectPlanning(core.Phenotypes,core.Effects),restore);
            intent=preparation.PrepareFlower(colors,rulesRevision,coreRevision,inventory,plant,
                outputs[0].Address,adapterId,plantObjectId,harvestObjectId,outputs[0].MaterialId,
                cycle,outputs[0].Quantity,outputs[0].MaximumStackSize,regrows,time,outputs[0].Quality,
                outputs[0].IntoExistingStack,outputs[0].PreviousMaterialId,outputs[0].PreviousQuantity,
                outputs[0].MergedMaterialId,outputs[0].MixedFamilyId);
        }
        else
        {
            intent=preparation.Prepare(rulesRevision,coreRevision,inventory,plant,outputs[0].Address,
                adapterId,plantObjectId,harvestObjectId,outputs[0].MaterialId,cycle,
                outputs[0].Quantity,outputs[0].MaximumStackSize,regrows,time,
                requiresFlowerColor:false,quality:outputs[0].Quality,
                intoExistingStack:outputs[0].IntoExistingStack,
                previousMaterialId:outputs[0].PreviousMaterialId,
                previousQuantity:outputs[0].PreviousQuantity,
                mergedMaterialId:outputs[0].MergedMaterialId,
                mixedFamilyId:outputs[0].MixedFamilyId);
        }
        if(intent==null)return null;
        if(!requiresFlowerColor&&intent.Inventory.Changes.Any(change=>change.OutputFlowerColor!=null))
            return null;
        var prepared=new HostHarvestIntentPlan(intent,Array.AsReadOnly(outputIds),colors);
        return prepared.ValidateEffects(intent)?prepared:null;
    }
}
