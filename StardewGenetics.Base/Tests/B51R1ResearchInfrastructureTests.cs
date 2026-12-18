using System.IO.Compression;
using System.Text.Json;
using StardewGenetics.Core.History;

namespace StardewGenetics.Base.Tests;

public sealed class B51R1ResearchInfrastructureTests
{
    private const string LegacyV1Json=
        "{\"Version\":1,\"Difficulty\":\"Normal\",\"Species\":[{\"SpeciesId\":\"sp.parsnip\",\"SchemaId\":\"schema.standard\",\"SchemaVersion\":1,\"Level\":\"Observed\",\"ObservedPloidies\":[2]}],\"Traits\":[],\"Alleles\":[],\"Genotypes\":[],\"Detections\":[]}";

    private sealed class SaveStore
    {
        internal Dictionary<string,string> Values=new(StringComparer.Ordinal);
        internal int Writes;
        internal bool FailWrite;
        internal bool CorruptWrite;

        internal CodexLoadResult Load()=>CodexSaveMigration.Load(
            ()=>Values.TryGetValue(CodexSaveMigration.CurrentSaveDataKey,out var value)?value:null,
            ()=>Values.TryGetValue(CodexSaveMigration.LegacySaveDataKey,out var value)?value:null,
            encoded=>{
                Writes++;
                if(FailWrite)throw new IOException("write failed");
                Values[CodexSaveMigration.CurrentSaveDataKey]=CorruptWrite?"{corrupt":encoded;
            },
            ()=>Values.TryGetValue(CodexSaveMigration.CurrentSaveDataKey,out var value)?value:null);
    }

    private static Dictionary<string,string> LoadTranslations(string fileName)
    {
        using var document=JsonDocument.Parse(File.ReadAllText(
            Path.Combine(B2TestSupport.BaseDirectory(),"i18n",fileName)));
        return document.RootElement.EnumerateObject()
            .ToDictionary(property=>property.Name,property=>property.Value.GetString()??string.Empty,
                StringComparer.Ordinal);
    }

    [Fact]
    public void ApprovedSkillConfigDefinesStableIdsCurveProfessionsAndNeutralEffects()
    {
        var config=GeneticsSkillConfig.Default();
        Assert.True(config.Valid());
        Assert.Equal("StardewGenetics.Base.genetics",config.SkillId);
        Assert.Equal("skill.genetics.name",config.NameKey);
        Assert.Equal("skill.genetics.description",config.DescriptionKey);
        Assert.Equal(10,config.MaxLevel);
        Assert.Equal(new[]{100,380,770,1300,2150,3300,4800,6900,10000,15000},config.ExperienceCurve);
        for(int index=1;index<config.ExperienceCurve.Count;index++)
            Assert.True(config.ExperienceCurve[index]>config.ExperienceCurve[index-1]);

        var expected=new Dictionary<string,(int Level,string? Parent)>(StringComparer.Ordinal)
        {
            ["breeder"]=(5,null),
            ["researcher"]=(5,null),
            ["selection_expert"]=(10,"breeder"),
            ["propagation_expert"]=(10,"breeder"),
            ["gene_engineer"]=(10,"researcher"),
            ["geneticist"]=(10,"researcher")
        };
        Assert.Equal(expected.Count,config.Professions.Count);
        Assert.Equal(expected.Keys.OrderBy(key=>key,StringComparer.Ordinal),
            config.Professions.Select(item=>item.Key).OrderBy(key=>key,StringComparer.Ordinal));
        foreach(var profession in config.Professions)
        {
            Assert.True(expected.TryGetValue(profession.Key,out var layout));
            Assert.Equal(layout.Level,profession.Level);
            Assert.Equal(layout.Parent,profession.ParentKey);
            Assert.Equal("StardewGenetics.Base.profession."+profession.Key,profession.FullId);
            Assert.Equal("skill.genetics.profession."+profession.Key+".name",profession.NameKey);
            Assert.Equal("skill.genetics.profession."+profession.Key+".description",profession.DescriptionKey);
            Assert.Equal(profession.Key,profession.IconSpriteKey);
        }
        Assert.Equal(6,config.Professions.Select(item=>item.FullId).Distinct(StringComparer.Ordinal).Count());

        Assert.Equal(0.75,config.Effects.TraditionalBreedingCostMultiplier);
        Assert.Equal(1.0,config.Effects.SelectionEfficiencyMultiplier);
        Assert.Equal(1.25,config.Effects.PropagationEfficiencyMultiplier);
        Assert.Equal(0.8,config.Effects.NurseryResourceCostMultiplier);
        Assert.Equal(1.0,config.Effects.ResearchAndDetectionCostMultiplier);
        Assert.Equal(0.75,config.Effects.GeneEngineeringCostMultiplier);
        Assert.Equal(1.0,config.Effects.GeneticAnalysisEfficiencyMultiplier);

        string json=JsonSerializer.Serialize(config);
        Assert.True(GeneticsSkillConfig.TryParse(json,out var parsed));
        Assert.NotNull(parsed);
        Assert.Equal(config.SkillId,parsed!.SkillId);
        Assert.Equal(config.ExperienceCurve,parsed.ExperienceCurve);
        Assert.Equal(6,parsed.Professions.Count);
        Assert.Equal(0.75,parsed.Effects.TraditionalBreedingCostMultiplier);
    }

