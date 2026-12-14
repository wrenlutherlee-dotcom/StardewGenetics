using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace StardewGenetics.Persistence;

/// <summary>保留给不可追溯来源的引用，不会与十六进制家系编号冲突。</summary>
public static class FamilyStack
{
    /// <summary>不同来源已经合堆，无法再分配到具体亲本。</summary>
    public const string Mixed = "mixed";
    /// <summary>旧物品缺少来源证据。</summary>
    public const string Unknown = "unknown";

    /// <summary>受保护材料仅与同样受保护的同一家系堆叠。</summary>
    public static bool Allows(string? left, bool locked, string? right, bool otherLocked) =>
        !locked && !otherLocked || locked && otherLocked && left != null && left == right;

    /// <summary>只有手动指定的未保护堆可以跨来源、跨初始模板标记合并。</summary>
    public static bool CanTransfer(string? left,bool locked,bool fixedLeft,string? right,bool otherLocked,bool fixedRight,bool manual) =>
        Allows(left,locked,right,otherLocked) && (manual || left == right && fixedLeft == fixedRight);

    /// <summary>仅在实际转入后改变目标来源，原堆剩余部分无需改写。</summary>
    public static string? Merge(string? target, string? source, int transferred)
    {
        if (transferred <= 0 || target == source) return target;
        if (target == Mixed || source == Mixed) return Mixed;
        return target is null or Unknown || source is null or Unknown ? Unknown : Mixed;
    }
}

/// <summary>品系或配子的一次来源记录。亲本次序保留，自交可引用同一节点两次。</summary>
public sealed record FamilyNode(string Operation, string Data, bool Gamete, string Label,
    string Date, int? Generation, string[] Parents)
{
    /// <summary>普通种子与产物共享同一条初始品系，首次日期不参与编号。</summary>
    public static FamilyNode Initial(string genome, string date, string label = "") =>
        new("初始品系", genome, false, label, date, 0, Array.Empty<string>());

    /// <summary>统一来源名称，不改写参与旧编号计算的操作名。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string SourceName => Operation == "掉落与奖励变异" ? L.T("ui.wild-variant") : L.Label(Operation);

    /// <summary>按可验证的档案显示来源与代数，缺失记录不推断为初代。</summary>
    public static string Describe(string id, string? raw)
    {
        if (id == FamilyStack.Mixed) return L.T("ui.mixed-origins-generation-unknown");
        if (id == FamilyStack.Unknown) return L.T("ui.unknown-origin-generation-unknown");
        if (Read(id, raw) is not { } node) return L.T("ui.record-missing-generation-unknown");
        string generation = node.Generation is int n ? $"F{n}" : L.T("ui.unknown-generation");
        return $"{id[..6]} · {generation} · {node.SourceName}";
    }

    /// <summary>相同来源和结果复用节点，不以日期区分同一品系。</summary>
    public string Key()
    {
        string json = JsonSerializer.Serialize(new { Operation, Data, Gamete, Label, Parents });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }

    /// <summary>校验引用与内容，无法识别的历史节点由存档保留。</summary>
    public static FamilyNode? Read(string key, string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        try
        {
            var node = JsonSerializer.Deserialize<FamilyNode>(raw);
            return node is { Operation.Length: > 0, Data.Length: > 0, Label: not null, Date: not null,
                Parents.Length: <= 2 } && node.Generation is not < 0 &&
                node.Parents.All(p => !string.IsNullOrWhiteSpace(p)) && node.Key() == key ? node : null;
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>从扁平的农场档案索引品系，避免在物品中递归复制祖先。</summary>
public sealed class FamilyTree
{
    /// <summary>只有形成新合子的步骤才进入下一代。</summary>
    public static bool Advances(string operation) => operation is
        "组合" or "自交" or "杂交" or "自然自交" or "自然异交" or "人工授粉" or "制种自交";

    private readonly Dictionary<string, FamilyNode> nodes = new();
    private readonly Dictionary<string, List<string>> children = new();

    /// <summary>所有可读取的记录标识。</summary>
    public IEnumerable<string> Keys => nodes.Keys;

    /// <summary>加入一条记录，自交在后代列表中只出现一次。</summary>
    public void Add(string key, FamilyNode node)
    {
        if (!nodes.TryAdd(key, node)) return;
        foreach (string parent in node.Parents.Distinct())
        {
            if (parent is FamilyStack.Mixed or FamilyStack.Unknown) continue;
            if (!children.TryGetValue(parent, out var list)) children[parent] = list = new();
            list.Add(key);
        }
    }

    /// <summary>取得当前品系，缺失引用不推断来源。</summary>
    public FamilyNode? Find(string key) => nodes.GetValueOrDefault(key);

    /// <summary>查找本节点直接产生的品系或材料。</summary>
    public IReadOnlyList<string> Children(string key) =>
        children.TryGetValue(key, out var list) ? list : Array.Empty<string>();

    /// <summary>逐层列出全部来源，重复祖先只显示一次，遇到断链保留标识。</summary>
    public IReadOnlyList<string> Ancestors(string key)
    {
        var seen = new HashSet<string> { key };
        var result = new List<string>();
        var queue = new Queue<string>();
        queue.Enqueue(key);
        while (queue.TryDequeue(out string? id))
        {
            if (Find(id) is not { } node) continue;
            foreach (string parent in node.Parents)
            {
                if (!seen.Add(parent)) continue;
                result.Add(parent);
                queue.Enqueue(parent);
            }
        }
        return result;
    }

    /// <summary>按亲本最大已知代数计算，只有配子组合推进一代。</summary>
    public static int? Generation(bool cross, IEnumerable<int?> parents)
    {
        int generation = 0;
        foreach (int? parent in parents)
        {
            if (parent is null or < 0 or int.MaxValue) return null;
            generation = Math.Max(generation, parent.Value);
        }
        return cross ? generation + 1 : generation;
    }
}
