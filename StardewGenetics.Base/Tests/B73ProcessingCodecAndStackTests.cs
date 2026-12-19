using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace StardewGenetics.Base.Tests;

public sealed class B73ProcessingCodecAndStackTests
{
    private static JsonNode? CloneNode(JsonNode? node)=>
        node==null?null:JsonNode.Parse(node.ToJsonString());

    private static JsonObject ReorderRootAndArrays(string json)
    {
        var root=JsonNode.Parse(json)!.AsObject();
        var reordered=new JsonObject();
        foreach(var pair in root.Reverse().ToArray())
        {
            JsonNode? value=CloneNode(pair.Value);
            if(pair.Key=="ProcessedPhenotype"&&value is JsonArray phenotype)
            {
                var reversed=new JsonArray();
                foreach(var item in phenotype.Reverse().ToArray())
                {
                    if(item is JsonObject entry)
                    {
                        var entryReordered=new JsonObject();
                        foreach(var property in entry.Reverse().ToArray())
                            entryReordered[property.Key]=CloneNode(property.Value);
                        reversed.Add(entryReordered);
                    }
                    else reversed.Add(CloneNode(item));
                }
                value=reversed;
            }
            else if(pair.Key=="EconomicEffects"&&value is JsonArray economics)
            {
                var reversed=new JsonArray();
                foreach(var item in economics.Reverse().ToArray())
                    reversed.Add(CloneNode(item));
                value=reversed;
            }
            reordered[pair.Key]=value;
        }
        return reordered;
    }

    [Fact]
    public void ValidProductRoundTripsCanonicalEncodingAndFingerprintFormat()
    {
        var product=B73TestSupport.Product();
        string json=B73TestSupport.Encode(product);
        Assert.True(ProcessingProductCodec.IsValidFingerprint(product.IntegrityFingerprint));
        Assert.Equal(64,product.IntegrityFingerprint.Length);
        Assert.Equal(product.IntegrityFingerprint.ToLowerInvariant(),product.IntegrityFingerprint);
        Assert.True(Encoding.UTF8.GetByteCount(json)<=ProcessingContract.MaxJsonBytes);
        var root=B73TestSupport.ParseJson(json);
        Assert.Equal(new[]
        {
            "SchemaVersion","SaveId","ProductKind","MachineId","SourceItemId","SourceSpeciesId","RuleId",
            "RuleRevision","ProcessedPhenotype","EconomicEffects","IntegrityFingerprintVersion",
            "StackFingerprintVersion","IntegrityFingerprint"
        },root.EnumerateObject().Select(property=>property.Name).ToArray());
        var decoded=B73TestSupport.Decode(json);
        var roundTrip=decoded.Product!;
        Assert.Equal(product.IntegrityFingerprint,roundTrip.IntegrityFingerprint);
        Assert.Equal(product.ProcessedPhenotype.Select(item=>item.EffectId),
            roundTrip.ProcessedPhenotype.Select(item=>item.EffectId));
        Assert.Equal(product.EconomicEffects.Select(item=>item.EffectId),
            roundTrip.EconomicEffects.Select(item=>item.EffectId));
        Assert.Equal(json,B73TestSupport.Encode(roundTrip));
        Assert.Equal(ProcessingContract.SchemaVersion,roundTrip.SchemaVersion);
        Assert.Equal(ProcessingContract.IntegrityFingerprintVersion,roundTrip.IntegrityFingerprintVersion);
        Assert.Equal(ProcessingContract.StackFingerprintVersion,roundTrip.StackFingerprintVersion);
        Assert.Equal("StardewGenetics.Base/processing-v1",ProcessingContract.ModDataKey);
        var stack=ProcessingStackPolicy.GetStackIdentity(product);
        Assert.NotNull(stack);
        Assert.Equal(ProcessingContract.StackFingerprintVersion,stack!.Version);
        Assert.True(ProcessingProductCodec.IsValidFingerprint(stack.Fingerprint));
        Assert.NotEqual(product.IntegrityFingerprint,stack.Fingerprint);
    }

