using System.Globalization;
using System.Text;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Base;

/// <summary>
/// 品种完整基因型身份：复用 Core 遗传等价语义（物种、结构版本、类别、倍性、染色体份数、
/// 位点等位基因、副本位置/相位以及同源染色体整体置换等价），生成版本化、长度前缀、
/// 无歧义的规范基因型标识。不包含材料实例 ID、家系、注释、表型、规则指纹或本地化文本。
/// </summary>
internal static class VarietyGenotypeIdentity
{
    internal static bool TryCreate(GeneticRecord? record,GenomeSchema? schema,out string? genotypeKey)
    {
        genotypeKey=null;
        var material=record?.Material;
        if(material==null||schema==null||material.Identity==null||material.Identity.Schema!=schema.Identity)
            return false;
        if(!material.Identity.IsValid||string.IsNullOrWhiteSpace(material.Identity.SpeciesId)||
            !schema.Identity.IsValid)
            return false;
        if(!Enum.IsDefined(typeof(GeneticMaterialKind),material.Kind))
            return false;
        if(material.Ploidy<0||material.Genes==null||material.Chromosomes==null||material.CopyIndices==null)
            return false;
        if(schema.Chromosomes==null||schema.Loci==null)
            return false;
        var chromosomes=schema.Chromosomes.OrderBy(chromosome=>chromosome.Number).ToArray();
        if(chromosomes.Any(chromosome=>chromosome==null)||
            chromosomes.Select(chromosome=>chromosome.Number).Distinct().Count()!=chromosomes.Length)
            return false;
        var loci=schema.Loci.ToArray();
        if(loci.Any(locus=>locus==null||string.IsNullOrWhiteSpace(locus.Id))||
            loci.Select(locus=>locus.Id).Distinct(StringComparer.Ordinal).Count()!=loci.Length)
            return false;
        var chromosomeNumbers=chromosomes.Select(chromosome=>chromosome.Number).ToHashSet();
        foreach(var chromosome in material.Chromosomes)
        {
            if(!chromosomeNumbers.Contains(chromosome.Key)||chromosome.Value<0)return false;
        }
        var lociById=loci.ToDictionary(locus=>locus.Id,StringComparer.Ordinal);
        foreach(var gene in material.Genes)
        {
            if(!lociById.ContainsKey(gene.Key)||gene.Value==null)return false;
            if(gene.Value.Any(allele=>allele==null))return false;
        }
        foreach(var positions in material.CopyIndices)
        {
            if(!material.Genes.ContainsKey(positions.Key)||positions.Value==null)return false;
            if(positions.Value.Any(position=>position<0))return false;
        }

        var builder=new StringBuilder();
        builder.Append(VarietyContract.GenotypeKeyPrefix);
        AppendField(builder,material.Identity.SpeciesId);
        AppendField(builder,schema.Identity.Id);
        AppendInt(builder,schema.Identity.Version);
        AppendInt(builder,(int)material.Kind);
        AppendInt(builder,material.Ploidy);
        AppendInt(builder,chromosomes.Length);
        foreach(var chromosome in chromosomes)
        {
            int copies=material.Chromosomes.TryGetValue(chromosome.Number,out int explicitCopies)
                ?explicitCopies:material.Ploidy;
            if(copies<0)return false;
            var chromosomeLoci=loci.Where(locus=>locus.Chromosome==chromosome.Number)
                .OrderBy(locus=>locus.Id,StringComparer.Ordinal).ToArray();
            var slots=Enumerable.Range(0,copies).Select(_=>new string?[chromosomeLoci.Length]).ToArray();
            for(int locusIndex=0;locusIndex<chromosomeLoci.Length;locusIndex++)
            {
                var locus=chromosomeLoci[locusIndex];
                if(!CopyPositions.TryGet(material,locus.Id,chromosome.Number,out var positions))return false;
                if(!material.Genes.TryGetValue(locus.Id,out var alleles))continue;
                if(positions.Count!=alleles.Count)return false;
                var seenPositions=new HashSet<int>();
                int previous=-1;
                for(int copyIndex=0;copyIndex<positions.Count;copyIndex++)
                {
                    int slot=positions[copyIndex];
                    if(slot<0||slot>=copies||slot<=previous||!seenPositions.Add(slot))return false;
                    previous=slot;
                    slots[slot][locusIndex]=alleles[copyIndex];
                }
            }
            AppendInt(builder,chromosome.Number);
            AppendInt(builder,copies);
            foreach(var signature in slots.Select(SlotSignature).OrderBy(value=>value,StringComparer.Ordinal))
                AppendField(builder,signature);
        }
        string key=builder.ToString();
        if(key.Length>VarietyContract.MaxGenotypeKeyLength)return false;
        genotypeKey=key;
        return true;
    }

