using System.Text.Json;
using System.Xml.Linq;

namespace StardewGenetics.Base.Tests;

public sealed class B51R2SpaceCoreIntegrationTests
{
    private static string ReadFile(params string[] relativeParts)=>
        File.ReadAllText(Path.Combine(new[]{B2TestSupport.RepoRoot()}.Concat(relativeParts).ToArray()));

    private static XDocument ReadXml(params string[] relativeParts)=>XDocument.Parse(ReadFile(relativeParts));

    private static string Property(XDocument project,string name)=>
        project.Descendants("PropertyGroup").Elements(name).FirstOrDefault()?.Value??string.Empty;

    private static Dictionary<string,string> LoadTranslations(string fileName)
    {
        using var document=JsonDocument.Parse(File.ReadAllText(
            Path.Combine(B2TestSupport.BaseDirectory(),"i18n",fileName)));
        return document.RootElement.EnumerateObject()
            .ToDictionary(property=>property.Name,property=>property.Value.GetString()??string.Empty,
                StringComparer.Ordinal);
    }

    [Fact]
    public void SpaceCoreDependencyIsRequiredOnlyByBaseAndReferencedThroughConfigurablePath()
    {
        using var manifest=JsonDocument.Parse(ReadFile("StardewGenetics.Base","manifest.json"));
        var dependencies=manifest.RootElement.GetProperty("Dependencies").EnumerateArray().ToArray();
        Assert.Equal(3,dependencies.Length);
        var host=Assert.Single(dependencies,item=>item.GetProperty("UniqueID").GetString()=="StardewGenetics.Host");
        Assert.True(host.GetProperty("IsRequired").GetBoolean());
        var ui=Assert.Single(dependencies,item=>item.GetProperty("UniqueID").GetString()=="focustense.StardewUI");
        Assert.True(ui.GetProperty("IsRequired").GetBoolean());
        Assert.Equal("0.6.4-unofficial-mushymato.1",ui.GetProperty("MinimumVersion").GetString());
        var framework=Assert.Single(dependencies,item=>
            item.GetProperty("UniqueID").GetString()=="spacechase0.SpaceCore");
        Assert.True(framework.GetProperty("IsRequired").GetBoolean());
        Assert.Equal("1.28.4",framework.GetProperty("MinimumVersion").GetString());
        Assert.False(manifest.RootElement.TryGetProperty("UpdateKeys",out _));
        var manifestText=ReadFile("StardewGenetics.Base","manifest.json");
        Assert.DoesNotContain("StardewGenetics.Core",manifestText,StringComparison.Ordinal);
        Assert.DoesNotContain("ContentPatcher",manifestText,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GenericModConfigMenu",manifestText,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Automate",manifestText,StringComparison.OrdinalIgnoreCase);

        var project=ReadXml("StardewGenetics.Base","StardewGenetics.Base.csproj");
        Assert.Equal("$(GamePath)\\Mods\\SpaceCore",Property(project,"SpaceCorePath"));
        var reference=Assert.Single(project.Descendants("Reference"));
        Assert.Equal("SpaceCore",reference.Attribute("Include")?.Value);
        Assert.Equal("$(SpaceCorePath)\\SpaceCore.dll",reference.Descendants("HintPath").Single().Value);
        Assert.Equal("false",reference.Descendants("Private").Single().Value);
        Assert.Equal("false",reference.Descendants("SpecificVersion").Single().Value);
        Assert.Single(project.Descendants("PackageReference"));
        Assert.Equal("Pathoschild.Stardew.ModBuildConfig",
            project.Descendants("PackageReference").Single().Attribute("Include")?.Value);
        Assert.Equal(2,project.Descendants("ProjectReference").Count());
        var target=Assert.Single(project.Descendants("Target"),
            item=>item.Attribute("Name")?.Value=="ValidateSpaceCoreReference");
        Assert.Equal("ResolveAssemblyReferences",target.Attribute("BeforeTargets")?.Value);
        Assert.True(target.Descendants("Error").Count()>=2);
        string projectText=ReadFile("StardewGenetics.Base","StardewGenetics.Base.csproj");
        Assert.DoesNotContain("C:\\",projectText,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("storygames",projectText,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AppData",projectText,StringComparison.OrdinalIgnoreCase);

        foreach(var independent in new[]{"StardewGenetics.Core","StardewGenetics.Host"})
        {
            string projectTextIndependent=ReadFile(independent,independent+".csproj");
            Assert.DoesNotContain("SpaceCore",projectTextIndependent,StringComparison.OrdinalIgnoreCase);
            string manifestPath=Path.Combine(B2TestSupport.RepoRoot(),independent,"manifest.json");
            if(File.Exists(manifestPath))
                Assert.DoesNotContain("SpaceCore",File.ReadAllText(manifestPath),StringComparison.OrdinalIgnoreCase);
        }
        string script=ReadFile("scripts","package-dev.ps1");
        Assert.Contains("'SpaceCore.dll'",script,StringComparison.Ordinal);
        Assert.Contains("spacechase0.SpaceCore",script,StringComparison.Ordinal);
        Assert.Contains("'1.28.4'",script,StringComparison.Ordinal);
        Assert.Contains("$dependencies.Count -eq 3",script,StringComparison.Ordinal);
        Assert.DoesNotContain("EnableModDeploy=true",script,StringComparison.Ordinal);
        Assert.DoesNotContain("EnableModZip=true",script,StringComparison.Ordinal);
    }

    [Fact]
    public void RegistrationPlanMatchesApprovedCurveProfessionOrderParentsAndStateQuery()
    {
        var config=GeneticsSkillConfig.Default();
        var plan=GeneticsSkillRegistrationPlan.Build(config);
        Assert.NotNull(plan);
        Assert.Equal("StardewGenetics.Base.genetics",plan!.SkillId);
        Assert.Equal(new[]{100,380,770,1300,2150,3300,4800,6900,10000,15000},plan.ExperienceCurve);
        Assert.Equal(10,plan.MaxLevel);
        Assert.Equal("PLAYER_STARDEWGENETICS.BASE.GENETICS_LEVEL",plan.PlayerLevelQueryKey);
        Assert.Equal(new[]
        {
            "breeder","researcher","selection_expert","propagation_expert","gene_engineer","geneticist"
        },plan.Professions.Select(item=>item.Key).ToArray());
        Assert.Equal(new[]
        {
            "StardewGenetics.Base.profession.breeder",
            "StardewGenetics.Base.profession.researcher",
            "StardewGenetics.Base.profession.selection_expert",
            "StardewGenetics.Base.profession.propagation_expert",
            "StardewGenetics.Base.profession.gene_engineer",
            "StardewGenetics.Base.profession.geneticist"
        },plan.Professions.Select(item=>item.FullId).ToArray());
        Assert.Equal(new[]{"breeder","researcher","selection_expert","propagation_expert","gene_engineer","geneticist"},
            config.Professions.OrderBy(item=>Array.IndexOf(GeneticsSkillRegistrationPlan.RequiredProfessionOrder,item.Key))
                .Select(item=>item.Key).ToArray());
        Assert.Equal(3,plan.ProfessionPairs.Count);
        Assert.Equal(5,plan.ProfessionPairs[0].Level);
        Assert.Equal("breeder",plan.ProfessionPairs[0].FirstKey);
        Assert.Equal("researcher",plan.ProfessionPairs[0].SecondKey);
        Assert.Null(plan.ProfessionPairs[0].RequiresKey);
        Assert.Equal(10,plan.ProfessionPairs[1].Level);
        Assert.Equal("selection_expert",plan.ProfessionPairs[1].FirstKey);
        Assert.Equal("propagation_expert",plan.ProfessionPairs[1].SecondKey);
        Assert.Equal("breeder",plan.ProfessionPairs[1].RequiresKey);
        Assert.Equal(10,plan.ProfessionPairs[2].Level);
        Assert.Equal("gene_engineer",plan.ProfessionPairs[2].FirstKey);
        Assert.Equal("geneticist",plan.ProfessionPairs[2].SecondKey);
        Assert.Equal("researcher",plan.ProfessionPairs[2].RequiresKey);
        foreach(var pair in plan.ProfessionPairs)
        {
            Assert.Equal(pair.Level,plan.ByKey[pair.FirstKey].Level);
            Assert.Equal(pair.Level,plan.ByKey[pair.SecondKey].Level);
            if(pair.RequiresKey!=null)
            {
                Assert.Equal(5,plan.ByKey[pair.RequiresKey].Level);
                Assert.Equal(pair.RequiresKey,plan.ByKey[pair.FirstKey].ParentKey);
                Assert.Equal(pair.RequiresKey,plan.ByKey[pair.SecondKey].ParentKey);
            }
            else
            {
                Assert.Null(plan.ByKey[pair.FirstKey].ParentKey);
                Assert.Null(plan.ByKey[pair.SecondKey].ParentKey);
            }
        }

        var ready=GeneticsSkillRegistrationPlan.Preflight(config,Array.Empty<string>(),_=>false,Array.Empty<int>(),
            out var preflightPlan,out var message);
        Assert.Equal(GeneticsSkillRegistrationOutcome.Registered,ready);
        Assert.NotNull(preflightPlan);
        Assert.False(string.IsNullOrWhiteSpace(message));

        var invalid=GeneticsSkillConfig.Default();
        invalid.ExperienceCurve[4]=invalid.ExperienceCurve[3];
        Assert.Null(GeneticsSkillRegistrationPlan.Build(invalid));
        Assert.Equal(GeneticsSkillRegistrationOutcome.InvalidConfig,
            GeneticsSkillRegistrationPlan.Preflight(invalid,Array.Empty<string>(),_=>false,Array.Empty<int>(),
                out var invalidPlan,out _));
        Assert.Null(invalidPlan);
        Assert.Equal(GeneticsSkillRegistrationOutcome.InvalidConfig,
            GeneticsSkillRegistrationPlan.Preflight(null,Array.Empty<string>(),_=>false,Array.Empty<int>(),
                out _,out _));
    }

    [Fact]
    public void ProfessionIntegerIdsMatchInstalledSpaceCore1284ContractAndAvoidCollisions()
    {
        Assert.Equal(1226652119,GeneticsProfessionIdContract.DeterministicHashCode("StardewGenetics.Base.genetics"));
        var expected=new Dictionary<string,int>(StringComparer.Ordinal)
        {
            ["breeder"]=1526964783,
            ["researcher"]=-1764411210,
            ["selection_expert"]=98770151,
            ["propagation_expert"]=-1858168273,
            ["gene_engineer"]=-1584324335,
            ["geneticist"]=-2099358395
        };
        var plan=GeneticsSkillRegistrationPlan.Build(GeneticsSkillConfig.Default());
        Assert.NotNull(plan);
        Assert.Equal(expected.Count,plan!.Professions.Select(item=>item.VanillaId).Distinct().Count());
        foreach(var pair in expected)
        {
            var profession=plan.ByKey[pair.Key];
            Assert.Equal(pair.Value,profession.VanillaId);
            Assert.Equal(pair.Value,GeneticsProfessionIdContract.ProfessionVanillaId(plan.SkillId,profession.FullId));
            Assert.DoesNotContain(profession.VanillaId,GeneticsSkillRegistrationPlan.ReservedVanillaProfessionIds);
        }
        Assert.Equal(32,GeneticsSkillRegistrationPlan.ReservedVanillaProfessionIds.Count);
        Assert.DoesNotContain(plan.Professions,item=>item.VanillaId is >=0 and <=31);
    }

    [Fact]
    public void RegistrationPreflightAndGateFailClosedWithoutRetryingOrPartiallyRegistering()
    {
        var config=GeneticsSkillConfig.Default();
        Assert.Equal(GeneticsSkillRegistrationOutcome.SkillIdConflict,
            GeneticsSkillRegistrationPlan.Preflight(config,new[]{"stardewgenetics.base.genetics"},_=>false,
                Array.Empty<int>(),out var conflictPlan,out var conflictMessage));
        Assert.Null(conflictPlan);
        Assert.Contains("already registered",conflictMessage,StringComparison.OrdinalIgnoreCase);

        Assert.Equal(GeneticsSkillRegistrationOutcome.QueryKeyConflict,
            GeneticsSkillRegistrationPlan.Preflight(config,Array.Empty<string>(),
                key=>key=="PLAYER_STARDEWGENETICS.BASE.GENETICS_LEVEL",Array.Empty<int>(),
                out var queryPlan,out _));
        Assert.Null(queryPlan);

        Assert.Equal(GeneticsSkillRegistrationOutcome.ProfessionIdCollision,
            GeneticsSkillRegistrationPlan.Preflight(config,Array.Empty<string>(),_=>false,
                new[]{1526964783},out var collisionPlan,out var collisionMessage));
        Assert.Null(collisionPlan);
        Assert.Contains("1526964783",collisionMessage,StringComparison.Ordinal);

        var gate=new GeneticsSkillRegistrationGate();
        Assert.Equal(GeneticsSkillRegistrationState.NotStarted,gate.State);
        Assert.True(gate.TryBegin());
        Assert.Equal(GeneticsSkillRegistrationState.InProgress,gate.State);
        Assert.False(gate.TryBegin());
        gate.Complete(false);
        Assert.Equal(GeneticsSkillRegistrationState.Failed,gate.State);
        Assert.False(gate.TryBegin());
        gate.Complete(true);
        Assert.Equal(GeneticsSkillRegistrationState.Failed,gate.State);

        var registered=new GeneticsSkillRegistrationGate();
        Assert.True(registered.TryBegin());
        registered.Complete(true);
        Assert.Equal(GeneticsSkillRegistrationState.Registered,registered.State);
        Assert.False(registered.TryBegin());
        registered.Complete(false);
        Assert.Equal(GeneticsSkillRegistrationState.Registered,registered.State);

        string adapter=ReadFile("StardewGenetics.Base","Gameplay","SpaceCoreGeneticsSkillAdapter.cs");
        Assert.Equal(1,CountOccurrences(adapter,"Skills.RegisterSkill(skill)"));
        Assert.Contains("if(!gate.TryBegin())",adapter,StringComparison.Ordinal);
        Assert.Contains("GeneticsSkillRegistrationPlan.Preflight",adapter,StringComparison.Ordinal);
        Assert.Contains("GameStateQuery.Exists",adapter,StringComparison.Ordinal);
        Assert.Contains("Skills.GetSkillList",adapter,StringComparison.Ordinal);
        Assert.DoesNotContain("SkillsByName",adapter,StringComparison.Ordinal);
        Assert.DoesNotContain("Skills.AddExperience",adapter,StringComparison.Ordinal);
        Assert.DoesNotContain("AddExperienceForCustomSkill",adapter,StringComparison.Ordinal);
        Assert.Equal(1,CountOccurrences(adapter,"AddCustomSkillExperience("));
        Assert.Contains("TryAddExperienceOnce",adapter,StringComparison.Ordinal);
        string entry=ReadFile("StardewGenetics.Base","ModEntry.cs");
        Assert.Equal(1,CountOccurrences(entry,"skillRegistrar.RegisterOnce("));
        Assert.Contains("GeneticsSkillRegistrationOutcome.Registered",entry,StringComparison.Ordinal);
        Assert.Contains("FailInitialization(",entry,StringComparison.Ordinal);
    }

    [Fact]
    public void SkillIconsAndLocalizationMapToApprovedRegistrationSlots()
    {
        var config=GeneticsSkillConfig.Default();
        var plan=GeneticsSkillRegistrationPlan.Build(config);
        Assert.NotNull(plan);
        using var spriteData=JsonDocument.Parse(File.ReadAllText(
            Path.Combine(B2TestSupport.BaseDirectory(),"assets","sprites","genetics_skill.json")));
        var sprites=spriteData.RootElement.GetProperty("Sprites");
        Assert.Equal(plan!.IconTexture,spriteData.RootElement.GetProperty("Texture").GetString());
        var orderedKeys=new[]{"skill"}.Concat(GeneticsSkillRegistrationPlan.RequiredProfessionOrder).ToArray();
        for(int index=0;index<orderedKeys.Length;index++)
        {
            string key=orderedKeys[index];
            Assert.True(GeneticsSkillSpriteLayout.TryGetTileIndex(key,out int tileIndex));
            Assert.Equal(index,tileIndex);
            Assert.True(GeneticsSkillSpriteLayout.TryGetTileRect(key,out int x,out int y,out int width,out int height));
            Assert.Equal(index*16,x);
            Assert.Equal(0,y);
            Assert.Equal(16,width);
            Assert.Equal(16,height);
            Assert.Equal($"{x},{y},{width},{height}",sprites.GetProperty(key).GetProperty("SourceRect").GetString());
        }
        Assert.False(GeneticsSkillSpriteLayout.TryGetTileIndex("unknown",out _));
        Assert.False(GeneticsSkillSpriteLayout.TryGetTileRect("unknown",out _,out _,out _,out _));
        int minX=int.MaxValue,maxX=int.MinValue,minY=int.MaxValue,maxY=int.MinValue;
        for(int y=0;y<GeneticsSkillSpriteLayout.PageIconSize;y++)
        {
            for(int x=0;x<GeneticsSkillSpriteLayout.PageIconSize;x++)
            {
                GeneticsSkillSpriteLayout.MapPageIconPixel(x,y,out int sourceX,out int sourceY);
                Assert.InRange(sourceX,0,15);
                Assert.InRange(sourceY,0,15);
                minX=Math.Min(minX,sourceX);
                maxX=Math.Max(maxX,sourceX);
                minY=Math.Min(minY,sourceY);
                maxY=Math.Max(maxY,sourceY);
            }
        }
        Assert.Equal(0,minX);
        Assert.Equal(15,maxX);
        Assert.Equal(0,minY);
        Assert.Equal(15,maxY);
        Assert.Throws<ArgumentOutOfRangeException>(()=>GeneticsSkillSpriteLayout.MapPageIconPixel(10,0,out _,out _));
        Assert.Throws<ArgumentOutOfRangeException>(()=>GeneticsSkillSpriteLayout.MapPageIconPixel(0,10,out _,out _));

        string adapter=ReadFile("StardewGenetics.Base","Gameplay","SpaceCoreGeneticsSkillAdapter.cs");
        Assert.Contains("assets/sprites/genetics_skill.png",adapter,StringComparison.Ordinal);
        Assert.Contains("SkillsPageIcon=pageIcon",adapter,StringComparison.Ordinal);
        Assert.Contains("Icon=skillIcon",adapter,StringComparison.Ordinal);
        Assert.DoesNotContain("Mastery",adapter,StringComparison.Ordinal);
        Assert.Contains("localize(nameKey)",adapter,StringComparison.Ordinal);
        Assert.Contains("localize(descriptionKey)",adapter,StringComparison.Ordinal);

        var english=LoadTranslations("default.json");
        var chinese=LoadTranslations("zh.json");
        Assert.Equal("Genetics",english[plan.NameKey]);
        Assert.Equal("遗传学",chinese[plan.NameKey]);
        foreach(var profession in plan.Professions)
        {
            Assert.False(string.IsNullOrWhiteSpace(english[profession.NameKey]));
            Assert.False(string.IsNullOrWhiteSpace(chinese[profession.NameKey]));
            Assert.False(string.IsNullOrWhiteSpace(english[profession.DescriptionKey]));
            Assert.False(string.IsNullOrWhiteSpace(chinese[profession.DescriptionKey]));
            Assert.NotEqual(english[profession.NameKey],chinese[profession.NameKey]);
            Assert.NotEqual(english[profession.DescriptionKey],chinese[profession.DescriptionKey]);
        }
    }

    [Fact]
    public void BreederCostEffectUsesNeutralDefaultsAndBoundedConfiguredMultiplier()
    {
        var neutralEffect=new GeneticsProfessionEffectConfig{TraditionalBreedingCostMultiplier=1.0};
        Assert.Equal(20,GeneticsProfessionEffects.ResolveNurseryFeePerItem(20,neutralEffect,hasBreeder:true));
        Assert.Equal(20,GeneticsProfessionEffects.ResolveNurseryFeePerItem(20,neutralEffect,hasBreeder:false));

        var defaultConfig=GeneticsSkillConfig.Default();
        Assert.Equal(0.75,defaultConfig.Effects.TraditionalBreedingCostMultiplier);
        Assert.Equal(15,GeneticsProfessionEffects.ResolveNurseryFeePerItem(20,defaultConfig.Effects,hasBreeder:true));
        Assert.Equal(20,GeneticsProfessionEffects.ResolveNurseryFeePerItem(20,defaultConfig.Effects,hasBreeder:false));

        var configured=GeneticsSkillConfig.Default();
        configured.Effects.TraditionalBreedingCostMultiplier=0.5;
        Assert.True(configured.Valid());
        Assert.Equal(10,GeneticsProfessionEffects.ResolveNurseryFeePerItem(20,configured.Effects,hasBreeder:true));
        Assert.Equal(20,GeneticsProfessionEffects.ResolveNurseryFeePerItem(20,configured.Effects,hasBreeder:false));
        Assert.Equal(0,GeneticsProfessionEffects.ResolveNurseryFeePerItem(0,configured.Effects,hasBreeder:true));
        Assert.Equal(7,GeneticsProfessionEffects.ResolveNurseryFeePerItem(20,
            new GeneticsProfessionEffectConfig{TraditionalBreedingCostMultiplier=0.33},hasBreeder:true));

        var invalid=GeneticsSkillConfig.Default();
        invalid.Effects.TraditionalBreedingCostMultiplier=0.1;
        Assert.False(invalid.Valid());
        Assert.Equal(20,GeneticsProfessionEffects.ResolveNurseryFeePerItem(20,invalid.Effects,hasBreeder:true));
        Assert.Equal(1.0,GeneticsSkillConfig.Default().Effects.SelectionEfficiencyMultiplier);
        Assert.Equal(1.25,GeneticsSkillConfig.Default().Effects.PropagationEfficiencyMultiplier);
        Assert.Equal(0.8,GeneticsSkillConfig.Default().Effects.NurseryResourceCostMultiplier);
        Assert.Equal(1.0,GeneticsSkillConfig.Default().Effects.ResearchAndDetectionCostMultiplier);
        Assert.Equal(0.75,GeneticsSkillConfig.Default().Effects.GeneEngineeringCostMultiplier);
        Assert.Equal(1.0,GeneticsSkillConfig.Default().Effects.GeneticAnalysisEfficiencyMultiplier);

        string entry=ReadFile("StardewGenetics.Base","ModEntry.cs");
        Assert.Contains("RegisterGameplayPolicies",entry,StringComparison.Ordinal);
        Assert.Contains("GameplayProfessionPolicies.Register",entry,StringComparison.Ordinal);
        Assert.Contains("HasActiveProfession(key)",entry,StringComparison.Ordinal);
        string runtime=ReadFile("StardewGenetics.Base","BreedingRuntime.cs");
        Assert.Contains("PreviewGameplayOperation",runtime,StringComparison.Ordinal);
        Assert.Contains("policyQuoteProvider",runtime,StringComparison.Ordinal);
        string viewModels=ReadFile("StardewGenetics.Base","Gameplay","BreedingViewModels.cs");
        Assert.Contains("FeePerItem:q.GoldBasePerUnit",viewModels,StringComparison.Ordinal);
        Assert.Contains("ExpectedGoldCost=q.GoldCost",viewModels,StringComparison.Ordinal);
        Assert.Contains("policyQuoteProvider",viewModels,StringComparison.Ordinal);
    }

    private static int CountOccurrences(string text,string value)
    {
        int count=0;
        int index=0;
        while((index=text.IndexOf(value,index,StringComparison.Ordinal))>=0)
        {
            count++;
            index+=value.Length;
        }
        return count;
    }
}
