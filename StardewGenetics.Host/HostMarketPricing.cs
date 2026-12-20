using System.Runtime.CompilerServices;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>
/// B9.4 唯一权威遗传售价计算入口：只对具有有效遗传身份的种子与收获产物读取当前表型市场价值倍率，
/// 将原版最终售价按原版正数截断规则换算；异常、缺失或不适用数据安全回退原版价格。
/// </summary>
internal static class HostMarketPricing
{
    /// <summary>相同性校验：比较影响表型表达的稳定遗传内容；仅改变序/血统/注释不使倍率缓存失效。</summary>
    internal static bool SameGeneticRecord(GeneticRecord? left,GeneticRecord? right)
    {
        if(ReferenceEquals(left,right))return true;
        if(left==null||right==null||left.DataVersion!=right.DataVersion)return false;
        var a=left.Material;var b=right.Material;
        if(a==null||b==null||a.Identity!=b.Identity||a.Kind!=b.Kind||a.Ploidy!=b.Ploidy)return false;
        if(a.Chromosomes==null||b.Chromosomes==null||a.Genes==null||b.Genes==null||
            a.CopyIndices==null||b.CopyIndices==null)return false;
        if(a.Chromosomes.Count!=b.Chromosomes.Count||a.Genes.Count!=b.Genes.Count||
            a.CopyIndices.Count!=b.CopyIndices.Count)return false;
        foreach(var pair in a.Chromosomes)
            if(!b.Chromosomes.TryGetValue(pair.Key,out int copies)||copies!=pair.Value)return false;
        foreach(var pair in a.Genes)
            if(pair.Value==null||!b.Genes.TryGetValue(pair.Key,out var alleles)||alleles==null||
                !pair.Value.SequenceEqual(alleles))return false;
        foreach(var pair in a.CopyIndices)
            if(pair.Value==null||!b.CopyIndices.TryGetValue(pair.Key,out var positions)||positions==null||
                !pair.Value.SequenceEqual(positions))return false;
        return true;
    }

    /// <summary>夜间出货临时载荷合并判定：两侧均无遗传终价（原版同价）或两者终价相同才允许合并。</summary>
    internal static bool CanShareShippingPrice(int? leftFinalPrice,int? rightFinalPrice)=>
        leftFinalPrice==rightFinalPrice;
    internal static double? SelectMultiplier(IReadOnlyList<PhenotypeEffect>? effects,
        IReadOnlySet<string>? effectIds)
    {
        if(effects==null||effectIds==null||effectIds.Count==0)return null;
        PhenotypeEffect? match=null;
        foreach(var effect in effects)
        {
            if(effect==null||!effectIds.Contains(effect.EffectId))continue;
            if(match!=null)return null;
            match=effect;
        }
        if(match==null||match.Blocked||match.NumericValue is not double value||
            !double.IsFinite(value)||value<=0)return null;
        return value;
    }

    internal static TrackedMaterial? ResolveEligibleMaterial(string? rawBinding,string? itemId,int quantity,
        string? saveId,SpeciesBindings? bindings,Func<string,TrackedMaterial?>? find,out string? materialId)=>
        ResolveEligibleMaterial(rawBinding,itemId,quantity,saveId,bindings,find,out materialId,out _);

    internal static TrackedMaterial? ResolveEligibleMaterial(string? rawBinding,string? itemId,int quantity,
        string? saveId,SpeciesBindings? bindings,Func<string,TrackedMaterial?>? find,out string? materialId,
        out string? role)
    {
        materialId=null;
        role=null;
        if(string.IsNullOrWhiteSpace(rawBinding)||string.IsNullOrWhiteSpace(itemId)||quantity<=0||
            string.IsNullOrWhiteSpace(saveId)||bindings==null||find==null)return null;
        var lookup=HostMaterialEntityLookupLogic.ResolveItem(rawBinding,itemId,quantity,saveId,bindings,find);
        if(lookup.Status!=HostMaterialLookupStatus.Available||lookup.Material?.Record==null||
            string.IsNullOrWhiteSpace(lookup.MaterialId)||
            lookup.Role!=MaterialRoles.Seed&&lookup.Role!=MaterialRoles.Harvest)return null;
        materialId=lookup.MaterialId;
        role=lookup.Role;
        return lookup.Material;
    }

    /// <summary>执行玩法策略提供的种子繁育价值回调；回调异常或返回非法数值时安全回退。</summary>
    internal static double? EvaluateSeedResolver(Func<HostSeedValueRequest,double?>? resolver,
        HostSeedValueRequest? request,out bool invoked)
    {
        invoked=false;
        if(resolver==null||request==null)return null;
        invoked=true;
        try
        {
            double? value=resolver(request);
            return value is double numeric&&double.IsFinite(numeric)&&numeric>0?numeric:null;
        }
        catch(Exception)
        {
            return null;
        }
    }

