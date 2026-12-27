using System.Text.Json;
using System.Text.RegularExpressions;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>Alpha.5-C 官方抗逆规则、统一 UI、四档可见性、预测与工程预览接线覆盖。</summary>
public sealed class Alpha5CropEnvironmentPresentationTests
{
    private static readonly HostCropSeason[] Spring={HostCropSeason.Spring};

    private static GeneticRecord Parsnip(GeneticsCore core,string cold="c/c",string heat="t/t",string drought="d/d",
        bool includeHeat=true)
    {
        var record=core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId);
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach(var pair in record.Material.Genes)genes[pair.Key]=pair.Value;
        string[] coldAlleles=cold.Split('/');
        string[] heatAlleles=heat.Split('/');
        string[] droughtAlleles=drought.Split('/');
        genes["Cold"]=coldAlleles;
        genes["Drought"]=droughtAlleles;
        if(includeHeat)genes["Heat"]=heatAlleles;
        else genes.Remove("Heat");
        var readonlyGenes=genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        return record with {Material=record.Material with {Genes=readonlyGenes}};
    }

    private static MaterialPresentation Material(GeneticsCore core,GeneticsCatalog catalog,GeneticsBrowserText text,
        GeneticRecord record,ResearchDifficulty difficulty,IReadOnlyList<HostCropSeason>? seasons=null,
        string materialId="alpha5c-material")
    {
        var tracked=B2TestSupport.TrackMaterial(core,record,materialId);
        var lookup=B2TestSupport.Lookup(tracked);
        return CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,
            new CodexSaveState{Difficulty=difficulty},difficulty,text,"F8",
            nativeSeasons:seasons??Spring);
    }

    private static PresentationRow Row(PresentationSection section,string label)=>
        Assert.Single(section.Rows,row=>string.Equals(row.Label,label,StringComparison.Ordinal));

    [Fact]
    public void OfficialPolicyEncodesConfirmedNinePathMatrixDroughtTiersAndInclusiveHostDecisions()
    {
        var policy=CropResistanceRules.OfficialPolicy;
        Assert.Equal(8,policy.SeasonRules.Count);
        var expected=new HashSet<(HostCropSeasonMask,HostCropSeasonMask,HostCropToleranceKind,double,double)>
        {
            (HostCropSeasonMask.Spring|HostCropSeasonMask.Fall,HostCropSeasonMask.Summer,HostCropToleranceKind.Heat,0.50,0.75),
            (HostCropSeasonMask.Spring|HostCropSeasonMask.Fall,HostCropSeasonMask.Winter,HostCropToleranceKind.Cold,0.50,0.75),
            (HostCropSeasonMask.Summer,HostCropSeasonMask.Spring|HostCropSeasonMask.Fall,HostCropToleranceKind.Cold,0.50,0.75),
            (HostCropSeasonMask.Summer,HostCropSeasonMask.Winter,HostCropToleranceKind.Cold,0.75,1.00),
            (HostCropSeasonMask.Winter,HostCropSeasonMask.Spring|HostCropSeasonMask.Fall,HostCropToleranceKind.Heat,0.50,0.75),
            (HostCropSeasonMask.Winter,HostCropSeasonMask.Summer,HostCropToleranceKind.Heat,0.75,1.00),
            (HostCropSeasonMask.Spring,HostCropSeasonMask.Fall,HostCropToleranceKind.Cold|HostCropToleranceKind.Heat,0.50,0.75),
            (HostCropSeasonMask.Fall,HostCropSeasonMask.Spring,HostCropToleranceKind.Cold|HostCropToleranceKind.Heat,0.50,0.75)
        };
        Assert.Equal(expected,policy.SeasonRules.Select(rule=>
            (rule.NativeSeasons,rule.TargetSeasons,rule.RequiredTolerances,rule.GrowthThreshold,rule.PlantingThreshold)).ToHashSet());
        Assert.Equal(new[]{new HostCropDroughtProtectionRule(0.60,1),new HostCropDroughtProtectionRule(1.00,2)},
            policy.DroughtProtectionRules.ToArray());
        Assert.True(HostCropEnvironmentRules.IsValidPolicy(policy));

        foreach(var (value,grow,plant) in new[]
                {
                    (0.49,false,false),(0.50,true,false),(0.74,true,false),(0.75,true,true),
                    (0.99,true,true),(1.0,true,true)
                })
        {
            var values=new HostCropToleranceValues(null,value,1.0);
            Assert.Equal(grow,HostCropEnvironmentRules.AllowsSeason(policy,Spring,HostCropSeason.Summer,
                values,false,false));
            Assert.Equal(plant,HostCropEnvironmentRules.AllowsSeason(policy,Spring,HostCropSeason.Summer,
                values,true,false));
        }
        Assert.False(HostCropEnvironmentRules.AllowsSeason(policy,new[]{HostCropSeason.Spring},
            HostCropSeason.Fall,new HostCropToleranceValues(0.499999,0.499999,0),false,false));
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{HostCropSeason.Fall},
            HostCropSeason.Spring,new HostCropToleranceValues(0,0.50,0),false,false));
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{HostCropSeason.Summer},
            HostCropSeason.Winter,new HostCropToleranceValues(0.75,0,0),false,false));
        Assert.False(HostCropEnvironmentRules.AllowsSeason(policy,new[]{HostCropSeason.Summer},
            HostCropSeason.Winter,new HostCropToleranceValues(0.75,0,0),true,false));
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{HostCropSeason.Summer},
            HostCropSeason.Winter,new HostCropToleranceValues(1.0,0,0),true,false));
        Assert.Equal(1,HostCropEnvironmentRules.DroughtProtectionDays(policy,new(null,null,0.60)));
        Assert.Equal(2,HostCropEnvironmentRules.DroughtProtectionDays(policy,new(null,null,1.0)));
        Assert.Equal(0,HostCropEnvironmentRules.DroughtProtectionDays(policy,new(null,null,0.59)));
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{HostCropSeason.Winter},
            HostCropSeason.Winter,HostCropToleranceValues.Empty,false,true));
    }

    [Fact]
    public void MaterialDetailShowsDynamicBenefitsNextThresholdAndDroughtProtection()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var record=Parsnip(core,cold:"c/c",heat:"T/t",drought:"D/d");
        var presentation=Material(core,catalog,text,record,ResearchDifficulty.Casual);
        var section=Assert.Single(presentation.Detail.Sections,
            item=>item.Header==text.Text("material.section.resistance"));
        Assert.Equal("Spring",Row(section,text.Text("material.resistance.native")).Value);
        Assert.Equal("Spring, Summer, Fall",Row(section,text.Text("material.resistance.grow")).Value);
        Assert.Equal("Spring",Row(section,text.Text("material.resistance.plant")).Value);
        var next=Assert.Single(section.Rows,row=>row.Label.Contains("Heat Resistance",StringComparison.Ordinal)&&
            row.Label.Contains("Summer planting",StringComparison.Ordinal));
        Assert.Equal("Needs +15 percentage points (60% → 75%).",next.Value);
        var drought=Row(section,text.EffectName(BaseOfficialContent.DroughtResistanceEffectId));
        Assert.Contains("Current 60%",drought.Value);
        Assert.Contains("1 consecutive dry day",drought.Value);
        Assert.Contains("100%",drought.Value);
        Assert.DoesNotContain("probability",drought.Value,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Greenhouses",Row(section,text.Text("material.resistance.environment-label")).Value);
        Assert.Contains("Resistances:",presentation.TooltipSuffix);
        Assert.Contains("Heat Resistance 60%",presentation.TooltipSuffix);

        // 与运行时同一 Host 纯规则对比，防止展示与判定分叉。
        var effects=core.Query.EvaluatePhenotype(record);
        var values=CropResistanceRules.ReadValues(effects);
        Assert.Equal(0.60,values.HeatTolerance!.Value,6);
        Assert.False(HostCropEnvironmentRules.AllowsSeason(CropResistanceRules.OfficialPolicy,Spring,
            HostCropSeason.Summer,values,true,false));
        Assert.True(HostCropEnvironmentRules.AllowsSeason(CropResistanceRules.OfficialPolicy,Spring,
            HostCropSeason.Summer,values,false,false));
    }

    [Fact]
    public void DroughtCopyReflectsConcreteProtectedDaysAndNeverInventsChance()
    {
        var text=B2TestSupport.EnglishText();
        string At(double value)=>CropResistancePresentation.BuildDroughtText(
            new(null,null,value),text);
        Assert.Contains("40%",At(0.40));
        Assert.Contains("no dry-day growth protection",At(0.40));
        Assert.Contains("60%",At(0.40));
        Assert.Contains("+20 percentage points",At(0.40));
        Assert.Contains("1 consecutive dry day",At(0.80));
        Assert.Contains("100%",At(0.80));
        Assert.Contains("+20 percentage points",At(0.80));
        Assert.Contains("2 consecutive dry days",At(1.00));
        Assert.DoesNotContain("100%",At(1.00).Replace("Current 100%","",StringComparison.Ordinal));
        Assert.DoesNotContain("chance",At(0.80),StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("probability",At(0.80),StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BreedingPotentialDistinguishesLocusStatesEngineeringAvailabilityAndSchemaLimits()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        PresentationSection Potential(GeneticRecord record,IReadOnlyList<PhenotypeEffect> effects,
            IReadOnlyList<HostCropSeason> seasons)
        {
            var species=catalog.Species.Single(item=>item.Id==record.Material.Identity.SpeciesId);
            var schema=catalog.Schemas.Single(item=>item.Identity==record.Material.Identity.Schema);
            return Assert.Single(CropResistancePresentation.BuildMaterialSections(record,schema,species,catalog,
                effects,ResearchDifficulty.Casual,text,seasons),
                section=>section.Header==text.Text("material.section.resistance-potential"));
        }

        var initial=Parsnip(core,includeHeat:false);
        var missing=Potential(initial,Array.Empty<PhenotypeEffect>(),Spring);
        Assert.Equal(text.Text("resistance.potential.missing-engineering"),
            Row(missing,text.EffectName(BaseOfficialContent.HeatResistanceEffectId)).Value);

        var silentRecord=Parsnip(core,heat:"t/t");
        var silent=Potential(silentRecord,Array.Empty<PhenotypeEffect>(),Spring);
        Assert.Equal(text.Text("resistance.potential.present-silent"),
            Row(silent,text.EffectName(BaseOfficialContent.HeatResistanceEffectId)).Value);

        var belowEffects=new[]
        {
            new PhenotypeEffect(BaseOfficialContent.HeatResistanceEffectId,0.40,Array.Empty<string>(),
                false,Array.Empty<string>(),Array.Empty<string>()),
            new PhenotypeEffect(BaseOfficialContent.DroughtResistanceEffectId,0.40,Array.Empty<string>(),
                false,Array.Empty<string>(),Array.Empty<string>())
        };
        var below=Potential(silentRecord,belowEffects,Spring);
        Assert.Equal(text.Text("resistance.potential.present-below"),
            Row(below,text.EffectName(BaseOfficialContent.HeatResistanceEffectId)).Value);
        var belowDetails=Assert.Single(CropResistancePresentation.BuildMaterialSections(silentRecord,
            catalog.Schemas.Single(item=>item.Identity==silentRecord.Material.Identity.Schema),
            catalog.Species.Single(item=>item.Id==silentRecord.Material.Identity.SpeciesId),catalog,
            belowEffects,ResearchDifficulty.Casual,text,Spring),
            section=>section.Header==text.Text("material.section.resistance"));
        Assert.Contains("Current 40%",Row(belowDetails,
            text.EffectName(BaseOfficialContent.DroughtResistanceEffectId)).Value);

        var effectiveRecord=Parsnip(core,heat:"T/t");
        var effectiveEffects=new[]
        {
            new PhenotypeEffect(BaseOfficialContent.HeatResistanceEffectId,0.60,Array.Empty<string>(),
                false,Array.Empty<string>(),Array.Empty<string>())
        };
        var effective=Potential(effectiveRecord,effectiveEffects,Spring);
        Assert.Equal(text.Text("resistance.potential.present-effective"),
            Row(effective,text.EffectName(BaseOfficialContent.HeatResistanceEffectId)).Value);

        var grape=core.InitialMaterials.Create(BaseOfficialContent.GrapeSpeciesId);
        var grapeSchema=catalog.Schemas.Single(item=>item.Identity==grape.Material.Identity.Schema);
        var grapeSpecies=catalog.Species.Single(item=>item.Id==grape.Material.Identity.SpeciesId);
        var grapeSections=CropResistancePresentation.BuildMaterialSections(grape,grapeSchema,grapeSpecies,catalog,
            Array.Empty<PhenotypeEffect>(),ResearchDifficulty.Casual,text,
            new[]{HostCropSeason.Fall});
        var grapePotential=Assert.Single(grapeSections,
            section=>section.Header==text.Text("material.section.resistance-potential"));
        var heatRow=Row(grapePotential,text.EffectName(BaseOfficialContent.HeatResistanceEffectId));
        Assert.Equal(text.Text("resistance.potential.missing-schema"),heatRow.Value);
    }

    [Fact]
    public void FourResearchDifficultiesFilterResistanceDetailsPotentialRulesAndHoverSummary()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var record=Parsnip(core,cold:"C/c",heat:"T/t",drought:"D/d");
        var normal=Material(core,catalog,text,record,ResearchDifficulty.Normal,materialId:"alpha5c-normal");
        var hard=Material(core,catalog,text,record,ResearchDifficulty.Hard,materialId:"alpha5c-hard");
        var hardcore=Material(core,catalog,text,record,ResearchDifficulty.Hardcore,materialId:"alpha5c-hardcore");
        var casual=Material(core,catalog,text,record,ResearchDifficulty.Casual,materialId:"alpha5c-casual");

        Assert.Contains(casual.Detail.Sections,section=>section.Header==text.Text("material.section.resistance"));
        Assert.Contains(normal.Detail.Sections,section=>section.Header==text.Text("material.section.resistance"));
        Assert.Contains("Heat Resistance 60%",normal.TooltipSuffix);
        Assert.Contains("Resistances:",hard.TooltipSuffix);
        Assert.DoesNotContain("%",hardcore.TooltipSuffix,StringComparison.Ordinal);
        Assert.DoesNotContain(hardcore.Detail.Sections,
            section=>section.Header==text.Text("material.section.resistance"));
        Assert.DoesNotContain("%",string.Join("\n",hardcore.Detail.Sections.SelectMany(section=>
            new[]{section.Header}.Concat(section.Rows.SelectMany(row=>new[]{row.Label,row.Value})))),
            StringComparison.Ordinal);

        var hardPotential=Assert.Single(hard.Detail.Sections,
            section=>section.Header==text.Text("material.section.resistance-potential"));
        Assert.Equal(text.Text("codex.state.restricted"),
            Row(hardPotential,text.Text("material.resistance.potential-field")).Value);
        Assert.DoesNotContain(hardPotential.Rows,row=>row.Value.Contains("Locus",StringComparison.Ordinal));
        var normalPotential=Assert.Single(normal.Detail.Sections,
            section=>section.Header==text.Text("material.section.resistance-potential"));
        Assert.Contains(normalPotential.Rows,row=>row.Value.Contains("Locus",StringComparison.Ordinal));
        Assert.Contains(casual.Detail.Sections,section=>section.Header==text.Text("material.section.resistance-potential"));

        var tracked=B2TestSupport.TrackMaterial(core,record,"codex-resistance",1);
        var state=new CodexSaveState();
        CodexDiscovery.Observe(state,tracked,ObserveMode.Observe,ResearchDifficulty.Casual,catalog,core.Query);
        Func<string,IReadOnlyList<HostCropSeason>?> resolver=_=>Spring;
        var casualEntries=CodexPresentation.BuildCodexEntries(catalog,core.Query,state,
            ResearchDifficulty.Casual,text,resolver);
        var normalEntries=CodexPresentation.BuildCodexEntries(catalog,core.Query,state,
            ResearchDifficulty.Normal,text,resolver);
        Assert.Contains(casualEntries.SelectMany(entry=>entry.Sections),
            section=>section.Header==text.Text("codex.section.resistance-rules"));
        Assert.DoesNotContain(normalEntries.SelectMany(entry=>entry.Sections),
            section=>section.Header==text.Text("codex.section.resistance-rules"));
    }

    [Fact]
    public void BreedingPredictionReportsOffspringResistanceProbabilitiesAndParentDeterministicBenefits()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var record=Parsnip(core,heat:"T/t");
        var engine=new BreedingPredictionEngine(core.Query,catalog,BaseBreedingConfig.Default(),text,
            seasonResolver:_=>Spring);
        var parent=new ReproductionParent("parsnip-parent",record);
        var input=new BreedingPredictionInput(B2TestSupport.SelfRule("parsnip"),parent,parent,
            "alpha5c-parent","alpha5c-parent",new CodexSaveState(),ResearchDifficulty.Normal,
            SampleCount:8192,Random:new Random(1234));
        var result=engine.Analyze(input);
        Assert.Equal(BreedingPredictionMode.Approximate,result.Mode);
        Assert.True(result.IsEstimate);
        Assert.NotEmpty(result.ResistanceRows);
        var grow=Assert.Single(result.ResistanceRows,row=>row.Key=="resistance-grow-Summer");
        Assert.InRange(grow.Probability,0.70,0.80);
        Assert.Equal("offspring",grow.DenominatorKey);
        Assert.StartsWith("Offspring:",grow.Label,StringComparison.Ordinal);
        var plant=Assert.Single(result.ResistanceRows,row=>row.Key=="resistance-plant-Summer");
        Assert.InRange(plant.Probability,0.20,0.30);
        Assert.Contains(result.ParentSummary,row=>row.Value.Contains("Summer",StringComparison.Ordinal));
    }

    [Fact]
    public void EngineeringPreviewUsesAuthoritativePhenotypeAndAppendsResistanceBenefitsWithoutHostMutation()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var record=Parsnip(core,heat:"T/t");
        var prediction=new HostEngineeringPhenotypePrediction(HostEngineeringPhenotypePredictionStatus.Known,null,
            new[]
            {
                new HostEngineeringPhenotypeEffect(BaseOfficialContent.ColdResistanceEffectId,
                    new(0,Array.Empty<string>(),false),new(0,Array.Empty<string>(),false),false),
                new HostEngineeringPhenotypeEffect(BaseOfficialContent.HeatResistanceEffectId,
                    new(0.60,Array.Empty<string>(),false),new(0.75,Array.Empty<string>(),false),true),
                new HostEngineeringPhenotypeEffect(BaseOfficialContent.DroughtResistanceEffectId,
                    new(0,Array.Empty<string>(),false),new(0,Array.Empty<string>(),false),false)
            });
        var rows=EngineeringStructureBuilder.BuildPredictedTraits(record,prediction,catalog,
            ResearchDifficulty.Normal,text,Spring);
        var heat=Assert.Single(rows,row=>row.EffectId==BaseOfficialContent.HeatResistanceEffectId);
        Assert.Contains("Can be planted in: Spring, Summer",heat.Description);
        Assert.Contains("Current 0%",heat.Description);
        Assert.DoesNotContain(rows.Single(row=>row.EffectId==BaseOfficialContent.ColdResistanceEffectId)
            .Description,"Can be planted in: Spring, Summer",StringComparison.Ordinal);
        Assert.Equal(0.60,core.Query.EvaluatePhenotype(record).Single(effect=>
            effect.EffectId==BaseOfficialContent.HeatResistanceEffectId).NumericValue!.Value,6);
        Assert.Contains("BuildEngineeringSummary",File.ReadAllText(
            Path.Combine(B2TestSupport.BaseDirectory(),"Gameplay","GameteEngineeringViewModel.cs")),
            StringComparison.Ordinal);
        Assert.Contains("nativeSeasons",File.ReadAllText(
            Path.Combine(B2TestSupport.BaseDirectory(),"Gameplay","EngineeringStructure.cs")),
            StringComparison.Ordinal);
    }

    [Fact]
    public void GeneBankAndVarietyDetailsReuseTheUnifiedResistanceSection()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var record=Parsnip(core,heat:"T/t");
        var tracked=B2TestSupport.TrackMaterial(core,record,"bank-alpha5c");
        var lookup=B2TestSupport.Lookup(tracked);
        var bank=new HostGeneBankRecord("bank-record",tracked.Record.MaterialId!,1,"(O)472","Parsnip Seeds",
            0,null,false,lookup);
        var views=GeneBankPresentation.BuildRecords(new[]{bank},catalog,core.Query,new CodexSaveState(),
            ResearchDifficulty.Normal,text,seasonResolver:_=>Spring);
        var bankView=Assert.Single(views);
        Assert.Contains(bankView.Detail.Sections,section=>
            section.Header==text.Text("material.section.resistance"));
        Assert.Contains("Heat Resistance 60%",bankView.Detail.Sections.SelectMany(section=>section.Rows)
            .Select(row=>row.Label+" "+row.Value).Aggregate((left,right)=>left+"\n"+right));

        var registry=new VarietyRegistry(new VarietySaveState());
        var variety=B9VarietySupport.Register(registry,record,catalog,core.Query,"Alpha5 Resistance Parsnip",
            3,B9VarietySupport.IdGenerator(501));
        var detail=VarietyPresentation.BuildDetail(variety,lookup,lookup.ObjectId,"vegetable",catalog,
            core.Query,new CodexSaveState(),ResearchDifficulty.Casual,text,null,null,
            EvaluationAuthority.HostAuthoritative,"alpha5c-save",null,1,Spring);
        Assert.True(detail.Available);
        Assert.Contains(detail.Sections,section=>section.Header==text.Text("material.section.resistance"));
        Assert.True(B9VarietySupport.ContainsText(detail.Sections,"Summer"));
        Assert.True(B9VarietySupport.ContainsText(detail.Sections,"75%"));
    }

    [Fact]
    public void OfficialPolicyRegistrationFreezesAndRejectsUnauthorizedForeignInvalidAndLateWrites()
    {
        var (core,_)=B2TestSupport.LoadOfficial();
        var installed=new HashSet<string>(StringComparer.Ordinal){BaseOfficialContent.OwnerId};
        var api=new StartupApi(installed.Contains);
        var environment=Assert.IsAssignableFrom<IGeneticsHostCropEnvironment>(api);
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.CropEnvironment));
        Assert.True(BaseHostApiContract.RequiredCapabilities.HasFlag(HostApiCapabilities.CropEnvironment));
        Assert.Equal(HostCropEnvironmentRegistrationStatus.Unauthorized,
            environment.RegisterCropEnvironmentPolicy("Uninstalled",CropResistanceRules.OfficialPolicy));
        Assert.Equal(HostCropEnvironmentRegistrationStatus.ForeignNamespace,
            environment.RegisterCropEnvironmentPolicy(BaseOfficialContent.OwnerId,
                CropResistanceRules.OfficialPolicy with{ColdEffectId="Other.effect.cold"}));
        Assert.Equal(HostCropEnvironmentRegistrationStatus.InvalidOrDuplicate,
            environment.RegisterCropEnvironmentPolicy(BaseOfficialContent.OwnerId,
                CropResistanceRules.OfficialPolicy with{ColdEffectId=""}));
        HostCropEnvironmentRegistrationStatus? registered=null;
        Assert.True(api.RegisterStartup(BaseOfficialContent.OwnerId,_=>
        {
            registered=environment.RegisterCropEnvironmentPolicy(BaseOfficialContent.OwnerId,
                CropResistanceRules.OfficialPolicy);
            Assert.Equal(HostCropEnvironmentRegistrationStatus.InvalidOrDuplicate,
                environment.RegisterCropEnvironmentPolicy(BaseOfficialContent.OwnerId,
                    CropResistanceRules.OfficialPolicy));
        }));
        api.Complete(core);
        Assert.Equal(HostCropEnvironmentRegistrationStatus.Registered,registered);
        var snapshot=Assert.IsType<HostCropEnvironmentPolicySnapshot>(
            environment.GetCropEnvironmentPolicies(BaseOfficialContent.OwnerId));
        Assert.True(snapshot.Frozen);
        Assert.Single(snapshot.Policies);
        Assert.True(CropResistanceRules.SamePolicy(snapshot.Policies[0],CropResistanceRules.OfficialPolicy));
        Assert.Equal(HostCropEnvironmentRegistrationStatus.Closed,
            environment.RegisterCropEnvironmentPolicy(BaseOfficialContent.OwnerId,
                CropResistanceRules.OfficialPolicy));
        Assert.Null(environment.GetCropEnvironmentPolicies("Uninstalled"));

        var aborted=new StartupApi(installed.Contains);
        var abortedEnvironment=Assert.IsAssignableFrom<IGeneticsHostCropEnvironment>(aborted);
        Assert.Equal(HostCropEnvironmentRegistrationStatus.Registered,
            abortedEnvironment.RegisterCropEnvironmentPolicy(BaseOfficialContent.OwnerId,
                CropResistanceRules.OfficialPolicy));
        aborted.Abort();
        Assert.Equal(HostCropEnvironmentRegistrationStatus.Closed,
            abortedEnvironment.RegisterCropEnvironmentPolicy(BaseOfficialContent.OwnerId,
                CropResistanceRules.OfficialPolicy));
        Assert.Empty(Assert.IsType<HostCropEnvironmentPolicySnapshot>(
            abortedEnvironment.GetCropEnvironmentPolicies(BaseOfficialContent.OwnerId)).Policies);
    }

    [Fact]
    public void BilingualResistanceCopyHasMatchingPlaceholdersAndNoSecondThresholdSource()
    {
        string[] files={"default.json","zh.json"};
        var translations=files.Select(file=>
        {
            using var document=JsonDocument.Parse(File.ReadAllText(
                Path.Combine(B2TestSupport.BaseDirectory(),"i18n",file)));
            return document.RootElement.EnumerateObject().ToDictionary(property=>property.Name,
                property=>property.Value.GetString()??string.Empty,StringComparer.Ordinal);
        }).ToArray();
        string[] keys=
        {
            "material.section.resistance","material.section.resistance-potential",
            "material.resistance.native","material.resistance.grow","material.resistance.plant",
            "material.resistance.environment-label","material.resistance.environment-note",
            "material.resistance.next-label","material.resistance.next-value",
            "material.resistance.capability.grow","material.resistance.capability.plant",
            "material.resistance.potential-field","material.resistance.potential-field",
            "resistance.kind.cold_heat","resistance.kind.unknown","resistance.potential.missing-schema",
            "resistance.potential.missing-engineering","resistance.potential.missing-no-gamete",
            "resistance.potential.present-effective","resistance.potential.present-silent",
            "resistance.potential.present-below","resistance.potential.present-no-benefit",
            "resistance.drought.none","resistance.drought.one","resistance.drought.many",
            "resistance.drought.next.one","resistance.drought.next.many","resistance.rules.season",
            "resistance.rules.drought","resistance.rules.day.one","resistance.rules.day.many",
            "codex.section.resistance-rules","tooltip.resistances","breeding.resistance.grow",
            "breeding.resistance.plant","breeding.resistance.drought.one","breeding.resistance.drought.many",
            "workbench.prediction.resistance","season.spring","season.summer","season.fall","season.winter",
            "trait.effect.cold_resistance.desc","trait.effect.heat_resistance.desc",
            "trait.effect.drought_resistance.desc"
        };
        foreach(var key in keys)
        {
            Assert.True(translations[0].ContainsKey(key),key);
            Assert.True(translations[1].ContainsKey(key),key);
            static string[] Placeholders(string value)=>Regex.Matches(value,@"\{\d+\}")
                .Select(match=>match.Value).Distinct().OrderBy(value=>value,StringComparer.Ordinal).ToArray();
            Assert.Equal(Placeholders(translations[0][key]),Placeholders(translations[1][key]));
        }
        foreach(var key in new[]
                {
                    "trait.effect.cold_resistance.desc","trait.effect.heat_resistance.desc",
                    "trait.effect.drought_resistance.desc"
                })
        {
            Assert.DoesNotContain("50%",translations[0][key],StringComparison.Ordinal);
            Assert.DoesNotContain("50%",translations[1][key],StringComparison.Ordinal);
            Assert.DoesNotContain("60%",translations[0][key],StringComparison.Ordinal);
            Assert.DoesNotContain("60%",translations[1][key],StringComparison.Ordinal);
            Assert.DoesNotContain("75%",translations[0][key],StringComparison.Ordinal);
            Assert.DoesNotContain("75%",translations[1][key],StringComparison.Ordinal);
        }
    }
}
