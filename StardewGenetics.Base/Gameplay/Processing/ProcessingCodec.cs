using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace StardewGenetics.Base;

/// <summary>
/// B7.3-A 加工产品确定性编解码与双指纹：
/// 稳定字段/键序规范化 JSON、UTF-8 16 KiB 边界、递归重复键与严格枚举/数值/容量校验；
/// 完整性指纹覆盖完整数据契约字段（排除自身），堆叠等价指纹仅覆盖规范化产品行为信息。
/// </summary>
internal static class ProcessingProductCodec
{
    private static readonly JsonDocumentOptions DocumentOptions=new()
    {
        MaxDepth=8,
        AllowTrailingCommas=false,
        CommentHandling=JsonCommentHandling.Disallow
    };

    private static readonly UTF8Encoding StrictUtf8=new(false,true);

    private static readonly string[] RequiredFields=
    {
        "SchemaVersion","SaveId","ProductKind","MachineId","SourceItemId","SourceSpeciesId",
        "RuleId","RuleRevision","ProcessedPhenotype","EconomicEffects",
        "IntegrityFingerprintVersion","StackFingerprintVersion","IntegrityFingerprint"
    };

    private static readonly HashSet<string> RequiredFieldSet=new(RequiredFields,StringComparer.Ordinal);

    private static readonly string[] PhenotypeFields={"EffectId","Presence","NumericValue","DiscreteValues"};
    private static readonly HashSet<string> PhenotypeFieldSet=new(PhenotypeFields,StringComparer.Ordinal);
    private static readonly string[] EconomicFields={"EffectId","Value"};
    private static readonly HashSet<string> EconomicFieldSet=new(EconomicFields,StringComparer.Ordinal);

    /// <summary>构造规范化加工产品并计算完整性指纹；非法结构或越界值返回 false。</summary>
    internal static bool TryCreateProduct(string? saveId,string? productKind,string? machineId,
        string? sourceItemId,string? sourceSpeciesId,string? ruleId,string? ruleRevision,
        IReadOnlyList<ProcessingPhenotypeEntry>? phenotype,IReadOnlyList<ProcessingEconomicEffect>? economicEffects,
        out ProcessedProductData? product,out string? error)
    {
        product=null;
        error=null;
        if(!IsValidIdentifier(saveId)||!IsValidIdentifier(productKind)||!IsValidIdentifier(machineId)||
            !IsValidIdentifier(sourceItemId)||(sourceSpeciesId!=null&&!IsValidIdentifier(sourceSpeciesId))||
            !IsValidIdentifier(ruleId)||!IsValidIdentifier(ruleRevision))
        {
            error="processing.invalid_identifier";
            return false;
        }
        var entries=new List<ProcessingPhenotypeEntry>();
        var seenEffects=new HashSet<string>(StringComparer.Ordinal);
        if(phenotype!=null)
        {
            if(phenotype.Count>ProcessingContract.MaxPhenotypeEntries)
            {
                error="processing.too_many_phenotype_entries";
                return false;
            }
            foreach(var item in phenotype)
            {
                if(item?.Entry==null||!IsValidIdentifier(item.EffectId)||!seenEffects.Add(item.EffectId))
                {
                    error="processing.invalid_phenotype_entry";
                    return false;
                }
                var normalized=NormalizeEntry(item.EffectId,item.Entry,out error);
                if(normalized==null)return false;
                entries.Add(normalized);
            }
        }
        entries.Sort((left,right)=>StringComparer.Ordinal.Compare(left.EffectId,right.EffectId));
        var economics=new List<ProcessingEconomicEffect>();
        var seenEconomics=new HashSet<string>(StringComparer.Ordinal);
        if(economicEffects!=null)
        {
            if(economicEffects.Count>ProcessingContract.MaxEconomicEffectEntries)
            {
                error="processing.too_many_economic_effects";
                return false;
            }
            foreach(var economic in economicEffects)
            {
                if(economic==null||!ProcessingEconomicEffectIds.IsKnown(economic.EffectId)||
                    !seenEconomics.Add(economic.EffectId))
                {
                    error="processing.invalid_economic_effect";
                    return false;
                }
                if(!ProcessingMath.TryFinalizeNumeric(economic.Value,null,null,out var value))
                {
                    error="processing.invalid_numeric_value";
                    return false;
                }
                economics.Add(new ProcessingEconomicEffect(economic.EffectId,value));
            }
        }
        economics.Sort((left,right)=>StringComparer.Ordinal.Compare(left.EffectId,right.EffectId));
        var candidate=new ProcessedProductData(ProcessingContract.SchemaVersion,saveId!,productKind!,machineId!,
            sourceItemId!,sourceSpeciesId,ruleId!,ruleRevision!,Array.AsReadOnly(entries.ToArray()),
            Array.AsReadOnly(economics.ToArray()),ProcessingContract.IntegrityFingerprintVersion,
            ProcessingContract.StackFingerprintVersion,string.Empty);
        string fingerprint=ComputeIntegrityFingerprint(candidate);
        if(!IsValidFingerprint(fingerprint))
        {
            error="processing.fingerprint_failed";
            return false;
        }
        product=candidate with {IntegrityFingerprint=fingerprint};
        return true;
    }