    [Fact]
    public void SkillConfigRejectsInvalidCurvesProfessionsAndEffectRanges()
    {
        Assert.False(GeneticsSkillConfig.TryParse(null,out _));
        Assert.False(GeneticsSkillConfig.TryParse("{",out _));

        var wrongId=GeneticsSkillConfig.Default();
        wrongId.SkillId="Other.genetics";
        Assert.False(wrongId.Valid());

        var shortCurve=GeneticsSkillConfig.Default();
        shortCurve.ExperienceCurve.RemoveAt(9);
        Assert.False(shortCurve.Valid());

        var duplicateCurve=GeneticsSkillConfig.Default();
        duplicateCurve.ExperienceCurve[4]=duplicateCurve.ExperienceCurve[3];
        Assert.False(duplicateCurve.Valid());

        var decreasingCurve=GeneticsSkillConfig.Default();
        decreasingCurve.ExperienceCurve[2]=100;
        Assert.False(decreasingCurve.Valid());

        var zeroCurve=GeneticsSkillConfig.Default();
        zeroCurve.ExperienceCurve[0]=0;
        Assert.False(zeroCurve.Valid());

        var tooLarge=GeneticsSkillConfig.Default();
        tooLarge.ExperienceCurve[9]=100_000_000;
        Assert.False(tooLarge.Valid());

        var duplicateProfession=GeneticsSkillConfig.Default();
        duplicateProfession.Professions[1]=duplicateProfession.Professions[0].Clone();
        Assert.False(duplicateProfession.Valid());

        var wrongLevel=GeneticsSkillConfig.Default();
        wrongLevel.Professions.Single(item=>item.Key=="breeder").Level=10;
        Assert.False(wrongLevel.Valid());

        var wrongParent=GeneticsSkillConfig.Default();
        wrongParent.Professions.Single(item=>item.Key=="selection_expert").ParentKey="researcher";
        Assert.False(wrongParent.Valid());

        var wrongFullId=GeneticsSkillConfig.Default();
        wrongFullId.Professions.Single(item=>item.Key=="geneticist").FullId="other";
        Assert.False(wrongFullId.Valid());

        var wrongNameKey=GeneticsSkillConfig.Default();
        wrongNameKey.Professions.Single(item=>item.Key=="researcher").NameKey="wrong";
        Assert.False(wrongNameKey.Valid());

        foreach(var (action,label) in new (Action<GeneticsSkillConfig>,string)[]
                {
                    (config=>config.Effects.TraditionalBreedingCostMultiplier=0.24,"cost below minimum"),
                    (config=>config.Effects.TraditionalBreedingCostMultiplier=1.01,"cost above neutral"),
                    (config=>config.Effects.ResearchAndDetectionCostMultiplier=0,"cost zero"),
                    (config=>config.Effects.GeneEngineeringCostMultiplier=double.NaN,"cost NaN"),
                    (config=>config.Effects.SelectionEfficiencyMultiplier=0.99,"efficiency below neutral"),
                    (config=>config.Effects.PropagationEfficiencyMultiplier=4.01,"efficiency above maximum"),
                    (config=>config.Effects.NurseryResourceCostMultiplier=0.24,"resource cost below minimum"),
                    (config=>config.Effects.NurseryResourceCostMultiplier=1.01,"resource cost above neutral"),
                    (config=>config.Effects.GeneticAnalysisEfficiencyMultiplier=double.PositiveInfinity,"efficiency infinity")
                })
        {
            var invalid=GeneticsSkillConfig.Default();
            action(invalid);
            Assert.False(invalid.Valid(),label);
        }
    }

