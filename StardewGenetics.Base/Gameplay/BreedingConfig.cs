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
    public List<BreedingRecipeIngredient> WorkbenchRecipe {get;set;}=new()
    {
        new() {ItemId="388",Count=25},
        new() {ItemId="771",Count=10}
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
        WorkbenchRecipe=WorkbenchRecipe?.Where(item=>item!=null)
            .Select(item=>new BreedingRecipeIngredient{ItemId=item.ItemId,Count=item.Count}).ToList()
            ??new List<BreedingRecipeIngredient>(),
        Progression=Progression?.Clone()??ProgressionConfig.Default()
    };

    internal bool Valid()
    {
        if(FormatVersion!=CurrentFormatVersion||OwnerId!=BaseOfficialContent.OwnerId||
            string.IsNullOrWhiteSpace(Version)||Progression==null||!Progression.Valid())return false;
        if(NurseryFee<0||NurseryFee>1_000_000||HybridizationFee<0||HybridizationFee>1_000_000||
            MaxBatchAttempts<1||MaxBatchAttempts>100||
            BreedingDurationDays<1||BreedingDurationDays>30||TransplantGrowthReductionDays<0||
            TransplantGrowthReductionDays>7||PredictionDefaultSamples<1||
            PredictionDefaultSamples>PredictionHighPrecisionSamples||
            PredictionHighPrecisionSamples>65536||PredictionMaxCombinations<1||
            PredictionMaxCombinations>100_000||WorkbenchRecipe==null||WorkbenchRecipe.Count==0||
            WorkbenchRecipe.Count>16)return false;
        foreach(var item in WorkbenchRecipe)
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