    internal static double? ResolveMultiplier(string? rawBinding,string? itemId,int quantity,string? saveId,
        SpeciesBindings? bindings,Func<string,TrackedMaterial?>? find,PhenotypeService? phenotypes,
        IReadOnlySet<string>? effectIds)
    {
        if(phenotypes==null||effectIds==null||effectIds.Count==0)return null;
        var material=ResolveEligibleMaterial(rawBinding,itemId,quantity,saveId,bindings,find,out _);
        if(material?.Record==null)return null;
        IReadOnlyList<PhenotypeEffect> effects;
        try{effects=phenotypes.Evaluate(material.Record);}
        catch(Exception){return null;}
        return SelectMultiplier(effects,effectIds);
    }

    /// <summary>
    /// 原版最终整数售价 × 有效遗传倍率；使用 decimal 避免中间溢出，按原版正数整数截断（向零舍入）转换，
    /// 正价格结果最低 1；零/负原价、非有限/非正倍率、转换溢出或超过可表示整数时安全回退原价。
    /// </summary>
    internal static bool TryApplyMultiplier(int vanillaPrice,double multiplier,out int finalPrice)
    {
        finalPrice=vanillaPrice;
        if(vanillaPrice<=0||!double.IsFinite(multiplier)||multiplier<=0)return false;
        decimal converted;
        try{converted=(decimal)multiplier;}
        catch(OverflowException){return false;}
        if(converted<=0m)return false;
        decimal raw;
        try{raw=(decimal)vanillaPrice*converted;}
        catch(OverflowException){return false;}
        if(raw<=0m||raw>int.MaxValue)return false;
        decimal truncated=decimal.Truncate(raw);
        if(truncated<1m)truncated=1m;
        if(truncated>(decimal)int.MaxValue)return false;
        finalPrice=(int)truncated;
        return true;
    }

    /// <summary>与原版商店出售计算一致的单价截断公式，供 Host 商店结算分支复用。</summary>
    internal static int CalculateShopUnitPrice(int finalSellToStorePrice,float sellPercentage)
        =>(int)((float)finalSellToStorePrice*sellPercentage);

    internal static int FinalizePrice(int vanillaPrice,double? multiplier)
    {
        if(multiplier is not double value)return vanillaPrice;
        if(!TryApplyMultiplier(vanillaPrice,value,out int adjusted))return vanillaPrice;
        // 正溢价在低价种子/产物上不能因整数截断被完全抹去：已有正溢价至少体现为 +1；
        // 其余情况保持原版向零截断契约，商店显示/支付/回购/出货仍共用本终价。
        if(adjusted==vanillaPrice&&value>1.0&&vanillaPrice>0&&vanillaPrice<int.MaxValue)
            return vanillaPrice+1;
        return adjusted;
    }
}

/// <summary>
/// 遗传倍率缓存：按物品实例缓存绑定解析结果，按材料 ID 缓存表型结果并在 Core 提交后按遗传内容复核复用。
/// 存档切换、规则/策略变化或物品绑定/数量/ID 变化会失效；容量满时保留既有缓存而不整体清空；不持久化且不写入物品。
/// </summary>
internal sealed class HostMarketPriceCache
{
    private sealed class ItemEntry
    {
        internal string Raw="";
        internal string ItemId="";
        internal int Quantity;
        internal long Revision=-1;
        internal long Epoch=-1;
        internal bool HasValue;
        internal double? Multiplier;
    }

    private sealed class MaterialEntry
    {
        internal GeneticRecord Record=null!;
        internal double? EffectMultiplier;
        internal double? SeedMultiplier;
    }

    private readonly int maximumMaterialEntries;
    private ConditionalWeakTable<object,ItemEntry> items=new();
    private readonly Dictionary<string,MaterialEntry> byMaterial=new(StringComparer.Ordinal);
    private long epoch;
    private bool hasContext;
    private string? saveId;
    private string? rules;
    private IReadOnlySet<string>? effectIds;
    private SpeciesBindings? bindings;
    private PhenotypeService? phenotypes;
    private Func<HostSeedValueRequest,double?>? seedResolver;
    private long seedPolicyRevision;

    internal HostMarketPriceCache(int maximumMaterialEntries=4096)
    {
        if(maximumMaterialEntries<=0)throw new ArgumentOutOfRangeException(nameof(maximumMaterialEntries));
        this.maximumMaterialEntries=maximumMaterialEntries;
    }

    internal int BindingResolutionCount {get;private set;}
    internal int PhenotypeEvaluationCount {get;private set;}
    internal int SeedPolicyEvaluationCount {get;private set;}
    internal int ContextResetCount {get;private set;}
    internal int EntryRevalidationCount {get;private set;}
    internal int CachedMaterialCount=>byMaterial.Count;

