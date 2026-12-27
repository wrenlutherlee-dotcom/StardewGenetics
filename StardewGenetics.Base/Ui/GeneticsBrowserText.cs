using System.Globalization;

namespace StardewGenetics.Base;

/// <summary>遗传资源浏览器使用的本地化文本解析；缺失翻译时回退到稳定键或资源标识。</summary>
internal sealed class GeneticsBrowserText
{
    private readonly Func<string,string?>? translate;
    private static Func<string,string?>? speciesDisplayNameFallback;

    /// <summary>使用可选的翻译查询委托创建文本解析器。</summary>
    internal GeneticsBrowserText(Func<string,string?>? translate=null)=>this.translate=translate;

    /// <summary>配置缺翻译物种的显示名后备；由 Base 在取得冻结目录后接入当前游戏物品本地化名。</summary>
    internal static void ConfigureSpeciesDisplayNameFallback(Func<string,string?>? resolver)=>
        speciesDisplayNameFallback=resolver;

    /// <summary>取得指定键的翻译；缺失时返回键本身。</summary>
    internal string Text(string key)
    {
        var value=Resolve(key);
        return value??key;
    }

    /// <summary>取得指定键的翻译；缺失或空白时返回调用方提供的回退文本。</summary>
    internal string SafeText(string key,string fallback)
    {
        var value=Resolve(key);
        return string.IsNullOrWhiteSpace(value)?fallback:value;
    }

    /// <summary>取得并格式化指定键的翻译模板；缺失时返回键本身，格式错误时返回原始模板。</summary>
    internal string Format(string key,params object?[] args)
    {
        var template=Resolve(key);
        if(template==null)return key;
        try
        {
            return string.Format(CultureInfo.InvariantCulture,template,args);
        }
        catch(FormatException)
        {
            return template;
        }
    }

    /// <summary>取得物种显示名称；缺少本地化名称时回退到正式物种标识。</summary>
    internal string SpeciesName(string speciesId)
    {
        if(string.IsNullOrWhiteSpace(speciesId))return speciesId;
        return Resolve("species."+speciesId)??GameSpeciesName(speciesId)??speciesId;
    }

    /// <summary>取得正式玩家界面使用的物种显示名称；缺少翻译时回退到通用物种文案，不暴露内部标识。</summary>
    internal string DisplaySpeciesName(string speciesId)
    {
        if(!string.IsNullOrWhiteSpace(speciesId))
        {
            var value=Resolve("species."+speciesId);
            if(!string.IsNullOrWhiteSpace(value))return value;
            var gameName=GameSpeciesName(speciesId);
            if(!string.IsNullOrWhiteSpace(gameName))return gameName;
        }
        return Resolve("species.unknown")??"Unknown species";
    }

    private static string? GameSpeciesName(string speciesId)
    {
        var resolver=speciesDisplayNameFallback;
        if(resolver==null)return null;
        try
        {
            var value=resolver(speciesId);
            return string.IsNullOrWhiteSpace(value)?null:value.Trim();
        }
        catch(Exception){return null;}
    }

    internal static string ShortId(string? id)
    {
        if(string.IsNullOrWhiteSpace(id))return string.Empty;
        int index=id.LastIndexOf('.');
        return index>=0&&index+1<id.Length?id[(index+1)..]:id;
    }

    /// <summary>取得性状/效果本地化名称；缺少翻译时回退到简短标识文本。</summary>
    internal string EffectName(string effectId)
    {
        var shortId=ShortId(effectId);
        if(string.IsNullOrWhiteSpace(shortId))return string.Empty;
        return Resolve("trait.effect."+shortId)??shortId.Replace('_',' ');
    }

    /// <summary>取得性状/效果本地化说明。</summary>
    internal string EffectDescription(string effectId)
    {
        var shortId=ShortId(effectId);
        if(string.IsNullOrWhiteSpace(shortId))return string.Empty;
        return Resolve("trait.effect."+shortId+".desc")??string.Empty;
    }