    private static ProcessingPhenotypeEntry? NormalizeEntry(string effectId,PhenotypeEntry entry,out string? error)
    {
        error=null;
        switch(entry.Presence)
        {
            case PhenotypePresence.PresentNumeric:
            {
                if(!entry.NumericValue.HasValue||entry.DiscreteValues.Count!=0)
                {
                    error="processing.invalid_phenotype_entry";
                    return null;
                }
                if(!ProcessingMath.TryFinalizeNumeric(entry.NumericValue.Value,null,null,out var value))
                {
                    error="processing.invalid_numeric_value";
                    return null;
                }
                return new ProcessingPhenotypeEntry(effectId,PhenotypeEntry.Numeric(value));
            }
            case PhenotypePresence.PresentDiscrete:
            {
                if(entry.NumericValue.HasValue||entry.DiscreteValues.Count==0||
                    entry.DiscreteValues.Count>ProcessingContract.MaxDiscreteValues)
                {
                    error="processing.invalid_discrete_values";
                    return null;
                }
                var values=new List<string>();
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach(var value in entry.DiscreteValues)
                {
                    if(!IsValidDiscreteValue(value)||!seen.Add(value))
                    {
                        error="processing.invalid_discrete_values";
                        return null;
                    }
                    values.Add(value);
                }
                values.Sort(StringComparer.Ordinal);
                return new ProcessingPhenotypeEntry(effectId,
                    PhenotypeEntry.Discrete(values));
            }
            default:
                error="processing.invalid_phenotype_entry";
                return null;
        }
    }

    /// <summary>编码为规范化紧凑 JSON；UTF-8 字节数超过 16 KiB 时返回 SizeLimitExceeded。</summary>
    internal static ProcessingEncodeStatus TryEncode(ProcessedProductData? product,out string? json,out string? error)
    {
        json=null;
        error=null;
        if(product==null||!TryValidateProduct(product,null,out error))
            return ProcessingEncodeStatus.Invalid;
        byte[] bytes;
        try
        {
            using var stream=new MemoryStream();
            using(var writer=new Utf8JsonWriter(stream))
                WriteProduct(writer,product,includeFingerprint:true);
            bytes=stream.ToArray();
        }
        catch(InvalidOperationException)
        {
            error="processing.invalid_data";
            return ProcessingEncodeStatus.Invalid;
        }
        if(bytes.Length>ProcessingContract.MaxJsonBytes)
        {
            error="processing.size_limit_exceeded";
            return ProcessingEncodeStatus.SizeLimitExceeded;
        }
        try
        {
            json=StrictUtf8.GetString(bytes);
        }
        catch(DecoderFallbackException)
        {
            error="processing.invalid_data";
            return ProcessingEncodeStatus.Invalid;
        }
        return ProcessingEncodeStatus.Ok;
    }

    internal static string Encode(ProcessedProductData product)
    {
        ArgumentNullException.ThrowIfNull(product);
        return TryEncode(product,out var json,out _) switch
        {
            ProcessingEncodeStatus.Ok=>json!,
            ProcessingEncodeStatus.SizeLimitExceeded=>
                throw new InvalidOperationException("Processed product data exceeds 16 KiB UTF-8 limit."),
            _=>throw new InvalidOperationException("Invalid processed product data.")
        };
    }

