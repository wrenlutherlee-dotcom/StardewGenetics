using System.Text.Json;
using System.Xml.Linq;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Base.Tests;

public sealed class BaseArchitectureTests
{
    private static string RepoRoot()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null)
        {
            if(File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))return directory.FullName;
            directory=directory.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    private static string ReadFile(params string[] relativeParts)=>
        File.ReadAllText(Path.Combine(new[]{RepoRoot()}.Concat(relativeParts).ToArray()));

    private static XDocument ReadXml(params string[] relativeParts)=>XDocument.Parse(ReadFile(relativeParts));

    private static string Property(XDocument project,string name)=>
        project.Descendants("PropertyGroup").Elements(name).FirstOrDefault()?.Value??string.Empty;

    [Fact]
    public void BaseManifestMatchesProjectConfiguration()
    {
        var root=RepoRoot();
        var manifestPath=Path.Combine(root,"StardewGenetics.Base","manifest.json");
        var manifestText=File.ReadAllText(manifestPath);
        using var manifest=JsonDocument.Parse(manifestText);
        var rootElement=manifest.RootElement;
        var project=ReadXml("StardewGenetics.Base","StardewGenetics.Base.csproj");

        Assert.Equal("StardewGenetics.Base",rootElement.GetProperty("UniqueID").GetString());
        Assert.Equal("StardewGenetics.Base",Property(project,"AssemblyName"));
        Assert.Equal(Property(project,"AssemblyName")+".dll",rootElement.GetProperty("EntryDll").GetString());
        Assert.Equal("4.0.0",rootElement.GetProperty("MinimumApiVersion").GetString());
        Assert.False(string.IsNullOrWhiteSpace(rootElement.GetProperty("Name").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(rootElement.GetProperty("Author").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(rootElement.GetProperty("Version").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(rootElement.GetProperty("Description").GetString()));
        Assert.False(rootElement.TryGetProperty("UpdateKeys",out _));

        var dependencies=rootElement.GetProperty("Dependencies").EnumerateArray().ToArray();
        Assert.Equal(3,dependencies.Length);
        var host=Assert.Single(dependencies,dependency=>dependency.GetProperty("UniqueID").GetString()=="StardewGenetics.Host");
        Assert.True(host.GetProperty("IsRequired").GetBoolean());
        var stardewUi=Assert.Single(dependencies,dependency=>
            dependency.GetProperty("UniqueID").GetString()=="focustense.StardewUI");
        Assert.True(stardewUi.GetProperty("IsRequired").GetBoolean());
        Assert.Equal("0.6.4-unofficial-mushymato.1",stardewUi.GetProperty("MinimumVersion").GetString());
        var spaceCore=Assert.Single(dependencies,dependency=>
            dependency.GetProperty("UniqueID").GetString()=="spacechase0.SpaceCore");
        Assert.True(spaceCore.GetProperty("IsRequired").GetBoolean());
        Assert.Equal("1.28.4",spaceCore.GetProperty("MinimumVersion").GetString());
        Assert.DoesNotContain("StardewGenetics.Core",manifestText,StringComparison.Ordinal);
        Assert.DoesNotContain("Pathoschild.ContentPatcher",manifestText,StringComparison.Ordinal);
        Assert.DoesNotContain("GenericModConfigMenu",manifestText,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Automate",manifestText,StringComparison.OrdinalIgnoreCase);

        Assert.Equal("net6.0",Property(project,"TargetFramework"));
        Assert.Equal("enable",Property(project,"ImplicitUsings"));
        Assert.Equal("enable",Property(project,"Nullable"));
        Assert.Equal("false",Property(project,"EnableModDeploy"));
        Assert.Equal("false",Property(project,"EnableModZip"));
        Assert.Equal("true",Property(project,"EnableHarmony"));

        var package=Assert.Single(project.Descendants("PackageReference").ToArray());
        Assert.Equal("Pathoschild.Stardew.ModBuildConfig",package.Attribute("Include")?.Value);
        Assert.Equal("4.4.0",package.Attribute("Version")?.Value);

        var references=project.Descendants("ProjectReference").ToArray();
        Assert.Equal(2,references.Length);
        var core=Assert.Single(references,reference=>
            reference.Attribute("Include")?.Value.Contains("StardewGenetics.Core/StardewGenetics.Core.csproj",StringComparison.Ordinal)==true);
        var hostReference=Assert.Single(references,reference=>
            reference.Attribute("Include")?.Value.Contains("StardewGenetics.Host/StardewGenetics.Host.csproj",StringComparison.Ordinal)==true);
        Assert.Equal("false",core.Attribute("Private")?.Value);
        Assert.Equal("false",hostReference.Attribute("Private")?.Value);
        Assert.Contains("IncludeLegacyReference=false",core.Attribute("AdditionalProperties")?.Value,StringComparison.Ordinal);
        var assemblyReferences=project.Descendants("Reference").ToArray();
        var spaceCoreReference=Assert.Single(assemblyReferences);
        Assert.Equal("SpaceCore",spaceCoreReference.Attribute("Include")?.Value);
        var hintPath=Assert.Single(spaceCoreReference.Descendants("HintPath"));
        Assert.Equal("$(SpaceCorePath)\\SpaceCore.dll",hintPath.Value);
        Assert.Equal("false",spaceCoreReference.Descendants("Private").Single().Value);
        Assert.Equal("false",spaceCoreReference.Descendants("SpecificVersion").Single().Value);
        Assert.Equal("$(GamePath)\\Mods\\SpaceCore",Property(project,"SpaceCorePath"));
        Assert.Contains("ValidateSpaceCoreReference",ReadFile("StardewGenetics.Base","StardewGenetics.Base.csproj"),StringComparison.Ordinal);
        Assert.DoesNotContain("C:\\",ReadFile("StardewGenetics.Base","StardewGenetics.Base.csproj"),StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("storygames",ReadFile("StardewGenetics.Base","StardewGenetics.Base.csproj"),StringComparison.OrdinalIgnoreCase);

        foreach(var relativeAsset in new[]
                {
                    "manifest.json","assets/genetics.json","assets/default_crop_templates.json","assets/founder_sources.json",
                    "assets/views/GeneticsBrowser.sml",
                    "assets/views/Codex.sml","assets/views/MaterialDetail.sml","assets/views/GeneBank.sml",
                    "assets/sprites/codex.png","assets/sprites/codex.json",
                    "assets/sprites/genetics_skill.png","assets/sprites/genetics_skill.json",
                    "i18n/default.json","i18n/zh.json"
                })
        {
            var item=Assert.Single(project.Descendants("None"),
                existing=>existing.Attribute("Update")?.Value==relativeAsset);
            Assert.Equal("PreserveNewest",item.Attribute("CopyToOutputDirectory")?.Value);
            Assert.True(File.Exists(Path.Combine(new[]{root,"StardewGenetics.Base"}.Concat(relativeAsset.Split('/')).ToArray())));
        }

        var baseProjectText=ReadFile("StardewGenetics.Base","StardewGenetics.Base.csproj");
        foreach(var forbidden in new[]
                {
                    "Content Patcher","StardewUI.dll","GenericModConfigMenu","GMCM","Automate"
                })
        {
            Assert.DoesNotContain(forbidden,baseProjectText,StringComparison.OrdinalIgnoreCase);
        }
        Assert.Contains("SpaceCore",baseProjectText,StringComparison.Ordinal);
        var contract=ReadFile("StardewGenetics.Base","Ui","IViewEngine.cs");
        Assert.Contains("interface IViewEngine",contract,StringComparison.Ordinal);
        Assert.Contains("CreateMenuControllerFromAsset",contract,StringComparison.Ordinal);
        Assert.Contains("RegisterViews",contract,StringComparison.Ordinal);
        Assert.Contains("PreloadAssets",contract,StringComparison.Ordinal);
        Assert.Contains("MIT License",contract,StringComparison.Ordinal);
        Assert.Contains("StardewUI Continued",contract,StringComparison.Ordinal);
        Assert.DoesNotContain("IViewEngine",baseProjectText,StringComparison.Ordinal);
    }

    [Fact]
    public void PackagingExcludesThirdPartyAssembliesAndCoreHostRemainIndependent()
    {
        var script=ReadFile("scripts","package-dev.ps1");
        foreach(var forbidden in new[]
                {
                    "SpaceCore.dll","StardewUI.dll","ContentPatcher.dll","GenericModConfigMenu.dll",
                    "StardewValley.dll","StardewModdingAPI.dll","0Harmony.dll"
                })
        {
            Assert.Contains("'"+forbidden+"'",script,StringComparison.Ordinal);
        }
        var baseProject=ReadFile("StardewGenetics.Base","StardewGenetics.Base.csproj");
        Assert.Contains("SpaceCore.dll",baseProject,StringComparison.Ordinal);
        Assert.Contains("<Private>false</Private>",baseProject,StringComparison.Ordinal);
        var coreProject=ReadFile("StardewGenetics.Core","StardewGenetics.Core.csproj");
        var hostProject=ReadFile("StardewGenetics.Host","StardewGenetics.Host.csproj");
        foreach(var project in new[]{coreProject,hostProject})
        {
            Assert.DoesNotContain("SpaceCore",project,StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("StardewUI",project,StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("StardewGenetics.Base",project,StringComparison.Ordinal);
        }
    }

    [Fact]
    public void BaseUiIsolatesPerScreenStateAndDocumentsStardewUiCompatibilityDiagnostics()
    {
        var ui=ReadFile("StardewGenetics.Base","Ui","GeneticsBrowserUi.cs");
        Assert.Contains("PerScreen<",ui,StringComparison.Ordinal);
        Assert.DoesNotContain("private IMenuController? activeController;",ui,StringComparison.Ordinal);
        Assert.Contains("StardewUiMinimumVersion=\"0.6.4-unofficial-mushymato.1\"",ui,StringComparison.Ordinal);
        Assert.Contains("Nexus Mods 43861",ui,StringComparison.Ordinal);
        Assert.Contains("original StardewUI shares the same Mod ID",ui,StringComparison.Ordinal);
        Assert.Contains("DescribeLoadedStardewUi",ui,StringComparison.Ordinal);
        var contract=ReadFile("StardewGenetics.Base","Ui","IViewEngine.cs");
        Assert.Contains("void EnableCloseButton",contract,StringComparison.Ordinal);
        Assert.Contains("event Action Closed",contract,StringComparison.Ordinal);
        Assert.Contains("void Close();",contract,StringComparison.Ordinal);
        Assert.Contains("IMenuController : IDisposable",contract,StringComparison.Ordinal);
    }

    [Fact]
    public void ProductionProjectsDoNotDependOnBaseInReverseDirection()
    {
        var coreProject=ReadFile("StardewGenetics.Core","StardewGenetics.Core.csproj");
        var hostProject=ReadFile("StardewGenetics.Host","StardewGenetics.Host.csproj");
        var hostManifest=ReadFile("StardewGenetics.Host","manifest.json");
        var baseProject=ReadFile("StardewGenetics.Base","StardewGenetics.Base.csproj");

        Assert.DoesNotContain("StardewGenetics.Base",coreProject,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewGenetics.Base",hostProject,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewGenetics.Base",hostManifest,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewGenetics.Host",coreProject,StringComparison.Ordinal);

        var coreReferences=typeof(GeneticsCore).Assembly.GetReferencedAssemblies()
            .Select(reference=>reference.Name??string.Empty).ToArray();
        Assert.DoesNotContain(coreReferences,name=>
            name.Equals("StardewGenetics.Base",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(coreReferences,name=>
            name.Equals("StardewGenetics.Host",StringComparison.OrdinalIgnoreCase));

        Assert.DoesNotContain("StardewGenetics/StardewGenetics.csproj",baseProject,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewGenetics.Tests",baseProject,StringComparison.Ordinal);

        var productionTestsProject=ReadFile("StardewGenetics.Core","Tests","Production","StardewGenetics.Production.Tests.csproj");
        var coreTestsProject=ReadFile("StardewGenetics.Core","Tests","StardewGenetics.Core.Tests.csproj");
        Assert.DoesNotContain("StardewGenetics.Base",productionTestsProject,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewGenetics.Base",coreTestsProject,StringComparison.Ordinal);

        var solutionPath=Path.Combine(RepoRoot(),"StardewGenetics.sln");
        Assert.True(File.Exists(solutionPath));
        var solution=File.ReadAllText(solutionPath);
        Assert.Contains("StardewGenetics.Base",solution,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewGenetics\\StardewGenetics.csproj",solution,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewGenetics.Tests",solution,StringComparison.Ordinal);
    }

    [Fact]
    public void BaseSourcesExcludeLegacyEngine()
    {
        var baseDirectory=Path.Combine(RepoRoot(),"StardewGenetics.Base");
        var productionSources=Directory.GetFiles(baseDirectory,"*.cs",SearchOption.AllDirectories)
            .Where(path=>!path.Contains(Path.Combine("Tests",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("bin",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("obj",string.Empty),StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(productionSources);
        foreach(var source in productionSources)
        {
            var text=File.ReadAllText(source);
            foreach(var legacy in new[]
                    {
                        "GeneticsService","GeneEditingService","GeneticKernelAdapter","LineageOperations"
                    })
            {
                Assert.DoesNotContain(legacy,text,StringComparison.Ordinal);
            }
            bool spaceCoreAdapter=source.EndsWith(Path.Combine("Gameplay","SpaceCoreGeneticsSkillAdapter.cs"),
                StringComparison.Ordinal);
            bool gmcmAdapter=source.EndsWith(Path.Combine("GmcmConfigIntegration.cs"),
                StringComparison.Ordinal);
            if(gmcmAdapter)
            {
                Assert.Contains("namespace StardewGenetics.Base;",text,StringComparison.Ordinal);
                Assert.Contains("public interface IGenericModConfigMenuApi",text,StringComparison.Ordinal);
                Assert.Contains("ApiModId=\"spacechase0.GenericModConfigMenu\"",text,StringComparison.Ordinal);
                Assert.Contains("helper.ModRegistry.Get(ApiModId)==null",text,StringComparison.Ordinal);
                Assert.Contains("helper.ModRegistry.GetApi<IGenericModConfigMenuApi>(ApiModId)",text,StringComparison.Ordinal);
                Assert.Contains("helper.WriteConfig(config)",text,StringComparison.Ordinal);
                Assert.Contains("config.Normalize();",text,StringComparison.Ordinal);
                Assert.Contains("ResetExposedPreferences",text,StringComparison.Ordinal);
                Assert.Contains("AddSectionTitle(",text,StringComparison.Ordinal);
                Assert.Contains("AddKeybind(",text,StringComparison.Ordinal);
                Assert.Contains("AddBoolOption(",text,StringComparison.Ordinal);
                Assert.Contains("AddTextOption(",text,StringComparison.Ordinal);
                Assert.Contains("OnFieldChanged(",text,StringComparison.Ordinal);
                Assert.Contains("TryChangeDifficulty(",text,StringComparison.Ordinal);
                foreach(var forbidden in new[]
                        {
                            "using GenericModConfigMenu","GenericModConfigMenu.Framework","HarmonyLib",
                            "EnableDeveloperDiagnostics","MaxTastingRecordsPerPlayer","AddNumberOption",
                            "File.WriteAllText","File.ReadAllText","JsonSerializer","SubmitOperation",
                            "SubmitGeneBankOperation","GeneticsService","ContentPatcher","Automate","using SpaceCore"
                        })
                    Assert.DoesNotContain(forbidden,text,StringComparison.OrdinalIgnoreCase);
                var bindings=ReadFile("StardewGenetics.Base","Gameplay","GmcmConfigBindings.cs");
                Assert.Contains("FieldResearchDifficulty",bindings,StringComparison.Ordinal);
                Assert.Contains("TryParseDifficulty",bindings,StringComparison.Ordinal);
                var configModel=ReadFile("StardewGenetics.Base","BaseConfig.cs");
                Assert.DoesNotContain("Difficulty",configModel,StringComparison.OrdinalIgnoreCase);
            }
            if(!spaceCoreAdapter&&!gmcmAdapter)
            {
                foreach(var unusedFramework in new[]
                        {
                            "GenericModConfigMenu","spaceshase0","Automate",
                            "Pathoschild.ContentPatcher","ContentPatcher",
                            "using SpaceCore","Skills.RegisterSkill","Skills.Skill","SpaceCore."
                        })
                {
                    Assert.DoesNotContain(unusedFramework,text,StringComparison.OrdinalIgnoreCase);
                }
                foreach(var forbiddenCall in new[]
                        {
                            "AddCustomSkillExperience","Skills.AddExperience","AddExperienceForCustomSkill"
                        })
                    Assert.DoesNotContain(forbiddenCall,text,StringComparison.Ordinal);
            }
            else if(spaceCoreAdapter)
            {
                Assert.Contains("using SpaceCore;",text,StringComparison.Ordinal);
                Assert.Contains("Skills.RegisterSkill(",text,StringComparison.Ordinal);
                Assert.Contains("Skills.Skill",text,StringComparison.Ordinal);
                Assert.Equal(1,text.Split("AddCustomSkillExperience(",StringSplitOptions.None).Length-1);
                Assert.Contains("ISkillExperienceGateway.TryAddExperienceOnce",text,StringComparison.Ordinal);
                foreach(var forbidden in new[]
                        {
                            "GenericModConfigMenu","ContentPatcher","Automate","AddExperienceForCustomSkill",
                            "Skills.AddExperience","SkillsByName"
                        })
                    Assert.DoesNotContain(forbidden,text,StringComparison.OrdinalIgnoreCase);
            }
            bool allowedHarmonyPatch=source.EndsWith(Path.Combine("Ui","SmapiTooltipHook.cs"),StringComparison.Ordinal)||
                source.EndsWith(Path.Combine("Ui","TooltipLayoutHook.cs"),StringComparison.Ordinal)||
                source.EndsWith(Path.Combine("SmapiTastingHook.cs"),StringComparison.Ordinal)||
                source.EndsWith(Path.Combine("SmapiGiftPreferenceHook.cs"),StringComparison.Ordinal)||
                source.EndsWith(Path.Combine("SmapiTastingRuntimeProbe.cs"),StringComparison.Ordinal)||
                source.EndsWith(Path.Combine("SmapiCommissionHook.cs"),StringComparison.Ordinal);
            if(!allowedHarmonyPatch)
                Assert.DoesNotContain("HarmonyLib",text,StringComparison.Ordinal);
        }
        var stackProbe=ReadFile("StardewGenetics.Base","SmapiTastingRuntimeProbe.cs");
        Assert.Contains("HarmonyLib",stackProbe,StringComparison.Ordinal);
        Assert.Contains("Harmony.GetPatchInfo",stackProbe,StringComparison.Ordinal);
        Assert.Contains("nameof(Item.canStackWith)",stackProbe,StringComparison.Ordinal);
        Assert.Contains("TastingStackCompatibilityProbe.CanConfirmStaticContract",stackProbe,StringComparison.Ordinal);
        Assert.Contains("CreateUnboundClone",stackProbe,StringComparison.Ordinal);
        Assert.Contains("ForeignPatchOwners",stackProbe,StringComparison.Ordinal);
        foreach(var forbiddenProbeMutation in new[]
                {
                    "eatObject","reduceActiveItemByOne","applyBuff","stamina","health","Items[","modData[",
                    "WriteSaveData","SubmitOperation","SubmitGeneBankOperation","Payload("
                })
            Assert.DoesNotContain(forbiddenProbeMutation,stackProbe,StringComparison.Ordinal);
        var tastingHook=ReadFile("StardewGenetics.Base","SmapiTastingHook.cs");
        Assert.Contains("HarmonyLib",tastingHook,StringComparison.Ordinal);
        Assert.Contains("Priority.First",tastingHook,StringComparison.Ordinal);
        Assert.Contains("nameof(Farmer.eatHeldObject)",tastingHook,StringComparison.Ordinal);
        Assert.Contains("nameof(Farmer.doneEating)",tastingHook,StringComparison.Ordinal);
        Assert.Contains("OnEatingCallReturned",tastingHook,StringComparison.Ordinal);
        Assert.Contains("OnEatingCompleted",tastingHook,StringComparison.Ordinal);
        foreach(var forbiddenMutation in new[]
                {
                    "eatObject","reduceActiveItemByOne","applyBuff","stamina","health","Items[","modData[",
                    "WriteSaveData","SubmitOperation","SubmitGeneBankOperation","Payload("
                })
            Assert.DoesNotContain(forbiddenMutation,tastingHook,StringComparison.Ordinal);
        var tooltipHook=ReadFile("StardewGenetics.Base","Ui","SmapiTooltipHook.cs");
        Assert.Contains("HarmonyLib",tooltipHook,StringComparison.Ordinal);
        Assert.Contains("drawHoverText",tooltipHook,StringComparison.Ordinal);
        Assert.Contains("method.Name!=\"drawHoverText\"",tooltipHook,StringComparison.Ordinal);
        Assert.DoesNotContain("harmony.Patch(method,postfix",tooltipHook,StringComparison.Ordinal);
        Assert.DoesNotContain("DescriptionPostfix",tooltipHook,StringComparison.Ordinal);
        Assert.DoesNotContain("__args",tooltipHook,StringComparison.Ordinal);
        Assert.DoesNotContain("__state",tooltipHook,StringComparison.Ordinal);
        Assert.Contains("HoverPrefix(ref StringBuilder text,Item? hoveredItem)",tooltipHook,StringComparison.Ordinal);
        Assert.Contains("text=new StringBuilder(combined);",tooltipHook,StringComparison.Ordinal);
        Assert.DoesNotContain("summaryModifier",tooltipHook,StringComparison.Ordinal);
        Assert.DoesNotContain("SubmitOperation",tooltipHook,StringComparison.Ordinal);
        Assert.DoesNotContain("SubmitGeneBankOperation",tooltipHook,StringComparison.Ordinal);
        Assert.DoesNotContain("TryPlant",tooltipHook,StringComparison.Ordinal);
        var codexView=ReadFile("StardewGenetics.Base","assets","views","Codex.sml");
        Assert.Contains("text={<>SearchText}",codexView,StringComparison.Ordinal);
        Assert.Contains("*repeat={Entries}",codexView,StringComparison.Ordinal);
        Assert.Contains("click=|^SelectEntry(this)|",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("*if={ShowDifficultyControls}",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("*repeat={DifficultyOptions}",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("click=|^SelectDifficulty(this)|",codexView,StringComparison.Ordinal);
        Assert.Contains("text={CurrentDifficultyName}",codexView,StringComparison.Ordinal);
        Assert.Contains("text={DifficultyNote}",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("CurrentDifficultyDescription",codexView,StringComparison.Ordinal);
        Assert.Contains("SelectedSections",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("ToggleTooltips",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("ToggleInspectHints",codexView,StringComparison.Ordinal);
        var detailView=ReadFile("StardewGenetics.Base","assets","views","MaterialDetail.sml");
        Assert.Contains("*repeat={Sections}",detailView,StringComparison.Ordinal);
        Assert.Contains("text={StatusLabel}",detailView,StringComparison.Ordinal);
        Assert.Contains("*!if={HasSections}",detailView,StringComparison.Ordinal);

        var uiSources=Directory.GetFiles(Path.Combine(baseDirectory,"Ui"),"*.cs",SearchOption.AllDirectories)
            .Where(path=>!path.EndsWith("IViewEngine.cs",StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(uiSources);
        foreach(var source in uiSources)
        {
            var text=File.ReadAllText(source);
            foreach(var sample in new[]
                    {
                        "StardewGenetics.Base.species.crop.parsnip","StardewGenetics.Base.species.crop.potato",
                        "sample_vigor","(O)472","(O)475","(O)24","(O)192"
                    })
            {
                Assert.DoesNotContain(sample,text,StringComparison.Ordinal);
            }
            Assert.DoesNotContain("SubmitOperation",text,StringComparison.Ordinal);
            Assert.DoesNotContain("IGeneticsOperations",text,StringComparison.Ordinal);
            Assert.DoesNotContain("RegisterStartup",text,StringComparison.Ordinal);
        }

        var view=ReadFile("StardewGenetics.Base","assets","views","GeneticsBrowser.sml");
        Assert.Contains("*repeat={Species}",view,StringComparison.Ordinal);
        Assert.Contains("click=|^SelectSpecies(Id)|",view,StringComparison.Ordinal);
        Assert.Contains("SelectedSections",view,StringComparison.Ordinal);
        Assert.Contains("<scrollable",view,StringComparison.Ordinal);
        Assert.Contains("*if={IsEmpty}",view,StringComparison.Ordinal);
        Assert.Contains("%[",view,StringComparison.Ordinal);
        Assert.Contains("scrollbar-margin=",view,StringComparison.Ordinal);
    }
}
