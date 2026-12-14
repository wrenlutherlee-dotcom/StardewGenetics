using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Engineering;

namespace StardewGenetics.Core.Reproduction;

public sealed record PollinationSnapshot(int Version,IReadOnlyList<PollenTransfer> Pending,
    IReadOnlyList<string> Consumed);

public sealed partial class PollinationService
{
    private static PollenTransfer CopyTransfer(PollenTransfer transfer)=>transfer with {
        Pollen=OperationRegistry.Snapshot(transfer.Pollen)
    };

    public PollinationSnapshot Export()=>new(1,
        Array.AsReadOnly(pending.Values.OrderBy(t=>t.Id,StringComparer.Ordinal).Select(CopyTransfer).ToArray()),
        Array.AsReadOnly(consumed.OrderBy(id=>id,StringComparer.Ordinal).ToArray()));

    /// <summary>恢复前必须注册原有物种及授粉规则；不重新抽取花粉。</summary>
    public bool Restore(PollinationSnapshot snapshot)
    {
        if(snapshot==null || snapshot.Version!=1 || pending.Count!=0 || consumed.Count!=0 ||
            snapshot.Pending==null || snapshot.Consumed==null) return false;
        var used=new HashSet<string>(StringComparer.Ordinal);
        foreach(var id in snapshot.Consumed)
            if(string.IsNullOrWhiteSpace(id)||!used.Add(id)) return false;
        var transfers=new Dictionary<string,PollenTransfer>(StringComparer.Ordinal);
        foreach(var t in snapshot.Pending)
        {
            if(t==null || string.IsNullOrWhiteSpace(t.Id) || used.Contains(t.Id) ||
                string.IsNullOrWhiteSpace(t.RuleId) || string.IsNullOrWhiteSpace(t.RecipientId) ||
                string.IsNullOrWhiteSpace(t.RecipientSpecies) || string.IsNullOrWhiteSpace(t.DonorId) ||
                t.CreatedAt<0 || t.ExpiresAt<=t.CreatedAt || t.DonorPloidy<=0 ||
                !rules.TryGet(t.RuleId,out var rule) || rule==null || rule.Transfer!=TransferMode.Pollination ||
                rule.SpeciesId!=t.RecipientSpecies ||
                (rule.Mode==ReproductionMode.SelfFertilization)!=(t.RecipientId==t.DonorId) ||
                !definitions.TryGetSpecies(t.RecipientSpecies,out var recipient) ||
                validation.Validate(t.Pollen).Count!=0 || t.Pollen.Material.Kind!=GeneticMaterialKind.Gamete ||
                t.Pollen.Material.Genes.Count==0 || t.Pollen.Material.Identity.Schema!=recipient!.Schema ||
                t.Pollen.Material.Identity.SpeciesId!=t.RecipientSpecies &&
                    !rule.CompatibleSpecies.Contains(t.Pollen.Material.Identity.SpeciesId,StringComparer.Ordinal) ||
                !transfers.TryAdd(t.Id,CopyTransfer(t))) return false;
        }
        foreach(var p in transfers) pending.Add(p.Key,p.Value);
        consumed.UnionWith(used);
        return true;
    }
}