    [Fact]
    public void SkillLocalizationAndIconsFollowBaseResourceConventions()
    {
        var english=LoadTranslations("default.json");
        var chinese=LoadTranslations("zh.json");
        var config=GeneticsSkillConfig.Default();
        var keys=new List<string>{config.NameKey,config.DescriptionKey};
        keys.AddRange(config.Professions.SelectMany(item=>new[]{item.NameKey,item.DescriptionKey}));
        foreach(var key in keys)
        {
            Assert.True(english.TryGetValue(key,out var en)&&!string.IsNullOrWhiteSpace(en),key);
            Assert.True(chinese.TryGetValue(key,out var zh)&&!string.IsNullOrWhiteSpace(zh),key);
            Assert.NotEqual(key,en);
            Assert.NotEqual(key,zh);
            Assert.NotEqual(en,zh);
        }
        Assert.Equal("Genetics",english[config.NameKey]);
        Assert.Equal("遗传学",chinese[config.NameKey]);
        Assert.Equal("Breeder",english["skill.genetics.profession.breeder.name"]);
        Assert.Equal("育种家",chinese["skill.genetics.profession.breeder.name"]);
        Assert.Equal("Gene Engineer",english["skill.genetics.profession.gene_engineer.name"]);
        Assert.Equal("基因工程师",chinese["skill.genetics.profession.gene_engineer.name"]);

        string baseDirectory=B2TestSupport.BaseDirectory();
        var spritePath=Path.Combine(baseDirectory,"assets","sprites","genetics_skill.png");
        Assert.True(File.Exists(spritePath));
        var pixels=DecodeRgba(spritePath,out int width,out int height);
        Assert.Equal(112,width);
        Assert.Equal(16,height);
        var tiles=new[]{0,16,32,48,64,80,96};
        foreach(var tileX in tiles)
        {
            bool anyOpaque=false;
            for(int y=0;y<16&&!anyOpaque;y++)
            {
                for(int x=0;x<16;x++)
                {
                    int index=((y*width)+(tileX+x))*4;
                    if(pixels[index+3]>0)
                    {
                        anyOpaque=true;
                        break;
                    }
                }
            }
            Assert.True(anyOpaque,$"Icon tile at x={tileX} is empty.");
        }

        using var spriteData=JsonDocument.Parse(File.ReadAllText(
            Path.Combine(baseDirectory,"assets","sprites","genetics_skill.json")));
        Assert.Equal(config.IconTexture,spriteData.RootElement.GetProperty("Texture").GetString());
        var sprites=spriteData.RootElement.GetProperty("Sprites");
        var expectedSpriteKeys=new[]{"skill"}.Concat(config.Professions.Select(item=>item.IconSpriteKey))
            .OrderBy(key=>key,StringComparer.Ordinal).ToArray();
        Assert.Equal(expectedSpriteKeys,sprites.EnumerateObject().Select(property=>property.Name)
            .OrderBy(key=>key,StringComparer.Ordinal).ToArray());
        Assert.Equal("0,0,16,16",sprites.GetProperty("skill").GetProperty("SourceRect").GetString());
        Assert.Equal("16,0,16,16",sprites.GetProperty("breeder").GetProperty("SourceRect").GetString());
        Assert.Equal("32,0,16,16",sprites.GetProperty("researcher").GetProperty("SourceRect").GetString());
        Assert.Equal("48,0,16,16",sprites.GetProperty("selection_expert").GetProperty("SourceRect").GetString());
        Assert.Equal("64,0,16,16",sprites.GetProperty("propagation_expert").GetProperty("SourceRect").GetString());
        Assert.Equal("80,0,16,16",sprites.GetProperty("gene_engineer").GetProperty("SourceRect").GetString());
        Assert.Equal("96,0,16,16",sprites.GetProperty("geneticist").GetProperty("SourceRect").GetString());

        var project=File.ReadAllText(Path.Combine(baseDirectory,"StardewGenetics.Base.csproj"));
        var script=File.ReadAllText(Path.Combine(B2TestSupport.RepoRoot(),"scripts","package-dev.ps1"));
        Assert.Contains("assets/sprites/genetics_skill.png",project,StringComparison.Ordinal);
        Assert.Contains("assets/sprites/genetics_skill.json",project,StringComparison.Ordinal);
        Assert.Contains("assets/sprites/genetics_skill.png",script,StringComparison.Ordinal);
        Assert.Contains("assets/sprites/genetics_skill.json",script,StringComparison.Ordinal);
    }

