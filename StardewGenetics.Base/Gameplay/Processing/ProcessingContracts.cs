using System.Globalization;

namespace StardewGenetics.Base;

/// <summary>B7.3-A 加工产品数据契约、转换与堆叠等价版本及容量限制。</summary>
internal static class ProcessingContract
{
    internal const string ModDataKey="StardewGenetics.Base/processing-v1";
    internal const string MixedSourceItemId="mixed";
    internal const int SchemaVersion=1;
    internal const int IntegrityFingerprintVersion=1;
    internal const int StackFingerprintVersion=1;
    internal const int MaxPhenotypeEntries=128;
    internal const int MaxEconomicEffectEntries=32;
    internal const int MaxIdentifierLength=256;
    internal const int MaxJsonBytes=16*1024;
    internal const int NumericDecimals=6;
    internal const decimal NumericScale=1_000_000m;
    internal const decimal MaxAbsoluteNumericValue=1_000_000m;
    internal const int MaxInputSnapshots=64;
    internal const int MaxInputQuantity=1_000_000;
    internal const int MaxTotalInputQuantity=1_000_000;
    internal const int MaxDiscreteValues=16;
    internal const int MaxDiscreteValueLength=256;
    internal const int MaxDiagnostics=8;
    internal const int MaxDiagnosticLength=256;

    internal const string IntegrityFingerprintDomain="stardew-genetics-processing-integrity-v1:";
    internal const string StackFingerprintDomain="stardew-genetics-processing-stack-v1:";
    internal const string RuleFingerprintDomain="sg-proc-rule-v1:";
}

/// <summary>加工产品经济效果参数标识；仅保存产品自身适用的效果参数，机器一次性效果不进入产品数据。</summary>
internal static class ProcessingEconomicEffectIds
{
    internal const string ProcessedSalePriceBonus=BaseOfficialContent.OwnerId+".economic.processed_sale_price_bonus";
    internal const string HealthRecoveryBonus=BaseOfficialContent.OwnerId+".economic.health_recovery_bonus";
    internal const string StaminaRecoveryBonus=BaseOfficialContent.OwnerId+".economic.stamina_recovery_bonus";

    internal static readonly string[] All=
    {
        HealthRecoveryBonus,ProcessedSalePriceBonus,StaminaRecoveryBonus
    };

    internal static bool IsKnown(string? effectId)=>
        effectId!=null&&All.Contains(effectId,StringComparer.Ordinal);
}

/// <summary>原版机器与加工产品标识（Stardew Valley 1.6.15.24356 Data/Machines 与 Data/Objects 实际标识）。</summary>
internal static class ProcessingVanillaIds
{
    internal const string KegMachineId="(BC)12";
    internal const string PreservesJarMachineId="(BC)15";
    internal const string OilMakerMachineId="(BC)19";
    internal const string DehydratorMachineId="(BC)Dehydrator";

    internal const string WineProductKind="wine";
    internal const string JuiceProductKind="juice";
    internal const string JellyProductKind="jelly";
    internal const string PickleProductKind="pickle";
    internal const string OilProductKind="oil";
    internal const string TruffleOilProductKind="truffle_oil";
    internal const string DriedFruitProductKind="dried_fruit";
    internal const string DriedMushroomsProductKind="dried_mushrooms";
    internal const string RaisinsProductKind="raisins";

    internal const string WineItemId="(O)348";
    internal const string JuiceItemId="(O)350";
    internal const string JellyItemId="(O)344";
    internal const string PickleItemId="(O)342";
    internal const string OilItemId="(O)247";
    internal const string TruffleOilItemId="(O)432";
    internal const string DriedFruitItemId="(O)DriedFruit";
    internal const string DriedMushroomsItemId="(O)DriedMushrooms";
    internal const string RaisinsItemId="(O)Raisins";
    internal const string GrapeItemId="(O)398";

    internal static readonly IReadOnlyDictionary<string,string> ProductKindItemIds=
        new Dictionary<string,string>(StringComparer.Ordinal)
        {
            [WineProductKind]=WineItemId,
            [JuiceProductKind]=JuiceItemId,
            [JellyProductKind]=JellyItemId,
            [PickleProductKind]=PickleItemId,
            [OilProductKind]=OilItemId,
            [TruffleOilProductKind]=TruffleOilItemId,
            [DriedFruitProductKind]=DriedFruitItemId,
            [DriedMushroomsProductKind]=DriedMushroomsItemId,
            [RaisinsProductKind]=RaisinsItemId
        };

