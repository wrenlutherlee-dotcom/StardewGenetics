using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace StardewGenetics.Base;

/// <summary>
/// B6.4 Base 基因工程工作台运行时：主机权威只读快照读取、背包/种质库材料与载体投影、
/// 角色/只读/多人门禁与 Host 权威预览/执行转发；不直接修改游戏实体、背包、金币或遗传状态。
/// </summary>
internal sealed class EngineeringRuntime : IEngineeringOperations
{
    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly CodexRuntime codexRuntime;
    private readonly BaseFinalContentProvider finalContent;
    private readonly Func<int?>? skillLevelProvider;
    private readonly Func<string, bool>? professionProvider;
    private readonly GeneticsSkillConfig skillConfig = GeneticsSkillConfig.Default();
    private IGeneticsHostApi? hostApi;
    private IGeneticsHostEngineering? engineeringApi;
    private IGeneticsHostGeneBank? geneBankApi;
    private IGeneticsHostEntityInspection? inspection;
    private IGeneticsHostMaterialEligibility? materialEligibility;
    private GeneticsCatalog? catalog;
    private IGeneticsQuery? query;
    private bool saveLoaded;
    private bool hostReady;
    private bool awaitingHostSave;
    private bool pendingUiRefresh;
    private long tickCounter;
    private long nextHostAttachTick;
    private long nextStatePollTick;
    private long saveGeneration;
    private bool hasPolledState;
    private int? polledSkillLevel;
    private bool polledProfessionActive;
    private int polledMoney = -1;
    private bool polledCanWrite;
    private TechnologyPolicySnapshot? polledPolicySnapshot;

    internal EngineeringRuntime(IModHelper helper, IMonitor monitor, BaseConfig localConfig,
        CodexRuntime codexRuntime, BaseFinalContentProvider finalContent,
        Func<int?>? skillLevelProvider = null, Func<string, bool>? professionProvider = null)
    {
        this.helper = helper ?? throw new ArgumentNullException(nameof(helper));
        this.monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _ = localConfig;
        this.codexRuntime = codexRuntime ?? throw new ArgumentNullException(nameof(codexRuntime));
        this.finalContent = finalContent ?? throw new ArgumentNullException(nameof(finalContent));
        this.skillLevelProvider = skillLevelProvider;
        this.professionProvider = professionProvider;
    }

    internal event Action? StateChanged;

    private GeneticsBrowserText Text => new(key => helper.Translation.Get(key));
    internal BreedingContentPack Config => finalContent.GetBreedingConfig();

    internal void AttachHost(IGeneticsHostApi api, IGeneticsHostEngineering engineering,
        IGeneticsHostGeneBank bank, IGeneticsHostEntityInspection inspect)
    {
        hostApi = api;
        engineeringApi = engineering;
        geneBankApi = bank;
        inspection = inspect;
        query = api.GetQuery();
        catalog = query?.GetCatalog();
    }

    internal void AttachMaterialEligibility(IGeneticsHostMaterialEligibility? api)=>materialEligibility=api;

    internal void OnSaveLoaded()
    {
        saveGeneration++;
        saveLoaded = true;
        hostReady = false;
        awaitingHostSave = false;
        pendingUiRefresh = false;
        hasPolledState = false;
        polledPolicySnapshot = null;
        nextHostAttachTick = tickCounter + 60;
        nextStatePollTick = tickCounter + 60;
        query = hostApi?.GetQuery();
        catalog = query?.GetCatalog();
        if (!Context.IsMainPlayer)
        {
            monitor.Log("Base gene engineering workbench guest session started read-only.", LogLevel.Trace);
            return;
        }
        awaitingHostSave = true;
        TryAttachHostSave();
    }

    internal void OnHostSaveSessionChanged(HostSaveSessionState state)
    {
        if (!saveLoaded) return;
        pendingUiRefresh = true;
        if (!Context.IsMainPlayer) return;
        var status = SafeHostStatus();
        bool supported = AlphaRuntimePolicy.IsSinglePlayerStatus(status, Context.IsMultiplayer, Context.ScreenId != 0,
            requireSaveAvailable: false);
        hostReady = supported && (state is HostSaveSessionState.Available or HostSaveSessionState.Saved);
        if (awaitingHostSave && hostReady) TryAttachHostSave(force: true);
    }

    private HostApiStatus? SafeHostStatus()
    {
        if (hostApi == null) return null;
        try { return hostApi.GetStatus(); }
        catch (Exception) { return null; }
    }

    internal void OnReturnedToTitle()
    {
        saveGeneration++;
        saveLoaded = false;
        hostReady = false;
        awaitingHostSave = false;
        pendingUiRefresh = false;
        hasPolledState = false;
    }

