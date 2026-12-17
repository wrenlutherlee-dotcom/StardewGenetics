using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Production.Tests;

public sealed class B2MaterialEntityInspectionTests
{
    private const string Owner="Demo.Inspection";
    private const string SpeciesId=Owner+".species.plant";

    private static readonly JsonSerializerOptions JsonOptions=new()
    {
        PropertyNameCaseInsensitive=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    private static (GeneticsCore Core,GeneticRecord Record) LoadMinimal()
    {
        var schema=new SchemaReference(Owner+".schema",1);
        var pack=new GeneticContentPack
        {
            FormatVersion=1,
            OwnerId=Owner,
            Version="1.0.0",
            Schemas=new[]
            {
                new GenomeSchema(schema,new[]{new ChromosomeSpec(1,20)},
                    new[]{new LocusSpec("Marker",1,10,new[]{new AlleleSpec("M",1),new AlleleSpec("m",0)})})
            },
            Species=new[]
            {
                new SpeciesDefinition(SpeciesId,schema,2,
                    new Dictionary<string,IReadOnlyList<string>>{["Marker"]=new[]{"M","m"}})
            },
            Bindings=new[]
            {
                new SpeciesBinding("stardew","(O)100",MaterialRoles.Seed,SpeciesId),
                new SpeciesBinding("stardew","(O)100",MaterialRoles.Item,SpeciesId),
                new SpeciesBinding("stardew","100",MaterialRoles.Plant,SpeciesId)
            }
        };
        var loaded=ContentPackLoader.Load(new[]
        {
            new ContentPackSource(Owner,JsonSerializer.Serialize(pack,JsonOptions))
        });
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        core.FreezeRules();
        return (core,core.InitialMaterials.Create(SpeciesId));
    }

    private static (GeneticsCore Core,TrackedMaterial Material,string SaveId) Track(int quantity=3)
    {
        var (core,record)=LoadMinimal();
        var saveId="save-"+Guid.NewGuid().ToString("N");
        var save=core.CreateSave(saveId);
        save.Lifecycle.Track(record,"material-1",quantity,new GeneticTime("game",1),"created");
        return (core,save.Lifecycle.Find("material-1")!,saveId);
    }

    [Fact]
    public void ResolveItemValidatesBindingQuantityStateAndExplicitMapping()
    {
        var (core,material,saveId)=Track(3);
        var raw=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,"material-1"));
        Func<string,TrackedMaterial?> find=id=>id=="material-1"?material:null;

        var resolved=HostMaterialEntityLookupLogic.ResolveItem(raw,"(O)100",3,saveId,core.Bindings,find);
        Assert.Equal(HostMaterialLookupStatus.Available,resolved.Status);
        Assert.True(resolved.Resolved);
        Assert.Equal("material-1",resolved.MaterialId);
        Assert.Equal(SpeciesId,resolved.SpeciesId);
        Assert.Equal("(O)100",resolved.ObjectId);
        Assert.Equal(MaterialRoles.Seed,resolved.Role);
        Assert.Equal(HostMaterialEntityKind.Item,resolved.EntityKind);
        Assert.Same(material,resolved.Material);

        Assert.Equal(HostMaterialLookupStatus.Unbound,
            HostMaterialEntityLookupLogic.ResolveItem(null,"(O)100",3,saveId,core.Bindings,find).Status);
        Assert.Equal(HostMaterialLookupStatus.InvalidBinding,
            HostMaterialEntityLookupLogic.ResolveItem("not-json","(O)100",3,saveId,core.Bindings,find).Status);
        Assert.Equal(HostMaterialLookupStatus.ForeignSave,
            HostMaterialEntityLookupLogic.ResolveItem(raw,"(O)100",3,"other-save",core.Bindings,find).Status);
        Assert.Equal(HostMaterialLookupStatus.QuantityMismatch,
            HostMaterialEntityLookupLogic.ResolveItem(raw,"(O)100",2,saveId,core.Bindings,find).Status);
        Assert.Equal(HostMaterialLookupStatus.QuantityMismatch,
            HostMaterialEntityLookupLogic.ResolveItem(raw,"(O)100",0,saveId,core.Bindings,find).Status);
        Assert.Equal(HostMaterialLookupStatus.MappingMismatch,
            HostMaterialEntityLookupLogic.ResolveItem(raw,"(O)999",3,saveId,core.Bindings,find).Status);
        Assert.Equal(HostMaterialLookupStatus.Unavailable,
            HostMaterialEntityLookupLogic.ResolveItem(raw,"(O)100",3,saveId,null,find).Status);
        Assert.Equal(HostMaterialLookupStatus.Unavailable,
            HostMaterialEntityLookupLogic.ResolveItem(raw,"(O)100",3,saveId,core.Bindings,null).Status);
        Assert.Equal(HostMaterialLookupStatus.Unavailable,
            HostMaterialEntityLookupLogic.ResolveItem(raw,"(O)100",3,"",core.Bindings,find).Status);

