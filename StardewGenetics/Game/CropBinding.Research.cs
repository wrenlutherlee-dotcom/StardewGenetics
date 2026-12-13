using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewGenetics.Core;
using StardewGenetics.Persistence;
using StardewModdingAPI;
using StardewValley;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private const string ResearchKey = "StardewGenetics.Core/Research1";

    private static ResearchProgress? LoadResearch(Farmer who)
    {
        if (!who.modData.TryGetValue(ResearchKey, out var raw))
        {
            var fresh = new ResearchProgress();
            fresh.UseSettings(settings);
            return fresh;
        }
        try
        {
            var state = JsonSerializer.Deserialize<ResearchProgress>(raw);
            if (state is { Discoveries: not null, Steps: not null, Crops: not null, Alleles: not null, Types: not null,
                Traits: not null, Contacts: not null, Path: "" or "育种" or "工程", Specialty: not null }
                && state.Technologies != null && state.Types.Values.All(v => v != null))
            {
                state.UseSettings(settings);
                return state;
            }
        }
        catch (JsonException) { }
        log.LogOnce(L.T("ui.damaged-research-record-original-preserved"), LogLevel.Error);
        return null;
    }

    private static void SaveResearch(ResearchProgress state)
    {
        // 联机菜单打开期间仍可能有物品进入背包。
        if (LoadResearch(Game1.player) is not { } latest) return;
        state.Contacts.UnionWith(latest.Contacts);
        state.Settle(settings);
        Game1.player.modData[ResearchKey] = JsonSerializer.Serialize(state);
        SyncEngineeringRecipes(state);
        if (!latest.EngineeringRecipesUnlocked && state.EngineeringRecipesUnlocked)
            Game1.addHUDMessage(new HUDMessage(L.T("ui.level-5-genetics-bench-and-gene")));
    }

    private static void TrackItems(IEnumerable<Item> items, bool migrate = false)
    {
        if (!migrate && !items.Any(i => i != null && i.modData.ContainsKey(GenomeKey))) return;
        var state = LoadResearch(Game1.player);
        if (state == null) return;
        var count = state.Contacts.Count;
        foreach (var item in items)
            if (item != null && BenchMenu.ReadVariety(item, out var genome))
                state.Contacts.Add(genome.SourceId);
        if (migrate && !state.Migrated)
        {
            Game1.player.modData.TryGetValue("StardewGenetics.Core/Journal1", out var raw);
            var journal = BreedingJournal.Read(raw);
            if (journal != null)
            {
                foreach (var entry in journal.Entries)
                    if (binding.TryDecodeViable(entry.Genome, out var old))
                    {
                        state.Observe(genetics, old);
                        state.Steps.Add("Register");
                    }
                state.Migrated = true;
            }
            SaveResearch(state);
        }
        else if (migrate || count != state.Contacts.Count) SaveResearch(state);
    }

    private static SButton researchCenterKey;

    private static void SetResearchKey(ModEntry mod)
    {
        string? name = mod.Settings.ResearchCenterKey?.Trim();
        if (Enum.GetNames<SButton>().Contains(name, StringComparer.OrdinalIgnoreCase)
            && Enum.TryParse(name, true, out SButton button) && button != SButton.None)
            researchCenterKey = button;
        else
        {
            researchCenterKey = SButton.F8;
            mod.Monitor.Log(L.T("ui.invalid-researchcenterkey-using-f8", name), LogLevel.Warn);
        }
        uprootKey = Enum.TryParse<SButton>(mod.Settings.UprootKey, true, out var key) && Enum.IsDefined(key) ? key : SButton.F7;
        if (uprootKey == researchCenterKey)
        {
            uprootKey = SButton.None;
            mod.Monitor.Log(L.T("config.conflict"), LogLevel.Warn);
        }
    }

    internal static void RefreshOptions(ModEntry mod)
    {
        SetResearchKey(mod);
        TooltipPatch.ClearCache();
    }

    private static void RegisterResearch(ModEntry mod)
    {
        mod.Helper.Events.Input.ButtonPressed += (_, e) =>
        {
            if (e.Button != researchCenterKey || !Context.IsWorldReady || !Context.IsPlayerFree
                || Game1.activeClickableMenu != null || mod.Helper.Input.IsSuppressed(e.Button)) return;
            mod.Helper.Input.Suppress(e.Button);
            Game1.activeClickableMenu = new BenchMenu(null);
        };
    }

    private sealed partial class BenchMenu
    {
        private readonly Page[] pages;
        private GeneticDisplay.Chapter[] guidePages = Array.Empty<GeneticDisplay.Chapter>();

        private static GeneticDisplay.Chapter[] DiscoveredGuide()
        {
            // 共享图鉴只汇总知识，不复制经验、职业或完成记录。
            var team = Game1.getAllFarmers().Select(LoadResearch).OfType<ResearchProgress>().ToArray();
            bool Known(string locus, string[] copies)
            {
                string type = ResearchProgress.TypeKey(2, copies);
                return team.Any(r => r.Types.TryGetValue(locus, out var types) && types.Contains(type));
            }
            return display.BuildGuide(guideConfig,(id,copies) =>
                (id != "Stability" || settings.Visible(GeneticInfo.GeneticStability,ViewLevel)) &&
                settings.Visible(GeneticInfo.Phenotype,ViewLevel) && Known(id,copies),CropName).ToArray();
        }
        private readonly ResearchProgress progress;
        private readonly bool validResearch;
        private int studyPage;
        private bool CanEdit(EngineeringAction op) => progress.CanEngineer(op, settings);
        private bool CanSplit => progress.CanSplit(settings);
        private string Title => station == null ? L.T("ui.research-center") : station.ItemId == LabId ? L.T("ui.genetics-bench") : L.T("ui.breeding-bench");

        private void Discover(string? id, string evidence)
        {
            if (!validResearch || id == null) return;
            int before = progress.Experience;
            if (!progress.Discover(id, evidence)) return;
            SaveResearch(progress);
            if (!settings.CanDiagnose(progress.Level)) return;
            string name = L.Label(GeneticDiscovery.Catalog.First(d => d.Id == id).Name);
            int gain = progress.Experience - before;
            Game1.addHUDMessage(new HUDMessage(L.T("ui.discovery", name) + (gain > 0 ? L.T("ui.research-xp-2", gain) : "")));
        }

        private void Record(string step)
        {
            if (!validResearch) return;
            int before = progress.Experience;
            if (!progress.Steps.Add(step)) return;
            SaveResearch(progress);
            if (progress.Experience > before) Game1.addHUDMessage(new HUDMessage(L.T("ui.research-xp", progress.Experience - before)));
        }

        private Rectangle Career(int i) => new(X + 38 + i * (W - 70) / 2, Y + H - 88, (W - 80) / 2, 50);
        private bool PickCareer => progress.Level >= 5 && progress.Path == "" || progress.Level == 10 && progress.Specialty == "";

        private void ResearchClick(int x, int y)
        {
            if (page == Page.Study)
            {
                if (Prev.Contains(x, y)) studyPage = Math.Max(0, studyPage - 1);
                if (Next.Contains(x, y)) studyPage = Math.Min(2, studyPage + 1);
                return;
            }
            if (page != Page.Research || !PickCareer || !validResearch) return;
            for (int i = 0; i < 2; i++)
                if (Career(i).Contains(x, y) && progress.Choose(i == 0))
                {
                    SaveResearch(progress);
                    return;
                }
        }

        private void DrawResearch(SpriteBatch b)
        {
            if (!validResearch)
            {
                Text(b, L.T("ui.damaged-research-data-original-preserved"), Pick(0), Ink);
                return;
            }
            var r = progress;
            int xp = r.Experience, lv = r.Level;
            int goal = ResearchProgress.Thresholds[Math.Min(10, lv + 1)];
            int floor = ResearchProgress.Thresholds[lv];
            Text(b, L.T("ui.research-level-xp", lv, xp, goal, L.Label(r.Path), L.Label(r.Specialty)) + $"  ×{settings.Rules.ExperienceRate:0.##}",
                new Rectangle(X + 30, Y + 112, W - 60, 34), Ink);
            var bar = new Rectangle(X + 42, Y + 150, W - 84, 10);
            b.Draw(Game1.staminaRect, bar, Gold);
            bar.Width = (int)(bar.Width * (lv == 10 ? 1 : Math.Clamp((xp - floor) / (double)(goal - floor), 0, 1)));
            b.Draw(Game1.staminaRect, bar, Green);
            if (page == Page.Research)
            {
                string next = lv < 2 ? L.T("ui.register-items-for-xp-engineering-recipes")
                    : !r.Passed(false) ? L.T("ui.complete-breeding-and-earn-2-150")
                    : r.Path == "" ? L.T("ui.choose-a-profession-engineering-actions-unlock")
                    : settings.Rules.EngineeringEnabled && !r.CompletedEngineeringGate && !r.Passed(true) ? L.T("ui.complete-engineering-and-earn-15-000")
                    : lv < 10 ? L.T("ui.earn-15-000-xp-through-research") : L.T("ui.max-level-keep-exploring-the-guide");
                string detail = r.Path == "" ? L.T("ui.breeders-save-an-extra-day-preview", settings.Required("Split"))
                    : r.Path == "育种" ? (r.CanSplit(settings) ? L.T("ui.parent-separation-unlocked") : L.T("ui.parent-separation-at-level", settings.Required("Split"))) + L.T("ui.transplants-save-an-extra-day-unlimited")
                    : L.T("ui.repeat-unlocked-edits-specialize-to-waive");
                if (lv >= settings.Required("Statistics"))
                    detail += L.T("ui.nbred-seeds-nonviable", r.Offspring, r.Nonviable);
                detail += L.T("ui.nraise-and-pollinate-at-the-breeding", settings.Required("Extract"), settings.Required("Combine"));
                if (PickCareer) detail += L.T("ui.nprofession-choices-are-permanent");
                Text(b, L.T("ui.seen-observed-alleles-traits-n-n", r.Contacts.Count, r.Crops.Count, settings.Visible(GeneticInfo.Genotype,lv) ? r.Alleles.Count.ToString() : "?", r.Traits.Count, next, detail),
                    new Rectangle(X + 38, Y + 168, W - 76, H - 259), Ink);
                if (PickCareer)
                {
                    bool first = r.Path == "";
                    Box(b, Career(0), first ? L.T("ui.choose-breeder") : r.Path == "育种" ? L.T("ui.double-sampling") : L.T("ui.efficient-copying"), true);
                    Box(b, Career(1), first ? L.T("ui.choose-engineer") : r.Path == "育种" ? L.T("ui.induced-breeding") : L.T("ui.efficient-induction"), true);
                }
                return;
            }
            if (page == Page.Discoveries)
            {
                int height = (H - 224) / GeneticDiscovery.Catalog.Length;
                int index = 0;
                foreach (var (id, name, hint) in GeneticDiscovery.Catalog)
                {
                    var area = new Rectangle(X + 35, Y + 164 + index * height, W - 70, height - 2);
                    bool found = r.Discoveries.TryGetValue(id, out var evidence) && settings.CanDiagnose(r.Level);
                    b.Draw(Game1.staminaRect, area, index % 2 == 0 ? Cream : Color.Wheat);
                    Text(b, found ? $"{L.Label(name)} · {L.Label(hint)}\n{evidence}" : index < 3 ? L.T("ui.unknown-extraction") : L.T("ui.unknown-pairing"),
                        area, found ? Green : Ink);
                    index++;
                }
                Text(b, L.T("ui.discovered-up-to-150-xp-per", r.Discoveries.Count, index, 150 * settings.Rules.ExperienceRate),
                    new Rectangle(X + 36, Y + H - 60, W - 72, 35), Ink);
                return;
            }
            bool study = page == Page.Study;
            var rows = study
                ? r.Studies().Skip(studyPage * 6).Take(6).Select(s =>
                    (s.Count >= s.Goal, $"{s.Name}  {Math.Min(s.Count, s.Goal)} / {s.Goal}")).ToArray()
                : (page == Page.Basic ? ResearchProgress.First : ResearchProgress.Second)
                    .Select(s => (r.Steps.Contains(s.Key), L.Label(s.Hint))).ToArray();
            int h = (H - 251) / rows.Length;
            for (int i = 0; i < rows.Length; i++)
            {
                var (done, hint) = rows[i];
                Text(b, (done ? L.T("ui.done-2") : L.T("ui.pending")) + hint,
                    new Rectangle(X + 30, Y + 165 + h * i, W - 60, h), done ? Green : Ink);
            }
            if (study)
            {
                Box(b, Prev, L.T("ui.previous"), enabled: studyPage > 0);
                Box(b, Next, L.T("ui.next"), enabled: studyPage < 2);
            }
            Text(b, study ? L.T("ui.page-3-525-xp-each", studyPage + 1,525 * settings.Rules.ExperienceRate) : r.Passed(page == Page.Advanced) ? L.T("ui.complete-includes-legacy-progress") : L.T("ui.any-order-700-xp-automatically-on",700 * settings.Rules.ExperienceRate),
                new Rectangle(X + (study ? 180 : 30), Prev.Y, W - (study ? 360 : 60), 44), Green);
        }
    }
}
