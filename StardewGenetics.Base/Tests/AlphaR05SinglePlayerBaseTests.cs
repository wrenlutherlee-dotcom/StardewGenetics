using System.Collections.ObjectModel;
using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>
/// Alpha R05 单人与玩法修复回归：单人运行策略、观察与登记资格一致、
/// 按位点基因型展示（多倍体/自定义位点）、角色本地化、用途评价可得性分类与界面/源码接线。
/// </summary>
public sealed class AlphaR05SinglePlayerBaseTests
{
    private static HostApiStatus Status(HostMultiplayerRole role,bool initialized=true,bool saveAvailable=true,
        bool canWrite=true)=>new("0.3.0-alpha",HostApiCapabilities.None,initialized,saveAvailable,canWrite,role,false);

    private static string ReadRepo(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{B2TestSupport.RepoRoot()}.Concat(parts).ToArray()))
            .Replace("\r\n","\n");

    private static Dictionary<string,string> Translations(string file)
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),
            "i18n",file)));
        return document.RootElement.EnumerateObject().ToDictionary(property=>property.Name,
            property=>property.Value.GetString()??string.Empty,StringComparer.Ordinal);
    }

    private static string RowValue(IReadOnlyList<PresentationSection> sections,string label)
    {
        foreach(var section in sections)
            foreach(var row in section.Rows)
                if(string.Equals(row.Label,label,StringComparison.Ordinal))return row.Value;
        return string.Empty;
    }

    private static string MaterialText(MaterialDetailViewModel detail)=>
        string.Join("\n",detail.Sections.SelectMany(section=>new[]{section.Header}.Concat(
            section.Rows.SelectMany(row=>new[]{row.Label,row.Value}))));

    private static int CountOccurrences(string text,string value)
    {
        int count=0,index=0;
        while((index=text.IndexOf(value,index,StringComparison.Ordinal))>=0)
        {
            count++;
            index+=value.Length;
        }
        return count;
    }

    [Fact]
    public void AlphaRuntimePolicyAllowsOnlyVerifiedSinglePlayerLocalContextAndKnowledgeDuringSave()
    {
        Assert.Equal("host.alpha.single_player_only",AlphaRuntimePolicy.SinglePlayerOnlyError);
        Assert.Equal("runtime.alpha.single-player-only",AlphaRuntimePolicy.MultiplayerUnsupportedMessageKey);
        var single=Status(HostMultiplayerRole.SinglePlayer);
        Assert.False(AlphaRuntimePolicy.IsMultiplayerUnsupported(single,localIsMultiplayer:false));
        Assert.True(AlphaRuntimePolicy.IsSinglePlayerStatus(single,localIsMultiplayer:false));
        Assert.True(AlphaRuntimePolicy.CanWriteLocalSinglePlayer(single,localIsMultiplayer:false,secondaryScreen:false,
            saveLoaded:true,worldReady:true,mainPlayer:true,localPlayerPresent:true));
        Assert.False(AlphaRuntimePolicy.CanWriteLocalSinglePlayer(single,localIsMultiplayer:false,secondaryScreen:false,
            saveLoaded:true,worldReady:true,mainPlayer:false,localPlayerPresent:true));
        Assert.False(AlphaRuntimePolicy.CanWriteLocalSinglePlayer(single,localIsMultiplayer:false,secondaryScreen:true,
            saveLoaded:true,worldReady:true,mainPlayer:true,localPlayerPresent:true));
        Assert.False(AlphaRuntimePolicy.CanWriteLocalSinglePlayer(single,localIsMultiplayer:true,secondaryScreen:false,
            saveLoaded:true,worldReady:true,mainPlayer:true,localPlayerPresent:true));
        Assert.False(AlphaRuntimePolicy.CanWriteLocalSinglePlayer(single,localIsMultiplayer:false,secondaryScreen:false,
            saveLoaded:true,worldReady:false,mainPlayer:true,localPlayerPresent:true));
        Assert.False(AlphaRuntimePolicy.CanWriteLocalSinglePlayer(single,localIsMultiplayer:false,secondaryScreen:false,
            saveLoaded:true,worldReady:true,mainPlayer:true,localPlayerPresent:false));
        Assert.False(AlphaRuntimePolicy.CanWriteLocalSinglePlayer(Status(HostMultiplayerRole.SinglePlayer,canWrite:false),
            false,false,true,true,true,true));

        // 多人角色/本地多人/分屏统一识别为 Alpha 暂不支持，不依赖 Host 写入标志。
        var host=Status(HostMultiplayerRole.Host);
        var guest=Status(HostMultiplayerRole.Guest);
        Assert.True(AlphaRuntimePolicy.IsMultiplayerUnsupported(host,false));
        Assert.True(AlphaRuntimePolicy.IsMultiplayerUnsupported(guest,false));
        Assert.True(AlphaRuntimePolicy.IsMultiplayerUnsupported(single,true));
        Assert.True(AlphaRuntimePolicy.IsMultiplayerUnsupported(single,false,true));
        Assert.False(AlphaRuntimePolicy.IsSinglePlayerStatus(host,false));
        Assert.False(AlphaRuntimePolicy.IsSinglePlayerStatus(guest,false));
        Assert.False(AlphaRuntimePolicy.IsSinglePlayerStatus(Status(HostMultiplayerRole.Unknown),false));

        // SMAPI Saving 时 Host 的 SessionUsable/CanWrite 会关闭，但本地知识落盘仍须允许。
        var savingSingle=Status(HostMultiplayerRole.SinglePlayer,saveAvailable:false,canWrite:false);
        Assert.False(AlphaRuntimePolicy.CanWriteLocalSinglePlayer(savingSingle,false,false,true,true,true,true));
        Assert.True(AlphaRuntimePolicy.CanWriteLocalKnowledge(savingSingle,false,true,true,true,true));
        Assert.False(AlphaRuntimePolicy.CanWriteLocalKnowledge(host,false,true,true,true,true));
        Assert.False(AlphaRuntimePolicy.CanWriteLocalKnowledge(Status(HostMultiplayerRole.SinglePlayer,
            initialized:false),false,true,true,true,true));

        var ready=AlphaRuntimePolicy.Evaluate(single,runtimeInitialized:true,saveLoaded:true,worldReady:true,
            mainPlayer:true,localPlayerPresent:true,localIsMultiplayer:false,screenId:0);
        Assert.True(ready.Ready);
        Assert.True(ready.CanWrite);
        Assert.Null(ready.ReasonKey);
        var multiplayer=AlphaRuntimePolicy.Evaluate(host,runtimeInitialized:true,saveLoaded:true,worldReady:true,
            mainPlayer:true,localPlayerPresent:true,localIsMultiplayer:false,screenId:0);
        Assert.Equal(LocalRuntimeAccess.AlphaMultiplayerUnsupported,multiplayer.Access);
        Assert.Equal("runtime.alpha.single-player-only",multiplayer.ReasonKey);
        Assert.False(multiplayer.CanWrite);
        Assert.Equal(LocalRuntimeAccess.SinglePlayerContextUnavailable,
            AlphaRuntimePolicy.Evaluate(single,true,true,true,false,true,false,0).Access);
        Assert.Equal(LocalRuntimeAccess.WriteUnavailable,
            AlphaRuntimePolicy.Evaluate(Status(HostMultiplayerRole.SinglePlayer,canWrite:false),true,true,true,
                true,true,false,0).Access);
    }

    [Fact]
    public void RuntimeWriteSuspensionBlocksSessionMutationsAndGuestSyncWithoutChangingWritableState()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var record=core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip"));
        var tracked=B2TestSupport.TrackMaterial(core,record,"r05-session-parsnip",1);
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        var session=new CodexSession();
        session.LoadHost(state,true,"r05-session");
        Assert.True(session.CanWriteSharedState);
        session.SetRuntimeWriteSuspended(true);
        Assert.False(session.CanWriteSharedState);
        Assert.True(session.IsWritable);
        Assert.Equal(CodexMutationResult.DeniedUnavailable,session.SetDifficulty(ResearchDifficulty.Hard));
        Assert.Equal(CodexMutationResult.DeniedUnavailable,
            session.ObserveMaterial(tracked,ObserveMode.Observe,catalog,core.Query));
        Assert.Equal(CodexMutationResult.DeniedUnavailable,
            session.RecordDetection("r05-session-parsnip",tracked,catalog,core.Query));
        Assert.Equal(CodexMutationResult.DeniedUnavailable,
            session.RecordContribution("1001",ContributionKind.Discovery,"r05|fact",1));
        Assert.Equal(ResearchDifficulty.Normal,state.Difficulty);
        Assert.Empty(state.Genotypes);
        session.SetRuntimeWriteSuspended(false);
        Assert.True(session.CanWriteSharedState);
        Assert.Equal(CodexMutationResult.Applied,session.ObserveMaterial(tracked,ObserveMode.Observe,
            catalog,core.Query));
        Assert.Single(state.Genotypes);

        var guest=new CodexSession();
        guest.LoadGuest();
        var host=new CodexSession();
        host.LoadHost(new CodexSaveState(),true,"r05-guest-host");
        var snapshot=host.CreateHostSnapshot();
        Assert.NotNull(snapshot);
        guest.SetRuntimeWriteSuspended(true);
        Assert.Equal(CodexMutationResult.DeniedUnavailable,guest.ApplyGuestSnapshot(snapshot));
        Assert.Null(guest.State);
        guest.SetRuntimeWriteSuspended(false);
        Assert.Equal(CodexMutationResult.Applied,guest.ApplyGuestSnapshot(snapshot));
    }

    [Fact]
    public void OrdinaryObservationLearnsCompleteGenotypeAndRegistrationEligibilityMatchesVisibility()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var record=core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip"));
        var tracked=B2TestSupport.TrackMaterial(core,record,"r05-observe-parsnip",1);

        var encounter=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(encounter,tracked,ObserveMode.Encounter,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.Empty(encounter.Genotypes);
        Assert.Empty(encounter.Alleles);

        var normal=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(normal,tracked,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        var genotype=Assert.Single(normal.Genotypes);
        Assert.Equal(KnowledgeLevel.Mastered,genotype.Level);
        Assert.NotEmpty(normal.Alleles);
        Assert.All(normal.Alleles,allele=>Assert.Equal(KnowledgeLevel.Mastered,allele.Level));
        Assert.Empty(normal.Detections);
        Assert.Null(VarietyPresentation.RegistrationVisibilityFailure(record,normal,catalog,core.Query,
            ResearchDifficulty.Normal));
        Assert.Null(VarietyPresentation.RegistrationVisibilityFailure(record,normal,catalog,core.Query,
            ResearchDifficulty.Casual));
        Assert.Equal(VarietyMutationStatus.GenotypeNotVisible,
            VarietyPresentation.RegistrationVisibilityFailure(record,normal,catalog,core.Query,
                ResearchDifficulty.Hard));
        Assert.Equal(VarietyMutationStatus.GenotypeNotVisible,
            VarietyPresentation.RegistrationVisibilityFailure(record,normal,catalog,core.Query,
                ResearchDifficulty.Hardcore));

        var freshNormal=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        Assert.Equal(VarietyMutationStatus.GenotypeNotKnown,
            VarietyPresentation.RegistrationVisibilityFailure(record,freshNormal,catalog,core.Query,
                ResearchDifficulty.Normal));

        foreach(var difficulty in new[]{ResearchDifficulty.Hard,ResearchDifficulty.Hardcore})
        {
            var state=new CodexSaveState {Difficulty=difficulty};
            Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,tracked,ObserveMode.Observe,
                difficulty,catalog,core.Query));
            Assert.Empty(state.Genotypes);
            Assert.Empty(state.Alleles);
            Assert.Equal(VarietyMutationStatus.GenotypeNotVisible,
                VarietyPresentation.RegistrationVisibilityFailure(record,state,catalog,core.Query,difficulty));
        }
    }

    [Fact]
    public void MaterialAndVarietyDetailsRenderPerLocusGenotypeWithPloidyAndCustomLoci()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var record=core.InitialMaterials.Create(B2TestSupport.SpeciesId("grape"));
        int ploidy=record.Material.Ploidy;
        Assert.True(ploidy>=3, "Grape must remain a polyploid regression fixture.");
        var genes=record.Material.Genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        string[] customAlleles=Enumerable.Range(0,ploidy).Select(index=>index%2==0?"Z":"z").ToArray();
        genes["CustomMarker"]=Array.AsReadOnly(customAlleles);
        var custom=record with
        {
            MaterialId="r05-poly-custom",
            Material=record.Material with
            {
                Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes)
            }
        };
        var tracked=new TrackedMaterial(custom,"core.active",1,HistoryLevel.Basic,
            new GeneticTime("game:1",1),new GeneticTime("game:1",1));
        var lookup=B2TestSupport.Lookup(tracked);
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        var presentation=CodexPresentation.BuildMaterial(lookup,"Grape Seeds",catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null);
        Assert.True(presentation.Available);
        var genotypeSection=Assert.Single(presentation.Detail.Sections,
            section=>section.Header==text.Text("material.section.genotype"));
        Assert.Equal(genes.Count,genotypeSection.Rows.Count);
        foreach(var pair in genes)
        {
            var row=Assert.Single(genotypeSection.Rows,item=>item.Label==text.LocusName(pair.Key));
            Assert.Equal(string.Join("/",pair.Value.OrderBy(allele=>allele,StringComparer.Ordinal)),row.Value);
        }
        var customRow=Assert.Single(genotypeSection.Rows,row=>row.Label=="CustomMarker");
        Assert.Equal(string.Join("/",customAlleles.OrderBy(allele=>allele,StringComparer.Ordinal)),customRow.Value);
        Assert.Equal(text.PloidyText(ploidy),RowValue(presentation.Detail.Sections,text.Text("material.field.ploidy")));
        Assert.DoesNotContain(presentation.Detail.Sections.SelectMany(section=>section.Rows),
            row=>row.Label==text.Text("material.field.alleles"));
        Assert.DoesNotContain(genotypeSection.Rows,row=>row.Label==text.Text("material.field.genotype"));

        var hidden=CodexPresentation.BuildMaterial(lookup,"Grape Seeds",catalog,core.Query,state,
            ResearchDifficulty.Hardcore,text,null);
        var hiddenSection=Assert.Single(hidden.Detail.Sections,
            section=>section.Header==text.Text("material.section.genotype"));
        var hiddenRow=Assert.Single(hiddenSection.Rows);
        Assert.Equal(text.Text("material.field.genotype"),hiddenRow.Label);
        Assert.Equal(text.Text("codex.state.restricted"),hiddenRow.Value);
        string hiddenText=MaterialText(hidden.Detail);
        Assert.DoesNotContain("CustomMarker",hiddenText,StringComparison.Ordinal);
        Assert.DoesNotContain(string.Join("/",customAlleles),hiddenText,StringComparison.Ordinal);
        Assert.DoesNotContain(text.PloidyText(ploidy),hiddenText,StringComparison.Ordinal);

        var registry=new VarietyRegistry(new VarietySaveState());
        var variety=B9VarietySupport.Register(registry,record,catalog,core.Query,"R05 Grape",3,
            B9VarietySupport.IdGenerator(1));
        var lookupEntity=B9VarietySupport.Lookup(core,catalog,record,"r05-variety-grape");
        var detail=VarietyPresentation.BuildDetail(variety,lookupEntity,"(O)v","fruit",catalog,core.Query,
            new CodexSaveState {Difficulty=ResearchDifficulty.Normal},ResearchDifficulty.Normal,text,null,null,
            EvaluationAuthority.HostAuthoritative,"r05-save");
        Assert.True(detail.Available);
        var structure=Assert.Single(detail.Sections,section=>section.Header==text.Text("variety.section.structure"));
        Assert.True(CodexPresentation.TryGetActualGenes(record,out var actualGenes,false));
        foreach(var gene in actualGenes)
        {
            var row=Assert.Single(structure.Rows,item=>item.Label==text.LocusName(gene.LocusId));
            Assert.Equal(string.Join("/",gene.Alleles),row.Value);
        }
        Assert.DoesNotContain(structure.Rows,row=>row.Label==text.Text("material.field.genotype"));
        Assert.DoesNotContain(structure.Rows,row=>row.Label==text.Text("material.field.alleles"));
    }

    [Fact]
    public void EvaluationAvailabilityDistinguishesLackingUnknownNotExpressedAndConfigIncomplete()
    {
        var text=B2TestSupport.EnglishText();
        var subject=EvaluationSubjectFactory.RawMaterial(B74TestSupport.ParsnipSpecies,null,null);
        UseEvaluationItem Evaluate(EvaluationRuleSet rules,EvaluationPhenotypeInput input)
        {
            var service=new EvaluationService(()=>rules);
            return Assert.Single(UseEvaluationPresenter.EvaluateAll(service,rules,subject,input,
                EvaluationAuthority.HostAuthoritative,1,"r05-eval-save",true,null,ResearchDifficulty.Normal,text));
        }
        static EvaluationPhenotypeInput Available(EvaluationPhenotypeInput input,
            params (string EffectId,EvaluationTraitAvailability Availability)[] entries)=>
            input with
            {
                TraitAvailability=new ReadOnlyDictionary<string,EvaluationTraitAvailability>(
                    entries.ToDictionary(item=>item.EffectId,item=>item.Availability,StringComparer.Ordinal))
            };

        var requiredRules=B74TestSupport.RulesWithUse("r05_required",new[]
        {
            B74TestSupport.Criterion(B74TestSupport.Yield,1m,EvaluationMissingPolicy.Required,
                B74TestSupport.Positive(0m,1m))
        },species:new[]{B74TestSupport.ParsnipSpecies});
        var requiredInput=Available(B74TestSupport.Pheno(),
            (B74TestSupport.Yield,EvaluationTraitAvailability.SpeciesLacks));
        var missingSpecies=Evaluate(requiredRules,requiredInput);
        Assert.Equal(UseEvaluationDisplayState.NotApplicable,missingSpecies.State);
        Assert.Empty(UseEvaluationText.BuildMaterialRows(new[]{missingSpecies},text,subject.Category));

        var notExpressed=Evaluate(requiredRules,Available(B74TestSupport.Pheno(),
            (B74TestSupport.Yield,EvaluationTraitAvailability.ExistsNotExpressed)));
        Assert.Equal(UseEvaluationDisplayState.NotEvaluable,notExpressed.State);
        Assert.Equal(text.Text("evaluation.status.not-expressed"),notExpressed.DisplayStateText);
        Assert.Contains(notExpressed.MissingNotes,note=>note==text.Format("evaluation.missing.not-expressed",
            text.EffectName(B74TestSupport.Yield)));
        var notExpressedRows=UseEvaluationText.BuildMaterialRows(new[]{notExpressed},text,subject.Category);
        Assert.Contains(notExpressedRows,row=>row.Value==text.Text("evaluation.status.not-expressed"));
        Assert.DoesNotContain(notExpressedRows,row=>row.Value==text.Text("evaluation.status.not-evaluable"));

        var incomplete=Evaluate(requiredRules,Available(B74TestSupport.Pheno(),
            (B74TestSupport.Yield,EvaluationTraitAvailability.ConfigIncomplete)));
        Assert.Equal(UseEvaluationDisplayState.NotEvaluable,incomplete.State);
        Assert.Equal(string.Empty,incomplete.DisplayStateText);
        Assert.Equal(text.Text("evaluation.status.not-evaluable"),incomplete.StateLabel);
        Assert.Contains(incomplete.MissingNotes,note=>note==text.Format("evaluation.missing.config-incomplete",
            text.EffectName(B74TestSupport.Yield)));

        // 旧/未知输入没有可得性映射：保持原有 Missing required 说明，不误报未表达或配置不完整。
        var legacy=Evaluate(requiredRules,B74TestSupport.Pheno());
        Assert.Equal(UseEvaluationDisplayState.NotEvaluable,legacy.State);
        Assert.Equal(string.Empty,legacy.DisplayStateText);
        Assert.Contains(legacy.MissingNotes,note=>note==text.Format("evaluation.missing.required",
            text.EffectName(B74TestSupport.Yield)));

        var optionalRules=B74TestSupport.RulesWithUse("r05_optional",new[]
        {
            B74TestSupport.Criterion(B74TestSupport.Yield,1m,EvaluationMissingPolicy.Required,
                B74TestSupport.Positive(0m,1m)),
            B74TestSupport.Criterion(B74TestSupport.Aroma,1m,EvaluationMissingPolicy.Optional,
                B74TestSupport.Positive(0m,1m))
        },species:new[]{B74TestSupport.ParsnipSpecies});
        var evaluatedBase=B74TestSupport.Pheno((B74TestSupport.Yield,0.8m));
        var optionalLacking=Evaluate(optionalRules,Available(evaluatedBase,
            (B74TestSupport.Yield,EvaluationTraitAvailability.ExistsExpressed),
            (B74TestSupport.Aroma,EvaluationTraitAvailability.SpeciesLacks)));
        Assert.Equal(UseEvaluationDisplayState.Evaluated,optionalLacking.State);
        Assert.DoesNotContain(optionalLacking.MissingNotes,note=>note.Contains(text.EffectName(B74TestSupport.Aroma),
            StringComparison.Ordinal));

        var optionalUnexpressed=Evaluate(optionalRules,Available(evaluatedBase,
            (B74TestSupport.Yield,EvaluationTraitAvailability.ExistsExpressed),
            (B74TestSupport.Aroma,EvaluationTraitAvailability.ExistsNotExpressed)));
        Assert.Equal(UseEvaluationDisplayState.Evaluated,optionalUnexpressed.State);
        Assert.Contains(optionalUnexpressed.MissingNotes,note=>note==
            text.Format("evaluation.missing.not-expressed",text.EffectName(B74TestSupport.Aroma)));

        var optionalIncomplete=Evaluate(optionalRules,Available(evaluatedBase,
            (B74TestSupport.Yield,EvaluationTraitAvailability.ExistsExpressed),
            (B74TestSupport.Aroma,EvaluationTraitAvailability.ConfigIncomplete)));
        Assert.Contains(optionalIncomplete.MissingNotes,note=>note==
            text.Format("evaluation.missing.config-incomplete",text.EffectName(B74TestSupport.Aroma)));

        var optionalLegacy=Evaluate(optionalRules,evaluatedBase);
        Assert.Contains(optionalLegacy.MissingNotes,note=>note==
            text.Format("evaluation.missing.optional",text.EffectName(B74TestSupport.Aroma)));

        // 集成：官方目录下 parsnip 缺少花香位点 -> 物种不具备；补入位点但等位基因未表达 -> 存在未表达；
        // tulip 表达花色 -> 存在已表达。
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var parsnip=core.InitialMaterials.Create(B74TestSupport.ParsnipSpecies);
        var parsnipPotential=EvaluationTraitPotential.Build(catalog,parsnip);
        Assert.Equal(EvaluationTraitAvailability.SpeciesLacks,
            parsnipPotential[B74TestSupport.Aroma]);
        Assert.Equal(EvaluationTraitAvailability.SpeciesLacks,
            parsnipPotential["StardewGenetics.Host.effect.flower_color"]);
        var parsnipWithAroma=B2TestSupport.WithGenes(parsnip,("Aroma",new[]{"ar","ar"}));
        Assert.Equal(EvaluationTraitAvailability.ExistsNotExpressed,
            EvaluationTraitPotential.Build(catalog,parsnipWithAroma)[B74TestSupport.Aroma]);
        var tulip=core.InitialMaterials.Create(B74TestSupport.TulipSpecies);
        var tulipTracked=B2TestSupport.TrackMaterial(core,tulip,"r05-eval-tulip",1,"r05-eval-save");
        var tulipInput=EvaluationPhenotypeAdapter.FromHostLookup(B2TestSupport.Lookup(tulipTracked),
            core.Query,catalog);
        Assert.Equal(EvaluationTraitAvailability.ExistsExpressed,
            tulipInput.TraitAvailability["StardewGenetics.Host.effect.flower_color"]);
    }

    [Fact]
    public void RoleAndRuntimeLocalizationKeysAreSymmetricAndDistinct()
    {
        var english=Translations("default.json");
        var chinese=Translations("zh.json");
        Assert.Equal(english.Keys.OrderBy(key=>key,StringComparer.Ordinal),
            chinese.Keys.OrderBy(key=>key,StringComparer.Ordinal));
        foreach(string key in new[]
                {
                    "runtime.alpha.single-player-only","workbench.readonly.multiplayer",
                    "bank.readonly.multiplayer","engineering.readonly.multiplayer","variety.readonly.multiplayer",
                    "codex.sync.multiplayer-unsupported","codex.difficulty.multiplayer-unsupported",
                    "evaluation.status.not-expressed","evaluation.missing.not-expressed",
                    "evaluation.missing.config-incomplete","variety.error.genotype-not-known",
                    "workbench.error.host.alpha.single_player_only","role.seedling","role.carrier"
                })
        {
            Assert.True(english.ContainsKey(key),key);
            Assert.True(chinese.ContainsKey(key),key);
            Assert.False(string.IsNullOrWhiteSpace(english[key]),key);
            Assert.False(string.IsNullOrWhiteSpace(chinese[key]),key);
            Assert.NotEqual(key,english[key]);
            Assert.NotEqual(key,chinese[key]);
            Assert.NotEqual(english[key],chinese[key]);
        }
        var (_,catalog)=B2TestSupport.LoadOfficial();
        var roles=catalog.Bindings.Select(binding=>binding.Role)
            .Where(role=>!string.IsNullOrWhiteSpace(role))
            .Append(HostBreeding.SeedlingRole)
            .Append("carrier")
            .Select(role=>role!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        Assert.Contains(HostBreeding.SeedlingRole,roles);
        foreach(string role in roles)
        {
            string key="role."+role;
            Assert.True(english.ContainsKey(key),key);
            Assert.True(chinese.ContainsKey(key),key);
            Assert.NotEqual(english[key],chinese[key]);
        }
        var enText=B2TestSupport.EnglishText();
        var zhText=B2TestSupport.ChineseText();
        Assert.Equal(english["role.seedling"],enText.RoleName(HostBreeding.SeedlingRole));
        Assert.Equal(chinese["role.seedling"],zhText.RoleName(HostBreeding.SeedlingRole));
        Assert.Equal(english["role.carrier"],enText.RoleName("carrier"));
        Assert.Equal(chinese["role.carrier"],zhText.RoleName("carrier"));
        // 未配置角色的第三方内部标识保持原样回退，不被改写。
        Assert.Equal("third_party_role",enText.RoleName("third_party_role"));
    }

    [Fact]
    public void SmlLayoutSourceWiringAndResearchExperienceGatesRemainSafe()
    {
        string detail=ReadRepo("StardewGenetics.Base","assets","views","MaterialDetail.sml");
        int detailScrollEnd=detail.IndexOf("</scrollable>",StringComparison.Ordinal);
        int varietyPanel=detail.IndexOf("HasVarietyPanel",StringComparison.Ordinal);
        Assert.True(detailScrollEnd>=0&&varietyPanel>detailScrollEnd);
        foreach(string marker in new[]
                {
                    "HasVarietyPanel","VarietyNameInput","RegisterVariety()","VarietyFeedback","VarietyStatusText",
                    "layout=\"100% 38px\"","layout=\"100% content\"","padding=\"8, 8, 56, 12\"",
                    "scrollbar-margin=\"4, 0, 0, 0\""
                })
            Assert.Contains(marker,detail,StringComparison.Ordinal);
        string varietyPanelBlock=detail.Substring(varietyPanel);
        Assert.Contains("VarietyNameInput",varietyPanelBlock,StringComparison.Ordinal);
        Assert.Contains("RegisterVariety()",varietyPanelBlock,StringComparison.Ordinal);
        Assert.Contains("HasVarietyFeedback",varietyPanelBlock,StringComparison.Ordinal);

        string breeding=ReadRepo("StardewGenetics.Base","assets","views","BreedingWorkbench.sml");
        int breedingPrev=breeding.IndexOf("text={PreviousPageLabel}",StringComparison.Ordinal);
        int breedingNext=breeding.IndexOf("text={NextPageLabel}",StringComparison.Ordinal);
        int breedingInfo=breeding.IndexOf("text={PageInfo}",StringComparison.Ordinal);
        int breedingLaneClose=breeding.IndexOf("</lane>",breedingNext,StringComparison.Ordinal);
        Assert.True(breedingPrev>=0&&breedingNext>breedingPrev&&breedingLaneClose>breedingNext);
        Assert.True(breedingInfo>breedingLaneClose,"PageInfo must be on its own row below pager buttons.");
        Assert.DoesNotContain("text={PageInfo}",
            breeding.Substring(breedingPrev,breedingLaneClose-breedingPrev),StringComparison.Ordinal);
        Assert.Contains("layout=\"100% content\"",breeding.Substring(breedingInfo-120,120),StringComparison.Ordinal);

        string bank=ReadRepo("StardewGenetics.Base","assets","views","GeneBank.sml");
        int bankPrev=bank.IndexOf("text={PreviousPageLabel}",StringComparison.Ordinal);
        int bankNext=bank.IndexOf("text={NextPageLabel}",StringComparison.Ordinal);
        int bankInfo=bank.IndexOf("text={PageInfo}",StringComparison.Ordinal);
        int bankLaneClose=bank.IndexOf("</lane>",bankNext,StringComparison.Ordinal);
        Assert.True(bankPrev>=0&&bankNext>bankPrev&&bankLaneClose>bankNext);
        Assert.True(bankInfo>bankLaneClose,"GeneBank PageInfo must be on its own row below pager buttons.");
        Assert.DoesNotContain("text={PageInfo}",
            bank.Substring(bankPrev,bankLaneClose-bankPrev),StringComparison.Ordinal);

        string codex=ReadRepo("StardewGenetics.Base","assets","views","Codex.sml");
        int registerFrame=codex.IndexOf("*if={VarietyCanModify}",StringComparison.Ordinal);
        Assert.True(registerFrame>0);
        string beforeRegister=codex.Substring(0,registerFrame);
        Assert.True(CountOccurrences(beforeRegister,"<scrollable")>=2);
        Assert.Equal(CountOccurrences(beforeRegister,"<scrollable"),
            CountOccurrences(beforeRegister,"</scrollable>"));
        int selectedLine=codex.IndexOf("text={VarietySelectedCandidateLine}",StringComparison.Ordinal);
        int registerButton=codex.IndexOf("click=|^RegisterSelectedVariety()|",StringComparison.Ordinal);
        Assert.True(selectedLine>=0&&registerButton>selectedLine);
        string registerInputs=codex.Substring(selectedLine,registerButton-selectedLine);
        Assert.DoesNotContain("<lane",registerInputs,StringComparison.Ordinal);
        Assert.Contains("text={<>VarietyNewName}",registerInputs,StringComparison.Ordinal);
        Assert.Contains("layout=\"100% 38px\"",registerInputs,StringComparison.Ordinal);
        Assert.Contains("RegisterSelectedVariety()",codex.Substring(registerButton-80,120),StringComparison.Ordinal);
        Assert.Contains("HasVarietyRegisterFeedback",codex,StringComparison.Ordinal);

        // 运行时接线：单人/多人门禁覆盖所有玩法运行时；多人同步暂停；保留既有字符串与门禁。
        string breedingRuntime=ReadRepo("StardewGenetics.Base","BreedingRuntime.cs");
        foreach(string marker in new[]
                {
                    "AlphaRuntimePolicy.IsMultiplayerUnsupported","AlphaRuntimePolicy.CanWriteLocalSinglePlayer",
                    "workbench.readonly.multiplayer","AlphaRuntimePolicy.SinglePlayerOnlyError",
                    "if(Context.IsMultiplayer)return;","host.main_player_required",
                    "status.Role==HostMultiplayerRole.Guest","workbench.readonly.guest"
                })
            Assert.Contains(marker,breedingRuntime,StringComparison.Ordinal);
        string bankRuntime=ReadRepo("StardewGenetics.Base","GeneBankRuntime.cs");
        foreach(string marker in new[]
                {
                    "AlphaRuntimePolicy.IsMultiplayerUnsupported","AlphaRuntimePolicy.CanWriteLocalSinglePlayer",
                    "bank.readonly.multiplayer","AlphaRuntimePolicy.SinglePlayerOnlyError",
                    "if(Context.IsMultiplayer)return;","BuildHostViews(snapshot,observeMaterials:true)"
                })
            Assert.Contains(marker,bankRuntime,StringComparison.Ordinal);
        string engineeringRuntime=ReadRepo("StardewGenetics.Base","EngineeringRuntime.cs");
        foreach(string marker in new[]
                {
                    "AlphaRuntimePolicy.IsMultiplayerUnsupported","engineering.readonly.multiplayer",
                    "engineering.readonly.guest","IsMainPlayer","host.main_player_required",
                    "AlphaRuntimePolicy.SinglePlayerOnlyError"
                })
            Assert.Contains(marker,engineeringRuntime,StringComparison.Ordinal);
        string varietyRuntime=ReadRepo("StardewGenetics.Base","VarietyRuntime.cs");
        foreach(string marker in new[]
                {
                    "variety.readonly.multiplayer","is not (HostMultiplayerRole.Guest or HostMultiplayerRole.Unknown)",
                    "if(visibilityFailure!=null)return new(visibilityFailure.Value);",
                    "AlphaRuntimePolicy.IsSinglePlayerStatus"
                })
            Assert.Contains(marker,varietyRuntime,StringComparison.Ordinal);
        string tastingRuntime=ReadRepo("StardewGenetics.Base","TastingRuntime.cs");
        Assert.Contains("AlphaRuntimePolicy.IsMultiplayerUnsupported",tastingRuntime,StringComparison.Ordinal);
        Assert.Contains("HostMultiplayerRole.SinglePlayer",tastingRuntime,StringComparison.Ordinal);
        string codexRuntime=ReadRepo("StardewGenetics.Base","CodexRuntime.cs");
        Assert.Contains("AlphaRuntimePolicy.IsMultiplayerUnsupported",codexRuntime,StringComparison.Ordinal);
        Assert.Contains("CodexKnowledgeEvents.Process",codexRuntime,StringComparison.Ordinal);
        Assert.DoesNotContain("RecordDetection",codexRuntime,StringComparison.Ordinal);
        Assert.DoesNotContain("RecordContribution",codexRuntime,StringComparison.Ordinal);
        string baseEntry=ReadRepo("StardewGenetics.Base","ModEntry.cs");
        Assert.Contains("Base multiplayer session is read-only",baseEntry,StringComparison.Ordinal);
        Assert.Contains("AlphaRuntimePolicy.IsSinglePlayerStatus(status",baseEntry,StringComparison.Ordinal);

        string basePolicy=ReadRepo("StardewGenetics.Base","Gameplay","RuntimeModePolicy.cs");
        Assert.Contains("runtime.alpha.single-player-only",basePolicy,StringComparison.Ordinal);
        Assert.DoesNotContain("UniqueMultiplayerID",basePolicy,StringComparison.Ordinal);
        Assert.DoesNotContain("return true",basePolicy,StringComparison.Ordinal);
        Assert.DoesNotContain("Context.",basePolicy,StringComparison.Ordinal);

        // 科研经验核查记录：配置/真实结算/每日汇总/远端写入门禁保持关闭，不修改经验平衡。
        var progression=ProgressionConfig.Default();
        Assert.True(progression.RealExperienceSettlementEnabled);
        Assert.True(progression.DailyPracticeSummaryEnabled);
        string breedingAsset=ReadRepo("StardewGenetics.Base","assets","breeding.json");
        Assert.Contains("\"RealExperienceSettlementEnabled\": true",breedingAsset,StringComparison.Ordinal);
        Assert.Contains("\"DailyPracticeSummaryEnabled\": true",breedingAsset,StringComparison.Ordinal);
        string network=ReadRepo("StardewGenetics.Host","SmapiNetworkAdapter.cs");
        Assert.Contains("internal static readonly bool RealRemoteWritesEnabled=false;",network,
            StringComparison.Ordinal);
    }
}