    private static byte[] DecodeRgba(string path,out int width,out int height)
    {
        var png=File.ReadAllBytes(path);
        Assert.True(png.Length>33&&png[0]==0x89&&png[1]==0x50&&png[2]==0x4E&&png[3]==0x47);
        width=ReadBigEndian(png,16);
        height=ReadBigEndian(png,20);
        Assert.Equal(8,png[24]);
        Assert.Equal(6,png[25]);
        using var compressed=new MemoryStream();
        int offset=8;
        while(offset+8<=png.Length)
        {
            int length=ReadBigEndian(png,offset);
            string type=System.Text.Encoding.ASCII.GetString(png,offset+4,4);
            if(type=="IDAT")compressed.Write(png,offset+8,length);
            offset+=12+length;
            if(type=="IEND")break;
        }
        compressed.Position=0;
        using var zlib=new ZLibStream(compressed,CompressionMode.Decompress);
        using var raw=new MemoryStream();
        zlib.CopyTo(raw);
        var data=raw.ToArray();
        int stride=width*4;
        var output=new byte[height*stride];
        var previous=new byte[stride];
        for(int y=0;y<height;y++)
        {
            int rowStart=y*(stride+1);
            int filter=data[rowStart];
            var current=new byte[stride];
            for(int x=0;x<stride;x++)
            {
                int rawByte=data[rowStart+1+x];
                int left=x>=4?current[x-4]:0;
                int up=previous[x];
                int upLeft=x>=4?previous[x-4]:0;
                current[x]=filter switch
                {
                    0=>(byte)rawByte,
                    1=>(byte)(rawByte+left),
                    2=>(byte)(rawByte+up),
                    3=>(byte)(rawByte+((left+up)/2)),
                    4=>(byte)(rawByte+Paeth(left,up,upLeft)),
                    _=>throw new InvalidDataException("Unsupported PNG filter.")
                };
            }
            Buffer.BlockCopy(current,0,output,y*stride,stride);
            previous=current;
        }
        return output;
    }

    private static int ReadBigEndian(byte[] bytes,int offset)=>
        (bytes[offset]<<24)|(bytes[offset+1]<<16)|(bytes[offset+2]<<8)|bytes[offset+3];