        var missingRaw=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,"missing"));
        Assert.Equal(HostMaterialLookupStatus.MissingMaterial,
            HostMaterialEntityLookupLogic.ResolveItem(missingRaw,"(O)100",3,saveId,core.Bindings,find).Status);
        var otherSave=Track(3);
        var otherRaw=MaterialBindingCodec.Encode(new MaterialBinding(1,otherSave.SaveId,"material-1"));
        Assert.Equal(HostMaterialLookupStatus.MissingMaterial,
            HostMaterialEntityLookupLogic.ResolveItem(otherRaw,"(O)100",3,otherSave.SaveId,core.Bindings,
                id=>null).Status);

        var inactiveSave=core.CreateSave("inactive-run-"+Guid.NewGuid().ToString("N"));
        inactiveSave.Lifecycle.Track(core.InitialMaterials.Create(SpeciesId),"inactive-1",3,
            new GeneticTime("game",1),"created-inactive");
        Assert.True(inactiveSave.Lifecycle.ChangeState("inactive-1","core.consumed",
            new GeneticTime("game",2),"consumed-inactive","test.consume"));
        var inactiveMaterial=inactiveSave.Lifecycle.Find("inactive-1")!;
        var inactiveRaw=MaterialBindingCodec.Encode(new MaterialBinding(1,inactiveSave.SaveId,"inactive-1"));
        var inactiveLookup=HostMaterialEntityLookupLogic.ResolveItem(inactiveRaw,"(O)100",3,
            inactiveSave.SaveId,core.Bindings,id=>id=="inactive-1"?inactiveMaterial:null);
        Assert.Equal(HostMaterialLookupStatus.InactiveMaterial,inactiveLookup.Status);
    }

    [Fact]
    public void ResolvePlantUsesExplicitPlantMappingAndIndividualMaterialRules()
    {
        var (core,material,saveId)=Track(1);
        var raw=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,"material-1"));
        Func<string,TrackedMaterial?> find=id=>id=="material-1"?material:null;

        var resolved=HostMaterialEntityLookupLogic.ResolvePlant(raw,"100",saveId,core.Bindings,find);
        Assert.Equal(HostMaterialLookupStatus.Available,resolved.Status);
        Assert.True(resolved.Resolved);
        Assert.Equal(MaterialRoles.Plant,resolved.Role);
        Assert.Equal(HostMaterialEntityKind.Plant,resolved.EntityKind);
        Assert.Equal("100",resolved.ObjectId);
        Assert.Same(material,resolved.Material);

        Assert.Equal(HostMaterialLookupStatus.Unbound,
            HostMaterialEntityLookupLogic.ResolvePlant(null,"100",saveId,core.Bindings,find).Status);
        Assert.Equal(HostMaterialLookupStatus.InvalidBinding,
            HostMaterialEntityLookupLogic.ResolvePlant("broken","100",saveId,core.Bindings,find).Status);
        Assert.Equal(HostMaterialLookupStatus.MappingMismatch,
            HostMaterialEntityLookupLogic.ResolvePlant(raw,"999",saveId,core.Bindings,find).Status);
        Assert.Equal(HostMaterialLookupStatus.QuantityMismatch,
            HostMaterialEntityLookupLogic.ResolvePlant(raw,"100",saveId,core.Bindings,id=>material with {Quantity=2}).Status);
        Assert.Equal(HostMaterialLookupStatus.InactiveMaterial,
            HostMaterialEntityLookupLogic.ResolvePlant(raw,"100",saveId,core.Bindings,
                id=>material with {State="core.consumed"}).Status);
        Assert.Equal(HostMaterialLookupStatus.Unavailable,
            HostMaterialEntityLookupLogic.ResolvePlant(raw,"100",saveId,null,find).Status);
        Assert.Equal(HostMaterialLookupStatus.Unavailable,
            HostMaterialEntityLookupLogic.ResolvePlant(raw,"100",saveId,core.Bindings,null).Status);
    }

    [Fact]
    public void StartupApiEntityInspectionEnforcesOwnerInitializationAndFailureSafety()
    {
        var installed=new HashSet<string>{Owner};
        var expected=new HostMaterialEntityLookup(HostMaterialLookupStatus.Available,"material-1");
        var api=new StartupApi(id=>installed.Contains(id),inspectEntity:(owner,entity)=>expected);

        Assert.True(typeof(IGeneticsHostEntityInspection).IsAssignableFrom(typeof(StartupApi)));
        Assert.Equal(HostMaterialLookupStatus.Unavailable,api.InspectEntity(Owner,new object()).Status);
        api.RegisterStartup(Owner,_=>{ });
        api.Complete(new GeneticsCore());
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.EntityInspection));
        Assert.False(api.GetStatus().RemoteWritesEnabled);
        Assert.Equal(expected,api.InspectEntity(Owner,new object()));
        Assert.Equal(HostMaterialLookupStatus.Unauthorized,api.InspectEntity("Missing.Owner",new object()).Status);
        Assert.Equal(HostMaterialLookupStatus.Unauthorized,api.InspectEntity("",new object()).Status);
        Assert.Equal(HostMaterialLookupStatus.Unauthorized,api.InspectEntity(null!,new object()).Status);

        var noHandler=new StartupApi(id=>installed.Contains(id));
        noHandler.RegisterStartup(Owner,_=>{ });
        noHandler.Complete(new GeneticsCore());
        Assert.Equal(HostMaterialLookupStatus.UnsupportedEntity,noHandler.InspectEntity(Owner,new object()).Status);

        var failing=new StartupApi(id=>installed.Contains(id),
            inspectEntity:(owner,entity)=>throw new InvalidOperationException("inspection unavailable"));
        failing.RegisterStartup(Owner,_=>{ });
        failing.Complete(new GeneticsCore());
        Assert.Equal(HostMaterialLookupStatus.Unavailable,failing.InspectEntity(Owner,new object()).Status);
    }
}