    /// <summary>原版隔夜完成机器（Dehydrator 等）不应用普通加工时间缩短的一次性效果。</summary>
    internal static bool IsKnownCrossDayMachine(string? machineId)=>
        string.Equals(machineId,DehydratorMachineId,StringComparison.Ordinal);
}

/// <summary>加工表型基础转换操作；不支持任意脚本或无界表达式。</summary>
internal enum ProcessingOutputOperation
{
    Direct=0,
    Scale=1,
    Linear=2,
    RangeMap=3,
    WeightedCombine=4
}

/// <summary>加工输入可信状态；普通非遗传原材料不携带可信遗传表型。</summary>
internal enum ProcessingInputTrust
{
    Trusted=0,
    Blocked=1,
    Untrusted=2
}

/// <summary>加工转换计划整体状态。</summary>
internal enum ProcessingPlanStatus
{
    Computed=0,
    PartiallyComputed=1,
    NotApplicable=2,
    NotComputable=3,
    Untrusted=4,
    Conflict=5,
    Invalid=6
}

/// <summary>加工规则解析状态。</summary>
internal enum ProcessingRuleResolutionStatus
{
    Resolved=0,
    NotApplicable=1,
    Conflict=2
}

/// <summary>加工产品堆叠判定状态。</summary>
internal enum ProcessingStackDecisionStatus
{
    Allowed=0,
    Rejected=1,
    NotApplicable=2
}

/// <summary>加工产品解码结果状态。</summary>
internal enum ProcessingDecodeStatus
{
    Valid=0,
    Isolated=1
}

/// <summary>加工产品编码结果状态。</summary>
internal enum ProcessingEncodeStatus
{
    Ok=0,
    Invalid=1,
    SizeLimitExceeded=2
}

/// <summary>加工数据异常隔离原因；用于稳定诊断而不自动修复或清除原始数据。</summary>
internal enum ProcessingIsolationReason
{
    None=0,
    EmptyData=1,
    SizeLimitExceeded=2,
    InvalidJson=3,
    DuplicateField=4,
    InvalidStructure=5,
    UnsupportedSchemaVersion=6,
    UnsupportedIntegrityFingerprintVersion=7,
    UnsupportedStackFingerprintVersion=8,
    MissingField=9,
    UnknownField=10,
    InvalidFieldType=11,
    InvalidIdentifier=12,
    InvalidEnum=13,
    TooManyPhenotypeEntries=14,
    TooManyEconomicEffects=15,
    InvalidPhenotypeEntry=16,
    InvalidDiscreteValues=17,
    InvalidNumericValue=18,
    InvalidEconomicEffect=19,
    IntegrityMismatch=20,
    CrossSave=21,
    InvalidData=22
}

/// <summary>确定性数值规范：十进制、6 位小数、远离零舍入、拒绝 NaN/Infinity/溢出及 -0。</summary>
internal static class ProcessingMath
{
    internal static decimal Round6(decimal value)=>decimal.Round(value,ProcessingContract.NumericDecimals,
        MidpointRounding.AwayFromZero);

    internal static bool TryNormalizeConfiguredNumber(decimal value,out decimal normalized)
    {
        normalized=0m;
        if(value>ProcessingContract.MaxAbsoluteNumericValue||value<-ProcessingContract.MaxAbsoluteNumericValue)
            return false;
        normalized=Round6(value);
        if(normalized==0m)normalized=0m;
        return true;
    }

    internal static bool TryFinalizeNumeric(decimal value,decimal? minimum,decimal? maximum,out decimal normalized)
    {
        normalized=0m;
        if(minimum.HasValue&&maximum.HasValue&&minimum.Value>maximum.Value)return false;
        try
        {
            decimal clamped=value;
            if(minimum.HasValue&&clamped<minimum.Value)clamped=minimum.Value;
            if(maximum.HasValue&&clamped>maximum.Value)clamped=maximum.Value;
            if(clamped>ProcessingContract.MaxAbsoluteNumericValue||clamped<-ProcessingContract.MaxAbsoluteNumericValue)
                return false;
            decimal rounded=Round6(clamped);
            if(minimum.HasValue&&rounded<minimum.Value)rounded=minimum.Value;
            if(maximum.HasValue&&rounded>maximum.Value)rounded=maximum.Value;
            if(rounded>ProcessingContract.MaxAbsoluteNumericValue||rounded<-ProcessingContract.MaxAbsoluteNumericValue)
                return false;
            normalized=rounded==0m?0m:rounded;
            return true;
        }
        catch(OverflowException)
        {
            return false;
        }
    }

