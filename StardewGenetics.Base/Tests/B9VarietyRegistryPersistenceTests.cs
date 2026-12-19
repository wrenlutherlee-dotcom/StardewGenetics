using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Base.Tests;

public sealed class B9VarietyRegistryPersistenceTests
{
    [Fact]
    public void RegistrationDuplicateRenameUnregisterAndNameSafetyRulesWork()
    {
        var (core,catalog)=B9VarietySupport.Official();
        var speciesId=B2TestSupport.SpeciesId("parsnip");
        var record=core.InitialMaterials.Create(speciesId);
        var registry=new VarietyRegistry(new VarietySaveState());
        var registered=B9VarietySupport.Register(registry,record,catalog,core.Query,"  Golden Parsnip  ",12,
            B9VarietySupport.IdGenerator(1));
        Assert.Equal("Golden Parsnip",registered.Name);
        Assert.Equal(12,registered.RegisteredDay);
        Assert.Equal(speciesId,registered.SpeciesId);
        Assert.True(VarietySaveStateCodec.ValidVarietyId(registered.VarietyId));
        Assert.True(VarietyGenotypeIdentity.TryCreate(record,
            catalog.Schemas.Single(schema=>schema.Identity==record.Material.Identity.Schema),out var expectedKey));
        Assert.Equal(expectedKey,registered.GenotypeKey);
        Assert.Same(registered,registry.FindById(registered.VarietyId));
        Assert.Same(registered,registry.FindByGenotype(speciesId,expectedKey));

        var sameGenotypeDifferentInstance=record with
        {
            MaterialId="another-material",
            Lineage=new LineageReference("other-family","node",4,LineageStatus.Known)
        };
        var duplicate=registry.Register(B9VarietySupport.Resolve(sameGenotypeDifferentInstance,catalog,core.Query),
            "Another Name",99,B9VarietySupport.IdGenerator(2));
        Assert.Equal(VarietyMutationStatus.Duplicate,duplicate.Status);
        Assert.Equal(registered,duplicate.Record);
        Assert.Equal(1,registry.Count);

        var changed=mutateRecord(record,catalog);
        Assert.False(core.Query.Equivalent(record,changed));
        var sameNameDifferentGenotype=B9VarietySupport.Register(registry,changed,catalog,core.Query,
            "Golden Parsnip",20,B9VarietySupport.IdGenerator(2));
        Assert.NotEqual(registered.VarietyId,sameNameDifferentGenotype.VarietyId);
        Assert.NotEqual(registered.GenotypeKey,sameNameDifferentGenotype.GenotypeKey);
        Assert.Equal("Golden Parsnip",sameNameDifferentGenotype.Name);
        Assert.Equal(2,registry.Count);

        var renamed=registry.Rename(sameNameDifferentGenotype.VarietyId,"  Renamed Parsnip  ");
        Assert.Equal(VarietyMutationStatus.Renamed,renamed.Status);
        Assert.Equal(sameNameDifferentGenotype.VarietyId,renamed.Record!.VarietyId);
        Assert.Equal("Renamed Parsnip",renamed.Record.Name);
        Assert.Equal(sameNameDifferentGenotype.RegisteredDay,renamed.Record.RegisteredDay);
        Assert.Equal(sameNameDifferentGenotype.GenotypeKey,renamed.Record.GenotypeKey);
        Assert.Same(renamed.Record,registry.FindByGenotype(speciesId,sameNameDifferentGenotype.GenotypeKey));
        Assert.Same(renamed.Record,registry.FindById(sameNameDifferentGenotype.VarietyId));

        foreach(var (invalid,expected) in new[]
                {
                    ((string?)null,VarietyMutationStatus.NameEmpty),
                    ("",VarietyMutationStatus.NameEmpty),
                    ("   ",VarietyMutationStatus.NameEmpty),
                    (new string('a',VarietyContract.MaxNameLength+1),VarietyMutationStatus.NameTooLong),
                    ("bad\nname",VarietyMutationStatus.NameInvalidCharacters),
                    ("bad\tname",VarietyMutationStatus.NameInvalidCharacters),
                    ("bad\u202Ename",VarietyMutationStatus.NameInvalidCharacters),
                    ("bad\uD800name",VarietyMutationStatus.NameInvalidCharacters)
                })
        {
            var result=registry.Rename(renamed.Record.VarietyId,invalid);
            Assert.Equal(expected,result.Status);
            Assert.Equal("Renamed Parsnip",registry.FindById(renamed.Record.VarietyId)!.Name);
        }
        Assert.Equal(VarietyMutationStatus.NoChange,registry.Rename(renamed.Record.VarietyId,"Renamed Parsnip").Status);
        Assert.Equal(VarietyMutationStatus.NotFound,registry.Rename(B9VarietySupport.VarietyId(999),"Ghost").Status);
        Assert.Equal(VarietyMutationStatus.NameEmpty,
            registry.Register(B9VarietySupport.Resolve(mutateRecord(changed,catalog),catalog,core.Query),
                "   ",1,B9VarietySupport.IdGenerator(3)).Status);
        Assert.Equal(2,registry.Count);

        var removed=registry.Unregister(registered.VarietyId);
        Assert.Equal(VarietyMutationStatus.Removed,removed.Status);
        Assert.Equal(registered.VarietyId,removed.Record!.VarietyId);
        Assert.Null(registry.FindById(registered.VarietyId));
        Assert.Null(registry.FindByGenotype(speciesId,registered.GenotypeKey));
        Assert.NotNull(registry.FindById(renamed.Record.VarietyId));
        Assert.Equal(1,registry.Count);
        Assert.Equal(VarietyMutationStatus.NotFound,registry.Unregister(registered.VarietyId).Status);
    }