    internal void OnDayStarted()
    {
        if (!saveLoaded) return;
        pendingUiRefresh = true;
    }

    internal void OnSaving()
    {
        if (!saveLoaded) return;
        pendingUiRefresh = true;
    }

    internal void OnUpdateTicked()
    {
        tickCounter++;
        if (pendingUiRefresh)
        {
            pendingUiRefresh = false;
            if (HasOpenView?.Invoke() != false) StateChanged?.Invoke();
        }
        if (saveLoaded && Context.IsMainPlayer && !hostReady && awaitingHostSave &&
            tickCounter >= nextHostAttachTick)
        {
            nextHostAttachTick = tickCounter + 60;
            TryAttachHostSave();
        }
        if (saveLoaded && tickCounter >= nextStatePollTick)
        {
            nextStatePollTick = tickCounter + 60;
            PollLightweightState();
        }
    }

    private void PollLightweightState()
    {
        if (!Context.IsWorldReady || Game1.player == null) return;
        int? level = null;
        try { level = skillLevelProvider?.Invoke(); }
        catch (Exception) { level = null; }
        bool profession = false;
        try { profession = professionProvider?.Invoke("gene_engineer") == true; }
        catch (Exception) { profession = false; }
        int money = Math.Max(0, Game1.player.Money);
        bool canWrite = false;
        try { canWrite = hostApi?.GetStatus().CanWrite == true; }
        catch (Exception) { canWrite = false; }
        var policy = TechnologyUnlockResolver.PolicySnapshot(Config.Progression);
        if (hasPolledState && (polledSkillLevel != level || polledProfessionActive != profession ||
            polledMoney != money || polledCanWrite != canWrite || polledPolicySnapshot != policy))
        {
            // 技能/职业/金币/写入门禁/技术配置变化时触发视图模型刷新，使解锁、优惠与预览失效及时更新。
            pendingUiRefresh = true;
        }
        hasPolledState = true;
        polledSkillLevel = level;
        polledProfessionActive = profession;
        polledMoney = money;
        polledCanWrite = canWrite;
        polledPolicySnapshot = policy;
    }

    internal void OnInventoryChanged(InventoryChangedEventArgs e)
    {
        if (e == null || !e.IsLocalPlayer || !ReferenceEquals(e.Player, Game1.player)) return;
        pendingUiRefresh = true;
    }

    /// <summary>仅在对应界面已打开时派发刷新；未打开时丢弃待刷新标记，打开动作本身会读取最新状态。</summary>
    internal Func<bool>? HasOpenView {get;set;}

    internal void OnCodexStateChanged()
    {
        pendingUiRefresh = true;
    }

    private void TryAttachHostSave(bool force = false)
    {
        if (!saveLoaded || !Context.IsMainPlayer) return;
        if (hostReady && !force) return;
        if (hostApi == null || engineeringApi == null || geneBankApi == null || inspection == null)
            return;
        var status = SafeHostStatus();
        if (status == null || !status.IsSaveSessionAvailable)
        {
            awaitingHostSave = true;
            nextHostAttachTick = tickCounter + 60;
            return;
        }
        if (AlphaRuntimePolicy.IsMultiplayerUnsupported(status, Context.IsMultiplayer, Context.ScreenId != 0) ||
            !AlphaRuntimePolicy.IsSinglePlayerStatus(status, Context.IsMultiplayer, Context.ScreenId != 0))
        {
            hostReady = false;
            awaitingHostSave = false;
            pendingUiRefresh = true;
            monitor.Log("Base gene engineering workbench is read-only: Stardew Genetics Alpha supports single-player only.", LogLevel.Trace);
            return;
        }
        hostReady = true;
        awaitingHostSave = false;
        pendingUiRefresh = true;
        query = hostApi.GetQuery();
        catalog = query?.GetCatalog();
        monitor.Log("Base gene engineering workbench host session ready.", LogLevel.Trace);
    }

    internal EvaluationService? EvaluationService {get;set;}
    internal Func<EvaluationRuleSet?>? EvaluationRuleSetProvider {get;set;}

    internal void OnEvaluationRulesChanged()
    {
        StateChanged?.Invoke();
    }

    internal EngineeringWorkbenchViewModel CreateViewModel()
    {
        var text = Text;
        return new EngineeringWorkbenchViewModel(BuildViewSource, query, catalog, Config, skillConfig, text, this,
            PlaySound, EvaluationService, EvaluationRuleSetProvider,
            ()=>Context.IsWorldReady ? Constants.SaveFolderName ?? "default" : "default",
            liveConfigProvider: ()=>Config);
    }

    /// <summary>创建完整配子工程工作台视图模型；与旧单等位基因工作台共享只读来源和 Host 权威入口。</summary>
    internal GameteEngineeringViewModel CreateGameteViewModel()
    {
        var text=Text;
        return new GameteEngineeringViewModel(BuildViewSource,query,catalog,Config,text,this,()=>Config);
    }

