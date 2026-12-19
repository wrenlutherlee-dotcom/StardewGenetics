using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Base;

/// <summary>堆叠等价指纹计算使用的物品只读属性视图；不包含数量、槽位或材料身份。</summary>
internal sealed record TastingStackItemView(
    bool Supported,
    string RuntimeType,
    string QualifiedItemId,
    string Name,
    int Quality,
    uint? Color,
    string OrderData,
    int MaximumStackSize,
    IReadOnlyList<KeyValuePair<string,string>> ModData);

/// <summary>生成堆叠等价指纹所需的可信输入；记录来自 Host 只读查询并由 Core 查询校验。</summary>
internal sealed record TastingStackInput(
    TastingStackItemView Item,
    GeneticRecord Record,
    GenomeSchema Schema,
    bool RecordValidated);

/// <summary>堆叠等价指纹结果；包含独立指纹版本与稳定十六进制指纹。</summary>
internal sealed record TastingStackIdentity(int Version,string Fingerprint);

/// <summary>
/// B7.2 堆叠等价指纹：原版堆叠字段（运行类型/物品 ID/名称/品质/颜色/orderData/可堆叠性）、
/// Host 稳定物品指纹字段（排除材料/载体身份绑定的 ModData）与 Core 同源染色体遗传等价规范化。
/// 不包含数量、槽位、材料 ID、家系、来源操作或实例 ID；版本独立并与既有堆叠语义保持双向一致。
/// </summary>
internal static class TastingStackFingerprint
{
    private const string MaterialBindingKey=TastingContract.MaterialBindingKey;
    private const string CarrierBindingKey=TastingContract.CarrierBindingKey;
    private const int MaximumPloidy=256;

