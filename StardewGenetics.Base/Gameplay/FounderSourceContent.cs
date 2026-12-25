using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>声明式首次始祖来源映射条目：物种 + 来源类型 + 可选来源标识映射到该物种命名始祖群。</summary>
internal sealed class FounderSourceMappingConfig
{
    public string? Species {get;set;}
    public string? SourceType {get;set;}
    public string? SourceId {get;set;}
    public string? Population {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>Base 首次始祖来源映射内容包；最终资产按所有者字典承载并允许第三方内容包扩展。</summary>
internal sealed class FounderSourceContentPack
{
    internal const int CurrentFormatVersion=1;

    public int FormatVersion {get;set;}=CurrentFormatVersion;
    public string? OwnerId {get;set;}=BaseOfficialContent.OwnerId;
    public string? Version {get;set;}="1.0.0";
    public List<FounderSourceMappingConfig>? FounderSourceMappings {get;set;}=new();

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>通过结构、重复键与冻结目录引用校验的不可变来源映射条目。</summary>
internal sealed record FounderSourceMappingDefinition(
    string OwnerId,
    string SpeciesId,
    string SourceType,
    string? SourceId,
    string Population);

/// <summary>不可变已校验来源映射表；精确匹配优先于通用匹配，物种相互隔离，确定性 Ordinal 比较。</summary>
internal sealed class FounderSourceMappingTable
{
    private readonly record struct Key(string SpeciesId,string SourceType,string? SourceId);
    private readonly Dictionary<Key,string> mappings;

    private FounderSourceMappingTable(IReadOnlyList<FounderSourceMappingDefinition> entries)
    {
        Entries=entries;
        mappings=new Dictionary<Key,string>(entries.Count);
        foreach(var entry in entries)
            mappings[new Key(entry.SpeciesId,entry.SourceType,entry.SourceId)]=entry.Population;
    }

    internal IReadOnlyList<FounderSourceMappingDefinition> Entries {get;}
    internal int Count=>Entries.Count;

    internal static FounderSourceMappingTable Create(IEnumerable<FounderSourceMappingDefinition> entries) =>
        new(Array.AsReadOnly(entries.OrderBy(entry=>entry.SpeciesId,StringComparer.Ordinal)
            .ThenBy(entry=>entry.SourceType,StringComparer.Ordinal)
            .ThenBy(entry=>entry.SourceId??string.Empty,StringComparer.Ordinal)
            .ThenBy(entry=>entry.OwnerId,StringComparer.Ordinal)
            .ThenBy(entry=>entry.Population,StringComparer.Ordinal).ToArray()));

    /// <summary>按精确来源标识优先、来源类型通用匹配其次解析；无匹配返回默认路径，非法输入返回失败。</summary>
    internal HostFounderSourceResolution Resolve(string speciesId,string sourceType,string? sourceId)
    {
        if(string.IsNullOrWhiteSpace(speciesId)||
            !HostFounderSourceIdentifier.IsValid(sourceType)||
            (sourceId!=null&&!HostFounderSourceIdentifier.IsValid(sourceId)))
            return HostFounderSourceResolution.Failed;
        if(sourceId!=null&&mappings.TryGetValue(new Key(speciesId,sourceType,sourceId),out var exact))
            return HostFounderSourceResolution.Mapped(exact);
        if(mappings.TryGetValue(new Key(speciesId,sourceType,null),out var generic))
            return HostFounderSourceResolution.Mapped(generic);
        return HostFounderSourceResolution.Default;
    }
}

/// <summary>来源映射校验结果；任一诊断存在时整组映射不可信且不发布部分映射。</summary>
internal sealed class FounderSourceValidationResult
{
    internal FounderSourceValidationResult(bool isTrusted,FounderSourceMappingTable? table,
        IReadOnlyList<string> diagnostics)
    {
        IsTrusted=isTrusted;
        Table=table;
        Diagnostics=diagnostics;
    }

    internal bool IsTrusted {get;}
    internal FounderSourceMappingTable? Table {get;}
    internal IReadOnlyList<string> Diagnostics {get;}

    internal static FounderSourceValidationResult Untrusted(IEnumerable<string> diagnostics)
    {
        var ordered=diagnostics.Where(message=>!string.IsNullOrWhiteSpace(message))
            .Distinct(StringComparer.Ordinal).OrderBy(message=>message,StringComparer.Ordinal).ToArray();
        return new(false,null,Array.AsReadOnly(ordered));
    }
}

/// <summary>官方空来源映射资产加载、解析与序列化入口；真实游戏渠道映射不在此阶段绑定。</summary>
internal static class BaseFounderSourceContent
{
    internal const int CurrentFormatVersion=FounderSourceContentPack.CurrentFormatVersion;

    internal static readonly JsonSerializerOptions SerializerOptions=new()
    {
        PropertyNameCaseInsensitive=true,
        WriteIndented=true
    };

    /// <summary>构造与 assets/founder_sources.json 等价且不含任何真实渠道绑定的官方默认内容包。</summary>
    internal static FounderSourceContentPack DefaultPack()=>new()
    {
        FormatVersion=CurrentFormatVersion,
        OwnerId=BaseOfficialContent.OwnerId,
        Version="1.0.0",
        FounderSourceMappings=new List<FounderSourceMappingConfig>()
    };

    /// <summary>从 Base 模组目录读取官方来源映射资产；缺失时返回空官方包。</summary>
    internal static Dictionary<string,FounderSourceContentPack> LoadAsset(string modDirectory)
    {
        if(string.IsNullOrWhiteSpace(modDirectory))
            throw new ArgumentException("Mod directory required.",nameof(modDirectory));
        string path=Path.Combine(modDirectory,"assets","founder_sources.json");
        if(!File.Exists(path))
        {
            return new Dictionary<string,FounderSourceContentPack>(StringComparer.Ordinal)
            {
                [BaseOfficialContent.OwnerId]=DefaultPack()
            };
        }
        return ParseAsset(File.ReadAllText(path));
    }

    /// <summary>解析官方单包 JSON 并包装为最终资产所需的按所有者索引字典。</summary>
    internal static Dictionary<string,FounderSourceContentPack> ParseAsset(string json)
    {
        var pack=JsonSerializer.Deserialize<FounderSourceContentPack>(json,SerializerOptions)
            ??throw new InvalidDataException("Base founder source content is empty.");
        if(!string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
            throw new InvalidDataException(
                $"Base founder source content owner '{pack.OwnerId}' does not match '{BaseOfficialContent.OwnerId}'.");
        return new Dictionary<string,FounderSourceContentPack>(StringComparer.Ordinal)
        {
            [BaseOfficialContent.OwnerId]=pack
        };
    }

    /// <summary>解析最终资产字典 JSON（Dictionary&lt;string, FounderSourceContentPack&gt;）。</summary>
    internal static Dictionary<string,FounderSourceContentPack> ParseFinalAsset(string json)=>
        JsonSerializer.Deserialize<Dictionary<string,FounderSourceContentPack>>(json,SerializerOptions)
        ??throw new InvalidDataException("Base founder source final asset is empty.");

    /// <summary>序列化单包或最终资产以支持测试与诊断；不是存档写入入口。</summary>
    internal static string SerializeAsset<T>(T value)=>JsonSerializer.Serialize(value,SerializerOptions);
}

/// <summary>来源映射结构与冻结目录引用校验；任何非法项或跨包冲突使整组映射失败且不部分生效。</summary>
internal static class FounderSourceContentValidator
{
    internal const int MaxPacks=256;
    internal const int MaxMappingsPerPack=1024;
    internal const int MaxStringLength=128;
    internal const int MaxLookupLength=512;

    internal static FounderSourceValidationResult Validate(
        IReadOnlyDictionary<string,FounderSourceContentPack>? packs,GeneticsCatalog? catalog)
    {
        var diagnostics=new List<string>();
        if(catalog==null||!catalog.RulesFrozen)
        {
            diagnostics.Add("Frozen genetic catalog is unavailable; founder source mappings cannot be validated.");
            return FounderSourceValidationResult.Untrusted(diagnostics);
        }
        if(packs==null)
        {
            diagnostics.Add("Founder source content asset is unavailable.");
            return FounderSourceValidationResult.Untrusted(diagnostics);
        }
        var speciesById=new Dictionary<string,SpeciesDefinition>(StringComparer.Ordinal);
        foreach(var species in catalog.Species??Array.Empty<SpeciesDefinition>())
            if(species!=null&&!string.IsNullOrWhiteSpace(species.Id))
                speciesById[species.Id]=species;

        var ordered=packs.OrderBy(pair=>pair.Key??string.Empty,StringComparer.Ordinal).ToArray();
        if(ordered.Length>MaxPacks)
            diagnostics.Add($"Founder source content pack count {ordered.Length} exceeds maximum {MaxPacks}.");
        var entries=new List<FounderSourceMappingDefinition>();
        var seen=new Dictionary<(string Species,string SourceType,string? SourceId),string>();
        bool officialPresent=false;
        int processed=0;
        foreach(var pair in ordered)
        {
            processed++;
            if(processed>MaxPacks)break;
            string key=pair.Key??string.Empty;
            string label=string.IsNullOrWhiteSpace(key)?"<null>":key;
            var pack=pair.Value;
            void Add(string message)=>diagnostics.Add($"Content pack '{label}': {message}");
            if(pack==null)
            {
                Add("Pack entry is null.");
                continue;
            }
            bool ownerKeyMismatch=!string.Equals(key,pack.OwnerId,StringComparison.Ordinal);
            if(ownerKeyMismatch)
                Add($"Dictionary key '{key}' does not match OwnerId '{pack.OwnerId}'.");
            if(pack.FormatVersion!=BaseFounderSourceContent.CurrentFormatVersion)
                Add($"Unsupported FormatVersion {pack.FormatVersion}; expected {BaseFounderSourceContent.CurrentFormatVersion}.");
            if(!HostFounderSourceIdentifier.IsValid(pack.OwnerId))
                Add("OwnerId is empty or invalid.");
            if(!IsValidText(pack.Version))
                Add("Version is empty or invalid.");
            if(HasUnknownFields(pack.Additional,out var unknown))
                Add("Unknown fields: "+unknown);
            if(!ownerKeyMismatch&&string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
                officialPresent=true;
            if(pack.FormatVersion!=BaseFounderSourceContent.CurrentFormatVersion||ownerKeyMismatch||
                !HostFounderSourceIdentifier.IsValid(pack.OwnerId))
                continue;
            if(pack.FounderSourceMappings==null)
            {
                Add("FounderSourceMappings is required.");
                continue;
            }
            if(pack.FounderSourceMappings.Count>MaxMappingsPerPack)
            {
                Add($"FounderSourceMappings count {pack.FounderSourceMappings.Count} exceeds maximum {MaxMappingsPerPack}.");
                continue;
            }
            for(int index=0;index<pack.FounderSourceMappings.Count;index++)
            {
                var config=pack.FounderSourceMappings[index];
                if(config==null)
                {
                    Add($"FounderSourceMappings[{index}] is null.");
                    continue;
                }
                bool valid=true;
                if(HasUnknownFields(config.Additional,out var entryUnknown))
                {
                    Add($"FounderSourceMappings[{index}] unknown fields: {entryUnknown}");
                    valid=false;
                }
                if(!IsValidText(config.Species,MaxLookupLength))
                {
                    Add($"FounderSourceMappings[{index}] Species is missing or invalid.");
                    valid=false;
                }
                if(!HostFounderSourceIdentifier.IsValid(config.SourceType))
                {
                    Add($"FounderSourceMappings[{index}] SourceType is missing or invalid.");
                    valid=false;
                }
                if(config.SourceId!=null&&!HostFounderSourceIdentifier.IsValid(config.SourceId))
                {
                    Add($"FounderSourceMappings[{index}] SourceId is empty or invalid.");
                    valid=false;
                }
                if(!IsValidText(config.Population,MaxLookupLength))
                {
                    Add($"FounderSourceMappings[{index}] Population is missing or invalid.");
                    valid=false;
                }
                if(!valid)continue;
                var mapKey=(config.Species!,config.SourceType!,config.SourceId);
                if(seen.TryGetValue(mapKey,out var existingOwner))
                {
                    Add($"FounderSourceMappings[{index}] duplicates founder source mapping key "+
                        $"(Species='{config.Species}', SourceType='{config.SourceType}', "+
                        $"SourceId={(config.SourceId==null?"<none>":"'"+config.SourceId+"'")}) "+
                        $"already declared by owner '{existingOwner}'.");
                    continue;
                }
                seen[mapKey]=pack.OwnerId!;
                if(!speciesById.TryGetValue(config.Species!,out var species))
                {
                    Add($"FounderSourceMappings[{index}] references unknown species '{config.Species}'.");
                    continue;
                }
                if(species.FounderPopulations==null||!species.FounderPopulations.Any(population=>
                    population!=null&&string.Equals(population.Name,config.Population,StringComparison.Ordinal)))
                {
                    Add($"FounderSourceMappings[{index}] references unknown or cross-species founder "+
                        $"population '{config.Population}' for species '{config.Species}'.");
                    continue;
                }
                entries.Add(new FounderSourceMappingDefinition(pack.OwnerId!,config.Species!,
                    config.SourceType!,config.SourceId,config.Population!));
            }
        }
        if(!officialPresent)
            diagnostics.Add($"Official Base founder source content pack '{BaseOfficialContent.OwnerId}' is missing.");
        if(diagnostics.Count>0)return FounderSourceValidationResult.Untrusted(diagnostics);
        return new(true,FounderSourceMappingTable.Create(entries),Array.Empty<string>());
    }

    private static bool IsValidText(string? value,int max=MaxStringLength)=>
        !string.IsNullOrWhiteSpace(value)&&value.Length<=max&&value.Trim()==value&&
        value.All(c=>!char.IsControl(c));

    private static bool HasUnknownFields(Dictionary<string,JsonElement>? additional,out string unknown)
    {
        unknown=string.Empty;
        if(additional==null||additional.Count==0)return false;
        unknown=string.Join(", ",additional.Keys.OrderBy(key=>key,StringComparer.Ordinal));
        return true;
    }
}

/// <summary>
/// 来源映射最终资产提供器：加载、冻结目录引用校验、缓存与失效刷新；
/// 配置不可用或非法时整组映射保持不可信并让来源请求 fail-closed，默认初始化路径不受影响。
/// </summary>
internal sealed class FounderSourceContentProvider
{
    private readonly Func<Dictionary<string,FounderSourceContentPack>?> loadAsset;
    private readonly Func<GeneticsCatalog?> catalogProvider;
    private readonly Action<string>? warn;
    private FounderSourceValidationResult? cached;
    private bool resolving;
    private string? lastLoggedSignature;

    internal FounderSourceContentProvider(Func<Dictionary<string,FounderSourceContentPack>?> loadAsset,
        Func<GeneticsCatalog?> catalogProvider,Action<string>? warn=null)
    {
        this.loadAsset=loadAsset??throw new ArgumentNullException(nameof(loadAsset));
        this.catalogProvider=catalogProvider??throw new ArgumentNullException(nameof(catalogProvider));
        this.warn=warn;
    }

    internal bool IsCached=>cached!=null;

    /// <summary>取得当前校验结果；缓存、递归、目录未就绪或加载异常均返回明确诊断而不部分发布映射。</summary>
    internal FounderSourceValidationResult GetResult(bool forceRefresh=false)
    {
        if(forceRefresh)Invalidate();
        if(cached!=null)return cached;
        if(resolving)
            return Log(FounderSourceValidationResult.Untrusted(new[]
            {
                "Founder source content resolution re-entered recursively; source mappings unavailable."
            }));
        resolving=true;
        try
        {
            GeneticsCatalog? catalog=null;
            try{catalog=catalogProvider();}
            catch(Exception){catalog=null;}
            if(catalog==null||!catalog.RulesFrozen)
                return Log(FounderSourceValidationResult.Untrusted(new[]
                {
                    "Frozen genetic catalog is unavailable; founder source mappings cannot be validated."
                }));
            Dictionary<string,FounderSourceContentPack>? asset=null;
            string? loadFailure=null;
            try{asset=loadAsset();}
            catch(Exception ex){loadFailure=ex.GetType().Name;}
            var result=FounderSourceContentValidator.Validate(asset,catalog);
            if(asset==null&&loadFailure!=null)
            {
                var diagnostics=result.Diagnostics.ToList();
                diagnostics.Add($"Founder source content asset load failed ({loadFailure}).");
                result=FounderSourceValidationResult.Untrusted(diagnostics);
            }
            cached=result;
            return Log(result);
        }
        finally{resolving=false;}
    }

    /// <summary>按来源上下文解析；无映射返回 Default，配置不可信/非法请求/异常返回 Failed。</summary>
    internal HostFounderSourceResolution Resolve(HostFounderSourceRequest? request)
    {
        if(request==null||string.IsNullOrWhiteSpace(request.SpeciesId)||
            !HostFounderSourceIdentifier.IsValid(request.SourceType)||
            (request.SourceId!=null&&!HostFounderSourceIdentifier.IsValid(request.SourceId)))
            return HostFounderSourceResolution.Failed;
        var result=GetResult();
        if(!result.IsTrusted||result.Table==null)return HostFounderSourceResolution.Failed;
        var resolution=result.Table.Resolve(request.SpeciesId,request.SourceType,request.SourceId);
        if(request.SourceType!="stardew.shop")return resolution;
        return resolution with { ShopVariantChance=BaseShopVariantChances.ForShop(request.SourceId) };
    }

    /// <summary>提前校验当前资产并记录诊断；非法映射不会抛异常阻断默认路径。</summary>
    internal FounderSourceValidationResult WarmUp()=>GetResult();

    /// <summary>资产失效后清除缓存；下一次解析重新读取最终资产。</summary>
    internal bool Invalidate()
    {
        bool changed=cached!=null;
        cached=null;
        lastLoggedSignature=null;
        return changed;
    }

    private FounderSourceValidationResult Log(FounderSourceValidationResult result)
    {
        if(warn!=null&&result.Diagnostics.Count>0)
        {
            string signature=string.Join("\n",result.Diagnostics);
            if(!string.Equals(signature,lastLoggedSignature,StringComparison.Ordinal))
            {
                lastLoggedSignature=signature;
                foreach(var diagnostic in result.Diagnostics)
                    warn("Base founder source content diagnostic: "+diagnostic);
            }
        }
        return result;
    }
}

/// <summary>B8.1 商店逐件变异的旧版默认概率；由 Base 作为官方玩法平衡数据提供。</summary>
internal static class BaseShopVariantChances
{
    internal const double SeedShop=1.0/300.0;
    internal const double Joja=1.0/500.0;
    internal const double Traveler=0.25;
    internal const double Default=1.0/400.0;

    internal static double ForShop(string? shopId)=>shopId switch
    {
        "SeedShop"=>SeedShop,
        "Joja"=>Joja,
        "Traveler"=>Traveler,
        _=>Default
    };
}