    private void PlaySound(string cue)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(cue)) Game1.playSound(cue);
        }
        catch (Exception ex)
        {
            monitor.Log($"Base gene engineering workbench sound skipped: {ex.GetType().Name}", LogLevel.Trace);
        }
    }

    /// <summary>构建工作台只读源快照：仅读取，不修改任何实体、背包、金币或遗传状态。</summary>
    internal EngineeringViewSource BuildViewSource()
    {
        var text = Text;
        var codexState = codexRuntime.Session.State;
        var difficulty = codexState?.Difficulty ?? ResearchDifficulty.Normal;
        long codexRevision = codexRuntime.Session.Revision;
        int? skillLevel = null;
        try { skillLevel = skillLevelProvider?.Invoke(); }
        catch (Exception) { skillLevel = null; }
        bool skillAvailable = skillLevel.HasValue;
        bool geneEngineerActive = false;
        try { geneEngineerActive = professionProvider?.Invoke("gene_engineer") == true; }
        catch (Exception) { geneEngineerActive = false; }
        if (!saveLoaded)
            return UnavailableWithContext(text, "host.save.unavailable", text.Text("engineering.readonly.unavailable"),
                difficulty, codexRevision, skillLevel, skillAvailable, geneEngineerActive);
        var localStatus = SafeHostStatus();
        if (!Context.IsMainPlayer || AlphaRuntimePolicy.IsMultiplayerUnsupported(localStatus,
                Context.IsMultiplayer, Context.ScreenId != 0))
        {
            bool multiplayer = AlphaRuntimePolicy.IsMultiplayerUnsupported(localStatus,
                Context.IsMultiplayer, Context.ScreenId != 0) || (Context.IsMultiplayer && !Context.IsMainPlayer);
            return new EngineeringViewSource(EngineeringWorkbenchAccess.GuestReadOnly, "host.main_player_required",
                text.Text(multiplayer ? "engineering.readonly.multiplayer" : "engineering.readonly.guest"),
                false, true, false, false, 0, 0, 0, saveGeneration,
                codexRevision, difficulty, skillLevel, skillAvailable, geneEngineerActive,
                Array.Empty<EngineeringMaterialEntry>());
        }
        if (!Context.IsWorldReady || Game1.player == null)
            return UnavailableWithContext(text, "host.world.unavailable", text.Text("engineering.readonly.unavailable"),
                difficulty, codexRevision, skillLevel, skillAvailable, geneEngineerActive);
        if (hostApi == null || engineeringApi == null || geneBankApi == null || inspection == null ||
            query == null || catalog == null)
            return UnavailableWithContext(text, "host.engineering.capability_unavailable",
                text.Text("engineering.readonly.unavailable"), difficulty, codexRevision, skillLevel, skillAvailable,
                geneEngineerActive);
        var status = hostApi.GetStatus();
        if (AlphaRuntimePolicy.IsMultiplayerUnsupported(status, Context.IsMultiplayer, Context.ScreenId != 0))
            return new EngineeringViewSource(EngineeringWorkbenchAccess.GuestReadOnly, "host.main_player_required",
                text.Text("engineering.readonly.multiplayer"), false, true, false, false, 0, 0, 0, saveGeneration,
                codexRevision, difficulty, skillLevel, skillAvailable, geneEngineerActive,
                Array.Empty<EngineeringMaterialEntry>());
        if (!status.IsInitialized || !status.IsSaveSessionAvailable ||
            !status.Capabilities.HasFlag(HostApiCapabilities.Engineering))
            return WithContext(new EngineeringViewSource(EngineeringWorkbenchAccess.Unavailable,
                "host.save.unavailable", text.Text("engineering.readonly.unavailable"), false, false, false, false,
                0, 0, 0, saveGeneration, codexRevision, difficulty, skillLevel, skillAvailable, geneEngineerActive,
                Array.Empty<EngineeringMaterialEntry>()), difficulty, codexRevision, skillLevel, skillAvailable,
                geneEngineerActive);
        if (status.Role == HostMultiplayerRole.Guest)
            return new EngineeringViewSource(EngineeringWorkbenchAccess.GuestReadOnly, "host.main_player_required",
                text.Text("engineering.readonly.guest"), false, true, false, false, 0, 0, 0, saveGeneration,
                codexRevision, difficulty, skillLevel, skillAvailable, geneEngineerActive,
                Array.Empty<EngineeringMaterialEntry>());
        HostGeneBankSnapshot bankSnapshot;
        try { bankSnapshot = geneBankApi.GetGeneBank(BaseOfficialContent.OwnerId); }
        catch (Exception ex)
        {
            monitor.Log($"Base gene engineering workbench gene bank read failed: {ex.GetType().Name}", LogLevel.Trace);
            bankSnapshot = new HostGeneBankSnapshot(HostGeneBankReadStatus.Unavailable, "host.bank.unavailable");
        }
        if (bankSnapshot.Status != HostGeneBankReadStatus.Available || bankSnapshot.Records == null)
            return new EngineeringViewSource(EngineeringWorkbenchAccess.Unavailable,
                bankSnapshot.ErrorCode ?? "host.bank.unavailable", text.Text("engineering.readonly.unavailable"),
                false, false, false, false, bankSnapshot.CoreRevision, bankSnapshot.BankRevision,
                Math.Max(0, Game1.player.Money), saveGeneration, codexRevision, difficulty, skillLevel,
                skillAvailable, geneEngineerActive, Array.Empty<EngineeringMaterialEntry>());
        long coreRevision = bankSnapshot.CoreRevision;
        long bankRevision = bankSnapshot.BankRevision;
        int money = Math.Max(0, Game1.player.Money);
        var visibility = EngineeringContent.HostVisibilityFor(difficulty);
        HostGeneBankCarrierQueryResult? carrierQuery;
        try
        {
            carrierQuery = geneBankApi.QueryGeneBankCarriers(BaseOfficialContent.OwnerId,
                new HostGeneBankCarrierFilter(Visibility: visibility));
        }
        catch (Exception ex)
        {
            monitor.Log($"Base gene engineering workbench carrier query failed: {ex.GetType().Name}", LogLevel.Trace);
            carrierQuery = new HostGeneBankCarrierQueryResult(HostGeneBankReadStatus.Unavailable, "host.bank.unavailable");
        }
        string? carrierQueryError = carrierQuery.Status == HostGeneBankReadStatus.Available
            ? null
            : carrierQuery.ErrorCode ?? "host.bank.unavailable";
        HostEngineeringCarrierQueryResult? backpackCarriers = null;
        string? backpackCarrierError = null;
        if (status.Capabilities.HasFlag(HostApiCapabilities.EngineeringCarrierProjection))
        {
            try
            {
                backpackCarriers = engineeringApi.QueryPlayerCarriers(BaseOfficialContent.OwnerId,
                    new HostEngineeringCarrierFilter(Visibility: visibility));
                if (backpackCarriers == null ||
                    backpackCarriers.Status != HostEngineeringCarrierQueryStatus.Available)
                    backpackCarrierError = backpackCarriers?.ErrorCode ?? "host.engineering.carrier_unavailable";
            }
            catch (Exception ex)
            {
                monitor.Log($"Base gene engineering workbench player carrier query failed: {ex.GetType().Name}", LogLevel.Trace);
                backpackCarrierError = "host.engineering.carrier_unavailable";
            }
        }
        else backpackCarrierError = "host.engineering.carrier_query.unsupported";
        var entries = new List<EngineeringMaterialEntry>();
        var definitions = catalog.InheritanceCarriers ?? Array.Empty<InheritanceCarrierDefinition>();
        var blankIds = new HashSet<string>(definitions.Where(item => item != null)
            .Select(item => item.BlankResourceId), StringComparer.Ordinal);
        var resourceIds = new HashSet<string>(definitions.Where(item => item != null)
            .Select(item => item.ResourceId), StringComparer.Ordinal);
        BuildInventoryEntries(entries, text, blankIds, resourceIds, backpackCarriers);
        BuildGeneBankEntries(entries, bankSnapshot.Records, carrierQuery, visibility, text);
        bool canWrite = AlphaRuntimePolicy.CanWriteLocalSinglePlayer(status, Context.IsMultiplayer,
            Context.ScreenId != 0, saveLoaded, Context.IsWorldReady, Context.IsMainPlayer, Game1.player != null);
        var access = canWrite ? EngineeringWorkbenchAccess.Available : EngineeringWorkbenchAccess.ReadOnly;
        string? readOnlyReason = canWrite ? null :
            status.CanWrite ? text.Text("engineering.readonly.default") : text.Text("engineering.error.write_unavailable");
        return new EngineeringViewSource(access, null, readOnlyReason,
            canWrite, true, true, false, coreRevision, bankRevision, money, saveGeneration, codexRevision,
            difficulty, skillLevel, skillAvailable, geneEngineerActive, entries.AsReadOnly(), carrierQueryError)
        {
            BackpackCarrierQueryErrorCode = backpackCarrierError
        };
    }

    private static EngineeringViewSource UnavailableWithContext(GeneticsBrowserText text, string errorCode,
        string reason, ResearchDifficulty difficulty, long codexRevision, int? skillLevel, bool skillAvailable,
        bool geneEngineerActive) =>
        new(EngineeringWorkbenchAccess.Unavailable, errorCode, reason, false, false, false, false, 0, 0, 0, 0,
            codexRevision, difficulty, skillLevel, skillAvailable, geneEngineerActive,
            Array.Empty<EngineeringMaterialEntry>());

    private EngineeringViewSource WithContext(EngineeringViewSource source, ResearchDifficulty difficulty,
        long codexRevision, int? skillLevel, bool skillAvailable, bool geneEngineerActive) =>
        source with
        {
            Difficulty = difficulty,
            CodexRevision = codexRevision,
            SkillLevel = skillLevel,
            SkillAvailable = skillAvailable,
            GeneEngineerActive = geneEngineerActive
        };

    private void BuildInventoryEntries(List<EngineeringMaterialEntry> entries, GeneticsBrowserText text,
        HashSet<string> blankIds, HashSet<string> resourceIds, HostEngineeringCarrierQueryResult? carrierProjection)
    {
        var items = Game1.player?.Items;
        if (items == null) return;
        var projectedBySlot = new Dictionary<int, HostEngineeringCarrierEntry>();
        if (carrierProjection?.Status == HostEngineeringCarrierQueryStatus.Available &&
            carrierProjection.Entries != null)
        {
            foreach (var projected in carrierProjection.Entries)
            {
                if (projected == null || projected.SlotIndex < 0) continue;
                projectedBySlot.TryAdd(projected.SlotIndex, projected);
            }
        }
        for (int slot = 0; slot < items.Count; slot++)
        {
            var item = items[slot];
            if (item == null) continue;
            var slotRef = new HostEngineeringSlotRef("player", slot.ToString(CultureInfo.InvariantCulture));
            string displayName = string.IsNullOrWhiteSpace(item.DisplayName)
                ? text.Text("engineering.picker.summary.ordinary")
                : item.DisplayName;
            if (projectedBySlot.TryGetValue(slot, out var projected))
            {
                if (projected.Resolved && !string.IsNullOrWhiteSpace(projected.CarrierMaterialId))
                {
                    entries.Add(new EngineeringMaterialEntry
                    {
                        Key = EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack, slotRef,
                            EngineeringMaterialKind.LoadedCarrier, projected.CarrierMaterialId),
                        Source = EngineeringMaterialSource.Backpack,
                        Slot = slotRef,
                        Kind = EngineeringMaterialKind.LoadedCarrier,
                        ItemId = projected.QualifiedItemId,
                        DisplayName = DisplayNameForCarrier(projected.QualifiedItemId, item.DisplayName, text),
                        Quantity = projected.Quantity,
                        CarrierMaterialId = projected.CarrierMaterialId,
                        Carrier = EngineeringMaterialRules.CarrierInfoFromHost(projected),
                        SpeciesId = projected.SpeciesId
                    });
                }
                else
                {
                    entries.Add(new EngineeringMaterialEntry
                    {
                        Key = EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack, slotRef,
                            EngineeringMaterialKind.LoadedCarrier, "invalid:" + slot.ToString(CultureInfo.InvariantCulture)),
                        Source = EngineeringMaterialSource.Backpack,
                        Slot = slotRef,
                        Kind = EngineeringMaterialKind.LoadedCarrier,
                        ItemId = projected.QualifiedItemId,
                        DisplayName = DisplayNameForCarrier(projected.QualifiedItemId, item.DisplayName, text),
                        Quantity = projected.Quantity,
                        UnavailableReason = text.Text("engineering.picker.reason.carrier-binding-invalid")
                    });
                }
                continue;
            }
            if (resourceIds.Contains(item.QualifiedItemId))
            {
                // 投影不可用或槽位未能确认时保留未知候选，不读取 ModData 绑定或猜测载荷；仅手动选择并由 Host 预览校验。
                entries.Add(new EngineeringMaterialEntry
                {
                    Key = EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack, slotRef,
                        EngineeringMaterialKind.LoadedCarrier, "unknown:" + slot.ToString(CultureInfo.InvariantCulture)),
                    Source = EngineeringMaterialSource.Backpack,
                    Slot = slotRef,
                    Kind = EngineeringMaterialKind.LoadedCarrier,
                    ItemId = item.QualifiedItemId,
                    DisplayName = DisplayNameForCarrier(item.QualifiedItemId, item.DisplayName, text),
                    Quantity = item.Stack,
                    Carrier = null
                });
                continue;
            }
            var extraction = SafeEligibility(item, HostMaterialUse.EngineeringExtraction);
            var lookup = extraction.Lookup;
            if (lookup.Status == HostMaterialLookupStatus.Unbound && blankIds.Contains(item.QualifiedItemId))
            {
                entries.Add(new EngineeringMaterialEntry
                {
                    Key = EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack, slotRef,
                        EngineeringMaterialKind.BlankCarrier, item.QualifiedItemId),
                    Source = EngineeringMaterialSource.Backpack,
                    Slot = slotRef,
                    Kind = EngineeringMaterialKind.BlankCarrier,
                    ItemId = item.QualifiedItemId,
                    DisplayName = displayName,
                    Quantity = item.Stack
                });
                continue;
            }
            var editing = extraction.Relevant && lookup.Resolved
                ? SafeEligibility(item, HostMaterialUse.EngineeringGeneEditing)
                : extraction;
            bool relevant = extraction.Relevant || editing.Relevant ||
                GeneticEntityIdentity.Classify(lookup, catalog, item.QualifiedItemId).IsRecognized;
            if (lookup.Resolved && lookup.Material?.Record?.Material != null &&
                lookup.Material.State is "core.active" or "core.stored")
            {
                string? materialId = !string.IsNullOrWhiteSpace(lookup.MaterialId)
                    ? lookup.MaterialId
                    : lookup.Material.Record.MaterialId;
                entries.Add(new EngineeringMaterialEntry
                {
                    Key = EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack, slotRef,
                        EngineeringMaterialKind.Material, materialId ?? slot.ToString(CultureInfo.InvariantCulture)),
                    Source = EngineeringMaterialSource.Backpack,
                    Slot = slotRef,
                    Kind = EngineeringMaterialKind.Material,
                    ItemId = item.QualifiedItemId,
                    DisplayName = displayName,
                    Quantity = item.Stack,
                    MaterialId = materialId,
                    Tracked = lookup.Material,
                    SpeciesId = lookup.SpeciesId ?? lookup.Material.Record.Material.Identity.SpeciesId,
                    Role = lookup.Role,
                    SubjectCategory = TrustedItemCategoryResolver.FromItem(item),
                    ExtractionEligibility = extraction,
                    EditEligibility = editing,
                    Relevant = relevant
                });
                continue;
            }
            string reasonKey = MaterialEligibilityRules.EngineeringReasonKey(
                extraction.ReasonCode ?? editing.ReasonCode);
            entries.Add(new EngineeringMaterialEntry
            {
                Key = EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack, slotRef,
                    EngineeringMaterialKind.Ordinary, item.QualifiedItemId),
                Source = EngineeringMaterialSource.Backpack,
                Slot = slotRef,
                Kind = EngineeringMaterialKind.Ordinary,
                ItemId = item.QualifiedItemId,
                DisplayName = displayName,
                Quantity = item.Stack,
                MaterialId = lookup.MaterialId,
                SpeciesId = lookup.SpeciesId,
                Role = lookup.Role,
                SubjectCategory = TrustedItemCategoryResolver.FromItem(item),
                UnavailableReason = text.Text(reasonKey),
                Relevant = relevant
            });
        }
    }

    private void BuildGeneBankEntries(List<EngineeringMaterialEntry> entries,
        IReadOnlyList<HostGeneBankRecord> records, HostGeneBankCarrierQueryResult? carrierQuery,
        HostEngineeringInfoVisibility visibility, GeneticsBrowserText text)
    {
        foreach (var record in records)
        {
            if (record == null || record.IsCarrier || string.IsNullOrWhiteSpace(record.RecordId)) continue;
            var slotRef = new HostEngineeringSlotRef("gene-bank", record.RecordId);
            var lookup = record.Lookup;
            bool resolved = lookup != null && lookup.Resolved && lookup.Material?.Record?.Material != null &&
                lookup.Material.State is "core.active" or "core.stored";
            string displayName = string.IsNullOrWhiteSpace(record.DisplayName)
                ? text.Text("engineering.picker.summary.ordinary")
                : record.DisplayName;
            var extraction = SafeGeneBankEligibility(record.RecordId, HostMaterialUse.EngineeringExtraction);
            var editing = SafeGeneBankEligibility(record.RecordId, HostMaterialUse.EngineeringGeneEditing);
            var queriedLookup = extraction.Lookup.Resolved ? extraction.Lookup : editing.Lookup.Resolved
                ? editing.Lookup : lookup ?? extraction.Lookup;
            if (resolved && queriedLookup != null && queriedLookup.Material != null)
            {
                string? materialId = !string.IsNullOrWhiteSpace(record.MaterialId)
                    ? record.MaterialId
                    : queriedLookup.Material.Record.MaterialId;
                entries.Add(new EngineeringMaterialEntry
                {
                    Key = EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.GeneBank, slotRef,
                        EngineeringMaterialKind.Material, materialId ?? record.RecordId),
                    Source = EngineeringMaterialSource.GeneBank,
                    Slot = slotRef,
                    Kind = EngineeringMaterialKind.Material,
                    ItemId = record.QualifiedItemId,
                    DisplayName = displayName,
                    Quantity = record.Quantity,
                    MaterialId = materialId,
                    Tracked = queriedLookup.Material,
                    SpeciesId = queriedLookup.SpeciesId ?? queriedLookup.Material.Record.Material.Identity.SpeciesId,
                    Role = queriedLookup.Role,
                    SubjectCategory = TrustedItemCategoryResolver.FromQualifiedItemId(record.QualifiedItemId),
                    ExtractionEligibility = extraction,
                    EditEligibility = editing,
                    Relevant = true
                });
            }
            else
            {
                entries.Add(new EngineeringMaterialEntry
                {
                    Key = EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.GeneBank, slotRef,
                        EngineeringMaterialKind.Material, record.MaterialId ?? record.RecordId),
                    Source = EngineeringMaterialSource.GeneBank,
                    Slot = slotRef,
                    Kind = EngineeringMaterialKind.Material,
                    ItemId = record.QualifiedItemId,
                    DisplayName = displayName,
                    Quantity = record.Quantity,
                    MaterialId = record.MaterialId,
                    SpeciesId = queriedLookup?.SpeciesId ?? lookup?.SpeciesId,
                    Role = queriedLookup?.Role ?? lookup?.Role,
                    SubjectCategory = TrustedItemCategoryResolver.FromQualifiedItemId(record.QualifiedItemId),
                    UnavailableReason = text.Text(MaterialEligibilityRules.EngineeringReasonKey(
                        extraction.ReasonCode ?? editing.ReasonCode))
                });
            }
        }
        if (carrierQuery == null || carrierQuery.Status != HostGeneBankReadStatus.Available ||
            carrierQuery.Entries == null) return;
        bool restricted = visibility is HostEngineeringInfoVisibility.NoAlleleDetails or
            HostEngineeringInfoVisibility.SpeciesOnly;
        foreach (var entry in carrierQuery.Entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.RecordId) ||
                string.IsNullOrWhiteSpace(entry.MaterialId)) continue;
            var slotRef = new HostEngineeringSlotRef("gene-bank", entry.RecordId);
            bool payloadKnown = !string.IsNullOrWhiteSpace(entry.LocusId) &&
                !string.IsNullOrWhiteSpace(entry.AlleleId);
            var info = new EngineeringCarrierInfo(entry.MaterialId, payloadKnown, entry.SpeciesId,
                entry.DefinitionId, entry.ResourceId, entry.LocusId, entry.SourceCopyPosition, entry.AlleleId,
                entry.SourceMaterialId, entry.TraceId, entry.ExtractedAtClockId, entry.ExtractedAtTick,
                entry.Protected, restricted);
            entries.Add(new EngineeringMaterialEntry
            {
                Key = EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.GeneBank, slotRef,
                    EngineeringMaterialKind.LoadedCarrier, entry.MaterialId),
                Source = EngineeringMaterialSource.GeneBank,
                Slot = slotRef,
                Kind = EngineeringMaterialKind.LoadedCarrier,
                ItemId = entry.QualifiedItemId,
                DisplayName = DisplayNameForCarrier(entry.QualifiedItemId, null, text),
                Quantity = entry.Quantity,
                CarrierMaterialId = entry.MaterialId,
                Carrier = info,
                SpeciesId = entry.SpeciesId
            });
        }
    }

    private static string DisplayNameForCarrier(string qualifiedItemId, string? itemDisplayName,
        GeneticsBrowserText text)
    {
        if (string.Equals(qualifiedItemId, BaseOfficialContent.LoadedCarrierQualifiedItemId, StringComparison.Ordinal))
            return text.SafeText(EngineeringContent.LoadedCarrierNameKey,
                text.Text("engineering.picker.summary.loaded-carrier"));
        if (!string.IsNullOrWhiteSpace(itemDisplayName)) return itemDisplayName!;
        return text.Text("engineering.picker.summary.loaded-carrier");
    }

    private static string LookupReasonKey(HostMaterialLookupStatus? status) => status switch
    {
        HostMaterialLookupStatus.Unbound => "engineering.picker.reason.not-genetic",
        HostMaterialLookupStatus.InvalidBinding or HostMaterialLookupStatus.ForeignSave or
            HostMaterialLookupStatus.MissingMaterial or HostMaterialLookupStatus.InactiveMaterial or
            HostMaterialLookupStatus.QuantityMismatch or HostMaterialLookupStatus.MappingMismatch =>
            "engineering.picker.reason.invalid-material",
        HostMaterialLookupStatus.Unavailable or HostMaterialLookupStatus.UnsupportedEntity or
            HostMaterialLookupStatus.Unauthorized => "engineering.picker.reason.unavailable",
        _ => "engineering.picker.reason.not-genetic"
    };

    private HostMaterialEligibility SafeEligibility(Item item, HostMaterialUse use)
    {
        if (materialEligibility == null)
            return MaterialEligibilityRules.UnavailableResult("host.material.unsupported");
        try
        {
            return materialEligibility.QueryMaterialEligibility(BaseOfficialContent.OwnerId, item, use) ??
                MaterialEligibilityRules.UnavailableResult("host.material.unavailable");
        }
        catch (Exception)
        {
            return MaterialEligibilityRules.UnavailableResult("host.material.unavailable");
        }
    }

    private HostMaterialEligibility SafeGeneBankEligibility(string recordId, HostMaterialUse use)
    {
        if (materialEligibility == null)
            return MaterialEligibilityRules.UnavailableResult("host.material.unsupported");
        try
        {
            return materialEligibility.QueryGeneBankMaterialEligibility(BaseOfficialContent.OwnerId, recordId, use) ??
                MaterialEligibilityRules.UnavailableResult("host.material.unavailable");
        }
        catch (Exception)
        {
            return MaterialEligibilityRules.UnavailableResult("host.material.unavailable");
        }
    }

    /// <summary>Host 权威无副作用预览转发；客机/主玩家/存档门禁由 Host 与本地双重校验，不写入任何状态。</summary>
    public HostEngineeringPreviewResult Preview(HostEngineeringRequest request)
    {
        if (!saveLoaded || hostApi == null || engineeringApi == null)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable, "host.engineering.unavailable");
        if (!Context.IsMainPlayer || !Context.IsWorldReady || Game1.player == null)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unauthorized, "host.main_player_required");
        HostApiStatus status;
        try { status = hostApi.GetStatus(); }
        catch (Exception) { return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable, "host.engineering.unavailable"); }
        if (AlphaRuntimePolicy.IsMultiplayerUnsupported(status, Context.IsMultiplayer, Context.ScreenId != 0))
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unauthorized, AlphaRuntimePolicy.SinglePlayerOnlyError);
        if (!status.IsInitialized || !status.IsSaveSessionAvailable)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable, "host.save.unavailable");
        if (status.Role == HostMultiplayerRole.Guest)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unauthorized, "host.main_player_required");
        try
        {
            return engineeringApi.PreviewEngineering(BaseOfficialContent.OwnerId, request) ??
                new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable, "host.engineering.unavailable");
        }
        catch (Exception ex)
        {
            monitor.Log($"Base gene engineering preview failed: {ex.GetType().Name}", LogLevel.Trace);
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable, "host.engineering.internal");
        }
    }

    /// <summary>Host 权威即时执行转发；客机/只读/主玩家/存档门禁由 Host 与本地双重校验，不伪造回滚或结果。</summary>
    public HostEngineeringOperationResult Execute(HostEngineeringRequest request)
    {
        if (!saveLoaded || hostApi == null || engineeringApi == null)
            return new HostEngineeringOperationResult(HostOperationStatus.Unavailable, "host.engineering.unavailable");
        if (!Context.IsMainPlayer || !Context.IsWorldReady || Game1.player == null)
            return new HostEngineeringOperationResult(HostOperationStatus.Unauthorized, "host.main_player_required");
        HostApiStatus status;
        try { status = hostApi.GetStatus(); }
        catch (Exception) { return new HostEngineeringOperationResult(HostOperationStatus.Unavailable, "host.engineering.unavailable"); }
        if (AlphaRuntimePolicy.IsMultiplayerUnsupported(status, Context.IsMultiplayer, Context.ScreenId != 0))
            return new HostEngineeringOperationResult(HostOperationStatus.Unauthorized, AlphaRuntimePolicy.SinglePlayerOnlyError);
        if (!status.IsInitialized || !status.IsSaveSessionAvailable)
            return new HostEngineeringOperationResult(HostOperationStatus.Unavailable, "host.save.unavailable");
        if (status.Role == HostMultiplayerRole.Guest)
            return new HostEngineeringOperationResult(HostOperationStatus.Unauthorized, "host.main_player_required");
        if (!status.CanWrite)
            return new HostEngineeringOperationResult(HostOperationStatus.Unavailable, "host.write.unavailable");
        try
        {
            var result = engineeringApi.ExecuteEngineering(BaseOfficialContent.OwnerId, request) ??
                new HostEngineeringOperationResult(HostOperationStatus.Unavailable, "host.engineering.unavailable");
            if (result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused)
                pendingUiRefresh = true;
            return result;
        }
        catch (Exception ex)
        {
            monitor.Log($"Base gene engineering execution failed: {ex.GetType().Name}", LogLevel.Trace);
            return new HostEngineeringOperationResult(HostOperationStatus.Unavailable, "host.engineering.internal");
        }
    }
}