    internal void Reset()
    {
        epoch++;
        if(hasContext)ContextResetCount++;
        hasContext=false;
        saveId=null;
        rules=null;
        effectIds=null;
        bindings=null;
        phenotypes=null;
        seedResolver=null;
        seedPolicyRevision=0;
        byMaterial.Clear();
        items=new ConditionalWeakTable<object,ItemEntry>();
    }

    internal double? Resolve(object itemKey,string? rawBinding,string? itemId,int quantity,string? saveId,
        long revision,string? rules,SpeciesBindings? bindings,PhenotypeService? phenotypes,
        IReadOnlySet<string>? effectIds,Func<string,TrackedMaterial?>? find,
        Func<HostSeedValueRequest,double?>? seedResolver=null,long seedPolicyRevision=0)
    {
        if(itemKey==null||string.IsNullOrWhiteSpace(saveId)||bindings==null||phenotypes==null||
            effectIds==null||(effectIds.Count==0&&seedResolver==null)||find==null)return null;
        if(!hasContext||!string.Equals(saveId,this.saveId,StringComparison.Ordinal)||
            !string.Equals(rules,this.rules,StringComparison.Ordinal)||
            !ReferenceEquals(effectIds,this.effectIds)||!ReferenceEquals(bindings,this.bindings)||
            !ReferenceEquals(phenotypes,this.phenotypes)||
            !ReferenceEquals(seedResolver,this.seedResolver)||seedPolicyRevision!=this.seedPolicyRevision)
        {
            if(hasContext)ContextResetCount++;
            hasContext=true;
            epoch++;
            this.saveId=saveId;
            this.rules=rules;
            this.effectIds=effectIds;
            this.bindings=bindings;
            this.phenotypes=phenotypes;
            this.seedResolver=seedResolver;
            this.seedPolicyRevision=seedPolicyRevision;
            byMaterial.Clear();
        }
        var entry=items.GetValue(itemKey,_=>new ItemEntry());
        bool sameKey=entry.Epoch==epoch&&
            string.Equals(entry.Raw,rawBinding??string.Empty,StringComparison.Ordinal)&&
            string.Equals(entry.ItemId,itemId??string.Empty,StringComparison.Ordinal)&&
            entry.Quantity==quantity;
        if(sameKey&&entry.HasValue&&entry.Revision==revision)return entry.Multiplier;
        BindingResolutionCount++;
        if(sameKey&&entry.HasValue)EntryRevalidationCount++;
        double? multiplier=null;
        string? materialId=null;
        if(rawBinding!=null&&itemId!=null)
        {
            var material=HostMarketPricing.ResolveEligibleMaterial(rawBinding,itemId,quantity,saveId,
                bindings,find,out materialId,out string? role);
            if(material?.Record!=null&&!string.IsNullOrWhiteSpace(materialId))
            {
                if(byMaterial.TryGetValue(materialId,out var cached)&&
                    HostMarketPricing.SameGeneticRecord(cached.Record,material.Record))
                {
                    multiplier=role==MaterialRoles.Seed?cached.SeedMultiplier:cached.EffectMultiplier;
                }
                else
                {
                    PhenotypeEvaluationCount++;
                    IReadOnlyList<PhenotypeEffect>? effects=null;
                    try{effects=phenotypes.Evaluate(material.Record);}
                    catch(Exception){effects=null;}
                    double? effectMultiplier=effects==null
                        ?null
                        :HostMarketPricing.SelectMultiplier(effects,effectIds);
                    double? seedMultiplier=effectMultiplier;
                    if(effects!=null&&seedResolver!=null)
                    {
                        var request=new HostSeedValueRequest(
                            material.Record.Material.Identity.SpeciesId,materialId,itemId,effects);
                        double? resolved=HostMarketPricing.EvaluateSeedResolver(seedResolver,request,out bool invoked);
                        if(invoked)SeedPolicyEvaluationCount++;
                        if(resolved.HasValue)seedMultiplier=resolved;
                    }
                    multiplier=role==MaterialRoles.Seed?seedMultiplier:effectMultiplier;
                    if(cached!=null)
                    {
                        cached.Record=material.Record;
                        cached.EffectMultiplier=effectMultiplier;
                        cached.SeedMultiplier=seedMultiplier;
                    }
                    else if(byMaterial.Count<maximumMaterialEntries)
                    {
                        byMaterial[materialId]=new MaterialEntry
                        {
                            Record=material.Record,
                            EffectMultiplier=effectMultiplier,
                            SeedMultiplier=seedMultiplier
                        };
                    }
                }
            }
        }
        entry.Raw=rawBinding??string.Empty;
        entry.ItemId=itemId??string.Empty;
        entry.Quantity=quantity;
        entry.Revision=revision;
        entry.Epoch=epoch;
        entry.HasValue=true;
        entry.Multiplier=multiplier;
        return multiplier;
    }
}
