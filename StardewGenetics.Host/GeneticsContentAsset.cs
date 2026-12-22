namespace StardewGenetics.Host;

/// <summary>正式遗传内容最终资产契约。</summary>
public static class GeneticsContentAsset
{
    /// <summary>
    /// SMAPI 内容管线中承载最终遗传内容的资产名称。
    /// 资产类型为按所有者 ID 索引的 <c>Dictionary&lt;string, StardewGenetics.Core.Content.GeneticContentPack&gt;</c>。
    /// </summary>
    public const string Name="StardewGenetics.Host/GeneticsContent";

    /// <summary>可选的按所有者 ID 指定默认常规作物模板物种的最终资产（Dictionary&lt;string,string&gt;）。</summary>
    public const string DefaultCropTemplatesName="StardewGenetics.Host/DefaultCropTemplates";
}