    internal static bool TryFromDouble(double value,out decimal converted)
    {
        converted=0m;
        if(!double.IsFinite(value))return false;
        try
        {
            decimal candidate=(decimal)value;
            if(candidate>ProcessingContract.MaxAbsoluteNumericValue||
                candidate<-ProcessingContract.MaxAbsoluteNumericValue)
                return false;
            converted=candidate;
            return true;
        }
        catch(OverflowException)
        {
            return false;
        }
    }

    internal static string CanonicalDecimal(decimal value)
    {
        if(value==0m)return "0";
        string text=value.ToString("0.######",CultureInfo.InvariantCulture);
        return text=="-0"?"0":text;
    }

    internal static bool HasSupportedPrecision(decimal value)=>
        decimal.Round(value,ProcessingContract.NumericDecimals,MidpointRounding.AwayFromZero)==value;
}

/// <summary>加工规则配置化输入引用；Missing 区分必需与可选缺失，Accepted 范围拒绝非法输入。</summary>
internal sealed record ProcessingInputDefinition(
    string EffectId,
    decimal Weight,
    EvaluationMissingPolicy Missing,
    decimal? AcceptedMinimum=null,
    decimal? AcceptedMaximum=null);

/// <summary>加工规则输出转换定义；Factor/Offset/InputRange 仅用于对应操作。</summary>
internal sealed record ProcessingOutputDefinition(
    string EffectId,
    ProcessingOutputOperation Operation,
    IReadOnlyList<ProcessingInputDefinition> Inputs,
    decimal? Factor=null,
    decimal? Offset=null,
    decimal? InputMinimum=null,
    decimal? InputMaximum=null,
    decimal? Minimum=null,
    decimal? Maximum=null);

/// <summary>产品持久化经济效果参数推导绑定：从规则输出表型线性映射，并在运行时夹取配置上限。</summary>
internal sealed record ProcessingProductEconomicEffectDefinition(
    string EffectId,
    string SourceEffectId,
    decimal Factor,
    decimal Offset);

/// <summary>机器一次性效果推导绑定；结果仅存在加工计划中，不写入产品持久化数据。</summary>
internal sealed record ProcessingMachineEffectBinding(
    string SourceEffectId,
    decimal Factor,
    decimal Offset);

/// <summary>机器一次性效果计划绑定；可单独省略。</summary>
internal sealed record ProcessingMachineEffectsDefinition(
    ProcessingMachineEffectBinding? ProcessingTimeReduction,
    ProcessingMachineEffectBinding? ProcessingOutputBonus);

/// <summary>已完成校验规范化的加工转换规则；RuleRevision 独立于模组发布版本。</summary>
internal sealed record ProcessingRuleDefinition(
    string OwnerId,
    string PackVersion,
    string RuleId,
    string RuleRevision,
    EvaluationRuleLayer Layer,
    IReadOnlyList<string> MachineIds,
    IReadOnlyList<string> SpeciesIds,
    IReadOnlyList<string> SourceItemIds,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> ProductKinds,
    IReadOnlyList<ProcessingOutputDefinition> Outputs,
    IReadOnlyList<ProcessingProductEconomicEffectDefinition> ProductEconomicEffects,
    ProcessingMachineEffectsDefinition? MachineEffects);

/// <summary>加工输入快照；不保存运行时物品对象、基因组或材料唯一 ID。</summary>
internal sealed record ProcessingInputSnapshot(
    string ItemId,
    string? SourceSpeciesId,
    int Quantity,
    bool IsGeneticSource,
    ProcessingInputTrust Trust,
    IReadOnlyDictionary<string,PhenotypeEntry> Effects)
{
    /// <summary>创建普通非遗传原材料快照；不携带遗传表型，继续原版加工路径。</summary>
    internal static ProcessingInputSnapshot NonGenetic(string itemId,int quantity)=>new(itemId,null,quantity,false,
        ProcessingInputTrust.Trusted,new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal));

    /// <summary>创建可信遗传原材料快照并防御性复制表型。</summary>
    internal static ProcessingInputSnapshot TrustedGenetic(string itemId,string? sourceSpeciesId,int quantity,
        IReadOnlyDictionary<string,PhenotypeEntry>? effects)=>new(itemId,sourceSpeciesId,quantity,true,
        ProcessingInputTrust.Trusted,NormalizeEffects(effects));

    /// <summary>创建被阻塞或不可信的遗传原材料快照；不得产生任何加工加成。</summary>
    internal static ProcessingInputSnapshot UntrustedGenetic(string itemId,string? sourceSpeciesId,int quantity,
        ProcessingInputTrust trust,IReadOnlyDictionary<string,PhenotypeEntry>? effects=null)=>new(itemId,
        sourceSpeciesId,quantity,true,trust==ProcessingInputTrust.Trusted?ProcessingInputTrust.Untrusted:trust,
        NormalizeEffects(effects));

    internal static IReadOnlyDictionary<string,PhenotypeEntry> NormalizeEffects(
        IReadOnlyDictionary<string,PhenotypeEntry>? effects)=>
        EvaluationPhenotypeInput.Trusted(effects).Effects;
}

