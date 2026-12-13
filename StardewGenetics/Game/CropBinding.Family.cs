using System.Text.Json;
using StardewGenetics.Persistence;
using StardewValley;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private const string FamilyKey = "StardewGenetics.Core/Family1";
    private const string NodePrefix = FamilyKey + "/";
    private const string ProtectionKey = "StardewGenetics.Core/FamilyProtected";

    private static bool Protected(Item item) => item.modData.ContainsKey(ProtectionKey);

    private static bool HasIdentity(Item item) => Line(item) != null || Protected(item) ||
        item.modData.ContainsKey(OriginKey) || item.modData.ContainsKey(LabelKey) || item.modData.ContainsKey(HarvestKey);

    private static string? Line(Item item) =>
        item.modData.TryGetValue(FamilyKey, out var id) ? id : null;

    private static void SetLine(Item item, string? id)
    {
        if (id == null) item.modData.Remove(FamilyKey);
        else item.modData[FamilyKey] = id;
    }

    private static string Archive(string operation, string data, bool gamete, string label, params string[] parents)
    {
        var store = Game1.getFarm().modData;
        int? ReadGeneration(string id) => store.TryGetValue(NodePrefix + id, out var raw)
            ? FamilyNode.Read(id, raw)?.Generation : null;
        var node = new FamilyNode(operation, data, gamete, label, Game1.Date.ToString(),
            FamilyTree.Generation(FamilyTree.Advances(operation), parents.Select(ReadGeneration)), parents);
        return StoreFamily(node);
    }

    private static string StoreFamily(FamilyNode node)
    {
        var store = Game1.getFarm().modData;
        string key = node.Key();
        if (!store.ContainsKey(NodePrefix + key))
            store[NodePrefix + key] = JsonSerializer.Serialize(node);
        return key;
    }

    private static string InitialFamily(string data, string label = "") =>
        StoreFamily(FamilyNode.Initial(data, Game1.Date.ToString(), label));

    private static string FamilyOf(Item item)
    {
        if (Line(item) is string key) return key;
        item.modData.TryGetValue(LabelKey, out string label);
        string id = item.ItemId != GameteId && item.modData.TryGetValue(OriginKey, out string origin)
            && origin == "initial" && item.modData.TryGetValue(GenomeKey, out var data)
            ? InitialFamily(data, label ?? "") : FamilyStack.Unknown;
        SetLine(item, id);
        return id;
    }

    // 节点键只取决于操作、遗传数据、名称和亲本。先预览键供严格合堆，背包验证后再归档。
    private static void PreviewLine(Item output,string operation,params string[] parents)
    {
        bool gamete = output.ItemId == GameteId;
        output.modData.TryGetValue(LabelKey,out string label);
        SetLine(output,new FamilyNode(operation,output.modData[gamete ? GameteKey : GenomeKey],
            gamete,label ?? "","",null,parents).Key());
    }

    private static void Link(Item output, string operation, params string[] parents)
    {
        bool gamete = output.ItemId == GameteId;
        output.modData.TryGetValue(LabelKey, out string label);
        SetLine(output, Archive(operation, output.modData[gamete ? GameteKey : GenomeKey], gamete, label ?? "", parents));
    }

    private static string CropFamily(Crop crop)
    {
        if (!crop.modData.TryGetValue(FamilyKey, out string id))
        {
            id = crop.modData.TryGetValue(OriginKey, out string origin) && origin == "initial"
                ? InitialFamily(crop.modData[GenomeKey]) : FamilyStack.Unknown;
            crop.modData[FamilyKey] = id;
        }
        return id;
    }

    private static void HarvestFamily(Item item, Crop crop, string result)
    {
        string parent = CropFamily(crop);
        if (binding.CanStack(crop.modData[GenomeKey], result)) SetLine(item, parent);
        else if (binding.TryDecode(result, out _) && binding.TryDecode(crop.modData[GenomeKey], out _))
            Link(item, "自然突变", parent);
    }

    private static FamilyTree ReadTree()
    {
        var tree = new FamilyTree();
        foreach (var pair in Game1.getFarm().modData.Pairs)
        {
            if (!pair.Key.StartsWith(NodePrefix, StringComparison.Ordinal)) continue;
            string id = pair.Key[NodePrefix.Length..];
            if (FamilyNode.Read(id, pair.Value) is { } node) tree.Add(id, node);
        }
        return tree;
    }
}
