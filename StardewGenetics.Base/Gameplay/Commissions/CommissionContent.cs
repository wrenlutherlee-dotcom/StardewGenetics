using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Base;

/// <summary>育种委托类型：原版普通公告栏日常委托或原版特别订单板订单。</summary>
internal enum CommissionType
{
    Normal=0,
    SpecialOrder=1
}

/// <summary>育种委托中英文文本配置；En 与 Zh 均须非空，支持 {npc}/{item}/{quantity}/{conditions}/{deadline}/{rewards} 等占位符。</summary>
internal sealed class CommissionTextConfig
{
    public string? En {get;set;}
    public string? Zh {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}

    internal string Select(bool chinese)=>chinese
        ?(string.IsNullOrWhiteSpace(Zh)?En??string.Empty:Zh!)
        :(string.IsNullOrWhiteSpace(En)?Zh??string.Empty:En!);

    internal bool Valid()=>!string.IsNullOrWhiteSpace(En)&&!string.IsNullOrWhiteSpace(Zh)&&
        En!.Length<=2000&&Zh!.Length<=2000;
}

/// <summary>单条遗传性状条件内容配置；Min/Max 至少提供一项，均为包含边界，直接对应现有数值遗传效果。</summary>
internal sealed class CommissionConditionConfig
{
    public string? EffectId {get;set;}
    public decimal? Min {get;set;}
    public decimal? Max {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>育种委托设置配置；目标生成概率以百分比表示，默认普通公告栏 15%、特别订单候选 20%。</summary>
internal sealed class CommissionSettingsConfig
{
    public double? NormalQuestChancePercent {get;set;}=15;
    public double? SpecialOrderChancePercent {get;set;}=20;

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>单条育种委托模板配置；支持最终资产 Content Patcher 扩展与覆盖。</summary>
internal sealed class CommissionTemplateConfig
{
    public string? Id {get;set;}
    public string? Type {get;set;}
    public string? NpcId {get;set;}
    public string? SpeciesId {get;set;}
    public string? Role {get;set;}
    public int? QuantityMin {get;set;}=1;
    public int? QuantityMax {get;set;}=1;
    public List<CommissionConditionConfig>? Conditions {get;set;}=new();
    public List<string>? Seasons {get;set;}=new();
    public int? MinDaysPlayed {get;set;}=0;
    public List<string>? RequiredMail {get;set;}=new();
    public string? Duration {get;set;}="Week";
    public int? DeadlineDays {get;set;}
    public int? Weight {get;set;}=1;
    public int? GoldReward {get;set;}
    public int? ExperienceReward {get;set;}
    public int? FriendshipReward {get;set;}=0;
    public CommissionTextConfig? Title {get;set;}
    public CommissionTextConfig? Description {get;set;}
    public CommissionTextConfig? Objective {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>StardewGenetics.Base/CommissionContent 内容包；最终资产按所有者字典承载并允许 Content Patcher 编辑。</summary>
internal sealed class CommissionContentPack
{
    public int FormatVersion {get;set;}=BaseCommissionContent.CurrentFormatVersion;
    public string? OwnerId {get;set;}=BaseOfficialContent.OwnerId;
    public string? Version {get;set;}="1.0.0";
    public CommissionSettingsConfig? Settings {get;set;}=new();
    public List<CommissionTemplateConfig>? Templates {get;set;}=new();

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>已校验的数值遗传条件定义。</summary>
internal sealed record CommissionConditionDefinition(string EffectId,decimal? Min,decimal? Max);

/// <summary>已通过结构校验的育种委托模板；ItemId 由运行时冻结目录解析后填充。</summary>
internal sealed record CommissionTemplate
{
    internal string OwnerId {get;init;}="";
    internal string Id {get;init;}="";
    internal CommissionType Type {get;init;}
    internal string NpcId {get;init;}="";
    internal string SpeciesId {get;init;}="";
    internal string Role {get;init;}="";
    internal string ItemId {get;init;}="";
    internal int QuantityMin {get;init;}=1;
    internal int QuantityMax {get;init;}=1;
    internal IReadOnlyList<CommissionConditionDefinition> Conditions {get;init;}=Array.Empty<CommissionConditionDefinition>();
    internal IReadOnlyList<string> Seasons {get;init;}=Array.Empty<string>();
    internal int MinDaysPlayed {get;init;}
    internal IReadOnlyList<string> RequiredMail {get;init;}=Array.Empty<string>();
    internal string Duration {get;init;}="Week";
    internal int DeadlineDays {get;init;}
    internal int Weight {get;init;}=1;
    internal int GoldReward {get;init;}
    internal int ExperienceReward {get;init;}
    internal int FriendshipReward {get;init;}
    internal CommissionTextConfig Title {get;init;}=new();
    internal CommissionTextConfig Description {get;init;}=new();
    internal CommissionTextConfig Objective {get;init;}=new();
    internal string SpecialOrderKey=>BaseCommissionContent.SpecialOrderKeyFor(Id);
    internal string StringKeyPrefix=>BaseCommissionContent.SpecialOrderStringPrefixFor(OwnerId,Id);
}

/// <summary>已解析的委托设置：生成概率百分比，范围 0..100。</summary>
internal sealed record CommissionSettings(double NormalQuestChancePercent,double SpecialOrderChancePercent)
{
    internal static CommissionSettings Default {get;}=new(15,20);
}

/// <summary>
/// 普通公告栏育种委托的接受后天数（含接受当天）：原版种子委托 2 天；收获物委托默认 7 天，
/// 官方模板按作物生长周期显式配置。特别订单继续使用原版 Duration，不使用此值。
/// </summary>
internal static class CommissionDeadlines
{
    internal const int MinimumDays=1;
    internal const int MaximumDays=28;
    internal const int SeedDefaultDays=2;
    internal const int HarvestDefaultDays=7;

    internal static int DefaultDays(string? role)=>
        string.Equals(role,MaterialRoles.Seed,StringComparison.Ordinal)?SeedDefaultDays:HarvestDefaultDays;

    internal static int Resolve(string? role,int? configuredDays)=>configuredDays??DefaultDays(role);

    internal static int ForMetadata(CommissionInstanceMetadata? metadata)=>
        metadata==null||metadata.DeadlineDays<=0?SeedDefaultDays:metadata.DeadlineDays;
}

/// <summary>委托运行时验证快照：合法模板与诊断；按内容修订与冻结目录/进度范围缓存。</summary>
internal sealed class CommissionCatalogSnapshot
{
    internal CommissionCatalogSnapshot(IReadOnlyList<CommissionTemplate> templates,
        IReadOnlyList<string> diagnostics,CommissionSettings settings,string key)
    {
        Templates=templates;
        Diagnostics=diagnostics;
        Settings=settings;
        Key=key;
    }

    internal IReadOnlyList<CommissionTemplate> Templates {get;}
    internal IReadOnlyList<string> Diagnostics {get;}
    internal CommissionSettings Settings {get;}
    internal string Key {get;}

    internal CommissionTemplate? Find(string? id)=>
        string.IsNullOrWhiteSpace(id)?null:Templates.FirstOrDefault(template=>
            string.Equals(template.Id,id,StringComparison.Ordinal));
}

/// <summary>写入普通任务 modData 与特别订单 preSelectedItems 的不可变委托实例快照；保存恢复不重抽条件、数量或奖励。</summary>
internal sealed class CommissionConditionMetadata
{
    public string EffectId {get;set;}="";
    public decimal? Min {get;set;}
    public decimal? Max {get;set;}
}

internal sealed class CommissionInstanceMetadata
{
    public int Version {get;set;}=BaseCommissionContent.MetadataVersion;
    public string InstanceId {get;set;}="";
    public string TemplateId {get;set;}="";
    public string Type {get;set;}="Normal";
    public string NpcId {get;set;}="";
    public string SpeciesId {get;set;}="";
    public string ItemId {get;set;}="";
    public string Role {get;set;}="";
    public int RequiredQuantity {get;set;}
    public int DeadlineDays {get;set;}
    public List<CommissionConditionMetadata> Conditions {get;set;}=new();
    public int GoldReward {get;set;}
    public int ExperienceReward {get;set;}
    public int FriendshipReward {get;set;}
    public CommissionTextConfig Title {get;set;}=new();
    public CommissionTextConfig Description {get;set;}=new();
    public CommissionTextConfig Objective {get;set;}=new();

    internal CommissionType ParsedType=>string.Equals(Type,"SpecialOrder",StringComparison.Ordinal)
        ?CommissionType.SpecialOrder:CommissionType.Normal;

    internal bool Valid()=>Version==BaseCommissionContent.MetadataVersion&&
        !string.IsNullOrWhiteSpace(InstanceId)&&InstanceId.Length<=512&&
        !string.IsNullOrWhiteSpace(TemplateId)&&TemplateId.Length<=256&&
        (string.Equals(Type,"Normal",StringComparison.Ordinal)||
         string.Equals(Type,"SpecialOrder",StringComparison.Ordinal))&&
        !string.IsNullOrWhiteSpace(NpcId)&&!string.IsNullOrWhiteSpace(SpeciesId)&&
        !string.IsNullOrWhiteSpace(ItemId)&&
        (string.Equals(Role,MaterialRoles.Seed,StringComparison.Ordinal)||
         string.Equals(Role,MaterialRoles.Harvest,StringComparison.Ordinal))&&
        RequiredQuantity>=1&&RequiredQuantity<=999&&
        DeadlineDays>=0&&DeadlineDays<=CommissionDeadlines.MaximumDays&&
        Conditions!=null&&Conditions.Count is >=1 and <=8&&
        Conditions.All(condition=>condition!=null&&!string.IsNullOrWhiteSpace(condition.EffectId)&&
            (condition.Min.HasValue||condition.Max.HasValue)&&
            (!condition.Min.HasValue||!condition.Max.HasValue||condition.Min<=condition.Max))&&
        GoldReward>=0&&ExperienceReward>0&&FriendshipReward>=0&&
        Title!=null&&Title.Valid()&&Description!=null&&Description.Valid()&&Objective!=null&&Objective.Valid();
}

/// <summary>特别订单数据资产 CustomFields 中携带的静态委托模板快照；供原版 GetSpecialOrder 创建实例后在运行时附加实例元数据。</summary>
internal sealed class CommissionOrderAssetSnapshot
{
    public int Version {get;set;}=BaseCommissionContent.CurrentFormatVersion;
    public string TemplateId {get;set;}="";
    public string OwnerId {get;set;}="";
    public string NpcId {get;set;}="";
    public string SpeciesId {get;set;}="";
    public string Role {get;set;}="";
    public int QuantityMin {get;set;}=1;
    public int QuantityMax {get;set;}=1;
    public List<CommissionConditionConfig> Conditions {get;set;}=new();
    public int GoldReward {get;set;}
    public int ExperienceReward {get;set;}
    public int FriendshipReward {get;set;}
    public CommissionTextConfig Title {get;set;}=new();
    public CommissionTextConfig Description {get;set;}=new();
    public CommissionTextConfig Objective {get;set;}=new();
}

/// <summary>委托实例快照编解码；严格校验版本与字段，损坏记录安全拒绝。</summary>
internal static class CommissionMetadataCodec
{
    internal const int MaximumMetadataJsonLength=64_000;

    private static readonly JsonSerializerOptions Options=new()
    {
        PropertyNameCaseInsensitive=true,
        WriteIndented=false,
        Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    internal static string Encode(CommissionInstanceMetadata metadata)=>JsonSerializer.Serialize(metadata,Options);

    internal static string EncodeAssetSnapshot(CommissionTemplate template)=>JsonSerializer.Serialize(new CommissionOrderAssetSnapshot
    {
        Version=BaseCommissionContent.CurrentFormatVersion,
        TemplateId=template.Id,
        OwnerId=template.OwnerId,
        NpcId=template.NpcId,
        SpeciesId=template.SpeciesId,
        Role=template.Role,
        QuantityMin=template.QuantityMin,
        QuantityMax=template.QuantityMax,
        Conditions=template.Conditions.Select(condition=>new CommissionConditionConfig
        {
            EffectId=condition.EffectId,Min=condition.Min,Max=condition.Max
        }).ToList(),
        GoldReward=template.GoldReward,
        ExperienceReward=template.ExperienceReward,
        FriendshipReward=template.FriendshipReward,
        Title=new CommissionTextConfig{En=template.Title.En,Zh=template.Title.Zh},
        Description=new CommissionTextConfig{En=template.Description.En,Zh=template.Description.Zh},
        Objective=new CommissionTextConfig{En=template.Objective.En,Zh=template.Objective.Zh}
    },Options);

    internal static bool TryDecodeAssetSnapshot(string? json,out CommissionOrderAssetSnapshot? snapshot)
    {
        snapshot=null;
        if(string.IsNullOrWhiteSpace(json)||json.Length>MaximumMetadataJsonLength)return false;
        try
        {
            var parsed=JsonSerializer.Deserialize<CommissionOrderAssetSnapshot>(json,Options);
            if(parsed==null||parsed.Version!=BaseCommissionContent.CurrentFormatVersion||
                string.IsNullOrWhiteSpace(parsed.TemplateId)||string.IsNullOrWhiteSpace(parsed.NpcId)||
                string.IsNullOrWhiteSpace(parsed.SpeciesId)||
                (parsed.Role!=MaterialRoles.Seed&&parsed.Role!=MaterialRoles.Harvest)||
                parsed.Conditions==null||parsed.Conditions.Count==0||
                parsed.Conditions.Any(condition=>condition==null||string.IsNullOrWhiteSpace(condition.EffectId)||
                    (!condition.Min.HasValue&&!condition.Max.HasValue))||
                parsed.Title==null||!parsed.Title.Valid()||parsed.Description==null||!parsed.Description.Valid()||
                parsed.Objective==null||!parsed.Objective.Valid())return false;
            snapshot=parsed;
            return true;
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(ArgumentException){return false;}
    }

    internal static bool TryDecode(string? json,out CommissionInstanceMetadata? metadata)
    {
        metadata=null;
        if(string.IsNullOrWhiteSpace(json)||json.Length>MaximumMetadataJsonLength)return false;
        try
        {
            var parsed=JsonSerializer.Deserialize<CommissionInstanceMetadata>(json,Options);
            if(parsed==null||!parsed.Valid())return false;
            metadata=parsed;
            return true;
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(ArgumentException){return false;}
    }

    internal static CommissionInstanceMetadata Create(CommissionTemplate template,string instanceId,int quantity)=>new()
    {
        Version=BaseCommissionContent.MetadataVersion,
        InstanceId=instanceId,
        TemplateId=template.Id,
        Type=template.Type==CommissionType.SpecialOrder?"SpecialOrder":"Normal",
        NpcId=template.NpcId,
        SpeciesId=template.SpeciesId,
        ItemId=template.ItemId,
        Role=template.Role,
        RequiredQuantity=quantity,
        DeadlineDays=template.DeadlineDays,
        Conditions=template.Conditions.Select(condition=>new CommissionConditionMetadata
        {
            EffectId=condition.EffectId,Min=condition.Min,Max=condition.Max
        }).ToList(),
        GoldReward=template.GoldReward,
        ExperienceReward=template.ExperienceReward,
        FriendshipReward=template.FriendshipReward,
        Title=new CommissionTextConfig{En=template.Title.En,Zh=template.Title.Zh},
        Description=new CommissionTextConfig{En=template.Description.En,Zh=template.Description.Zh},
        Objective=new CommissionTextConfig{En=template.Objective.En,Zh=template.Objective.Zh}
    };
}

/// <summary>官方育种委托内容资产解析、默认模板与资产键名工具。</summary>
internal static class BaseCommissionContent
{
    internal const int CurrentFormatVersion=1;
    internal const int MetadataVersion=1;
    internal const int MaximumTemplatesPerPack=256;
    internal const int MaximumTemplatesTotal=512;
    internal const int MaximumConditionsPerTemplate=4;
    internal const int MaximumQuantityNormal=50;
    internal const int MaximumQuantitySpecial=999;
    internal const int MaximumTextLength=2000;
    internal const string SpecialOrderMetadataField="StardewGenetics.Base/commission";
    internal const string SpecialOrderDescriptionTags="sg_commission_direct_only";

    internal static readonly JsonSerializerOptions SerializerOptions=new()
    {
        PropertyNameCaseInsensitive=true,
        WriteIndented=true
    };

    private static readonly string[] ValidSeasons={"spring","summer","fall","winter"};

    internal static Dictionary<string,CommissionContentPack> LoadAsset(string modDirectory)
    {
        if(string.IsNullOrWhiteSpace(modDirectory))
            throw new ArgumentException("Mod directory required.",nameof(modDirectory));
        return ParseAsset(File.ReadAllText(Path.Combine(modDirectory,"assets","breeding_commissions.json")));
    }

    internal static Dictionary<string,CommissionContentPack> ParseAsset(string json)
    {
        var pack=JsonSerializer.Deserialize<CommissionContentPack>(json,SerializerOptions)
            ??throw new InvalidDataException("Base commission content is empty.");
        if(!string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
            throw new InvalidDataException(
                $"Base commission content owner '{pack.OwnerId}' does not match '{BaseOfficialContent.OwnerId}'.");
        return new Dictionary<string,CommissionContentPack>(StringComparer.Ordinal)
        {
            [BaseOfficialContent.OwnerId]=pack
        };
    }

    internal static string SpecialOrderKeyFor(string templateId)=>"sg.commission."+templateId;

    internal static string SpecialOrderStringPrefixFor(string ownerId,string templateId)=>
        "sg."+SafeSegment(ownerId)+"."+SafeSegment(templateId);

    internal static string SpecialOrderBoxFor(string templateId)=>
        "SG_BreedingCommission_"+SafeSegment(templateId);

    private static string SafeSegment(string value)
    {
        var builder=new System.Text.StringBuilder(value.Length);
        foreach(char c in value)
            builder.Append(char.IsLetterOrDigit(c)||c is '.' or '_' or '-'?c:'_');
        return builder.ToString();
    }

    /// <summary>官方默认育种委托模板：全部引用现有官方物种与已注册数值性状，阈值对目标物种实际可达。</summary>
    internal static CommissionContentPack DefaultPack()
    {
        CommissionConditionConfig Trait(string effect,decimal? min=null,decimal? max=null)=>new()
        {
            EffectId=BaseOfficialContent.OwnerId+".effect."+effect,
            Min=min,
            Max=max
        };
        CommissionTextConfig Text(string en,string zh)=>new(){En=en,Zh=zh};
        CommissionTemplateConfig Template(string id,string type,string npc,string slug,string role,
            int minQuantity,int maxQuantity,int gold,int xp,int friendship,string[] seasons,
            CommissionConditionConfig[] conditions,string titleEn,string titleZh,string descriptionEn,
            string descriptionZh,string objectiveEn,string objectiveZh,int? deadlineDays=null)=>new()
        {
            Id=BaseOfficialContent.OwnerId+".commission."+id,
            Type=type,
            NpcId=npc,
            SpeciesId=BaseOfficialContent.SpeciesIdFor(slug),
            Role=role,
            QuantityMin=minQuantity,
            QuantityMax=maxQuantity,
            Conditions=conditions.ToList(),
            Seasons=seasons.ToList(),
            MinDaysPlayed=0,
            RequiredMail=new List<string>(),
            Duration="Week",
            DeadlineDays=deadlineDays,
            Weight=1,
            GoldReward=gold,
            ExperienceReward=xp,
            FriendshipReward=friendship,
            Title=Text(titleEn,titleZh),
            Description=Text(descriptionEn,descriptionZh),
            Objective=Text(objectiveEn,objectiveZh)
        };

        const string normalDescriptionEn="{npc} needs {quantity} {item} with the required genetic qualities: {conditions}. {deadline} {rewards}";
        const string normalDescriptionZh="{npc} 需要 {quantity} 个符合遗传要求的{item}：{conditions}。{deadline} {rewards}";
        const string specialDescriptionEn="{npc} placed a breeding commission for {quantity} {item} meeting these genetic requirements: {conditions}. {deadline} {rewards}";
        const string specialDescriptionZh="{npc} 发布了一项育种委托，需要 {quantity} 个符合以下遗传要求的{item}：{conditions}。{deadline} {rewards}";

        var normalObjectiveTextEn="Deliver {remaining}/{total} qualifying {item} to {npc}";
        var normalObjectiveTextZh="向{npc}交付符合要求的{item}（{remaining}/{total}）";
        var specialObjectiveTextEn="Deliver {remaining}/{total} qualifying {item} to {npc}";
        var specialObjectiveTextZh="向{npc}分批交付符合要求的{item}（{remaining}/{total}）";
        var templates=new List<CommissionTemplateConfig>
        {
            Template("normal.gus_sweet_parsnip","Normal","Gus","parsnip","harvest",2,4,300,60,40,new[]{"spring"},
                new[]{Trait("sweetness",0.5m,1m)},
                "{npc}: Sweet Parsnips","{npc}：香甜防风草",
                normalDescriptionEn,normalDescriptionZh,normalObjectiveTextEn,normalObjectiveTextZh,deadlineDays:6),
            Template("normal.pierre_yield_potato_seed","Normal","Pierre","potato","seed",3,5,350,70,35,new[]{"spring"},
                new[]{Trait("yield_bonus",0.05m,1m)},
                "{npc}: High-Yield Potato Seeds","{npc}：高产土豆种子",
                normalDescriptionEn,normalDescriptionZh,normalObjectiveTextEn,normalObjectiveTextZh,deadlineDays:2),
            Template("normal.harvey_nutrition_carrot","Normal","Harvey","carrot","harvest",2,4,350,75,45,new[]{"spring"},
                new[]{Trait("nutrition_multiplier",1.1m,1.5m)},
                "{npc}: Nutritious Carrots","{npc}：营养胡萝卜",
                normalDescriptionEn,normalDescriptionZh,normalObjectiveTextEn,normalObjectiveTextZh,deadlineDays:5),
            Template("normal.emily_aroma_tulip","Normal","Emily","tulip","harvest",3,5,300,65,40,new[]{"spring"},
                new[]{Trait("aroma",0.5m,1m)},
                "{npc}: Fragrant Tulips","{npc}：芬芳郁金香",
                normalDescriptionEn,normalDescriptionZh,normalObjectiveTextEn,normalObjectiveTextZh,deadlineDays:8),
            Template("normal.demetrius_growth_tomato","Normal","Demetrius","tomato","harvest",3,5,400,80,40,new[]{"summer"},
                new[]{Trait("growth_speed",1.05m,2m)},
                "{npc}: Fast-Growing Tomatoes","{npc}：速生番茄",
                normalDescriptionEn,normalDescriptionZh,normalObjectiveTextEn,normalObjectiveTextZh,deadlineDays:13),
            Template("normal.marnie_yield_blueberry","Normal","Marnie","blueberry","harvest",3,5,350,70,40,new[]{"summer"},
                new[]{Trait("yield_bonus",0.05m,1m)},
                "{npc}: Bountiful Blueberries","{npc}：丰产蓝莓",
                normalDescriptionEn,normalDescriptionZh,normalObjectiveTextEn,normalObjectiveTextZh,deadlineDays:15),
            Template("normal.pierre_market_pumpkin","Normal","Pierre","pumpkin","harvest",2,4,500,90,35,new[]{"fall"},
                new[]{Trait("market_value_multiplier",1.05m,1.5m)},
                "{npc}: Prime Pumpkins","{npc}：优质南瓜",
                normalDescriptionEn,normalDescriptionZh,normalObjectiveTextEn,normalObjectiveTextZh,deadlineDays:15),
            Template("normal.caroline_aroma_wheat_seed","Normal","Caroline","wheat","seed",3,6,300,70,40,new[]{"spring","summer","fall"},
                new[]{Trait("aroma",0.5m,1m)},
                "{npc}: Aromatic Wheat Seeds","{npc}：芳香小麦种子",
                normalDescriptionEn,normalDescriptionZh,normalObjectiveTextEn,normalObjectiveTextZh,deadlineDays:2),
            Template("special.gus_strawberry_sweet_acidity","SpecialOrder","Gus","strawberry","harvest",8,12,1500,300,150,new[]{"spring"},
                new[]{Trait("sweetness",0.7m,1m),Trait("acidity",0.5m,1m)},
                "{npc}: Sweet-and-Tart Strawberries","{npc}：酸甜草莓订单",
                specialDescriptionEn,specialDescriptionZh,specialObjectiveTextEn,specialObjectiveTextZh),
            Template("special.elliott_tomato_aroma_acidity","SpecialOrder","Elliott","tomato","harvest",10,15,1400,260,120,new[]{"summer"},
                new[]{Trait("aroma",0.5m,1m),Trait("acidity",0.5m,1m)},
                "{npc}: Fragrant Tangy Tomatoes","{npc}：浓香酸爽番茄订单",
                specialDescriptionEn,specialDescriptionZh,specialObjectiveTextEn,specialObjectiveTextZh),
            Template("special.evelyn_fairy_rose_healing_aroma","SpecialOrder","Evelyn","fairy_rose","harvest",6,10,1200,230,120,new[]{"fall"},
                new[]{Trait("healing_multiplier",1.1m,1.5m),Trait("aroma",0.5m,1m)},
                "{npc}: Soothing Fragrant Fairy Roses","{npc}：疗愈芬芳玫瑰订单",
                specialDescriptionEn,specialDescriptionZh,specialObjectiveTextEn,specialObjectiveTextZh),
            Template("special.demetrius_wheat_seed_growth_yield","SpecialOrder","Demetrius","wheat","seed",15,24,1600,280,140,new[]{"spring","summer","fall"},
                new[]{Trait("growth_speed",1.05m,2m),Trait("yield_bonus",0.05m,1m)},
                "{npc}: Vigorous Wheat Seeds","{npc}：茁壮小麦种子订单",
                specialDescriptionEn,specialDescriptionZh,specialObjectiveTextEn,specialObjectiveTextZh),
            Template("special.pierre_cauliflower_aroma_market","SpecialOrder","Pierre","cauliflower","harvest",6,10,1800,320,150,new[]{"spring"},
                new[]{Trait("aroma",0.5m,1m),Trait("market_value_multiplier",1.05m,1.5m)},
                "{npc}: Premium Aromatic Cauliflower","{npc}：优质芳香花椰菜订单",
                specialDescriptionEn,specialDescriptionZh,specialObjectiveTextEn,specialObjectiveTextZh),
            Template("special.robin_potato_seed_yield","SpecialOrder","Robin","potato","seed",12,20,1300,240,130,new[]{"spring"},
                new[]{Trait("yield_bonus",0.05m,1m)},
                "{npc}: Bountiful Potato Seed Order","{npc}：丰产土豆种子订单",
                specialDescriptionEn,specialDescriptionZh,specialObjectiveTextEn,specialObjectiveTextZh),
            Template("special.lewis_pumpkin_market_processing","SpecialOrder","Lewis","pumpkin","harvest",8,12,2000,350,160,new[]{"fall"},
                new[]{Trait("market_value_multiplier",1.05m,1.5m),Trait("processing_bonus",0.1m,0.5m)},
                "{npc}: Fair-Quality Processing Pumpkins","{npc}：展会级加工南瓜订单",
                specialDescriptionEn,specialDescriptionZh,specialObjectiveTextEn,specialObjectiveTextZh),
            Template("special.marnie_kale_nutrition_yield","SpecialOrder","Marnie","kale","harvest",10,16,1400,260,130,new[]{"spring"},
                new[]{Trait("nutrition_multiplier",1.1m,1.5m),Trait("yield_bonus",0.05m,1m)},
                "{npc}: Hearty Kale Order","{npc}：营养羽衣甘蓝订单",
                specialDescriptionEn,specialDescriptionZh,specialObjectiveTextEn,specialObjectiveTextZh),
            Template("special.caroline_grape_aroma_sweetness","SpecialOrder","Caroline","grape","harvest",12,18,1800,340,150,new[]{"fall"},
                new[]{Trait("aroma",0.5m,1m),Trait("sweetness",0.5m,1m)},
                "{npc}: Aromatic Sweet Grapes","{npc}：芳香甘甜葡萄订单",
                specialDescriptionEn,specialDescriptionZh,specialObjectiveTextEn,specialObjectiveTextZh)
        };
        return new CommissionContentPack
        {
            FormatVersion=CurrentFormatVersion,
            OwnerId=BaseOfficialContent.OwnerId,
            Version="1.0.0",
            Settings=new CommissionSettingsConfig{NormalQuestChancePercent=15,SpecialOrderChancePercent=20},
            Templates=templates
        };
    }

    /// <summary>解析内容包集合：结构非法条目跳过并记录诊断，合法条目继续保留。</summary>
    internal static CommissionRawDocument ParsePacks(IReadOnlyDictionary<string,CommissionContentPack>? packs)
    {
        var diagnostics=new List<string>();
        var drafts=new List<CommissionTemplate>();
        var settings=CommissionSettings.Default;
        bool settingsRead=false;
        var seenIds=new HashSet<string>(StringComparer.Ordinal);
        if(packs==null)
        {
            diagnostics.Add("Commission content asset is unavailable; no breeding commissions are enabled.");
            return new(drafts.AsReadOnly(),settings,diagnostics.AsReadOnly());
        }
        foreach(var pair in packs.OrderBy(item=>item.Key,StringComparer.Ordinal))
        {
            var ownerId=pair.Key;
            var pack=pair.Value;
            if(pack==null||string.IsNullOrWhiteSpace(ownerId)||ownerId.Length>128)
            {
                diagnostics.Add("Commission content pack has an invalid owner key and was skipped.");
                continue;
            }
            if(pack.FormatVersion!=CurrentFormatVersion)
            {
                diagnostics.Add($"Commission content pack '{ownerId}' uses unsupported format version {pack.FormatVersion} and was skipped.");
                continue;
            }
            if(!string.IsNullOrWhiteSpace(pack.OwnerId)&&!string.Equals(pack.OwnerId,ownerId,StringComparison.Ordinal))
            {
                diagnostics.Add($"Commission content pack '{ownerId}' declares mismatched OwnerId '{pack.OwnerId}' and was skipped.");
                continue;
            }
            if(!settingsRead&&pack.Settings!=null)
            {
                if(ValidChance(pack.Settings.NormalQuestChancePercent)&&ValidChance(pack.Settings.SpecialOrderChancePercent))
                {
                    settings=new(pack.Settings.NormalQuestChancePercent!.Value,pack.Settings.SpecialOrderChancePercent!.Value);
                    settingsRead=true;
                }
                else
                {
                    diagnostics.Add($"Commission content pack '{ownerId}' has invalid generation chance settings; default 15%/20% used.");
                }
            }
            var templates=pack.Templates??new();
            if(templates.Count>MaximumTemplatesPerPack)
                diagnostics.Add($"Commission content pack '{ownerId}' exceeds {MaximumTemplatesPerPack} templates; only the first {MaximumTemplatesPerPack} are considered.");
            int count=0;
            foreach(var config in templates)
            {
                if(count>=MaximumTemplatesPerPack||drafts.Count>=MaximumTemplatesTotal)break;
                count++;
                var draft=ParseTemplate(ownerId,config,diagnostics);
                if(draft==null)continue;
                if(!seenIds.Add(draft.Id))
                {
                    diagnostics.Add($"Commission template '{draft.Id}' from '{ownerId}' duplicates an earlier template ID and was skipped.");
                    continue;
                }
                drafts.Add(draft);
            }
        }
        return new(drafts.AsReadOnly(),settings,diagnostics.AsReadOnly());
    }

    private static bool ValidChance(double? value)=>value.HasValue&&double.IsFinite(value.Value)&&
        value.Value>=0&&value.Value<=100;

    private static CommissionTemplate? ParseTemplate(string ownerId,CommissionTemplateConfig? config,List<string> diagnostics)
    {
        string label=config?.Id??"<missing>";
        CommissionTemplate? Fail(string reason)
        {
            diagnostics.Add($"Commission template '{label}' from '{ownerId}' was skipped: {reason}");
            return null;
        }
        if(config==null)return null;
        string id=config.Id?.Trim()??string.Empty;
        if(string.IsNullOrWhiteSpace(id)||id.Length>200||!ValidId(id))
            return Fail("invalid template ID.");
        string typeText=config.Type?.Trim()??string.Empty;
        CommissionType type;
        if(string.Equals(typeText,"Normal",StringComparison.OrdinalIgnoreCase))type=CommissionType.Normal;
        else if(string.Equals(typeText,"SpecialOrder",StringComparison.OrdinalIgnoreCase))type=CommissionType.SpecialOrder;
        else return Fail("unknown commission type (expected Normal or SpecialOrder).");
        string npc=config.NpcId?.Trim()??string.Empty;
        if(string.IsNullOrWhiteSpace(npc)||npc.Length>128||npc.Any(char.IsControl))
            return Fail("invalid NPC ID.");
        string species=config.SpeciesId?.Trim()??string.Empty;
        if(string.IsNullOrWhiteSpace(species)||species.Length>256)
            return Fail("invalid species ID.");
        string role=(config.Role?.Trim()??string.Empty).ToLowerInvariant();
        if(role is not (MaterialRoles.Seed or MaterialRoles.Harvest))
            return Fail("material role must be 'seed' or 'harvest'.");
        int min=config.QuantityMin??1,max=config.QuantityMax??min;
        int maximum=type==CommissionType.Normal?MaximumQuantityNormal:MaximumQuantitySpecial;
        if(min<1||max<min||max>maximum)
            return Fail($"quantity range must satisfy 1 <= min <= max <= {maximum}.");
        var conditionConfigs=config.Conditions??new();
        if(conditionConfigs.Count<=0||conditionConfigs.Count>MaximumConditionsPerTemplate)
            return Fail($"at least one and at most {MaximumConditionsPerTemplate} genetic conditions are required.");
        var conditions=new List<CommissionConditionDefinition>();
        var conditionKeys=new HashSet<string>(StringComparer.Ordinal);
        foreach(var condition in conditionConfigs)
        {
            string effect=condition?.EffectId?.Trim()??string.Empty;
            if(string.IsNullOrWhiteSpace(effect)||effect.Length>200)
                return Fail("condition effect ID is missing or invalid.");
            if(!condition!.Min.HasValue&&!condition.Max.HasValue)
                return Fail($"condition '{effect}' must specify Min, Max or both.");
            if(condition.Min.HasValue&&condition.Max.HasValue&&condition.Min>condition.Max)
                return Fail($"condition '{effect}' has an invalid numeric interval.");
            if(!conditionKeys.Add(effect))
                return Fail($"condition effect '{effect}' is duplicated.");
            conditions.Add(new(effect,condition.Min,condition.Max));
        }
        var seasons=new List<string>();
        foreach(var raw in config.Seasons??new())
        {
            string season=(raw??string.Empty).Trim().ToLowerInvariant();
            if(!ValidSeasons.Contains(season,StringComparer.Ordinal))
                return Fail($"unknown season '{raw}'.");
            if(!seasons.Contains(season,StringComparer.Ordinal))seasons.Add(season);
        }
        int minDays=config.MinDaysPlayed??0;
        if(minDays<0||minDays>1_000_000)return Fail("MinDaysPlayed is out of range.");
        var requiredMail=new List<string>();
        foreach(var raw in config.RequiredMail??new())
        {
            string mail=(raw??string.Empty).Trim();
            if(string.IsNullOrWhiteSpace(mail)||mail.Length>128||mail.Any(char.IsControl))
                return Fail("RequiredMail contains an invalid mail ID.");
            if(!requiredMail.Contains(mail,StringComparer.Ordinal))requiredMail.Add(mail);
        }
        string duration=(config.Duration?.Trim()??"Week");
        if(type==CommissionType.SpecialOrder&&
            !string.Equals(duration,"Week",StringComparison.OrdinalIgnoreCase)&&
            !string.Equals(duration,"TwoWeeks",StringComparison.OrdinalIgnoreCase))
            return Fail("special order duration must be Week or TwoWeeks.");
        if(type==CommissionType.Normal)duration="Week";
        if(string.Equals(duration,"Week",StringComparison.OrdinalIgnoreCase))duration="Week";
        else if(string.Equals(duration,"TwoWeeks",StringComparison.OrdinalIgnoreCase))duration="TwoWeeks";
        int deadlineDays=0;
        if(type==CommissionType.Normal)
        {
            if(config.DeadlineDays.HasValue&&
                (config.DeadlineDays.Value<CommissionDeadlines.MinimumDays||
                 config.DeadlineDays.Value>CommissionDeadlines.MaximumDays))
                return Fail($"DeadlineDays must be between {CommissionDeadlines.MinimumDays} and {CommissionDeadlines.MaximumDays}.");
            deadlineDays=CommissionDeadlines.Resolve(role,config.DeadlineDays);
        }
        int weight=config.Weight??1;
        if(weight<1||weight>10_000)return Fail("Weight must be between 1 and 10000.");
        int gold=config.GoldReward??0,xp=config.ExperienceReward??0,friendship=config.FriendshipReward??0;
        if(gold<1||gold>1_000_000)return Fail("GoldReward must be between 1 and 1000000.");
        if(xp<1||xp>10_000)return Fail("ExperienceReward must be between 1 and 10000.");
        if(friendship<0||friendship>1000)return Fail("FriendshipReward must be between 0 and 1000.");
        CommissionTextConfig title=CloneText(config.Title),description=CloneText(config.Description),objective=CloneText(config.Objective);
        if(!title.Valid()||title.En!.Length>200||title.Zh!.Length>200)
            return Fail("Title must provide non-empty En and Zh text (at most 200 characters each).");
        if(!description.Valid())return Fail("Description must provide non-empty En and Zh text.");
        if(!objective.Valid())return Fail("Objective must provide non-empty En and Zh text.");
        return new CommissionTemplate
        {
            OwnerId=ownerId,
            Id=id,
            Type=type,
            NpcId=npc,
            SpeciesId=species,
            Role=role,
            QuantityMin=min,
            QuantityMax=max,
            Conditions=conditions.AsReadOnly(),
            Seasons=seasons.AsReadOnly(),
            MinDaysPlayed=minDays,
            RequiredMail=requiredMail.AsReadOnly(),
            Duration=duration,
            DeadlineDays=deadlineDays,
            Weight=weight,
            GoldReward=gold,
            ExperienceReward=xp,
            FriendshipReward=friendship,
            Title=title,
            Description=description,
            Objective=objective
        };
    }

    private static bool ValidId(string id)=>id.All(c=>char.IsLetterOrDigit(c)||c is '.' or '_' or '-');

    private static CommissionTextConfig CloneText(CommissionTextConfig? source)=>new()
    {
        En=source?.En?.Trim(),
        Zh=source?.Zh?.Trim()
    };
}

/// <summary>内容包解析原始结果：结构合法模板、设置与诊断。</summary>
internal sealed record CommissionRawDocument(
    IReadOnlyList<CommissionTemplate> Templates,
    CommissionSettings Settings,
    IReadOnlyList<string> Diagnostics);

/// <summary>育种委托内容提供器：加载最终资产、缓存原始解析与依赖冻结目录/进度范围/真实 NPC 数据的运行时验证结果。</summary>
internal sealed class CommissionContentProvider
{
    private readonly Func<Dictionary<string,CommissionContentPack>?> loadAsset;
    private readonly Func<GeneticsCatalog?> catalogProvider;
    private readonly Func<ProgressionConfig?> progressionProvider;
    private readonly Func<string,bool>? npcExists;
    private readonly Action<string>? warn;
    private readonly object sync=new();
    private CommissionRawDocument? raw;
    private long rawRevision;
    private CommissionCatalogSnapshot? runtime;
    private bool resolving;
    private string? lastDiagnosticSignature;

    internal CommissionContentProvider(Func<Dictionary<string,CommissionContentPack>?> loadAsset,
        Func<GeneticsCatalog?> catalogProvider,Func<ProgressionConfig?> progressionProvider,
        Func<string,bool>? npcExists,Action<string>? warn)
    {
        this.loadAsset=loadAsset??throw new ArgumentNullException(nameof(loadAsset));
        this.catalogProvider=catalogProvider??throw new ArgumentNullException(nameof(catalogProvider));
        this.progressionProvider=progressionProvider??throw new ArgumentNullException(nameof(progressionProvider));
        this.npcExists=npcExists;
        this.warn=warn;
    }

    internal long Revision{get{lock(sync)return rawRevision;}}

    internal void Invalidate()
    {
        lock(sync)
        {
            raw=null;
            runtime=null;
            rawRevision++;
            lastDiagnosticSignature=null;
        }
    }

    private CommissionRawDocument LoadRaw()
    {
        lock(sync)
        {
            if(raw!=null)return raw;
            if(resolving)
            {
                raw=new(Array.Empty<CommissionTemplate>(),CommissionSettings.Default,
                    new[]{"Commission content resolution re-entered recursively; no commissions enabled."});
                return raw;
            }
            resolving=true;
            try
            {
                Dictionary<string,CommissionContentPack>? asset=null;
                string? loadError=null;
                try{asset=loadAsset();}
                catch(Exception ex){loadError=ex.GetType().Name;}
                raw=BaseCommissionContent.ParsePacks(asset);
                if(loadError!=null)
                    raw=new(raw.Templates,raw.Settings,
                        raw.Diagnostics.Append($"Commission content asset load failed ({loadError}); official default settings are used if available.").ToArray());
                rawRevision++;
                return raw;
            }
            finally{resolving=false;}
        }
    }

    internal IReadOnlyList<CommissionTemplate> GetRawTemplates()=>LoadRaw().Templates;

    internal CommissionSettings GetSettings()=>LoadRaw().Settings;

    internal CommissionCatalogSnapshot GetRuntimeCatalog()
    {
        var rawDoc=LoadRaw();
        var catalog=catalogProvider();
        var progression=progressionProvider();
        if(catalog==null||!catalog.RulesFrozen||progression==null||!progression.Valid()||npcExists==null)
        {
            return new CommissionCatalogSnapshot(Array.Empty<CommissionTemplate>(),
                rawDoc.Diagnostics,rawDoc.Settings,$"unavailable:{rawRevision}");
        }
        string key=string.Join("|",rawRevision.ToString(CultureInfo.InvariantCulture),
            catalog.EffectiveRuleFingerprint??string.Empty,
            progression.Research.CommissionMinimum.ToString(CultureInfo.InvariantCulture),
            progression.Research.CommissionMaximum.ToString(CultureInfo.InvariantCulture));
        lock(sync)
        {
            if(runtime!=null&&string.Equals(runtime.Key,key,StringComparison.Ordinal))return runtime;
        }
        var diagnostics=new List<string>(rawDoc.Diagnostics);
        var valid=new List<CommissionTemplate>();
        foreach(var draft in rawDoc.Templates)
        {
            var compiled=CommissionCatalogValidator.Validate(draft,catalog,progression,npcExists!,diagnostics);
            if(compiled!=null)valid.Add(compiled);
        }
        var snapshot=new CommissionCatalogSnapshot(valid.AsReadOnly(),diagnostics.AsReadOnly(),rawDoc.Settings,key);
        lock(sync)runtime=snapshot;
        LogDiagnostics(snapshot);
        return snapshot;
    }

    private void LogDiagnostics(CommissionCatalogSnapshot snapshot)
    {
        if(warn==null)return;
        string signature=string.Join("\n",snapshot.Diagnostics);
        if(string.Equals(signature,lastDiagnosticSignature,StringComparison.Ordinal))return;
        lastDiagnosticSignature=signature;
        foreach(var diagnostic in snapshot.Diagnostics)
            warn("Base commission diagnostic: "+diagnostic);
    }
}

/// <summary>
/// 育种委托运行时内容验证：校验物种、物品映射、已注册效果、数值区间、遗传可达性、获取渠道、NPC 存在与经验合法范围。
/// 非法模板跳过并保留诊断，不影响其他合法模板。
/// </summary>
internal static class CommissionCatalogValidator
{
    internal static CommissionTemplate? Validate(CommissionTemplate draft,GeneticsCatalog catalog,
        ProgressionConfig progression,Func<string,bool> npcExists,List<string> diagnostics)
    {
        string label=$"'{draft.Id}' ({draft.OwnerId})";
        CommissionTemplate? Fail(string reason)
        {
            diagnostics.Add($"Commission template {label} was skipped: {reason}");
            return null;
        }
        if(!npcExists(draft.NpcId))
            return Fail($"unknown or unavailable NPC '{draft.NpcId}'.");
        var species=catalog.Species.FirstOrDefault(item=>item!=null&&
            string.Equals(item.Id,draft.SpeciesId,StringComparison.Ordinal));
        if(species==null)return Fail($"unknown species '{draft.SpeciesId}'.");
        var schema=catalog.Schemas.FirstOrDefault(item=>item!=null&&item.Identity==species.Schema);
        if(schema==null)return Fail($"species '{species.Id}' references an unknown schema.");
        string seedlingPrefix="(O)"+BaseOfficialContent.SeedlingItemPrefix;
        var bindings=catalog.Bindings.Where(binding=>binding!=null&&
            string.Equals(binding.AdapterId,"stardew",StringComparison.Ordinal)&&
            binding.CarrierDefinitionId==null&&
            string.Equals(binding.SpeciesId,species.Id,StringComparison.Ordinal)&&
            string.Equals(binding.Role,draft.Role,StringComparison.Ordinal)&&
            !string.IsNullOrWhiteSpace(binding.ObjectId)&&
            !(draft.Role==MaterialRoles.Seed&&binding.ObjectId.StartsWith(seedlingPrefix,StringComparison.Ordinal)))
            .Select(binding=>binding.ObjectId)
            .Distinct(StringComparer.Ordinal).ToArray();
        if(bindings.Length!=1)
            return Fail($"species '{species.Id}' has no unique legal {draft.Role} item mapping.");
        string itemId=bindings[0];
        if(draft.Role==MaterialRoles.Seed&&itemId.StartsWith("(O)"+BaseOfficialContent.SeedlingItemPrefix,StringComparison.Ordinal))
            return Fail("seed role must resolve to an ordinary seed item, not an experimental plant.");
        foreach(var condition in draft.Conditions)
        {
            var effect=catalog.Effects.FirstOrDefault(item=>item!=null&&
                string.Equals(item.Id,condition.EffectId,StringComparison.Ordinal));
            if(effect==null)return Fail($"condition effect '{condition.EffectId}' is not registered.");
            if(condition.Min.HasValue&&double.IsFinite(effect.Maximum??double.NaN)&&
                (double)condition.Min.Value>effect.Maximum!.Value)
                return Fail($"condition '{condition.EffectId}' minimum is outside the registered effect range.");
            if(condition.Max.HasValue&&double.IsFinite(effect.Minimum??double.NaN)&&
                (double)condition.Max.Value<effect.Minimum!.Value)
                return Fail($"condition '{condition.EffectId}' maximum is outside the registered effect range.");
        }
        if(draft.ExperienceReward<progression.Research.CommissionMinimum||
            draft.ExperienceReward>progression.Research.CommissionMaximum)
            return Fail($"ExperienceReward {draft.ExperienceReward} is outside the configured commission range "+
                $"{progression.Research.CommissionMinimum}..{progression.Research.CommissionMaximum}.");
        if(!CommissionReachability.TryValidate(draft,species,schema,catalog,out var reachError))
            return Fail(reachError);
        return draft with {ItemId=itemId};
    }
}

/// <summary>
/// 育种委托遗传可达性验证：在目标物种实际活跃位点与结构规范内，基于已注册数值性状/剂量规则
/// 枚举受条件影响位点的合法等位基因拷贝组合，验证单性状或组合条件存在可表达且可达的基因型。
/// </summary>
internal static class CommissionReachability
{
    private const int MaximumCombinations=100_000;

    internal static bool TryValidate(CommissionTemplate template,SpeciesDefinition species,GenomeSchema schema,
        GeneticsCatalog catalog,out string error)
    {
        error=string.Empty;
        var active=ActiveLoci(species,schema);
        if(active.Count==0)
        {
            error=$"species '{species.Id}' has no active genetic loci.";
            return false;
        }
        var effectRules=new List<(CommissionConditionDefinition Condition,EffectDefinition Effect,
            List<TraitRule> Traits,List<DosageTraitRule> Dosages)>();
        foreach(var condition in template.Conditions)
        {
            var effect=catalog.Effects.FirstOrDefault(item=>item!=null&&
                string.Equals(item.Id,condition.EffectId,StringComparison.Ordinal));
            if(effect==null)
            {
                error=$"condition effect '{condition.EffectId}' is not registered.";
                return false;
            }
            var traits=catalog.Traits.Where(rule=>rule!=null&&rule.Schema==species.Schema&&
                    rule.EffectId==condition.EffectId&&rule.NumericValue.HasValue&&
                    (rule.SpeciesId==null||string.Equals(rule.SpeciesId,species.Id,StringComparison.Ordinal))&&
                    rule.Conditions!=null&&rule.Conditions.Count>0&&
                    rule.Conditions.All(c=>active.ContainsKey(c.LocusId)&&
                        schema.Loci.Any(locus=>locus.Id==c.LocusId&&locus.Alleles.Any(a=>a.Id==c.AlleleId))))
                .ToList();
            var dosages=catalog.DosageTraits.Where(rule=>rule!=null&&rule.Schema==species.Schema&&
                    rule.EffectId==condition.EffectId&&active.ContainsKey(rule.LocusId)&&
                    (rule.SpeciesId==null||string.Equals(rule.SpeciesId,species.Id,StringComparison.Ordinal))&&
                    schema.Loci.Any(locus=>locus.Id==rule.LocusId&&
                        rule.AlleleValues.Keys.All(allele=>locus.Alleles.Any(a=>a.Id==allele))))
                .ToList();
            if(traits.Count==0&&dosages.Count==0)
            {
                error=$"species '{species.Id}' cannot express registered numeric effect '{condition.EffectId}'.";
                return false;
            }
            effectRules.Add((condition,effect,traits,dosages));
        }
        var involved=new HashSet<string>(StringComparer.Ordinal);
        foreach(var entry in effectRules)
        {
            foreach(var rule in entry.Traits)
                foreach(var condition in rule.Conditions)involved.Add(condition.LocusId);
            foreach(var rule in entry.Dosages)involved.Add(rule.LocusId);
        }
        var loci=new List<(LocusSpec Locus,int Copies,List<Dictionary<string,int>> States)>();
        foreach(var locusId in involved.OrderBy(id=>id,StringComparer.Ordinal))
        {
            var locus=schema.Loci.FirstOrDefault(item=>item!=null&&
                string.Equals(item.Id,locusId,StringComparison.Ordinal));
            if(locus==null||locus.Alleles.Count==0)
            {
                error=$"species '{species.Id}' is missing locus definition '{locusId}'.";
                return false;
            }
            int copies=active[locusId];
            if(copies<1||copies>16)
            {
                error=$"species '{species.Id}' has invalid copy count for locus '{locusId}'.";
                return false;
            }
            var states=BuildStates(locus.Alleles.Select(a=>a.Id).ToArray(),copies,4096);
            if(states.Count==0)
            {
                error=$"species '{species.Id}' has no legal allele states for locus '{locusId}'.";
                return false;
            }
            loci.Add((locus,copies,states));
        }
        long total=1;
        foreach(var entry in loci)
        {
            total*=entry.States.Count;
            if(total>MaximumCombinations)
            {
                // 组合过大时逐条件独立验证，保持有界且不阻断合法模板。
                foreach(var effectEntry in effectRules)
                {
                    if(!AnyStateSatisfies(effectEntry,effectRules,loci))
                    {
                        error=$"condition '{effectEntry.Condition.EffectId}' is not genetically reachable for species '{species.Id}'.";
                        return false;
                    }
                }
                return true;
            }
        }
        var current=new Dictionary<string,int>(StringComparer.Ordinal);
        return Enumerate(0)||Fail(out error);

        bool Enumerate(int index)
        {
            if(index>=loci.Count)
                return effectRules.All(entry=>EvaluateCondition(entry,effectRules,current));
            var locus=loci[index].Locus;
            foreach(var state in loci[index].States)
            {
                foreach(var pair in state)current[locus.Id+"|"+pair.Key]=pair.Value;
                if(Enumerate(index+1))return true;
            }
            return false;
        }

        bool Fail(out string message)
        {
            message=$"the combined genetic conditions are not reachable for species '{species.Id}'.";
            return false;
        }
    }

    private static bool AnyStateSatisfies((CommissionConditionDefinition Condition,EffectDefinition Effect,
        List<TraitRule> Traits,List<DosageTraitRule> Dosages) target,
        List<(CommissionConditionDefinition Condition,EffectDefinition Effect,List<TraitRule> Traits,
            List<DosageTraitRule> Dosages)> all,
        List<(LocusSpec Locus,int Copies,List<Dictionary<string,int>> States)> loci)
    {
        var relevant=loci.ToArray();
        var current=new Dictionary<string,int>(StringComparer.Ordinal);
        bool Enumerate(int index)
        {
            if(index>=relevant.Length)
                return EvaluateCondition(target,all,current);
            var locus=relevant[index].Locus;
            foreach(var state in relevant[index].States)
            {
                foreach(var pair in state)current[locus.Id+"|"+pair.Key]=pair.Value;
                if(Enumerate(index+1))return true;
            }
            return false;
        }
        return Enumerate(0);
    }

    private static bool EvaluateCondition((CommissionConditionDefinition Condition,EffectDefinition Effect,
        List<TraitRule> Traits,List<DosageTraitRule> Dosages) target,
        List<(CommissionConditionDefinition Condition,EffectDefinition Effect,List<TraitRule> Traits,
            List<DosageTraitRule> Dosages)> all,
        Dictionary<string,int> counts)
    {
        var contributions=new List<(int Priority,string RuleId,double Value)>();
        foreach(var rule in target.Traits)
        {
            if(rule.Conditions.All(condition=>Matches(counts,condition)))
                contributions.Add((rule.Priority,rule.Id,rule.NumericValue!.Value));
        }
        foreach(var rule in target.Dosages)
        {
            if(TryEvaluateDosage(rule,counts,out double value))
                contributions.Add((rule.Priority,rule.Id,value));
        }
        if(contributions.Count==0)return false;
        var ordered=contributions.OrderByDescending(item=>item.Priority)
            .ThenBy(item=>item.RuleId,StringComparer.Ordinal).ToArray();
        double result=target.Effect.Aggregation switch
        {
            EffectAggregation.Sum=>ordered.Sum(item=>item.Value),
            EffectAggregation.Product=>ordered.Aggregate(1d,(value,item)=>value*item.Value),
            EffectAggregation.Minimum=>ordered.Min(item=>item.Value),
            EffectAggregation.Maximum=>ordered.Max(item=>item.Value),
            _=>ordered[0].Value
        };
        if(!double.IsFinite(result))return false;
        if(target.Effect.Minimum.HasValue)result=Math.Max(result,target.Effect.Minimum.Value);
        if(target.Effect.Maximum.HasValue)result=Math.Min(result,target.Effect.Maximum.Value);
        decimal valueDecimal;
        try{valueDecimal=(decimal)result;}
        catch(OverflowException){return false;}
        const decimal epsilon=0.0000001m;
        if(target.Condition.Min.HasValue&&valueDecimal+epsilon<target.Condition.Min.Value)return false;
        if(target.Condition.Max.HasValue&&valueDecimal-epsilon>target.Condition.Max.Value)return false;
        return true;
    }

    private static bool Matches(Dictionary<string,int> counts,AlleleCondition condition)
    {
        counts.TryGetValue(condition.LocusId+"|"+condition.AlleleId,out int count);
        return count>=condition.Minimum&&(!condition.Maximum.HasValue||count<=condition.Maximum.Value);
    }

    private static bool TryEvaluateDosage(DosageTraitRule rule,Dictionary<string,int> counts,out double value)
    {
        value=rule.Baseline;
        int total=0;
        var copies=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(var pair in counts)
        {
            int separator=pair.Key.IndexOf('|');
            if(separator<=0)continue;
            if(!string.Equals(pair.Key[..separator],rule.LocusId,StringComparison.Ordinal))continue;
            string allele=pair.Key[(separator+1)..];
            copies[allele]=pair.Value;
            total+=pair.Value;
        }
        if(total<=0)return false;
        if(rule.Mode==AlleleExpressionMode.Dominance)
        {
            // 可达性验证只需要位点存在表达；使用等位基因值的均值近似显性表达范围。
            var present=copies.Where(pair=>pair.Value>0).Select(pair=>rule.AlleleValues.GetValueOrDefault(pair.Key,0d)).ToArray();
            if(present.Length==0)return false;
            value+=present.Average();
        }
        else
        {
            foreach(var pair in copies)
                value+=((double)pair.Value/total)*rule.AlleleValues.GetValueOrDefault(pair.Key,0d);
        }
        if(!double.IsFinite(value))return false;
        if(rule.Minimum.HasValue)value=Math.Max(value,rule.Minimum.Value);
        if(rule.Maximum.HasValue)value=Math.Min(value,rule.Maximum.Value);
        return true;
    }

    private static Dictionary<string,int> ActiveLoci(SpeciesDefinition species,GenomeSchema schema)
    {
        var result=new Dictionary<string,int>(StringComparer.Ordinal);
        void Add(string? locus,int copies)
        {
            if(string.IsNullOrWhiteSpace(locus)||copies<=0)return;
            if(!schema.Loci.Any(item=>item!=null&&string.Equals(item.Id,locus,StringComparison.Ordinal)))return;
            if(!result.TryGetValue(locus!,out int existing)||copies>existing)result[locus!]=copies;
        }
        foreach(var pair in species.InitialGenes??new Dictionary<string,IReadOnlyList<string>>())
            Add(pair.Key,pair.Value?.Count??0);
        foreach(var entry in species.InitialPopulation??Array.Empty<InitialPopulationEntry>())
            foreach(var pair in entry.Genes??new Dictionary<string,IReadOnlyList<string>>())
                Add(pair.Key,pair.Value?.Count??0);
        foreach(var population in species.FounderPopulations??Array.Empty<FounderPopulationDefinition>())
        {
            foreach(var entry in population.WeightedGenotypes??Array.Empty<InitialPopulationEntry>())
                foreach(var pair in entry.Genes??new Dictionary<string,IReadOnlyList<string>>())
                    Add(pair.Key,pair.Value?.Count??0);
            foreach(var pair in population.AlleleDistribution??new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>())
                Add(pair.Key,species.InitialPloidy);
        }
        return result;
    }

    private static List<Dictionary<string,int>> BuildStates(string[] alleles,int copies,int limit)
    {
        var result=new List<Dictionary<string,int>>();
        var current=new int[alleles.Length];
        void Recurse(int index,int remaining)
        {
            if(result.Count>=limit)return;
            if(index==alleles.Length-1)
            {
                current[index]=remaining;
                var state=new Dictionary<string,int>(StringComparer.Ordinal);
                for(int i=0;i<alleles.Length;i++)
                    if(current[i]>0)state[alleles[i]]=current[i];
                result.Add(state);
                return;
            }
            for(int count=remaining;count>=0;count--)
            {
                current[index]=count;
                Recurse(index+1,remaining-count);
                if(result.Count>=limit)return;
            }
        }
        Recurse(0,copies);
        return result;
    }
}