    private static int Paeth(int a,int b,int c)
    {
        int p=a+b-c;
        int pa=Math.Abs(p-a);
        int pb=Math.Abs(p-b);
        int pc=Math.Abs(p-c);
        if(pa<=pb&&pa<=pc)return a;
        if(pb<=pc)return b;
        return c;
    }

    [Fact]
    public void SkillRegistrationDependencyIsDeclaredOnlyByBaseWithConfiguredReference()
    {
        string root=B2TestSupport.RepoRoot();
        using var manifest=JsonDocument.Parse(File.ReadAllText(
            Path.Combine(root,"StardewGenetics.Base","manifest.json")));
        var dependencies=manifest.RootElement.GetProperty("Dependencies").EnumerateArray().ToArray();
        Assert.Equal(3,dependencies.Length);
        var host=Assert.Single(dependencies,item=>item.GetProperty("UniqueID").GetString()=="StardewGenetics.Host");
        Assert.True(host.GetProperty("IsRequired").GetBoolean());
        var ui=Assert.Single(dependencies,item=>item.GetProperty("UniqueID").GetString()=="focustense.StardewUI");
        Assert.True(ui.GetProperty("IsRequired").GetBoolean());
        var framework=Assert.Single(dependencies,item=>
            item.GetProperty("UniqueID").GetString()=="spacechase0.SpaceCore");
        Assert.True(framework.GetProperty("IsRequired").GetBoolean());
        Assert.Equal("1.28.4",framework.GetProperty("MinimumVersion").GetString());

        var project=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","StardewGenetics.Base.csproj"));
        Assert.Contains("<SpaceCorePath Condition=",project,StringComparison.Ordinal);
        Assert.Contains("$(GamePath)\\Mods\\SpaceCore",project,StringComparison.Ordinal);
        Assert.Contains("<HintPath>$(SpaceCorePath)\\SpaceCore.dll</HintPath>",project,StringComparison.Ordinal);
        Assert.Contains("<Private>false</Private>",project,StringComparison.Ordinal);
        Assert.Contains("ValidateSpaceCoreReference",project,StringComparison.Ordinal);
        Assert.DoesNotContain("C:\\",project,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("storygames",project,StringComparison.OrdinalIgnoreCase);

        foreach(var independent in new[]{"StardewGenetics.Core","StardewGenetics.Host"})
        {
            string independentProject=File.ReadAllText(
                Path.Combine(root,independent,independent+".csproj"));
            Assert.DoesNotContain("SpaceCore",independentProject,StringComparison.OrdinalIgnoreCase);
        }
        Assert.Equal(0.75,GeneticsSkillConfig.Default().Effects.TraditionalBreedingCostMultiplier);
        Assert.True(GeneticsSkillConfig.Default().Effects.TraditionalBreedingCostMultiplier>=0.25);
        Assert.Equal(1.25,GeneticsSkillConfig.Default().Effects.PropagationEfficiencyMultiplier);
        Assert.Equal(0.8,GeneticsSkillConfig.Default().Effects.NurseryResourceCostMultiplier);
    }

    [Fact]
    public void ContributionCountLimitReturnsExplicitResultWithoutMutatingStateOrBlockingKnowledge()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var reference=ContributionIdentity.DetectionReference("mat-existing");
        string existingEventId=ContributionIdentity.CreateEventId(ContributionKind.Detection,"1001",reference);
        var contributions=new List<ContributionRecord>(CodexSaveStateCodec.MaximumContributions);
        for(int i=0;i<CodexSaveStateCodec.MaximumContributions-1;i++)
        {
            contributions.Add(new ContributionRecord
            {
                EventId="sgce1-"+i.ToString("x64"),
                PlayerId="player-"+i.ToString(),
                Kind=ContributionKind.Observation,
                ReferenceKey="reference-"+i.ToString(),
                GameDay=i
            });
        }
        contributions.Add(new ContributionRecord
        {
            EventId=existingEventId,
            PlayerId="1001",
            Kind=ContributionKind.Detection,
            ReferenceKey=reference,
            GameDay=1
        });
        var state=new CodexSaveState {Contributions=contributions};
        string before=CodexSaveStateCodec.Encode(state);

        Assert.Equal(ContributionOutcome.Duplicate,ContributionLedger.Record(state,"1001",
            ContributionKind.Detection,reference,1,null,out var duplicate));
        Assert.Null(duplicate);
        Assert.Equal(CodexSaveStateCodec.MaximumContributions,state.Contributions.Count);
        Assert.Equal(before,CodexSaveStateCodec.Encode(state));

        var newReference=ContributionIdentity.DetectionReference("mat-new");
        Assert.Equal(ContributionOutcome.LimitReached,ContributionLedger.Record(state,"1001",
            ContributionKind.Detection,newReference,2,null,out var rejected));
        Assert.Null(rejected);
        Assert.Equal(CodexSaveStateCodec.MaximumContributions,state.Contributions.Count);
        Assert.Equal(before,CodexSaveStateCodec.Encode(state));

        var session=new CodexSession();
        session.LoadHost(state,true,"session-capacity");
        Assert.Equal(CodexMutationResult.CapacityExceeded,session.RecordContribution("1001",
            ContributionKind.Detection,newReference,2));
        Assert.Equal(1,session.Revision);
        Assert.Equal(before,CodexSaveStateCodec.Encode(session.State!));

        var parsnip=B2TestSupport.TrackMaterial(core,core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip")),
            "parsnip-capacity",1);
        Assert.Equal(CodexMutationResult.Applied,session.ObserveMaterial(parsnip,ObserveMode.Observe,
            catalog,core.Query));
        Assert.Equal(2,session.Revision);
        Assert.Equal(CodexMutationResult.CapacityExceeded,session.RecordContribution("2002",
            ContributionKind.Discovery,ContributionIdentity.SpeciesReference(
                B2TestSupport.SpeciesId("parsnip"),BaseOfficialContent.SchemaId,1),3));
        Assert.Equal(2,session.Revision);
        Assert.Equal(CodexMutationResult.Applied,session.RecordDetection("parsnip-capacity",parsnip,
            catalog,core.Query));
        Assert.Equal(3,session.Revision);
        string persisted=CodexSaveStateCodec.Encode(session.State!);
        Assert.True(CodexSaveStateCodec.TryDecode(persisted,out var reloaded));
        Assert.Equal(CodexSaveStateCodec.MaximumContributions,reloaded!.Contributions.Count);
        Assert.Contains(reloaded.Species,item=>item.SpeciesId==B2TestSupport.SpeciesId("parsnip"));
        Assert.Contains(reloaded.Detections,item=>item.MaterialId=="parsnip-capacity");
        var reloadSession=new CodexSession();
        reloadSession.LoadHost(reloaded,true,"session-reload");
        Assert.Equal(CodexMutationResult.CapacityExceeded,reloadSession.RecordContribution("1001",
            ContributionKind.Detection,newReference,4));
        Assert.Equal(1,reloadSession.Revision);
    }

