using System.Text.Json;
using System.Xml.Linq;

namespace StardewGenetics.Base.Tests;

public sealed class B05PackagingTests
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

    private static string Property(XDocument project,string name)=>
        project.Descendants("PropertyGroup").Elements(name).FirstOrDefault()?.Value??string.Empty;

    [Fact]
    public void HostManifestAndProjectMatchPackageDistribution()
    {
        var root=RepoRoot();
        using var manifest=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"StardewGenetics.Host","manifest.json")));
        var rootElement=manifest.RootElement;
        var hostProject=ReadXml("StardewGenetics.Host","StardewGenetics.Host.csproj");

        Assert.Equal("StardewGenetics.Host",rootElement.GetProperty("UniqueID").GetString());
        Assert.Equal(Property(hostProject,"Version"),rootElement.GetProperty("Version").GetString());
        Assert.Equal(Property(hostProject,"AssemblyName")+".dll",rootElement.GetProperty("EntryDll").GetString());
        Assert.Equal("4.0.0",rootElement.GetProperty("MinimumApiVersion").GetString());
        Assert.False(string.IsNullOrWhiteSpace(rootElement.GetProperty("Name").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(rootElement.GetProperty("Author").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(rootElement.GetProperty("Version").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(rootElement.GetProperty("Description").GetString()));
        Assert.False(rootElement.TryGetProperty("Dependencies",out _));
        Assert.False(rootElement.TryGetProperty("UpdateKeys",out _));

        using var baseManifest=JsonDocument.Parse(ReadFile("StardewGenetics.Base","manifest.json"));
        var baseProject=ReadXml("StardewGenetics.Base","StardewGenetics.Base.csproj");
        Assert.Equal(rootElement.GetProperty("Version").GetString(),
            baseManifest.RootElement.GetProperty("Version").GetString());
        Assert.Equal(rootElement.GetProperty("Version").GetString(),Property(baseProject,"Version"));

        Assert.Equal("net6.0",Property(hostProject,"TargetFramework"));
        Assert.Equal("false",Property(hostProject,"EnableModDeploy"));
        Assert.Equal("false",Property(hostProject,"EnableModZip"));
        Assert.Equal("true",Property(hostProject,"EnableHarmony"));

        var package=Assert.Single(hostProject.Descendants("PackageReference").ToArray());
        Assert.Equal("Pathoschild.Stardew.ModBuildConfig",package.Attribute("Include")?.Value);
        Assert.Equal("4.4.0",package.Attribute("Version")?.Value);

        var references=hostProject.Descendants("ProjectReference").ToArray();
        var core=Assert.Single(references,reference=>
            reference.Attribute("Include")?.Value.Contains("StardewGenetics.Core/StardewGenetics.Core.csproj",StringComparison.Ordinal)==true);
        Assert.Contains("IncludeLegacyReference=false",core.Attribute("AdditionalProperties")?.Value,StringComparison.Ordinal);
        Assert.NotEqual("false",core.Attribute("Private")?.Value);
        Assert.Empty(hostProject.Descendants("Reference").ToArray());
        Assert.Empty(hostProject.Descendants("HintPath").ToArray());

        var hostProjectText=ReadFile("StardewGenetics.Host","StardewGenetics.Host.csproj");
        var hostManifestText=ReadFile("StardewGenetics.Host","manifest.json");
        Assert.DoesNotContain("StardewGenetics.Base",hostProjectText,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewGenetics.Base",hostManifestText,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewGenetics/StardewGenetics.csproj",hostProjectText,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewGenetics.Tests",hostProjectText,StringComparison.Ordinal);
    }

    [Fact]
    public void DevelopmentPackageScriptDefinesMinimalUnifiedLayout()
    {
        var script=ReadFile("scripts","package-dev.ps1");
        Assert.Contains("StardewGenetics.sln",script,StringComparison.Ordinal);
        Assert.Contains("-t:Rebuild",script,StringComparison.Ordinal);
        Assert.Contains("-p:IncludeLegacyReference=false",script,StringComparison.Ordinal);
        Assert.Contains("-p:EnableModDeploy=false",script,StringComparison.Ordinal);
        Assert.Contains("-p:EnableModZip=false",script,StringComparison.Ordinal);
        Assert.DoesNotContain("EnableModDeploy=true",script,StringComparison.Ordinal);
        Assert.DoesNotContain("EnableModZip=true",script,StringComparison.Ordinal);
        // Build paths may be supplied by the caller, but must never bind to a developer's machine.
        Assert.Contains("$env:GamePath",script,StringComparison.Ordinal);
        Assert.Contains("$env:SpaceCorePath",script,StringComparison.Ordinal);
        Assert.Contains("-p:GamePath=$GamePath",script,StringComparison.Ordinal);
        Assert.Contains("-p:SpaceCorePath=$SpaceCorePath",script,StringComparison.Ordinal);
        Assert.DoesNotMatch(@"(?i)\b[a-z]:[\\/]",script);
        var batch=ReadFile("package.bat");
        Assert.Contains("-GamePath \"%~1\"",batch,StringComparison.Ordinal);
        Assert.Contains("-SpaceCorePath \"%~2\"",batch,StringComparison.Ordinal);
        Assert.Contains("-Interactive",batch,StringComparison.Ordinal);
        Assert.Contains("Resolve-GameDirectory",script,StringComparison.Ordinal);
        Assert.Contains("Stardew Valley.dll",script,StringComparison.Ordinal);
        Assert.Contains("StardewModdingAPI.dll",script,StringComparison.Ordinal);
        Assert.Contains("libraryfolders.vdf",script,StringComparison.Ordinal);
        Assert.Contains("Resolve-SpaceCoreDirectory",script,StringComparison.Ordinal);
        Assert.Contains("SpaceCore.dll",script,StringComparison.Ordinal);
        Assert.Contains(".packaging.local.json",script,StringComparison.Ordinal);
        Assert.Contains("/.packaging.local.json",ReadFile(".gitignore"),StringComparison.Ordinal);
        Assert.Contains("if ($ValidatePathsOnly)",script,StringComparison.Ordinal);
        Assert.True(script.IndexOf("if ($ValidatePathsOnly)",StringComparison.Ordinal)<
            script.IndexOf("& dotnet build",StringComparison.Ordinal));
        Assert.DoesNotMatch(@"(?i)\b[a-z]:[\\/]",batch);
        Assert.DoesNotContain("StardewGenetics/StardewGenetics.csproj",script,StringComparison.Ordinal);
        Assert.DoesNotContain("StardewGenetics.Tests",script,StringComparison.Ordinal);

        foreach(var required in new[]
                {
                    "StardewGenetics.Host.dll","StardewGenetics.Core.dll","StardewGenetics.Host.deps.json",
                    "StardewGenetics.Base.dll","StardewGenetics.Base.deps.json",
                    "assets/genetics.json","assets/default_crop_templates.json","assets/founder_sources.json","assets/views/GeneticsBrowser.sml",
                    "assets/views/GeneBank.sml","i18n/default.json","i18n/zh.json","StardewGenetics.Dev"
                })
        {
            Assert.Contains(required,script,StringComparison.Ordinal);
        }
        Assert.Contains("'StardewGenetics.Host'",script,StringComparison.Ordinal);
        Assert.Contains("'StardewGenetics.Base'",script,StringComparison.Ordinal);
        Assert.Contains("'out'",script,StringComparison.Ordinal);
        Assert.Contains("out/",ReadFile(".gitignore"),StringComparison.Ordinal);
    }

    private static XDocument ReadXml(params string[] relativeParts)=>XDocument.Parse(ReadFile(relativeParts));
}