    /// <summary>取得性状/效果所属大类的稳定分类键。</summary>
    internal static string EffectCategory(string? effectId)=>ShortId(effectId) switch
    {
        "growth_speed" or "regrowth_speed" or "continuous_harvest"=>"growth",
        "yield_bonus" or "market_value_multiplier"=>"production",
        "recombination_tendency"=>"reproduction",
        "cold_resistance" or "heat_resistance" or "drought_resistance" or "bird_resistance"=>"resistance",
        "sweetness" or "acidity" or "aroma" or "spiciness"=>"sensory",
        "nutrition_multiplier" or "healing_multiplier"=>"nutrition",
        "flower_color" or "fruit_gloss"=>"appearance",
        "processing_bonus"=>"processing",
        "genetic_stability"=>"genetics",
        _=>"other"
    };

    /// <summary>取得性状/效果所属大类的本地化名称。</summary>
    internal string EffectCategoryName(string effectId)
    {
        var key=EffectCategory(effectId);
        return Resolve("trait.category."+key)??key;
    }

    /// <summary>取得位点本地化名称；缺少翻译时回退到位点标识。</summary>
    internal string LocusName(string locusId)
    {
        if(string.IsNullOrWhiteSpace(locusId))return string.Empty;
        return Resolve("locus."+locusId)??locusId;
    }

    /// <summary>取得科研难度本地化名称。</summary>
    internal string DifficultyName(ResearchDifficulty difficulty)
    {
        var key=difficulty switch
        {
            ResearchDifficulty.Casual=>"difficulty.casual",
            ResearchDifficulty.Normal=>"difficulty.normal",
            ResearchDifficulty.Hard=>"difficulty.hard",
            ResearchDifficulty.Hardcore=>"difficulty.hardcore",
            _=>"difficulty.normal"
        };
        return Resolve(key)??key;
    }

    /// <summary>取得科研难度本地化说明。</summary>
    internal string DifficultyDescription(ResearchDifficulty difficulty)
    {
        var key=difficulty switch
        {
            ResearchDifficulty.Casual=>"difficulty.casual.desc",
            ResearchDifficulty.Normal=>"difficulty.normal.desc",
            ResearchDifficulty.Hard=>"difficulty.hard.desc",
            ResearchDifficulty.Hardcore=>"difficulty.hardcore.desc",
            _=>"difficulty.normal.desc"
        };
        return Resolve(key)??string.Empty;
    }

    /// <summary>取得材料角色本地化名称。</summary>
    internal string RoleName(string? role)
    {
        if(string.IsNullOrWhiteSpace(role))return string.Empty;
        return Resolve("role."+role)??role;
    }

    /// <summary>取得离散颜色值的本地化名称；缺少翻译时回退到通用颜色说明。</summary>
    internal string ColorName(string? value)
    {
        if(string.IsNullOrWhiteSpace(value))return string.Empty;
        var normalized=value.Trim().ToUpperInvariant();
        return Resolve("color."+normalized)??Resolve("color.unknown")??normalized;
    }

    /// <summary>取得倍性的通用展示文本。</summary>
    internal string PloidyText(int ploidy)=>Format("ploidy.value",ploidy);

    /// <summary>取得知识等级本地化标签。</summary>
    internal string KnowledgeLevelName(KnowledgeLevel level)
    {
        var key=level switch
        {
            KnowledgeLevel.Encountered=>"codex.status.encountered",
            KnowledgeLevel.Observed=>"codex.status.observed",
            KnowledgeLevel.Mastered=>"codex.status.mastered",
            _=>"codex.state.unknown"
        };
        return Resolve(key)??key;
    }

    private string? Resolve(string key)
    {
        if(translate==null||string.IsNullOrWhiteSpace(key))return null;
        try
        {
            var value=translate(key);
            return string.IsNullOrWhiteSpace(value)||string.Equals(value,key,StringComparison.Ordinal)||
                value.StartsWith("(no translation:",StringComparison.Ordinal)
                ?null
                :value;
        }
        catch(Exception)
        {
            return null;
        }
    }
}
