using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>B9.4 官方市场价值效果声明、Host 策略注册、品种操作经济解耦与中英文界面说明一致性。</summary>
public sealed class B94MarketValueInterfaceTests
{
    [Fact]
    public void OfficialMarketValuePolicyRegistersOnlyDuringStartupWindowAndAppearsInSnapshot()
    {
        var (core,catalog)=B9VarietySupport.Official();
        Assert.Equal("StardewGenetics.Base.effect.market_value_multiplier",BaseOfficialContent.MarketValueEffectId);
        Assert.Contains(catalog.Effects,effect=>effect.Id==BaseOfficialContent.MarketValueEffectId);
        var official=BaseOfficialContent.LoadAsset(B2TestSupport.BaseDirectory())[BaseOfficialContent.OwnerId];
        Assert.Contains(official.Effects,effect=>effect.Id==BaseOfficialContent.MarketValueEffectId);

        var installed=new HashSet<string>(StringComparer.Ordinal){BaseOfficialContent.OwnerId};
        var api=new StartupApi(installed.Contains);
        var pricing=Assert.IsAssignableFrom<IGeneticsHostMarketPricing>(api);
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.MarketPricing));
        Assert.True(BaseHostApiContract.RequiredCapabilities.HasFlag(HostApiCapabilities.MarketPricing));
        Assert.True(BaseHostApiContract.Evaluate(api).Success);
        HostMarketPricingRegistrationStatus? status=null;
        Assert.True(api.RegisterStartup(BaseOfficialContent.OwnerId,_=>
        {
            status=pricing.RegisterMarketValuePolicy(BaseOfficialContent.OwnerId,
                new HostMarketValuePolicyDefinition(BaseOfficialContent.MarketValueEffectId,
                    "Official market value multiplier",1,"Official Base policy."));
        }));
        api.Complete(core);
        Assert.Equal(HostMarketPricingRegistrationStatus.Registered,status);
        var snapshot=Assert.IsType<HostMarketValuePolicySnapshot>(
            pricing.GetMarketValuePolicies(BaseOfficialContent.OwnerId));
        Assert.True(snapshot.Frozen);
        var policy=Assert.Single(snapshot.Policies);
        Assert.Equal(BaseOfficialContent.MarketValueEffectId,policy.EffectId);
        Assert.Equal(HostMarketPricingRegistrationStatus.Closed,
            pricing.RegisterMarketValuePolicy(BaseOfficialContent.OwnerId,
                new HostMarketValuePolicyDefinition(BaseOfficialContent.MarketValueEffectId+".second","Late")));
        Assert.Null(pricing.GetMarketValuePolicies("Uninstalled.Owner"));
    }

    [Fact]
    public void OfficialSeedAndHarvestPricesUseMarketValueAndStayIndependentOfVarietyRegistry()
    {
        var (core,catalog)=B9VarietySupport.Official();
        string speciesId=B2TestSupport.SpeciesId("parsnip");
        var initial=core.InitialMaterials.Create(speciesId);
        var elite=B2TestSupport.WithGenes(initial,("MarketValue",new[]{"V","V"}));
        var tracked=B2TestSupport.TrackMaterial(core,elite,"m-official");
        var saveId="b2-save";
        var binding=MaterialBindingCodec.Encode(new(1,saveId,"m-official"));
        TrackedMaterial? Find(string id)=>id=="m-official"?tracked:null;
        var effects=new HashSet<string>(StringComparer.Ordinal){BaseOfficialContent.MarketValueEffectId};

        double? Resolve(string itemId)=>HostMarketPricing.ResolveMultiplier(binding,itemId,1,saveId,
            core.Bindings,Find,core.Phenotypes,effects);
        int Price(string itemId,int vanillaPrice)=>HostMarketPricing.FinalizePrice(vanillaPrice,Resolve(itemId));

        double? seedMultiplier=Resolve("(O)472");
        double? harvestMultiplier=Resolve("(O)24");
        Assert.Equal(1.35,seedMultiplier!.Value);
        Assert.Equal(1.35,harvestMultiplier!.Value);
        // 种子与收获产物分别使用自身原版最终售价：防风草种子 20G、防风草 35G。
        Assert.Equal(27,Price("(O)472",20));
        Assert.Equal(47,Price("(O)24",35));
        Assert.Equal(70,Price("(O)24",VanillaParsnipPrice(quality:2)));
        Assert.Equal(135,HostMarketPricing.FinalizePrice(100,harvestMultiplier));

        var registry=new VarietyRegistry(new VarietySaveState());
        var variety=B9VarietySupport.Register(registry,elite,catalog,core.Query,"Golden Parsnip",11,
            B9VarietySupport.IdGenerator(94));
        Assert.Equal(47,Price("(O)24",35));
        Assert.Equal(VarietyMutationStatus.Renamed,registry.Rename(variety.VarietyId,"Renamed Parsnip").Status);
        Assert.Equal(27*3,Price("(O)472",20)*3);
        Assert.Equal(VarietyMutationStatus.Removed,registry.Unregister(variety.VarietyId).Status);
        Assert.Equal(47,Price("(O)24",35));
        Assert.Equal(1.35,Resolve("(O)24")!.Value);

        // 杂合单显性为 1.1；未表达该性状（v/v）时回退原版价格。
        var single=B2TestSupport.TrackMaterial(core,
            B2TestSupport.WithGenes(initial,("MarketValue",new[]{"V","v"})),"m-single");
        var none=B2TestSupport.TrackMaterial(core,
            B2TestSupport.WithGenes(initial,("MarketValue",new[]{"v","v"})),"m-none");
        double? Single(string id,int vanilla)=>HostMarketPricing.FinalizePrice(vanilla,
            HostMarketPricing.ResolveMultiplier(MaterialBindingCodec.Encode(new(1,saveId,id)),"(O)24",1,
                saveId,core.Bindings,key=>key==id?(id=="m-single"?single:none):null,core.Phenotypes,effects));
        Assert.Equal(38,Single("m-single",35)); // 38.5 -> 截断 38
        Assert.Equal(35,Single("m-none",35));
    }

    private static int VanillaParsnipPrice(int quality)
    {
        float startPrice=(int)(35f*(1f+(float)quality*0.25f));
        return (int)Math.Max(1f,startPrice);
    }

    [Fact]
    public void BilingualLocalizationDescribesActualSupportedChannelsWithoutOverclaiming()
    {
        foreach(var file in new[]{"default.json","zh.json"})
        {
            string path=Path.Combine(B2TestSupport.BaseDirectory(),"i18n",file);
            string json=File.ReadAllText(path);
            Assert.DoesNotContain("not yet applied to actual sale prices",json,StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("尚未作用于实际售价",json,StringComparison.Ordinal);
            var translator=B2TestSupport.FileTranslator(file);
            string traitDescription=new GeneticsBrowserText(key=>translator(key)).Text(
                "trait.effect.market_value_multiplier.desc");
            string varietyNote=new GeneticsBrowserText(key=>translator(key)).Text(
                "variety.detail.market-value-note");
            string disclaimer=new GeneticsBrowserText(key=>translator(key)).Text(
                "material.evaluation.disclaimer");
            if(file=="default.json")
            {
                Assert.Contains("seeds and harvested produce",traitDescription,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("vanilla shops",traitDescription,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("mini shipping bin",traitDescription,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("Does not change new seed purchase prices or processed goods",traitDescription,
                    StringComparison.OrdinalIgnoreCase);
                Assert.Contains("final sale price = vanilla final sale price × multiplier",varietyNote,
                    StringComparison.OrdinalIgnoreCase);
                Assert.Contains("including buyback",varietyNote,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("main or mini shipping bin",varietyNote,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("not a variety registration",varietyNote,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("processed products",varietyNote,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("processing effects are implemented or applied",disclaimer,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("not dynamic market prices or variety registration bonuses",disclaimer,
                    StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                Assert.Contains("种子与收获产物",traitDescription,StringComparison.Ordinal);
                Assert.Contains("原版商店",traitDescription,StringComparison.Ordinal);
                Assert.Contains("迷你出货箱",traitDescription,StringComparison.Ordinal);
                Assert.Contains("不改变原版商店新种子购买价格或加工产物",traitDescription,StringComparison.Ordinal);
                Assert.Contains("最终售价 = 原版最终售价 × 该倍率",varietyNote,StringComparison.Ordinal);
                Assert.Contains("含回购",varietyNote,StringComparison.Ordinal);
                Assert.Contains("主出货箱/迷你出货箱",varietyNote,StringComparison.Ordinal);
                Assert.Contains("并非品种登记",varietyNote,StringComparison.Ordinal);
                Assert.Contains("加工产物",varietyNote,StringComparison.Ordinal);
                Assert.Contains("加工效果已经实现或生效",disclaimer,StringComparison.Ordinal);
                Assert.Contains("动态市场价格或品种登记奖励",disclaimer,StringComparison.Ordinal);
            }
        }
        // 界面通过既有文本键渲染新说明，不新增独立经济界面。
        var (core,catalog)=B9VarietySupport.Official();
        var record=core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip"));
        var registry=new VarietyRegistry(new VarietySaveState());
        var variety=B9VarietySupport.Register(registry,record,catalog,core.Query,"Parsnip",1,
            B9VarietySupport.IdGenerator(1));
        var lookup=B9VarietySupport.Lookup(core,catalog,record,"m-ui");
        var state=new CodexSaveState{Difficulty=ResearchDifficulty.Casual};
        B9VarietySupport.MasterGenotype(core,catalog,state,record,"m-ui");
        var rules=B74TestSupport.OfficialRules();
        var service=B72TestSupport.OfficialService();
        foreach(var text in new[]{B2TestSupport.EnglishText(),B2TestSupport.ChineseText()})
        {
            var detail=VarietyPresentation.BuildDetail(variety,lookup,"(O)472","vegetable",catalog,core.Query,
                state,ResearchDifficulty.Casual,text,service,rules,EvaluationAuthority.HostAuthoritative,"save-test");
            Assert.True(detail.Available);
            Assert.True(B9VarietySupport.ContainsText(detail.Sections,text.Text("variety.detail.market-value-note")));
        }
    }
}