    /// <summary>严格解码加工产品 JSON；任意非法、超限、跨存档或篡改状态进入隔离且保留原始字符串。</summary>
    internal static bool TryDecode(string? json,string? expectedSaveId,out ProcessingDecodeResult result)
    {
        string raw=json??string.Empty;
        result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.EmptyData,
            "Processed product data is empty.");
        if(string.IsNullOrWhiteSpace(json))return false;
        int byteCount;
        try
        {
            byteCount=StrictUtf8.GetByteCount(json);
        }
        catch(EncoderFallbackException)
        {
            result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.InvalidStructure,
                "Processed product data contains invalid UTF-16.");
            return false;
        }
        if(byteCount>ProcessingContract.MaxJsonBytes)
        {
            result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.SizeLimitExceeded,
                $"Processed product UTF-8 size {byteCount} exceeds {ProcessingContract.MaxJsonBytes} bytes.");
            return false;
        }
        JsonDocument document;
        try
        {
            document=JsonDocument.Parse(json,DocumentOptions);
        }
        catch(JsonException)
        {
            result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.InvalidJson,
                "Processed product data is not valid bounded JSON.");
            return false;
        }
        using(document)
        {
            var root=document.RootElement;
            if(root.ValueKind!=JsonValueKind.Object)
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.InvalidStructure,
                    "Processed product root must be an object.");
                return false;
            }
            if(HasDuplicateProperties(root))
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.DuplicateField,
                    "Processed product JSON contains duplicate object keys.");
                return false;
            }
            var fields=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
            foreach(var property in root.EnumerateObject())fields[property.Name]=property.Value;
            if(!fields.TryGetValue("SchemaVersion",out var schemaElement))
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.MissingField,
                    "Missing required field 'SchemaVersion'.");
                return false;
            }
            if(!TryReadInt(schemaElement,out int schemaVersion))
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.InvalidFieldType,
                    "Field 'SchemaVersion' must be an integer.");
                return false;
            }
            if(schemaVersion!=ProcessingContract.SchemaVersion)
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.UnsupportedSchemaVersion,
                    $"Unsupported processing product SchemaVersion '{schemaVersion}'.");
                return false;
            }
            foreach(var name in fields.Keys.OrderBy(key=>key,StringComparer.Ordinal))
            {
                if(!RequiredFieldSet.Contains(name))
                {
                    result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.UnknownField,
                        $"Unknown processing product field '{name}'.");
                    return false;
                }
            }
            foreach(var name in RequiredFields)
            {
                if(!fields.ContainsKey(name))
                {
                    result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.MissingField,
                        $"Missing required field '{name}'.");
                    return false;
                }
            }
            if(!TryReadIdentifier(fields["SaveId"],"SaveId",out string saveId,out var failure)||
                !TryReadIdentifier(fields["ProductKind"],"ProductKind",out string productKind,out failure)||
                !TryReadIdentifier(fields["MachineId"],"MachineId",out string machineId,out failure)||
                !TryReadIdentifier(fields["SourceItemId"],"SourceItemId",out string sourceItemId,out failure)||
                !TryReadIdentifier(fields["RuleId"],"RuleId",out string ruleId,out failure)||
                !TryReadIdentifier(fields["RuleRevision"],"RuleRevision",out string ruleRevision,out failure))
            {
                result=ProcessingDecodeResult.Isolated(raw,failure.Reason,failure.Message);
                return false;
            }
            string? sourceSpeciesId=null;
            var speciesElement=fields["SourceSpeciesId"];
            if(speciesElement.ValueKind==JsonValueKind.String)
            {
                if(!TryReadIdentifier(speciesElement,"SourceSpeciesId",out var species,out failure))
                {
                    result=ProcessingDecodeResult.Isolated(raw,failure.Reason,failure.Message);
                    return false;
                }
                sourceSpeciesId=species;
            }
            else if(speciesElement.ValueKind!=JsonValueKind.Null)
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.InvalidFieldType,
                    "Field 'SourceSpeciesId' must be a string or null.");
                return false;
            }
            if(!TryReadInt(fields["IntegrityFingerprintVersion"],out int integrityVersion))
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.InvalidFieldType,
                    "Field 'IntegrityFingerprintVersion' must be an integer.");
                return false;
            }
            if(integrityVersion!=ProcessingContract.IntegrityFingerprintVersion)
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.UnsupportedIntegrityFingerprintVersion,
                    $"Unsupported IntegrityFingerprintVersion '{integrityVersion}'.");
                return false;
            }
            if(!TryReadInt(fields["StackFingerprintVersion"],out int stackVersion))
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.InvalidFieldType,
                    "Field 'StackFingerprintVersion' must be an integer.");
                return false;
            }
            if(stackVersion!=ProcessingContract.StackFingerprintVersion)
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.UnsupportedStackFingerprintVersion,
                    $"Unsupported StackFingerprintVersion '{stackVersion}'.");
                return false;
            }
            var fingerprintElement=fields["IntegrityFingerprint"];
            if(fingerprintElement.ValueKind!=JsonValueKind.String)
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.InvalidFieldType,
                    "Field 'IntegrityFingerprint' must be a string.");
                return false;
            }
            string storedFingerprint=fingerprintElement.GetString()??string.Empty;
            if(!IsValidFingerprint(storedFingerprint))
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.InvalidData,
                    "Field 'IntegrityFingerprint' is not a 64-character lowercase SHA-256 hex string.");
                return false;
            }
            var phenotype=ParsePhenotype(raw,fields["ProcessedPhenotype"],out var phenotypeFailure);
            if(phenotype==null)
            {
                result=ProcessingDecodeResult.Isolated(raw,phenotypeFailure.Reason,phenotypeFailure.Message);
                return false;
            }
            var economics=ParseEconomics(raw,fields["EconomicEffects"],out var economicFailure);
            if(economics==null)
            {
                result=ProcessingDecodeResult.Isolated(raw,economicFailure.Reason,economicFailure.Message);
                return false;
            }
            var candidate=new ProcessedProductData(schemaVersion,saveId,productKind,machineId,sourceItemId,
                sourceSpeciesId,ruleId,ruleRevision,Array.AsReadOnly(phenotype.ToArray()),
                Array.AsReadOnly(economics.ToArray()),integrityVersion,stackVersion,storedFingerprint);
            string expected=ComputeIntegrityFingerprint(candidate);
            if(!string.Equals(expected,storedFingerprint,StringComparison.Ordinal))
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.IntegrityMismatch,
                    "Processed product integrity fingerprint does not match its content.");
                return false;
            }
            if(expectedSaveId!=null&&!string.Equals(expectedSaveId,saveId,StringComparison.Ordinal))
            {
                result=ProcessingDecodeResult.Isolated(raw,ProcessingIsolationReason.CrossSave,
                    "Processed product belongs to a different save.");
                return false;
            }
            result=ProcessingDecodeResult.Valid(candidate);
            return true;
        }
    }

    private static List<ProcessingPhenotypeEntry>? ParsePhenotype(string raw,JsonElement element,
        out (ProcessingIsolationReason Reason,string Message) failure)
    {
        failure=default;
        if(element.ValueKind!=JsonValueKind.Array)
        {
            failure=(ProcessingIsolationReason.InvalidFieldType,"Field 'ProcessedPhenotype' must be an array.");
            return null;
        }
        int count=element.GetArrayLength();
        if(count>ProcessingContract.MaxPhenotypeEntries)
        {
            failure=(ProcessingIsolationReason.TooManyPhenotypeEntries,
                $"ProcessedPhenotype exceeds maximum {ProcessingContract.MaxPhenotypeEntries} entries.");
            return null;
        }
        var entries=new List<ProcessingPhenotypeEntry>(count);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var item in element.EnumerateArray())
        {
            if(item.ValueKind!=JsonValueKind.Object)
            {
                failure=(ProcessingIsolationReason.InvalidPhenotypeEntry,
                    "ProcessedPhenotype entry must be an object.");
                return null;
            }
            var fields=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
            foreach(var property in item.EnumerateObject())fields[property.Name]=property.Value;
            foreach(var name in fields.Keys.OrderBy(key=>key,StringComparer.Ordinal))
            {
                if(!PhenotypeFieldSet.Contains(name))
                {
                    failure=(ProcessingIsolationReason.UnknownField,
                        $"Unknown ProcessedPhenotype field '{name}'.");
                    return null;
                }
            }
            foreach(var name in PhenotypeFields)
            {
                if(!fields.ContainsKey(name))
                {
                    failure=(ProcessingIsolationReason.MissingField,
                        $"Missing ProcessedPhenotype field '{name}'.");
                    return null;
                }
            }
            if(!TryReadIdentifier(fields["EffectId"],"ProcessedPhenotype.EffectId",out var effectId,out var idFailure))
            {
                failure=idFailure;
                return null;
            }
            if(!seen.Add(effectId))
            {
                failure=(ProcessingIsolationReason.InvalidPhenotypeEntry,
                    $"Duplicate ProcessedPhenotype EffectId '{effectId}'.");
                return null;
            }
            if(!TryReadInt(fields["Presence"],out int presence))
            {
                failure=(ProcessingIsolationReason.InvalidFieldType,
                    "ProcessedPhenotype.Presence must be an integer.");
                return null;
            }
            if(presence==(int)PhenotypePresence.PresentNumeric)
            {
                var numericElement=fields["NumericValue"];
                if(numericElement.ValueKind!=JsonValueKind.Number||!numericElement.TryGetDecimal(out var number))
                {
                    failure=(ProcessingIsolationReason.InvalidNumericValue,
                        "Numeric phenotype entry requires a valid decimal NumericValue.");
                    return null;
                }
                if(!ValidateStoredNumber(number))
                {
                    failure=(ProcessingIsolationReason.InvalidNumericValue,
                        "Numeric phenotype value exceeds bounds or precision.");
                    return null;
                }
                var discreteElement=fields["DiscreteValues"];
                if(discreteElement.ValueKind!=JsonValueKind.Array||discreteElement.GetArrayLength()!=0)
                {
                    failure=(ProcessingIsolationReason.InvalidDiscreteValues,
                        "Numeric phenotype entry must have empty DiscreteValues.");
                    return null;
                }
                entries.Add(new ProcessingPhenotypeEntry(effectId,PhenotypeEntry.Numeric(number==0m?0m:number)));
            }
            else if(presence==(int)PhenotypePresence.PresentDiscrete)
            {
                if(fields["NumericValue"].ValueKind!=JsonValueKind.Null)
                {
                    failure=(ProcessingIsolationReason.InvalidFieldType,
                        "Discrete phenotype entry NumericValue must be null.");
                    return null;
                }
                var discreteElement=fields["DiscreteValues"];
                if(discreteElement.ValueKind!=JsonValueKind.Array||discreteElement.GetArrayLength()==0||
                    discreteElement.GetArrayLength()>ProcessingContract.MaxDiscreteValues)
                {
                    failure=(ProcessingIsolationReason.InvalidDiscreteValues,
                        $"Discrete phenotype values must contain 1..{ProcessingContract.MaxDiscreteValues} entries.");
                    return null;
                }
                var values=new List<string>();
                var seenValues=new HashSet<string>(StringComparer.Ordinal);
                foreach(var valueElement in discreteElement.EnumerateArray())
                {
                    if(valueElement.ValueKind!=JsonValueKind.String)
                    {
                        failure=(ProcessingIsolationReason.InvalidDiscreteValues,
                            "Discrete phenotype values must be strings.");
                        return null;
                    }
                    string value=valueElement.GetString()??string.Empty;
                    if(!IsValidDiscreteValue(value)||!seenValues.Add(value))
                    {
                        failure=(ProcessingIsolationReason.InvalidDiscreteValues,
                            "Discrete phenotype contains an invalid or duplicate value.");
                        return null;
                    }
                    values.Add(value);
                }
                values.Sort(StringComparer.Ordinal);
                entries.Add(new ProcessingPhenotypeEntry(effectId,PhenotypeEntry.Discrete(values)));
            }
            else
            {
                failure=(ProcessingIsolationReason.InvalidEnum,
                    $"Unsupported phenotype Presence '{presence}'.");
                return null;
            }
        }
        entries.Sort((left,right)=>StringComparer.Ordinal.Compare(left.EffectId,right.EffectId));
        return entries;
    }

    private static List<ProcessingEconomicEffect>? ParseEconomics(string raw,JsonElement element,
        out (ProcessingIsolationReason Reason,string Message) failure)
    {
        failure=default;
        if(element.ValueKind!=JsonValueKind.Array)
        {
            failure=(ProcessingIsolationReason.InvalidFieldType,"Field 'EconomicEffects' must be an array.");
            return null;
        }
        int count=element.GetArrayLength();
        if(count>ProcessingContract.MaxEconomicEffectEntries)
        {
            failure=(ProcessingIsolationReason.TooManyEconomicEffects,
                $"EconomicEffects exceeds maximum {ProcessingContract.MaxEconomicEffectEntries} entries.");
            return null;
        }
        var result=new List<ProcessingEconomicEffect>(count);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var item in element.EnumerateArray())
        {
            if(item.ValueKind!=JsonValueKind.Object)
            {
                failure=(ProcessingIsolationReason.InvalidEconomicEffect,
                    "EconomicEffects entry must be an object.");
                return null;
            }
            var fields=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
            foreach(var property in item.EnumerateObject())fields[property.Name]=property.Value;
            foreach(var name in fields.Keys.OrderBy(key=>key,StringComparer.Ordinal))
            {
                if(!EconomicFieldSet.Contains(name))
                {
                    failure=(ProcessingIsolationReason.UnknownField,
                        $"Unknown EconomicEffects field '{name}'.");
                    return null;
                }
            }
            foreach(var name in EconomicFields)
            {
                if(!fields.ContainsKey(name))
                {
                    failure=(ProcessingIsolationReason.MissingField,
                        $"Missing EconomicEffects field '{name}'.");
                    return null;
                }
            }
            if(!TryReadIdentifier(fields["EffectId"],"EconomicEffects.EffectId",out var effectId,out var idFailure))
            {
                failure=idFailure;
                return null;
            }
            if(!ProcessingEconomicEffectIds.IsKnown(effectId))
            {
                failure=(ProcessingIsolationReason.InvalidEconomicEffect,
                    $"Unsupported product economic effect '{effectId}'.");
                return null;
            }
            if(!seen.Add(effectId))
            {
                failure=(ProcessingIsolationReason.InvalidEconomicEffect,
                    $"Duplicate EconomicEffects EffectId '{effectId}'.");
                return null;
            }
            var valueElement=fields["Value"];
            if(valueElement.ValueKind!=JsonValueKind.Number||!valueElement.TryGetDecimal(out var value)||
                !ValidateStoredNumber(value))
            {
                failure=(ProcessingIsolationReason.InvalidNumericValue,
                    "EconomicEffects Value must be a bounded 6-decimal number.");
                return null;
            }
            result.Add(new ProcessingEconomicEffect(effectId,value==0m?0m:value));
        }
        result.Sort((left,right)=>StringComparer.Ordinal.Compare(left.EffectId,right.EffectId));
        return result;
    }

    private static bool ValidateStoredNumber(decimal value)=>
        value<=ProcessingContract.MaxAbsoluteNumericValue&&value>=-ProcessingContract.MaxAbsoluteNumericValue&&
        ProcessingMath.HasSupportedPrecision(value);

    private static bool TryReadInt(JsonElement element,out int value)
    {
        value=0;
        if(element.ValueKind!=JsonValueKind.Number)return false;
        return element.TryGetInt32(out value);
    }

    private static bool TryReadIdentifier(JsonElement element,string field,out string value,
        out (ProcessingIsolationReason Reason,string Message) failure)
    {
        value=string.Empty;
        failure=default;
        if(element.ValueKind!=JsonValueKind.String)
        {
            failure=(ProcessingIsolationReason.InvalidFieldType,$"Field '{field}' must be a string.");
            return false;
        }
        string text=element.GetString()??string.Empty;
        if(!IsValidIdentifier(text))
        {
            failure=(ProcessingIsolationReason.InvalidIdentifier,$"Field '{field}' is empty or invalid.");
            return false;
        }
        value=text;
        return true;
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

    /// <summary>校验产品结构与完整性指纹；用于评价适配器与编码前检查。</summary>
    internal static bool TryValidateProduct(ProcessedProductData? product,string? expectedSaveId,out string? error)
    {
        error=null;
        if(product==null)
        {
            error="processing.product_missing";
            return false;
        }
        if(product.SchemaVersion!=ProcessingContract.SchemaVersion)
        {
            error="processing.unsupported_schema_version";
            return false;
        }
        if(product.IntegrityFingerprintVersion!=ProcessingContract.IntegrityFingerprintVersion)
        {
            error="processing.unsupported_integrity_fingerprint_version";
            return false;
        }
        if(product.StackFingerprintVersion!=ProcessingContract.StackFingerprintVersion)
        {
            error="processing.unsupported_stack_fingerprint_version";
            return false;
        }
        if(!IsValidIdentifier(product.SaveId)||!IsValidIdentifier(product.ProductKind)||
            !IsValidIdentifier(product.MachineId)||!IsValidIdentifier(product.SourceItemId)||
            (product.SourceSpeciesId!=null&&!IsValidIdentifier(product.SourceSpeciesId))||
            !IsValidIdentifier(product.RuleId)||!IsValidIdentifier(product.RuleRevision))
        {
            error="processing.invalid_identifier";
            return false;
        }
        if(!IsValidFingerprint(product.IntegrityFingerprint))
        {
            error="processing.invalid_integrity_fingerprint";
            return false;
        }
        if(!ValidatePhenotypeCollection(product.ProcessedPhenotype,out error)||
            !ValidateEconomicCollection(product.EconomicEffects,out error))
            return false;
        if(!string.Equals(ComputeIntegrityFingerprint(product),product.IntegrityFingerprint,StringComparison.Ordinal))
        {
            error="processing.integrity_mismatch";
            return false;
        }
        if(expectedSaveId!=null&&!string.Equals(expectedSaveId,product.SaveId,StringComparison.Ordinal))
        {
            error="processing.cross_save";
            return false;
        }
        return true;
    }

    private static bool ValidatePhenotypeCollection(IReadOnlyList<ProcessingPhenotypeEntry>? entries,out string? error)
    {
        error=null;
        if(entries==null)
        {
            error="processing.invalid_phenotype_entry";
            return false;
        }
        if(entries.Count>ProcessingContract.MaxPhenotypeEntries)
        {
            error="processing.too_many_phenotype_entries";
            return false;
        }
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var item in entries)
        {
            if(item?.Entry==null||!IsValidIdentifier(item.EffectId)||!seen.Add(item.EffectId))
            {
                error="processing.invalid_phenotype_entry";
                return false;
            }
            var entry=item.Entry;
            if(entry.Presence==PhenotypePresence.PresentNumeric)
            {
                if(!entry.NumericValue.HasValue||entry.DiscreteValues.Count!=0||
                    !ValidateStoredNumber(entry.NumericValue.Value))
                {
                    error="processing.invalid_numeric_value";
                    return false;
                }
            }
            else if(entry.Presence==PhenotypePresence.PresentDiscrete)
            {
                if(entry.NumericValue.HasValue||entry.DiscreteValues.Count==0||
                    entry.DiscreteValues.Count>ProcessingContract.MaxDiscreteValues)
                {
                    error="processing.invalid_discrete_values";
                    return false;
                }
                var values=new HashSet<string>(StringComparer.Ordinal);
                foreach(var value in entry.DiscreteValues)
                {
                    if(!IsValidDiscreteValue(value)||!values.Add(value))
                    {
                        error="processing.invalid_discrete_values";
                        return false;
                    }
                }
            }
            else
            {
                error="processing.invalid_phenotype_entry";
                return false;
            }
        }
        return true;
    }

    private static bool ValidateEconomicCollection(IReadOnlyList<ProcessingEconomicEffect>? effects,out string? error)
    {
        error=null;
        if(effects==null)
        {
            error="processing.invalid_economic_effect";
            return false;
        }
        if(effects.Count>ProcessingContract.MaxEconomicEffectEntries)
        {
            error="processing.too_many_economic_effects";
            return false;
        }
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var item in effects)
        {
            if(item==null||!ProcessingEconomicEffectIds.IsKnown(item.EffectId)||!seen.Add(item.EffectId)||
                !ValidateStoredNumber(item.Value))
            {
                error="processing.invalid_economic_effect";
                return false;
            }
        }
        return true;
    }

    private static bool ValidateBehaviorContent(ProcessedProductData? product,out string? error)
    {
        error=null;
        if(product==null)
        {
            error="processing.product_missing";
            return false;
        }
        if(product.StackFingerprintVersion!=ProcessingContract.StackFingerprintVersion)
        {
            error="processing.unsupported_stack_fingerprint_version";
            return false;
        }
        if(!IsValidIdentifier(product.ProductKind))
        {
            error="processing.invalid_identifier";
            return false;
        }
        return ValidatePhenotypeCollection(product.ProcessedPhenotype,out error)&&
            ValidateEconomicCollection(product.EconomicEffects,out error);
    }

    /// <summary>完整性指纹：规范化完整数据契约（排除完整性指纹自身）的域隔离 SHA-256。</summary>
    internal static string ComputeIntegrityFingerprint(ProcessedProductData product)
    {
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
            WriteProduct(writer,product,includeFingerprint:false);
        return Hash(ProcessingContract.IntegrityFingerprintDomain,stream.ToArray());
    }

    /// <summary>堆叠等价指纹：仅包含产品类别、规范化加工表型及产品经济效果，排除来源摘要与规则版本。</summary>
    internal static bool TryCreateStackIdentity(ProcessedProductData? product,out ProcessingStackIdentity? identity,
        out string? error)
    {
        identity=null;
        if(!ValidateBehaviorContent(product,out error))return false;
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
            WriteBehavior(writer,product!);
        string fingerprint=Hash(ProcessingContract.StackFingerprintDomain,stream.ToArray());
        identity=new ProcessingStackIdentity(ProcessingContract.StackFingerprintVersion,fingerprint);
        return true;
    }

    /// <summary>生成堆叠等价身份；非法产品返回 null。</summary>
    internal static ProcessingStackIdentity? TryCreateStackIdentity(ProcessedProductData? product)=>
        TryCreateStackIdentity(product,out var identity,out _)?identity:null;

    private static void WriteProduct(Utf8JsonWriter writer,ProcessedProductData product,bool includeFingerprint)
    {
        writer.WriteStartObject();
        writer.WriteNumber("SchemaVersion",product.SchemaVersion);
        writer.WriteString("SaveId",product.SaveId);
        writer.WriteString("ProductKind",product.ProductKind);
        writer.WriteString("MachineId",product.MachineId);
        writer.WriteString("SourceItemId",product.SourceItemId);
        if(product.SourceSpeciesId==null)writer.WriteNull("SourceSpeciesId");
        else writer.WriteString("SourceSpeciesId",product.SourceSpeciesId);
        writer.WriteString("RuleId",product.RuleId);
        writer.WriteString("RuleRevision",product.RuleRevision);
        WritePhenotype(writer,product.ProcessedPhenotype??Array.Empty<ProcessingPhenotypeEntry>());
        WriteEconomics(writer,product.EconomicEffects??Array.Empty<ProcessingEconomicEffect>());
        writer.WriteNumber("IntegrityFingerprintVersion",product.IntegrityFingerprintVersion);
        writer.WriteNumber("StackFingerprintVersion",product.StackFingerprintVersion);
        if(includeFingerprint)writer.WriteString("IntegrityFingerprint",product.IntegrityFingerprint);
        writer.WriteEndObject();
    }

    private static void WriteBehavior(Utf8JsonWriter writer,ProcessedProductData product)
    {
        writer.WriteStartObject();
        writer.WriteNumber("Version",product.StackFingerprintVersion);
        writer.WriteString("ProductKind",product.ProductKind);
        WritePhenotype(writer,product.ProcessedPhenotype);
        WriteEconomics(writer,product.EconomicEffects);
        writer.WriteEndObject();
    }

    private static void WritePhenotype(Utf8JsonWriter writer,IReadOnlyList<ProcessingPhenotypeEntry> entries)
    {
        writer.WriteStartArray("ProcessedPhenotype");
        foreach(var item in entries.OrderBy(entry=>entry.EffectId,StringComparer.Ordinal))
        {
            writer.WriteStartObject();
            writer.WriteString("EffectId",item.EffectId);
            writer.WriteNumber("Presence",(int)item.Entry.Presence);
            if(item.Entry.Presence==PhenotypePresence.PresentNumeric)
            {
                WriteDecimal(writer,"NumericValue",item.Entry.NumericValue??0m);
                writer.WriteStartArray("DiscreteValues");
                writer.WriteEndArray();
            }
            else
            {
                writer.WriteNull("NumericValue");
                writer.WriteStartArray("DiscreteValues");
                foreach(var value in item.Entry.DiscreteValues.OrderBy(text=>text,StringComparer.Ordinal))
                    writer.WriteStringValue(value);
                writer.WriteEndArray();
            }
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteEconomics(Utf8JsonWriter writer,IReadOnlyList<ProcessingEconomicEffect> effects)
    {
        writer.WriteStartArray("EconomicEffects");
        foreach(var item in effects.OrderBy(effect=>effect.EffectId,StringComparer.Ordinal))
        {
            writer.WriteStartObject();
            writer.WriteString("EffectId",item.EffectId);
            WriteDecimal(writer,"Value",item.Value);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteDecimal(Utf8JsonWriter writer,string name,decimal value)
    {
        writer.WritePropertyName(name);
        writer.WriteNumberValue(decimal.Parse(ProcessingMath.CanonicalDecimal(value==0m?0m:value),
            CultureInfo.InvariantCulture));
    }

    internal static bool IsValidIdentifier(string? value)=>
        value!=null&&ProcessingContentValidator.IsValidText(value,ProcessingContract.MaxIdentifierLength);

    internal static bool IsValidDiscreteValue(string? value)=>
        value!=null&&ProcessingContentValidator.IsValidText(value,ProcessingContract.MaxDiscreteValueLength);

    internal static bool IsValidFingerprint(string? value)
    {
        if(value==null||value.Length!=64)return false;
        foreach(char c in value)
        {
            if(!(c>='0'&&c<='9'||c>='a'&&c<='f'))return false;
        }
        return true;
    }

    private static string Hash(string domain,byte[] bytes)=>
        Convert.ToHexString(SHA256.HashData(ConcatDomain(domain,bytes))).ToLowerInvariant();

    private static byte[] ConcatDomain(string domain,byte[] bytes)
    {
        byte[] prefix=Encoding.UTF8.GetBytes(domain);
        byte[] result=new byte[prefix.Length+bytes.Length];
        Buffer.BlockCopy(prefix,0,result,0,prefix.Length);
        Buffer.BlockCopy(bytes,0,result,prefix.Length,bytes.Length);
        return result;
    }
}
