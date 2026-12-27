using System.Collections.ObjectModel;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B64EngineeringComponentTests
{
    private static EngineeringStructureView Build(B64Env env, GeneticRecord? record,
        EngineeringStructureViewMode mode = EngineeringStructureViewMode.Loci,
        ResearchDifficulty difficulty = ResearchDifficulty.Casual, string? search = null,
        EngineeringLocusFilterMode filter = EngineeringLocusFilterMode.All, bool selection = true,
        IReadOnlySet<EngineeringAddressKey>? planned = null, IReadOnlySet<string>? highlightLoci = null,
        int? highlightChr = null, IReadOnlySet<string>? highlightEffects = null,
        StardewGenetics.Core.Api.GeneticsCatalog? catalog = null, string? emptyLabel = null)
    {
        return EngineeringStructureBuilder.Build(new EngineeringStructureContext(
            record, "Test Material", "Backpack", "seed", 1, catalog ?? env.Catalog, env.Core.Query, difficulty,
            env.Text, mode, search, filter, selection, "Select", planned, highlightLoci, highlightChr, null,
            highlightEffects, emptyLabel));
    }

    [Fact]
    public void PickerFiltersByRoleSourceSearchUnavailableAndKeepsDistinctIdentities()
    {
        var env = new B64Env();
        var seedA = env.AddMaterial("0", "mat-seed-a", env.Record("parsnip", ("GrowthRate", new[] { "A", "a" })),
            "parsnip", "seed", "(O)472", 2, EngineeringMaterialSource.Backpack, "Parsnip Seeds A");
        var seedB = env.AddMaterial("1", "mat-seed-b", env.Record("parsnip", ("GrowthRate", new[] { "a", "a" })),
            "parsnip", "seed", "(O)472", 1, EngineeringMaterialSource.Backpack, "Parsnip Seeds B");
        var harvest = env.AddMaterial("2", "mat-harvest", env.Record("parsnip", ("GrowthRate", new[] { "a", "a" })),
            "parsnip", "harvest", "(O)24", 1, EngineeringMaterialSource.Backpack, "Parsnip");
        var blank = env.AddBlank("3", 3);
        var bank = env.AddMaterial("rec-1", "mat-bank", env.Record("parsnip", ("GrowthRate", new[] { "A", "a" })),
            "parsnip", "seed", "(O)472", 2, EngineeringMaterialSource.GeneBank, "Stored Parsnip Seed");
        var backpackCarrier = env.AddBackpackCarrier("4", "carrier-bp-1", 2);
        var bankCarrier = env.AddGeneBankCarrier("rec-2", "carrier-bank-1", "parsnip", "GrowthRate", "A", 1);
        var ordinary = env.AddOrdinary("5", "(O)390", "Stone", 5);

        IReadOnlyList<EngineeringPickerRow> Rows(EngineeringPickerRole role,
            EngineeringSourceFilter filter = EngineeringSourceFilter.All, string? search = null,
            bool showUnavailable = false) =>
            EngineeringMaterialPickerLogic.BuildRows(new EngineeringMaterialPickerInput(env.Entries, role, filter,
                search, showUnavailable, env.Catalog, env.Text, ResearchDifficulty.Casual, null, null));

        var donors = Rows(EngineeringPickerRole.ExtractionDonor);
        Assert.Equal(4, donors.Count);
        Assert.Contains(donors, row => row.EntryKey == seedA.Key);
        Assert.Contains(donors, row => row.EntryKey == seedB.Key);
        Assert.NotEqual(seedA.Key, seedB.Key);
        Assert.Equal(4, donors.Select(row => row.EntryKey).Distinct(StringComparer.Ordinal).Count());

        var withUnavailable = Rows(EngineeringPickerRole.ExtractionDonor, showUnavailable: true);
        Assert.True(withUnavailable.Count > donors.Count);
        Assert.Contains(withUnavailable, row => row.EntryKey == blank.Key && !row.Available &&
            row.StatusLabel.Contains("Blank carriers cannot be used", StringComparison.Ordinal));
        // Completely unrelated ordinary items stay hidden even when unavailable items are shown.
        Assert.DoesNotContain(withUnavailable, row => row.EntryKey == ordinary.Key);
        Assert.Contains(withUnavailable, row => row.EntryKey == bankCarrier.Key && !row.Available);
        Assert.Contains(withUnavailable, row => !row.Available && !row.CanSelect && row.HasStatusLabel);

        var backpackOnly = Rows(EngineeringPickerRole.ExtractionDonor, EngineeringSourceFilter.Backpack);
        Assert.All(backpackOnly, row => Assert.Equal(EngineeringMaterialSource.Backpack, row.Entry.Source));
        Assert.DoesNotContain(backpackOnly, row => row.EntryKey == bank.Key);
        var bankOnly = Rows(EngineeringPickerRole.ExtractionDonor, EngineeringSourceFilter.GeneBank);
        var onlyBank = Assert.Single(bankOnly);
        Assert.Equal(bank.Key, onlyBank.EntryKey);

        Assert.Single(Rows(EngineeringPickerRole.BlankCarrier));
        var blanks = Rows(EngineeringPickerRole.BlankCarrier, showUnavailable: false);
        Assert.Equal(blank.Key, blanks[0].EntryKey);
        Assert.Contains(Rows(EngineeringPickerRole.BlankCarrier, showUnavailable: true), row =>
            row.EntryKey == seedA.Key && row.StatusLabel.Contains("not blank carriers", StringComparison.Ordinal));

        var targets = Rows(EngineeringPickerRole.EditTarget);
        Assert.Contains(targets, row => row.EntryKey == seedA.Key);
        Assert.Contains(targets, row => row.EntryKey == seedB.Key);
        Assert.Contains(targets, row => row.EntryKey == bank.Key);
        Assert.DoesNotContain(targets, row => row.EntryKey == harvest.Key);
        Assert.Contains(Rows(EngineeringPickerRole.EditTarget, showUnavailable: true), row =>
            row.EntryKey == harvest.Key && row.StatusLabel.Contains("Harvest products", StringComparison.Ordinal));

        var searchB = Rows(EngineeringPickerRole.ExtractionDonor, search: "Seeds b");
        var found = Assert.Single(searchB);
        Assert.Equal(seedB.Key, found.EntryKey);
        Assert.Empty(Rows(EngineeringPickerRole.ExtractionDonor, search: "no-such-item"));
        Assert.Contains(Rows(EngineeringPickerRole.EditTarget), row =>
            row.SummaryLabel.Contains("Parsnip", StringComparison.Ordinal));
        // Same item type with different genetic material ids stays separate in summaries/search.
        Assert.NotEqual(seedA.MaterialId, seedB.MaterialId);
        Assert.Equal("mat-seed-a", seedA.IdentityKey.Split('|')[1]);
        Assert.Equal("mat-seed-b", seedB.IdentityKey.Split('|')[1]);

        var harness = new B64Harness(env);
        var vm = harness.Vm;
        Assert.Equal(4, vm.PickerEntries.Count);
        var rowA = vm.PickerEntries.Single(row => row.EntryKey == seedA.Key);
        vm.SelectEntry(rowA);
        Assert.True(vm.DonorSelected);
        Assert.Contains("Parsnip Seeds A", vm.DonorSummary, StringComparison.Ordinal);
        Assert.Empty(harness.Operations.PreviewRequests);
        Assert.Empty(harness.Operations.ExecuteRequests);
        Assert.Equal(2, env.Entries.Single(item => item.Key == seedA.Key).Quantity);
        Assert.Equal(1, env.Entries.Single(item => item.Key == seedB.Key).Quantity);
        Assert.Equal(2, env.Entries.Single(item => item.Key == seedA.Key).Tracked!.Quantity);

        vm.SelectSourceFilter(vm.SourceFilters.Single(option => option.Filter == EngineeringSourceFilter.GeneBank));
        Assert.Single(vm.PickerEntries);
        Assert.Equal(bank.Key, vm.PickerEntries[0].EntryKey);
        vm.SelectSourceFilter(vm.SourceFilters.Single(option => option.Filter == EngineeringSourceFilter.All));
        vm.ToggleShowUnavailable();
        Assert.True(vm.PickerEntries.Count > 4);
        vm.PickerSearchText = "Seeds b";
        Assert.Single(vm.PickerEntries);
        Assert.True(vm.DonorSelected);
        _ = harvest;
        _ = backpackCarrier;
    }

    [Fact]
    public void StructureViewsHandleDynamicPloidySpecialStructuresAddressesFiltersAndTraits()
    {
        var env = new B64Env();
        var record = env.Record("parsnip", ("GrowthRate", new[] { "A", "A" }), ("Yield", new[] { "B", "b" }));
        var loci = Build(env, record, EngineeringStructureViewMode.Loci);
        Assert.True(loci.HasMaterial);
        Assert.True(loci.PloidyVisible);
        Assert.Equal("2n", loci.PloidyText);
        var growth = loci.Loci.Single(row => row.LocusId == "GrowthRate");
        var yield = loci.Loci.Single(row => row.LocusId == "Yield");
        Assert.True(growth.IsHomozygous);
        Assert.False(growth.IsHeterozygous);
        Assert.Contains("Homozygous", growth.StateLabel, StringComparison.Ordinal);
        Assert.Contains("Heterozygous", yield.StateLabel, StringComparison.Ordinal);
        Assert.Contains("GrowthRate", growth.AddressLabel, StringComparison.Ordinal);
        Assert.Contains("Chr 1", growth.AddressLabel, StringComparison.Ordinal);
        Assert.Contains("A (1)", growth.ReferenceLabel, StringComparison.Ordinal);
        Assert.Contains("Highlight", growth.HighlightLabel, StringComparison.Ordinal);
        var growthAddresses = loci.Addresses.Where(row => row.LocusId == "GrowthRate").OrderBy(row => row.CopyPosition).ToArray();
        Assert.Equal(2, growthAddresses.Length);
        Assert.Equal(new[] { 0, 1 }, growthAddresses.Select(row => row.CopyPosition).ToArray());
        Assert.All(growthAddresses, row => Assert.Equal("A", row.AlleleLabel));
        Assert.NotEqual(growthAddresses[0].AddressLabel, growthAddresses[1].AddressLabel);

        var homozygous = Build(env, record, EngineeringStructureViewMode.Loci, filter: EngineeringLocusFilterMode.Homozygous);
        Assert.Contains(homozygous.Loci, row => row.LocusId == "GrowthRate");
        Assert.DoesNotContain(homozygous.Loci, row => row.LocusId == "Yield");
        Assert.All(homozygous.Loci, row => Assert.True(row.IsHomozygous));
        var homozygousIds = homozygous.Loci.Select(row => row.LocusId).ToHashSet(StringComparer.Ordinal);
        Assert.All(homozygous.Addresses, row => Assert.Contains(row.LocusId, homozygousIds));
        var heterozygous = Build(env, record, EngineeringStructureViewMode.Loci, filter: EngineeringLocusFilterMode.Heterozygous);
        Assert.Contains(heterozygous.Loci, row => row.LocusId == "Yield");
        Assert.DoesNotContain(heterozygous.Loci, row => row.LocusId == "GrowthRate");

        var searched = Build(env, record, EngineeringStructureViewMode.Loci, search: "Yield");
        Assert.Single(searched.Loci);
        Assert.Equal("Yield", searched.Loci[0].LocusId);
        Assert.All(searched.Addresses, row => Assert.Equal("Yield", row.LocusId));
        Assert.Empty(Build(env, record, EngineeringStructureViewMode.Loci, search: "NoSuchLocus").Loci);

        // Haploid/one-copy material does not display homozygous/heterozygous labels.
        var haploid = env.Record("parsnip", ("GrowthRate", new[] { "A" }));
        haploid = haploid with
        {
            Material = haploid.Material with
            {
                Ploidy = 1,
                Chromosomes = new ReadOnlyDictionary<int, int>(new Dictionary<int, int>()),
                Genes = new ReadOnlyDictionary<string, IReadOnlyList<string>>(new Dictionary<string, IReadOnlyList<string>>
                {
                    ["GrowthRate"] = new[] { "A" }
                }),
                CopyIndices = new ReadOnlyDictionary<string, IReadOnlyList<int>>(new Dictionary<string, IReadOnlyList<int>>
                {
                    ["GrowthRate"] = new[] { 0 }
                })
            }
        };
        var haploidView = Build(env, haploid, EngineeringStructureViewMode.Loci);
        var haploidGrowth = haploidView.Loci.Single(row => row.LocusId == "GrowthRate");
        Assert.False(haploidGrowth.IsHomozygous);
        Assert.False(haploidGrowth.IsHeterozygous);
        Assert.DoesNotContain("Homozygous", haploidGrowth.StateLabel, StringComparison.Ordinal);
        Assert.DoesNotContain("Heterozygous", haploidGrowth.StateLabel, StringComparison.Ordinal);

        // Dynamic ploidy from official triploid grape and tetraploid strawberry.
        foreach (var (slug, expectedPloidy) in new[] { ("grape", 3), ("strawberry", 4) })
        {
            var speciesRecord = env.Core.InitialMaterials.Create(BaseOfficialContent.SpeciesIdFor(slug));
            var species = env.Catalog.Species.Single(item => item.Id == BaseOfficialContent.SpeciesIdFor(slug));
            var speciesSchema = env.Catalog.Schemas.Single(item => item.Identity == species.Schema);
            var chromosomes = Build(env, speciesRecord, EngineeringStructureViewMode.Chromosomes,
                difficulty: ResearchDifficulty.Casual);
            Assert.Equal(speciesSchema.Chromosomes.Count * expectedPloidy, chromosomes.Chromosomes.Count);
            Assert.All(chromosomes.Chromosomes, row =>
            {
                Assert.Equal(expectedPloidy, row.HomologCount);
                Assert.Contains(string.Format("/{0}", expectedPloidy), row.HomologLabel, StringComparison.Ordinal);
            });
            Assert.Contains(chromosomes.Chromosomes, row => row.HomologIndex == expectedPloidy - 1);
        }

        // Special structure: chromosome 1 has one copy while ploidy is two.
        var special = record with
        {
            Material = record.Material with
            {
                Chromosomes = new ReadOnlyDictionary<int, int>(new Dictionary<int, int> { [1] = 1 })
            }
        };
        var specialView = Build(env, special, EngineeringStructureViewMode.Chromosomes,
            difficulty: ResearchDifficulty.Casual);
        var chr1 = specialView.Chromosomes.Where(row => row.ChromosomeNumber == 1).ToArray();
        var chr1Row = Assert.Single(chr1);
        Assert.True(chr1Row.HasSpecialLabel);
        Assert.True(chr1Row.HasNote);
        Assert.Contains("ploidy 2", chr1Row.Note, StringComparison.Ordinal);

        // Empty structure / blank label.
        var emptyRecord = record with
        {
            Material = record.Material with
            {
                Ploidy = 0,
                Chromosomes = new ReadOnlyDictionary<int, int>(new Dictionary<int, int>()),
                Genes = new ReadOnlyDictionary<string, IReadOnlyList<string>>(new Dictionary<string, IReadOnlyList<string>>()),
                CopyIndices = new ReadOnlyDictionary<string, IReadOnlyList<int>>(new Dictionary<string, IReadOnlyList<int>>())
            }
        };
        var emptyView = Build(env, emptyRecord);
        Assert.Contains("empty genetic structure", emptyView.Notice, StringComparison.OrdinalIgnoreCase);
        var nullView = Build(env, null, emptyLabel: "No genetic structure (blank carrier).");
        Assert.False(nullView.HasMaterial);
        Assert.Equal("No genetic structure (blank carrier).", nullView.Notice);

        // Traits: numeric values are not forced to percentages; multipliers use ×; discrete uses localized names.
        var traitView = Build(env, record, EngineeringStructureViewMode.Traits);
        Assert.NotEmpty(traitView.Traits);
        Assert.All(traitView.Traits, row => Assert.False(string.IsNullOrWhiteSpace(row.ValueLabel)));
        Assert.DoesNotContain(traitView.Traits, row => row.TypeLabel == "Numeric" && row.ValueLabel.Contains('%'));
        var growthTrait = traitView.Traits.FirstOrDefault(row => row.EffectId == "StardewGenetics.Host.effect.growth_speed");
        if (growthTrait != null)
        {
            Assert.Equal("Numeric", growthTrait.TypeLabel);
            Assert.Contains("×", growthTrait.ValueLabel, StringComparison.Ordinal);
            Assert.DoesNotContain("%", growthTrait.ValueLabel, StringComparison.Ordinal);
            Assert.Contains("Growth Speed", growthTrait.RelatedLociLabel, StringComparison.Ordinal);
        }
        var stabilityTrait = traitView.Traits.FirstOrDefault(row =>
            row.EffectId == "StardewGenetics.Base.effect.genetic_stability");
        Assert.NotNull(stabilityTrait);
        Assert.Equal("Numeric", stabilityTrait!.TypeLabel);
        Assert.DoesNotContain("%", stabilityTrait.ValueLabel, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(stabilityTrait.Description));

        var tulip = env.Core.InitialMaterials.Create(BaseOfficialContent.SpeciesIdFor("tulip"));
        var tulipTraits = Build(env, tulip, EngineeringStructureViewMode.Traits);
        var flower = tulipTraits.Traits.FirstOrDefault(row =>
            row.EffectId == "StardewGenetics.Host.effect.flower_color");
        Assert.NotNull(flower);
        Assert.Equal("Discrete", flower!.TypeLabel);
        Assert.DoesNotContain("%", flower.ValueLabel, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(flower.ValueLabel));

        // Polygenic trait label when catalog binds an effect to multiple loci.
        var schema = env.Catalog.Schemas.Single(item => item.Identity == record.Material.Identity.Schema);
        var extraRule = new TraitRule("b64.test.polygenic", schema.Identity,
            "StardewGenetics.Base.effect.genetic_stability",
            new[] { new AlleleCondition("GrowthRate", "A", 1) }, 0, NumericValue: 0.1);
        var polyCatalog = env.Catalog with
        {
            Traits = env.Catalog.Traits.Concat(new[] { extraRule }).ToArray()
        };
        var polyView = Build(env, record, EngineeringStructureViewMode.Traits,
            catalog: polyCatalog);
        var polyTrait = polyView.Traits.Single(row =>
            row.EffectId == "StardewGenetics.Base.effect.genetic_stability");
        Assert.True(polyTrait.HasPolygenicLabel);
        Assert.Contains("Polygenic", polyTrait.PolygenicLabel, StringComparison.Ordinal);
        Assert.Contains("2", polyTrait.PolygenicLabel, StringComparison.Ordinal);
        Assert.Contains("Growth Speed", polyTrait.RelatedLociLabel, StringComparison.Ordinal);
        Assert.Contains("Stability", polyTrait.RelatedLociLabel, StringComparison.Ordinal);

        // Third-party/demo content with a custom schema and dynamic ploidy.
        var demo = new B4PredictionEnv(ploidy: 3);
        var demoRecord = demo.Record(("A", new[] { "A", "a", "a" }), ("B", new[] { "B", "B", "B" }));
        var demoLoci = EngineeringStructureBuilder.Build(new EngineeringStructureContext(
            demoRecord, "Demo Seed", "Backpack", "seed", 1, demo.Catalog, demo.Core.Query,
            ResearchDifficulty.Casual, demo.Text, EngineeringStructureViewMode.Loci, null,
            EngineeringLocusFilterMode.All, true, "Select"));
        Assert.Equal("3n", demoLoci.PloidyText);
        Assert.Contains(demoLoci.Loci, row => row.LocusId == "A" && row.IsHeterozygous);
        Assert.Contains(demoLoci.Loci, row => row.LocusId == "B" && row.IsHomozygous);
        var demoChromosomes = EngineeringStructureBuilder.Build(new EngineeringStructureContext(
            demoRecord, "Demo Seed", "Backpack", "seed", 1, demo.Catalog, demo.Core.Query,
            ResearchDifficulty.Casual, demo.Text, EngineeringStructureViewMode.Chromosomes));
        Assert.Equal(3, demoChromosomes.Chromosomes.Count);
        Assert.All(demoChromosomes.Chromosomes, row => Assert.Equal(3, row.HomologCount));
        var demoTrait = EngineeringStructureBuilder.Build(new EngineeringStructureContext(
            demoRecord, "Demo Seed", "Backpack", "seed", 1, demo.Catalog, demo.Core.Query,
            ResearchDifficulty.Casual, demo.Text, EngineeringStructureViewMode.Traits));
        Assert.Equal(2, demoTrait.Traits.Count);
        Assert.All(demoTrait.Traits, row => Assert.Equal("Numeric", row.TypeLabel));
        Assert.All(demoTrait.Traits, row => Assert.DoesNotContain("%", row.ValueLabel, StringComparison.Ordinal));
    }

    [Fact]
    public void StructureAndPickerRespectsVisibilityAcrossAllDifficultiesWithoutLeakingHiddenInfo()
    {
        var env = new B64Env();
        var record = env.Record("parsnip", ("GrowthRate", new[] { "A", "a" }), ("Yield", new[] { "B", "b" }));
        var target = env.AddMaterial("0", "mat-target", record, "parsnip", "seed", "(O)472", 1);
        var restrictedBankCarrier = env.AddGeneBankCarrier("rec-carrier", "carrier-restricted", "parsnip",
            "GrowthRate", "A", 1, payloadKnown: false, restricted: true, includeDefinition: false,
            includeResource: false, includeSpecies: true);

        // Casual: full structure available.
        var casual = Build(env, record, EngineeringStructureViewMode.Loci, ResearchDifficulty.Casual);
        Assert.Contains(casual.Loci, row => row.LocusId == "GrowthRate" && row.StateLabel.Contains("Heterozygous"));
        Assert.Contains(casual.Addresses, row => row.LocusId == "GrowthRate" && row.AlleleLabel == "A");
        var casualChromosomes = Build(env, record, EngineeringStructureViewMode.Chromosomes, ResearchDifficulty.Casual);
        Assert.NotEmpty(casualChromosomes.Chromosomes);
        Assert.All(casualChromosomes.Chromosomes, row => Assert.Contains("Chromosome", row.TitleText));

        // Normal: chromosome structure hidden; loci/alleles visible without chromosome/position/linkage.
        var normalChromosomes = Build(env, record, EngineeringStructureViewMode.Chromosomes, ResearchDifficulty.Normal);
        Assert.Empty(normalChromosomes.Chromosomes);
        Assert.Contains("restricted", normalChromosomes.ChromosomeNotice, StringComparison.OrdinalIgnoreCase);
        var normalLoci = Build(env, record, EngineeringStructureViewMode.Loci, ResearchDifficulty.Normal);
        Assert.NotEmpty(normalLoci.Loci);
        Assert.All(normalLoci.Loci, row =>
        {
            Assert.DoesNotContain("Chr ", row.AddressLabel, StringComparison.Ordinal);
            Assert.DoesNotContain("Chromosome", row.AddressLabel, StringComparison.Ordinal);
        });
        var normalNames = normalLoci.Loci.Select(row => row.Name).ToArray();
        Assert.Equal(normalNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray(), normalNames);
        Assert.Contains(normalLoci.Addresses, row => row.LocusId == "GrowthRate" && row.CopyPosition == 0);
        Assert.True(normalLoci.ShowLocusFilter);

        // Hard: locus/allele details hidden and unsearchable; ploidy and phenotype values remain visible.
        var hardLoci = Build(env, record, EngineeringStructureViewMode.Loci, ResearchDifficulty.Hard, search: "GrowthRate");
        Assert.Empty(hardLoci.Loci);
        Assert.Empty(hardLoci.Addresses);
        Assert.Contains("restricted", hardLoci.LocusNotice, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GrowthRate", hardLoci.LocusNotice, StringComparison.Ordinal);
        Assert.DoesNotContain("GrowthRate", string.Join("\n", hardLoci.Loci.SelectMany(row =>
            new[] { row.Name, row.AddressLabel, row.ReferenceLabel, row.StateLabel, row.AssociatedTraitsLabel })));
        Assert.Equal("2n", hardLoci.PloidyText);
        Assert.True(hardLoci.PloidyVisible);
        var hardChromosomes = Build(env, record, EngineeringStructureViewMode.Chromosomes, ResearchDifficulty.Hard);
        Assert.Empty(hardChromosomes.Chromosomes);
        var hardTraits = Build(env, record, EngineeringStructureViewMode.Traits, ResearchDifficulty.Hard);
        Assert.NotEmpty(hardTraits.Traits);
        Assert.All(hardTraits.Traits, row =>
        {
            Assert.DoesNotContain("GrowthRate", row.RelatedLociLabel, StringComparison.Ordinal);
            Assert.Equal("Restricted by research difficulty", row.RelatedLociLabel);
            Assert.False(row.CanLocateLoci);
        });
        // 用不与其他可见性状说明冲突的位点名验证 Hard 下隐藏位点不可被搜索。
        Assert.Empty(Build(env, record, EngineeringStructureViewMode.Traits, ResearchDifficulty.Hard,
            search: "FlowerColor").Traits);

        // Hardcore: only species identity and observable/qualitative phenotype; no ploidy/alleles/loci/percent/multiplier.
        var hardcoreLoci = Build(env, record, EngineeringStructureViewMode.Loci, ResearchDifficulty.Hardcore,
            search: "GrowthRate");
        Assert.Empty(hardcoreLoci.Loci);
        Assert.Empty(hardcoreLoci.Addresses);
        Assert.False(hardcoreLoci.PloidyVisible);
        Assert.Equal("Restricted by research difficulty", hardcoreLoci.PloidyText);
        Assert.Empty(Build(env, record, EngineeringStructureViewMode.Chromosomes, ResearchDifficulty.Hardcore).Chromosomes);
        var hardcoreTraits = Build(env, record, EngineeringStructureViewMode.Traits, ResearchDifficulty.Hardcore);
        Assert.NotEmpty(hardcoreTraits.Traits);
        string allHardcore = string.Join("\n", hardcoreTraits.Traits.Select(row =>
            string.Join("|", row.Name, row.CategoryLabel, row.Description, row.TypeAndValueLine, row.RelatedLociLabel)));
        Assert.DoesNotContain("%", allHardcore, StringComparison.Ordinal);
        Assert.DoesNotContain("×", allHardcore, StringComparison.Ordinal);
        Assert.DoesNotContain("1.12", allHardcore, StringComparison.Ordinal);
        Assert.DoesNotContain("0.5", allHardcore, StringComparison.Ordinal);
        Assert.DoesNotContain("GrowthRate", allHardcore, StringComparison.Ordinal);
        Assert.All(hardcoreTraits.Traits, row =>
        {
            Assert.DoesNotContain(row.ValueLabel, "0.5", StringComparison.Ordinal);
            Assert.DoesNotContain(row.ValueLabel, "1.12", StringComparison.Ordinal);
            Assert.DoesNotContain("%", row.ValueLabel, StringComparison.Ordinal);
            Assert.DoesNotContain("×", row.ValueLabel, StringComparison.Ordinal);
        });
        Assert.Empty(Build(env, record, EngineeringStructureViewMode.Traits, ResearchDifficulty.Hardcore,
            search: "FlowerColor").Traits);

        // Restricted gene-bank carrier: search/summary never expose hidden locus/allele; default hidden, reason when toggled.
        var context = new EngineeringCarrierMatchContext(BaseOfficialContent.ParsnipSpeciesId,
            record.Material.Identity.Schema, "GrowthRate", 0, "a", 2);
        var hiddenCarrierRows = EngineeringMaterialPickerLogic.BuildRows(new EngineeringMaterialPickerInput(
            env.Entries, EngineeringPickerRole.LegalCarrier, EngineeringSourceFilter.GeneBank, "GrowthRate",
            ShowUnavailable: false, env.Catalog, env.Text, ResearchDifficulty.Hard, context, null));
        Assert.Empty(hiddenCarrierRows);
        var hiddenByAllele = EngineeringMaterialPickerLogic.BuildRows(new EngineeringMaterialPickerInput(
            env.Entries, EngineeringPickerRole.LegalCarrier, EngineeringSourceFilter.GeneBank, "A",
            ShowUnavailable: false, env.Catalog, env.Text, ResearchDifficulty.Hard, context, null));
        Assert.Empty(hiddenByAllele);
        var restrictedRows = EngineeringMaterialPickerLogic.BuildRows(new EngineeringMaterialPickerInput(
            env.Entries, EngineeringPickerRole.LegalCarrier, EngineeringSourceFilter.GeneBank, null,
            ShowUnavailable: true, env.Catalog, env.Text, ResearchDifficulty.Hard, context, null));
        var restrictedRow = Assert.Single(restrictedRows, row => row.EntryKey == restrictedBankCarrier.Key);
        Assert.False(restrictedRow.Available);
        Assert.Contains("restricted", restrictedRow.StatusLabel, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GrowthRate", restrictedRow.SummaryLabel, StringComparison.Ordinal);
        Assert.DoesNotContain("GrowthRate", restrictedRow.StatusLabel, StringComparison.Ordinal);
        var searchText = EngineeringMaterialRules.BuildSearchText(restrictedBankCarrier, env.Catalog, env.Text);
        Assert.DoesNotContain("GrowthRate", searchText, StringComparison.Ordinal);
        Assert.Contains("Parsnip", searchText, StringComparison.Ordinal);

        // VM: Hard blocks precise address selection and preview without calling Host.
        var harness = new B64Harness(env, difficulty: ResearchDifficulty.Hard);
        var vm = harness.Vm;
        vm.SelectEntry(vm.PickerEntries.Single(row => row.EntryKey == target.Key));
        vm.SelectStructureView(vm.StructureViews.Single(view => view.Mode == EngineeringStructureViewMode.Loci));
        Assert.Empty(vm.AddressRows);
        Assert.Empty(vm.LocusRows);
        Assert.Contains("restricted", vm.StructureNotice, StringComparison.OrdinalIgnoreCase);
        vm.Preview();
        Assert.Empty(harness.Operations.PreviewRequests);
        Assert.Contains("restricted", vm.LastErrorLabel, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GrowthRate", string.Join("\n", vm.PickerEntries.Select(row =>
            string.Concat(row.DisplayLine, "|", row.SummaryLabel, "|", row.StatusLabel))));
    }

    [Fact]
    public void StructureLinkageLocatesTraitsLociAndChromosomes()
    {
        var env = new B64Env();
        var record = env.Record("parsnip", ("GrowthRate", new[] { "A", "a" }), ("Yield", new[] { "B", "b" }));
        var donor = env.AddMaterial("0", "mat-donor", record, "parsnip", "harvest", "(O)24", 1);
        var harness = new B64Harness(env, difficulty: ResearchDifficulty.Casual);
        var vm = harness.Vm;
        vm.SelectEntry(vm.PickerEntries.Single(row => row.EntryKey == donor.Key));
        vm.SelectStructureView(vm.StructureViews.Single(view => view.Mode == EngineeringStructureViewMode.Traits));
        var growthTrait = vm.TraitRows.Single(row => row.EffectId == "StardewGenetics.Host.effect.growth_speed");
        Assert.True(growthTrait.CanLocateLoci);
        Assert.Contains("Growth Speed", growthTrait.RelatedLociLabel, StringComparison.Ordinal);
        vm.LocateTraitLoci(growthTrait);
        Assert.True(vm.ShowLocusView);
        var growthLocus = vm.LocusRows.Single(row => row.LocusId == "GrowthRate");
        Assert.True(growthLocus.Highlighted);
        Assert.StartsWith("▶", growthLocus.TitleText, StringComparison.Ordinal);
        Assert.Contains("Growth Speed", growthLocus.AssociatedTraitsLabel, StringComparison.Ordinal);
        Assert.True(growthLocus.CanLocateChordosomeOrTrait());
        vm.LocateLocusChromosome(growthLocus);
        Assert.True(vm.ShowChromosomeView);
        Assert.Contains(vm.Chromosomes, row => row.ChromosomeNumber == 1 && row.Highlighted);
        vm.LocateLocusTraits(growthLocus);
        Assert.True(vm.ShowTraitView);
        Assert.Contains(vm.TraitRows, row => row.EffectId == "StardewGenetics.Host.effect.growth_speed" && row.Highlighted);
        Assert.Contains("located", vm.StatusLabel, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CarrierRulesMatchUniqueAllelesCrossSpeciesAndRejectNoChangeOrQuantity()
    {
        var env = new B64Env();
        var record = env.Record("parsnip", ("GrowthRate", new[] { "a", "a" }));
        var target = env.AddMaterial("0", "mat-target", record, "parsnip", "seed", "(O)472", 1);
        var carrierA = env.AddGeneBankCarrier("rec-a", "carrier-a", "parsnip", "GrowthRate", "A", 1);
        var carrierB = env.AddGeneBankCarrier("rec-b", "carrier-b", "parsnip", "GrowthRate", "A", 1);
        var noChange = env.AddGeneBankCarrier("rec-c", "carrier-c", "parsnip", "GrowthRate", "a", 1);
        var wrongLocus = env.AddGeneBankCarrier("rec-d", "carrier-d", "parsnip", "Yield", "B", 1);
        var backpack = env.AddBackpackCarrier("1", "carrier-bp", 1);
        var context = new EngineeringCarrierMatchContext(BaseOfficialContent.ParsnipSpeciesId,
            record.Material.Identity.Schema, "GrowthRate", 0, "a", 2);

        Assert.True(EngineeringMaterialRules.Evaluate(carrierA, EngineeringPickerRole.LegalCarrier, env.Catalog, env.Text, context).Available);
        Assert.Equal("A", EngineeringMaterialRules.Evaluate(carrierA, EngineeringPickerRole.LegalCarrier, env.Catalog, env.Text, context).MappedAfterAllele);
        var noChangeResult = EngineeringMaterialRules.Evaluate(noChange, EngineeringPickerRole.LegalCarrier, env.Catalog, env.Text, context);
        Assert.False(noChangeResult.Available);
        Assert.Contains("No change", noChangeResult.Reason, StringComparison.Ordinal);
        var wrongResult = EngineeringMaterialRules.Evaluate(wrongLocus, EngineeringPickerRole.LegalCarrier, env.Catalog, env.Text, context);
        Assert.False(wrongResult.Available);
        Assert.Contains("different locus", wrongResult.Reason, StringComparison.OrdinalIgnoreCase);
        var backpackResult = EngineeringMaterialRules.Evaluate(backpack, EngineeringPickerRole.LegalCarrier, env.Catalog, env.Text, context);
        Assert.True(backpackResult.Available);
        Assert.True(backpackResult.Unverified);
        Assert.Contains("Host preview", backpackResult.Reason, StringComparison.Ordinal);

        // Cross-species: explicit compatibility rule and allele mapping; no rule rejects.
        var crossContext = new EngineeringCarrierMatchContext(BaseOfficialContent.PotatoSpeciesId,
            record.Material.Identity.Schema, "Yield", 0, "b", 2);
        var forbidden = EngineeringMaterialRules.Evaluate(carrierA, EngineeringPickerRole.LegalCarrier, env.Catalog, env.Text, crossContext);
        Assert.False(forbidden.Available);
        Assert.Contains("cross-species", forbidden.Reason, StringComparison.OrdinalIgnoreCase);
        var rule = new StardewGenetics.Core.Inheritance.CrossSpeciesInheritanceRule("b64.cross", BaseOfficialContent.ParsnipSpeciesId,
            "GrowthRate", BaseOfficialContent.PotatoSpeciesId, "Yield",
            new Dictionary<string, string> { ["A"] = "B" });
        var crossCatalog = env.Catalog with
        {
            InheritanceCompatibility = new[] { rule }
        };
        var mapped = EngineeringMaterialRules.Evaluate(carrierA, EngineeringPickerRole.LegalCarrier, crossCatalog, env.Text, crossContext);
        Assert.True(mapped.Available, mapped.Reason);
        Assert.Equal("B", mapped.MappedAfterAllele);
        var mappedNoChange = EngineeringMaterialRules.Evaluate(carrierA, EngineeringPickerRole.LegalCarrier, crossCatalog,
            env.Text, crossContext with { BeforeAllele = "B" });
        Assert.False(mappedNoChange.Available);
        Assert.Contains("No change", mappedNoChange.Reason, StringComparison.Ordinal);
        var noMappingPiece = env.AddGeneBankCarrier("rec-e", "carrier-e", "parsnip", "GrowthRate", "a", 1);
        var unmapped = EngineeringMaterialRules.Evaluate(noMappingPiece, EngineeringPickerRole.LegalCarrier,
            crossCatalog, env.Text, crossContext);
        Assert.False(unmapped.Available);
        Assert.Contains("mapping", unmapped.Reason, StringComparison.OrdinalIgnoreCase);

        // Auto-matching through VM: two verified candidates means manual selection; quantity is not double-spent.
        var harness = new B64Harness(env);
        var vm = harness.Vm;
        vm.SelectTab(vm.Tabs.Single(tabOption => tabOption.Tab == EngineeringWorkbenchTab.Editing));
        vm.SelectEntry(vm.PickerEntries.Single(row => row.EntryKey == target.Key));
        var address = vm.AddressRows.First(row => row.LocusId == "GrowthRate" && row.CopyPosition == 0);
        vm.SelectLocusAddress(address);
        var draft = Assert.Single(vm.Modifications);
        Assert.False(draft.IsValid);
        Assert.False(draft.HasCarrier);
        Assert.Equal("Effective planned modifications: 0", vm.PlannedModificationCountText);
        Assert.True(vm.HasInvalidModificationCount);
        // Two unique verified carriers share the same allele; manual choice required.
        vm.SelectPickerRole(vm.PickerRoles.Single(option => option.Role == EngineeringPickerRole.LegalCarrier));
        Assert.Contains(vm.PickerEntries, row => row.EntryKey == carrierA.Key && row.Available);
        Assert.Contains(vm.PickerEntries, row => row.EntryKey == carrierB.Key && row.Available);
        Assert.Contains(vm.PickerEntries, row => row.EntryKey == backpack.Key && row.Unverified);
        Assert.DoesNotContain(vm.PickerEntries, row => row.EntryKey == noChange.Key);
        vm.ToggleShowUnavailable();
        Assert.Contains(vm.PickerEntries, row => row.EntryKey == noChange.Key && !row.Available &&
            row.StatusLabel.Contains("No change", StringComparison.Ordinal));
        vm.SelectEntry(vm.PickerEntries.Single(row => row.EntryKey == carrierA.Key));
        draft = Assert.Single(vm.Modifications);
        Assert.True(draft.IsValid);
        Assert.Equal("A", draft.AfterLabel);
        Assert.Equal("Effective planned modifications: 1", vm.PlannedModificationCountText);
        // Remove the second equivalent carrier so the only remaining carrier has quantity 1 for two copies.
        env.Entries.Remove(carrierB);
        harness.SetSource(skillLevel: 10, coreRevision: 6);
        // Add a second copy needing the same carrier; carrierA quantity is 1 so it cannot be auto-matched or manually double-spent.
        var address1 = vm.AddressRows.First(row => row.LocusId == "GrowthRate" && row.CopyPosition == 1);
        vm.SelectLocusAddress(address1);
        Assert.Equal(2, vm.Modifications.Count);
        var second = vm.Modifications.Single(item => item.CopyPosition == 1);
        Assert.False(second.IsValid);
        Assert.Equal("Effective planned modifications: 1", vm.PlannedModificationCountText);
        vm.SelectModification(second);
        vm.SelectPickerRole(vm.PickerRoles.Single(option => option.Role == EngineeringPickerRole.LegalCarrier));
        vm.SelectEntry(vm.PickerEntries.Single(row => row.EntryKey == carrierA.Key));
        Assert.Contains("quantity insufficient", vm.LastErrorLabel, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Effective planned modifications: 1", vm.PlannedModificationCountText);
        var secondAfter = vm.Modifications.Single(item => item.CopyPosition == 1);
        Assert.False(secondAfter.IsValid);
        // Invalid drafts are excluded from the Host preview request.
        harness.Operations.PreviewHandler = request => B64FakeOperations.EditPreview(request,
            new[] { new HostEngineeringChangePreview("GrowthRate", 0, "a", "A") }, planToken: "qty-token");
        vm.Preview();
        var request = Assert.Single(harness.Operations.PreviewRequests);
        var replacement = Assert.Single(request.Replacements!);
        Assert.Equal(0, replacement.CopyPosition);
        Assert.Equal(carrierA.Slot, replacement.Carrier);
        Assert.Contains("Effective planned modifications: 1", vm.PlannedModificationCountText);
    }
}

internal static class B64TestExtensions
{
    internal static bool CanLocateChordosomeOrTrait(this EngineeringLocusRow row) =>
        row.CanLocateChromosome && row.CanLocateTraits;
}
