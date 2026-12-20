using System.Text.Json;

namespace StardewGenetics.Base;

/// <summary>工作台配方原料项。</summary>
internal sealed class BreedingRecipeIngredient
{
    public string ItemId {get;set;}="";
    public int Count {get;set;}=1;
}

/// <summary>Base 官方传统育种玩法配置资产；支持 Content Patcher 通过最终资产编辑。</summary>
internal sealed class BreedingContentPack
{
    internal const int CurrentFormatVersion=1;

    public int FormatVersion {get;set;}=CurrentFormatVersion;
    public string OwnerId {get;set;}=BaseOfficialContent.OwnerId;
    public string Version {get;set;}="1.0.0";
    public int NurseryFee {get;set;}=20;
    /// <summary>人工自交/杂交批次每尝试的基础费用；由 Base 注册为 Host 权威基础规则。</summary>
    public int HybridizationFee {get;set;}=10;
    public int MaxBatchAttempts {get;set;}=10;
    public int BreedingDurationDays {get;set;}=1;
    public int PredictionDefaultSamples {get;set;}=2048;
    public int PredictionHighPrecisionSamples {get;set;}=8192;
    public int PredictionMaxCombinations {get;set;}=4096;
    public int TransplantGrowthReductionDays {get;set;}=1;
    /// <summary>B8.4 官方默认即时提取基础金币费用（合法 0..1,000,000；B10 统一平衡）</summary>
    public int ExtractionFee {get;set;}=30;
    /// <summary>B8.4 官方默认即时精准编辑基础金币费用（合法 0..1,000,000；B10 统一平衡）</summary>
    public int GeneEditingFee {get;set;}=50;
    /// <summary>B8.4 官方默认每项有效改造附加金币费用（合法 1..1000，受 Host ModificationSurcharge 基础值上限约束）</summary>
    public int GeneEditingModificationSurcharge {get;set;}=50;
    /// <summary>B8.4 通用空白承载物建议售价（玩家出售价格；默认不加入商店购买库存）</summary>
    public int BlankCarrierPrice {get;set;}=150;
    /// <summary>自然授粉基础成功率（0..1，默认 15%）；由 Base 注册为 Host 权威自然授粉设置。</summary>
    public double NaturalPollinationBaseSuccessRate {get;set;}=0.15;
    /// <summary>自然授粉最终成功率上限（0..1，默认 50%）；最终成功率按此上限封顶。</summary>
    public double NaturalPollinationMaxSuccessRate {get;set;}=0.50;
    public List<BreedingRecipeIngredient> WorkbenchRecipe {get;set;}=new()
    {
        new() {ItemId="388",Count=25},
        new() {ItemId="771",Count=10}
    };
    /// <summary>B6.3 默认空白承载物配方：精炼石英 1、铜锭 1、纤维 5 → 1</summary>
    public List<BreedingRecipeIngredient> BlankCarrierRecipe {get;set;}=new()
    {
        new() {ItemId="338",Count=1},
        new() {ItemId="334",Count=1},
        new() {ItemId="771",Count=5}
    };
    /// <summary>B6.3 默认基因工程工作台配方：硬木 20、铁锭 10、金锭 5、精炼石英 10、电池组 1 → 1</summary>
    public List<BreedingRecipeIngredient> GeneWorkbenchRecipe {get;set;}=new()
    {
        new() {ItemId="709",Count=20},
        new() {ItemId="335",Count=10},
        new() {ItemId="336",Count=5},
        new() {ItemId="338",Count=10},
        new() {ItemId="787",Count=1}
    };
    public ProgressionConfig Progression {get;set;}=ProgressionConfig.Default();

    internal BreedingContentPack Clone()=>new()
    {
        FormatVersion=FormatVersion,
        OwnerId=OwnerId,
        Version=Version,
        NurseryFee=NurseryFee,
        HybridizationFee=HybridizationFee,
        MaxBatchAttempts=MaxBatchAttempts,
        BreedingDurationDays=BreedingDurationDays,
        PredictionDefaultSamples=PredictionDefaultSamples,
        PredictionHighPrecisionSamples=PredictionHighPrecisionSamples,
        PredictionMaxCombinations=PredictionMaxCombinations,
        TransplantGrowthReductionDays=TransplantGrowthReductionDays,
        ExtractionFee=ExtractionFee,
        GeneEditingFee=GeneEditingFee,
        GeneEditingModificationSurcharge=GeneEditingModificationSurcharge,
        BlankCarrierPrice=BlankCarrierPrice,
        NaturalPollinationBaseSuccessRate=NaturalPollinationBaseSuccessRate,
        NaturalPollinationMaxSuccessRate=NaturalPollinationMaxSuccessRate,
        WorkbenchRecipe=WorkbenchRecipe?.Where(item=>item!=null)
            .Select(item=>new BreedingRecipeIngredient{ItemId=item.ItemId,Count=item.Count}).ToList()
            ??new List<BreedingRecipeIngredient>(),
        BlankCarrierRecipe=BlankCarrierRecipe?.Where(item=>item!=null)
            .Select(item=>new BreedingRecipeIngredient{ItemId=item.ItemId,Count=item.Count}).ToList()
            ??new List<BreedingRecipeIngredient>(),
        GeneWorkbenchRecipe=GeneWorkbenchRecipe?.Where(item=>item!=null)
            .Select(item=>new BreedingRecipeIngredient{ItemId=item.ItemId,Count=item.Count}).ToList()
            ??new List<BreedingRecipeIngredient>(),
        Progression=Progression?.Clone()??ProgressionConfig.Default()
    };

