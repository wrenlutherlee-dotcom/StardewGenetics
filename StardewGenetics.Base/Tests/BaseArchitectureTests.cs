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

        var dependency=Assert.Single(rootElement.GetProperty("Dependencies").EnumerateArray().ToArray());
        Assert.Equal("StardewGenetics.Host",dependency.GetProperty("UniqueID").GetString());
        Assert.True(dependency.GetProperty("IsRequired").GetBoolean());

        Assert.Equal("net6.0",Property(project,"TargetFramework"));
        Assert.Equal("enable",Property(project,"ImplicitUsings"));
        Assert.Equal("enable",Property(project,"Nullable"));
        Assert.Equal("false",Property(project,"EnableModDeploy"));
        Assert.Equal("false",Property(project,"EnableModZip"));
        Assert.Equal(string.Empty,Property(project,"EnableHarmony"));

        var package=Assert.Single(project.Descendants("PackageReference").ToArray());
        Assert.Equal("Pathoschild.Stardew.ModBuildConfig",package.Attribute("Include")?.Value);
        Assert.Equal("4.4.0",package.Attribute("Version")?.Value);

        var references=project.Descendants("ProjectReference").ToArray();
        Assert.Equal(2,references.Length);
        var core=Assert.Single(references,reference=>
            reference.Attribute("Include")?.Value.Contains("StardewGenetics.Core/StardewGenetics.Core.csproj",StringComparison.Ordinal)==true);
        var host=Assert.Single(references,reference=>
            reference.Attribute("Include")?.Value.Contains("StardewGenetics.Host/StardewGenetics.Host.csproj",StringComparison.Ordinal)==true);
        Assert.Equal("false",core.Attribute("Private")?.Value);
        Assert.Equal("false",host.Attribute("Private")?.Value);
        Assert.Contains("IncludeLegacyReference=false",core.Attribute("AdditionalProperties")?.Value,StringComparison.Ordinal);

        var manifestItem=Assert.Single(project.Descendants("None"),
            item=>item.Attribute("Update")?.Value=="manifest.json");
        Assert.Equal("PreserveNewest",manifestItem.Attribute("CopyToOutputDirectory")?.Value);
        var assetItem=Assert.Single(project.Descendants("None"),
            item=>item.Attribute("Update")?.Value=="assets/genetics.json");
        Assert.Equal("PreserveNewest",assetItem.Attribute("CopyToOutputDirectory")?.Value);
        Assert.True(File.Exists(Path.Combine(root,"StardewGenetics.Base","assets","genetics.json")));

        foreach(var forbidden in new[]
                {
                    "Content Patcher","StardewUI","SpaceCore","GenericModConfigMenu","GMCM","Automate",
                    "StardewGenetics.Core\""
                })
        {
            Assert.DoesNotContain(forbidden,manifestText,StringComparison.OrdinalIgnoreCase);
        }
        foreach(var forbidden in new[]
                {
                    "Content Patcher","StardewUI","SpaceCore","GenericModConfigMenu","GMCM","Automate","Harmony"
                })
        {
            Assert.DoesNotContain(forbidden,ReadFile("StardewGenetics.Base","StardewGenetics.Base.csproj"),
                StringComparison.OrdinalIgnoreCase);
        }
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
        }
    }
}