    private static GeneticRecord mutateRecord(GeneticRecord record,GeneticsCatalog catalog)
    {
        var locus=catalog.Schemas.Single(schema=>schema.Identity==record.Material.Identity.Schema)
            .Loci.First(item=>item.Alleles.Count>=2&&record.Material.Genes.ContainsKey(item.Id));
        var alleles=record.Material.Genes[locus.Id].ToArray();
        string original=alleles[0];
        string replacement=locus.Alleles.First(allele=>allele.Id!=original).Id;
        alleles[0]=replacement;
        return B2TestSupport.WithGenes(record,(locus.Id,alleles));
    }

    [Fact]
    public void ControllerPersistsRoundTripsIsolatesSavesRetriesAndClearsOnClose()
    {
        var (core,catalog)=B9VarietySupport.Official();
        var record=core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip"));
        var identity=B9VarietySupport.Resolve(record,catalog,core.Query);

        var controller=new VarietyPersistenceController();
        string? written=null;
        int writeCalls=0;
        var load=controller.LoadHost(()=>null,json=>{writeCalls++;written=json;},out var diagnostic);
        Assert.Equal(VarietyLoadStatus.Fresh,load);
        Assert.True(controller.IsWritable);
        Assert.Equal(VarietySessionRole.Host,controller.Role);
        Assert.Contains("not found",diagnostic,StringComparison.OrdinalIgnoreCase);
        long revisionBefore=controller.Revision;
        var registered=controller.Register(identity,"Save One",5,B9VarietySupport.IdGenerator(10));
        Assert.Equal(VarietyMutationStatus.Registered,registered.Status);
        Assert.True(controller.Dirty);
        Assert.True(controller.Revision>revisionBefore);
        Assert.Equal(0,writeCalls);
        Assert.True(controller.Flush());
        Assert.Equal(1,writeCalls);
        Assert.False(controller.Dirty);
        Assert.NotNull(written);
        Assert.True(VarietySaveStateCodec.TryDecode(written,out var decoded));
        Assert.Equal(registered.Record,decoded!.Varieties.Single());

        var reloaded=new VarietyPersistenceController();
        var reloadStatus=reloaded.LoadHost(()=>written,json=>written=json,out _);
        Assert.Equal(VarietyLoadStatus.Loaded,reloadStatus);
        Assert.Equal(1,reloaded.Count);
        Assert.Equal(registered.Record,reloaded.FindById(registered.Record!.VarietyId));
        Assert.Equal(registered.Record,reloaded.FindByGenotype(identity.SpeciesId,identity.GenotypeKey));
        var renamed=reloaded.Rename(registered.Record.VarietyId,"Save One Renamed");
        Assert.Equal(VarietyMutationStatus.Renamed,renamed.Status);
        Assert.True(reloaded.Flush());
        var third=new VarietyPersistenceController();
        Assert.Equal(VarietyLoadStatus.Loaded,third.LoadHost(()=>written,json=>written=json,out _));
        Assert.Equal("Save One Renamed",third.FindById(registered.Record.VarietyId)!.Name);
        Assert.Equal(registered.Record.RegisteredDay,third.FindById(registered.Record.VarietyId)!.RegisteredDay);

        // 存档隔离：另一个存档缺失品种数据时初始化为空且不共享前一存档记录。
        var isolated=new VarietyPersistenceController();
        Assert.Equal(VarietyLoadStatus.Fresh,isolated.LoadHost(()=>null,_=>{},out _));
        Assert.Equal(0,isolated.Count);
        Assert.Null(isolated.FindById(registered.Record.VarietyId));
        var otherRecord=core.InitialMaterials.Create(B2TestSupport.SpeciesId("potato"));
        var otherRegistered=isolated.Register(B9VarietySupport.Resolve(otherRecord,catalog,core.Query),
            "Other Save",8,B9VarietySupport.IdGenerator(11));
        Assert.Equal(VarietyMutationStatus.Registered,otherRegistered.Status);
        Assert.Equal(1,isolated.Count);
        Assert.Equal(0,third.Records.Count(item=>item.VarietyId==otherRegistered.Record!.VarietyId));

        // 返回标题/关闭清理状态与缓存。
        long closedRevision=third.Revision;
        third.Close();
        Assert.False(third.IsLoaded);
        Assert.Equal(VarietySessionRole.None,third.Role);
        Assert.Null(third.State);
        Assert.Empty(third.Records);
        Assert.Null(third.FindById(registered.Record.VarietyId));
        Assert.Null(third.FindByGenotype(identity.SpeciesId,identity.GenotypeKey));
        Assert.True(third.Revision>closedRevision);

        // 客机只读且不写入。
        third.LoadGuest();
        Assert.Equal(VarietySessionRole.Guest,third.Role);
        Assert.False(third.IsWritable);
        Assert.Equal(VarietyMutationStatus.ReadOnly,
            third.Register(identity,"Guest",1).Status);
        Assert.Equal(VarietyMutationStatus.ReadOnly,third.Rename("var-x","Guest").Status);
        Assert.Equal(VarietyMutationStatus.ReadOnly,third.Unregister("var-x").Status);
        Assert.False(third.Flush());

        // 写入失败保留脏标记并有界重试；成功后清除。
        int attempts=0;
        bool fail=true;
        string? retryWritten=null;
        var failing=new VarietyPersistenceController(300);
        Assert.Equal(VarietyLoadStatus.Fresh,failing.LoadHost(()=>null,json=>
        {
            attempts++;
            if(fail)throw new InvalidOperationException("disk");
            retryWritten=json;
        },out _));
        Assert.Equal(VarietyMutationStatus.Registered,
            failing.Register(identity,"Retry",2,B9VarietySupport.IdGenerator(12)).Status);
        Assert.False(failing.Flush());
        Assert.True(failing.Dirty);
        Assert.Equal(1,failing.PersistenceFailureCount);
        Assert.Equal(1,attempts);
        failing.OnUpdateTicked();
        failing.OnUpdateTicked();
        Assert.Equal(1,attempts);
        fail=false;
        failing.OnSaving();
        Assert.False(failing.Dirty);
        Assert.Equal(2,attempts);
        Assert.Equal(1,failing.SuccessfulWrites);
        Assert.NotNull(retryWritten);
    }