    /// <summary>校验持久化基因型键的规范结构与长度，并返回其中嵌入的身份元数据；不反序列化遗传记录。</summary>
    internal static bool TryParse(string? genotypeKey,out VarietyGenotypeDescriptor? descriptor)
    {
        descriptor=null;
        if(string.IsNullOrWhiteSpace(genotypeKey)||genotypeKey.Length>VarietyContract.MaxGenotypeKeyLength)
            return false;
        if(!genotypeKey.StartsWith(VarietyContract.GenotypeKeyPrefix,StringComparison.Ordinal))
            return false;
        for(int index=0;index<genotypeKey.Length;index++)
        {
            char value=genotypeKey[index];
            if(char.IsControl(value)||char.IsSurrogate(value))return false;
            var category=CharUnicodeInfo.GetUnicodeCategory(value);
            if(category is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                return false;
        }
        int position=VarietyContract.GenotypeKeyPrefix.Length;
        if(!ReadField(genotypeKey,ref position,out string speciesId)||
            !ReadField(genotypeKey,ref position,out string schemaId)||
            !ReadCanonicalInt(genotypeKey,ref position,out int schemaVersion)||
            !ReadCanonicalInt(genotypeKey,ref position,out int kindValue)||
            !ReadCanonicalInt(genotypeKey,ref position,out int ploidy)||
            !ReadCanonicalInt(genotypeKey,ref position,out int chromosomeCount))
            return false;
        if(string.IsNullOrWhiteSpace(speciesId)||speciesId.Length>VarietyContract.MaxSpeciesIdLength||
            string.IsNullOrWhiteSpace(schemaId)||schemaId.Length>VarietyContract.MaxSpeciesIdLength||
            schemaVersion<=0||ploidy<0||!Enum.IsDefined(typeof(GeneticMaterialKind),kindValue)||
            chromosomeCount<0||chromosomeCount>1024)
            return false;
        int previousChromosome=int.MinValue;
        for(int chromosomeIndex=0;chromosomeIndex<chromosomeCount;chromosomeIndex++)
        {
            if(!ReadCanonicalInt(genotypeKey,ref position,out int number)||
                !ReadCanonicalInt(genotypeKey,ref position,out int copies))
                return false;
            if(number<=previousChromosome||copies<0||copies>1024)return false;
            previousChromosome=number;
            for(int copy=0;copy<copies;copy++)
            {
                if(!ReadField(genotypeKey,ref position,out _))return false;
            }
        }
        if(position!=genotypeKey.Length)return false;
        descriptor=new VarietyGenotypeDescriptor(speciesId,schemaId,schemaVersion,
            (GeneticMaterialKind)kindValue,ploidy);
        return true;
    }

    private static string SlotSignature(string?[] alleles)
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

    private static void AppendField(StringBuilder builder,string value)
    {
        builder.Append(value.Length.ToString(CultureInfo.InvariantCulture));
        builder.Append(':').Append(value).Append(';');
    }

    private static void AppendInt(StringBuilder builder,int value)
    {
        string text=value.ToString(CultureInfo.InvariantCulture);
        builder.Append(text.Length.ToString(CultureInfo.InvariantCulture));
        builder.Append(':').Append(text).Append(';');
    }

    private static bool ReadField(string key,ref int position,out string value)
    {
        value=string.Empty;
        int colon=key.IndexOf(':',position);
        if(colon<=position)return false;
        int length=0;
        for(int index=position;index<colon;index++)
        {
            char digit=key[index];
            if(digit<'0'||digit>'9')return false;
            if(length>(int.MaxValue-digit-'0')/10)return false;
            length=length*10+(digit-'0');
        }
        int start=colon+1;
        if(length<0||start+length>=key.Length||key[start+length]!=';')return false;
        value=key.Substring(start,length);
        position=start+length+1;
        return true;
    }

    private static bool ReadCanonicalInt(string key,ref int position,out int value)
    {
        value=0;
        if(!ReadField(key,ref position,out string text))return false;
        if(text.Length==0||(text.Length>1&&text[0]=='0'))return false;
        if(!int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out value))return false;
        return string.Equals(value.ToString(CultureInfo.InvariantCulture),text,StringComparison.Ordinal);
    }
}