    [Fact]
    public void JsonSizeLimitReturnsExplicitResultWithoutMutatingStateAndKeepsStateUsable()
    {
        var state=new CodexSaveState();
        state.Species.Add(new SpeciesKnowledgeEntry
        {
            SpeciesId="s",
            SchemaId="schema",
            SchemaVersion=1,
            Level=KnowledgeLevel.Observed,
            ObservedPloidies=new List<int>{2}
        });
        int baseLength=CodexSaveStateCodec.Encode(state).Length;
        int target=CodexSaveStateCodec.MaximumJsonLength-40;
        int pad=target-baseLength;
        Assert.True(pad>0);
        state.Species[0].SpeciesId="s"+new string('a',pad);
        Assert.Equal(CodexEncodeStatus.Ok,CodexSaveStateCodec.TryEncode(state,out var nearJson));
        Assert.Equal(target,nearJson!.Length);

        string before=nearJson;
        var reference=ContributionIdentity.DetectionReference("mat-size");
        Assert.Equal(ContributionOutcome.CapacityExceeded,ContributionLedger.Record(state,"1001",
            ContributionKind.Detection,reference,1,null,out var rejected));
        Assert.Null(rejected);
        Assert.Empty(state.Contributions);
        Assert.Equal(before,CodexSaveStateCodec.Encode(state));

        var session=new CodexSession();
        session.LoadHost(state,true,"session-size");
        Assert.Equal(CodexMutationResult.CapacityExceeded,session.RecordContribution("1001",
            ContributionKind.Detection,reference,1));
        Assert.Equal(1,session.Revision);
        Assert.Empty(state.Contributions);
        Assert.Equal(CodexMutationResult.Applied,session.SetDifficulty(ResearchDifficulty.Casual));
        Assert.Equal(ResearchDifficulty.Casual,state.Difficulty);
        Assert.Equal(CodexEncodeStatus.Ok,CodexSaveStateCodec.TryEncode(state,out _));

        var invalid=new CodexSaveState();
        invalid.Contributions.Add(new ContributionRecord
        {
            EventId="same",PlayerId="1",Kind=ContributionKind.Detection,ReferenceKey="ref",GameDay=1
        });
        invalid.Contributions.Add(new ContributionRecord
        {
            EventId="same",PlayerId="2",Kind=ContributionKind.Detection,ReferenceKey="ref",GameDay=1
        });
        Assert.Equal(CodexEncodeStatus.Invalid,CodexSaveStateCodec.TryEncode(invalid,out _));
        Assert.Throws<InvalidOperationException>(()=>CodexSaveStateCodec.Encode(invalid));

        var oversized=new CodexSaveState();
        oversized.Species.Add(new SpeciesKnowledgeEntry
        {
            SpeciesId=new string('b',CodexSaveStateCodec.MaximumJsonLength),
            SchemaId="schema",
            SchemaVersion=1,
            Level=KnowledgeLevel.Observed
        });
        Assert.Equal(CodexEncodeStatus.SizeLimitExceeded,CodexSaveStateCodec.TryEncode(oversized,out _));
        Assert.Throws<InvalidOperationException>(()=>CodexSaveStateCodec.Encode(oversized));
    }

