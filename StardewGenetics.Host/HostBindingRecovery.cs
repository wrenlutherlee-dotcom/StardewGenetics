using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>由已提交回执证明的既有材料绑定；只引用已有材料，不创建新的遗传记录。</summary>
internal sealed record HostBindingRecoveryCandidate(
    ObservedInventorySlot Observed,string MaterialId,bool IsPlant,string QualifiedItemId,
    string SourceReceiptId,string SourceTransactionId);

/// <summary>从 Committed Core 回执中查找与当前未绑定实体完全一致的既有材料。</summary>
internal static class HostBindingRecovery
{
    internal static bool TryFindProvenMaterial(ObservedInventorySlot observed,string qualifiedItemId,bool isPlant,
        string saveId,CoreSaveState state,IReadOnlyList<TransactionReceipt> receipts,
        IReadOnlySet<string> alreadyBound,out HostBindingRecoveryCandidate? candidate)
    {
        candidate=null;
        if(observed?.Address==null||observed.Binding!=null||observed.InheritanceCarrierBinding!=null||
            string.IsNullOrWhiteSpace(saveId)||state==null||
            receipts==null||alreadyBound==null||string.IsNullOrWhiteSpace(observed.SpeciesId)||
            observed.Quantity<=0||string.IsNullOrWhiteSpace(observed.PhysicalFingerprint)||
            string.IsNullOrWhiteSpace(qualifiedItemId))return false;
        var matches=new Dictionary<string,TransactionReceipt>(StringComparer.Ordinal);
        foreach(var receipt in receipts)
        {
            if(receipt==null||string.IsNullOrWhiteSpace(receipt.Id)||receipt.Events==null)continue;
            foreach(var evt in receipt.Events)
            {
                if(evt==null||string.IsNullOrWhiteSpace(evt.SubjectId)||string.IsNullOrWhiteSpace(evt.Payload)||
                    alreadyBound.Contains(evt.SubjectId)||matches.ContainsKey(evt.SubjectId))continue;
                try
                {
                    using var document=JsonDocument.Parse(evt.Payload);
                    var data=document.RootElement;
                    bool unified=data.TryGetProperty("UnifiedBinding",out var unifiedValue)&&
                        unifiedValue.ValueKind==JsonValueKind.True;
                    bool recovered=data.TryGetProperty("BindingRecovered",out var recoveredValue)&&
                        recoveredValue.ValueKind==JsonValueKind.True;
                    if((!unified&&!recovered)||
                        !data.TryGetProperty("SaveId",out var payloadSave)||
                        payloadSave.GetString()!=saveId||
                        !data.TryGetProperty("BindingKind",out var kind)||
                        kind.GetString()!=(isPlant?"plant":"item")||
                        !data.TryGetProperty("SpeciesId",out var species)||
                        species.GetString()!=observed.SpeciesId||
                        !data.TryGetProperty("Quantity",out var quantity)||
                        quantity.GetInt32()!=observed.Quantity||
                        !data.TryGetProperty("PhysicalFingerprint",out var fingerprint)||
                        fingerprint.GetString()!=observed.PhysicalFingerprint||
                        !data.TryGetProperty("QualifiedItemId",out var itemId)||
                        itemId.GetString()!=qualifiedItemId||
                        !data.TryGetProperty("Address",out var addressElement))continue;
                    var address=JsonSerializer.Deserialize<InventoryAddress>(addressElement.GetRawText());
                    if(address!=observed.Address)continue;
                    var material=state.Lifecycle.Find(evt.SubjectId);
                    if(material==null||material.State!="core.active"||
                        material.Record.MaterialId!=evt.SubjectId||
                        material.Quantity!=observed.Quantity||
                        material.Record.Material.Kind!=GeneticMaterialKind.Individual||
                        material.Record.Material.Identity.SpeciesId!=observed.SpeciesId)continue;
                    matches.Add(evt.SubjectId,receipt);
                }
                catch(JsonException){}
                catch(InvalidOperationException){}
                catch(KeyNotFoundException){}
                catch(ArgumentException){}
            }
        }
        if(matches.Count!=1)return false;
        var pair=matches.Single();
        candidate=new(observed,pair.Key,isPlant,qualifiedItemId,pair.Value.Id,pair.Value.Id);
        return true;
    }
}
