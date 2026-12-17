using System.Globalization;

namespace StardewGenetics.Base;

/// <summary>遗传资源浏览器使用的本地化文本解析；缺失翻译时回退到稳定键或资源标识。</summary>
internal sealed class GeneticsBrowserText
{
    private readonly Func<string,string?>? translate;

    /// <summary>使用可选的翻译查询委托创建文本解析器。</summary>
    internal GeneticsBrowserText(Func<string,string?>? translate=null)=>this.translate=translate;

    /// <summary>取得指定键的翻译；缺失时返回键本身。</summary>
    internal string Text(string key)
    {
        var value=Resolve(key);
        return value??key;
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
        return Resolve("species."+speciesId)??speciesId;
    }

    private string? Resolve(string key)
    {
        if(translate==null||string.IsNullOrWhiteSpace(key))return null;
        try
        {
            var value=translate(key);
            return string.IsNullOrWhiteSpace(value)||string.Equals(value,key,StringComparison.Ordinal)
                ?null
                :value;
        }
        catch(Exception)
        {
            return null;
        }
    }
}
