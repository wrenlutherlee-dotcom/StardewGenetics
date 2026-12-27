using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using StardewGenetics.Core.Api;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B4AssetsAndSyncTests
{
    private static string ReadFile(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{B2TestSupport.RepoRoot()}.Concat(parts).ToArray()));

    private static Dictionary<string,string> LoadTranslations(string file)
    {
        using var document=JsonDocument.Parse(File.ReadAllText(
            Path.Combine(B2TestSupport.BaseDirectory(),"i18n",file)));
        return document.RootElement.EnumerateObject()
            .ToDictionary(property=>property.Name,property=>property.Value.GetString()??string.Empty,
                StringComparer.Ordinal);
    }

    [Fact]
    public void WorkbenchViewAndSpritesExposeFormalPlayerUiBindings()
    {
        var view=ReadFile("StardewGenetics.Base","assets","views","BreedingWorkbench.sml");
        foreach(var expected in new[]
                {
                    "*repeat={Pages}","click=|^SelectPage(this)|","click=|^StartNursery()|","click=|^StartBatch()|",
                    "click=|^RunPrediction()|","click=|^RunHighPrecisionPrediction()|","click=|^CancelPrediction()|",
                    "click=|^ClaimBatch(this)|","click=|^SelectFirst(this)|","click=|^SelectSecond(this)|",
                    "click=|^ToggleTargetTrait(this)|","click=|^SelectPredictionMode(this)|",
                    "click=|^OpenGeneBank()|","*repeat={Entries}","*repeat={Batches}","*repeat={TargetTraits}",
                    "*repeat={PredictionModes}","*repeat={PredictionOutcomeRows}","*repeat={PredictionGenotypeRows}",
                    "*repeat={PredictionPhenotypeRows}","*repeat={PredictionPloidyRows}",
                    "*repeat={PredictionChromosomeRows}","*repeat={PredictionLinkageRows}",
                    "*repeat={PredictionTargetRows}","text={<>NurseryQuantityText}","text={<>BatchQuantityText}",
                    "text={CompatibilityText}","text={NurseryCostPreview}","text={BatchDurationPreview}",
                    "text={PredictionStrategyLabel}","text={PredictionReasonLabel}","text={PredictionUncertaintyLabel}",
                    "*if={IsReadOnly}","*if={ShowNurseryControls}","*if={ShowBatchControls}",
                    "*if={ShowPredictionControls}","*if={HasPrediction}","*if={HasNoPrediction}",
                    "@Mods/StardewGenetics.Base/Sprites/breeding:flask",
                    "@Mods/StardewGenetics.Base/Sprites/breeding:chart","<scrollable"
                })
            Assert.Contains(expected,view,StringComparison.Ordinal);
        Assert.DoesNotContain("GeneticsBrowser",view,StringComparison.Ordinal);

        var methods=typeof(BreedingWorkbenchViewModel).GetMethods(BindingFlags.Public|BindingFlags.Instance)
            .Select(method=>method.Name).ToHashSet(StringComparer.Ordinal);
        foreach(var method in new[]
                {
                    "SelectPage","NextPage","PreviousPage","SelectPredictionMode","ToggleTargetTrait",
                    "IncreaseQuantity","DecreaseQuantity","MaxQuantity","SelectFirst","SelectSecond",
                    "StartNursery","StartBatch","RunPrediction","RunHighPrecisionPrediction","CancelPrediction",
                    "ClaimBatch","OpenGeneBank","Refresh"
                })
            Assert.Contains(method,methods);
        foreach(var property in new[]
                {
                    "Title","Subtitle","Pages","Entries","Batches","HasPrediction","HasNoPrediction",
                    "PredictionHeader","PredictionStrategyLabel","PredictionReasonLabel","PredictionSampleLabel",
                    "PredictionUncertaintyLabel","PredictionViableRateLabel","PredictionFertilityRateLabel",
                    "PredictionTargetLabel","PredictionGenotypeRows","PredictionPhenotypeRows",
                    "PredictionPloidyRows","PredictionChromosomeRows","PredictionLinkageRows",
                    "PredictionTargetRows","TargetTraits","PredictionModes","CompatibilityText","SelectionText",
                    "NurseryCostPreview","BatchDurationPreview","ReductionPreview","MaxAttemptsPreview",
                    "StartOperationLabel","SecondaryOperationLabel","IsReadOnly","IsGuestReadOnly","ReadOnlyReason",
                    "CanWrite","StatusLabel","LastErrorLabel","ShowTargetSelection","ShowNurseryControls",
                    "ShowBatchControls","ShowPredictionControls"
                })
            Assert.NotNull(typeof(BreedingWorkbenchViewModel).GetProperty(property,
                BindingFlags.Public|BindingFlags.Instance));

        var sprites=new Dictionary<string,(int Width,int Height)>
        {
            ["workbench.png"]=(16,32),["seedlings.png"]=(256,48),["breeding.png"]=(96,16)
        };
        foreach(var (name,size) in sprites)
        {
            string path=Path.Combine(B2TestSupport.BaseDirectory(),"assets","sprites",name);
            Assert.True(File.Exists(path),name);
            var bytes=File.ReadAllBytes(path);
            Assert.Equal(new byte[]{0x89,0x50,0x4E,0x47},bytes.Take(4).ToArray());
            int width=(bytes[16]<<24)|(bytes[17]<<16)|(bytes[18]<<8)|bytes[19];
            int height=(bytes[20]<<24)|(bytes[21]<<16)|(bytes[22]<<8)|bytes[23];
            Assert.Equal(size.Width,width);
            Assert.Equal(size.Height,height);
        }
        using var spriteData=JsonDocument.Parse(ReadFile("StardewGenetics.Base","assets","sprites","breeding.json"));
        Assert.Equal("Mods/StardewGenetics.Base/Sprites/breeding",
            spriteData.RootElement.GetProperty("Texture").GetString());
        foreach(var name in new[]{"flask","parent","chart","seed","batch","cycle"})
            Assert.True(spriteData.RootElement.GetProperty("Sprites").TryGetProperty(name,out _),name);

        var content=ReadFile("StardewGenetics.Base","Gameplay","WorkbenchContent.cs")+
            ReadFile("StardewGenetics.Base","Gameplay","FinalContentAssets.cs");
        foreach(var expected in new[]
                {
                    "Data/Objects","Data/BigCraftables","Data/CraftingRecipes","Data/Crops",
                    "BaseOfficialContent.WorkbenchId","BaseOfficialContent.SeedlingItemPrefix",
                    "BaseOfficialContent.BreedingContentAssetName","EnsureRecipeKnown"
                })
            Assert.Contains(expected,content,StringComparison.Ordinal);
    }

    [Fact]
    public void BreedingTranslationsCoverNewKeysAndSeedlingItemsInBothLanguages()
    {
        var english=LoadTranslations("default.json");
        var chinese=LoadTranslations("zh.json");
        Assert.Equal(english.Keys.OrderBy(key=>key,StringComparer.Ordinal),
            chinese.Keys.OrderBy(key=>key,StringComparer.Ordinal));
        var baseDirectory=B2TestSupport.BaseDirectory();
        var pattern=new Regex("\"((?:workbench|breeding|item\\.seedling)\\.[A-Za-z0-9._-]+)\"");
        var usedKeys=new HashSet<string>(StringComparer.Ordinal);
        foreach(var file in Directory.GetFiles(baseDirectory,"*.cs",SearchOption.AllDirectories)
            .Where(path=>!path.Contains(Path.Combine("Tests",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("bin",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("obj",string.Empty),StringComparison.Ordinal)))
        {
            foreach(Match match in pattern.Matches(File.ReadAllText(file)))
                usedKeys.Add(match.Groups[1].Value);
        }
        usedKeys.RemoveWhere(key=>key.EndsWith(".",StringComparison.Ordinal)||
            key=="breeding.json"||key.StartsWith("breeding.unlock.",StringComparison.Ordinal));
        foreach(var key in usedKeys)
        {
            Assert.True(english.ContainsKey(key),$"Missing English key '{key}'.");
            Assert.True(chinese.ContainsKey(key),$"Missing Chinese key '{key}'.");
            Assert.False(string.IsNullOrWhiteSpace(english[key]),key);
            Assert.False(string.IsNullOrWhiteSpace(chinese[key]),key);
            Assert.True(english[key]!=chinese[key],key);
        }
        foreach(var key in new[]
                {
                    "workbench.title","workbench.subtitle","workbench.description","workbench.page.nursery",
                    "workbench.page.self","workbench.page.cross","workbench.page.prediction","workbench.nursery.cost",
                    "breeding.prediction.strategy.exact","breeding.prediction.strategy.approximate",
                    "workbench.readonly.guest","workbench.action.open-bank","workbench.batch.claim",
                    "breeding.compatible.yes","breeding.compatible.infertile","breeding.denominator.attempts",
                    "breeding.denominator.offspring","breeding.prediction.estimate.note",
                    "breeding.prediction.target.result","workbench.error.insufficient_money"
                })
        {
            Assert.True(english.ContainsKey(key),key);
            Assert.True(chinese.ContainsKey(key),key);
            Assert.True(english[key]!=chinese[key],key);
        }
        foreach(var slug in BaseOfficialContent.SpeciesSlugs)
        {
            string key="item.seedling."+slug;
            Assert.True(english.ContainsKey(key),key);
            Assert.True(chinese.ContainsKey(key),key);
            Assert.False(string.IsNullOrWhiteSpace(english[key]),key);
            Assert.False(string.IsNullOrWhiteSpace(chinese[key]),key);
            Assert.True(english[key]!=chinese[key],key);
        }
    }

    [Fact]
    public void PackagingAndConfigIncludeBreedingResourcesAndInputDefaults()
    {
        var script=ReadFile("scripts","package-dev.ps1");
        var project=ReadFile("StardewGenetics.Base","StardewGenetics.Base.csproj");
        foreach(var asset in new[]
                {
                    "assets/breeding.json","assets/views/BreedingWorkbench.sml",
                    "assets/sprites/workbench.png","assets/sprites/seedlings.png",
                    "assets/sprites/breeding.png","assets/sprites/breeding.json"
                })
        {
            Assert.Contains(asset,script,StringComparison.Ordinal);
            Assert.Contains(asset,project,StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(new[]{B2TestSupport.BaseDirectory()}
                .Concat(asset.Split('/')).ToArray())),asset);
        }
        var config=new BaseConfig();
        Assert.Equal("F7",config.OpenCodexKey);
        Assert.Equal("LeftShift",config.InspectKey);
        Assert.Equal("F9",config.OpenGeneBankKey);
        Assert.Equal("MouseRight",config.UprootKey);
        Assert.Equal("LeftShift",config.UprootModifier);
        config.UprootKey="  ";
        config.UprootModifier="";
        config.Normalize();
        Assert.Equal("MouseRight",config.UprootKey);
        Assert.Equal("LeftShift",config.UprootModifier);
    }

    [Fact]
    public void GuestSyncValidatesProtocolAndCarriesOnlyFilteredSummary()
    {
        var batches=new[]
        {
            new HostBreedingBatchView("b1","Self",B4PredictionEnv.SelfRule,B4PredictionEnv.SpeciesId,
                HostBreedingBatchStatus.InProgress,1,2,10,3,Array.Empty<HostBreedingParentView>(),
                Array.Empty<HostBreedingAttemptView>(),Array.Empty<HostBreedingOutputView>()),
            new HostBreedingBatchView("b2","Cross",B4PredictionEnv.CrossRule,B4PredictionEnv.SpeciesId,
                HostBreedingBatchStatus.Ready,2,3,5,2,Array.Empty<HostBreedingParentView>(),
                Array.Empty<HostBreedingAttemptView>(),Array.Empty<HostBreedingOutputView>())
        };
        var shared=BreedingSharedSync.FromBatches(batches);
        Assert.Equal(2,shared.Count);
        Assert.All(shared,batch=>Assert.True(BreedingSharedSync.Valid(batch)));
        var views=BreedingSharedSync.ToBatches(shared);
        Assert.Equal(2,views.Count);
        Assert.All(views,view=>Assert.Empty(view.Parents));
        Assert.All(views,view=>Assert.Empty(view.AttemptResults));
        Assert.All(views,view=>Assert.Empty(view.Outputs));
        Assert.Equal(HostBreedingBatchStatus.Ready,views[1].Status);

        var session=new BreedingGuestSession();
        var message=new BreedingGuestSyncMessage
        {
            SessionId="session-1",
            Revision=1,
            Difficulty=ResearchDifficulty.Normal,
            CodexRevision=7,
            Batches=shared.ToList()
        };
        Assert.False(session.Apply(message,ResearchDifficulty.Hard,7));
        Assert.False(session.Apply(message,ResearchDifficulty.Normal,8));
        Assert.True(session.Apply(message,ResearchDifficulty.Normal,7));
        Assert.True(session.IsSynchronized);
        Assert.True(session.MatchesCodexState(ResearchDifficulty.Normal,7));
        Assert.Equal(2,session.Batches.Count);
        Assert.False(session.Apply(message with{Revision=1},ResearchDifficulty.Normal,7));
        Assert.False(session.Apply(message with{SessionId="session-2",Revision=2},ResearchDifficulty.Normal,7));
        Assert.True(session.Apply(message with{Revision=2},ResearchDifficulty.Normal,7));
        Assert.False(session.Apply(message with{Version=2,Revision=3},ResearchDifficulty.Normal,7));
        Assert.False(session.Apply(message with{Revision=3,Batches=new List<BreedingSharedBatch>{new BreedingSharedBatch{BatchId="bad",Kind="Self",Status="Invalid",SubmittedDay=0,ReadyDay=0,Attempts=1,OutputCount=0}}},ResearchDifficulty.Normal,7));
        Assert.True(session.Apply(message with{Revision=3},ResearchDifficulty.Normal,7));
        session.Reset();
        Assert.False(session.IsSynchronized);
    }

    [Fact]
    public void HostApiBreedingCapabilityIsCompatibleAndIdempotentWithAuthorization()
    {
        var installed=new HashSet<string>{BaseOfficialContent.OwnerId};
        bool initialized=true,available=true,canWrite=true;
        var role=HostMultiplayerRole.Host;
        int calls=0;
        var api=new StartupApi(id=>installed.Contains(id),
            isInitialized:()=>initialized,
            saveSessionAvailable:()=>available,
            canWrite:()=>canWrite,
            role:()=>role,
            breedingSnapshot:_=>new HostBreedingSnapshot(HostBreedingReadStatus.Available,null,3,4,5,
                Array.Empty<HostBreedingBatchView>()),
            breedingOperation: (_,request)=>{
                calls++;
                return new HostBreedingOperationResult(HostOperationStatus.Completed,BatchId:"batch-1",
                    CreatedCount:1,OutputCount:1);
            });
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.Breeding));
        Assert.Contains(nameof(IGeneticsHostBreeding),api.GetType().GetInterfaces().Select(item=>item.Name));
        var status=api.GetStatus();
        Assert.Equal("0.3.0-alpha",status.ApiVersion);
        Assert.True(BaseHostApiContract.Evaluate(api).Success);

        var snapshot=api.GetBreeding(BaseOfficialContent.OwnerId);
        Assert.Equal(HostBreedingReadStatus.Available,snapshot.Status);
        Assert.Equal(HostBreedingReadStatus.Unauthorized,api.GetBreeding("Other").Status);
        role=HostMultiplayerRole.Guest;
        Assert.Equal(HostBreedingReadStatus.Unauthorized,api.GetBreeding(BaseOfficialContent.OwnerId).Status);
        var request=new HostBreedingRequest("request-1",HostBreedingAction.Nursery,3,4,SourceSlot:0,Quantity:1,
            ExpectedSourceQuantity:1,ExpectedMaterialId:"mat-1",FeePerItem:20);
        Assert.Equal(HostOperationStatus.Unauthorized,
            api.SubmitBreedingOperation(BaseOfficialContent.OwnerId,request).Status);
        role=HostMultiplayerRole.Host;
        var first=api.SubmitBreedingOperation(BaseOfficialContent.OwnerId,request);
        Assert.Equal(HostOperationStatus.Completed,first.Status);
        Assert.Equal("batch-1",first.BatchId);
        var second=api.SubmitBreedingOperation(BaseOfficialContent.OwnerId,request);
        Assert.Equal(HostOperationStatus.Reused,second.Status);
        Assert.Equal(1,calls);
        var conflict=api.SubmitBreedingOperation(BaseOfficialContent.OwnerId,request with{Quantity=2});
        Assert.Equal(HostOperationStatus.Rejected,conflict.Status);
        Assert.Equal("host.request.conflict",conflict.ErrorCode);
        canWrite=false;
        Assert.Equal(HostOperationStatus.Unavailable,
            api.SubmitBreedingOperation(BaseOfficialContent.OwnerId,request with{RequestId="request-2"}).Status);
        canWrite=true;
        available=false;
        Assert.Equal(HostOperationStatus.Unavailable,
            api.SubmitBreedingOperation(BaseOfficialContent.OwnerId,request with{RequestId="request-3"}).Status);
        Assert.Equal(HostBreedingReadStatus.Unavailable,api.GetBreeding(BaseOfficialContent.OwnerId).Status);
        available=true;
        initialized=false;
        Assert.Equal(HostBreedingReadStatus.Uninitialized,api.GetBreeding(BaseOfficialContent.OwnerId).Status);
        Assert.Equal(HostOperationStatus.Uninitialized,
            api.SubmitBreedingOperation(BaseOfficialContent.OwnerId,request with{RequestId="request-4"}).Status);
    }
}
