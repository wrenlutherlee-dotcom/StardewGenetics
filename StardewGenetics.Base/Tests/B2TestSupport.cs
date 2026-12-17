using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

internal static class B2TestSupport
{
    private static readonly JsonSerializerOptions AssetJsonOptions=new()
    {
        PropertyNameCaseInsensitive=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    internal static string RepoRoot()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null)
        {
            if(File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))return directory.FullName;
            directory=directory.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    internal static string BaseDirectory()=>Path.Combine(RepoRoot(),"StardewGenetics.Base");

    internal static string OfficialJson()=>
        File.ReadAllText(Path.Combine(BaseDirectory(),"assets","genetics.json"));

    internal static string PackJson(GeneticContentPack pack)=>JsonSerializer.Serialize(pack,AssetJsonOptions);

    internal static (GeneticsCore Core,GeneticsCatalog Catalog) LoadOfficial()
    {
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(BaseOfficialContent.OwnerId,OfficialJson())});
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        Assert.True(HostEffectContracts.Register(core));
        core.FreezeRules();
        return (core,core.Query.GetCatalog());
    }

    internal static Func<string,string?> FileTranslator(string fileName)
    {
        var path=Path.Combine(BaseDirectory(),"i18n",fileName);
        using var document=JsonDocument.Parse(File.ReadAllText(path));
        var values=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var property in document.RootElement.EnumerateObject())
            values[property.Name]=property.Value.GetString()??string.Empty;
        return key=>values.TryGetValue(key,out var value)?value:null;
    }

    internal static GeneticsBrowserText EnglishText()=>new(FileTranslator("default.json"));
    internal static GeneticsBrowserText ChineseText()=>new(FileTranslator("zh.json"));

    internal static string SpeciesId(string slug)=>BaseOfficialContent.SpeciesIdFor(slug);

    internal static TrackedMaterial TrackMaterial(GeneticsCore core,GeneticRecord record,string materialId,
        int quantity=1,string saveId="b2-save")
    {
        var save=core.CreateSave(saveId);
        var time=new GeneticTime("game:1",1);
        save.Lifecycle.Track(record with {MaterialId=null},materialId,quantity,time,"created-"+materialId);
        return save.Lifecycle.Find(materialId)
            ??throw new InvalidOperationException("Tracked material was not found.");
    }

    internal static TrackedMaterial TrackInactiveMaterial(GeneticsCore core,GeneticRecord record,string materialId,
        string saveId="b2-save")
    {
        var save=core.CreateSave(saveId);
        var time=new GeneticTime("game:1",1);
        save.Lifecycle.Track(record with {MaterialId=null},materialId,1,time,"created-"+materialId);
        Assert.True(save.Lifecycle.ChangeState(materialId,"core.consumed",
            new GeneticTime("game:1",2),"consumed-"+materialId,"test.consume"));
        return save.Lifecycle.Find(materialId)
            ??throw new InvalidOperationException("Tracked inactive material was not found.");
    }

    internal static GeneticRecord WithGenes(GeneticRecord source,params (string Locus,string[] Alleles)[] overrides)
    {
        var genes=source.Material.Genes.ToDictionary(pair=>pair.Key,pair=>(string[])pair.Value.ToArray(),
            StringComparer.Ordinal);
        foreach(var pair in overrides)genes[pair.Locus]=pair.Alleles;
        var readonlyGenes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value),StringComparer.Ordinal));
        return source with {Material=source.Material with {Genes=readonlyGenes}};
    }

    internal static HostMaterialEntityLookup Lookup(TrackedMaterial material,
        HostMaterialEntityKind kind=HostMaterialEntityKind.Item,string? role=null,string? objectId=null)=>
        new(HostMaterialLookupStatus.Available,material.Record.MaterialId,
            material.Record.Material.Identity.SpeciesId,objectId??"(O)472",
            role??(kind==HostMaterialEntityKind.Plant?"plant":"seed"),kind,material);

    internal static GeneticRecord Simulate(GeneticsCore core,string ruleId,GeneticRecord first,
        GeneticRecord? second=null,int seed=1)
    {
        var parent=new ReproductionParent("parent-plant",first);
        ReproductionParent? other=second==null?null:
            ReferenceEquals(second,first)?parent:new ReproductionParent("other-plant",second);
        var outcome=core.Query.SimulateReproduction(ruleId,parent,other,new Random(seed));
        Assert.Equal(ReproductionStatus.Formed,outcome.Status);
        return outcome.Offspring??throw new InvalidOperationException("Expected formed offspring.");
    }

    internal static string CloneRule(string slug)=>BaseOfficialContent.OwnerId+".reproduction.crop."+slug+".clone";
    internal static string SelfRule(string slug)=>BaseOfficialContent.OwnerId+".reproduction.crop."+slug;
}