/// <summary>加工上下文；包含存档、机器、产品类别及原版隔夜完成机器标记。</summary>
internal sealed record ProcessingContext(
    string SaveId,
    string MachineId,
    string ProductKind,
    bool IsCrossDayMachine=false,
    IReadOnlyList<string>? Categories=null,
    bool AllowPlayerExplicitRules=true);

/// <summary>规则匹配上下文；由加工上下文与输入摘要构建。</summary>
internal sealed record ProcessingMatchContext(
    string MachineId,
    string ProductKind,
    IReadOnlySet<string> SpeciesIds,
    IReadOnlySet<string> SourceItemIds,
    IReadOnlySet<string> Categories);

/// <summary>加工规则解析结果；包含确定性去重诊断与候选来源。</summary>
internal sealed record ProcessingRuleResolution(
    ProcessingRuleResolutionStatus Status,
    ProcessingRuleDefinition? Rule,
    IReadOnlyList<string> Diagnostics,
    IReadOnlyList<string> CandidateRuleIds);

/// <summary>加工规则输出计算结果；未计算输出不进入加工表型。</summary>
internal sealed record ProcessingOutputResult(
    string EffectId,
    bool Computed,
    PhenotypeEntry? Value,
    IReadOnlyList<string> Diagnostics);

/// <summary>机器一次性效果计划；仅作为 B7.3-B 事务执行参数，不写入产品数据。</summary>
internal sealed record ProcessingMachineEffectPlan(
    decimal ProcessingTimeReduction,
    decimal ProcessingOutputBonus,
    bool CrossDayTimeReductionExempt,
    IReadOnlyList<string> Diagnostics);

/// <summary>加工转换计划完整结果；Product 为 null 时不产生遗传加工加成或载荷。</summary>
internal sealed record ProcessingConversionPlan(
    ProcessingPlanStatus Status,
    ProcessedProductData? Product,
    ProcessingMachineEffectPlan? MachineEffects,
    IReadOnlyList<ProcessingOutputResult> Outputs,
    IReadOnlyList<string> Diagnostics)
{
    internal bool HasPersistableProduct=>Status is ProcessingPlanStatus.Computed or ProcessingPlanStatus.PartiallyComputed&&
        Product!=null;
}

/// <summary>规范化加工表型条目；缺失由不存在的条目表达，数值与离散存在形态严格区分。</summary>
internal sealed record ProcessingPhenotypeEntry(string EffectId,PhenotypeEntry Entry);

/// <summary>产品自身经济效果参数；仅保存参数而非最终售价或恢复值。</summary>
internal sealed record ProcessingEconomicEffect(string EffectId,decimal Value);

/// <summary>
/// 加工产品持久化数据契约（物品 modData JSON 快照）。
/// 不包含完整基因组、等位基因、材料唯一 ID、家系、完整加工历史、玩家身份或日期。
/// 来源字段仅为生成时摘要，不是整堆产品完整来源证明。
/// </summary>
internal sealed record ProcessedProductData(
    int SchemaVersion,
    string SaveId,
    string ProductKind,
    string MachineId,
    string SourceItemId,
    string? SourceSpeciesId,
    string RuleId,
    string RuleRevision,
    IReadOnlyList<ProcessingPhenotypeEntry> ProcessedPhenotype,
    IReadOnlyList<ProcessingEconomicEffect> EconomicEffects,
    int IntegrityFingerprintVersion,
    int StackFingerprintVersion,
    string IntegrityFingerprint);

/// <summary>加工产品异常隔离状态；原始字符串原样保留，不自动修复、删除或覆盖。</summary>
internal sealed record ProcessingIsolation(
    string RawData,
    ProcessingIsolationReason Reason,
    IReadOnlyList<string> Diagnostics)
{
    internal string ReasonCode=>ProcessingIsolationCodes.Code(Reason);
}

