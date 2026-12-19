using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Base;

/// <summary>genetics-varieties-v1 编码结果。</summary>
internal enum VarietyEncodeStatus
{
    Ok=0,
    Invalid=1,
    SizeLimitExceeded=2
}

/// <summary>
/// genetics-varieties-v1 严格编解码：版本、未知字段、重复属性、唯一 ID/身份、
/// 名称安全规则、基因型键规范格式、容量与总大小全部校验；损坏原始文本由运行时保留且禁用写入。
/// </summary>
internal static class VarietySaveStateCodec
{
    private static readonly JsonSerializerOptions Options=new()
    {
        PropertyNameCaseInsensitive=false,
        WriteIndented=false
    };

    private static readonly JsonDocumentOptions DocumentOptions=new()
    {
        MaxDepth=32
    };

    private sealed class SaveDto
    {
        public int? Version {get;set;}
        public List<VarietyDto>? Varieties {get;set;}

        [JsonExtensionData]
        public Dictionary<string,JsonElement>? Additional {get;set;}
    }

    private sealed class VarietyDto
    {
        public string? VarietyId {get;set;}
        public string? SpeciesId {get;set;}
        public string? GenotypeKey {get;set;}
        public string? Name {get;set;}
        public int? RegisteredDay {get;set;}

        [JsonExtensionData]
        public Dictionary<string,JsonElement>? Additional {get;set;}
    }

    internal static VarietyEncodeStatus TryEncode(VarietySaveState? state,out string? json)
    {
        json=null;
        if(state==null||state.Version!=VarietyContract.SaveSchemaVersion||state.Varieties==null||
            state.Varieties.Count>VarietyContract.MaxVarieties)
            return VarietyEncodeStatus.Invalid;
        var ids=new HashSet<string>(StringComparer.Ordinal);
        var identities=new HashSet<string>(StringComparer.Ordinal);
        var records=new List<VarietyRecord>(state.Varieties.Count);
        foreach(var record in state.Varieties)
        {
            if(!ValidRecord(record))return VarietyEncodeStatus.Invalid;
            if(!ids.Add(record!.VarietyId))return VarietyEncodeStatus.Invalid;
            if(!identities.Add(IdentityKey(record.SpeciesId,record.GenotypeKey)))
                return VarietyEncodeStatus.Invalid;
            records.Add(record);
        }
        records.Sort((left,right)=>StringComparer.Ordinal.Compare(left.VarietyId,right.VarietyId));
        var dto=new SaveDto
        {
            Version=VarietyContract.SaveSchemaVersion,
            Varieties=records.Select(record=>new VarietyDto
            {
                VarietyId=record.VarietyId,
                SpeciesId=record.SpeciesId,
                GenotypeKey=record.GenotypeKey,
                Name=record.Name,
                RegisteredDay=record.RegisteredDay
            }).ToList()
        };
        string encoded;
        try
        {
            encoded=JsonSerializer.Serialize(dto,Options);
        }
        catch(JsonException)
        {
            return VarietyEncodeStatus.Invalid;
        }
        catch(NotSupportedException)
        {
            return VarietyEncodeStatus.Invalid;
        }
        if(encoded.Length>VarietyContract.MaximumJsonLength)
            return VarietyEncodeStatus.SizeLimitExceeded;
        json=encoded;
        return VarietyEncodeStatus.Ok;
    }

    internal static string Encode(VarietySaveState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return TryEncode(state,out var json) switch
        {
            VarietyEncodeStatus.Ok=>json!,
            VarietyEncodeStatus.SizeLimitExceeded=>
                throw new InvalidOperationException("Variety save state exceeds maximum size."),
            _=>throw new InvalidOperationException("Invalid variety save state.")
        };
    }