    /// <summary>生成完整堆叠等价身份；非法、未知或无法确认的输入返回 false 并给出稳定错误码。</summary>
    internal static bool TryCreate(TastingStackInput? input,out TastingStackIdentity? identity,out string? error)
    {
        identity=null;
        error=null;
        if(input==null)
        {
            error="stack.input_missing";
            return false;
        }
        if(!TryValidateItemView(input.Item,out error))return false;
        if(!TryCreateGeneticFingerprint(input.Record,input.Schema,input.RecordValidated,out var genetic,out error))
            return false;
        if(TryComputeItemFingerprint(input.Item) is not { } itemFingerprint)
        {
            error="stack.item_invalid";
            return false;
        }
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("Schema","stardew-genetics-tasting-stack-v1");
            writer.WriteNumber("Version",TastingContract.StackFingerprintVersion);
            writer.WriteString("ItemFingerprint",itemFingerprint);
            writer.WriteString("GeneticFingerprint",genetic);
            writer.WriteEndObject();
        }
        string fingerprint=Convert.ToHexString(SHA256.HashData(stream.ToArray()));
        if(fingerprint.Length!=64)
        {
            error="stack.fingerprint_failed";
            return false;
        }
        identity=new TastingStackIdentity(TastingContract.StackFingerprintVersion,fingerprint);
        return true;
    }

    /// <summary>计算不含数量/槽位/材料绑定的稳定物品视图指纹；用于校验原版食用载荷与食用前物品一致。</summary>
    internal static string? TryComputeItemFingerprint(TastingStackItemView? item)
    {
        if(item==null||!TryValidateItemView(item,out _))return null;
        var pairs=NormalizeModData(item.ModData);
        if(pairs==null)return null;
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("Schema","stardew-genetics-tasting-item-v1");
            writer.WriteString("RuntimeType",item.RuntimeType);
            writer.WriteString("QualifiedItemId",item.QualifiedItemId);
            writer.WriteString("Name",item.Name);
            writer.WriteNumber("Quality",item.Quality);
            if(item.Color.HasValue)writer.WriteNumber("Color",item.Color.Value);
            else writer.WriteNull("Color");
            writer.WriteString("OrderData",item.OrderData);
            writer.WriteStartArray("ModData");
            foreach(var pair in pairs)
            {
                writer.WriteStartArray();
                writer.WriteStringValue(pair.Key);
                writer.WriteStringValue(pair.Value);
                writer.WriteEndArray();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }

    /// <summary>
    /// 计算 Core 同源染色体遗传等价类的确定性指纹，语义对齐 GeneticEquivalence 与 MaterialMergeService(SameGenotype)：
    /// 同物种/结构/类别/倍性/染色体拷贝数、按染色体整型单倍型签名排序、规则指纹与注释一致性；
    /// 忽略副本编号、家系、来源操作、DataVersion 与材料 ID。
    /// </summary>
    internal static bool TryCreateGeneticFingerprint(GeneticRecord? record,GenomeSchema? schema,bool validated,
        out string? fingerprint,out string? error)
    {
        fingerprint=null;
        error=null;
        if(record?.Material==null||schema?.Identity==null||!validated)
        {
            error="genetic.input_untrusted";
            return false;
        }
        var material=record.Material;
        if(!material.Identity.IsValid||!schema.Identity.IsValid||
            !string.Equals(material.Identity.Schema.Id,schema.Identity.Id,StringComparison.Ordinal)||
            material.Identity.Schema.Version!=schema.Identity.Version)
        {
            error="genetic.schema_mismatch";
            return false;
        }
        if(!Enum.IsDefined(typeof(GeneticMaterialKind),material.Kind)||material.Ploidy<=0||
            material.Chromosomes==null||material.Genes==null||record.Annotations==null||
            record.Annotations.Permissions==null||record.Annotations.Abnormalities==null||
            record.Annotations.Modifications==null||schema.Chromosomes==null||schema.Loci==null||
            schema.Chromosomes.Count==0)
        {
            error="genetic.invalid";
            return false;
        }
        var chromosomeNumbers=schema.Chromosomes.Select(chromosome=>chromosome.Number).ToHashSet();
        if(material.Chromosomes.Keys.Any(number=>!chromosomeNumbers.Contains(number)))
        {
            error="genetic.invalid_chromosome";
            return false;
        }
        var locusById=schema.Loci.ToDictionary(locus=>locus.Id,StringComparer.Ordinal);
        foreach(var locusId in material.Genes.Keys)
        {
            if(string.IsNullOrWhiteSpace(locusId)||!locusById.ContainsKey(locusId))
            {
                error="genetic.unknown_locus";
                return false;
            }
        }
        if(material.CopyIndices!=null&&material.CopyIndices.Keys.Any(locusId=>!locusById.ContainsKey(locusId)))
        {
            error="genetic.unknown_locus";
            return false;
        }
        var permissionCopy=record.Annotations.Permissions.ToArray();
        if(permissionCopy.Any(string.IsNullOrWhiteSpace)||
            permissionCopy.Distinct(StringComparer.Ordinal).Count()!=permissionCopy.Length)
        {
            error="genetic.invalid_annotations";
            return false;
        }
        foreach(var abnormality in record.Annotations.Abnormalities)
        {
            if(abnormality==null||string.IsNullOrWhiteSpace(abnormality.RuleId)||
                string.IsNullOrWhiteSpace(abnormality.Type)||string.IsNullOrWhiteSpace(abnormality.Origin))
            {
                error="genetic.invalid_annotations";
                return false;
            }
        }
        foreach(var modification in record.Annotations.Modifications)
        {
            if(modification==null||string.IsNullOrWhiteSpace(modification.OperationId)||
                modification.SourceRecordId!=null&&string.IsNullOrWhiteSpace(modification.SourceRecordId))
            {
                error="genetic.invalid_annotations";
                return false;
            }
        }
        using var stream=new MemoryStream();
        try
        {
            using var writer=new Utf8JsonWriter(stream);
            writer.WriteStartObject();
            writer.WriteString("Schema","stardew-genetics-tasting-genetic-v1");
            writer.WriteString("SpeciesId",material.Identity.SpeciesId);
            writer.WriteString("SchemaId",material.Identity.Schema.Id);
            writer.WriteNumber("SchemaVersion",material.Identity.Schema.Version);
            writer.WriteNumber("Kind",(int)material.Kind);
            writer.WriteNumber("Ploidy",material.Ploidy);
            if(material.Identity.RuleFingerprint==null)writer.WriteNull("RuleFingerprint");
            else writer.WriteString("RuleFingerprint",material.Identity.RuleFingerprint);
            writer.WriteStartObject("Annotations");
            writer.WriteStartArray("Permissions");
            foreach(var permission in permissionCopy.OrderBy(value=>value,StringComparer.Ordinal))
                writer.WriteStringValue(permission);
            writer.WriteEndArray();
            writer.WriteStartArray("Abnormalities");
            foreach(var abnormality in record.Annotations.Abnormalities)
            {
                writer.WriteStartObject();
                writer.WriteString("RuleId",abnormality.RuleId);
                writer.WriteString("Type",abnormality.Type);
                writer.WriteString("Origin",abnormality.Origin);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("Modifications");
            foreach(var modification in record.Annotations.Modifications)
            {
                writer.WriteStartObject();
                writer.WriteString("OperationId",modification.OperationId);
                if(modification.SourceRecordId==null)writer.WriteNull("SourceRecordId");
                else writer.WriteString("SourceRecordId",modification.SourceRecordId);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteStartArray("Chromosomes");
            foreach(var chromosome in schema.Chromosomes.OrderBy(item=>item.Number))
            {
                int copies=material.Chromosomes.TryGetValue(chromosome.Number,out var explicitCopies)
                    ?explicitCopies:material.Ploidy;
                if(copies<=0||copies>MaximumPloidy)
                {
                    error="genetic.invalid_ploidy";
                    return false;
                }
                var loci=schema.Loci.Where(locus=>locus.Chromosome==chromosome.Number)
                    .OrderBy(locus=>locus.Id,StringComparer.Ordinal).ToArray();
                if(!TryChromosomeUnits(material,copies,loci,out var units))
                {
                    error="genetic.invalid_copy_positions";
                    return false;
                }
                writer.WriteStartObject();
                writer.WriteNumber("Number",chromosome.Number);
                writer.WriteNumber("Copies",copies);
                writer.WriteStartArray("Units");
                foreach(var unit in units)writer.WriteStringValue(unit);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        catch(InvalidOperationException)
        {
            error="genetic.invalid";
            return false;
        }
        fingerprint=Convert.ToHexString(SHA256.HashData(stream.ToArray()));
        return true;
    }

    private static bool TryChromosomeUnits(GeneticMaterial material,int copies,LocusSpec[] loci,
        out string[] units)
    {
        units=Array.Empty<string>();
        if(loci.Length==0)
        {
            units=Enumerable.Range(0,copies).Select(_=>string.Empty).ToArray();
            return true;
        }
        var slots=Enumerable.Range(0,copies).Select(_=>new string?[loci.Length]).ToArray();
        for(int locusIndex=0;locusIndex<loci.Length;locusIndex++)
        {
            var locus=loci[locusIndex];
            if(!material.Genes.TryGetValue(locus.Id,out var alleles))continue;
            if(alleles==null||!CopyPositions.TryGet(material,locus.Id,locus.Chromosome,out var indices)||
                indices==null||indices.Count!=alleles.Count)
                return false;
            var seen=new HashSet<int>();
            var allowedAlleles=locus.Alleles.Where(item=>item!=null).Select(item=>item.Id)
                .ToHashSet(StringComparer.Ordinal);
            for(int copy=0;copy<alleles.Count;copy++)
            {
                int position=indices[copy];
                string? allele=alleles[copy];
                if(position<0||position>=copies||!seen.Add(position)||string.IsNullOrEmpty(allele)||
                    !allowedAlleles.Contains(allele))
                    return false;
                slots[position][locusIndex]=allele;
            }
        }
        units=slots.Select(Signature).OrderBy(value=>value,StringComparer.Ordinal).ToArray();
        return true;
    }

    private static string Signature(string?[] alleles)
    {
        var builder=new StringBuilder();
        foreach(var allele in alleles)
        {
            if(allele==null)
            {
                builder.Append("!;");
                continue;
            }
            builder.Append(allele.Length.ToString(CultureInfo.InvariantCulture));
            builder.Append(':').Append(allele).Append(';');
        }
        return builder.ToString();
    }

    private static bool TryValidateItemView(TastingStackItemView? item,out string? error)
    {
        error=null;
        if(item==null||!item.Supported||string.IsNullOrWhiteSpace(item.RuntimeType)||
            string.IsNullOrWhiteSpace(item.QualifiedItemId)||item.Name==null||item.OrderData==null||
            item.Quality<0||item.MaximumStackSize<=1||item.ModData==null)
        {
            error="stack.item_invalid";
            return false;
        }
        return true;
    }

    private static List<KeyValuePair<string,string>>? NormalizeModData(
        IReadOnlyList<KeyValuePair<string,string>>? modData)
    {
        if(modData==null)return null;
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var list=new List<KeyValuePair<string,string>>();
        foreach(var pair in modData)
        {
            if(string.IsNullOrWhiteSpace(pair.Key)||pair.Value==null)return null;
            if(!seen.Add(pair.Key))return null;
            if(pair.Key==MaterialBindingKey||pair.Key==CarrierBindingKey)continue;
            list.Add(new KeyValuePair<string,string>(pair.Key,pair.Value));
        }
        list.Sort((left,right)=>StringComparer.Ordinal.Compare(left.Key,right.Key));
        return list;
    }
}