    [Fact]
    public void FieldKeyOrderAndNumericRepresentationVariationsNormalizeIdentically()
    {
        var product=B73TestSupport.Product();
        string canonical=B73TestSupport.Encode(product);
        var reordered=ReorderRootAndArrays(canonical).ToJsonString();
        var decoded=ProcessingProductCodec.TryDecode(reordered,"save-a",out var result);
        Assert.True(decoded);
        Assert.Equal(ProcessingDecodeStatus.Valid,result.Status);
        Assert.Equal(canonical,B73TestSupport.Encode(result.Product!));
        Assert.Equal(product.IntegrityFingerprint,result.Product!.IntegrityFingerprint);
        // JSON 数值表示 0.750000 与 0.75 等价，规范化后指纹一致。
        string padded=canonical.Replace("\"NumericValue\":0.75","\"NumericValue\":0.750000")
            .Replace("\"Value\":0.25","\"Value\":0.250000");
        Assert.NotEqual(canonical,padded);
        Assert.True(ProcessingProductCodec.TryDecode(padded,"save-a",out var numericResult));
        Assert.Equal(canonical,B73TestSupport.Encode(numericResult.Product!));
        Assert.Equal(product.IntegrityFingerprint,numericResult.Product!.IntegrityFingerprint);
    }