    internal bool Valid()
    {
        if(FormatVersion!=CurrentFormatVersion||OwnerId!=BaseOfficialContent.OwnerId||
            string.IsNullOrWhiteSpace(Version)||Progression==null||!Progression.Valid())return false;
        if(NurseryFee<0||NurseryFee>1_000_000||HybridizationFee<0||HybridizationFee>1_000_000||
            ExtractionFee<0||ExtractionFee>1_000_000||GeneEditingFee<0||GeneEditingFee>1_000_000||
            GeneEditingModificationSurcharge<1||GeneEditingModificationSurcharge>1000||
            BlankCarrierPrice<0||BlankCarrierPrice>1_000_000||
            !double.IsFinite(NaturalPollinationBaseSuccessRate)||
            NaturalPollinationBaseSuccessRate<0||NaturalPollinationBaseSuccessRate>1||
            !double.IsFinite(NaturalPollinationMaxSuccessRate)||
            NaturalPollinationMaxSuccessRate<0||NaturalPollinationMaxSuccessRate>1||
            MaxBatchAttempts<1||MaxBatchAttempts>100||
            BreedingDurationDays<1||BreedingDurationDays>30||TransplantGrowthReductionDays<0||
            TransplantGrowthReductionDays>7||PredictionDefaultSamples<1||
            PredictionDefaultSamples>PredictionHighPrecisionSamples||
            PredictionHighPrecisionSamples>65536||PredictionMaxCombinations<1||
            PredictionMaxCombinations>100_000||!ValidRecipe(WorkbenchRecipe)||
            !ValidRecipe(BlankCarrierRecipe)||!ValidRecipe(GeneWorkbenchRecipe))return false;
        return true;
    }

    private static bool ValidRecipe(List<BreedingRecipeIngredient>? recipe)
    {
        if(recipe==null||recipe.Count==0||recipe.Count>16)return false;
        foreach(var item in recipe)
        {
            if(item==null||string.IsNullOrWhiteSpace(item.ItemId)||item.ItemId.Length>64||
                item.ItemId.Trim()!=item.ItemId||item.Count<1||item.Count>9999)return false;
        }
        return true;
    }
}

internal static class BaseBreedingConfig
{
    private static readonly JsonSerializerOptions Options=new()
    {
        PropertyNameCaseInsensitive=true,
        WriteIndented=true
    };

    internal static BreedingContentPack Default()=>new();

    /// <summary>从模组目录读取官方 breeding.json 并包装为按所有者索引的字典资产。</summary>
    internal static Dictionary<string,BreedingContentPack> LoadAsset(string modDirectory)
    {
        if(string.IsNullOrWhiteSpace(modDirectory))
            throw new ArgumentException("Mod directory required.",nameof(modDirectory));
        string path=Path.Combine(modDirectory,"assets","breeding.json");
        if(!File.Exists(path))return new Dictionary<string,BreedingContentPack>(StringComparer.Ordinal)
            {[BaseOfficialContent.OwnerId]=Default()};
        return ParseAsset(File.ReadAllText(path));
    }

    internal static Dictionary<string,BreedingContentPack> ParseAsset(string json)
    {
        var pack=JsonSerializer.Deserialize<BreedingContentPack>(json,Options)
            ??throw new InvalidDataException("Base breeding content is empty.");
        if(!string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
            throw new InvalidDataException(
                $"Base breeding content owner '{pack.OwnerId}' does not match '{BaseOfficialContent.OwnerId}'.");
        if(!pack.Valid())
            throw new InvalidDataException("Base breeding content is invalid.");
        return new Dictionary<string,BreedingContentPack>(StringComparer.Ordinal)
            {[BaseOfficialContent.OwnerId]=pack.Clone()};
    }

    internal static BreedingContentPack ParseSingle(string json)
    {
        var asset=ParseAsset(json);
        return asset[BaseOfficialContent.OwnerId];
    }

}