    [Fact]
    public void CorruptDuplicateAndMissingThirdPartyRecordsAreHandledFailClosedWithoutDeletion()
    {
        var (core,catalog)=B9VarietySupport.Official();
        var record=core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip"));
        var identity=B9VarietySupport.Resolve(record,catalog,core.Query);
        var variety=B9VarietySupport.Register(new VarietyRegistry(new VarietySaveState()),record,catalog,
            core.Query,"Valid Parsnip",3,B9VarietySupport.IdGenerator(20));

        var syntheticSchema=new GenomeSchema(new SchemaReference("third.party.schema",3),
            new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("X",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})});
        var syntheticRecord=B9VarietySupport.MakeRecord("ThirdParty.Plant",syntheticSchema,2,
            new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal){["X"]=new[]{"A","a"}});
        Assert.True(VarietyGenotypeIdentity.TryCreate(syntheticRecord,syntheticSchema,out var syntheticKey));
        var syntheticVariety=new VarietyRecord(B9VarietySupport.VarietyId(21),"ThirdParty.Plant",syntheticKey!,
            "Third Party Plant",9);
        var state=new VarietySaveState{Varieties=new List<VarietyRecord>{variety,syntheticVariety}};
        Assert.Equal(VarietyEncodeStatus.Ok,VarietySaveStateCodec.TryEncode(state,out var json));
        Assert.True(VarietySaveStateCodec.TryDecode(json,out var decoded));
        Assert.Equal(2,decoded!.Varieties.Count);
        var thirdPartyController=new VarietyPersistenceController();
        Assert.Equal(VarietyLoadStatus.Loaded,thirdPartyController.LoadHost(()=>json,_=>{},out _));
        Assert.Equal(2,thirdPartyController.Count);
        Assert.NotNull(thirdPartyController.FindByGenotype("ThirdParty.Plant",syntheticKey));
        Assert.Equal(VarietyMutationStatus.Renamed,
            thirdPartyController.Rename(syntheticVariety.VarietyId,"Still Preserved").Status);
        Assert.Equal(2,thirdPartyController.Count);
        Assert.Equal(1,thirdPartyController.Records.Count(item=>item.SpeciesId=="ThirdParty.Plant"));
        // 缺失第三方定义：详情给出不可用说明，不删除记录、不反序列化虚构基因型。
        var text=B2TestSupport.EnglishText();
        var lookup=B9VarietySupport.Lookup(core,catalog,record,"synthetic-material");
        var detail=VarietyPresentation.BuildDetail(syntheticVariety with {Name="Still Preserved"},lookup,"(O)472",
            "vegetable",catalog,core.Query,null,ResearchDifficulty.Normal,text,null,null,
            EvaluationAuthority.HostAuthoritative,"save");
        Assert.False(detail.Available);
        Assert.NotEmpty(detail.Note);
        Assert.Single(detail.Sections);
        var noMaterial=VarietyPresentation.BuildDetail(syntheticVariety,null,null,null,catalog,core.Query,null,
            ResearchDifficulty.Normal,text,null,null,EvaluationAuthority.HostAuthoritative,"save");
        Assert.False(noMaterial.Available);
        Assert.Single(noMaterial.Sections);

        string duplicateIdentityJson="{\"Version\":1,\"Varieties\":["+
            "{\"VarietyId\":\""+B9VarietySupport.VarietyId(30)+"\",\"SpeciesId\":"+JsonSerializer.Serialize(identity.SpeciesId)+
            ",\"GenotypeKey\":"+JsonSerializer.Serialize(identity.GenotypeKey)+",\"Name\":\"A\",\"RegisteredDay\":1},"+
            "{\"VarietyId\":\""+B9VarietySupport.VarietyId(31)+"\",\"SpeciesId\":"+JsonSerializer.Serialize(identity.SpeciesId)+
            ",\"GenotypeKey\":"+JsonSerializer.Serialize(identity.GenotypeKey)+",\"Name\":\"B\",\"RegisteredDay\":2}]}";
        Assert.False(VarietySaveStateCodec.TryDecode(duplicateIdentityJson,out _));

        var invalidPayloads=new[]
        {
            "{bad",
            "{\"Version\":2,\"Varieties\":[]}",
            "{\"Version\":1,\"Varieties\":[],\"Extra\":1}",
            "{\"Version\":1}",
            "{\"Version\":1,\"Varieties\":[{\"VarietyId\":\""+variety.VarietyId+"\",\"SpeciesId\":\""+variety.SpeciesId+
                "\",\"GenotypeKey\":"+JsonSerializer.Serialize(variety.GenotypeKey)+",\"Name\":\"Bad\\nName\",\"RegisteredDay\":1}]}",
            "{\"Version\":1,\"Varieties\":[{\"VarietyId\":\""+variety.VarietyId+"\",\"SpeciesId\":\""+variety.SpeciesId+
                "\",\"GenotypeKey\":"+JsonSerializer.Serialize(variety.GenotypeKey)+",\"Name\":\"Ok\",\"RegisteredDay\":-1}]}",
            "{\"Version\":1,\"Varieties\":[{\"VarietyId\":\""+variety.VarietyId+"\",\"SpeciesId\":\""+variety.SpeciesId+
                "\",\"GenotypeKey\":\"bad-key\",\"Name\":\"Ok\",\"RegisteredDay\":1}]}",
            "{\"Version\":1,\"Varieties\":[{\"VarietyId\":\""+variety.VarietyId+"\",\"SpeciesId\":\""+variety.SpeciesId+
                "\",\"GenotypeKey\":"+JsonSerializer.Serialize(variety.GenotypeKey)+",\"Name\":\"Ok\",\"RegisteredDay\":1,\"Extra\":0}]}",
            "{\"Version\":1,\"Version\":1,\"Varieties\":[]}",
            duplicateIdentityJson
        };
        foreach(var invalid in invalidPayloads)
            Assert.False(VarietySaveStateCodec.TryDecode(invalid,out _),invalid);
        int corruptWrites=0;
        var corruptController=new VarietyPersistenceController();
        Assert.Equal(VarietyLoadStatus.Invalid,corruptController.LoadHost(()=>"{bad",_=>corruptWrites++,out _));
        Assert.False(corruptController.IsWritable);
        Assert.Equal(0,corruptController.Count);
        Assert.Equal(VarietyMutationStatus.ReadOnly,
            corruptController.Register(identity,"No Write",1).Status);
        Assert.False(corruptController.Flush());
        Assert.Equal(0,corruptWrites);

        var readFail=new VarietyPersistenceController();
        Assert.Equal(VarietyLoadStatus.ReadFailed,
            readFail.LoadHost(()=>throw new IOException("read"),_=>corruptWrites++,out _));
        Assert.False(readFail.IsWritable);
        Assert.Equal(VarietyMutationStatus.ReadOnly,readFail.Rename("var-x","No").Status);
        Assert.Equal(0,corruptWrites);
    }

    [Fact]
    public void DynamicGenotypeMatchingReRematchesClonesAndChangedGenotypesWithoutAutoRegistration()
    {
        var (core,catalog)=B9VarietySupport.Official();
        string speciesId=B2TestSupport.SpeciesId("parsnip");
        var parent=core.InitialMaterials.Create(speciesId);
        var registry=new VarietyRegistry(new VarietySaveState());
        var variety=B9VarietySupport.Register(registry,parent,catalog,core.Query,"Parent Variety",4,
            B9VarietySupport.IdGenerator(40));
        var schema=catalog.Schemas.Single(item=>item.Identity==parent.Material.Identity.Schema);
        Assert.True(VarietyGenotypeIdentity.TryCreate(parent,schema,out var parentKey));

        // 相同基因型不同实例/克隆/拆分/堆叠材料按实际记录重新匹配同一登记。
        var cloneRule=B2TestSupport.CloneRule("parsnip");
        var clone=B2TestSupport.Simulate(core,cloneRule,parent);
        Assert.True(core.Query.Equivalent(parent,clone));
        Assert.True(VarietyIdentityResolver.TryResolve(clone,catalog,core.Query,out var cloneIdentity,out _));
        Assert.Equal(parentKey,cloneIdentity!.GenotypeKey);
        Assert.Same(variety,registry.FindByGenotype(cloneIdentity.SpeciesId,cloneIdentity.GenotypeKey));
        Assert.True(VarietyGenotypeIdentity.TryCreate(clone,schema,out var cloneKey));
        Assert.Equal(parentKey,cloneKey);

        var selfRule=B2TestSupport.SelfRule("parsnip");
        var selfed=B2TestSupport.Simulate(core,selfRule,parent,parent,seed:5);
        var equivalent=core.Query.Equivalent(parent,selfed);
        Assert.True(VarietyIdentityResolver.TryResolve(selfed,catalog,core.Query,out var selfIdentity,out _));
        Assert.Equal(equivalent,string.Equals(selfIdentity!.GenotypeKey,parentKey,StringComparison.Ordinal));
        Assert.Equal(equivalent,registry.FindByGenotype(selfIdentity.SpeciesId,selfIdentity.GenotypeKey)!=null);
        Assert.Equal(1,registry.Count);

        // 基因型变化（突变/编辑后）：不复用原品种身份、不自动登记、不删除原记录。
        var locus=schema.Loci.First(item=>item.Alleles.Count>=2&&parent.Material.Genes.ContainsKey(item.Id));
        var changed=mutateRecord(parent,catalog);
        Assert.Empty(core.Query.Validate(changed));
        Assert.False(core.Query.Equivalent(parent,changed));
        Assert.True(VarietyIdentityResolver.TryResolve(changed,catalog,core.Query,out var changedIdentity,out _));
        Assert.NotEqual(parentKey,changedIdentity!.GenotypeKey);
        Assert.Null(registry.FindByGenotype(changedIdentity.SpeciesId,changedIdentity.GenotypeKey));
        Assert.Equal(1,registry.Count);
        Assert.Same(variety,registry.FindById(variety.VarietyId));

        // 再次回到原基因型的材料重新匹配原品种，而新基因型仍保持未登记。
        var restored=clone with {MaterialId="restored-material"};
        Assert.True(VarietyIdentityResolver.TryResolve(restored,catalog,core.Query,out var restoredIdentity,out _));
        Assert.Same(variety,registry.FindByGenotype(restoredIdentity!.SpeciesId,restoredIdentity.GenotypeKey));
        Assert.Null(registry.FindByGenotype(changedIdentity.SpeciesId,changedIdentity.GenotypeKey));
        _=locus;
    }
}