    [Fact]
    public void MigrationReloadPreservesValidV2AndNeverOverwritesCorruptV2WithLegacy()
    {
        var validState=new CodexSaveState {Difficulty=ResearchDifficulty.Hard};
        validState.Species.Add(new SpeciesKnowledgeEntry
        {
            SpeciesId="sp.parsnip",
            SchemaId="schema.standard",
            SchemaVersion=1,
            Level=KnowledgeLevel.Observed,
            ObservedPloidies=new List<int>{2}
        });
        var reference=ContributionIdentity.DetectionReference("mat-v2");
        Assert.Equal(ContributionOutcome.Added,ContributionLedger.Record(validState,"1001",
            ContributionKind.Detection,reference,5,null,out _));
        string validV2=CodexSaveStateCodec.Encode(validState);

        var currentWins=new SaveStore();
        currentWins.Values[CodexSaveMigration.LegacySaveDataKey]=LegacyV1Json;
        currentWins.Values[CodexSaveMigration.CurrentSaveDataKey]=validV2;
        for(int attempt=0;attempt<2;attempt++)
        {
            var loaded=currentWins.Load();
            Assert.Equal(CodexLoadStatus.LoadedCurrent,loaded.Status);
            Assert.True(loaded.Writable);
            Assert.Equal(0,currentWins.Writes);
            Assert.Equal(validV2,currentWins.Values[CodexSaveMigration.CurrentSaveDataKey]);
            Assert.Equal(LegacyV1Json,currentWins.Values[CodexSaveMigration.LegacySaveDataKey]);
            Assert.Equal(ResearchDifficulty.Hard,loaded.State.Difficulty);
            Assert.Single(loaded.State.Contributions);
            Assert.Equal("1001",loaded.State.Contributions[0].PlayerId);
        }

        var corruptCurrent=new SaveStore();
        corruptCurrent.Values[CodexSaveMigration.LegacySaveDataKey]=LegacyV1Json;
        corruptCurrent.Values[CodexSaveMigration.CurrentSaveDataKey]="{corrupt-v2";
        for(int attempt=0;attempt<2;attempt++)
        {
            var blocked=corruptCurrent.Load();
            Assert.Equal(CodexLoadStatus.CurrentInvalid,blocked.Status);
            Assert.False(blocked.Writable);
            Assert.Equal(0,corruptCurrent.Writes);
            Assert.Empty(blocked.State.Species);
            Assert.Empty(blocked.State.Contributions);
            Assert.Equal("{corrupt-v2",corruptCurrent.Values[CodexSaveMigration.CurrentSaveDataKey]);
            Assert.Equal(LegacyV1Json,corruptCurrent.Values[CodexSaveMigration.LegacySaveDataKey]);
        }

        var corruptWrite=new SaveStore {CorruptWrite=true};
        corruptWrite.Values[CodexSaveMigration.LegacySaveDataKey]=LegacyV1Json;
        var failed=corruptWrite.Load();
        Assert.Equal(CodexLoadStatus.MigrationVerificationFailed,failed.Status);
        Assert.False(failed.Writable);
        Assert.Single(failed.State.Species);
        Assert.Equal(LegacyV1Json,corruptWrite.Values[CodexSaveMigration.LegacySaveDataKey]);
        Assert.Equal("{corrupt",corruptWrite.Values[CodexSaveMigration.CurrentSaveDataKey]);
        int writesBeforeReload=corruptWrite.Writes;
        var reloadBlocked=corruptWrite.Load();
        Assert.Equal(CodexLoadStatus.CurrentInvalid,reloadBlocked.Status);
        Assert.False(reloadBlocked.Writable);
        Assert.Equal(writesBeforeReload,corruptWrite.Writes);
        Assert.Equal(LegacyV1Json,corruptWrite.Values[CodexSaveMigration.LegacySaveDataKey]);
        Assert.Equal("{corrupt",corruptWrite.Values[CodexSaveMigration.CurrentSaveDataKey]);

        var retryStore=new SaveStore {FailWrite=true};
        retryStore.Values[CodexSaveMigration.LegacySaveDataKey]=LegacyV1Json;
        var retryFailed=retryStore.Load();
        Assert.Equal(CodexLoadStatus.MigrationWriteFailed,retryFailed.Status);
        Assert.False(retryFailed.Writable);
        Assert.Equal(LegacyV1Json,retryStore.Values[CodexSaveMigration.LegacySaveDataKey]);
        Assert.False(retryStore.Values.ContainsKey(CodexSaveMigration.CurrentSaveDataKey));
        retryStore.FailWrite=false;
        var migrated=retryStore.Load();
        Assert.Equal(CodexLoadStatus.Migrated,migrated.Status);
        Assert.True(migrated.Writable);
        int writesAfterMigration=retryStore.Writes;
        string migratedJson=retryStore.Values[CodexSaveMigration.CurrentSaveDataKey];
        var afterReload=retryStore.Load();
        Assert.Equal(CodexLoadStatus.LoadedCurrent,afterReload.Status);
        Assert.True(afterReload.Writable);
        Assert.Equal(writesAfterMigration,retryStore.Writes);
        Assert.Equal(migratedJson,retryStore.Values[CodexSaveMigration.CurrentSaveDataKey]);
        Assert.Equal(LegacyV1Json,retryStore.Values[CodexSaveMigration.LegacySaveDataKey]);
    }
}