    internal static bool TryDecode(string? json,out VarietySaveState? state)
    {
        state=null;
        if(string.IsNullOrWhiteSpace(json)||json.Length>VarietyContract.MaximumJsonLength)
            return false;
        if(!HasValidJsonShape(json))return false;
        SaveDto? dto;
        try
        {
            dto=JsonSerializer.Deserialize<SaveDto>(json,Options);
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(ArgumentException){return false;}
        if(dto==null||!NoExtra(dto.Additional)||dto.Version!=VarietyContract.SaveSchemaVersion||
            dto.Varieties==null||dto.Varieties.Count>VarietyContract.MaxVarieties)
            return false;
        var records=new List<VarietyRecord>(dto.Varieties.Count);
        var ids=new HashSet<string>(StringComparer.Ordinal);
        var identities=new HashSet<string>(StringComparer.Ordinal);
        foreach(var recordDto in dto.Varieties)
        {
            if(recordDto==null||!NoExtra(recordDto.Additional)||
                recordDto.VarietyId==null||recordDto.SpeciesId==null||
                recordDto.GenotypeKey==null||recordDto.Name==null||recordDto.RegisteredDay is not int day)
                return false;
            var record=new VarietyRecord(recordDto.VarietyId,recordDto.SpeciesId,recordDto.GenotypeKey,
                recordDto.Name,day);
            if(!ValidRecord(record))return false;
            if(!ids.Add(record.VarietyId))return false;
            if(!identities.Add(IdentityKey(record.SpeciesId,record.GenotypeKey)))return false;
            records.Add(record);
        }
        records.Sort((left,right)=>StringComparer.Ordinal.Compare(left.VarietyId,right.VarietyId));
        state=new VarietySaveState
        {
            Version=VarietyContract.SaveSchemaVersion,
            Varieties=records
        };
        return true;
    }

    internal static bool ValidRecord(VarietyRecord? record)
    {
        if(record==null)return false;
        if(!ValidVarietyId(record.VarietyId))return false;
        if(!ValidSpeciesId(record.SpeciesId))return false;
        if(!VarietyNameRules.TryNormalize(record.Name,out var normalized,out var nameError)||
            nameError!=VarietyNameError.None||!string.Equals(normalized,record.Name,StringComparison.Ordinal))
            return false;
        if(record.RegisteredDay<0)return false;
        if(!VarietyGenotypeIdentity.TryParse(record.GenotypeKey,out var descriptor)||descriptor==null)
            return false;
        if(!string.Equals(descriptor.SpeciesId,record.SpeciesId,StringComparison.Ordinal))return false;
        return descriptor.Kind==GeneticMaterialKind.Individual;
    }

    internal static bool ValidVarietyId(string? value)
    {
        if(value==null||value.Length!=36||!value.StartsWith(VarietyContract.VarietyIdPrefix,StringComparison.Ordinal))
            return false;
        for(int index=VarietyContract.VarietyIdPrefix.Length;index<value.Length;index++)
        {
            char digit=value[index];
            if(!(digit>='0'&&digit<='9'||digit>='a'&&digit<='f'))return false;
        }
        return true;
    }

    internal static bool ValidSpeciesId(string? value)
    {
        if(string.IsNullOrWhiteSpace(value)||value.Length>VarietyContract.MaxSpeciesIdLength)return false;
        foreach(char character in value)
        {
            if(char.IsControl(character)||char.IsSurrogate(character))return false;
            var category=CharUnicodeInfo.GetUnicodeCategory(character);
            if(category is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                return false;
        }
        return true;
    }

    private static string IdentityKey(string speciesId,string genotypeKey)=>
        string.Concat(speciesId.Length.ToString(CultureInfo.InvariantCulture),":",speciesId,"|",genotypeKey);

    private static bool NoExtra(Dictionary<string,JsonElement>? additional)=>additional==null||additional.Count==0;

    private static bool HasValidJsonShape(string json)
    {
        try
        {
            using var document=JsonDocument.Parse(json,DocumentOptions);
            if(document.RootElement.ValueKind!=JsonValueKind.Object)return false;
            return !HasDuplicateProperties(document.RootElement);
        }
        catch(JsonException){return false;}
    }

    private static bool HasDuplicateProperties(JsonElement element)
    {
        switch(element.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var property in element.EnumerateObject())
                {
                    if(!names.Add(property.Name))return true;
                    if(HasDuplicateProperties(property.Value))return true;
                }
                return false;
            }
            case JsonValueKind.Array:
                foreach(var item in element.EnumerateArray())
                {
                    if(HasDuplicateProperties(item))return true;
                }
                return false;
            default:
                return false;
        }
    }
}
