using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class B3GeneBankStateTests
{
    private static HostGeneBankTemplate Template(int quality=1,HostGeneBankColor? color=null,
        params (string Key,string Value)[] modData)=>
        TemplateWith("(O)100",quality,color,modData);

    private static HostGeneBankTemplate TemplateWith(string itemId,int quality=0,HostGeneBankColor? color=null,
        params (string Key,string Value)[] modData)=>
        new(itemId,quality,color,modData.Select(pair=>new KeyValuePair<string,string>(pair.Key,pair.Value)));

    [Fact]
    public void CodecRoundTripsDeterministicallyAndRejectsInvalidPayloads()
    {
        var template=Template(2,new HostGeneBankColor(10,20,30),("zeta","last"),("alpha","first"));
        var state=new HostGeneBankState(new[]
        {
            new HostGeneBankRecordState("mat-b","mat-b",7,template,true),
            new HostGeneBankRecordState("mat-a","mat-a",3,Template(),false)
        });
        var encoded=HostGeneBankStateCodec.Encode(state);
        Assert.Equal(encoded,HostGeneBankStateCodec.Encode(state));
        Assert.Contains("\"ModData\":[{\"Key\":\"alpha\",\"Value\":\"first\"},{\"Key\":\"zeta\",\"Value\":\"last\"}]",
            encoded,StringComparison.Ordinal);
        Assert.True(HostGeneBankStateCodec.TryDecode(encoded,out var decoded,out _));
        Assert.NotNull(decoded);
        Assert.Equal(encoded,HostGeneBankStateCodec.Encode(decoded!));
        Assert.Equal(2,decoded!.Records.Count);
        var b=decoded.Find("mat-b")!;
        Assert.Equal(7,b.Quantity);
        Assert.True(b.Protected);
        Assert.Equal(new HostGeneBankColor(10,20,30),b.Template.Color);
        Assert.Equal(2,b.Template.Quality);
        Assert.Equal("first",b.Template.ModData[0].Value);

        Assert.False(HostGeneBankStateCodec.TryDecode(null,out _,out _));
        Assert.False(HostGeneBankStateCodec.TryDecode("",out _,out _));
        Assert.False(HostGeneBankStateCodec.TryDecode("{",out _,out _));
        Assert.False(HostGeneBankStateCodec.TryDecode("{}",out _,out _));
        Assert.False(HostGeneBankStateCodec.TryDecode(encoded.Replace("\"Version\":1","\"Version\":2",StringComparison.Ordinal),out _,out _));
        Assert.False(HostGeneBankStateCodec.TryDecode(encoded.Replace("\"Quality\":2","\"Quality\":3",StringComparison.Ordinal),out _,out _));
        Assert.False(HostGeneBankStateCodec.TryDecode(encoded.Replace("\"Quantity\":7","\"Quantity\":0",StringComparison.Ordinal),out _,out _));
        Assert.False(HostGeneBankStateCodec.TryDecode(encoded.Replace("\"RecordId\":\"mat-b\"","\"RecordId\":\"other\"",StringComparison.Ordinal),out _,out _));

        var duplicate=new HostGeneBankState(new[]
        {
            new HostGeneBankRecordState("dup","dup",1,Template(),false),
            new HostGeneBankRecordState("dup","dup",2,Template(),false)
        });
        Assert.False(HostGeneBankStateCodec.TryValidate(duplicate,out _));
        Assert.Throws<InvalidOperationException>(()=>HostGeneBankStateCodec.Encode(duplicate));

        var bindingKey=new HostGeneBankTemplate("(O)100",0,null,new[]
        {
            new KeyValuePair<string,string>(HostGeneBank.MaterialBindingKey,"{\"Version\":1}")
        });
        Assert.False(bindingKey.Valid());
        Assert.False(new HostGeneBankTemplate("(O)100",3,null,null).Valid());
        Assert.False(new HostGeneBankTemplate("",0,null,null).Valid());
        Assert.False(new HostGeneBankTemplate("(O)100",0,null,new[]
        {
            new KeyValuePair<string,string>(" k","v")
        }).Valid());
    }

    [Fact]
    public void ExtensionReadWriteUsesVersionedRevisionAndPreservesCorruptPayload()
    {
        var env=new GeneBankTestEnv();
        var state=env.Current();
        Assert.True(HostGeneBankStateCodec.TryReadExtension(state,out var empty,out int revision,out var error));
        Assert.Null(error);
        Assert.NotNull(empty);
        Assert.Empty(empty!.Records);
        Assert.Equal(0,revision);

        var next=new HostGeneBankState(new[]
        {
            new HostGeneBankRecordState("mat-a","mat-a",2,Template(),false)
        });
        Assert.True(HostGeneBankStateCodec.TryWriteExtension(state,next,0));
        Assert.False(HostGeneBankStateCodec.TryWriteExtension(state,next,0));
        Assert.True(HostGeneBankStateCodec.TryReadExtension(state,out var written,out revision,out error));
        Assert.NotNull(written);
        Assert.Equal(1,revision);
        Assert.Equal(2,written!.Find("mat-a")!.Quantity);
        Assert.False(HostGeneBankStateCodec.TryWriteExtension(state,next,5));

        state.Extensions.TryWrite(HostGeneBank.OwnerId,"other-key",1,"ignored",0);
        var revisionBefore=state.Extensions.Read(HostGeneBank.OwnerId,HostGeneBank.ExtensionKey)!.Revision;
        Assert.True(state.Extensions.TryWrite(HostGeneBank.OwnerId,HostGeneBank.ExtensionKey,1,"{",revisionBefore));
        Assert.False(HostGeneBankStateCodec.TryReadExtension(state,out _,out _,out error));
        Assert.Equal("host.bank.payload_invalid",error);
        Assert.Equal("{",state.Extensions.Read(HostGeneBank.OwnerId,HostGeneBank.ExtensionKey)!.Payload);

        Assert.False(HostGeneBankStateCodec.TryReadExtension(null,out _,out _,out error));
    }

    [Fact]
    public void TemplateQualityFullColorAlphaAndModDataRoundTripAndLegacyColorDefaultsOpaque()
    {
        var template=new HostGeneBankTemplate("(O)100",4,new HostGeneBankColor(10,20,30,77),
            new[] {new KeyValuePair<string,string>("z","last"),new KeyValuePair<string,string>("a","first")});
        var state=new HostGeneBankState(new[]{
            new HostGeneBankRecordState("mat-a","mat-a",3,template,false)
        });
        var encoded=HostGeneBankStateCodec.Encode(state);
        Assert.Contains("\"Quality\":4",encoded,StringComparison.Ordinal);
        Assert.Contains("\"Color\":{\"Red\":10,\"Green\":20,\"Blue\":30,\"Alpha\":77}",encoded,
            StringComparison.Ordinal);
        Assert.Contains("\"ModData\":[{\"Key\":\"a\",\"Value\":\"first\"},{\"Key\":\"z\",\"Value\":\"last\"}]",
            encoded,StringComparison.Ordinal);
        Assert.True(HostGeneBankStateCodec.TryDecode(encoded,out var decoded,out _));
        var record=Assert.Single(decoded!.Records);
        Assert.Equal(4,record.Template.Quality);
        Assert.Equal(new HostGeneBankColor(10,20,30,77),record.Template.Color);
        Assert.Equal(template,record.Template);
        Assert.Equal(template.Fingerprint(),record.Template.Fingerprint());
        Assert.NotEqual(template.Fingerprint(),
            new HostGeneBankTemplate("(O)100",4,new HostGeneBankColor(10,20,30,255),
                new[] {new KeyValuePair<string,string>("z","last"),new KeyValuePair<string,string>("a","first")})
                .Fingerprint());

        var legacy=encoded.Replace(",\"Alpha\":77",string.Empty,StringComparison.Ordinal);
        Assert.DoesNotContain("\"Alpha\":77",legacy,StringComparison.Ordinal);
        Assert.True(HostGeneBankStateCodec.TryDecode(legacy,out var legacyDecoded,out _));
        var legacyRecord=Assert.Single(legacyDecoded!.Records);
        Assert.Equal(new HostGeneBankColor(10,20,30,255),legacyRecord.Template.Color);
        Assert.Equal(4,legacyRecord.Template.Quality);
        Assert.Equal("first",legacyRecord.Template.ModData[0].Value);
        Assert.Equal("last",legacyRecord.Template.ModData[1].Value);
    }

    [Fact]
    public void InvariantRequiresStoredRecordsToMatchLifecycleExactly()
    {
        var template=Template();
        var env=new GeneBankTestEnv(seed:(core,save)=>
        {
            save.Lifecycle.Track(core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null},
                "mat-a",4,GeneBankTestEnv.Time,"e0");
        });
        var core=env.Current();
        Assert.True(HostGeneBankInvariant.Validate(HostGeneBankState.Empty,env.Current(),env.Core.Bindings,out var error));
        Assert.Null(error);

        var missing=new HostGeneBankState(new[]
        {
            new HostGeneBankRecordState("missing","missing",1,template,false)
        });
        Assert.False(HostGeneBankInvariant.Validate(missing,env.Current(),env.Core.Bindings,out error));
        Assert.Equal("host.bank.material_missing",error);

        var activeRecord=new HostGeneBankState(new[]
        {
            new HostGeneBankRecordState("mat-a","mat-a",4,template,false)
        });
        Assert.False(HostGeneBankInvariant.Validate(activeRecord,env.Current(),env.Core.Bindings,out error));
        Assert.Equal("host.bank.material_state",error);
    }

    [Fact]
    public void InvariantRejectsQuantityMismatchOrphanStoredAndMappingMismatch()
    {
        var template=Template();
        var env=new GeneBankTestEnv(seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            save.Lifecycle.Track(record,"mat-a",4,GeneBankTestEnv.Time,"e0");
            save.Lifecycle.Track(record,"mat-b",2,GeneBankTestEnv.Time,"e1");
            Assert.True(save.Lifecycle.ChangeState("mat-a","core.stored",new GeneticTime("game:gb",11),"s0","test"));
            Assert.True(save.Lifecycle.ChangeState("mat-b","core.stored",new GeneticTime("game:gb",11),"s1","test"));
        });
        var core=env.Current();
        var valid=new HostGeneBankState(new[]
        {
            new HostGeneBankRecordState("mat-a","mat-a",4,template,false),
            new HostGeneBankRecordState("mat-b","mat-b",2,template,false)
        });
        Assert.True(HostGeneBankInvariant.Validate(valid,core,env.Core.Bindings,out _));

        var quantity=new HostGeneBankState(new[]
        {
            new HostGeneBankRecordState("mat-a","mat-a",3,template,false),
            new HostGeneBankRecordState("mat-b","mat-b",2,template,false)
        });
        Assert.False(HostGeneBankInvariant.Validate(quantity,core,env.Core.Bindings,out var error));
        Assert.Equal("host.bank.quantity_mismatch",error);

        var orphan=new HostGeneBankState(new[]
        {
            new HostGeneBankRecordState("mat-a","mat-a",4,template,false)
        });
        Assert.False(HostGeneBankInvariant.Validate(orphan,core,env.Core.Bindings,out error));
        Assert.Equal("host.bank.orphan_stored",error);

        var harvest=new HostGeneBankState(new[]
        {
            new HostGeneBankRecordState("mat-a","mat-a",4,TemplateWith("(O)101"),false),
            new HostGeneBankRecordState("mat-b","mat-b",2,TemplateWith("(O)101"),false)
        });
        Assert.True(HostGeneBankInvariant.Validate(harvest,core,env.Core.Bindings,out _));
        var unmapped=new HostGeneBankState(new[]
        {
            new HostGeneBankRecordState("mat-a","mat-a",4,TemplateWith("(O)999"),false),
            new HostGeneBankRecordState("mat-b","mat-b",2,template,false)
        });
        Assert.False(HostGeneBankInvariant.Validate(unmapped,core,env.Core.Bindings,out error));
        Assert.Equal("host.bank.template_mapping",error);
    }

    [Fact]
    public void AddressObservationAndSnapshotBuilderExposeValidatedReadOnlyData()
    {
        var address=HostGeneBankAddress.Create("mat-a");
        Assert.True(HostGeneBankAddress.TryParse(address,out var recordId));
        Assert.Equal("mat-a",recordId);
        Assert.True(HostGeneBankAddress.IsCanonical(address));
        Assert.False(HostGeneBankAddress.TryParse(new InventoryAddress(HostGeneBank.AdapterId,"other","mat-a"),out _));
        Assert.False(HostGeneBankAddress.TryParse(new InventoryAddress(HostGeneBank.AdapterId,HostGeneBank.BankContainerId,"bad id"),out _));
        Assert.False(HostGeneBankAddress.TryParse(null,out _));

        var template=Template(2,new HostGeneBankColor(1,2,3),("note","kept"));
        var env=new GeneBankTestEnv(seed:(core,save)=>
        {
            save.Lifecycle.Track(core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null},
                "mat-a",5,GeneBankTestEnv.Time,"e0");
            Assert.True(save.Lifecycle.ChangeState("mat-a","core.stored",new GeneticTime("game:gb",11),"s0","test"));
        });
        var core=env.Current();
        var bank=new HostGeneBankState(new[]
        {
            new HostGeneBankRecordState("mat-a","mat-a",5,template,true)
        });
        var observations=HostGeneBankObservation.Build(GeneBankTestEnv.SaveId,bank,env.Core.Bindings);
        var slot=Assert.Single(observations);
        Assert.Equal(address,slot.Address);
        Assert.Equal(5,slot.Quantity);
        Assert.Equal(GeneBankTestEnv.SpeciesId,slot.SpeciesId);
        Assert.Equal(template.Fingerprint(),slot.PhysicalFingerprint);
        Assert.True(slot.RequireSpeciesMapping);
        Assert.Null(slot.CarrierDefinitionId);
        Assert.True(MaterialBindingCodec.TryDecode(slot.Binding,out var binding));
        Assert.Equal("mat-a",binding!.MaterialId);
        Assert.Equal(GeneBankTestEnv.SaveId,binding.SaveId);

        var snapshot=HostGeneBankSnapshotBuilder.Build(core.Export(3).Revision,bank,1,GeneBankTestEnv.SaveId,
            core,env.Core.Bindings,t=>t.QualifiedItemId+" display");
        Assert.Equal(HostGeneBankReadStatus.Available,snapshot.Status);
        Assert.Equal(3,snapshot.CoreRevision);
        Assert.Equal(1,snapshot.BankRevision);
        var publicRecord=Assert.Single(snapshot.Records!);
        Assert.Equal("mat-a",publicRecord.RecordId);
        Assert.Equal("mat-a",publicRecord.MaterialId);
        Assert.Equal(5,publicRecord.Quantity);
        Assert.Equal(2,publicRecord.Quality);
        Assert.Equal(new HostGeneBankColor(1,2,3),publicRecord.Color);
        Assert.True(publicRecord.Protected);
        Assert.Equal("(O)100 display",publicRecord.DisplayName);
        Assert.True(publicRecord.Lookup.Resolved);
        Assert.Equal("mat-a",publicRecord.Lookup.MaterialId);
    }

    [Fact]
    public void RequestFingerprintAndConfirmationTokensBindExactIntentAndPreState()
    {
        var request=new HostGeneBankRequest("req",HostGeneBankAction.WithdrawToInventory,3,2,
            RecordId:"mat-a",TargetSlot:1,Quantity:2,ExpectedQuantity:5,ConfirmationToken:"token");
        Assert.Equal(HostGeneBankRequestFingerprint.Compute(request),
            HostGeneBankRequestFingerprint.Compute(request with { }));
        Assert.NotEqual(HostGeneBankRequestFingerprint.Compute(request),
            HostGeneBankRequestFingerprint.Compute(request with {Quantity=3}));
        Assert.NotEqual(HostGeneBankRequestFingerprint.Compute(request),
            HostGeneBankRequestFingerprint.Compute(request with {ConfirmationToken="other"}));
        Assert.NotEqual(HostGeneBankRequestFingerprint.Compute(request),
            HostGeneBankRequestFingerprint.Compute(request with {ExpectedCoreRevision=4}));
        Assert.NotEqual(HostGeneBankRequestFingerprint.Compute(request),
            HostGeneBankRequestFingerprint.Compute(request with {ManualOperation=true}));
        Assert.Equal(string.Empty,HostGeneBankRequestFingerprint.Compute(null));

        var token=HostGeneBankConfirmationToken.Compute("save",new[]{"withdraw","mat-a","2","slot","5"});
        Assert.Equal(token,HostGeneBankConfirmationToken.Compute("save",new[]{"withdraw","mat-a","2","slot","5"}));
        Assert.NotEqual(token,HostGeneBankConfirmationToken.Compute("save",new[]{"withdraw","mat-a","3","slot","5"}));
        Assert.NotEqual(token,HostGeneBankConfirmationToken.Compute("save2",new[]{"withdraw","mat-a","2","slot","5"}));
        Assert.NotEqual(token,HostGeneBankConfirmationToken.Compute("save",new[]{"withdraw","mat-a","2","slot","6"}));
    }

    [Fact]
    public void LargeBankStateRoundTripsWithinTechnicalLimits()
    {
        var template=Template();
        var records=Enumerable.Range(0,500).Select(index=>
            new HostGeneBankRecordState("mat-"+index,"mat-"+index,index%20+1,template,index%3==0)).ToArray();
        var state=new HostGeneBankState(records);
        var encoded=HostGeneBankStateCodec.Encode(state);
        Assert.True(encoded.Length<HostGeneBank.MaximumPayloadLength);
        Assert.True(HostGeneBankStateCodec.TryDecode(encoded,out var decoded,out var error));
        Assert.Null(error);
        Assert.Equal(500,decoded!.Records.Count);
        Assert.Equal(167,decoded.Records.Count(record=>record.Protected));
        Assert.Equal(encoded,HostGeneBankStateCodec.Encode(decoded));
    }
}