    [Fact]
    public void FingerprintsAreCultureInvariant()
    {
        var product=B73TestSupport.Product();
        var originalCulture=CultureInfo.CurrentCulture;
        var originalUiCulture=CultureInfo.CurrentUICulture;
        try
        {
            var baselineJson=B73TestSupport.Encode(product);
            var baselineIntegrity=product.IntegrityFingerprint;
            var baselineStack=ProcessingStackPolicy.GetStackIdentity(product)!.Fingerprint;
            foreach(var name in new[]{"de-DE","fr-FR","tr-TR","ar-SA"})
            {
                CultureInfo.CurrentCulture=new CultureInfo(name);
                CultureInfo.CurrentUICulture=new CultureInfo(name);
                string json=B73TestSupport.Encode(product);
                Assert.Equal(baselineJson,json);
                Assert.Equal(baselineIntegrity,ProcessingProductCodec.ComputeIntegrityFingerprint(product));
                Assert.Equal(baselineStack,ProcessingStackPolicy.GetStackIdentity(product)!.Fingerprint);
                var ruleSet=B73TestSupport.BuildRuleSet(new[]
                {
                    B73TestSupport.Rule("StardewGenetics.Base.processing.rule.culture",
                        EvaluationRuleLayer.SpeciesOrMachine,
                        machines:new[]{ProcessingVanillaIds.KegMachineId},productKinds:new[]{"wine"},
                        outputs:new[]{B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,0.333333m,0m,1m)})
                });
                var plan=B73TestSupport.Plan(ruleSet,ProcessingVanillaIds.KegMachineId,"wine",new[]
                {
                    B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.5m))
                });
                Assert.Equal("0.166667",ProcessingMath.CanonicalDecimal(plan.Product!.ProcessedPhenotype
                    .Single().Entry.NumericValue!.Value));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture=originalCulture;
            CultureInfo.CurrentUICulture=originalUiCulture;
        }
    }

    [Fact]
    public void IntegrityFingerprintDetectsTamperingAndVersionMismatch()
    {
        var product=B73TestSupport.Product();
        string json=B73TestSupport.Encode(product);
        void AssertIsolated(string raw,string expectedReason)
        {
            Assert.False(ProcessingProductCodec.TryDecode(raw,"save-a",out var result));
            Assert.Equal(ProcessingDecodeStatus.Isolated,result.Status);
            Assert.Null(result.Product);
            Assert.NotNull(result.Isolation);
            Assert.Equal(expectedReason,result.Isolation!.ReasonCode);
            Assert.Equal(raw,result.Isolation.RawData);
            Assert.NotEmpty(result.Isolation.Diagnostics);
            Assert.True(result.Isolation.Diagnostics.Count<=ProcessingContract.MaxDiagnostics);
            Assert.All(result.Isolation.Diagnostics,
                message=>Assert.True(message.Length<=ProcessingContract.MaxDiagnosticLength));
            Assert.False(ProcessingStackPolicy.CanUseGeneticBonus(result,"save-a"));
        }
        AssertIsolated(json.Replace("\"NumericValue\":0.75","\"NumericValue\":0.76"),
            "processing.integrity_mismatch");
        AssertIsolated(json.Replace("\"(O)398\"","\"(O)400\""),"processing.integrity_mismatch");
        AssertIsolated(json.Replace("StardewGenetics.Base.processing.rule.keg.wine",
            "StardewGenetics.Base.processing.rule.other"),"processing.integrity_mismatch");
        AssertIsolated(json.Replace("\"RuleRevision\":\"1.0.0\"","\"RuleRevision\":\"2.0.0\""),
            "processing.integrity_mismatch");
        AssertIsolated(json.Replace("\"Value\":0.25","\"Value\":0.26"),"processing.integrity_mismatch");
        char replacement=product.IntegrityFingerprint[0]=='0'?'1':'0';
        string tamperedFingerprint=replacement+product.IntegrityFingerprint[1..];
        AssertIsolated(json.Replace(product.IntegrityFingerprint,tamperedFingerprint),
            "processing.integrity_mismatch");
        AssertIsolated(json.Replace("\"SchemaVersion\":1","\"SchemaVersion\":2"),
            "processing.unsupported_schema_version");
        AssertIsolated(json.Replace("\"IntegrityFingerprintVersion\":1","\"IntegrityFingerprintVersion\":2"),
            "processing.unsupported_integrity_fingerprint_version");
        AssertIsolated(json.Replace("\"StackFingerprintVersion\":1","\"StackFingerprintVersion\":2"),
            "processing.unsupported_stack_fingerprint_version");
    }

    [Fact]
    public void DuplicateJsonKeysMalformedJsonAndIllegalNestingAreRejected()
    {
        var product=B73TestSupport.Product();
        string json=B73TestSupport.Encode(product);
        void AssertIsolated(string raw,ProcessingIsolationReason reason)
        {
            Assert.False(ProcessingProductCodec.TryDecode(raw,"save-a",out var result));
            Assert.Equal(ProcessingDecodeStatus.Isolated,result.Status);
            Assert.Null(result.Product);
            Assert.Equal(reason,result.Isolation!.Reason);
            Assert.Equal(raw,result.Isolation.RawData);
        }
        string duplicateRoot=json.Replace("{\"SchemaVersion\":1,","{\"SchemaVersion\":1,\"SaveId\":\"save-a\",");
        AssertIsolated(duplicateRoot,ProcessingIsolationReason.DuplicateField);
        string duplicateNested=json.Replace(
            "{\"EffectId\":\"StardewGenetics.Base.effect.sweetness\",",
            "{\"EffectId\":\"StardewGenetics.Base.effect.sweetness\",\"EffectId\":\"StardewGenetics.Base.effect.sweetness\",");
        AssertIsolated(duplicateNested,ProcessingIsolationReason.DuplicateField);
        AssertIsolated(json[..^1],ProcessingIsolationReason.InvalidJson);
        AssertIsolated("[]",ProcessingIsolationReason.InvalidStructure);
        AssertIsolated("not json",ProcessingIsolationReason.InvalidJson);
        string nested="{\"SchemaVersion\":1,\"SaveId\":"+new string('[',20)+"1"+new string(']',20)+"}";
        AssertIsolated(nested,ProcessingIsolationReason.InvalidJson);
        // 递归重复键检查覆盖嵌套数组对象，即使结构和其他字段非法也先拒绝重复键。
        AssertIsolated(json.Replace("\"DiscreteValues\":[]","\"DiscreteValues\":[],\"DiscreteValues\":[]"),
            ProcessingIsolationReason.DuplicateField);
    }

    [Fact]
    public void IdentifiersEnumsNumbersAndDiscreteValuesAreStrictlyValidated()
    {
        var product=B73TestSupport.Product();
        string json=B73TestSupport.Encode(product);
        void AssertIsolated(string raw,ProcessingIsolationReason reason)
        {
            Assert.False(ProcessingProductCodec.TryDecode(raw,"save-a",out var result));
            Assert.Equal(ProcessingDecodeStatus.Isolated,result.Status);
            Assert.Null(result.Product);
            Assert.Equal(reason,result.Isolation!.Reason);
            Assert.Equal(raw,result.Isolation.RawData);
        }
        AssertIsolated(json.Replace("\"SaveId\":\"save-a\"","\"SaveId\":\""+new string('a',257)+"\""),
            ProcessingIsolationReason.InvalidIdentifier);
        AssertIsolated(json.Replace("\"SaveId\":\"save-a\"","\"SaveId\":\"bad save\""),
            ProcessingIsolationReason.InvalidIdentifier);
        AssertIsolated(json.Replace("\"Presence\":0","\"Presence\":2"),
            ProcessingIsolationReason.InvalidEnum);
        AssertIsolated(json.Replace("\"NumericValue\":0.75","\"NumericValue\":0.1234567"),
            ProcessingIsolationReason.InvalidNumericValue);
        AssertIsolated(json.Replace("\"NumericValue\":0.75","\"NumericValue\":1000001"),
            ProcessingIsolationReason.InvalidNumericValue);
        AssertIsolated(json.Replace("\"NumericValue\":0.75","\"NumericValue\":\"NaN\""),
            ProcessingIsolationReason.InvalidNumericValue);
        AssertIsolated(json.Replace("\"NumericValue\":0.75","\"NumericValue\":\"Infinity\""),
            ProcessingIsolationReason.InvalidNumericValue);
        AssertIsolated(json.Replace("StardewGenetics.Base.economic.processed_sale_price_bonus",
            "StardewGenetics.Base.economic.unknown_bonus"),ProcessingIsolationReason.InvalidEconomicEffect);
        AssertIsolated(json.Replace("StardewGenetics.Base.economic.health_recovery_bonus",
            "StardewGenetics.Base.economic.processed_sale_price_bonus"),
            ProcessingIsolationReason.InvalidEconomicEffect);
        AssertIsolated(json[..^1]+",\"Bogus\":1}",ProcessingIsolationReason.UnknownField);
        AssertIsolated(json.Replace(",\"SourceSpeciesId\":\"StardewGenetics.Base.species.crop.grape\"",""),
            ProcessingIsolationReason.MissingField);

        var discreteProduct=B73TestSupport.Product(phenotype:new[]{(B73TestSupport.Sweetness,0.5m)},
            discrete:new[]{(B73TestSupport.FlowerColor,new[]{"red","pink"})});
        string discreteJson=B73TestSupport.Encode(discreteProduct);
        var decoded=B73TestSupport.Decode(discreteJson);
        Assert.Equal(new[]{"pink","red"},
            decoded.Product!.ProcessedPhenotype.Single(item=>item.EffectId==B73TestSupport.FlowerColor)
                .Entry.DiscreteValues.ToArray());
        AssertIsolated(discreteJson.Replace("[\"pink\",\"red\"]","[\"pink\",\"pink\"]"),
            ProcessingIsolationReason.InvalidDiscreteValues);
        AssertIsolated(discreteJson.Replace("[\"pink\",\"red\"]","[]"),
            ProcessingIsolationReason.InvalidDiscreteValues);
        AssertIsolated(discreteJson.Replace("\"NumericValue\":null","\"NumericValue\":0.5"),
            ProcessingIsolationReason.InvalidFieldType);
        // 工厂边界拒绝 Blocked、空离散与重复离散值。
        Assert.False(ProcessingProductCodec.TryCreateProduct("save-a","wine",
            ProcessingVanillaIds.KegMachineId,"(O)398",null,"Example.rule","r1",
            new[]{new ProcessingPhenotypeEntry(B73TestSupport.Sweetness,PhenotypeEntry.Blocked())},
            Array.Empty<ProcessingEconomicEffect>(),out _,out var blockedError));
        Assert.Equal("processing.invalid_phenotype_entry",blockedError);
        Assert.False(ProcessingProductCodec.TryCreateProduct("save-a","wine",
            ProcessingVanillaIds.KegMachineId,"(O)398",null,"Example.rule","r1",
            new[]
            {
                new ProcessingPhenotypeEntry(B73TestSupport.FlowerColor,
                    new PhenotypeEntry(PhenotypePresence.PresentDiscrete,null,new[]{"red","red"}))
            },Array.Empty<ProcessingEconomicEffect>(),out _,out var discreteError));
        Assert.Equal("processing.invalid_discrete_values",discreteError);
        Assert.False(ProcessingProductCodec.TryCreateProduct("save-a","wine",
            ProcessingVanillaIds.KegMachineId,"(O)398",null,"Example.rule","r1",
            new[]
            {
                new ProcessingPhenotypeEntry(B73TestSupport.FlowerColor,
                    new PhenotypeEntry(PhenotypePresence.PresentDiscrete,null,Array.Empty<string>()))
            },Array.Empty<ProcessingEconomicEffect>(),out _,out _));
    }

    [Fact]
    public void CapacityLimitsAreEnforcedAtEncodeAndDecodeBoundaries()
    {
        // 表型最多 128 条；129 条在工厂边界拒绝。
        var tooManyPhenotype=Enumerable.Range(0,129)
            .Select(index=>new ProcessingPhenotypeEntry("Example.effect."+index,PhenotypeEntry.Numeric(0.1m)));
        Assert.False(ProcessingProductCodec.TryCreateProduct("save-a","wine",
            ProcessingVanillaIds.KegMachineId,"(O)398",null,"Example.rule","r1",tooManyPhenotype.ToArray(),
            Array.Empty<ProcessingEconomicEffect>(),out _,out var phenotypeError));
        Assert.Equal("processing.too_many_phenotype_entries",phenotypeError);
        // 经济效果最多 32 条；33 条在工厂边界拒绝。
        var tooManyEconomic=Enumerable.Range(0,33)
            .Select(_=>new ProcessingEconomicEffect(ProcessingEconomicEffectIds.ProcessedSalePriceBonus,0.1m));
        Assert.False(ProcessingProductCodec.TryCreateProduct("save-a","wine",
            ProcessingVanillaIds.KegMachineId,"(O)398",null,"Example.rule","r1",
            Array.Empty<ProcessingPhenotypeEntry>(),tooManyEconomic.ToArray(),out _,out var economicError));
        Assert.Equal("processing.too_many_economic_effects",economicError);
        // 单标识符最多 256 字符。
        string maxIdentifier=new string('a',256);
        Assert.True(ProcessingProductCodec.TryCreateProduct(maxIdentifier,"wine",
            ProcessingVanillaIds.KegMachineId,"(O)398",null,"Example.rule","r1",
            Array.Empty<ProcessingPhenotypeEntry>(),Array.Empty<ProcessingEconomicEffect>(),out var maxProduct,out _));
        Assert.Equal(maxIdentifier,maxProduct!.SaveId);
        Assert.True(ProcessingProductCodec.TryDecode(B73TestSupport.Encode(maxProduct),maxIdentifier,out _));
        Assert.False(ProcessingProductCodec.TryCreateProduct(new string('a',257),"wine",
            ProcessingVanillaIds.KegMachineId,"(O)398",null,"Example.rule","r1",
            Array.Empty<ProcessingPhenotypeEntry>(),Array.Empty<ProcessingEconomicEffect>(),out _,out _));
        // UTF-8 16 KiB 字节限制：字符数 < 16384 但 UTF-8 字节数 > 16384 也必须拒绝。
        string chinese=new string('中',64);
        var wideEntries=Enumerable.Range(0,70).Select(index=>
            new ProcessingPhenotypeEntry(chinese+index.ToString("00"),PhenotypeEntry.Numeric(0.1m))).ToArray();
        Assert.True(wideEntries.Length<=128);
        Assert.True(ProcessingProductCodec.TryCreateProduct("save-a","wine",
            ProcessingVanillaIds.KegMachineId,"(O)398",null,"Example.rule","r1",wideEntries,
            Array.Empty<ProcessingEconomicEffect>(),out var wideProduct,out var wideError),wideError);
        var wideStatus=ProcessingProductCodec.TryEncode(wideProduct,out var wideJson,out var encodeError);
        Assert.Equal(ProcessingEncodeStatus.SizeLimitExceeded,wideStatus);
        Assert.Null(wideJson);
        Assert.Equal("processing.size_limit_exceeded",encodeError);
        // 解码边界超过 16 KiB 直接隔离并保留原文。
        string valid=B73TestSupport.Encode(B73TestSupport.Product());
        string oversized=valid+new string(' ',ProcessingContract.MaxJsonBytes);
        Assert.False(ProcessingProductCodec.TryDecode(oversized,"save-a",out var oversizedResult));
        Assert.Equal(ProcessingIsolationReason.SizeLimitExceeded,oversizedResult.Isolation!.Reason);
        Assert.Equal(oversized,oversizedResult.Isolation.RawData);
        // 解码边界条目数超限拒绝（在完整性校验前执行容量限制）。
        var empty=B73TestSupport.Product(phenotype:Array.Empty<(string,decimal)>(),
            economics:Array.Empty<(string,decimal)>());
        string emptyJson=B73TestSupport.Encode(empty);
        Assert.Contains("\"ProcessedPhenotype\":[]",emptyJson);
        string manyPhenotype=string.Join(",",Enumerable.Range(0,129)
            .Select(index=>"{\"EffectId\":\"E"+index+"\",\"Presence\":0,\"NumericValue\":0,\"DiscreteValues\":[]}"));
        string manyPhenotypeJson=emptyJson.Replace("\"ProcessedPhenotype\":[]",
            "\"ProcessedPhenotype\":["+manyPhenotype+"]");
        Assert.True(Encoding.UTF8.GetByteCount(manyPhenotypeJson)<=ProcessingContract.MaxJsonBytes);
        Assert.False(ProcessingProductCodec.TryDecode(manyPhenotypeJson,"save-a",out var manyPhenotypeResult));
        Assert.Equal(ProcessingIsolationReason.TooManyPhenotypeEntries,manyPhenotypeResult.Isolation!.Reason);
        Assert.Contains("\"EconomicEffects\":[]",emptyJson);
        string manyEconomic=string.Join(",",Enumerable.Range(0,33)
            .Select(_=>"{\"EffectId\":\""+ProcessingEconomicEffectIds.ProcessedSalePriceBonus+"\",\"Value\":0}"));
        string manyEconomicJson=emptyJson.Replace("\"EconomicEffects\":[]","\"EconomicEffects\":["+manyEconomic+"]");
        Assert.True(Encoding.UTF8.GetByteCount(manyEconomicJson)<=ProcessingContract.MaxJsonBytes);
        Assert.False(ProcessingProductCodec.TryDecode(manyEconomicJson,"save-a",out var manyEconomicResult));
        Assert.Equal(ProcessingIsolationReason.TooManyEconomicEffects,manyEconomicResult.Isolation!.Reason);
    }

    [Fact]
    public void CrossSaveProductsAreIsolated()
    {
        var product=B73TestSupport.Product(saveId:"save-a");
        string json=B73TestSupport.Encode(product);
        Assert.False(ProcessingProductCodec.TryDecode(json,"save-b",out var crossSave));
        Assert.Equal(ProcessingDecodeStatus.Isolated,crossSave.Status);
        Assert.Null(crossSave.Product);
        Assert.Equal(ProcessingIsolationReason.CrossSave,crossSave.Isolation!.Reason);
        Assert.Equal("processing.cross_save",crossSave.Isolation.ReasonCode);
        Assert.Equal(json,crossSave.Isolation.RawData);
        Assert.True(ProcessingProductCodec.TryDecode(json,"save-a",out var sameSave));
        Assert.True(sameSave.IsValid);
        Assert.True(ProcessingProductCodec.TryDecode(json,null,out var unscoped));
        Assert.True(unscoped.IsValid);
        Assert.False(ProcessingStackPolicy.CanUseGeneticBonus(crossSave,"save-b"));
        Assert.False(ProcessingStackPolicy.CanUseGeneticBonus(sameSave,"save-b"));
        Assert.True(ProcessingStackPolicy.CanUseGeneticBonus(sameSave,"save-a"));
        Assert.False(ProcessingStackPolicy.CanUseGeneticBonus(sameSave,null));
        Assert.False(ProcessingStackPolicy.CanUseGeneticBonus(sameSave,"save-a")&&
            !ProcessingProductCodec.TryValidateProduct(sameSave.Product,"save-a",out _));
    }

    [Fact]
    public void EquivalentProductsShareStackIdentityWhileIntegrityTracksSourceSummary()
    {
        var baseProduct=B73TestSupport.Product();
        var variant=B73TestSupport.Product(machineId:ProcessingVanillaIds.PreservesJarMachineId,
            sourceItem:"(O)400",species:B73TestSupport.StrawberrySpecies,
            ruleId:"Example.Other.processing.rule.jelly",ruleRevision:"2.0.0");
        var sameValueVariant=B73TestSupport.Product(phenotype:new[]
            {(B73TestSupport.Sweetness,0.750000m),(B73TestSupport.Aroma,0.500m)},
            economics:new[]{(ProcessingEconomicEffectIds.ProcessedSalePriceBonus,0.250000m),
                (ProcessingEconomicEffectIds.HealthRecoveryBonus,0.100m)});
        var baseDecoded=B73TestSupport.Decode(B73TestSupport.Encode(baseProduct));
        var variantDecoded=B73TestSupport.Decode(B73TestSupport.Encode(variant));
        var sameValueDecoded=B73TestSupport.Decode(B73TestSupport.Encode(sameValueVariant));
        // 完整性指纹覆盖来源摘要与规则标识，因此来源不同 → 完整性指纹不同。
        Assert.NotEqual(baseProduct.IntegrityFingerprint,variant.IntegrityFingerprint);
        Assert.Equal(baseProduct.IntegrityFingerprint,sameValueVariant.IntegrityFingerprint);
        // 堆叠等价指纹仅包含实际产品行为信息，来源/机器/规则版本差异不影响。
        var baseStack=ProcessingStackPolicy.GetStackIdentity(baseProduct)!;
        var variantStack=ProcessingStackPolicy.GetStackIdentity(variant)!;
        var valueStack=ProcessingStackPolicy.GetStackIdentity(sameValueVariant)!;
        Assert.Equal(baseStack.Fingerprint,variantStack.Fingerprint);
        Assert.Equal(baseStack.Fingerprint,valueStack.Fingerprint);
        Assert.True(ProcessingStackPolicy.AreContentEquivalent(baseProduct,variant));
        var allowed=ProcessingStackPolicy.Evaluate(B73TestSupport.StackRequest(baseDecoded,variantDecoded));
        Assert.Equal(ProcessingStackDecisionStatus.Allowed,allowed.Status);
        Assert.Equal("stack.equivalent",allowed.ReasonCode);
        Assert.Equal(baseStack.Fingerprint,allowed.StackIdentity!.Fingerprint);
        Assert.Equal(ProcessingStackDecisionStatus.Allowed,
            ProcessingStackPolicy.Evaluate(B73TestSupport.StackRequest(baseDecoded,sameValueDecoded)).Status);
        // 等价性与完整性指纹职责分离：不能仅凭哈希相等绕过内容比较。
        var differentPhenotype=B73TestSupport.Product(phenotype:new[]
        {
            (B73TestSupport.Sweetness,0.76m),(B73TestSupport.Aroma,0.5m)
        });
        Assert.NotEqual(baseStack.Fingerprint,ProcessingStackPolicy.GetStackIdentity(differentPhenotype)!.Fingerprint);
        Assert.False(ProcessingStackPolicy.AreContentEquivalent(baseProduct,differentPhenotype));
    }

    [Fact]
    public void StackEquivalenceRejectsPhenotypeEconomicAndProductKindDifferences()
    {
        var baseProduct=B73TestSupport.Product();
        var baseDecoded=B73TestSupport.Decode(B73TestSupport.Encode(baseProduct));
        var cases=new[]
        {
            B73TestSupport.Product(phenotype:new[]
            {
                (B73TestSupport.Sweetness,0.76m),(B73TestSupport.Aroma,0.5m)
            }),
            B73TestSupport.Product(economics:new[]
            {
                (ProcessingEconomicEffectIds.ProcessedSalePriceBonus,0.26m),
                (ProcessingEconomicEffectIds.HealthRecoveryBonus,0.1m)
            }),
            B73TestSupport.Product(productKind:"juice",machineId:ProcessingVanillaIds.KegMachineId,
                ruleId:"StardewGenetics.Base.processing.rule.keg.juice"),
            B73TestSupport.Product(phenotype:new[]{(B73TestSupport.Sweetness,0.75m)})
        };
        foreach(var variant in cases)
        {
            var decoded=B73TestSupport.Decode(B73TestSupport.Encode(variant));
            Assert.False(ProcessingStackPolicy.AreContentEquivalent(baseProduct,variant));
            Assert.NotEqual(ProcessingStackPolicy.GetStackIdentity(baseProduct)!.Fingerprint,
                ProcessingStackPolicy.GetStackIdentity(variant)!.Fingerprint);
            var decision=ProcessingStackPolicy.Evaluate(B73TestSupport.StackRequest(baseDecoded,decoded));
            Assert.Equal(ProcessingStackDecisionStatus.Rejected,decision.Status);
            Assert.Equal("stack.content_mismatch",decision.ReasonCode);
        }
        // 缺失性状与数值 0 明确区分，不可堆叠。
        var missingSweetness=B73TestSupport.Product(phenotype:new[]{(B73TestSupport.Aroma,0.5m)});
        var zeroSweetness=B73TestSupport.Product(phenotype:new[]
        {
            (B73TestSupport.Sweetness,0m),(B73TestSupport.Aroma,0.5m)
        });
        Assert.False(ProcessingStackPolicy.AreContentEquivalent(missingSweetness,zeroSweetness));
        Assert.NotEqual(ProcessingStackPolicy.GetStackIdentity(missingSweetness)!.Fingerprint,
            ProcessingStackPolicy.GetStackIdentity(zeroSweetness)!.Fingerprint);
        // 离散不同值拒绝等价。
        var discreteA=B73TestSupport.Product(phenotype:new[]{(B73TestSupport.Sweetness,0.75m)},
            discrete:new[]{(B73TestSupport.FlowerColor,new[]{"red","pink"})});
        var discreteB=B73TestSupport.Product(phenotype:new[]{(B73TestSupport.Sweetness,0.75m)},
            discrete:new[]{(B73TestSupport.FlowerColor,new[]{"blue"})});
        Assert.False(ProcessingStackPolicy.AreContentEquivalent(discreteA,discreteB));
    }

    [Fact]
    public void StackPolicyEnforcesVanillaConditionsValidityCrossSaveAndMixedPayloads()
    {
        var productA=B73TestSupport.Product(saveId:"save-a");
        var productB=B73TestSupport.Product(saveId:"save-b");
        var decodedA=B73TestSupport.Decode(B73TestSupport.Encode(productA),"save-a");
        var decodedA2=B73TestSupport.Decode(B73TestSupport.Encode(productA),"save-a");
        var decodedB=B73TestSupport.Decode(B73TestSupport.Encode(productB),"save-b");
        // 原版堆叠条件不可被绕过：即使产品内容完全等价，原版条件不满足仍拒绝。
        var vanillaFailed=ProcessingStackPolicy.Evaluate(B73TestSupport.StackRequest(decodedA,decodedA2,vanilla:false));
        Assert.Equal(ProcessingStackDecisionStatus.Rejected,vanillaFailed.Status);
        Assert.Equal("stack.vanilla_conditions_failed",vanillaFailed.ReasonCode);
        // 普通产品与遗传加工产品默认禁止相互堆叠。
        var mixed=ProcessingStackPolicy.Evaluate(new ProcessingStackRequest(true,true,false,decodedA,null,"save-a"));
        Assert.Equal(ProcessingStackDecisionStatus.Rejected,mixed.Status);
        Assert.Equal("stack.mixed_ordinary_and_processed",mixed.ReasonCode);
        var mixedOther=ProcessingStackPolicy.Evaluate(new ProcessingStackRequest(true,false,true,null,decodedA,"save-a"));
        Assert.Equal(ProcessingStackDecisionStatus.Rejected,mixedOther.Status);
        // 双方均为普通产品时本契约不适用（保持原版路径）。
        var ordinary=ProcessingStackPolicy.Evaluate(new ProcessingStackRequest(true,false,false,null,null,"save-a"));
        Assert.Equal(ProcessingStackDecisionStatus.NotApplicable,ordinary.Status);
        Assert.Equal("stack.not_processed",ordinary.ReasonCode);
        // 异常/隔离产品不能合法堆叠。
        string json=B73TestSupport.Encode(productA);
        ProcessingProductCodec.TryDecode(json.Replace("\"NumericValue\":0.75","\"NumericValue\":0.76"),"save-a",
            out var isolated);
        var isolatedDecision=ProcessingStackPolicy.Evaluate(B73TestSupport.StackRequest(isolated,decodedA2));
        Assert.Equal(ProcessingStackDecisionStatus.Rejected,isolatedDecision.Status);
        Assert.Equal("stack.data_isolated",isolatedDecision.ReasonCode);
        // 跨存档数据拒绝。
        var crossSave=ProcessingStackPolicy.Evaluate(new ProcessingStackRequest(true,true,true,decodedA,decodedB,null));
        Assert.Equal(ProcessingStackDecisionStatus.Rejected,crossSave.Status);
        Assert.Equal("stack.cross_save",crossSave.ReasonCode);
        var wrongCurrentSave=ProcessingStackPolicy.Evaluate(
            new ProcessingStackRequest(true,true,true,decodedA,decodedB,"save-a"));
        Assert.Equal(ProcessingStackDecisionStatus.Rejected,wrongCurrentSave.Status);
        // 缺失请求或被伪造为有效的非法产品对象拒绝。
        Assert.Equal(ProcessingStackDecisionStatus.Rejected,ProcessingStackPolicy.Evaluate(null).Status);
        var forged=ProcessingDecodeResult.Valid(productA with {StackFingerprintVersion=99});
        var forgedDecision=ProcessingStackPolicy.Evaluate(B73TestSupport.StackRequest(forged,decodedA2));
        Assert.Equal(ProcessingStackDecisionStatus.Rejected,forgedDecision.Status);
        var corrupted=ProcessingDecodeResult.Valid(productA with {IntegrityFingerprint=new string('0',64)});
        var corruptedDecision=ProcessingStackPolicy.Evaluate(B73TestSupport.StackRequest(corrupted,decodedA2));
        Assert.Equal(ProcessingStackDecisionStatus.Rejected,corruptedDecision.Status);
    }

    [Fact]
    public void ContractShapeHasNoGenomeMaterialHistoryOrRuntimeFields()
    {
        string json=B73TestSupport.Encode(B73TestSupport.Product());
        var root=B73TestSupport.ParseJson(json);
        var propertyNames=root.EnumerateObject().Select(property=>property.Name).ToArray();
        Assert.Equal(13,propertyNames.Length);
        foreach(var forbidden in new[]
                {
                    "Genome","Genotype","Alleles","Loci","Chromosomes","MaterialId","SourceMaterialId",
                    "Contributors","Interactions","Lineage","Parents","Ancestry","History","Batch","Batches",
                    "PlayerId","Player","Day","Date","Timestamp","CreatedAt","RuntimeId","InstanceId","Slot"
                })
            Assert.DoesNotContain(propertyNames,property=>property.Contains(forbidden,StringComparison.OrdinalIgnoreCase));
        Assert.Equal("save-a",root.GetProperty("SaveId").GetString());
        Assert.Equal("wine",root.GetProperty("ProductKind").GetString());
        Assert.Equal("1.0.0",root.GetProperty("RuleRevision").GetString());
        Assert.Equal("StardewGenetics.Base.species.crop.grape",root.GetProperty("SourceSpeciesId").GetString());
        // SourceItemId/SourceSpeciesId 是单值摘要而非完整来源列表或证明。
        Assert.Equal(JsonValueKind.String,root.GetProperty("SourceItemId").ValueKind);
        Assert.Equal(JsonValueKind.String,root.GetProperty("SourceSpeciesId").ValueKind);
    }
}