/// <summary>异常隔离原因稳定代码。</summary>
internal static class ProcessingIsolationCodes
{
    internal static string Code(ProcessingIsolationReason reason)=>reason switch
    {
        ProcessingIsolationReason.EmptyData=>"processing.empty_data",
        ProcessingIsolationReason.SizeLimitExceeded=>"processing.size_limit_exceeded",
        ProcessingIsolationReason.InvalidJson=>"processing.invalid_json",
        ProcessingIsolationReason.DuplicateField=>"processing.duplicate_field",
        ProcessingIsolationReason.InvalidStructure=>"processing.invalid_structure",
        ProcessingIsolationReason.UnsupportedSchemaVersion=>"processing.unsupported_schema_version",
        ProcessingIsolationReason.UnsupportedIntegrityFingerprintVersion=>
            "processing.unsupported_integrity_fingerprint_version",
        ProcessingIsolationReason.UnsupportedStackFingerprintVersion=>
            "processing.unsupported_stack_fingerprint_version",
        ProcessingIsolationReason.MissingField=>"processing.missing_field",
        ProcessingIsolationReason.UnknownField=>"processing.unknown_field",
        ProcessingIsolationReason.InvalidFieldType=>"processing.invalid_field_type",
        ProcessingIsolationReason.InvalidIdentifier=>"processing.invalid_identifier",
        ProcessingIsolationReason.InvalidEnum=>"processing.invalid_enum",
        ProcessingIsolationReason.TooManyPhenotypeEntries=>"processing.too_many_phenotype_entries",
        ProcessingIsolationReason.TooManyEconomicEffects=>"processing.too_many_economic_effects",
        ProcessingIsolationReason.InvalidPhenotypeEntry=>"processing.invalid_phenotype_entry",
        ProcessingIsolationReason.InvalidDiscreteValues=>"processing.invalid_discrete_values",
        ProcessingIsolationReason.InvalidNumericValue=>"processing.invalid_numeric_value",
        ProcessingIsolationReason.InvalidEconomicEffect=>"processing.invalid_economic_effect",
        ProcessingIsolationReason.IntegrityMismatch=>"processing.integrity_mismatch",
        ProcessingIsolationReason.CrossSave=>"processing.cross_save",
        ProcessingIsolationReason.InvalidData=>"processing.invalid_data",
        _=>"processing.isolated"
    };
}

/// <summary>加工产品严格解码结果；隔离状态不暴露可用产品对象。</summary>
internal sealed record ProcessingDecodeResult(
    ProcessingDecodeStatus Status,
    ProcessedProductData? Product,
    ProcessingIsolation? Isolation)
{
    internal bool IsValid=>Status==ProcessingDecodeStatus.Valid&&Product!=null;

    internal static ProcessingDecodeResult Valid(ProcessedProductData product)=>new(ProcessingDecodeStatus.Valid,product,null);

    internal static ProcessingDecodeResult Isolated(string rawData,ProcessingIsolationReason reason,
        string diagnostic)=>new(ProcessingDecodeStatus.Isolated,null,new ProcessingIsolation(rawData,reason,
            Bound(new[]{diagnostic})));

    internal static ProcessingDecodeResult Isolated(string rawData,ProcessingIsolationReason reason,
        IReadOnlyList<string> diagnostics)=>new(ProcessingDecodeStatus.Isolated,null,
            new ProcessingIsolation(rawData,reason,Bound(diagnostics)));

    internal static IReadOnlyList<string> Bound(IEnumerable<string>? diagnostics)
    {
        var result=new List<string>();
        if(diagnostics!=null)
        {
            foreach(var diagnostic in diagnostics)
            {
                if(string.IsNullOrWhiteSpace(diagnostic))continue;
                string text=diagnostic.Length>ProcessingContract.MaxDiagnosticLength
                    ?diagnostic[..ProcessingContract.MaxDiagnosticLength]:diagnostic;
                result.Add(text);
                if(result.Count>=ProcessingContract.MaxDiagnostics)break;
            }
        }
        return Array.AsReadOnly(result.ToArray());
    }
}

/// <summary>加工产品堆叠等价身份；独立版本域，不与完整性指纹混用。</summary>
internal sealed record ProcessingStackIdentity(int Version,string Fingerprint);

/// <summary>堆叠兼容性请求；真实堆叠仍须额外满足原版堆叠条件。</summary>
internal sealed record ProcessingStackRequest(
    bool VanillaStackConditionsSatisfied,
    bool LeftHasPayload,
    bool RightHasPayload,
    ProcessingDecodeResult? Left,
    ProcessingDecodeResult? Right,
    string? CurrentSaveId);

/// <summary>堆叠兼容性判定结果；不执行任何真实库存合并或属性平均。</summary>
internal sealed record ProcessingStackDecision(
    ProcessingStackDecisionStatus Status,
    string ReasonCode,
    ProcessingStackIdentity? StackIdentity);
