using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using StardewGenetics.Core.Api;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B72TastingBoundaryTests
{
    private static string ReadProduction(string relativePath)=>File.ReadAllText(
        Path.Combine(new[]{B2TestSupport.RepoRoot()}.Concat(relativePath.Split('/')).ToArray()));

    [Fact]
    public void PublicApiVersionsSecurityGatesAndDependenciesRemainClosed()
    {
        string repo=B2TestSupport.RepoRoot();
        string baseDir=B2TestSupport.BaseDirectory();
        Assert.Equal("0.3.0-alpha",GeneticsApiVersion.Current);
        var breeding=BaseBreedingConfig.ParseSingle(File.ReadAllText(
            Path.Combine(baseDir,"assets","breeding.json")));
        Assert.False(breeding.Progression.RealExperienceSettlementEnabled);
        Assert.False(breeding.Progression.DailyPracticeSummaryEnabled);
        string network=File.ReadAllText(Path.Combine(repo,"StardewGenetics.Host","SmapiNetworkAdapter.cs"));
        Assert.Contains("RealRemoteWritesEnabled=false",network,StringComparison.Ordinal);
        string? packageVersion=null;
        foreach(var projectPath in new[]
                {
                    "StardewGenetics.Core/StardewGenetics.Core.csproj",
                    "StardewGenetics.Host/StardewGenetics.Host.csproj",
                    "StardewGenetics.Base/StardewGenetics.Base.csproj"
                })
        {
            string projectText=ReadProduction(projectPath);
            string version=Regex.Match(projectText,@"<Version>([^<]+)</Version>").Groups[1].Value;
            Assert.False(string.IsNullOrWhiteSpace(version),projectPath);
            Assert.Contains($"<Version>{version}</Version>",projectText,StringComparison.Ordinal);
            packageVersion??=version;
            Assert.Equal(packageVersion,version);
        }
        foreach(var manifestPath in new[]
                {
                    "StardewGenetics.Host/manifest.json","StardewGenetics.Base/manifest.json"
                })
        {
            using var manifest=JsonDocument.Parse(ReadProduction(manifestPath));
            Assert.Equal(packageVersion,manifest.RootElement.GetProperty("Version").GetString());
        }

        var coreFiles=Directory.GetFiles(Path.Combine(repo,"StardewGenetics.Core"),"*.cs",SearchOption.AllDirectories)
            .Where(path=>!path.Contains(Path.Combine("Tests",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("bin",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("obj",string.Empty),StringComparison.Ordinal));
        Assert.All(coreFiles,path=>Assert.DoesNotContain("Tasting",File.ReadAllText(path),StringComparison.Ordinal));
        var hostFiles=Directory.GetFiles(Path.Combine(repo,"StardewGenetics.Host"),"*.cs",SearchOption.AllDirectories)
            .Where(path=>!path.Contains(Path.Combine("bin",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("obj",string.Empty),StringComparison.Ordinal));
        Assert.All(hostFiles,path=>Assert.DoesNotContain("Tasting",File.ReadAllText(path),StringComparison.Ordinal));
        foreach(var publicApiFile in new[]
                {
                    "IGeneticsHostApi.cs","IGeneticsHostBreeding.cs","IGeneticsHostEngineering.cs",
                    "IGeneticsHostGeneBank.cs","IGeneticsHostGameplayPolicies.cs","StartupApi.cs",
                    "HostGameplayPolicies.cs"
                })
        {
            string text=ReadProduction("StardewGenetics.Host/"+publicApiFile);
            Assert.DoesNotContain("Tasting",text,StringComparison.Ordinal);
            Assert.DoesNotContain("StackFingerprint",text,StringComparison.Ordinal);
        }
        Assert.DoesNotContain(typeof(HostApiCapabilities).GetEnumNames(),
            name=>name.Contains("Tasting",StringComparison.OrdinalIgnoreCase)||
                name.Contains("StackFingerprint",StringComparison.OrdinalIgnoreCase));

        string baseProject=ReadProduction("StardewGenetics.Base/StardewGenetics.Base.csproj");
        Assert.Equal(2,Regex.Matches(baseProject,@"<ProjectReference ").Count);
        Assert.Single(Regex.Matches(baseProject,@"<PackageReference "));
        Assert.DoesNotContain("Automate",baseProject,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GenericModConfigMenu",baseProject,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ContentPatcher",baseProject,StringComparison.OrdinalIgnoreCase);
        Assert.Equal(16,BaseOfficialContent.BaseEffectNames.Length);
        Assert.Equal(46,BaseOfficialContent.SpeciesSlugs.Length);
        var asset=BaseEvaluationContent.LoadAsset(baseDir);
        Assert.Equal(new[]
        {
            B72TestSupport.Acidity,B72TestSupport.Aroma,B72TestSupport.Spiciness,B72TestSupport.Sweetness
        }.OrderBy(value=>value,StringComparer.Ordinal).ToArray(),
            asset[BaseOfficialContent.OwnerId].Tasting!.SensoryEffectIds!.OrderBy(value=>value,StringComparer.Ordinal).ToArray());
        Assert.Equal(1,asset[BaseOfficialContent.OwnerId].ProcessingMappings!.ContractVersion);
        Assert.Equal("Active",asset[BaseOfficialContent.OwnerId].ProcessingMappings!.Status);
        Assert.Equal(9,asset[BaseOfficialContent.OwnerId].ProcessingMappings!.Rules!.Count);
        Assert.Equal(new[]{"RawMaterial"},Enum.GetNames(typeof(TastingSubjectKind)));
    }

    [Fact]
    public void ProductionTastingTypesStayInternalAndAvoidThirdPartyOrAutomationIntegration()
    {
        foreach(var type in new[]
                {
                    typeof(TastingContract),typeof(TastingLedger),typeof(TastingSaveState),
                    typeof(TastingSaveStateCodec),typeof(TastingStateIndex),typeof(TastingPersistenceController),
                    typeof(TastingPendingTracker),typeof(TastingSensoryProjector),typeof(TastingStackFingerprint),
                    typeof(TastingStackCompatibilityProbe),typeof(TastingStackPatchInfo),
                    typeof(TastingStackCloneProbe),typeof(TastingFeedbackFormatter),typeof(TastingAuthority),
                    typeof(TastingEatingAuthority),typeof(TastingKnowledgeVisibility)
                })
            Assert.False(type.IsPublic,type.FullName);
        string baseDir=B2TestSupport.BaseDirectory();
        var files=Directory.GetFiles(Path.Combine(baseDir,"Gameplay","Tasting"),"*.cs")
            .Concat(new[]
            {
                Path.Combine(baseDir,"TastingRuntime.cs"),Path.Combine(baseDir,"SmapiTastingHook.cs"),
                Path.Combine(baseDir,"SmapiTastingRuntimeProbe.cs")
            }).ToArray();
        Assert.NotEmpty(files);
        foreach(var file in files)
        {
            string text=File.ReadAllText(file);
            Assert.DoesNotMatch(new Regex(
                @"^\s*public\s+(sealed\s+|static\s+|abstract\s+)?(class|record|enum|interface|struct)\b",
                RegexOptions.Multiline),text);
            foreach(var forbidden in new[]
                    {
                        "Automate","SpaceCore","GenericModConfigMenu","ContentPatcher",
                        "RealRemoteWritesEnabled=true","RealExperienceSettlementEnabled=true",
                        "DailyPracticeSummaryEnabled=true","RecordContribution","ProgressionEngine",
                        "AddCustomSkillExperience","SubmitOperation","SubmitGeneBankOperation"
                    })
                Assert.DoesNotContain(forbidden,text,StringComparison.OrdinalIgnoreCase);
        }
        var config=ReadProduction("StardewGenetics.Base/BaseConfig.cs");
        Assert.DoesNotContain("OpenTastingKey",config,StringComparison.Ordinal);
        Assert.DoesNotContain("InspectTastingKey",config,StringComparison.Ordinal);
        string modEntry=ReadProduction("StardewGenetics.Base/ModEntry.cs");
        foreach(var lifecycle in new[]
                {
                    "tastingRuntime?.AttachHost","tastingRuntime?.OnSaveLoaded",
                    "tastingRuntime?.OnHostSaveSessionChanged","tastingRuntime?.OnReturnedToTitle",
                    "tastingRuntime?.OnDayStarted","tastingRuntime?.OnSaving","tastingRuntime?.OnUpdateTicked",
                    "tastingRuntime?.DetachHost","SmapiTastingHook.Install"
                })
            Assert.Contains(lifecycle,modEntry,StringComparison.Ordinal);
        string runtime=ReadProduction("StardewGenetics.Base/TastingRuntime.cs");
        Assert.Contains("SmapiTastingRuntimeProbe.ProbeStaticStackContract",runtime,StringComparison.Ordinal);
        Assert.Contains("TastingEatingAuthority.IsObservedFarmer",runtime,StringComparison.Ordinal);
        Assert.Contains("pending.ConfirmConsumption(evidence,payloadFingerprint,tickCounter,state.Snapshot)",
            runtime,StringComparison.Ordinal);
        string probe=ReadProduction("StardewGenetics.Base/SmapiTastingRuntimeProbe.cs");
        Assert.Contains("Harmony.GetPatchInfo(method)",probe,StringComparison.Ordinal);
        Assert.Contains("TastingStackCompatibilityProbe.IsAllowedPatchOwner",probe,StringComparison.Ordinal);
        Assert.Contains("nameof(Item.canStackWith)",probe,StringComparison.Ordinal);
        Assert.Contains("TastingStackCompatibilityProbe.CanConfirmStaticContract",probe,StringComparison.Ordinal);
    }

    [Fact]
    public void HostStackExtractionRemainsInternalAndMatchesBaseBindingKeys()
    {
        Assert.Equal(HostStackContract.MaterialBindingKey,TastingContract.MaterialBindingKey);
        Assert.Equal(HostStackContract.CarrierBindingKey,TastingContract.CarrierBindingKey);
        Assert.Equal("StardewGenetics.Host/material",HostStackContract.MaterialBindingKey);
        Assert.Equal("StardewGenetics.Host/inheritanceCarrier",HostStackContract.CarrierBindingKey);
        string fingerprint=ReadProduction("StardewGenetics.Host/SmapiItemFingerprint.cs");
        Assert.Contains("HostStackContract.ComputeFingerprint",fingerprint,StringComparison.Ordinal);
        string executor=ReadProduction("StardewGenetics.Host/HostJointTransactionExecutor.cs");
        Assert.Contains("HostStackContract.IsMergeCompatible",executor,StringComparison.Ordinal);
        Assert.Contains("SmapiItemFingerprint.View",executor,StringComparison.Ordinal);
        Assert.Contains("HostStackContract.MaterialBindingKey",
            ReadProduction("StardewGenetics.Host/HostGeneBank.cs"),StringComparison.Ordinal);
        Assert.Contains("HostStackContract.CarrierBindingKey",
            ReadProduction("StardewGenetics.Host/HostEngineering.cs"),StringComparison.Ordinal);
        Assert.False(typeof(HostStackContract).IsPublic);
        Assert.False(typeof(HostStackView).IsPublic);
    }

    [Fact]
    public void TastingLocalizationKeysAreCompleteAndBilingual()
    {
        var english=new Dictionary<string,string>(StringComparer.Ordinal);
        var chinese=new Dictionary<string,string>(StringComparer.Ordinal);
        using(var document=JsonDocument.Parse(File.ReadAllText(
            Path.Combine(B2TestSupport.BaseDirectory(),"i18n","default.json"))))
        {
            foreach(var property in document.RootElement.EnumerateObject())
                english[property.Name]=property.Value.GetString()??string.Empty;
        }
        using(var document=JsonDocument.Parse(File.ReadAllText(
            Path.Combine(B2TestSupport.BaseDirectory(),"i18n","zh.json"))))
        {
            foreach(var property in document.RootElement.EnumerateObject())
                chinese[property.Name]=property.Value.GetString()??string.Empty;
        }
        var keys=new List<string>
        {
            "tasting.feedback.title","tasting.feedback.unknown-item","tasting.sensory.none",
            "tasting.sensory.generic","tasting.conclusion.grade",
            "tasting.band.none","tasting.band.subtle","tasting.band.moderate","tasting.band.strong","tasting.band.intense"
        };
        foreach(var effect in new[]{"sweetness","acidity","aroma","spiciness"})
            foreach(var band in new[]{"none","subtle","moderate","strong","intense"})
                keys.Add("tasting.sensory."+effect+"."+band);
        foreach(var key in keys)
        {
            Assert.True(english.TryGetValue(key,out var en),key);
            Assert.True(chinese.TryGetValue(key,out var zh),key);
            Assert.False(string.IsNullOrWhiteSpace(en),key);
            Assert.False(string.IsNullOrWhiteSpace(zh),key);
            Assert.NotEqual(key,en);
            Assert.NotEqual(key,zh);
            Assert.NotEqual(en,zh);
        }
        foreach(var band in Enum.GetValues<SensoryBand>())
        {
            var observations=new[]{new SensoryObservation(B72TestSupport.Sweetness,band)};
            string en=TastingFeedbackFormatter.Format("Parsnip",observations,TastingConclusion.Ordinary,
                B2TestSupport.FileTranslator("default.json"));
            string zh=TastingFeedbackFormatter.Format("防风草",observations,TastingConclusion.Ordinary,
                B2TestSupport.FileTranslator("zh.json"));
            Assert.Contains("Parsnip",en,StringComparison.Ordinal);
            Assert.Contains("防风草",zh,StringComparison.Ordinal);
            Assert.DoesNotContain("tasting.",en,StringComparison.Ordinal);
            Assert.DoesNotContain("tasting.",zh,StringComparison.Ordinal);
            Assert.DoesNotContain("evaluation.grade.",en,StringComparison.Ordinal);
            Assert.DoesNotContain("evaluation.grade.",zh,StringComparison.Ordinal);
        }
    }

    [Fact]
    public void FeedbackDisabledStillRecordsAndSaveLifecycleClearsSnapshots()
    {
        string runtime=ReadProduction("StardewGenetics.Base/TastingRuntime.cs");
        int recordIndex=runtime.IndexOf("var result=controller.TryRecord(",StringComparison.Ordinal);
        int feedbackIndex=runtime.IndexOf("if(config.ShowTastingFeedback)",StringComparison.Ordinal);
        Assert.True(recordIndex>0);
        Assert.True(feedbackIndex>recordIndex);
        int closed=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"BaseConfig.cs"))
            .IndexOf("public bool ShowTastingFeedback",StringComparison.Ordinal);
        Assert.True(closed>0);
        string config=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"BaseConfig.cs"));
        Assert.Contains("ShowTastingFeedback {get;set;}=true",config,StringComparison.Ordinal);
        Assert.Contains("MaxTastingRecordsPerPlayer {get;set;}=TastingContract.DefaultMaxRecordsPerPlayer",
            config,StringComparison.Ordinal);
        Assert.Contains("pending.Cancel();",runtime,StringComparison.Ordinal);
        Assert.Contains("controller.Close();",runtime,StringComparison.Ordinal);
        var methodStart=runtime.IndexOf("internal void OnReturnedToTitle()",StringComparison.Ordinal);
        Assert.True(methodStart>0);
        string onReturned=runtime.Substring(methodStart,Math.Min(600,runtime.Length-methodStart));
        Assert.Contains("pending.Cancel()",onReturned,StringComparison.Ordinal);
        Assert.Contains("controller.Close()",onReturned,StringComparison.Ordinal);
        var saveStart=runtime.IndexOf("internal void OnSaveLoaded()",StringComparison.Ordinal);
        Assert.True(saveStart>0);
        string onSave=runtime.Substring(saveStart,Math.Min(1600,runtime.Length-saveStart));
        Assert.Contains("pending.Cancel()",onSave,StringComparison.Ordinal);
        Assert.Contains("controller.LoadGuest()",onSave,StringComparison.Ordinal);
        Assert.Contains("helper.Data.ReadSaveData<string>(TastingContract.SaveDataKey)",runtime,StringComparison.Ordinal);
        Assert.Contains("helper.Data.WriteSaveData(TastingContract.SaveDataKey,encoded)",runtime,StringComparison.Ordinal);
        Assert.Contains("SaveRetryGate",File.ReadAllText(Path.Combine(
            B2TestSupport.BaseDirectory(),"Gameplay","Tasting","TastingPersistenceController.cs")),StringComparison.Ordinal);
        foreach(var productionLink in new[]
                {
                    "inspection!.InspectEntity","EvaluationPhenotypeAdapter.FromHostLookup",
                    "TastingStackFingerprint.TryCreate","TastingSensoryProjector.Project",
                    "pending.BeginAttempt","pending.ConfirmConsumption","pending.Complete",
                    "controller.TryRecord","controller.LoadGuest","Context.IsMainPlayer",
                    "TastingAuthority.CanWriteHostRecord","HostStatusReady","Game1.addHUDMessage"
                })
            Assert.Contains(productionLink,runtime,StringComparison.Ordinal);
    }

    [Fact]
    public void DuplicateTastingDoesNotGrowStateOrMarkPersistenceDirty()
    {
        var controller=B72TestSupport.LoadedHostController(out var writes);
        var (core,catalog)=B72TestSupport.LoadOfficial();
        var record=B72TestSupport.WithMaterialId(B72TestSupport.SpeciesRecord(core),"material-a");
        var snapshot=B72TestSupport.Snapshot(core,catalog,record,stack:2,
            effects:new[]{(B72TestSupport.Sweetness,0.6m)});
        var ruleSet=B72TestSupport.OfficialRuleSet();
        var service=new EvaluationService(()=>ruleSet);
        var projection=TastingSensoryProjector.Project(ruleSet,snapshot.Phenotype,
            EvaluationSubject.RawMaterial(snapshot.SpeciesId,snapshot.ItemQualifiedItemId,snapshot.Category),
            new EvaluationContext(BaseEvaluationContent.FreshEatingUseId,EvaluationAuthority.HostAuthoritative,
                2,snapshot.SaveId,false),TastingEffectRanges.FromCatalog(catalog),service);
        Assert.True(projection.Success);
        var first=controller.TryRecord(snapshot.PlayerId,snapshot.Day,16384,
            snapshot.StackIdentity,projection.Knowledge);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,first.Status);
        controller.OnSaving();
        Assert.Single(writes);
        string saved=TastingSaveStateCodec.Encode(controller.State!);
        Assert.False(controller.Dirty);
        for(int repeat=0;repeat<1000;repeat++)
        {
            var duplicate=controller.TryRecord(snapshot.PlayerId,snapshot.Day,16384,
                snapshot.StackIdentity,projection.Knowledge);
            Assert.Equal(TastingOutcomeStatus.Duplicate,duplicate.Status);
        }
        Assert.False(controller.Dirty);
        Assert.Equal(saved,TastingSaveStateCodec.Encode(controller.State!));
        controller.OnSaving();
        Assert.Single(writes);
        Assert.Single(controller.State!.Players);
        Assert.Single(controller.State.Players.Single().Records);
        Assert.Single(controller.State.SharedKnowledge);
        Assert.True(TastingSaveStateCodec.TryDecode(saved,out var decoded));
        Assert.Single(decoded!.Players.Single().Records);
    }
}
