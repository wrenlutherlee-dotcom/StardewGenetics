using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Localization;

/// <summary>基于权威家系节点的展示适配，不改变遗传身份。</summary>
public static class ContractLineageText
{
    public static LocalizedText Source(LineageNode node)=>
        new("StardewGenetics.Core","operation."+node.RuleId,node.RuleId);
    public static string Describe(LineageNode node,IGeneticTextResolver? resolver=null)
    {
        string T(string key,string fallback)=>new LocalizedText("StardewGenetics.Core",key,fallback).Resolve(resolver);
        var generation=node.Generation is int n?"F"+n.ToString(System.Globalization.CultureInfo.InvariantCulture):
            T("lineage.generation_unknown","Unknown generation");
        var origin=node.Status switch {
            LineageStatus.Mixed=>T("lineage.mixed","Mixed origins"),
            LineageStatus.Unknown=>T("lineage.unknown","Unknown origin"),
            _=>Source(node).Resolve(resolver)
        };
        return $"{node.Id[..Math.Min(6,node.Id.Length)]} · {generation} · {origin}";
    }
}
