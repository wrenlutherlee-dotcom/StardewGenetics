namespace StardewGenetics.Base.Tests;

/// <summary>
/// Alpha R6 育种委托期限与节日放行回归：普通种子保留原版 2 天，收获物按作物生长周期使用
/// 可配置期限；节日/节日前夕由 RefreshQuestOfTheDay 后置按同一日期 RNG 生成育种委托。
/// </summary>
public sealed class AlphaR6CommissionDeadlineTests
{
    private static readonly Dictionary<string,int> OfficialNormalDeadlines=new(StringComparer.Ordinal)
    {
        ["gus_sweet_parsnip"]=6,
        ["pierre_yield_potato_seed"]=2,
        ["harvey_nutrition_carrot"]=5,
        ["emily_aroma_tulip"]=8,
        ["demetrius_growth_tomato"]=13,
        ["marnie_yield_blueberry"]=15,
        ["pierre_market_pumpkin"]=15,
        ["caroline_aroma_wheat_seed"]=2
    };

    private static CommissionRawDocument ParseOfficial()
    {
        var packs=BaseCommissionContent.LoadAsset(B2TestSupport.BaseDirectory());
        var parsed=BaseCommissionContent.ParsePacks(packs);
        Assert.Empty(parsed.Diagnostics);
        return parsed;
    }

    [Fact]
    public void OfficialTemplatesUseRoleAwareDeadlinesAndDefaultPackMatchesJson()
    {
        var parsed=ParseOfficial();
        Assert.Equal(17,parsed.Templates.Count);
        var normal=parsed.Templates.Where(template=>template.Type==CommissionType.Normal).ToArray();
        Assert.Equal(OfficialNormalDeadlines.Count,normal.Length);
        foreach(var template in normal)
        {
            string suffix=template.Id.Substring(template.Id.LastIndexOf(".normal.",StringComparison.Ordinal)+8);
            Assert.True(OfficialNormalDeadlines.TryGetValue(suffix,out int expected),suffix);
            Assert.Equal(expected,template.DeadlineDays);
            if(template.Role=="seed")Assert.Equal(2,template.DeadlineDays);
            else Assert.True(template.DeadlineDays>2,suffix);
        }
        Assert.All(parsed.Templates.Where(template=>template.Type==CommissionType.SpecialOrder),
            template=>Assert.Equal(0,template.DeadlineDays));

        var defaults=BaseCommissionContent.DefaultPack();
        var official=BaseCommissionContent.LoadAsset(B2TestSupport.BaseDirectory())[BaseOfficialContent.OwnerId];
        foreach(var template in defaults.Templates!)
        {
            var matching=official.Templates!.Single(item=>item.Id==template.Id);
            Assert.Equal(matching.DeadlineDays,template.DeadlineDays);
            Assert.Equal(matching.Role,template.Role);
        }
    }

    [Fact]
    public void DeadlineOverridesAreValidatedAndOmittedValuesFallBackByRole()
    {
        var fallback=BaseCommissionContent.DefaultPack();
        var seed=fallback.Templates!.Single(item=>item.Id!.EndsWith(".normal.pierre_yield_potato_seed",StringComparison.Ordinal));
        var harvest=fallback.Templates!.Single(item=>item.Id!.EndsWith(".normal.gus_sweet_parsnip",StringComparison.Ordinal));
        seed.DeadlineDays=null;
        harvest.DeadlineDays=null;
        var parsed=BaseCommissionContent.ParsePacks(
            new Dictionary<string,CommissionContentPack>{[BaseOfficialContent.OwnerId]=fallback});
        Assert.Empty(parsed.Diagnostics);
        Assert.Equal(2,parsed.Templates.Single(item=>item.Id==seed.Id).DeadlineDays);
        Assert.Equal(7,parsed.Templates.Single(item=>item.Id==harvest.Id).DeadlineDays);

        foreach(int invalid in new[]{0,-1,CommissionDeadlines.MaximumDays+1})
        {
            var pack=BaseCommissionContent.DefaultPack();
            var changed=pack.Templates!.Single(item=>item.Id!.EndsWith(".normal.gus_sweet_parsnip",StringComparison.Ordinal));
            changed.DeadlineDays=invalid;
            var rejected=BaseCommissionContent.ParsePacks(
                new Dictionary<string,CommissionContentPack>{[BaseOfficialContent.OwnerId]=pack});
            Assert.DoesNotContain(rejected.Templates,item=>item.Id==changed.Id);
            Assert.Contains(rejected.Diagnostics,item=>item.Contains("DeadlineDays",StringComparison.Ordinal));
        }
    }

    [Fact]
    public void DeadlineRoundTripsInMetadataAndLegacyRecordsKeepVanillaTwoDays()
    {
        var template=ParseOfficial().Templates.Single(item=>
            item.Id.EndsWith(".normal.gus_sweet_parsnip",StringComparison.Ordinal));
        var metadata=CommissionMetadataCodec.Create(template,"normal:test:1:"+template.Id,2);
        metadata.ItemId="(O)24";
        Assert.Equal(6,metadata.DeadlineDays);
        Assert.True(CommissionMetadataCodec.TryDecode(CommissionMetadataCodec.Encode(metadata),out var decoded));
        Assert.NotNull(decoded);
        Assert.Equal(6,decoded!.DeadlineDays);
        Assert.Equal(6,CommissionDeadlines.ForMetadata(decoded));

        string legacy=CommissionMetadataCodec.Encode(metadata)
            .Replace("\"DeadlineDays\":6,",string.Empty,StringComparison.Ordinal);
        Assert.DoesNotContain("DeadlineDays",legacy,StringComparison.Ordinal);
        Assert.True(CommissionMetadataCodec.TryDecode(legacy,out var old));
        Assert.NotNull(old);
        Assert.Equal(0,old!.DeadlineDays);
        Assert.Equal(2,CommissionDeadlines.ForMetadata(old));
    }

    [Fact]
    public void FestivalRefreshAndPostAcceptDeadlineHooksAreWired()
    {
        string baseDirectory=B2TestSupport.BaseDirectory();
        string hook=File.ReadAllText(Path.Combine(baseDirectory,"SmapiCommissionHook.cs"));
        string runtime=File.ReadAllText(Path.Combine(baseDirectory,"Commissions","CommissionRuntime.cs"));
        Assert.Contains("nameof(Game1.RefreshQuestOfTheDay)",hook,StringComparison.Ordinal);
        Assert.Contains("nameof(Billboard.receiveLeftClick)",hook,StringComparison.Ordinal);
        Assert.Contains("current.OfferFestivalDailyCommission();",hook,StringComparison.Ordinal);
        Assert.Contains("current.ApplyAcceptedNormalCommissionDeadline(Game1.questOfTheDay);",hook,StringComparison.Ordinal);
        Assert.Contains("Utility.isFestivalDay()||Utility.isFestivalDay(Game1.dayOfMonth+1,Game1.season)",
            runtime,StringComparison.Ordinal);
        Assert.Contains("Game1.netWorldState.Value.SetQuestOfTheDay(quest);",runtime,StringComparison.Ordinal);
        Assert.Contains("quest.daysLeft.Value=deadlineDays;",runtime,StringComparison.Ordinal);
    }
}