/// <summary>从权威遗传记录解析完整品种身份；仅复用 Core 校验与目录，不修改材料或公共 API。</summary>
internal static class VarietyIdentityResolver
{
    internal static bool TryResolve(GeneticRecord? record,GeneticsCatalog? catalog,IGeneticsQuery? query,
        out ResolvedVarietyIdentity? identity,out VarietyIdentityError error)
    {
        identity=null;
        error=VarietyIdentityError.None;
        if(catalog==null||!catalog.RulesFrozen||query==null)
        {
            error=VarietyIdentityError.Unavailable;
            return false;
        }
        var material=record?.Material;
        if(material==null||material.Identity==null)
        {
            error=VarietyIdentityError.InvalidMaterial;
            return false;
        }
        if(material.Kind!=GeneticMaterialKind.Individual)
        {
            error=VarietyIdentityError.UnsupportedMaterial;
            return false;
        }
        try
        {
            if(query.Validate(record!).Count!=0)
            {
                error=VarietyIdentityError.InvalidMaterial;
                return false;
            }
        }
        catch(Exception)
        {
            error=VarietyIdentityError.InvalidMaterial;
            return false;
        }
        var species=catalog.Species.FirstOrDefault(item=>item!=null&&
            string.Equals(item.Id,material.Identity.SpeciesId,StringComparison.Ordinal));
        if(species==null)
        {
            error=VarietyIdentityError.UnknownSpecies;
            return false;
        }
        var schema=catalog.Schemas.FirstOrDefault(item=>item!=null&&item.Identity==material.Identity.Schema);
        if(schema==null)
        {
            error=VarietyIdentityError.UnknownSchema;
            return false;
        }
        if(species.Schema!=schema.Identity)
        {
            error=VarietyIdentityError.ContentOutdated;
            return false;
        }
        if(!VarietyGenotypeIdentity.TryCreate(record,schema,out var key)||string.IsNullOrWhiteSpace(key))
        {
            error=VarietyIdentityError.InvalidMaterial;
            return false;
        }
        identity=new ResolvedVarietyIdentity(material.Identity.SpeciesId,schema.Identity.Id,
            schema.Identity.Version,material.Ploidy,key!);
        return true;
    }

    internal static VarietyMutationStatus ToMutationStatus(VarietyIdentityError error)=>error switch
    {
        VarietyIdentityError.UnsupportedMaterial=>VarietyMutationStatus.UnsupportedMaterial,
        VarietyIdentityError.UnknownSpecies or VarietyIdentityError.UnknownSchema or
            VarietyIdentityError.ContentOutdated=>VarietyMutationStatus.ContentOutdated,
        VarietyIdentityError.Unavailable=>VarietyMutationStatus.Unavailable,
        _=>VarietyMutationStatus.InvalidMaterial
    };
}
