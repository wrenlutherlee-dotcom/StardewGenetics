# Stardew Genetics — Crop Genetics Reference / 作物遗传参考资料

**Version 1.0.0-alpha.5 · Alpha.5-F · Public API 0.3.0-alpha**

> Generated reference. Do not edit by hand; regenerate with `dotnet run --project tools/CropDocs -c Release --`.
> 自动生成参考资料，请勿手工修改；使用上方命令重新生成，使用 `--check` 进行逐字节一致性检查。
>
> Formal genetic asset: `StardewGenetics.Base/assets/genetics.json` (content version `1.3.0`, SHA-256 `97357DFE0DA8DB0474CD8408F4DF752EEB3E961BBD8B31E5BD6587B38F2FC27A`).
> 正式遗传资产：`StardewGenetics.Base/assets/genetics.json`（内容版本 `1.3.0`，SHA-256 `97357DFE0DA8DB0474CD8408F4DF752EEB3E961BBD8B31E5BD6587B38F2FC27A`）。
> Official crop policy: `StardewGenetics.Base/Gameplay/CropResistanceRules.cs`; vanilla crop snapshot: `tools/CropDocs/data/vanilla_crops.json` (Stardew Valley `1.6.15.24356`).
> 官方作物策略：`StardewGenetics.Base/Gameplay/CropResistanceRules.cs`；原版作物快照：`tools/CropDocs/data/vanilla_crops.json`（星露谷 `1.6.15.24356`）。
>
> English content appears first; 简体中文 follows. Both language sections are generated from the same model.
> 英文内容在前，简体中文在后；两种语言由同一数据模型生成，结构对应一致。
> This is an automated-reference candidate, not in-game acceptance. See `Docs/TESTING.md` for outstanding real-game checks.
> 本文件为自动化参考候选，不代表实机验收通过；待验证的实机项目见 `Docs/TESTING.md`。

## English



### 1. Scope, sources and data distinctions


This reference covers the **46 official cultivated crops** only. It is built from the formal genetic content asset, the Core definition/schema/template/founder data and phenotype calculation, the official crop-environment policy source, the official founder-source asset, Base English/Chinese localization, and a compact snapshot decoded from the installed Stardew Valley 1.6.15 crop data. It is deterministic: identical inputs produce identical bytes.


The other **14** official species are reserved wild templates, not additional supported crop profiles. Ordinary wild forage, seasonal wild seeds (495–498) and mixed seeds (770) remain vanilla; previously bound wild materials are retained. Eligible unconfigured third-party ordinary crops receive an independent species from the configurable default crop template at startup, unless an explicit mapping takes priority; they are not listed here, and special or ambiguous crops may still need a dedicated content pack. Giant crops from managed plants remain blocked. Do not mix with the frozen 0.8.x implementation.


The generated tables state what the current rules can reach; they do not change balance, add gameplay, grant content, or promise a successful random roll. The game UI remains authoritative for fees, visibility and current material state. Automated evidence is a candidate only; real-game acceptance is tracked separately.


#### Three different genetic data layers

| Type | Meaning | What it is used for |
| --- | --- | --- |
| Species template | The species' fixed default genetic structure (`InitialGenes`): which loci are configured and the default allele copies. | Building default material; it is not one fixed genotype for every seed. |
| Founder population | The actual probability distribution used when initial material is drawn: the default `InitialPopulation` and named `FounderPopulations`. | Explains how often carriers/alleles appear in new materials. Named pools may add alleles not present in the default pool. |
| Individual genotype | The alleles, chromosome copies, sparse phases and missing copies actually carried by one material. | Determines that material's phenotype, engineering legality and offspring; it can differ from both template and founder distribution. |


A locus listed in a Schema is not proof that the template carries it. A favorable template allele is not proof that a particular seed carries it. A positive founder probability is not proof that a particular material carries it. The reachability tables therefore keep Schema registration, template presence, founder presence and an actual individual's genotype separate.


### 2. Global genetic rules


#### Chromosomes and ploidy


A Schema defines chromosome numbers and lengths. A normal individual records one copy count per chromosome and a ploidy. All 44 standard-Schema official crops are diploids in their templates; Strawberry is a tetraploid over 4 chromosomes; Grape is a triploid over 3 chromosomes. The exact chromosome count/lengths and per-species legal range are in each crop profile.


**Use the configured development rule, not an assumed generic window.** Core's general ploidy discussion describes a `max(2, p−1)..p+1` outer window, but the formal species `DevelopmentRule` is authoritative and currently narrower: every standard-Schema crop has viable/fertile ploidy **2 only**, Strawberry has **3–5**, and Grape has **2–4**. A child outside its species' configured viable/fertile range is not a normal seed/plant. A Schema-registered locus does not change that range.


Official `RequiredLoci` lists are empty; missing/extra chromosome allowances are zero and the random development-failure chance is zero. Chromosomes still participate in copy-count checks, independent of whether they carry visible genes.


#### Loci, alleles and genotypes


A locus is identified by its ID and fixed chromosome coordinate. Its alleles are explicit, with a dominance value; the same coordinate on homologous copies holds alleles of that locus. A genotype is the allele multiset at a locus; `Aa` and `aA` are equivalent at that locus. Across loci on the same chromosome, the order and real copy positions form phase; manipulating a permutation of alleles can change linkage/recombination outcomes. Missing copies or a missing locus are legal material states for engineering, but are not the same as a homozygous favorable locus.


A material may be sparse (only some loci present), unbalanced (locus copy counts differ) while in engineering, or carry zero-copy chromosomes. A final normal child must pass the species development rule and complete-structure check for the loci it actually carries. Missing copies are never auto-filled.


#### Dominance, recessiveness and dosage


Expression rules are read from the formal asset and evaluated by Core. A trait rule matches allele-copy conditions and has a priority; the highest-priority matching rule for an effect wins. A dosage rule maps allele values to chromosome copies, applies its baseline/clamp/priority, and is combined with other rules for that effect. A rule can be absent (no effect), present with zero, or blocked; only finite, non-blocked numeric values are used by the runtime policies. Interaction rules can add, multiply or block effects using allele conditions and same-chromosome phase, and are evaluated from the original genotype snapshot.


The genetic data often uses dominance for standard diploid traits and chromosome-copy dosage for polyploids. The per-crop "Core phenotype by favorable-copy count" table is computed through Core using a representative genotype with 0..N favorable copies and the other copies carrying another allele; it includes the configured interactions. These values are phenotype ceilings, not guarantees that every allele combination is reachable.


#### Template, founder pool and individual


For a species, the template is the fixed default structure. The default founder pool is a weighted draw from `InitialPopulation`; named founder pools can be either weighted genotype lists or per-copy allele distributions. Each chromosome copy is drawn independently for an allele-distribution pool, so a copy-count distribution is binomial for that locus; weighted-genotype pools retain their joint genotype entries. An individual material stores the resulting concrete genotype, not the distribution. The crop profiles show allele marginals for every founder pool and target-locus favorable-copy distributions; they intentionally do not enumerate every whole-genome combination.


#### Selfing, crossing and mutation


Traditional breeding uses same-species selfing or crossing (including natural pollination and the breeding workbench). It can reshuffle and fix alleles already present in the parents, but it cannot create a locus that no parent carries. Normal cross-species combining is not enabled; authorized engineering donors are a separate engineering path, not ordinary breeding.


Natural mutation happens at the configured maturity trigger and only changes existing allele copies according to direction rules; it never creates a new locus or changes ploidy/chromosome count. The Stability gate must be passed first. Among the six reference traits, the current official asset has favorable natural mutation directions for Cold/Heat/Drought and RegrowthRate where those loci exist, and no natural mutation direction for ContinuousHarvest or BirdResistance. Lv5/Lv8 engineering is not a natural mutation and does not inherit donor authorization to offspring.


#### Lv5 complete gamete engineering


At Genetics Lv5 the complete-gamete workbench allows extracting a complete gamete from mature seed/harvest material (consuming the source), viewing/selecting/saving complete gametes, extracting or deleting chromosome copies, authorizing a donor gamete, inserting a donor chromosome into the target gamete, and fusing two chosen complete gametes into a seed that passes real structure/viability checks. It does not edit seeds, plants or harvests directly and does not provide single-locus selection or targeted allele replacement. Lv5 must not be represented by the old single-allele carrier.


For Lv5, a donor must carry the explicit `core.ignore_species_restriction` permission and the operation keeps the target's species identity. To introduce a locus that is absent from the target, Lv5 imports the whole donor chromosome (normally after deleting the target copy of that chromosome), so it preserves chromosome copy counts but can replace/drop other loci on that same chromosome copy. Both fusion gametes must carry the locus set expected by complete fusion; default strict fusion rejects a locus present on only one side (`IncompatibleCopies`). An authorized donor does not permit arbitrary cross-Schema fusion.


#### Lv8 single-gene gamete engineering


At Genetics Lv8, on gametes only, the workbench adds single-gene extraction (retaining only that gene fragment), single-gene deletion, insertion of a gene copy into an absent registered locus or an empty copy position, and precise allele replacement by real copy position. To introduce an absent target locus, both fusion gametes must receive the locus; one-sided insertion is rejected by strict complete fusion. A locus not registered in the target's Schema cannot be introduced. The final normal child must still pass structure and viability checks.


#### Structure, survival and fusion limits

- Complete fusion enforces the same locus set/copy checks on both sides and requires the child to satisfy the target species' development rule. A sparse or unbalanced intermediate can be saved/edited, but it is not a normal viable offspring until complete and viable.
- For the six reference loci, the profile's "Core phenotype by favorable-copy count" table shows the quantitative ceiling and the matrix shows the copies needed for each threshold. Those ceilings are conditional on having the required alleles and a legal complete structure; they do not imply acquisition.
- Official crop profile survival ranges are fixed; engineering crossing a non-viable outcome is rejected by the normal viability assessment. No official crop has a required survival locus; a missing optional locus by itself is a structure/history question, not automatically a required-locus failure.

#### Research difficulty and information visibility

| Difficulty | Visible information |
| --- | --- |
| Casual | Full information, including chromosome structure, trait conditions, genotype, exact predictions and evaluations. |
| Normal | Genotype, alleles, reference information, dominance, ploidy, lineage, exact phenotype and predictions; chromosome structure and trait conditions are hidden. |
| Hard | Identity, phenotype (including values), ploidy, lineage and evaluations; genotype and exact predictions are hidden. |
| Hardcore | Identity and qualitative observable phenotype only. |


Difficulty changes what the player sees; it never changes the underlying genes, probabilities, thresholds or outcomes. This reference is written for a reader with full rules knowledge and does not override the in-game visibility level. Read-only observation and UI queries do not create knowledge, write materials or grant engineering permission.


#### Legacy carriers, saves and codex data


Old single-allele carriers remain readable as history; they are never converted into, or treated as, complete gametes, and the old blank-carrier recipe is no longer granted to new players. Already-learned recipes, old items, records and receipts remain intact. Alpha.5 uses explicit one-shot definition migration at load; a locus deliberately removed under the current definition is not restored. Legacy codex entries that cannot be immediately reconstructed are preserved with their knowledge/detection levels rather than guessed or deleted, and a later exact observation may resolve them. Unknown or inconsistent old data fails closed. This document does not change those compatibility rules.


### 3. Resistance and functional trait reference


All numeric values in this section are generated from Core phenotype evaluation and the official crop environment policy source. The six reference traits below are the same ones used by the reachability matrices and crop profiles. Their per-crop dose tables include engineering-only loci; they do not imply such a locus is present or obtainable.


#### ColdTolerance and HeatTolerance


Cold Tolerance and Heat Resistance extend real crop growth/survival and planting beyond native seasons. Their thresholds are raw, unrounded values and comparisons include equality. Native seasons, greenhouses, Ginger Island, vanilla indoor pots and other season-ignoring environments keep vanilla behavior; resistance never bypasses land, location, occupancy, special-crop or third-party restrictions. A crop with multiple native seasons is checked from every native season and any legal path may satisfy the target season.


##### Complete four-season path matrix

| Native season \ Target season | Spring | Summer | Fall | Winter |
| --- | --- | --- | --- | --- |
| Spring | Native (always allowed) | Heat: grow/survive ≥50%, planting ≥75% | Cold or Heat: grow/survive ≥50%, planting ≥75% | Cold: grow/survive ≥50%, planting ≥75% |
| Summer | Cold: grow/survive ≥50%, planting ≥75% | Native (always allowed) | Cold: grow/survive ≥50%, planting ≥75% | Cold: grow/survive ≥75%, planting ≥100% |
| Fall | Cold or Heat: grow/survive ≥50%, planting ≥75% | Heat: grow/survive ≥50%, planting ≥75% | Native (always allowed) | Cold: grow/survive ≥50%, planting ≥75% |
| Winter | Heat: grow/survive ≥50%, planting ≥75% | Heat: grow/survive ≥75%, planting ≥100% | Heat: grow/survive ≥50%, planting ≥75% | Native (always allowed) |


Normal cross-season extension (between Spring/Fall and Summer, Spring/Fall and Winter, or Summer and Spring/Fall) requires **≥50% growth/survival** and **≥75% planting**. The Summer↔Winter extreme requires **≥75% growth/survival** and **100% planting**. Spring→Fall and Fall→Spring use the higher of Cold Tolerance and Heat Resistance (the cell says "Cold or Heat"); both derive from distinct loci, so the higher expressed value applies. The rows above show single-season origins; multi-native crops take the union of legal paths, so a threshold from any native season is enough.


Thresholds are inclusive and use raw values: 49.9999% does not pass a 50% growth threshold, while 50% does. A value that passes growth/survival does not automatically pass planting; in particular, a standard diploid's one-copy 60% may allow off-season growth/survival but cannot satisfy an off-season planting threshold of 75%. Use the per-crop matrices for exact copy requirements.


##### Core phenotype by Schema and favorable-copy count

| Trait | Schema / ploidy | 0 copies | 1 copy | 2 copies | 3 copies | 4 copies |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | grape (ploidy 3) | 0% | 40% | 80% | 100% | — |
| ColdTolerance (Cold Tolerance) | standard (ploidy 2) | 0% | 60% | 100% | — | — |
| ColdTolerance (Cold Tolerance) | strawberry (ploidy 4) | not registered | — | — | — | — |
| HeatTolerance (Heat Tolerance) | grape (ploidy 3) | not registered | — | — | — | — |
| HeatTolerance (Heat Tolerance) | standard (ploidy 2) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | strawberry (ploidy 4) | not registered | — | — | — | — |


Locus registration differs by Schema: standard has Cold and Heat; strawberry registers neither; grape registers Cold but not Heat. The `ColdTolerance`/`HeatTolerance` labels refer to the user-facing trait names; the formal locus IDs are `Cold` and `Heat`.


#### DroughtTolerance


Drought Tolerance is deterministic protection against consecutive dry days, not a daily probability. The official policy reads the current expressed Drought value; a value below the first threshold gives vanilla no-growth behavior on a dry day. Real water from rain, sprinklers or manual watering resets the consecutive-dry count. Protection changes only the water argument used by daily growth; it never writes wetness, weather or sprinkler state and never calls growth, harvest or maturation itself.

| Expressed value | Protection |
| --- | --- |
| < 60% | 0 (vanilla dry-day behavior) |
| 60% to < 100% | 1 consecutive dry day(s) still grow |
| ≥ 100% | 2 consecutive dry day(s) still grow |


Protection applies only after the required number of consecutive dry days is reached; beyond the protected count, vanilla no-growth resumes. `ConsecutiveDryDays` state is Host-private `Crop.modData` (not a Core save field) and is not a licence to alter soil or weather. The per-crop dose tables and matrices show the copy counts that produce 60% or 100% for the relevant Schema.


##### Core phenotype by Schema and favorable-copy count

| Trait | Schema / ploidy | 0 copies | 1 copy | 2 copies | 3 copies | 4 copies |
| --- | --- | --- | --- | --- | --- | --- |
| DroughtTolerance (Drought Tolerance) | grape (ploidy 3) | not registered | — | — | — | — |
| DroughtTolerance (Drought Tolerance) | standard (ploidy 2) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | strawberry (ploidy 4) | not registered | — | — | — | — |


#### ContinuousHarvest


Continuous Harvest is an all-copy recessive condition. Every expected copy of the locus on the real chromosome structure must carry the favorable `Ch` allele; any unfavorable `ch`, a missing copy, or a suppressed/dosage-incomplete value prevents expression. A material carrying some `Ch` without full expression is displayed as carried-but-not-expressed and follows single-harvest behavior. A missing favorable homozygote must never be counted as homozygous because the Schema/template knows the locus. All 16 official natively repeat-harvesting crops start with every copy of this locus fixed to `Ch`; natively single-harvest crops do not carry it in their official templates.


Only full expression keeps the plant after harvest. A natively repeat-harvesting crop uses its vanilla regrow days and base period; a natively single-harvest crop uses reliable vanilla mature days instead. With `M` = sum of vanilla `DaysInPhase` (no genetic growth speed and no fertilizer re-application), `lower = max(2, ceil(0.75 × M))`: if a valid RegrowthRate speed exists, `period = max(lower, ceil(M / speed))`; with no valid speed, the candidate remains `M`, so the result is `M`. This differs from the lower bound being a default. Missing, negative, all-zero, over-summing phase data or an overflowing result falls back to single-harvest behavior. Without expression, even a natively repeat-harvesting crop is removed after harvest.


The new period is initialized once after a successful harvest through the existing harvest transaction; it is not a change to first growth, a new growth stage, or a daily tick. The official definitions include no natural mutation direction for this locus; it enters a lineage through initial template/founder material or through engineering where the Schema and a donor permit it.


##### Core phenotype by Schema and favorable-copy count

| Trait | Schema / ploidy | 0 copies | 1 copy | 2 copies | 3 copies | 4 copies |
| --- | --- | --- | --- | --- | --- | --- |
| ContinuousHarvest (Continuous Harvest) | grape (ploidy 3) | 0 | 0 | 0 | 1 | — |
| ContinuousHarvest (Continuous Harvest) | standard (ploidy 2) | 0 | 0 | 1 | — | — |
| ContinuousHarvest (Continuous Harvest) | strawberry (ploidy 4) | 0 | 0 | 0 | 0 | 1 |


#### BirdResistance


Bird Resistance uses favorable `Br` copies: 0 copies = 0% protection, exactly 1 copy = 60%, and 2 or more copies = 100%. The check occurs only after a vanilla crow has already selected a managed crop and would destroy it after the scarecrow protection check. Resistance never creates additional crows, re-rolls targets, adds attacks, or changes scarecrows, unmanaged crops or crop removal outside that final branch. A successful check cancels only that selected destruction; a failed/unknown check uses the existing normal managed-crop removal and lifecycle path.


Partial resistance uses an independent deterministic roll bound to save/material/tile/date and does not disturb `Game1.random`; 0% gives no protection and 100% is immune. The official definitions include no natural mutation direction for this locus; initial template/founder material and authorized engineering are the acquisition routes. The per-crop tables show the exact copy counts and whether the locus is present in the template, founder pools or only reachable by engineering.


##### Core phenotype by Schema and favorable-copy count

| Trait | Schema / ploidy | 0 copies | 1 copy | 2 copies | 3 copies | 4 copies |
| --- | --- | --- | --- | --- | --- | --- |
| BirdResistance (Bird Resistance) | grape (ploidy 3) | 0% | 60% | 100% | 100% | — |
| BirdResistance (Bird Resistance) | standard (ploidy 2) | 0% | 60% | 100% | — | — |
| BirdResistance (Bird Resistance) | strawberry (ploidy 4) | 0% | 60% | 100% | 100% | 100% |


#### RegrowthRate


RegrowthRate shortens the period after harvest, not first growth. For a natively repeat-harvesting crop, each successful harvest computes `max(1, round(vanillaRegrowDays / speed, AwayFromZero))` from the current vanilla `RegrowDays`; the result is initialized once, is not cumulative across cycles, and is not recomputed on load/map changes. For a natively single-harvest crop, R alone has no harvest-cycle effect; it becomes relevant only after Continuous Harvest is fully expressed, where it is used as the `speed` in the new-period formula above. A speed at or below zero, a non-finite value, or an overflowing result falls back to vanilla timing.


The official crop timing snapshot records the vanilla `RegrowDays` as `-1` for single-harvest crops (displayed as none/one-time) and the positive vanilla regrowth days otherwise. The table below gives the Core speed multiplier at 0..N favorable copies; the matrix and crop profiles show which crops already repeat natively and which would need both Continuous Harvest and R.


##### Core phenotype by Schema and favorable-copy count

| Trait | Schema / ploidy | 0 copies | 1 copy | 2 copies | 3 copies | 4 copies |
| --- | --- | --- | --- | --- | --- | --- |
| RegrowthRate (Regrowth Speed) | grape (ploidy 3) | ×1 | ×1.12 | ×1.3 | ×1.5 | — |
| RegrowthRate (Regrowth Speed) | standard (ploidy 2) | ×1 | ×1.12 | ×1.45 | — | — |
| RegrowthRate (Regrowth Speed) | strawberry (ploidy 4) | ×1 | ×1.12 | ×1.3 | ×1.5 | ×1.5 |


#### What is integrated in the current build


The table below is a status summary for the current Alpha.5-F code, not a claim of in-game acceptance. "Integrated" means a current game or Core mutation/segregation path consumes the effect under automated tests; real-game behavior is still pending. "Partial" means a limited player-facing feedback/preference path (tasting feedback and/or NPC preference matching), not a direct vanilla stat change. "Not direct" means the value is available to phenotype/use evaluation and configured preference content only, with no direct vanilla health/stamina/price/machine/appearance hook.

| Effect | Status | Scope / boundary |
| --- | --- | --- |
| Growth Speed | Integrated (automated candidate; in-game pending) | First growth only; it does not change regrowth. Original growth speed is read from current crop data, not hardcoded. |
| Regrowth Speed | Integrated (automated candidate; in-game pending) | Native regrowth and expressed Continuous Harvest on previously single-harvest crops; one initialization per harvest. |
| Yield Bonus | Integrated (automated candidate; in-game pending) | Extra primary harvest after vanilla quantity; integer part guaranteed, fractional part rolled once; ordinary side products are not amplified. |
| Market Value | Integrated (automated candidate; in-game pending) | Item sale/shipping price path; seed pricing may separately use the breeding-value seed pricing policy. |
| Flower Color | Integrated (automated candidate; in-game pending) | Bound dyeable flower/crop color and colored harvest output; it does not alter genetics of the colored object. |
| Cold Resistance | Integrated (automated candidate; in-game pending) | Real season growth/survival, planting or deterministic consecutive-dry protection as described above; no soil/weather writes. |
| Heat Resistance | Integrated (automated candidate; in-game pending) | Real season growth/survival, planting or deterministic consecutive-dry protection as described above; no soil/weather writes. |
| Drought Resistance | Integrated (automated candidate; in-game pending) | Real season growth/survival, planting or deterministic consecutive-dry protection as described above; no soil/weather writes. |
| Continuous Harvest | Integrated (automated candidate; in-game pending) | Full-expression trigger for regrowth on every crop; native repeat crops use vanilla regrow days, single-harvest crops use the new-period formula, and any ch suppresses regrowth. |
| Bird Resistance | Integrated (automated candidate; in-game pending) | Final crow destruction branch only; 0/60/100% thresholds; no extra crows, retargeting or attacks. |
| Genetic Stability | Integrated (automated candidate; in-game pending) | Maturity mutation gate from Stability; it does not remove segregation or make an unstable genotype impossible to differ in offspring. |
| Recombination Tendency | Integrated (automated candidate; in-game pending) | Core segregation/recombination-rate logic; a phenotype display value, not a Host price or appearance hook. |
| Sweetness | Partial / indirect only | Tasting feedback/record and configured NPC preference matching; no direct vanilla health/stamina/price/machine effect. |
| Acidity | Partial / indirect only | Tasting feedback/record and configured NPC preference matching; no direct vanilla health/stamina/price/machine effect. |
| Aroma | Partial / indirect only | Tasting feedback/record and configured NPC preference matching; no direct vanilla health/stamina/price/machine effect. |
| Spiciness | Partial / indirect only | Tasting feedback/record and configured NPC preference matching; no direct vanilla health/stamina/price/machine effect. |
| Nutrition | No direct game effect | Phenotype/use evaluation and configured NPC preference content only; eating health/stamina is not multiplied by this mod yet. |
| Healing | No direct game effect | Phenotype/use evaluation and configured NPC preference content only; eating health/stamina is not multiplied by this mod yet. |
| Processing Bonus | No direct game effect | Phenotype/use evaluation and configured NPC preference content only; processing runtime (machine time/yield/price) remains deferred. |
| Fruit Gloss | No direct game effect | Phenotype/use evaluation and configured NPC preference content only; no appearance or price hook. |


### 4. 46-crop reachability analysis


For each crop and each of the six reference traits, the tables answer the ten checks in this order: (1) is the target locus in the species template; (2) does the default founder pool contain the favorable allele; (3) can ordinary self/cross breeding from the default founder material obtain the trait without engineering or mutation; (4) does a current maturity mutation rule allow obtaining the favorable allele; (5) can Lv5 chromosome engineering introduce the target locus; (6) can Lv8 single-gene engineering introduce it; (7) is there a compatible donor; (8) what is the theoretical phenotype ceiling; (9) what conditions are needed for the actual gameplay thresholds; (10) what Schema or structure limitation applies?


**Definitions.** The default founder pool is `InitialPopulation`; named `FounderPopulations` are shown separately in each profile. "Traditional" means template present plus a favorable allele in the default founder pool, with no mutation/engineering step. "Mutation" means a current `stardew.maturity` rule can change an allele already present at that locus into the favorable allele; mutation cannot create a missing locus, and the Stability gate still applies. "Present" in an engineering column means the template already carries the locus, so introduction is not needed. "Yes" means the locus can be introduced by that level; "No (Schema)" means it is not registered in the species Schema; "No (no donor)" means no official same-Schema donor carries a favorable allele. Every engineering donor must hold explicit `core.ignore_species_restriction` authorization, and a normal final child must pass complete-structure and viability checks.


**Do not conflate the three levels.** A theoretical ceiling (for example "all copies Ch" or "2 dry days") is the maximum phenotype if the required alleles and legal structure exist. Schema/structure legality is whether the species' Schema, development rule and a complete gamete/offspring allow that structure. Actual reachability is whether the template/founders, mutation, traditional breeding or Lv5/Lv8 with a real donor can produce it. In particular, a Schema-registered locus is often **not** in the species template and is **not** traditionally reachable; those rows show an engineering-only path or a Schema limit.


#### Summary counts (46 official crops)

| Trait | Template | Default founder | Traditional | Mutation | Lv5 new introduction | Lv8 new introduction | Has donor | Schema missing |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | 6 | 6 | 6 | 6 | 39 | 39 | 45 | 1 |
| HeatTolerance (Heat Tolerance) | 10 | 10 | 10 | 10 | 34 | 34 | 44 | 2 |
| DroughtTolerance (Drought Tolerance) | 6 | 6 | 6 | 6 | 38 | 38 | 44 | 2 |
| ContinuousHarvest (Continuous Harvest) | 16 | 16 | 16 | 0 | 30 | 30 | 46 | 0 |
| BirdResistance (Bird Resistance) | 3 | 3 | 3 | 0 | 43 | 43 | 46 | 0 |
| RegrowthRate (Regrowth Speed) | 16 | 16 | 16 | 16 | 30 | 30 | 46 | 0 |


#### ColdTolerance (Cold Tolerance)


##### Reachability decision matrix

| Crop | Template | Default founder | Traditional | Mutation | Lv5 | Lv8 | Compatible donor | Theoretical ceiling |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Parsnip | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Green Bean | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Cauliflower | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Potato | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Garlic | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Unmilled Rice | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Taro Root | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Kale | Yes | Yes | Yes | Yes | Present | Present | Artichoke (same Schema) | 100% tolerance/resistance |
| Rhubarb | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Strawberry | No | No | No | No (locus absent) | No (Schema) | No (Schema) | None | — (not registered) |
| Melon | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Tomato | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Blueberry | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Hot Pepper | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Wheat | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Radish | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Red Cabbage | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Starfruit | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Pineapple | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Coffee Bean | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Cactus Fruit | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Corn | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Hops | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Grape | Yes | Yes | Yes | Yes | Present | Present | Self (Grape; same species/Schema) | 100% tolerance/resistance |
| Amaranth | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Eggplant | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Artichoke | Yes | Yes | Yes | Yes | Present | Present | Kale (same Schema) | 100% tolerance/resistance |
| Pumpkin | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Bok Choy | Yes | Yes | Yes | Yes | Present | Present | Kale (same Schema) | 100% tolerance/resistance |
| Yam | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Cranberries | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Beet | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Ancient Fruit | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Tulip | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Blue Jazz | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Poppy | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Summer Spangle | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Sunflower | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Fairy Rose | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Sweet Gem Berry | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Fiber | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Qi Fruit | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Carrot | Yes | Yes | Yes | Yes | Present | Present | Kale (same Schema) | 100% tolerance/resistance |
| Summer Squash | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Broccoli | No | No | No | No (locus absent) | Yes | Yes | Kale (same Schema) | 100% tolerance/resistance |
| Powdermelon | Yes | Yes | Yes | Yes | Present | Present | Kale (same Schema) | 100% tolerance/resistance |


##### Gameplay threshold and structural limit

| Crop | Threshold / needed copies | Schema / genetic-structure limit |
| --- | --- | --- |
| Parsnip | After engineering introduction: Fall, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Green Bean | After engineering introduction: Fall, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Cauliflower | After engineering introduction: Fall, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Potato | After engineering introduction: Fall, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Bird Resistance). Final child must be complete and viable (ploidy 2–2). |
| Garlic | After engineering introduction: Fall, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Unmilled Rice | After engineering introduction: Fall, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Taro Root | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Winter: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Kale | Fall, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Rhubarb | After engineering introduction: Fall, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Strawberry | Unavailable: the locus is not registered in this Schema. | Locus `Cold` is not registered in `StardewGenetics.Base.schema.crop.strawberry.v1`. Lv5 and Lv8 cannot introduce it and cross-Schema fusion is not allowed; a separately approved Schema/template change would be required. |
| Melon | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Winter: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Tomato | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Winter: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Blueberry | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Winter: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Hot Pepper | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Winter: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Wheat | After engineering introduction: Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Radish | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Winter: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Red Cabbage | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Winter: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Starfruit | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Winter: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Pineapple | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Winter: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Coffee Bean | After engineering introduction: Fall, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Cactus Fruit | After engineering introduction: No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Corn | After engineering introduction: Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Hops | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Winter: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Grape | Spring, Winter: grow/survive ≥50% (2 copies), plant ≥75% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–4). Missing copies are not auto-filled. |
| Amaranth | After engineering introduction: Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Eggplant | After engineering introduction: Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Artichoke | Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Pumpkin | After engineering introduction: Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Bok Choy | Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Yam | After engineering introduction: Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Cranberries | After engineering introduction: Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Beet | After engineering introduction: Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Ancient Fruit | After engineering introduction: Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Tulip | After engineering introduction: Fall, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Blue Jazz | After engineering introduction: Fall, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Poppy | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Winter: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing). Final child must be complete and viable (ploidy 2–2). |
| Summer Spangle | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Winter: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Sunflower | After engineering introduction: Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Fairy Rose | After engineering introduction: Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing). Final child must be complete and viable (ploidy 2–2). |
| Sweet Gem Berry | After engineering introduction: Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Fiber | After engineering introduction: No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Qi Fruit | After engineering introduction: No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Carrot | Fall, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Summer Squash | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Winter: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Broccoli | After engineering introduction: Spring, Winter: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Powdermelon | No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |


#### HeatTolerance (Heat Tolerance)


##### Reachability decision matrix

| Crop | Template | Default founder | Traditional | Mutation | Lv5 | Lv8 | Compatible donor | Theoretical ceiling |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Parsnip | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Green Bean | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Cauliflower | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Potato | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Garlic | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Unmilled Rice | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Taro Root | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Kale | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Rhubarb | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Strawberry | No | No | No | No (locus absent) | No (Schema) | No (Schema) | None | — (not registered) |
| Melon | Yes | Yes | Yes | Yes | Present | Present | Blueberry (same Schema) | 100% tolerance/resistance |
| Tomato | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Blueberry | Yes | Yes | Yes | Yes | Present | Present | Melon (same Schema) | 100% tolerance/resistance |
| Hot Pepper | Yes | Yes | Yes | Yes | Present | Present | Melon (same Schema) | 100% tolerance/resistance |
| Wheat | Yes | Yes | Yes | Yes | Present | Present | Melon (same Schema) | 100% tolerance/resistance |
| Radish | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Red Cabbage | Yes | Yes | Yes | Yes | Present | Present | Melon (same Schema) | 100% tolerance/resistance |
| Starfruit | Yes | Yes | Yes | Yes | Present | Present | Melon (same Schema) | 100% tolerance/resistance |
| Pineapple | Yes | Yes | Yes | Yes | Present | Present | Melon (same Schema) | 100% tolerance/resistance |
| Coffee Bean | Yes | Yes | Yes | Yes | Present | Present | Melon (same Schema) | 100% tolerance/resistance |
| Cactus Fruit | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Corn | Yes | Yes | Yes | Yes | Present | Present | Melon (same Schema) | 100% tolerance/resistance |
| Hops | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Grape | No | No | No | No (locus absent) | No (Schema) | No (Schema) | None | — (not registered) |
| Amaranth | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Eggplant | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Artichoke | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Pumpkin | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Bok Choy | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Yam | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Cranberries | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Beet | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Ancient Fruit | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Tulip | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Blue Jazz | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Poppy | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Summer Spangle | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Sunflower | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Fairy Rose | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Sweet Gem Berry | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Fiber | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Qi Fruit | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Carrot | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Summer Squash | Yes | Yes | Yes | Yes | Present | Present | Melon (same Schema) | 100% tolerance/resistance |
| Broccoli | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |
| Powdermelon | No | No | No | No (locus absent) | Yes | Yes | Melon (same Schema) | 100% tolerance/resistance |


##### Gameplay threshold and structural limit

| Crop | Threshold / needed copies | Schema / genetic-structure limit |
| --- | --- | --- |
| Parsnip | After engineering introduction: Summer, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Green Bean | After engineering introduction: Summer, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Cauliflower | After engineering introduction: Summer, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Potato | After engineering introduction: Summer, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Bird Resistance). Final child must be complete and viable (ploidy 2–2). |
| Garlic | After engineering introduction: Summer, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Unmilled Rice | After engineering introduction: Summer, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Taro Root | After engineering introduction: No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Kale | After engineering introduction: Summer, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Cold Tolerance, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Rhubarb | After engineering introduction: Summer, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Strawberry | Unavailable: the locus is not registered in this Schema. | Locus `Heat` is not registered in `StardewGenetics.Base.schema.crop.strawberry.v1`. Lv5 and Lv8 cannot introduce it and cross-Schema fusion is not allowed; a separately approved Schema/template change would be required. |
| Melon | No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Tomato | After engineering introduction: No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Blueberry | No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Hot Pepper | No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Wheat | Spring: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Radish | After engineering introduction: No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Red Cabbage | No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Starfruit | No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Pineapple | No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Coffee Bean | Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Cactus Fruit | After engineering introduction: No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Corn | Spring: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Hops | After engineering introduction: No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Grape | Unavailable: the locus is not registered in this Schema. | Locus `Heat` is not registered in `StardewGenetics.Base.schema.crop.grape.v1`. Lv5 and Lv8 cannot introduce it and cross-Schema fusion is not allowed; a separately approved Schema/template change would be required. |
| Amaranth | After engineering introduction: Spring, Summer: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Eggplant | After engineering introduction: Spring, Summer: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Artichoke | After engineering introduction: Spring, Summer: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Cold Tolerance, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Pumpkin | After engineering introduction: Spring, Summer: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Bok Choy | After engineering introduction: Spring, Summer: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Cold Tolerance, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Yam | After engineering introduction: Spring, Summer: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Cranberries | After engineering introduction: Spring, Summer: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Beet | After engineering introduction: Spring, Summer: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Ancient Fruit | After engineering introduction: No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Tulip | After engineering introduction: Summer, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Blue Jazz | After engineering introduction: Summer, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Poppy | After engineering introduction: No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing). Final child must be complete and viable (ploidy 2–2). |
| Summer Spangle | After engineering introduction: No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Sunflower | After engineering introduction: Spring: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Fairy Rose | After engineering introduction: Spring, Summer: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing). Final child must be complete and viable (ploidy 2–2). |
| Sweet Gem Berry | After engineering introduction: Spring, Summer: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Fiber | After engineering introduction: No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Qi Fruit | After engineering introduction: No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Carrot | After engineering introduction: Summer, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Cold Tolerance, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Summer Squash | No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Broccoli | After engineering introduction: Spring, Summer: grow/survive ≥50% (1 copy), plant ≥75% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Powdermelon | After engineering introduction: Spring, Fall: grow/survive ≥50% (1 copy), plant ≥75% (2 copies); Summer: grow/survive ≥75% (2 copies), plant ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Cold Tolerance). Final child must be complete and viable (ploidy 2–2). |


#### DroughtTolerance (Drought Tolerance)


##### Reachability decision matrix

| Crop | Template | Default founder | Traditional | Mutation | Lv5 | Lv8 | Compatible donor | Theoretical ceiling |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Parsnip | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Green Bean | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Cauliflower | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Potato | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Garlic | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Unmilled Rice | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Taro Root | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Kale | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Rhubarb | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Strawberry | No | No | No | No (locus absent) | No (Schema) | No (Schema) | None | — (not registered) |
| Melon | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Tomato | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Blueberry | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Hot Pepper | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Wheat | Yes | Yes | Yes | Yes | Present | Present | Coffee Bean (same Schema) | 2 protected dry day(s) |
| Radish | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Red Cabbage | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Starfruit | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Pineapple | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Coffee Bean | Yes | Yes | Yes | Yes | Present | Present | Wheat (same Schema) | 2 protected dry day(s) |
| Cactus Fruit | Yes | Yes | Yes | Yes | Present | Present | Wheat (same Schema) | 2 protected dry day(s) |
| Corn | Yes | Yes | Yes | Yes | Present | Present | Wheat (same Schema) | 2 protected dry day(s) |
| Hops | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Grape | No | No | No | No (locus absent) | No (Schema) | No (Schema) | None | — (not registered) |
| Amaranth | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Eggplant | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Artichoke | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Pumpkin | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Bok Choy | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Yam | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Cranberries | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Beet | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Ancient Fruit | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Tulip | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Blue Jazz | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Poppy | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Summer Spangle | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Sunflower | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Fairy Rose | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Sweet Gem Berry | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Fiber | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Qi Fruit | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Carrot | Yes | Yes | Yes | Yes | Present | Present | Wheat (same Schema) | 2 protected dry day(s) |
| Summer Squash | Yes | Yes | Yes | Yes | Present | Present | Wheat (same Schema) | 2 protected dry day(s) |
| Broccoli | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |
| Powdermelon | No | No | No | No (locus absent) | Yes | Yes | Wheat (same Schema) | 2 protected dry day(s) |


##### Gameplay threshold and structural limit

| Crop | Threshold / needed copies | Schema / genetic-structure limit |
| --- | --- | --- |
| Parsnip | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Green Bean | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Cauliflower | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Potato | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Garlic | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Unmilled Rice | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Taro Root | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Kale | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Rhubarb | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Strawberry | Unavailable: the locus is not registered in this Schema. | Locus `Drought` is not registered in `StardewGenetics.Base.schema.crop.strawberry.v1`. Lv5 and Lv8 cannot introduce it and cross-Schema fusion is not allowed; a separately approved Schema/template change would be required. |
| Melon | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Tomato | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Blueberry | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Processing, Stability). Final child must be complete and viable (ploidy 2–2). |
| Hot Pepper | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Wheat | 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Radish | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Red Cabbage | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Processing, Stability). Final child must be complete and viable (ploidy 2–2). |
| Starfruit | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Processing, Stability). Final child must be complete and viable (ploidy 2–2). |
| Pineapple | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Coffee Bean | 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Cactus Fruit | 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Corn | 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Hops | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Processing, Stability). Final child must be complete and viable (ploidy 2–2). |
| Grape | Unavailable: the locus is not registered in this Schema. | Locus `Drought` is not registered in `StardewGenetics.Base.schema.crop.grape.v1`. Lv5 and Lv8 cannot introduce it and cross-Schema fusion is not allowed; a separately approved Schema/template change would be required. |
| Amaranth | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Eggplant | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Artichoke | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Pumpkin | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Processing, Stability). Final child must be complete and viable (ploidy 2–2). |
| Bok Choy | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Yam | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Processing, Stability). Final child must be complete and viable (ploidy 2–2). |
| Cranberries | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Processing, Stability). Final child must be complete and viable (ploidy 2–2). |
| Beet | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Ancient Fruit | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Processing, Stability). Final child must be complete and viable (ploidy 2–2). |
| Tulip | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Blue Jazz | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Poppy | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Summer Spangle | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Sunflower | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Processing, Stability). Final child must be complete and viable (ploidy 2–2). |
| Fairy Rose | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Sweet Gem Berry | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Fiber | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Qi Fruit | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Carrot | 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Summer Squash | 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Broccoli | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |
| Powdermelon | After engineering introduction: 1 dry day(s) at ≥60% (1 copy); 2 dry day(s) at ≥100% (2 copies). | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 4 and may drop loci on that chromosome (other template loci on that chromosome: Stability). Final child must be complete and viable (ploidy 2–2). |


#### ContinuousHarvest (Continuous Harvest)


##### Reachability decision matrix

| Crop | Template | Default founder | Traditional | Mutation | Lv5 | Lv8 | Compatible donor | Theoretical ceiling |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Parsnip | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Green Bean | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Tomato (same Schema) | all 2 copies Ch (value 1) |
| Cauliflower | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Potato | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Garlic | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Unmilled Rice | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Taro Root | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Kale | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Rhubarb | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Strawberry | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Self (Strawberry; same species/Schema) | all 4 copies Ch (value 1) |
| Melon | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Tomato | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Blueberry | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Hot Pepper | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Wheat | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Radish | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Red Cabbage | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Starfruit | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Pineapple | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Coffee Bean | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Cactus Fruit | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Corn | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Hops | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Grape | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Self (Grape; same species/Schema) | all 3 copies Ch (value 1) |
| Amaranth | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Eggplant | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Artichoke | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Pumpkin | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Bok Choy | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Yam | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Cranberries | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Beet | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Ancient Fruit | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Tulip | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Blue Jazz | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Poppy | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Summer Spangle | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Sunflower | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Fairy Rose | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Sweet Gem Berry | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Fiber | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Qi Fruit | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Carrot | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Summer Squash | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Broccoli | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Green Bean (same Schema) | all 2 copies Ch (value 1) |
| Powdermelon | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | all 2 copies Ch (value 1) |


##### Gameplay threshold and structural limit

| Crop | Threshold / needed copies | Schema / genetic-structure limit |
| --- | --- | --- |
| Parsnip | After engineering introduction: All 2 copies must be Ch. New period: no R = 4 d; with max R ×1.45 = 3 d; lower bound 3 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Green Bean | All 2 copies must be Ch; when expressed, native repeat crop uses base 3 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Cauliflower | After engineering introduction: All 2 copies must be Ch. New period: no R = 12 d; with max R ×1.45 = 9 d; lower bound 9 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Potato | After engineering introduction: All 2 copies must be Ch. New period: no R = 6 d; with max R ×1.45 = 5 d; lower bound 5 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Garlic | After engineering introduction: All 2 copies must be Ch. New period: no R = 4 d; with max R ×1.45 = 3 d; lower bound 3 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Spiciness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Unmilled Rice | After engineering introduction: All 2 copies must be Ch. New period: no R = 8 d; with max R ×1.45 = 6 d; lower bound 6 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Taro Root | After engineering introduction: All 2 copies must be Ch. New period: no R = 10 d; with max R ×1.45 = 8 d; lower bound 8 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Kale | After engineering introduction: All 2 copies must be Ch. New period: no R = 6 d; with max R ×1.45 = 5 d; lower bound 5 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Yield). Final child must be complete and viable (ploidy 2–2). |
| Rhubarb | After engineering introduction: All 2 copies must be Ch. New period: no R = 13 d; with max R ×1.45 = 10 d; lower bound 10 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Yield). Final child must be complete and viable (ploidy 2–2). |
| Strawberry | All 4 copies must be Ch; when expressed, native repeat crop uses base 4 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 3–5). Missing copies are not auto-filled. |
| Melon | After engineering introduction: All 2 copies must be Ch. New period: no R = 12 d; with max R ×1.45 = 9 d; lower bound 9 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Tomato | All 2 copies must be Ch; when expressed, native repeat crop uses base 4 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Blueberry | All 2 copies must be Ch; when expressed, native repeat crop uses base 4 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Hot Pepper | All 2 copies must be Ch; when expressed, native repeat crop uses base 3 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Wheat | After engineering introduction: All 2 copies must be Ch. New period: no R = 4 d; with max R ×1.45 = 3 d; lower bound 3 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Yield). Final child must be complete and viable (ploidy 2–2). |
| Radish | After engineering introduction: All 2 copies must be Ch. New period: no R = 6 d; with max R ×1.45 = 5 d; lower bound 5 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Spiciness, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Red Cabbage | After engineering introduction: All 2 copies must be Ch. New period: no R = 9 d; with max R ×1.45 = 7 d; lower bound 7 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Starfruit | After engineering introduction: All 2 copies must be Ch. New period: no R = 13 d; with max R ×1.45 = 10 d; lower bound 10 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Pineapple | All 2 copies must be Ch; when expressed, native repeat crop uses base 7 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Coffee Bean | All 2 copies must be Ch; when expressed, native repeat crop uses base 2 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Cactus Fruit | All 2 copies must be Ch; when expressed, native repeat crop uses base 3 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Corn | All 2 copies must be Ch; when expressed, native repeat crop uses base 4 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Hops | All 2 copies must be Ch; when expressed, native repeat crop uses base 1 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Grape | All 3 copies must be Ch; when expressed, native repeat crop uses base 3 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–4). Missing copies are not auto-filled. |
| Amaranth | After engineering introduction: All 2 copies must be Ch. New period: no R = 7 d; with max R ×1.45 = 6 d; lower bound 6 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Yield). Final child must be complete and viable (ploidy 2–2). |
| Eggplant | All 2 copies must be Ch; when expressed, native repeat crop uses base 5 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Artichoke | After engineering introduction: All 2 copies must be Ch. New period: no R = 8 d; with max R ×1.45 = 6 d; lower bound 6 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Yield). Final child must be complete and viable (ploidy 2–2). |
| Pumpkin | After engineering introduction: All 2 copies must be Ch. New period: no R = 13 d; with max R ×1.45 = 10 d; lower bound 10 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Bok Choy | After engineering introduction: All 2 copies must be Ch. New period: no R = 4 d; with max R ×1.45 = 3 d; lower bound 3 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Yam | After engineering introduction: All 2 copies must be Ch. New period: no R = 10 d; with max R ×1.45 = 8 d; lower bound 8 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Cranberries | All 2 copies must be Ch; when expressed, native repeat crop uses base 5 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Beet | After engineering introduction: All 2 copies must be Ch. New period: no R = 6 d; with max R ×1.45 = 5 d; lower bound 5 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Ancient Fruit | All 2 copies must be Ch; when expressed, native repeat crop uses base 7 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Tulip | After engineering introduction: All 2 copies must be Ch. New period: no R = 6 d; with max R ×1.45 = 5 d; lower bound 5 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Yield). Final child must be complete and viable (ploidy 2–2). |
| Blue Jazz | After engineering introduction: All 2 copies must be Ch. New period: no R = 7 d; with max R ×1.45 = 6 d; lower bound 6 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Yield). Final child must be complete and viable (ploidy 2–2). |
| Poppy | After engineering introduction: All 2 copies must be Ch. New period: no R = 7 d; with max R ×1.45 = 6 d; lower bound 6 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Yield). Final child must be complete and viable (ploidy 2–2). |
| Summer Spangle | After engineering introduction: All 2 copies must be Ch. New period: no R = 8 d; with max R ×1.45 = 6 d; lower bound 6 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Yield). Final child must be complete and viable (ploidy 2–2). |
| Sunflower | After engineering introduction: All 2 copies must be Ch. New period: no R = 8 d; with max R ×1.45 = 6 d; lower bound 6 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Yield). Final child must be complete and viable (ploidy 2–2). |
| Fairy Rose | After engineering introduction: All 2 copies must be Ch. New period: no R = 12 d; with max R ×1.45 = 9 d; lower bound 9 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed). Final child must be complete and viable (ploidy 2–2). |
| Sweet Gem Berry | After engineering introduction: All 2 copies must be Ch. New period: no R = 24 d; with max R ×1.45 = 18 d; lower bound 18 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Fiber | After engineering introduction: All 2 copies must be Ch. New period: no R = 7 d; with max R ×1.45 = 6 d; lower bound 6 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Yield). Final child must be complete and viable (ploidy 2–2). |
| Qi Fruit | After engineering introduction: All 2 copies must be Ch. New period: no R = 4 d; with max R ×1.45 = 3 d; lower bound 3 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Carrot | After engineering introduction: All 2 copies must be Ch. New period: no R = 3 d; with max R ×1.45 = 3 d; lower bound 3 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |
| Summer Squash | All 2 copies must be Ch; when expressed, native repeat crop uses base 3 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Broccoli | All 2 copies must be Ch; when expressed, native repeat crop uses base 4 d and RegrowthRate; otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Powdermelon | After engineering introduction: All 2 copies must be Ch. New period: no R = 7 d; with max R ×1.45 = 6 d; lower bound 6 d. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 1 and may drop loci on that chromosome (other template loci on that chromosome: Growth Speed, Sweetness, Yield). Final child must be complete and viable (ploidy 2–2). |


#### BirdResistance (Bird Resistance)


##### Reachability decision matrix

| Crop | Template | Default founder | Traditional | Mutation | Lv5 | Lv8 | Compatible donor | Theoretical ceiling |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Parsnip | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Green Bean | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Cauliflower | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Potato | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Self (Potato; same species/Schema) | 100% tolerance/resistance |
| Garlic | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Unmilled Rice | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Taro Root | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Kale | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Rhubarb | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Strawberry | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Self (Strawberry; same species/Schema) | 100% tolerance/resistance |
| Melon | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Tomato | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Blueberry | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Hot Pepper | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Wheat | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Radish | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Red Cabbage | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Starfruit | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Pineapple | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Coffee Bean | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Cactus Fruit | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Corn | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Hops | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Grape | Yes | Yes | Yes | No (no mutation rule) | Present | Present | Self (Grape; same species/Schema) | 100% tolerance/resistance |
| Amaranth | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Eggplant | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Artichoke | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Pumpkin | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Bok Choy | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Yam | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Cranberries | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Beet | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Ancient Fruit | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Tulip | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Blue Jazz | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Poppy | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Summer Spangle | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Sunflower | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Fairy Rose | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Sweet Gem Berry | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Fiber | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Qi Fruit | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Carrot | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Summer Squash | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Broccoli | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |
| Powdermelon | No | No | No | No (locus absent) | Yes | Yes | Potato (same Schema) | 100% tolerance/resistance |


##### Gameplay threshold and structural limit

| Crop | Threshold / needed copies | Schema / genetic-structure limit |
| --- | --- | --- |
| Parsnip | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Green Bean | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Cauliflower | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Potato | 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Garlic | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Unmilled Rice | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Taro Root | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Kale | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Cold Tolerance, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Rhubarb | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Strawberry | 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 3–5). Missing copies are not auto-filled. |
| Melon | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Tomato | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Blueberry | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Hot Pepper | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Wheat | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Radish | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Red Cabbage | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Starfruit | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Pineapple | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Coffee Bean | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Cactus Fruit | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Corn | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance). Final child must be complete and viable (ploidy 2–2). |
| Hops | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Grape | 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–4). Missing copies are not auto-filled. |
| Amaranth | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Eggplant | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Artichoke | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Cold Tolerance, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Pumpkin | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Bok Choy | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Cold Tolerance, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Yam | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Cranberries | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Beet | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Ancient Fruit | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Tulip | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Blue Jazz | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Poppy | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing). Final child must be complete and viable (ploidy 2–2). |
| Summer Spangle | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Sunflower | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Fairy Rose | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Healing). Final child must be complete and viable (ploidy 2–2). |
| Sweet Gem Berry | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Fiber | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Qi Fruit | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Carrot | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Cold Tolerance, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Summer Squash | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Heat Tolerance, Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Broccoli | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Nutrition). Final child must be complete and viable (ploidy 2–2). |
| Powdermelon | After engineering introduction: 1 copy = 60%; 2+ copies = 100%; minimum copies for 60%/100% = 1/2. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 3 and may drop loci on that chromosome (other template loci on that chromosome: Cold Tolerance). Final child must be complete and viable (ploidy 2–2). |


#### RegrowthRate (Regrowth Speed)


##### Reachability decision matrix

| Crop | Template | Default founder | Traditional | Mutation | Lv5 | Lv8 | Compatible donor | Theoretical ceiling |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Parsnip | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Green Bean | Yes | Yes | Yes | Yes | Present | Present | Tomato (same Schema) | ×1.45 |
| Cauliflower | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Potato | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Garlic | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Unmilled Rice | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Taro Root | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Kale | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Rhubarb | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Strawberry | Yes | Yes | Yes | Yes | Present | Present | Self (Strawberry; same species/Schema) | ×1.5 |
| Melon | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Tomato | Yes | Yes | Yes | Yes | Present | Present | Green Bean (same Schema) | ×1.45 |
| Blueberry | Yes | Yes | Yes | Yes | Present | Present | Green Bean (same Schema) | ×1.45 |
| Hot Pepper | Yes | Yes | Yes | Yes | Present | Present | Green Bean (same Schema) | ×1.45 |
| Wheat | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Radish | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Red Cabbage | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Starfruit | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Pineapple | Yes | Yes | Yes | Yes | Present | Present | Green Bean (same Schema) | ×1.45 |
| Coffee Bean | Yes | Yes | Yes | Yes | Present | Present | Green Bean (same Schema) | ×1.45 |
| Cactus Fruit | Yes | Yes | Yes | Yes | Present | Present | Green Bean (same Schema) | ×1.45 |
| Corn | Yes | Yes | Yes | Yes | Present | Present | Green Bean (same Schema) | ×1.45 |
| Hops | Yes | Yes | Yes | Yes | Present | Present | Green Bean (same Schema) | ×1.45 |
| Grape | Yes | Yes | Yes | Yes | Present | Present | Self (Grape; same species/Schema) | ×1.5 |
| Amaranth | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Eggplant | Yes | Yes | Yes | Yes | Present | Present | Green Bean (same Schema) | ×1.45 |
| Artichoke | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Pumpkin | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Bok Choy | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Yam | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Cranberries | Yes | Yes | Yes | Yes | Present | Present | Green Bean (same Schema) | ×1.45 |
| Beet | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Ancient Fruit | Yes | Yes | Yes | Yes | Present | Present | Green Bean (same Schema) | ×1.45 |
| Tulip | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Blue Jazz | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Poppy | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Summer Spangle | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Sunflower | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Fairy Rose | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Sweet Gem Berry | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Fiber | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Qi Fruit | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Carrot | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |
| Summer Squash | Yes | Yes | Yes | Yes | Present | Present | Green Bean (same Schema) | ×1.45 |
| Broccoli | Yes | Yes | Yes | Yes | Present | Present | Green Bean (same Schema) | ×1.45 |
| Powdermelon | No | No | No | No (locus absent) | Yes | Yes | Green Bean (same Schema) | ×1.45 |


##### Gameplay threshold and structural limit

| Crop | Threshold / needed copies | Schema / genetic-structure limit |
| --- | --- | --- |
| Parsnip | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Green Bean | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(3 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Cauliflower | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma, Market Value). Final child must be complete and viable (ploidy 2–2). |
| Potato | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Garlic | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Unmilled Rice | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Taro Root | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Kale | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Rhubarb | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Acidity, Market Value). Final child must be complete and viable (ploidy 2–2). |
| Strawberry | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.3; 3 copies = ×1.5; 4 copies = ×1.5. Native repeat when Ch is expressed: period = max(1, round(4 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 3–5). Missing copies are not auto-filled. |
| Melon | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Tomato | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(4 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Blueberry | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(4 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Hot Pepper | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(3 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Wheat | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Radish | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Red Cabbage | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma, Market Value). Final child must be complete and viable (ploidy 2–2). |
| Starfruit | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma, Market Value). Final child must be complete and viable (ploidy 2–2). |
| Pineapple | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(7 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Coffee Bean | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(2 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Cactus Fruit | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(3 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Corn | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(4 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Hops | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(1 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Grape | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.3; 3 copies = ×1.5. Native repeat when Ch is expressed: period = max(1, round(3 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–4). Missing copies are not auto-filled. |
| Amaranth | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma, Market Value). Final child must be complete and viable (ploidy 2–2). |
| Eggplant | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(5 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Artichoke | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma, Market Value). Final child must be complete and viable (ploidy 2–2). |
| Pumpkin | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma, Market Value). Final child must be complete and viable (ploidy 2–2). |
| Bok Choy | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Yam | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Cranberries | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(5 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Beet | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Market Value). Final child must be complete and viable (ploidy 2–2). |
| Ancient Fruit | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(7 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Tulip | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Blue Jazz | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Poppy | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Summer Spangle | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Sunflower | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Fairy Rose | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Sweet Gem Berry | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Market Value). Final child must be complete and viable (ploidy 2–2). |
| Fiber | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (no other template locus is on that chromosome). Final child must be complete and viable (ploidy 2–2). |
| Qi Fruit | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Carrot | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Aroma). Final child must be complete and viable (ploidy 2–2). |
| Summer Squash | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(3 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Broccoli | 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. Native repeat when Ch is expressed: period = max(1, round(4 / speed, AwayFromZero)); otherwise no regrowth. | Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy 2–2). Missing copies are not auto-filled. |
| Powdermelon | After engineering introduction: 0 copies = ×1; 1 copy = ×1.12; 2 copies = ×1.45. On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed. | Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome 2 and may drop loci on that chromosome (other template loci on that chromosome: Market Value). Final child must be complete and viable (ploidy 2–2). |


### 5. Official crop profiles (46)


The index preserves the crop names, seed-role IDs (including experimental seedlings), harvest IDs, complete-gamete IDs, initial ploidy and legal viable range used by the previous compatibility list. Each profile below adds chromosomes, Schema, vanilla seasons/timing, template genotype/alleles, founder distributions, direct expression rules, Core target-trait dose values, integrated-effect status and acquisition/reachability notes.

| Crop | Slug | Seed-role IDs (including seedlings) | Harvest IDs | Gamete IDs | Initial ploidy | Legal viable ploidy |
| --- | --- | --- | --- | --- | --- | --- |
| Parsnip | parsnip | (O)472, (O)StardewGenetics.Base_Seedling_parsnip | (O)24 | (O)StardewGenetics.Base_Gamete_parsnip | 2 | 2–2 |
| Green Bean | green_bean | (O)473, (O)StardewGenetics.Base_Seedling_green_bean | (O)188 | (O)StardewGenetics.Base_Gamete_green_bean | 2 | 2–2 |
| Cauliflower | cauliflower | (O)474, (O)StardewGenetics.Base_Seedling_cauliflower | (O)190 | (O)StardewGenetics.Base_Gamete_cauliflower | 2 | 2–2 |
| Potato | potato | (O)475, (O)StardewGenetics.Base_Seedling_potato | (O)192 | (O)StardewGenetics.Base_Gamete_potato | 2 | 2–2 |
| Garlic | garlic | (O)476, (O)StardewGenetics.Base_Seedling_garlic | (O)248 | (O)StardewGenetics.Base_Gamete_garlic | 2 | 2–2 |
| Unmilled Rice | rice | (O)273, (O)StardewGenetics.Base_Seedling_rice | (O)271 | (O)StardewGenetics.Base_Gamete_rice | 2 | 2–2 |
| Taro Root | taro | (O)831, (O)StardewGenetics.Base_Seedling_taro | (O)830 | (O)StardewGenetics.Base_Gamete_taro | 2 | 2–2 |
| Kale | kale | (O)477, (O)StardewGenetics.Base_Seedling_kale | (O)250 | (O)StardewGenetics.Base_Gamete_kale | 2 | 2–2 |
| Rhubarb | rhubarb | (O)478, (O)StardewGenetics.Base_Seedling_rhubarb | (O)252 | (O)StardewGenetics.Base_Gamete_rhubarb | 2 | 2–2 |
| Strawberry | strawberry | (O)745, (O)StardewGenetics.Base_Seedling_strawberry | (O)400 | (O)StardewGenetics.Base_Gamete_strawberry | 4 | 3–5 |
| Melon | melon | (O)479, (O)StardewGenetics.Base_Seedling_melon | (O)254 | (O)StardewGenetics.Base_Gamete_melon | 2 | 2–2 |
| Tomato | tomato | (O)480, (O)StardewGenetics.Base_Seedling_tomato | (O)256 | (O)StardewGenetics.Base_Gamete_tomato | 2 | 2–2 |
| Blueberry | blueberry | (O)481, (O)StardewGenetics.Base_Seedling_blueberry | (O)258 | (O)StardewGenetics.Base_Gamete_blueberry | 2 | 2–2 |
| Hot Pepper | hot_pepper | (O)482, (O)StardewGenetics.Base_Seedling_hot_pepper | (O)260 | (O)StardewGenetics.Base_Gamete_hot_pepper | 2 | 2–2 |
| Wheat | wheat | (O)483, (O)StardewGenetics.Base_Seedling_wheat | (O)262 | (O)StardewGenetics.Base_Gamete_wheat | 2 | 2–2 |
| Radish | radish | (O)484, (O)StardewGenetics.Base_Seedling_radish | (O)264 | (O)StardewGenetics.Base_Gamete_radish | 2 | 2–2 |
| Red Cabbage | red_cabbage | (O)485, (O)StardewGenetics.Base_Seedling_red_cabbage | (O)266 | (O)StardewGenetics.Base_Gamete_red_cabbage | 2 | 2–2 |
| Starfruit | starfruit | (O)486, (O)StardewGenetics.Base_Seedling_starfruit | (O)268 | (O)StardewGenetics.Base_Gamete_starfruit | 2 | 2–2 |
| Pineapple | pineapple | (O)833, (O)StardewGenetics.Base_Seedling_pineapple | (O)832 | (O)StardewGenetics.Base_Gamete_pineapple | 2 | 2–2 |
| Coffee Bean | coffee_bean | (O)433, (O)StardewGenetics.Base_Seedling_coffee_bean | (O)433 | (O)StardewGenetics.Base_Gamete_coffee_bean | 2 | 2–2 |
| Cactus Fruit | cactus_fruit | (O)802, (O)StardewGenetics.Base_Seedling_cactus_fruit | (O)90 | (O)StardewGenetics.Base_Gamete_cactus_fruit | 2 | 2–2 |
| Corn | corn | (O)487, (O)StardewGenetics.Base_Seedling_corn | (O)270 | (O)StardewGenetics.Base_Gamete_corn | 2 | 2–2 |
| Hops | hops | (O)302, (O)StardewGenetics.Base_Seedling_hops | (O)304 | (O)StardewGenetics.Base_Gamete_hops | 2 | 2–2 |
| Grape | grape | (O)301, (O)StardewGenetics.Base_Seedling_grape | (O)398 | (O)StardewGenetics.Base_Gamete_grape | 3 | 2–4 |
| Amaranth | amaranth | (O)299, (O)StardewGenetics.Base_Seedling_amaranth | (O)300 | (O)StardewGenetics.Base_Gamete_amaranth | 2 | 2–2 |
| Eggplant | eggplant | (O)488, (O)StardewGenetics.Base_Seedling_eggplant | (O)272 | (O)StardewGenetics.Base_Gamete_eggplant | 2 | 2–2 |
| Artichoke | artichoke | (O)489, (O)StardewGenetics.Base_Seedling_artichoke | (O)274 | (O)StardewGenetics.Base_Gamete_artichoke | 2 | 2–2 |
| Pumpkin | pumpkin | (O)490, (O)StardewGenetics.Base_Seedling_pumpkin | (O)276 | (O)StardewGenetics.Base_Gamete_pumpkin | 2 | 2–2 |
| Bok Choy | bok_choy | (O)491, (O)StardewGenetics.Base_Seedling_bok_choy | (O)278 | (O)StardewGenetics.Base_Gamete_bok_choy | 2 | 2–2 |
| Yam | yam | (O)492, (O)StardewGenetics.Base_Seedling_yam | (O)280 | (O)StardewGenetics.Base_Gamete_yam | 2 | 2–2 |
| Cranberries | cranberry | (O)493, (O)StardewGenetics.Base_Seedling_cranberry | (O)282 | (O)StardewGenetics.Base_Gamete_cranberry | 2 | 2–2 |
| Beet | beet | (O)494, (O)StardewGenetics.Base_Seedling_beet | (O)284 | (O)StardewGenetics.Base_Gamete_beet | 2 | 2–2 |
| Ancient Fruit | ancient_fruit | (O)499, (O)StardewGenetics.Base_Seedling_ancient_fruit | (O)454 | (O)StardewGenetics.Base_Gamete_ancient_fruit | 2 | 2–2 |
| Tulip | tulip | (O)427, (O)StardewGenetics.Base_Seedling_tulip | (O)591 | (O)StardewGenetics.Base_Gamete_tulip | 2 | 2–2 |
| Blue Jazz | blue_jazz | (O)429, (O)StardewGenetics.Base_Seedling_blue_jazz | (O)597 | (O)StardewGenetics.Base_Gamete_blue_jazz | 2 | 2–2 |
| Poppy | poppy | (O)453, (O)StardewGenetics.Base_Seedling_poppy | (O)376 | (O)StardewGenetics.Base_Gamete_poppy | 2 | 2–2 |
| Summer Spangle | summer_spangle | (O)455, (O)StardewGenetics.Base_Seedling_summer_spangle | (O)593 | (O)StardewGenetics.Base_Gamete_summer_spangle | 2 | 2–2 |
| Sunflower | sunflower | (O)431, (O)StardewGenetics.Base_Seedling_sunflower | (O)421 | (O)StardewGenetics.Base_Gamete_sunflower | 2 | 2–2 |
| Fairy Rose | fairy_rose | (O)425, (O)StardewGenetics.Base_Seedling_fairy_rose | (O)595 | (O)StardewGenetics.Base_Gamete_fairy_rose | 2 | 2–2 |
| Sweet Gem Berry | sweet_gem_berry | (O)347, (O)StardewGenetics.Base_Seedling_sweet_gem_berry | (O)417 | (O)StardewGenetics.Base_Gamete_sweet_gem_berry | 2 | 2–2 |
| Fiber | fiber | (O)885, (O)StardewGenetics.Base_Seedling_fiber | (O)771 | (O)StardewGenetics.Base_Gamete_fiber | 2 | 2–2 |
| Qi Fruit | qi_fruit | (O)890, (O)StardewGenetics.Base_Seedling_qi_fruit | (O)889 | (O)StardewGenetics.Base_Gamete_qi_fruit | 2 | 2–2 |
| Carrot | carrot | (O)CarrotSeeds, (O)StardewGenetics.Base_Seedling_carrot | (O)Carrot | (O)StardewGenetics.Base_Gamete_carrot | 2 | 2–2 |
| Summer Squash | summer_squash | (O)StardewGenetics.Base_Seedling_summer_squash, (O)SummerSquashSeeds | (O)SummerSquash | (O)StardewGenetics.Base_Gamete_summer_squash | 2 | 2–2 |
| Broccoli | broccoli | (O)BroccoliSeeds, (O)StardewGenetics.Base_Seedling_broccoli | (O)Broccoli | (O)StardewGenetics.Base_Gamete_broccoli | 2 | 2–2 |
| Powdermelon | powdermelon | (O)PowdermelonSeeds, (O)StardewGenetics.Base_Seedling_powdermelon | (O)Powdermelon | (O)StardewGenetics.Base_Gamete_powdermelon | 2 | 2–2 |


#### Parsnip (防风草) — `parsnip`

| Field | Value |
| --- | --- |
| Names | Parsnip / 防风草 |
| Species ID | `StardewGenetics.Base.species.crop.parsnip` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)472, (O)StardewGenetics.Base_Seedling_parsnip |
| Harvest IDs | (O)24 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_parsnip |
| Plant-role IDs | 472, StardewGenetics.Base_Seedling_parsnip |
| Vanilla seasons | Spring |
| Vanilla maturity / regrowth | 4 d mature (1+1+1+1); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `GrowthRate` = a/a; `Nutrition` = e/e; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `GrowthRate` {A, a}; `Nutrition` {E, e}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Aroma, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `GrowthRate` {A 10%/a 90%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 55%/s 45%}; `Sweetness` {Sw 32.5%/sw 67.5%}; `Yield` {B 10%/b 90%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.
- `heirloom`: weighted genotypes: 2 entries, total weight 4. Allele marginals: `GrowthRate` {A 37.5%/a 62.5%}; `Nutrition` {E 0%/e 100%}; `Stability` {S 87.5%/s 12.5%}; `Sweetness` {Sw 37.5%/sw 62.5%}; `Yield` {B 0%/b 100%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.
- `wild`: allele distribution: 3 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `GrowthRate` {A 20%/a 80%}; `Nutrition` {E 0%/e 100%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 0%/b 100%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Sweetness
- **No direct game effect yet from template loci:** Nutrition
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** stardew.shop:Festival_NightMarket_MagicBoat_Day1 → `wild`; stardew.shop:SeedShop → `heirloom`.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Green Bean (青豆) — `green_bean`

| Field | Value |
| --- | --- |
| Names | Green Bean / 青豆 |
| Species ID | `StardewGenetics.Base.species.crop.green_bean` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)473, (O)StardewGenetics.Base_Seedling_green_bean |
| Harvest IDs | (O)188 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_green_bean |
| Plant-role IDs | 473, StardewGenetics.Base_Seedling_green_bean |
| Vanilla seasons | Spring |
| Vanilla maturity / regrowth | 10 d mature (1+1+1+3+4); 3 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `ContinuousHarvest` = Ch/Ch; `GrowthRate` = a/a; `RegrowthRate` = r/r; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = B/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `ContinuousHarvest` {Ch, ch}; `GrowthRate` {A, a}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Spiciness, Market Value, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `Aroma` {Ar 29%/ar 71%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 12%/a 88%}; `RegrowthRate` {R 16%/r 84%}; `Stability` {S 55%/s 45%}; `Sweetness` {Sw 28.5%/sw 71.5%}; `Yield` {B 14%/b 86%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:72%/1:24%/2:4%].
- `commercial`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:81%/1:18%/2:1%].
- `efficiency`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 30%/a 70%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:49%/1:42%/2:9%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Genetic Stability, Growth Speed, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:any → `commercial`; stardew.shop:Joja → `efficiency`.
- **Favorable named-founder routes:** commercial:ContinuousHarvest=200%; commercial:RegrowthRate=20%; efficiency:ContinuousHarvest=200%; efficiency:RegrowthRate=60%.


#### Cauliflower (花椰菜) — `cauliflower`

| Field | Value |
| --- | --- |
| Names | Cauliflower / 花椰菜 |
| Species ID | `StardewGenetics.Base.species.crop.cauliflower` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)474, (O)StardewGenetics.Base_Seedling_cauliflower |
| Harvest IDs | (O)190 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_cauliflower |
| Plant-role IDs | 474, StardewGenetics.Base_Seedling_cauliflower |
| Vanilla seasons | Spring |
| Vanilla maturity / regrowth | 12 d mature (1+2+4+4+1); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `GrowthRate` = a/a; `MarketValue` = v/v; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `GrowthRate` {A, a}; `MarketValue` {V, v}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `Aroma` {Ar 29%/ar 71%}; `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 16%/v 84%}; `Stability` {S 55%/s 45%}; `Sweetness` {Sw 32.5%/sw 67.5%}; `Yield` {B 12%/b 88%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.
- `commercial`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 20%/v 80%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.
- `efficiency`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 30%/a 70%}; `MarketValue` {V 10%/v 90%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.35 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Market Value, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** stardew.shop:any → `commercial`; stardew.shop:Joja → `efficiency`.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Potato (土豆) — `potato`

| Field | Value |
| --- | --- |
| Names | Potato / 土豆 |
| Species ID | `StardewGenetics.Base.species.crop.potato` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)475, (O)StardewGenetics.Base_Seedling_potato |
| Harvest IDs | (O)192 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_potato |
| Plant-role IDs | 475, StardewGenetics.Base_Seedling_potato |
| Vanilla seasons | Spring |
| Vanilla maturity / regrowth | 6 d mature (1+1+1+2+1); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `BirdResistance` = br/br; `GrowthRate` = A/a; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `BirdResistance` {Br, br}; `GrowthRate` {A, a}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Nutrition, Healing, Cold Tolerance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `Aroma` {Ar 31%/ar 69%}; `BirdResistance` {Br 5%/br 95%}; `GrowthRate` {A 16%/a 84%}; `Stability` {S 56%/s 44%}; `Sweetness` {Sw 30.5%/sw 69.5%}; `Yield` {B 13.5%/b 86.5%}. Favorable-copy distributions (target loci): Bird Resistance Br copies [0:90%/1:10%/2:0%].
- `commercial`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `BirdResistance` {Br 5%/br 95%}; `GrowthRate` {A 10%/a 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Bird Resistance Br copies [0:90.25%/1:9.5%/2:0.25%].
- `efficiency`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `BirdResistance` {Br 5%/br 95%}; `GrowthRate` {A 30%/a 70%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. Favorable-copy distributions (target loci): Bird Resistance Br copies [0:90.25%/1:9.5%/2:0.25%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `BirdResistance` (Bird Resistance) | Br, br | if `BirdResistance` Br =1 → Bird Resistance = 0.6 (priority 0)<br>if `BirdResistance` Br ≥2 → Bird Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | template | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Bird Resistance, Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** BirdResistance (Bird Resistance).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed); template-present (no introduction needed): BirdResistance (Bird Resistance). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** stardew.shop:any → `commercial`; stardew.shop:Joja → `efficiency`.
- **Favorable named-founder routes:** commercial:BirdResistance=10%; efficiency:BirdResistance=10%.


#### Garlic (大蒜) — `garlic`

| Field | Value |
| --- | --- |
| Names | Garlic / 大蒜 |
| Species ID | `StardewGenetics.Base.species.crop.garlic` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)476, (O)StardewGenetics.Base_Seedling_garlic |
| Harvest IDs | (O)248 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_garlic |
| Plant-role IDs | 476, StardewGenetics.Base_Seedling_garlic |
| Vanilla seasons | Spring |
| Vanilla maturity / regrowth | 4 d mature (1+1+1+1); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `GrowthRate` = a/a; `Spiciness` = sp/sp; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `GrowthRate` {A, a}; `Spiciness` {Sp, sp}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Continuous Harvest, Regrowth Speed, Market Value, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 38%/ar 62%}; `GrowthRate` {A 14%/a 86%}; `Spiciness` {Sp 34%/sp 66%}; `Stability` {S 54%/s 46%}; `Yield` {B 10%/b 90%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Spiciness` (Spiciness) | Sp, sp | if `Spiciness` Sp ≥1 → Spiciness = 0.6 (priority 0)<br>if `Spiciness` Sp ≥2 → Spiciness = 0.9 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Spiciness
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Unmilled Rice (未碾米) — `rice`

| Field | Value |
| --- | --- |
| Names | Unmilled Rice / 未碾米 |
| Species ID | `StardewGenetics.Base.species.crop.rice` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)273, (O)StardewGenetics.Base_Seedling_rice |
| Harvest IDs | (O)271 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_rice |
| Plant-role IDs | 273, StardewGenetics.Base_Seedling_rice |
| Vanilla seasons | Spring |
| Vanilla maturity / regrowth | 8 d mature (1+2+2+3); none (one-time harvest) |
| Vanilla harvest method | Scythe |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `GrowthRate` = a/a; `Nutrition` = e/e; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `GrowthRate` {A, a}; `Nutrition` {E, e}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `Aroma` {Ar 31%/ar 69%}; `GrowthRate` {A 12%/a 88%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 55%/s 45%}; `Sweetness` {Sw 32.5%/sw 67.5%}; `Yield` {B 12%/b 88%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** Nutrition
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Taro Root (芋头) — `taro`

| Field | Value |
| --- | --- |
| Names | Taro Root / 芋头 |
| Species ID | `StardewGenetics.Base.species.crop.taro` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)831, (O)StardewGenetics.Base_Seedling_taro |
| Harvest IDs | (O)830 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_taro |
| Plant-role IDs | 831, StardewGenetics.Base_Seedling_taro |
| Vanilla seasons | Summer |
| Vanilla maturity / regrowth | 10 d mature (1+2+3+4); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `GrowthRate` = a/a; `Healing` = h/h; `Nutrition` = e/e; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `GrowthRate` {A, a}; `Healing` {H, h}; `Nutrition` {E, e}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 32%/ar 68%}; `GrowthRate` {A 10%/a 90%}; `Healing` {H 20%/h 80%}; `Nutrition` {E 18%/e 82%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 14%/b 86%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Healing` (Healing) | H, h | if `Healing` H ≥1 → Healing = 1.15 (priority 0)<br>if `Healing` H ≥2 → Healing = 1.3 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** Healing, Nutrition
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Kale (甘蓝菜) — `kale`

| Field | Value |
| --- | --- |
| Names | Kale / 甘蓝菜 |
| Species ID | `StardewGenetics.Base.species.crop.kale` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)477, (O)StardewGenetics.Base_Seedling_kale |
| Harvest IDs | (O)250 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_kale |
| Plant-role IDs | 477, StardewGenetics.Base_Seedling_kale |
| Vanilla seasons | Spring |
| Vanilla maturity / regrowth | 6 d mature (1+2+2+1); none (one-time harvest) |
| Vanilla harvest method | Scythe |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `Cold` = c/c; `GrowthRate` = a/a; `Nutrition` = e/e; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `Cold` {C, c}; `GrowthRate` {A, a}; `Nutrition` {E, e}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Healing, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 30%/ar 70%}; `Cold` {C 48%/c 52%}; `GrowthRate` {A 14%/a 86%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 54%/s 46%}; `Yield` {B 12%/b 88%}. Favorable-copy distributions (target loci): Cold Tolerance C copies [0:28%/1:48%/2:24%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Cold` (Cold Tolerance) | C, c | if `Cold` C =1 → Cold Resistance = 0.6 (priority 0)<br>if `Cold` C ≥2 → Cold Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | template | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Cold Resistance, Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma
- **No direct game effect yet from template loci:** Nutrition
- **Traditional reach from the default founders:** ColdTolerance (Cold Tolerance).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): ColdTolerance (Cold Tolerance). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Cold` c→C (stardew.maturity, weight 0.01); the Stability gate still applies.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Rhubarb (大黄) — `rhubarb`

| Field | Value |
| --- | --- |
| Names | Rhubarb / 大黄 |
| Species ID | `StardewGenetics.Base.species.crop.rhubarb` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)478, (O)StardewGenetics.Base_Seedling_rhubarb |
| Harvest IDs | (O)252 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_rhubarb |
| Plant-role IDs | 478, StardewGenetics.Base_Seedling_rhubarb |
| Vanilla seasons | Spring |
| Vanilla maturity / regrowth | 13 d mature (2+2+2+3+4); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Acidity` = Ac/Ac; `GrowthRate` = a/a; `MarketValue` = v/v; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Acidity` {Ac, ac}; `GrowthRate` {A, a}; `MarketValue` {V, v}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Continuous Harvest, Spiciness, Regrowth Speed, Aroma, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Acidity` {Ac 42%/ac 58%}; `GrowthRate` {A 14%/a 86%}; `MarketValue` {V 12%/v 88%}; `Stability` {S 54%/s 46%}; `Yield` {B 12%/b 88%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.
- `desert`: allele distribution: 5 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Acidity` {Ac 40%/ac 60%}; `GrowthRate` {A 20%/a 80%}; `MarketValue` {V 30%/v 70%}; `Stability` {S 60%/s 40%}; `Yield` {B 20%/b 80%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.35 (priority 1) |
| `Acidity` (Acidity) | Ac, ac | if `Acidity` Ac ≥1 → Acidity = 0.6 (priority 0)<br>if `Acidity` Ac ≥2 → Acidity = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Market Value, Yield Bonus
- **Partial/indirect effects from template loci:** Acidity
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** stardew.shop:Sandy → `desert`.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Strawberry (草莓) — `strawberry`

| Field | Value |
| --- | --- |
| Names | Strawberry / 草莓 |
| Species ID | `StardewGenetics.Base.species.crop.strawberry` |
| Schema | `StardewGenetics.Base.schema.crop.strawberry.v1` (v1) |
| Chromosomes (count; lengths) | 4 (1:1600, 2:1600, 3:1600, 4:600) |
| Ploidy | 4 initial; viable 3–5; fertile 3–5 |
| Seed-role IDs (including seedlings) | (O)745, (O)StardewGenetics.Base_Seedling_strawberry |
| Harvest IDs | (O)400 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_strawberry |
| Plant-role IDs | 745, StardewGenetics.Base_Seedling_strawberry |
| Vanilla seasons | Spring |
| Vanilla maturity / regrowth | 8 d mature (1+1+2+2+2); 4 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Acidity` = Ac/Ac/ac/ac; `Aroma` = Ar/Ar/ar/ar; `BirdResistance` = br/br/br/br; `ContinuousHarvest` = Ch/Ch/Ch/Ch; `Gloss` = Gl/gl/gl/gl; `GrowthRate` = a/a/a/a; `Healing` = h/h/h/h; `MarketValue` = V/v/v/v; `Nutrition` = e/e/e/e; `Processing` = p/p/p/p; `Recombination` = Rm/rm/rm/rm; `RegrowthRate` = r/r/r/r; `Stability` = S/S/s/s; `Sweetness` = Sw/Sw/sw/sw; `Yield` = b/b/b/b.


**Template loci and available allele sets:** `Acidity` {Ac, ac}; `Aroma` {Ar, ar}; `BirdResistance` {Br, br}; `ContinuousHarvest` {Ch, ch}; `Gloss` {Gl, gl}; `GrowthRate` {A, a}; `Healing` {H, h}; `MarketValue` {V, v}; `Nutrition` {E, e}; `Processing` {P, p}; `Recombination` {Rm, rm}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Sweetness` {Sw, sw, Sx}; `Yield` {B, b}.


**Schema loci not in the template:** none.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 26 entries, total weight 100. Allele marginals: `Acidity` {Ac 46%/ac 54%}; `Aroma` {Ar 46%/ar 54%}; `BirdResistance` {Br 5%/br 95%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 39%/gl 61%}; `GrowthRate` {A 9%/a 91%}; `Healing` {H 15%/h 85%}; `MarketValue` {V 14%/v 86%}; `Nutrition` {E 15%/e 85%}; `Processing` {P 12%/p 88%}; `Recombination` {Rm 41%/rm 59%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 46%/sw 54%/Sx 0%}; `Yield` {B 9%/b 91%}. Favorable-copy distributions (target loci): Bird Resistance Br copies [0:82%/1:16%/2:2%/3:0%/4:0%]; Continuous Harvest Ch copies [0:0%/1:0%/2:0%/3:0%/4:100%]; Regrowth Speed R copies [0:64%/1:32%/2:4%/3:0%/4:0%].
- `wild`: allele distribution: 4 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Acidity` {Ac 50%/ac 50%}; `Aroma` {Ar 50%/ar 50%}; `BirdResistance` {Br 5%/br 95%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 25%/gl 75%}; `GrowthRate` {A 10%/a 90%}; `Healing` {H 0%/h 100%}; `MarketValue` {V 25%/v 75%}; `Nutrition` {E 0%/e 100%}; `Processing` {P 0%/p 100%}; `Recombination` {Rm 25%/rm 75%}; `RegrowthRate` {R 0%/r 100%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 70%/sw 30%/Sx 0%}; `Yield` {B 0%/b 100%}. Favorable-copy distributions (target loci): Bird Resistance Br copies [0:81.45%/1:17.15%/2:1.35%/3:0.0475%/4:0.000625%]; Continuous Harvest Ch copies [0:0%/1:0%/2:0%/3:0%/4:100%]; Regrowth Speed R copies [0:100%/1:0%/2:0%/3:0%/4:0%].
- `special`: allele distribution: 4 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Acidity` {Ac 50%/ac 50%}; `Aroma` {Ar 50%/ar 50%}; `BirdResistance` {Br 5%/br 95%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 25%/gl 75%}; `GrowthRate` {A 15%/a 85%}; `Healing` {H 0%/h 100%}; `MarketValue` {V 25%/v 75%}; `Nutrition` {E 0%/e 100%}; `Processing` {P 0%/p 100%}; `Recombination` {Rm 25%/rm 75%}; `RegrowthRate` {R 0%/r 100%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 58%/sw 40%/Sx 2%}; `Yield` {B 20%/b 80%}. Favorable-copy distributions (target loci): Bird Resistance Br copies [0:81.45%/1:17.15%/2:1.35%/3:0.0475%/4:0.000625%]; Continuous Harvest Ch copies [0:0%/1:0%/2:0%/3:0%/4:100%]; Regrowth Speed R copies [0:100%/1:0%/2:0%/3:0%/4:0%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `Sweetness` (Sweetness) | Sw, sw, Sx | dosage (Codominance, ChromosomeCopies): Sw=0.8, Sx=1.2, sw=0; baseline 0; clamp 0–1; priority 0 |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.5 (priority 0) |
| `Yield` (Yield) | B, b | dosage (Codominance, ChromosomeCopies): B=1, b=0; baseline 0; clamp 0–1; priority 0 |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.08 (priority 1)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.2 (priority 2)<br>if `GrowthRate` A ≥3 → Growth Speed = 1.45 (priority 3)<br>if `GrowthRate` A ≥4 → Growth Speed = 2 (priority 4) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `Acidity` (Acidity) | Ac, ac | dosage (Codominance, ChromosomeCopies): Ac=1, ac=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.3 (priority 1)<br>if `RegrowthRate` R ≥3 → Regrowth Speed = 1.5 (priority 2) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `Processing` (Processing) | P, p | if `Processing` P ≥1 → Processing Bonus = 0.12 (priority 0)<br>if `Processing` P ≥2 → Processing Bonus = 0.25 (priority 1) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.35 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Gloss` (Gloss) | Gl, gl | if `Gloss` Gl ≥1 → Fruit Gloss = 0.6 (priority 0)<br>if `Gloss` Gl ≥3 → Fruit Gloss = 0.9 (priority 1) |
| `BirdResistance` (Bird Resistance) | Br, br | if `BirdResistance` Br =1 → Bird Resistance = 0.6 (priority 0)<br>if `BirdResistance` Br ≥2 → Bird Resistance = 1 (priority 1) |
| `Healing` (Healing) | H, h | if `Healing` H ≥1 → Healing = 1.15 (priority 0)<br>if `Healing` H ≥2 → Healing = 1.3 (priority 1) |
| `Recombination` (Recombination) | Rm, rm | if `Recombination` Rm ≥1 → Recombination Tendency = 0.5 (priority 0)<br>if `Recombination` Rm ≥2 → Recombination Tendency = 0.75 (priority 1) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `phenotype` → `StardewGenetics.Base.effect.aroma`: [`Sweetness` Sw + `Aroma` Ar same chromosome copy] add 0.2 (priority 0).
- `phenotype` → `StardewGenetics.Base.effect.market_value_multiplier`: `Sweetness` Sx ≥1 multiply 1.15 (priority 0).
- `phenotype` → `StardewGenetics.Base.effect.yield_bonus`: `Sweetness` Sx ≥1 multiply 0.85 (priority 0).
- `segregation` → `recombination_rate`: always add 0.08 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.04 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | not registered in Schema | — | — | — | — | — |
| HeatTolerance (Heat Tolerance) | not registered in Schema | — | — | — | — | — |
| DroughtTolerance (Drought Tolerance) | not registered in Schema | — | — | — | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 0 | 0 | 1 |
| BirdResistance (Bird Resistance) | template | 0% | 60% | 100% | 100% | 100% |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.3 | ×1.5 | ×1.5 |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Bird Resistance, Continuous Harvest, Genetic Stability, Growth Speed, Market Value, Recombination Tendency, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Acidity, Aroma, Sweetness
- **No direct game effect yet from template loci:** Fruit Gloss, Healing, Nutrition, Processing Bonus
- **Traditional reach from the default founders:** ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: none of the six reference traits; template-present (no introduction needed): ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance).
- **Favorable natural mutation rules:** `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:Festival_EggFestival_Pierre → `special`.
- **Favorable named-founder routes:** wild:BirdResistance=20%; wild:ContinuousHarvest=400%; special:BirdResistance=20%; special:ContinuousHarvest=400%.


#### Melon (甜瓜) — `melon`

| Field | Value |
| --- | --- |
| Names | Melon / 甜瓜 |
| Species ID | `StardewGenetics.Base.species.crop.melon` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)479, (O)StardewGenetics.Base_Seedling_melon |
| Harvest IDs | (O)254 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_melon |
| Plant-role IDs | 479, StardewGenetics.Base_Seedling_melon |
| Vanilla seasons | Summer |
| Vanilla maturity / regrowth | 12 d mature (1+2+3+3+3); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `GrowthRate` = a/a; `Heat` = T/T; `Nutrition` = e/e; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `GrowthRate` {A, a}; `Heat` {T, t}; `Nutrition` {E, e}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Healing, Cold Tolerance, Bird Resistance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `Aroma` {Ar 31%/ar 69%}; `GrowthRate` {A 12%/a 88%}; `Heat` {T 100%/t 0%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32.5%/sw 67.5%}; `Yield` {B 15.5%/b 84.5%}. Favorable-copy distributions (target loci): Heat Tolerance T copies [0:0%/1:0%/2:100%].
- `commercial`: allele distribution: 7 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 100%/t 0%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Heat Tolerance T copies [0:0%/1:0%/2:100%].
- `efficiency`: allele distribution: 7 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 30%/a 70%}; `Heat` {T 100%/t 0%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. Favorable-copy distributions (target loci): Heat Tolerance T copies [0:0%/1:0%/2:100%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Heat` (Heat Tolerance) | T, t | if `Heat` T =1 → Heat Resistance = 0.6 (priority 0)<br>if `Heat` T ≥2 → Heat Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | template | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Heat Resistance, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** Nutrition
- **Traditional reach from the default founders:** HeatTolerance (Heat Tolerance).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): HeatTolerance (Heat Tolerance). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Heat` t→T (stardew.maturity, weight 0.01); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:any → `commercial`; stardew.shop:Joja → `efficiency`.
- **Favorable named-founder routes:** commercial:HeatTolerance=200%; efficiency:HeatTolerance=200%.


#### Tomato (西红柿) — `tomato`

| Field | Value |
| --- | --- |
| Names | Tomato / 西红柿 |
| Species ID | `StardewGenetics.Base.species.crop.tomato` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)480, (O)StardewGenetics.Base_Seedling_tomato |
| Harvest IDs | (O)256 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_tomato |
| Plant-role IDs | 480, StardewGenetics.Base_Seedling_tomato |
| Vanilla seasons | Summer |
| Vanilla maturity / regrowth | 11 d mature (2+2+2+2+3); 4 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Acidity` = Ac/ac; `Aroma` = ar/ar; `ContinuousHarvest` = Ch/Ch; `GrowthRate` = a/a; `RegrowthRate` = r/r; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Acidity` {Ac, ac}; `Aroma` {Ar, ar}; `ContinuousHarvest` {Ch, ch}; `GrowthRate` {A, a}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Spiciness, Market Value, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 26 entries, total weight 100. Allele marginals: `Acidity` {Ac 46%/ac 54%}; `Aroma` {Ar 32%/ar 68%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 16%/a 84%}; `RegrowthRate` {R 14%/r 86%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 16%/b 84%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:72%/1:28%/2:0%].
- `commercial`: allele distribution: 7 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Acidity` {Ac 45%/ac 55%}; `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:81%/1:18%/2:1%].
- `efficiency`: allele distribution: 7 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Acidity` {Ac 45%/ac 55%}; `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 30%/a 70%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:49%/1:42%/2:9%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `Acidity` (Acidity) | Ac, ac | if `Acidity` Ac ≥1 → Acidity = 0.6 (priority 0)<br>if `Acidity` Ac ≥2 → Acidity = 0.9 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Genetic Stability, Growth Speed, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Acidity, Aroma, Sweetness
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:any → `commercial`; stardew.shop:Joja → `efficiency`.
- **Favorable named-founder routes:** commercial:ContinuousHarvest=200%; commercial:RegrowthRate=20%; efficiency:ContinuousHarvest=200%; efficiency:RegrowthRate=60%.


#### Blueberry (蓝莓) — `blueberry`

| Field | Value |
| --- | --- |
| Names | Blueberry / 蓝莓 |
| Species ID | `StardewGenetics.Base.species.crop.blueberry` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)481, (O)StardewGenetics.Base_Seedling_blueberry |
| Harvest IDs | (O)258 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_blueberry |
| Plant-role IDs | 481, StardewGenetics.Base_Seedling_blueberry |
| Vanilla seasons | Summer |
| Vanilla maturity / regrowth | 13 d mature (1+3+3+4+2); 4 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Acidity` = ac/ac; `ContinuousHarvest` = Ch/Ch; `GrowthRate` = a/a; `Heat` = T/T; `Processing` = p/p; `RegrowthRate` = r/r; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Acidity` {Ac, ac}; `ContinuousHarvest` {Ch, ch}; `GrowthRate` {A, a}; `Heat` {T, t}; `Processing` {P, p}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Spiciness, Market Value, Aroma, Nutrition, Healing, Cold Tolerance, Bird Resistance, Drought Tolerance, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Acidity` {Ac 32%/ac 68%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 12%/a 88%}; `Heat` {T 100%/t 0%}; `Processing` {P 12%/p 88%}; `RegrowthRate` {R 14%/r 86%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 16%/b 84%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Heat Tolerance T copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:72%/1:28%/2:0%].
- `commercial`: allele distribution: 8 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Acidity` {Ac 40%/ac 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 100%/t 0%}; `Processing` {P 20%/p 80%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Heat Tolerance T copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:81%/1:18%/2:1%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `Acidity` (Acidity) | Ac, ac | if `Acidity` Ac ≥1 → Acidity = 0.6 (priority 0)<br>if `Acidity` Ac ≥2 → Acidity = 0.9 (priority 1) |
| `Heat` (Heat Tolerance) | T, t | if `Heat` T =1 → Heat Resistance = 0.6 (priority 0)<br>if `Heat` T ≥2 → Heat Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `Processing` (Processing) | P, p | if `Processing` P ≥1 → Processing Bonus = 0.12 (priority 0)<br>if `Processing` P ≥2 → Processing Bonus = 0.25 (priority 1) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | template | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Genetic Stability, Growth Speed, Heat Resistance, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Acidity, Sweetness
- **No direct game effect yet from template loci:** Processing Bonus
- **Traditional reach from the default founders:** HeatTolerance (Heat Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), DroughtTolerance (Drought Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): HeatTolerance (Heat Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Heat` t→T (stardew.maturity, weight 0.01); `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:any → `commercial`.
- **Favorable named-founder routes:** commercial:ContinuousHarvest=200%; commercial:HeatTolerance=200%; commercial:RegrowthRate=20%.


#### Hot Pepper (辣椒) — `hot_pepper`

| Field | Value |
| --- | --- |
| Names | Hot Pepper / 辣椒 |
| Species ID | `StardewGenetics.Base.species.crop.hot_pepper` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)482, (O)StardewGenetics.Base_Seedling_hot_pepper |
| Harvest IDs | (O)260 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_hot_pepper |
| Plant-role IDs | 482, StardewGenetics.Base_Seedling_hot_pepper |
| Vanilla seasons | Summer |
| Vanilla maturity / regrowth | 5 d mature (1+1+1+1+1); 3 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `ContinuousHarvest` = Ch/Ch; `GrowthRate` = a/a; `Heat` = T/T; `RegrowthRate` = r/r; `Spiciness` = Sp/Sp; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `ContinuousHarvest` {Ch, ch}; `GrowthRate` {A, a}; `Heat` {T, t}; `RegrowthRate` {R, r}; `Spiciness` {Sp, sp}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Market Value, Acidity, Aroma, Nutrition, Healing, Cold Tolerance, Bird Resistance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 12%/a 88%}; `Heat` {T 100%/t 0%}; `RegrowthRate` {R 15.5%/r 84.5%}; `Spiciness` {Sp 46%/sp 54%}; `Stability` {S 56%/s 44%}; `Yield` {B 16%/b 84%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Heat Tolerance T copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:69%/1:31%/2:0%].
- `commercial`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 100%/t 0%}; `RegrowthRate` {R 10%/r 90%}; `Spiciness` {Sp 50%/sp 50%}; `Stability` {S 60%/s 40%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Heat Tolerance T copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:81%/1:18%/2:1%].
- `efficiency`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 30%/a 70%}; `Heat` {T 100%/t 0%}; `RegrowthRate` {R 30%/r 70%}; `Spiciness` {Sp 50%/sp 50%}; `Stability` {S 50%/s 50%}; `Yield` {B 30%/b 70%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Heat Tolerance T copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:49%/1:42%/2:9%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `Spiciness` (Spiciness) | Sp, sp | if `Spiciness` Sp ≥1 → Spiciness = 0.6 (priority 0)<br>if `Spiciness` Sp ≥2 → Spiciness = 0.9 (priority 1) |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `Heat` (Heat Tolerance) | T, t | if `Heat` T =1 → Heat Resistance = 0.6 (priority 0)<br>if `Heat` T ≥2 → Heat Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | template | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Genetic Stability, Growth Speed, Heat Resistance, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Spiciness
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** HeatTolerance (Heat Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), DroughtTolerance (Drought Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): HeatTolerance (Heat Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Heat` t→T (stardew.maturity, weight 0.01); `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:any → `commercial`; stardew.shop:Joja → `efficiency`.
- **Favorable named-founder routes:** commercial:ContinuousHarvest=200%; commercial:HeatTolerance=200%; commercial:RegrowthRate=20%; efficiency:ContinuousHarvest=200%; efficiency:HeatTolerance=200%; efficiency:RegrowthRate=60%.


#### Wheat (小麦) — `wheat`

| Field | Value |
| --- | --- |
| Names | Wheat / 小麦 |
| Species ID | `StardewGenetics.Base.species.crop.wheat` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)483, (O)StardewGenetics.Base_Seedling_wheat |
| Harvest IDs | (O)262 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_wheat |
| Plant-role IDs | 483, StardewGenetics.Base_Seedling_wheat |
| Vanilla seasons | Summer, Fall |
| Vanilla maturity / regrowth | 4 d mature (1+1+1+1); none (one-time harvest) |
| Vanilla harvest method | Scythe |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `Drought` = D/d; `GrowthRate` = a/a; `Heat` = T/t; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `Drought` {D, d}; `GrowthRate` {A, a}; `Heat` {T, t}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 30%/ar 70%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 16%/a 84%}; `Heat` {T 50%/t 50%}; `Stability` {S 54%/s 46%}; `Yield` {B 16%/b 84%}. Favorable-copy distributions (target loci): Drought Tolerance D copies [0:24%/1:52%/2:24%]; Heat Tolerance T copies [0:24%/1:52%/2:24%].
- `commercial`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 50%/t 50%}; `Stability` {S 60%/s 40%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Drought Tolerance D copies [0:25%/1:50%/2:25%]; Heat Tolerance T copies [0:25%/1:50%/2:25%].
- `efficiency`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 30%/a 70%}; `Heat` {T 50%/t 50%}; `Stability` {S 50%/s 50%}; `Yield` {B 30%/b 70%}. Favorable-copy distributions (target loci): Drought Tolerance D copies [0:25%/1:50%/2:25%]; Heat Tolerance T copies [0:25%/1:50%/2:25%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Heat` (Heat Tolerance) | T, t | if `Heat` T =1 → Heat Resistance = 0.6 (priority 0)<br>if `Heat` T ≥2 → Heat Resistance = 1 (priority 1) |
| `Drought` (Drought Tolerance) | D, d | if `Drought` D =1 → Drought Resistance = 0.6 (priority 0)<br>if `Drought` D ≥2 → Drought Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | template | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | template | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Drought Resistance, Genetic Stability, Growth Speed, Heat Resistance, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Heat` t→T (stardew.maturity, weight 0.01); `Drought` d→D (stardew.maturity, weight 0.01); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:any → `commercial`; stardew.shop:Joja → `efficiency`.
- **Favorable named-founder routes:** commercial:DroughtTolerance=100%; commercial:HeatTolerance=100%; efficiency:DroughtTolerance=100%; efficiency:HeatTolerance=100%.


#### Radish (萝卜) — `radish`

| Field | Value |
| --- | --- |
| Names | Radish / 萝卜 |
| Species ID | `StardewGenetics.Base.species.crop.radish` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)484, (O)StardewGenetics.Base_Seedling_radish |
| Harvest IDs | (O)264 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_radish |
| Plant-role IDs | 484, StardewGenetics.Base_Seedling_radish |
| Vanilla seasons | Summer |
| Vanilla maturity / regrowth | 6 d mature (2+1+2+1); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `GrowthRate` = a/a; `Nutrition` = e/e; `Spiciness` = Sp/Sp; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `GrowthRate` {A, a}; `Nutrition` {E, e}; `Spiciness` {Sp, sp}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Regrowth Speed, Market Value, Acidity, Aroma, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `GrowthRate` {A 12%/a 88%}; `Nutrition` {E 20%/e 80%}; `Spiciness` {Sp 43%/sp 57%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 30%/sw 70%}; `Yield` {B 15.5%/b 84.5%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `Spiciness` (Spiciness) | Sp, sp | if `Spiciness` Sp ≥1 → Spiciness = 0.6 (priority 0)<br>if `Spiciness` Sp ≥2 → Spiciness = 0.9 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Spiciness, Sweetness
- **No direct game effect yet from template loci:** Nutrition
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Red Cabbage (红叶卷心菜) — `red_cabbage`

| Field | Value |
| --- | --- |
| Names | Red Cabbage / 红叶卷心菜 |
| Species ID | `StardewGenetics.Base.species.crop.red_cabbage` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)485, (O)StardewGenetics.Base_Seedling_red_cabbage |
| Harvest IDs | (O)266 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_red_cabbage |
| Plant-role IDs | 485, StardewGenetics.Base_Seedling_red_cabbage |
| Vanilla seasons | Summer |
| Vanilla maturity / regrowth | 9 d mature (2+1+2+2+2); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `GrowthRate` = a/a; `Heat` = T/T; `MarketValue` = v/v; `Processing` = p/p; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `GrowthRate` {A, a}; `Heat` {T, t}; `MarketValue` {V, v}; `Processing` {P, p}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Drought Tolerance, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 32%/ar 68%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 100%/t 0%}; `MarketValue` {V 12%/v 88%}; `Processing` {P 14%/p 86%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 14%/b 86%}. Favorable-copy distributions (target loci): Heat Tolerance T copies [0:0%/1:0%/2:100%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.35 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Heat` (Heat Tolerance) | T, t | if `Heat` T =1 → Heat Resistance = 0.6 (priority 0)<br>if `Heat` T ≥2 → Heat Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `Processing` (Processing) | P, p | if `Processing` P ≥1 → Processing Bonus = 0.12 (priority 0)<br>if `Processing` P ≥2 → Processing Bonus = 0.25 (priority 1) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | template | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Heat Resistance, Market Value, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** Processing Bonus
- **Traditional reach from the default founders:** HeatTolerance (Heat Tolerance).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): HeatTolerance (Heat Tolerance). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Heat` t→T (stardew.maturity, weight 0.01); the Stability gate still applies.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Starfruit (杨桃) — `starfruit`

| Field | Value |
| --- | --- |
| Names | Starfruit / 杨桃 |
| Species ID | `StardewGenetics.Base.species.crop.starfruit` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)486, (O)StardewGenetics.Base_Seedling_starfruit |
| Harvest IDs | (O)268 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_starfruit |
| Plant-role IDs | 486, StardewGenetics.Base_Seedling_starfruit |
| Vanilla seasons | Summer |
| Vanilla maturity / regrowth | 13 d mature (2+3+2+3+3); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `GrowthRate` = a/a; `Heat` = T/T; `MarketValue` = V/v; `Processing` = p/p; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `GrowthRate` {A, a}; `Heat` {T, t}; `MarketValue` {V, v}; `Processing` {P, p}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Drought Tolerance, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `Aroma` {Ar 28.5%/ar 71.5%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 100%/t 0%}; `MarketValue` {V 15.5%/v 84.5%}; `Processing` {P 16%/p 84%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 30%/sw 70%}; `Yield` {B 11%/b 89%}. Favorable-copy distributions (target loci): Heat Tolerance T copies [0:0%/1:0%/2:100%].
- `desert`: allele distribution: 8 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 20%/a 80%}; `Heat` {T 60%/t 40%}; `MarketValue` {V 30%/v 70%}; `Processing` {P 20%/p 80%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 20%/b 80%}. Favorable-copy distributions (target loci): Heat Tolerance T copies [0:16%/1:48%/2:36%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.35 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Heat` (Heat Tolerance) | T, t | if `Heat` T =1 → Heat Resistance = 0.6 (priority 0)<br>if `Heat` T ≥2 → Heat Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `Processing` (Processing) | P, p | if `Processing` P ≥1 → Processing Bonus = 0.12 (priority 0)<br>if `Processing` P ≥2 → Processing Bonus = 0.25 (priority 1) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | template | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Heat Resistance, Market Value, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** Processing Bonus
- **Traditional reach from the default founders:** HeatTolerance (Heat Tolerance).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): HeatTolerance (Heat Tolerance). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Heat` t→T (stardew.maturity, weight 0.01); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:Sandy → `desert`.
- **Favorable named-founder routes:** desert:HeatTolerance=120%.


#### Pineapple (菠萝) — `pineapple`

| Field | Value |
| --- | --- |
| Names | Pineapple / 菠萝 |
| Species ID | `StardewGenetics.Base.species.crop.pineapple` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)833, (O)StardewGenetics.Base_Seedling_pineapple |
| Harvest IDs | (O)832 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_pineapple |
| Plant-role IDs | 833, StardewGenetics.Base_Seedling_pineapple |
| Vanilla seasons | Summer |
| Vanilla maturity / regrowth | 14 d mature (1+3+3+4+3); 7 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Acidity` = ac/ac; `Aroma` = ar/ar; `ContinuousHarvest` = Ch/Ch; `GrowthRate` = a/a; `Heat` = T/T; `RegrowthRate` = R/r; `Stability` = S/s; `Sweetness` = Sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Acidity` {Ac, ac}; `Aroma` {Ar, ar}; `ContinuousHarvest` {Ch, ch}; `GrowthRate` {A, a}; `Heat` {T, t}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Spiciness, Market Value, Nutrition, Healing, Cold Tolerance, Bird Resistance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `Acidity` {Ac 30%/ac 70%}; `Aroma` {Ar 28.5%/ar 71.5%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 100%/t 0%}; `RegrowthRate` {R 15.5%/r 84.5%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 42.5%/sw 57.5%}; `Yield` {B 16%/b 84%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Heat Tolerance T copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:69%/1:31%/2:0%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `Acidity` (Acidity) | Ac, ac | if `Acidity` Ac ≥1 → Acidity = 0.6 (priority 0)<br>if `Acidity` Ac ≥2 → Acidity = 0.9 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Heat` (Heat Tolerance) | T, t | if `Heat` T =1 → Heat Resistance = 0.6 (priority 0)<br>if `Heat` T ≥2 → Heat Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | template | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Genetic Stability, Growth Speed, Heat Resistance, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Acidity, Aroma, Sweetness
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** HeatTolerance (Heat Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), DroughtTolerance (Drought Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): HeatTolerance (Heat Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Heat` t→T (stardew.maturity, weight 0.01); `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Coffee Bean (咖啡豆) — `coffee_bean`

| Field | Value |
| --- | --- |
| Names | Coffee Bean / 咖啡豆 |
| Species ID | `StardewGenetics.Base.species.crop.coffee_bean` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)433, (O)StardewGenetics.Base_Seedling_coffee_bean |
| Harvest IDs | (O)433 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_coffee_bean |
| Plant-role IDs | 433, StardewGenetics.Base_Seedling_coffee_bean |
| Vanilla seasons | Spring, Summer |
| Vanilla maturity / regrowth | 10 d mature (1+2+2+3+2); 2 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = Ar/ar; `ContinuousHarvest` = Ch/Ch; `Drought` = D/d; `GrowthRate` = a/a; `Heat` = T/t; `RegrowthRate` = r/r; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `ContinuousHarvest` {Ch, ch}; `Drought` {D, d}; `GrowthRate` {A, a}; `Heat` {T, t}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Spiciness, Market Value, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 12%/a 88%}; `Heat` {T 50%/t 50%}; `RegrowthRate` {R 18%/r 82%}; `Stability` {S 58%/s 42%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Drought Tolerance D copies [0:24%/1:52%/2:24%]; Heat Tolerance T copies [0:24%/1:52%/2:24%]; Regrowth Speed R copies [0:68%/1:28%/2:4%].
- `rare`: allele distribution: 7 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 55%/ar 45%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 55%/d 45%}; `GrowthRate` {A 20%/a 80%}; `Heat` {T 55%/t 45%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 60%/s 40%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Drought Tolerance D copies [0:20.25%/1:49.5%/2:30.25%]; Heat Tolerance T copies [0:20.25%/1:49.5%/2:30.25%]; Regrowth Speed R copies [0:49%/1:42%/2:9%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Heat` (Heat Tolerance) | T, t | if `Heat` T =1 → Heat Resistance = 0.6 (priority 0)<br>if `Heat` T ≥2 → Heat Resistance = 1 (priority 1) |
| `Drought` (Drought Tolerance) | D, d | if `Drought` D =1 → Drought Resistance = 0.6 (priority 0)<br>if `Drought` D ≥2 → Drought Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | template | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | template | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Drought Resistance, Genetic Stability, Growth Speed, Heat Resistance, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Heat` t→T (stardew.maturity, weight 0.01); `Drought` d→D (stardew.maturity, weight 0.01); `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:Traveler → `rare`.
- **Favorable named-founder routes:** rare:ContinuousHarvest=200%; rare:DroughtTolerance=110%; rare:HeatTolerance=110%; rare:RegrowthRate=60%.


#### Cactus Fruit (仙人掌果) — `cactus_fruit`

| Field | Value |
| --- | --- |
| Names | Cactus Fruit / 仙人掌果 |
| Species ID | `StardewGenetics.Base.species.crop.cactus_fruit` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)802, (O)StardewGenetics.Base_Seedling_cactus_fruit |
| Harvest IDs | (O)90 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_cactus_fruit |
| Plant-role IDs | 802, StardewGenetics.Base_Seedling_cactus_fruit |
| Vanilla seasons | Spring, Summer, Fall, Winter |
| Vanilla maturity / regrowth | 12 d mature (2+2+2+3+3); 3 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `ContinuousHarvest` = Ch/Ch; `Drought` = D/D; `GrowthRate` = a/a; `Healing` = h/h; `Nutrition` = E/e; `RegrowthRate` = r/r; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `ContinuousHarvest` {Ch, ch}; `Drought` {D, d}; `GrowthRate` {A, a}; `Healing` {H, h}; `Nutrition` {E, e}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Spiciness, Market Value, Acidity, Aroma, Cold Tolerance, Bird Resistance, Heat Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 84%/d 16%}; `GrowthRate` {A 14%/a 86%}; `Healing` {H 18%/h 82%}; `Nutrition` {E 22%/e 78%}; `RegrowthRate` {R 16%/r 84%}; `Stability` {S 58%/s 42%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 12%/b 88%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Drought Tolerance D copies [0:4%/1:24%/2:72%]; Regrowth Speed R copies [0:72%/1:24%/2:4%].
- `wild`: allele distribution: 8 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 80%/d 20%}; `GrowthRate` {A 10%/a 90%}; `Healing` {H 20%/h 80%}; `Nutrition` {E 25%/e 75%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Drought Tolerance D copies [0:4%/1:32%/2:64%]; Regrowth Speed R copies [0:81%/1:18%/2:1%].
- `desert`: allele distribution: 8 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 100%/d 0%}; `GrowthRate` {A 20%/a 80%}; `Healing` {H 15%/h 85%}; `Nutrition` {E 25%/e 75%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 20%/b 80%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Drought Tolerance D copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:81%/1:18%/2:1%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Healing` (Healing) | H, h | if `Healing` H ≥1 → Healing = 1.15 (priority 0)<br>if `Healing` H ≥2 → Healing = 1.3 (priority 1) |
| `Drought` (Drought Tolerance) | D, d | if `Drought` D =1 → Drought Resistance = 0.6 (priority 0)<br>if `Drought` D ≥2 → Drought Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | template | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Drought Resistance, Genetic Stability, Growth Speed, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Sweetness
- **No direct game effect yet from template loci:** Healing, Nutrition
- **Traditional reach from the default founders:** DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Drought` d→D (stardew.maturity, weight 0.01); `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:Sandy → `desert`; stardew.wild:any → `wild` [reserved (ordinary wild-forage runtime closed)].
- **Favorable named-founder routes:** wild:ContinuousHarvest=200%; wild:DroughtTolerance=160%; wild:RegrowthRate=20%; desert:ContinuousHarvest=200%; desert:DroughtTolerance=200%; desert:RegrowthRate=20%.


#### Corn (玉米) — `corn`

| Field | Value |
| --- | --- |
| Names | Corn / 玉米 |
| Species ID | `StardewGenetics.Base.species.crop.corn` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)487, (O)StardewGenetics.Base_Seedling_corn |
| Harvest IDs | (O)270 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_corn |
| Plant-role IDs | 487, StardewGenetics.Base_Seedling_corn |
| Vanilla seasons | Summer, Fall |
| Vanilla maturity / regrowth | 14 d mature (2+3+3+3+3); 4 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `ContinuousHarvest` = Ch/Ch; `Drought` = D/d; `GrowthRate` = a/a; `Heat` = T/t; `RegrowthRate` = r/r; `Stability` = S/s; `Sweetness` = Sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `ContinuousHarvest` {Ch, ch}; `Drought` {D, d}; `GrowthRate` {A, a}; `Heat` {T, t}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Spiciness, Market Value, Acidity, Aroma, Nutrition, Healing, Cold Tolerance, Bird Resistance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 16%/a 84%}; `Heat` {T 50%/t 50%}; `RegrowthRate` {R 14%/r 86%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 42%/sw 58%}; `Yield` {B 12%/b 88%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Drought Tolerance D copies [0:24%/1:52%/2:24%]; Heat Tolerance T copies [0:24%/1:52%/2:24%]; Regrowth Speed R copies [0:72%/1:28%/2:0%].
- `commercial`: allele distribution: 7 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 50%/t 50%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Drought Tolerance D copies [0:25%/1:50%/2:25%]; Heat Tolerance T copies [0:25%/1:50%/2:25%]; Regrowth Speed R copies [0:81%/1:18%/2:1%].
- `efficiency`: allele distribution: 7 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 30%/a 70%}; `Heat` {T 50%/t 50%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Drought Tolerance D copies [0:25%/1:50%/2:25%]; Heat Tolerance T copies [0:25%/1:50%/2:25%]; Regrowth Speed R copies [0:49%/1:42%/2:9%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `Heat` (Heat Tolerance) | T, t | if `Heat` T =1 → Heat Resistance = 0.6 (priority 0)<br>if `Heat` T ≥2 → Heat Resistance = 1 (priority 1) |
| `Drought` (Drought Tolerance) | D, d | if `Drought` D =1 → Drought Resistance = 0.6 (priority 0)<br>if `Drought` D ≥2 → Drought Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | template | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | template | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Drought Resistance, Genetic Stability, Growth Speed, Heat Resistance, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Sweetness
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Heat` t→T (stardew.maturity, weight 0.01); `Drought` d→D (stardew.maturity, weight 0.01); `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:any → `commercial`; stardew.shop:Joja → `efficiency`.
- **Favorable named-founder routes:** commercial:ContinuousHarvest=200%; commercial:DroughtTolerance=100%; commercial:HeatTolerance=100%; commercial:RegrowthRate=20%; efficiency:ContinuousHarvest=200%; efficiency:DroughtTolerance=100%; efficiency:HeatTolerance=100%; efficiency:RegrowthRate=60%.


#### Hops (啤酒花) — `hops`

| Field | Value |
| --- | --- |
| Names | Hops / 啤酒花 |
| Species ID | `StardewGenetics.Base.species.crop.hops` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)302, (O)StardewGenetics.Base_Seedling_hops |
| Harvest IDs | (O)304 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_hops |
| Plant-role IDs | 302, StardewGenetics.Base_Seedling_hops |
| Vanilla seasons | Summer |
| Vanilla maturity / regrowth | 11 d mature (1+1+2+3+4); 1 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = Ar/ar; `ContinuousHarvest` = Ch/Ch; `GrowthRate` = a/a; `Processing` = p/p; `RegrowthRate` = r/r; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `ContinuousHarvest` {Ch, ch}; `GrowthRate` {A, a}; `Processing` {P, p}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Spiciness, Market Value, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 42%/ar 58%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 16%/a 84%}; `Processing` {P 12%/p 88%}; `RegrowthRate` {R 18%/r 82%}; `Stability` {S 54%/s 46%}; `Yield` {B 16%/b 84%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:68%/1:28%/2:4%].
- `commercial`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `Processing` {P 20%/p 80%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:81%/1:18%/2:1%].
- `efficiency`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 30%/a 70%}; `Processing` {P 20%/p 80%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 50%/s 50%}; `Yield` {B 30%/b 70%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:49%/1:42%/2:9%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `Processing` (Processing) | P, p | if `Processing` P ≥1 → Processing Bonus = 0.12 (priority 0)<br>if `Processing` P ≥2 → Processing Bonus = 0.25 (priority 1) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Genetic Stability, Growth Speed, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma
- **No direct game effect yet from template loci:** Processing Bonus
- **Traditional reach from the default founders:** ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:any → `commercial`; stardew.shop:Joja → `efficiency`.
- **Favorable named-founder routes:** commercial:ContinuousHarvest=200%; commercial:RegrowthRate=20%; efficiency:ContinuousHarvest=200%; efficiency:RegrowthRate=60%.


#### Grape (葡萄) — `grape`

| Field | Value |
| --- | --- |
| Names | Grape / 葡萄 |
| Species ID | `StardewGenetics.Base.species.crop.grape` |
| Schema | `StardewGenetics.Base.schema.crop.grape.v1` (v1) |
| Chromosomes (count; lengths) | 3 (1:1600, 2:1600, 3:1600) |
| Ploidy | 3 initial; viable 2–4; fertile 2–4 |
| Seed-role IDs (including seedlings) | (O)301, (O)StardewGenetics.Base_Seedling_grape |
| Harvest IDs | (O)398 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_grape |
| Plant-role IDs | 301, StardewGenetics.Base_Seedling_grape |
| Vanilla seasons | Fall |
| Vanilla maturity / regrowth | 10 d mature (1+1+2+3+3); 3 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Acidity` = Ac/ac/ac; `Aroma` = Ar/ar/ar; `BirdResistance` = br/br/br; `Cold` = C/c/c; `ContinuousHarvest` = Ch/Ch/Ch; `Gloss` = Gl/gl/gl; `GrowthRate` = a/a/a; `MarketValue` = v/v/v; `Processing` = p/p/p; `Recombination` = Rm/rm/rm; `RegrowthRate` = r/r/r; `Stability` = S/s/s; `Sweetness` = Sg/Sg/sg; `Yield` = b/b/b.


**Template loci and available allele sets:** `Acidity` {Ac, ac}; `Aroma` {Ar, ar, Mu}; `BirdResistance` {Br, br}; `Cold` {C, c}; `ContinuousHarvest` {Ch, ch}; `Gloss` {Gl, gl}; `GrowthRate` {A, a}; `MarketValue` {V, v}; `Processing` {P, p}; `Recombination` {Rm, rm}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Sweetness` {Sg, sg}; `Yield` {B, b}.


**Schema loci not in the template:** none.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 27 entries, total weight 100. Allele marginals: `Acidity` {Ac 44%/ac 56%}; `Aroma` {Ar 36%/ar 64%/Mu 0%}; `BirdResistance` {Br 5%/br 95%}; `Cold` {C 37.33%/c 62.67%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 38.67%/gl 61.33%}; `GrowthRate` {A 12%/a 88%}; `MarketValue` {V 12%/v 88%}; `Processing` {P 13.33%/p 86.67%}; `Recombination` {Rm 40%/rm 60%}; `RegrowthRate` {R 16%/r 84%}; `Stability` {S 49.33%/s 50.67%}; `Sweetness` {Sg 45.33%/sg 54.67%}; `Yield` {B 8%/b 92%}. Favorable-copy distributions (target loci): Bird Resistance Br copies [0:86%/1:13%/2:1%/3:0%]; Cold Tolerance C copies [0:24%/1:44%/2:28%/3:4%]; Continuous Harvest Ch copies [0:0%/1:0%/2:0%/3:100%]; Regrowth Speed R copies [0:60%/1:32%/2:8%/3:0%].
- `wild`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Acidity` {Ac 33.33%/ac 66.67%}; `Aroma` {Ar 80%/ar 20%/Mu 0%}; `BirdResistance` {Br 5%/br 95%}; `Cold` {C 33.33%/c 66.67%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 33.33%/gl 66.67%}; `GrowthRate` {A 20%/a 80%}; `MarketValue` {V 0%/v 100%}; `Processing` {P 0%/p 100%}; `Recombination` {Rm 33.33%/rm 66.67%}; `RegrowthRate` {R 0%/r 100%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sg 70%/sg 30%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Bird Resistance Br copies [0:85.74%/1:13.54%/2:0.7125%/3:0.0125%]; Cold Tolerance C copies [0:0%/1:100%/2:0%/3:0%]; Continuous Harvest Ch copies [0:0%/1:0%/2:0%/3:100%]; Regrowth Speed R copies [0:100%/1:0%/2:0%/3:0%].
- `commercial`: allele distribution: 5 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Acidity` {Ac 33.33%/ac 66.67%}; `Aroma` {Ar 33.33%/ar 66.67%/Mu 0%}; `BirdResistance` {Br 5%/br 95%}; `Cold` {C 33.33%/c 66.67%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 33.33%/gl 66.67%}; `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 20%/v 80%}; `Processing` {P 0%/p 100%}; `Recombination` {Rm 33.33%/rm 66.67%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 33.33%/s 66.67%}; `Sweetness` {Sg 66.67%/sg 33.33%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Bird Resistance Br copies [0:85.74%/1:13.54%/2:0.7125%/3:0.0125%]; Cold Tolerance C copies [0:0%/1:100%/2:0%/3:0%]; Continuous Harvest Ch copies [0:0%/1:0%/2:0%/3:100%]; Regrowth Speed R copies [0:72.9%/1:24.3%/2:2.7%/3:0.1%].
- `efficiency`: allele distribution: 5 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Acidity` {Ac 33.33%/ac 66.67%}; `Aroma` {Ar 33.33%/ar 66.67%/Mu 0%}; `BirdResistance` {Br 5%/br 95%}; `Cold` {C 33.33%/c 66.67%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 33.33%/gl 66.67%}; `GrowthRate` {A 30%/a 70%}; `MarketValue` {V 0%/v 100%}; `Processing` {P 20%/p 80%}; `Recombination` {Rm 33.33%/rm 66.67%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 33.33%/s 66.67%}; `Sweetness` {Sg 66.67%/sg 33.33%}; `Yield` {B 30%/b 70%}. Favorable-copy distributions (target loci): Bird Resistance Br copies [0:85.74%/1:13.54%/2:0.7125%/3:0.0125%]; Cold Tolerance C copies [0:0%/1:100%/2:0%/3:0%]; Continuous Harvest Ch copies [0:0%/1:0%/2:0%/3:100%]; Regrowth Speed R copies [0:34.3%/1:44.1%/2:18.9%/3:2.7%].
- `muscat`: allele distribution: 5 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Acidity` {Ac 33.33%/ac 66.67%}; `Aroma` {Ar 45%/ar 53%/Mu 2%}; `BirdResistance` {Br 5%/br 95%}; `Cold` {C 33.33%/c 66.67%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 33.33%/gl 66.67%}; `GrowthRate` {A 0%/a 100%}; `MarketValue` {V 25%/v 75%}; `Processing` {P 20%/p 80%}; `Recombination` {Rm 33.33%/rm 66.67%}; `RegrowthRate` {R 0%/r 100%}; `Stability` {S 33.33%/s 66.67%}; `Sweetness` {Sg 66.67%/sg 33.33%}; `Yield` {B 15%/b 85%}. Favorable-copy distributions (target loci): Bird Resistance Br copies [0:85.74%/1:13.54%/2:0.7125%/3:0.0125%]; Cold Tolerance C copies [0:0%/1:100%/2:0%/3:0%]; Continuous Harvest Ch copies [0:0%/1:0%/2:0%/3:100%]; Regrowth Speed R copies [0:100%/1:0%/2:0%/3:0%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `Sweetness` (Sweetness) | Sg, sg | dosage (Codominance, ChromosomeCopies): Sg=1, sg=0; baseline 0; clamp 0–1; priority 0 |
| `Acidity` (Acidity) | Ac, ac | dosage (Codominance, ChromosomeCopies): Ac=1, ac=0; baseline 0; clamp 0–1; priority 0 |
| `Aroma` (Aroma) | Ar, ar, Mu | dosage (Codominance, ChromosomeCopies): Ar=0.6, Mu=1, ar=0; baseline 0; clamp 0–1; priority 0 |
| `Yield` (Yield) | B, b | dosage (Codominance, ChromosomeCopies): B=1, b=0; baseline 0; clamp 0–1; priority 0 |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.06 (priority 1)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.25 (priority 2)<br>if `GrowthRate` A ≥3 → Growth Speed = 1.75 (priority 3) |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.3 (priority 1)<br>if `RegrowthRate` R ≥3 → Regrowth Speed = 1.5 (priority 2) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `Processing` (Processing) | P, p | if `Processing` P ≥1 → Processing Bonus = 0.12 (priority 0)<br>if `Processing` P ≥2 → Processing Bonus = 0.25 (priority 1)<br>if `Processing` P ≥3 → Processing Bonus = 0.35 (priority 2) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.3 (priority 1)<br>if `MarketValue` V ≥3 → Market Value = 1.5 (priority 2) |
| `Gloss` (Gloss) | Gl, gl | if `Gloss` Gl ≥1 → Fruit Gloss = 0.6 (priority 0)<br>if `Gloss` Gl ≥2 → Fruit Gloss = 0.8 (priority 1)<br>if `Gloss` Gl ≥3 → Fruit Gloss = 0.9 (priority 2) |
| `Recombination` (Recombination) | Rm, rm | if `Recombination` Rm ≥1 → Recombination Tendency = 0.5 (priority 0)<br>if `Recombination` Rm ≥2 → Recombination Tendency = 0.75 (priority 1) |
| `BirdResistance` (Bird Resistance) | Br, br | if `BirdResistance` Br =1 → Bird Resistance = 0.6 (priority 0)<br>if `BirdResistance` Br ≥2 → Bird Resistance = 1 (priority 1) |
| `Cold` (Cold Tolerance) | C, c | dosage (Codominance, ChromosomeCopies): C=1.2, c=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `phenotype` → `StardewGenetics.Base.effect.aroma`: [`Sweetness` Sg + `Aroma` Mu same chromosome copy] add 0.2 (priority 0).
- `phenotype` → `StardewGenetics.Base.effect.processing_bonus`: `Aroma` Mu ≥1 add 0.05 (priority 0).
- `phenotype` → `StardewGenetics.Base.effect.market_value_multiplier`: `Aroma` Mu ≥1 multiply 1.2 (priority 0).
- `segregation` → `recombination_rate`: always add 0.08 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.04 (priority 1).
- `phenotype` → `StardewGenetics.Base.effect.sweetness`: `Yield` B ≥2 multiply 0.85 (priority 0).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | template | 0% | 40% | 80% | 100% | — |
| HeatTolerance (Heat Tolerance) | not registered in Schema | — | — | — | — | — |
| DroughtTolerance (Drought Tolerance) | not registered in Schema | — | — | — | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 0 | 1 | — |
| BirdResistance (Bird Resistance) | template | 0% | 60% | 100% | 100% | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.3 | ×1.5 | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Bird Resistance, Cold Resistance, Continuous Harvest, Genetic Stability, Growth Speed, Market Value, Recombination Tendency, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Acidity, Aroma, Sweetness
- **No direct game effect yet from template loci:** Fruit Gloss, Processing Bonus
- **Traditional reach from the default founders:** ColdTolerance (Cold Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: none of the six reference traits; template-present (no introduction needed): ColdTolerance (Cold Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance).
- **Favorable natural mutation rules:** `Cold` c→C (stardew.maturity, weight 0.01); `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:any → `commercial`; stardew.shop:Festival_NightMarket_MagicBoat_Day3 → `muscat`; stardew.shop:Joja → `efficiency`; stardew.wild:any → `wild` [reserved (ordinary wild-forage runtime closed)].
- **Favorable named-founder routes:** wild:BirdResistance=15%; wild:ColdTolerance=100%; wild:ContinuousHarvest=300%; commercial:BirdResistance=15%; commercial:ColdTolerance=100%; commercial:ContinuousHarvest=300%; commercial:RegrowthRate=30%; efficiency:BirdResistance=15%; efficiency:ColdTolerance=100%; efficiency:ContinuousHarvest=300%; efficiency:RegrowthRate=90%; muscat:BirdResistance=15%; muscat:ColdTolerance=100%; muscat:ContinuousHarvest=300%.


#### Amaranth (苋菜) — `amaranth`

| Field | Value |
| --- | --- |
| Names | Amaranth / 苋菜 |
| Species ID | `StardewGenetics.Base.species.crop.amaranth` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)299, (O)StardewGenetics.Base_Seedling_amaranth |
| Harvest IDs | (O)300 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_amaranth |
| Plant-role IDs | 299, StardewGenetics.Base_Seedling_amaranth |
| Vanilla seasons | Fall |
| Vanilla maturity / regrowth | 7 d mature (1+2+2+2); none (one-time harvest) |
| Vanilla harvest method | Scythe |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `GrowthRate` = a/a; `MarketValue` = v/v; `Nutrition` = e/e; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `GrowthRate` {A, a}; `MarketValue` {V, v}; `Nutrition` {E, e}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Continuous Harvest, Spiciness, Regrowth Speed, Acidity, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `Aroma` {Ar 32.5%/ar 67.5%}; `GrowthRate` {A 12%/a 88%}; `MarketValue` {V 14%/v 86%}; `Nutrition` {E 22%/e 78%}; `Stability` {S 54%/s 46%}; `Yield` {B 15.5%/b 84.5%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.35 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Market Value, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma
- **No direct game effect yet from template loci:** Nutrition
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Eggplant (茄子) — `eggplant`

| Field | Value |
| --- | --- |
| Names | Eggplant / 茄子 |
| Species ID | `StardewGenetics.Base.species.crop.eggplant` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)488, (O)StardewGenetics.Base_Seedling_eggplant |
| Harvest IDs | (O)272 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_eggplant |
| Plant-role IDs | 488, StardewGenetics.Base_Seedling_eggplant |
| Vanilla seasons | Fall |
| Vanilla maturity / regrowth | 5 d mature (1+1+1+1+1); 5 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `ContinuousHarvest` = Ch/Ch; `GrowthRate` = a/a; `MarketValue` = v/v; `Nutrition` = e/e; `RegrowthRate` = r/r; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `ContinuousHarvest` {Ch, ch}; `GrowthRate` {A, a}; `MarketValue` {V, v}; `Nutrition` {E, e}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Spiciness, Acidity, Aroma, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 12%/a 88%}; `MarketValue` {V 14%/v 86%}; `Nutrition` {E 18%/e 82%}; `RegrowthRate` {R 14%/r 86%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 16%/b 84%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:72%/1:28%/2:0%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.35 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Genetic Stability, Growth Speed, Market Value, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Sweetness
- **No direct game effect yet from template loci:** Nutrition
- **Traditional reach from the default founders:** ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Artichoke (洋蓟) — `artichoke`

| Field | Value |
| --- | --- |
| Names | Artichoke / 洋蓟 |
| Species ID | `StardewGenetics.Base.species.crop.artichoke` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)489, (O)StardewGenetics.Base_Seedling_artichoke |
| Harvest IDs | (O)274 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_artichoke |
| Plant-role IDs | 489, StardewGenetics.Base_Seedling_artichoke |
| Vanilla seasons | Fall |
| Vanilla maturity / regrowth | 8 d mature (2+2+1+2+1); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `Cold` = c/c; `GrowthRate` = a/a; `MarketValue` = v/v; `Nutrition` = e/e; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `Cold` {C, c}; `GrowthRate` {A, a}; `MarketValue` {V, v}; `Nutrition` {E, e}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Continuous Harvest, Spiciness, Regrowth Speed, Acidity, Healing, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 30%/ar 70%}; `Cold` {C 48%/c 52%}; `GrowthRate` {A 14%/a 86%}; `MarketValue` {V 10%/v 90%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 54%/s 46%}; `Yield` {B 14%/b 86%}. Favorable-copy distributions (target loci): Cold Tolerance C copies [0:28%/1:48%/2:24%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.35 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Cold` (Cold Tolerance) | C, c | if `Cold` C =1 → Cold Resistance = 0.6 (priority 0)<br>if `Cold` C ≥2 → Cold Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | template | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Cold Resistance, Genetic Stability, Growth Speed, Market Value, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma
- **No direct game effect yet from template loci:** Nutrition
- **Traditional reach from the default founders:** ColdTolerance (Cold Tolerance).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): ColdTolerance (Cold Tolerance). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Cold` c→C (stardew.maturity, weight 0.01); the Stability gate still applies.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Pumpkin (南瓜) — `pumpkin`

| Field | Value |
| --- | --- |
| Names | Pumpkin / 南瓜 |
| Species ID | `StardewGenetics.Base.species.crop.pumpkin` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)490, (O)StardewGenetics.Base_Seedling_pumpkin |
| Harvest IDs | (O)276 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_pumpkin |
| Plant-role IDs | 490, StardewGenetics.Base_Seedling_pumpkin |
| Vanilla seasons | Fall |
| Vanilla maturity / regrowth | 13 d mature (1+2+3+4+3); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `GrowthRate` = a/a; `MarketValue` = v/v; `Processing` = p/p; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `GrowthRate` {A, a}; `MarketValue` {V, v}; `Processing` {P, p}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 32%/ar 68%}; `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 16%/v 84%}; `Processing` {P 12%/p 88%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 14%/b 86%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.
- `commercial`: allele distribution: 7 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 20%/v 80%}; `Processing` {P 20%/p 80%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.
- `efficiency`: allele distribution: 7 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 30%/a 70%}; `MarketValue` {V 10%/v 90%}; `Processing` {P 20%/p 80%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.35 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `Processing` (Processing) | P, p | if `Processing` P ≥1 → Processing Bonus = 0.12 (priority 0)<br>if `Processing` P ≥2 → Processing Bonus = 0.25 (priority 1) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Market Value, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** Processing Bonus
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** stardew.shop:any → `commercial`; stardew.shop:Joja → `efficiency`.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Bok Choy (小白菜) — `bok_choy`

| Field | Value |
| --- | --- |
| Names | Bok Choy / 小白菜 |
| Species ID | `StardewGenetics.Base.species.crop.bok_choy` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)491, (O)StardewGenetics.Base_Seedling_bok_choy |
| Harvest IDs | (O)278 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_bok_choy |
| Plant-role IDs | 491, StardewGenetics.Base_Seedling_bok_choy |
| Vanilla seasons | Fall |
| Vanilla maturity / regrowth | 4 d mature (1+1+1+1); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `Cold` = c/c; `GrowthRate` = a/a; `Nutrition` = e/e; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `Cold` {C, c}; `GrowthRate` {A, a}; `Nutrition` {E, e}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Healing, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 30%/ar 70%}; `Cold` {C 48%/c 52%}; `GrowthRate` {A 14%/a 86%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 30%/sw 70%}; `Yield` {B 12%/b 88%}. Favorable-copy distributions (target loci): Cold Tolerance C copies [0:28%/1:48%/2:24%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Cold` (Cold Tolerance) | C, c | if `Cold` C =1 → Cold Resistance = 0.6 (priority 0)<br>if `Cold` C ≥2 → Cold Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | template | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Cold Resistance, Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** Nutrition
- **Traditional reach from the default founders:** ColdTolerance (Cold Tolerance).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): ColdTolerance (Cold Tolerance). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Cold` c→C (stardew.maturity, weight 0.01); the Stability gate still applies.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Yam (山药) — `yam`

| Field | Value |
| --- | --- |
| Names | Yam / 山药 |
| Species ID | `StardewGenetics.Base.species.crop.yam` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)492, (O)StardewGenetics.Base_Seedling_yam |
| Harvest IDs | (O)280 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_yam |
| Plant-role IDs | 492, StardewGenetics.Base_Seedling_yam |
| Vanilla seasons | Fall |
| Vanilla maturity / regrowth | 10 d mature (1+3+3+3); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `GrowthRate` = a/a; `Healing` = h/h; `Nutrition` = e/e; `Processing` = p/p; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `GrowthRate` {A, a}; `Healing` {H, h}; `Nutrition` {E, e}; `Processing` {P, p}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 30%/ar 70%}; `GrowthRate` {A 10%/a 90%}; `Healing` {H 20%/h 80%}; `Nutrition` {E 18%/e 82%}; `Processing` {P 12%/p 88%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 30%/sw 70%}; `Yield` {B 14%/b 86%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Healing` (Healing) | H, h | if `Healing` H ≥1 → Healing = 1.15 (priority 0)<br>if `Healing` H ≥2 → Healing = 1.3 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `Processing` (Processing) | P, p | if `Processing` P ≥1 → Processing Bonus = 0.12 (priority 0)<br>if `Processing` P ≥2 → Processing Bonus = 0.25 (priority 1) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** Healing, Nutrition, Processing Bonus
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Cranberries (蔓越莓) — `cranberry`

| Field | Value |
| --- | --- |
| Names | Cranberries / 蔓越莓 |
| Species ID | `StardewGenetics.Base.species.crop.cranberry` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)493, (O)StardewGenetics.Base_Seedling_cranberry |
| Harvest IDs | (O)282 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_cranberry |
| Plant-role IDs | 493, StardewGenetics.Base_Seedling_cranberry |
| Vanilla seasons | Fall |
| Vanilla maturity / regrowth | 7 d mature (1+2+1+1+2); 5 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Acidity` = Ac/Ac; `ContinuousHarvest` = Ch/Ch; `GrowthRate` = a/a; `Processing` = p/p; `RegrowthRate` = r/r; `Stability` = S/s; `Yield` = B/b.


**Template loci and available allele sets:** `Acidity` {Ac, ac}; `ContinuousHarvest` {Ch, ch}; `GrowthRate` {A, a}; `Processing` {P, p}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Spiciness, Market Value, Aroma, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Acidity` {Ac 44%/ac 56%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 14%/a 86%}; `Processing` {P 12%/p 88%}; `RegrowthRate` {R 14%/r 86%}; `Stability` {S 54%/s 46%}; `Yield` {B 18%/b 82%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:72%/1:28%/2:0%].
- `commercial`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Acidity` {Ac 40%/ac 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `Processing` {P 20%/p 80%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Yield` {B 10%/b 90%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:81%/1:18%/2:1%].
- `efficiency`: allele distribution: 6 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `Acidity` {Ac 40%/ac 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 30%/a 70%}; `Processing` {P 20%/p 80%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 50%/s 50%}; `Yield` {B 30%/b 70%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:49%/1:42%/2:9%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `Acidity` (Acidity) | Ac, ac | if `Acidity` Ac ≥1 → Acidity = 0.6 (priority 0)<br>if `Acidity` Ac ≥2 → Acidity = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `Processing` (Processing) | P, p | if `Processing` P ≥1 → Processing Bonus = 0.12 (priority 0)<br>if `Processing` P ≥2 → Processing Bonus = 0.25 (priority 1) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Genetic Stability, Growth Speed, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Acidity
- **No direct game effect yet from template loci:** Processing Bonus
- **Traditional reach from the default founders:** ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** stardew.shop:any → `commercial`; stardew.shop:Joja → `efficiency`.
- **Favorable named-founder routes:** commercial:ContinuousHarvest=200%; commercial:RegrowthRate=20%; efficiency:ContinuousHarvest=200%; efficiency:RegrowthRate=60%.


#### Beet (甜菜) — `beet`

| Field | Value |
| --- | --- |
| Names | Beet / 甜菜 |
| Species ID | `StardewGenetics.Base.species.crop.beet` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)494, (O)StardewGenetics.Base_Seedling_beet |
| Harvest IDs | (O)284 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_beet |
| Plant-role IDs | 494, StardewGenetics.Base_Seedling_beet |
| Vanilla seasons | Fall |
| Vanilla maturity / regrowth | 6 d mature (1+1+2+2); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `GrowthRate` = a/a; `MarketValue` = v/v; `Stability` = S/s; `Sweetness` = Sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `GrowthRate` {A, a}; `MarketValue` {V, v}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Acidity, Aroma, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `GrowthRate` {A 12%/a 88%}; `MarketValue` {V 14%/v 86%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 14%/b 86%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.
- `desert`: allele distribution: 5 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `GrowthRate` {A 20%/a 80%}; `MarketValue` {V 30%/v 70%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 20%/b 80%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.35 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Market Value, Yield Bonus
- **Partial/indirect effects from template loci:** Sweetness
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** stardew.shop:Sandy → `desert`.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Ancient Fruit (远古水果) — `ancient_fruit`

| Field | Value |
| --- | --- |
| Names | Ancient Fruit / 远古水果 |
| Species ID | `StardewGenetics.Base.species.crop.ancient_fruit` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)499, (O)StardewGenetics.Base_Seedling_ancient_fruit |
| Harvest IDs | (O)454 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_ancient_fruit |
| Plant-role IDs | 499, StardewGenetics.Base_Seedling_ancient_fruit |
| Vanilla seasons | Spring, Summer, Fall |
| Vanilla maturity / regrowth | 28 d mature (2+7+7+7+5); 7 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `ContinuousHarvest` = Ch/Ch; `GrowthRate` = a/a; `MarketValue` = V/v; `Processing` = p/p; `RegrowthRate` = r/r; `Stability` = S/S; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `ContinuousHarvest` {Ch, ch}; `GrowthRate` {A, a}; `MarketValue` {V, v}; `Processing` {P, p}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Spiciness, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `Aroma` {Ar 31%/ar 69%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 16%/v 84%}; `Processing` {P 14%/p 86%}; `RegrowthRate` {R 13.5%/r 86.5%}; `Stability` {S 100%/s 0%}; `Sweetness` {Sw 32.5%/sw 67.5%}; `Yield` {B 11%/b 89%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:73%/1:27%/2:0%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.35 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `Processing` (Processing) | P, p | if `Processing` P ≥1 → Processing Bonus = 0.12 (priority 0)<br>if `Processing` P ≥2 → Processing Bonus = 0.25 (priority 1) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Genetic Stability, Growth Speed, Market Value, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** Processing Bonus
- **Traditional reach from the default founders:** ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Tulip (郁金香) — `tulip`

| Field | Value |
| --- | --- |
| Names | Tulip / 郁金香 |
| Species ID | `StardewGenetics.Base.species.crop.tulip` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)427, (O)StardewGenetics.Base_Seedling_tulip |
| Harvest IDs | (O)591 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_tulip |
| Plant-role IDs | 427, StardewGenetics.Base_Seedling_tulip |
| Vanilla seasons | Spring |
| Vanilla maturity / regrowth | 6 d mature (1+1+2+2); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `FlowerColor` = F/F; `GrowthRate` = a/a; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `FlowerColor` {F, f}; `GrowthRate` {A, a}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 38%/ar 62%}; `FlowerColor` {F 70%/f 30%}; `GrowthRate` {A 10%/a 90%}; `Stability` {S 56%/s 44%}; `Yield` {B 6%/b 94%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `FlowerColor` (Flower Color) | F, f | if `FlowerColor` F =2 → Flower Color = #FF5000 (priority 0)<br>if `FlowerColor` F =0 → Flower Color = #FFF600 (priority 0)<br>if `FlowerColor` F =1 → Flower Color = #FF9EC1 (priority 0) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Flower Color, Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Blue Jazz (蓝爵) — `blue_jazz`

| Field | Value |
| --- | --- |
| Names | Blue Jazz / 蓝爵 |
| Species ID | `StardewGenetics.Base.species.crop.blue_jazz` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)429, (O)StardewGenetics.Base_Seedling_blue_jazz |
| Harvest IDs | (O)597 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_blue_jazz |
| Plant-role IDs | 429, StardewGenetics.Base_Seedling_blue_jazz |
| Vanilla seasons | Spring |
| Vanilla maturity / regrowth | 7 d mature (1+2+2+2); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `FlowerColor` = F/F; `GrowthRate` = a/a; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `FlowerColor` {F, f}; `GrowthRate` {A, a}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 38%/ar 62%}; `FlowerColor` {F 70%/f 30%}; `GrowthRate` {A 10%/a 90%}; `Stability` {S 56%/s 44%}; `Yield` {B 6%/b 94%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `FlowerColor` (Flower Color) | F, f | if `FlowerColor` F =2 → Flower Color = #237FFF (priority 0)<br>if `FlowerColor` F =0 → Flower Color = #BFE4FF (priority 0)<br>if `FlowerColor` F =1 → Flower Color = #70CFFF (priority 0) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Flower Color, Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Poppy (虞美人) — `poppy`

| Field | Value |
| --- | --- |
| Names | Poppy / 虞美人 |
| Species ID | `StardewGenetics.Base.species.crop.poppy` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)453, (O)StardewGenetics.Base_Seedling_poppy |
| Harvest IDs | (O)376 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_poppy |
| Plant-role IDs | 453, StardewGenetics.Base_Seedling_poppy |
| Vanilla seasons | Summer |
| Vanilla maturity / regrowth | 7 d mature (1+2+2+2); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `FlowerColor` = F/F; `GrowthRate` = a/a; `Healing` = H/h; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `FlowerColor` {F, f}; `GrowthRate` {A, a}; `Healing` {H, h}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Nutrition, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `Aroma` {Ar 30.5%/ar 69.5%}; `FlowerColor` {F 70%/f 30%}; `GrowthRate` {A 10%/a 90%}; `Healing` {H 16%/h 84%}; `Stability` {S 55%/s 45%}; `Yield` {B 8%/b 92%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Healing` (Healing) | H, h | if `Healing` H ≥1 → Healing = 1.15 (priority 0)<br>if `Healing` H ≥2 → Healing = 1.3 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `FlowerColor` (Flower Color) | F, f | if `FlowerColor` F =2 → Flower Color = #DC3232 (priority 0)<br>if `FlowerColor` F =0 → Flower Color = #FEFEFE (priority 0)<br>if `FlowerColor` F =1 → Flower Color = #FFAA00 (priority 0) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Flower Color, Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma
- **No direct game effect yet from template loci:** Healing
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Summer Spangle (夏季亮片) — `summer_spangle`

| Field | Value |
| --- | --- |
| Names | Summer Spangle / 夏季亮片 |
| Species ID | `StardewGenetics.Base.species.crop.summer_spangle` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)455, (O)StardewGenetics.Base_Seedling_summer_spangle |
| Harvest IDs | (O)593 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_summer_spangle |
| Plant-role IDs | 455, StardewGenetics.Base_Seedling_summer_spangle |
| Vanilla seasons | Summer |
| Vanilla maturity / regrowth | 8 d mature (1+2+3+2); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `FlowerColor` = F/F; `GrowthRate` = a/a; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `FlowerColor` {F, f}; `GrowthRate` {A, a}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 38%/ar 62%}; `FlowerColor` {F 70%/f 30%}; `GrowthRate` {A 10%/a 90%}; `Stability` {S 56%/s 44%}; `Yield` {B 6%/b 94%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `FlowerColor` (Flower Color) | F, f | if `FlowerColor` F =2 → Flower Color = #FF00EE (priority 0)<br>if `FlowerColor` F =0 → Flower Color = #FF907A (priority 0)<br>if `FlowerColor` F =1 → Flower Color = #FFD400 (priority 0) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Flower Color, Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Sunflower (向日葵) — `sunflower`

| Field | Value |
| --- | --- |
| Names | Sunflower / 向日葵 |
| Species ID | `StardewGenetics.Base.species.crop.sunflower` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)431, (O)StardewGenetics.Base_Seedling_sunflower |
| Harvest IDs | (O)421 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_sunflower |
| Plant-role IDs | 431, StardewGenetics.Base_Seedling_sunflower |
| Vanilla seasons | Summer, Fall |
| Vanilla maturity / regrowth | 8 d mature (1+2+3+2); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `FlowerColor` = F/F; `GrowthRate` = a/a; `Processing` = p/p; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `FlowerColor` {F, f}; `GrowthRate` {A, a}; `Processing` {P, p}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 34%/ar 66%}; `FlowerColor` {F 70%/f 30%}; `GrowthRate` {A 10%/a 90%}; `Processing` {P 16%/p 84%}; `Stability` {S 54%/s 46%}; `Yield` {B 8%/b 92%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `Processing` (Processing) | P, p | if `Processing` P ≥1 → Processing Bonus = 0.12 (priority 0)<br>if `Processing` P ≥2 → Processing Bonus = 0.25 (priority 1) |
| `FlowerColor` (Flower Color) | F, f | if `FlowerColor` F =2 → Flower Color = #FFD400 (priority 0)<br>if `FlowerColor` F =0 → Flower Color = #FFE066 (priority 0)<br>if `FlowerColor` F =1 → Flower Color = #FFB000 (priority 0) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Flower Color, Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma
- **No direct game effect yet from template loci:** Processing Bonus
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Fairy Rose (玫瑰仙子) — `fairy_rose`

| Field | Value |
| --- | --- |
| Names | Fairy Rose / 玫瑰仙子 |
| Species ID | `StardewGenetics.Base.species.crop.fairy_rose` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)425, (O)StardewGenetics.Base_Seedling_fairy_rose |
| Harvest IDs | (O)595 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_fairy_rose |
| Plant-role IDs | 425, StardewGenetics.Base_Seedling_fairy_rose |
| Vanilla seasons | Fall |
| Vanilla maturity / regrowth | 12 d mature (1+4+4+3); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = Ar/ar; `FlowerColor` = F/F; `GrowthRate` = a/a; `Healing` = H/h; `Stability` = S/s.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `FlowerColor` {F, f}; `GrowthRate` {A, a}; `Healing` {H, h}; `Stability` {S, s}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Yield, Sweetness, Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Nutrition, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 42%/ar 58%}; `FlowerColor` {F 70%/f 30%}; `GrowthRate` {A 14%/a 86%}; `Healing` {H 16%/h 84%}; `Stability` {S 54%/s 46%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Healing` (Healing) | H, h | if `Healing` H ≥1 → Healing = 1.15 (priority 0)<br>if `Healing` H ≥2 → Healing = 1.3 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |
| `FlowerColor` (Flower Color) | F, f | if `FlowerColor` F =2 → Flower Color = #BB00FF (priority 0)<br>if `FlowerColor` F =0 → Flower Color = #47E3FF (priority 0)<br>if `FlowerColor` F =1 → Flower Color = #FF7F90 (priority 0) |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Flower Color, Genetic Stability, Growth Speed
- **Partial/indirect effects from template loci:** Aroma
- **No direct game effect yet from template loci:** Healing
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Sweet Gem Berry (宝石甜莓) — `sweet_gem_berry`

| Field | Value |
| --- | --- |
| Names | Sweet Gem Berry / 宝石甜莓 |
| Species ID | `StardewGenetics.Base.species.crop.sweet_gem_berry` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)347, (O)StardewGenetics.Base_Seedling_sweet_gem_berry |
| Harvest IDs | (O)417 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_sweet_gem_berry |
| Plant-role IDs | 347, StardewGenetics.Base_Seedling_sweet_gem_berry |
| Vanilla seasons | Fall |
| Vanilla maturity / regrowth | 24 d mature (2+4+6+6+6); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `GrowthRate` = a/a; `MarketValue` = V/v; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `GrowthRate` {A, a}; `MarketValue` {V, v}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Acidity, Aroma, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 18%/v 82%}; `Stability` {S 55%/s 45%}; `Sweetness` {Sw 42.5%/sw 57.5%}; `Yield` {B 8%/b 92%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.
- `rare`: allele distribution: 5 loci drawn independently per copy; other template loci stay fixed. Allele marginals: `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 40%/v 60%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 65%/sw 35%}; `Yield` {B 10%/b 90%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.35 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Market Value, Yield Bonus
- **Partial/indirect effects from template loci:** Sweetness
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** stardew.shop:Traveler → `rare`.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Fiber (纤维) — `fiber`

| Field | Value |
| --- | --- |
| Names | Fiber / 纤维 |
| Species ID | `StardewGenetics.Base.species.crop.fiber` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)885, (O)StardewGenetics.Base_Seedling_fiber |
| Harvest IDs | (O)771 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_fiber |
| Plant-role IDs | 885, StardewGenetics.Base_Seedling_fiber |
| Vanilla seasons | Spring, Summer, Fall, Winter |
| Vanilla maturity / regrowth | 7 d mature (1+2+2+2); none (one-time harvest) |
| Vanilla harvest method | Scythe |


**Template genotype** (`InitialGenes`, kept in listed copy order): `GrowthRate` = a/a; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `GrowthRate` {A, a}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Aroma, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `GrowthRate` {A 12%/a 88%}; `Stability` {S 56%/s 44%}; `Yield` {B 13.5%/b 86.5%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** none
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Qi Fruit (齐瓜) — `qi_fruit`

| Field | Value |
| --- | --- |
| Names | Qi Fruit / 齐瓜 |
| Species ID | `StardewGenetics.Base.species.crop.qi_fruit` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)890, (O)StardewGenetics.Base_Seedling_qi_fruit |
| Harvest IDs | (O)889 |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_qi_fruit |
| Plant-role IDs | 890, StardewGenetics.Base_Seedling_qi_fruit |
| Vanilla seasons | Spring, Summer, Fall, Winter |
| Vanilla maturity / regrowth | 4 d mature (1+1+1+1); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `GrowthRate` = a/a; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `GrowthRate` {A, a}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Nutrition, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `Aroma` {Ar 28.5%/ar 71.5%}; `GrowthRate` {A 10%/a 90%}; `Stability` {S 56%/s 44%}; `Sweetness` {Sw 27.5%/sw 72.5%}; `Yield` {B 13.5%/b 86.5%}. No reference target locus is carried by the template, so there is no favorable-copy target distribution.


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** none for the six reference traits on this crop.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Carrot (胡萝卜) — `carrot`

| Field | Value |
| --- | --- |
| Names | Carrot / 胡萝卜 |
| Species ID | `StardewGenetics.Base.species.crop.carrot` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)CarrotSeeds, (O)StardewGenetics.Base_Seedling_carrot |
| Harvest IDs | (O)Carrot |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_carrot |
| Plant-role IDs | CarrotSeeds, StardewGenetics.Base_Seedling_carrot |
| Vanilla seasons | Spring |
| Vanilla maturity / regrowth | 3 d mature (1+1+1); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `Cold` = C/c; `Drought` = D/d; `GrowthRate` = a/a; `Nutrition` = e/e; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `Cold` {C, c}; `Drought` {D, d}; `GrowthRate` {A, a}; `Nutrition` {E, e}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Market Value, Acidity, Healing, Bird Resistance, Heat Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 32%/ar 68%}; `Cold` {C 50%/c 50%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 10%/a 90%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 14%/b 86%}. Favorable-copy distributions (target loci): Cold Tolerance C copies [0:24%/1:52%/2:24%]; Drought Tolerance D copies [0:24%/1:52%/2:24%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Cold` (Cold Tolerance) | C, c | if `Cold` C =1 → Cold Resistance = 0.6 (priority 0)<br>if `Cold` C ≥2 → Cold Resistance = 1 (priority 1) |
| `Drought` (Drought Tolerance) | D, d | if `Drought` D =1 → Drought Resistance = 0.6 (priority 0)<br>if `Drought` D ≥2 → Drought Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | template | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | template | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Cold Resistance, Drought Resistance, Genetic Stability, Growth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma, Sweetness
- **No direct game effect yet from template loci:** Nutrition
- **Traditional reach from the default founders:** ColdTolerance (Cold Tolerance), DroughtTolerance (Drought Tolerance).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: HeatTolerance (Heat Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): ColdTolerance (Cold Tolerance), DroughtTolerance (Drought Tolerance). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Cold` c→C (stardew.maturity, weight 0.01); `Drought` d→D (stardew.maturity, weight 0.01); the Stability gate still applies.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Summer Squash (夏季南瓜) — `summer_squash`

| Field | Value |
| --- | --- |
| Names | Summer Squash / 夏季南瓜 |
| Species ID | `StardewGenetics.Base.species.crop.summer_squash` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)StardewGenetics.Base_Seedling_summer_squash, (O)SummerSquashSeeds |
| Harvest IDs | (O)SummerSquash |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_summer_squash |
| Plant-role IDs | StardewGenetics.Base_Seedling_summer_squash, SummerSquashSeeds |
| Vanilla seasons | Summer |
| Vanilla maturity / regrowth | 6 d mature (1+1+1+1+2); 3 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `ContinuousHarvest` = Ch/Ch; `Drought` = D/d; `GrowthRate` = a/a; `Heat` = T/t; `Nutrition` = e/e; `RegrowthRate` = R/r; `Stability` = S/s; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `ContinuousHarvest` {Ch, ch}; `Drought` {D, d}; `GrowthRate` {A, a}; `Heat` {T, t}; `Nutrition` {E, e}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Spiciness, Market Value, Acidity, Aroma, Healing, Cold Tolerance, Bird Resistance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 14%/a 86%}; `Heat` {T 50%/t 50%}; `Nutrition` {E 20%/e 80%}; `RegrowthRate` {R 18%/r 82%}; `Stability` {S 58%/s 42%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 12%/b 88%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Drought Tolerance D copies [0:24%/1:52%/2:24%]; Heat Tolerance T copies [0:24%/1:52%/2:24%]; Regrowth Speed R copies [0:68%/1:28%/2:4%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Heat` (Heat Tolerance) | T, t | if `Heat` T =1 → Heat Resistance = 0.6 (priority 0)<br>if `Heat` T ≥2 → Heat Resistance = 1 (priority 1) |
| `Drought` (Drought Tolerance) | D, d | if `Drought` D =1 → Drought Resistance = 0.6 (priority 0)<br>if `Drought` D ≥2 → Drought Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | template | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | template | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Drought Resistance, Genetic Stability, Growth Speed, Heat Resistance, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Sweetness
- **No direct game effect yet from template loci:** Nutrition
- **Traditional reach from the default founders:** HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Heat` t→T (stardew.maturity, weight 0.01); `Drought` d→D (stardew.maturity, weight 0.01); `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Broccoli (西兰花) — `broccoli`

| Field | Value |
| --- | --- |
| Names | Broccoli / 西兰花 |
| Species ID | `StardewGenetics.Base.species.crop.broccoli` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)BroccoliSeeds, (O)StardewGenetics.Base_Seedling_broccoli |
| Harvest IDs | (O)Broccoli |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_broccoli |
| Plant-role IDs | BroccoliSeeds, StardewGenetics.Base_Seedling_broccoli |
| Vanilla seasons | Fall |
| Vanilla maturity / regrowth | 8 d mature (1+2+2+3); 4 d regrowth |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Aroma` = ar/ar; `ContinuousHarvest` = Ch/Ch; `GrowthRate` = a/a; `Nutrition` = e/e; `RegrowthRate` = r/r; `Stability` = S/s; `Yield` = b/b.


**Template loci and available allele sets:** `Aroma` {Ar, ar}; `ContinuousHarvest` {Ch, ch}; `GrowthRate` {A, a}; `Nutrition` {E, e}; `RegrowthRate` {R, r}; `Stability` {S, s}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Sweetness, Spiciness, Market Value, Acidity, Healing, Cold Tolerance, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 25 entries, total weight 100. Allele marginals: `Aroma` {Ar 32%/ar 68%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 12%/a 88%}; `Nutrition` {E 22%/e 78%}; `RegrowthRate` {R 14%/r 86%}; `Stability` {S 54%/s 46%}; `Yield` {B 14%/b 86%}. Favorable-copy distributions (target loci): Continuous Harvest Ch copies [0:0%/1:0%/2:100%]; Regrowth Speed R copies [0:72%/1:28%/2:0%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `ContinuousHarvest` (Continuous Harvest) | Ch, ch | if `ContinuousHarvest` ch ≥1 → Continuous Harvest = 0 (priority 1)<br>dosage (Codominance, ChromosomeCopies): Ch=1, ch=0; baseline 0; clamp 0–1; priority 0 |
| `RegrowthRate` (Regrowth Speed) | R, r | if `RegrowthRate` R ≥1 → Regrowth Speed = 1.12 (priority 0)<br>if `RegrowthRate` R ≥2 → Regrowth Speed = 1.45 (priority 1) |
| `Aroma` (Aroma) | Ar, ar | if `Aroma` Ar ≥1 → Aroma = 0.6 (priority 0)<br>if `Aroma` Ar ≥2 → Aroma = 0.9 (priority 1) |
| `Nutrition` (Nutrition) | E, e | if `Nutrition` E ≥1 → Nutrition = 1.15 (priority 0)<br>if `Nutrition` E ≥2 → Nutrition = 1.3 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | template | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | template | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Continuous Harvest, Genetic Stability, Growth Speed, Regrowth Speed, Yield Bonus
- **Partial/indirect effects from template loci:** Aroma
- **No direct game effect yet from template loci:** Nutrition
- **Traditional reach from the default founders:** ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `RegrowthRate` r→R (stardew.maturity, weight 0.015); the Stability gate still applies.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


#### Powdermelon (霜瓜) — `powdermelon`

| Field | Value |
| --- | --- |
| Names | Powdermelon / 霜瓜 |
| Species ID | `StardewGenetics.Base.species.crop.powdermelon` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| Chromosomes (count; lengths) | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| Ploidy | 2 initial; viable 2–2; fertile 2–2 |
| Seed-role IDs (including seedlings) | (O)PowdermelonSeeds, (O)StardewGenetics.Base_Seedling_powdermelon |
| Harvest IDs | (O)Powdermelon |
| Complete-gamete IDs | (O)StardewGenetics.Base_Gamete_powdermelon |
| Plant-role IDs | PowdermelonSeeds, StardewGenetics.Base_Seedling_powdermelon |
| Vanilla seasons | Winter |
| Vanilla maturity / regrowth | 7 d mature (1+1+1+2+2); none (one-time harvest) |
| Vanilla harvest method | Grab |


**Template genotype** (`InitialGenes`, kept in listed copy order): `Cold` = C/C; `GrowthRate` = a/a; `MarketValue` = v/v; `Stability` = S/S; `Sweetness` = sw/sw; `Yield` = b/b.


**Template loci and available allele sets:** `Cold` {C, c}; `GrowthRate` {A, a}; `MarketValue` {V, v}; `Stability` {S, s}; `Sweetness` {Sw, sw}; `Yield` {B, b}.


**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** Continuous Harvest, Spiciness, Regrowth Speed, Acidity, Aroma, Nutrition, Healing, Bird Resistance, Heat Tolerance, Drought Tolerance, Processing, Flower Color, Recombination.


##### Founder populations

- Default (`InitialPopulation`): weighted genotypes: 24 entries, total weight 100. Allele marginals: `Cold` {C 100%/c 0%}; `GrowthRate` {A 14%/a 86%}; `MarketValue` {V 11.5%/v 88.5%}; `Stability` {S 100%/s 0%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 15.5%/b 84.5%}. Favorable-copy distributions (target loci): Cold Tolerance C copies [0:0%/1:0%/2:100%].


##### Expression rules for template loci

| Locus | Alleles | Trait / dosage rules |
| --- | --- | --- |
| `GrowthRate` (Growth Speed) | A, a | if `GrowthRate` A ≥1 → Growth Speed = 1.12 (priority 0)<br>if `GrowthRate` A ≥2 → Growth Speed = 1.45 (priority 1) |
| `Yield` (Yield) | B, b | if `Yield` B ≥1 → Yield Bonus = 0.1 (priority 0)<br>if `Yield` B ≥2 → Yield Bonus = 0.4 (priority 1) |
| `Sweetness` (Sweetness) | Sw, sw | if `Sweetness` Sw ≥1 → Sweetness = 0.6 (priority 0)<br>if `Sweetness` Sw ≥2 → Sweetness = 0.9 (priority 1) |
| `MarketValue` (Market Value) | V, v | if `MarketValue` V ≥1 → Market Value = 1.1 (priority 0)<br>if `MarketValue` V ≥2 → Market Value = 1.35 (priority 1) |
| `Cold` (Cold Tolerance) | C, c | if `Cold` C =1 → Cold Resistance = 0.6 (priority 0)<br>if `Cold` C ≥2 → Cold Resistance = 1 (priority 1) |
| `Stability` (Stability) | S, s | dosage (Codominance, ChromosomeCopies): S=1, s=0; baseline 0; clamp 0–1; priority 0 |


**Interactions applying to this crop** (Core applies these to the original genotype snapshot):

- `segregation` → `recombination_rate`: always add 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 add 0.05 (priority 1).


##### Core phenotype by favorable-copy count (reference traits)

| Trait | Locus state | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (Cold Tolerance) | template | 0% | 60% | 100% | — | — |
| HeatTolerance (Heat Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| DroughtTolerance (Drought Tolerance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| ContinuousHarvest (Continuous Harvest) | Schema only (not in template) | 0 | 0 | 1 | — | — |
| BirdResistance (Bird Resistance) | Schema only (not in template) | 0% | 60% | 100% | — | — |
| RegrowthRate (Regrowth Speed) | Schema only (not in template) | ×1 | ×1.12 | ×1.45 | — | — |


These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; "—" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.


##### Integrated effects and acquisition routes

- **Integrated game/Core path effects from template loci:** Cold Resistance, Genetic Stability, Growth Speed, Market Value, Yield Bonus
- **Partial/indirect effects from template loci:** Sweetness
- **No direct game effect yet from template loci:** none
- **Traditional reach from the default founders:** ColdTolerance (Cold Tolerance).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): ColdTolerance (Cold Tolerance). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Favorable natural mutation rules:** `Cold` c→C (stardew.maturity, weight 0.01); the Stability gate still applies.
- **Official founder-source mappings:** none.
- **Favorable named-founder routes:** none with a positive frequency for a reference target locus.


### 6. Breeding planning examples


The six examples use the same crop models, Core phenotypes and official thresholds as the matrices. They are planning sketches, not new rules or guarantees: in-game material eligibility, donor authorization, inventory capacity, fees, research visibility and transaction checks still apply. Prefer the in-game prediction and preview before committing materials or gold.


#### Parsnip (防风草) — `parsnip`


**Reference snapshot:** ploidy 2 (viable/fertile 2–2); native seasons: Spring; vanilla maturity 4 d, regrowth none; template reference loci: none.


##### Multi-season adaptation

- ColdTolerance (Cold Tolerance): Fall, Winter (grow/survive ≥50%: 1 copy; plant ≥75%: 2 copies); Route: engineering only; use an authorized donor (Kale). Lv8 inserts into both fusion gametes; Lv5 replaces chromosome 3 on both sides.
- HeatTolerance (Heat Tolerance): Summer, Fall (grow/survive ≥50%: 1 copy; plant ≥75%: 2 copies); Route: engineering only; use an authorized donor (Melon). Lv8 inserts into both fusion gametes; Lv5 replaces chromosome 3 on both sides.
- **Four-season outlook:** all four seasons have a native or registered/locus-based route, subject to meeting copy thresholds (planting thresholds still need the stated copies).

##### Continuous harvest

- ContinuousHarvest (Continuous Harvest): all 2 copies must be Ch; any ch/missing copy suppresses. Cycle: originally single-harvest; when all copies Ch are expressed, the new period is 4 d without R and 3 d with max R ×1.45 (lower bound 3 d). Route: not in the template or founder pools; engineering only. Use Lv8 single-gene insertion into both fusion gametes with an authorized donor (Green Bean), or Lv5 chromosome replacement on both sides (chromosome 1).

##### Bird resistance

- BirdResistance (Bird Resistance): copies: 1 = 60%, 2+ = 100%; use both copies (≥2) for 100%, not just one.  Route: not in the template or founder pools; engineering only. Use Lv8 single-gene insertion into both fusion gametes with an authorized donor (Potato), or Lv5 chromosome replacement on both sides (chromosome 3).

##### Integrated route and limits

- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Order of work:** fix traits already available from founders first; then introduce missing loci one at a time or in compatible groups, checking the locus set on both fusion gametes. Prefer Lv8 for absent loci when preservation of other loci on the chromosome matters. After fusion, verify viability and complete structure, then self/cross and select for the required copy count; natural mutation alone cannot create an absent locus or Ch/Br alleles. Exact fees, availability and visibility come from the in-game preview.

#### Potato (土豆) — `potato`


**Reference snapshot:** ploidy 2 (viable/fertile 2–2); native seasons: Spring; vanilla maturity 6 d, regrowth none; template reference loci: BirdResistance (Bird Resistance).


##### Multi-season adaptation

- ColdTolerance (Cold Tolerance): Fall, Winter (grow/survive ≥50%: 1 copy; plant ≥75%: 2 copies); Route: engineering only; use an authorized donor (Kale). Lv8 inserts into both fusion gametes; Lv5 replaces chromosome 3 on both sides.
- HeatTolerance (Heat Tolerance): Summer, Fall (grow/survive ≥50%: 1 copy; plant ≥75%: 2 copies); Route: engineering only; use an authorized donor (Melon). Lv8 inserts into both fusion gametes; Lv5 replaces chromosome 3 on both sides.
- **Four-season outlook:** all four seasons have a native or registered/locus-based route, subject to meeting copy thresholds (planting thresholds still need the stated copies).

##### Continuous harvest

- ContinuousHarvest (Continuous Harvest): all 2 copies must be Ch; any ch/missing copy suppresses. Cycle: originally single-harvest; when all copies Ch are expressed, the new period is 6 d without R and 5 d with max R ×1.45 (lower bound 5 d). Route: not in the template or founder pools; engineering only. Use Lv8 single-gene insertion into both fusion gametes with an authorized donor (Green Bean), or Lv5 chromosome replacement on both sides (chromosome 1).

##### Bird resistance

- BirdResistance (Bird Resistance): copies: 1 = 60%, 2+ = 100%; use both copies (≥2) for 100%, not just one.  Route: the template carries it and the default founder pool includes the favorable allele. Select carriers from the default/named pools and self/cross to the required copies; do not expect mutation to create extra copies at an absent locus.

##### Integrated route and limits

- **Traditional reach from the default founders:** BirdResistance (Bird Resistance).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed); template-present (no introduction needed): BirdResistance (Bird Resistance). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Order of work:** fix traits already available from founders first; then introduce missing loci one at a time or in compatible groups, checking the locus set on both fusion gametes. Prefer Lv8 for absent loci when preservation of other loci on the chromosome matters. After fusion, verify viability and complete structure, then self/cross and select for the required copy count; natural mutation alone cannot create an absent locus or Ch/Br alleles. Exact fees, availability and visibility come from the in-game preview.

#### Cauliflower (花椰菜) — `cauliflower`


**Reference snapshot:** ploidy 2 (viable/fertile 2–2); native seasons: Spring; vanilla maturity 12 d, regrowth none; template reference loci: none.


##### Multi-season adaptation

- ColdTolerance (Cold Tolerance): Fall, Winter (grow/survive ≥50%: 1 copy; plant ≥75%: 2 copies); Route: engineering only; use an authorized donor (Kale). Lv8 inserts into both fusion gametes; Lv5 replaces chromosome 3 on both sides.
- HeatTolerance (Heat Tolerance): Summer, Fall (grow/survive ≥50%: 1 copy; plant ≥75%: 2 copies); Route: engineering only; use an authorized donor (Melon). Lv8 inserts into both fusion gametes; Lv5 replaces chromosome 3 on both sides.
- **Four-season outlook:** all four seasons have a native or registered/locus-based route, subject to meeting copy thresholds (planting thresholds still need the stated copies).

##### Continuous harvest

- ContinuousHarvest (Continuous Harvest): all 2 copies must be Ch; any ch/missing copy suppresses. Cycle: originally single-harvest; when all copies Ch are expressed, the new period is 12 d without R and 9 d with max R ×1.45 (lower bound 9 d). Route: not in the template or founder pools; engineering only. Use Lv8 single-gene insertion into both fusion gametes with an authorized donor (Green Bean), or Lv5 chromosome replacement on both sides (chromosome 1).

##### Bird resistance

- BirdResistance (Bird Resistance): copies: 1 = 60%, 2+ = 100%; use both copies (≥2) for 100%, not just one.  Route: not in the template or founder pools; engineering only. Use Lv8 single-gene insertion into both fusion gametes with an authorized donor (Potato), or Lv5 chromosome replacement on both sides (chromosome 3).

##### Integrated route and limits

- **Traditional reach from the default founders:** none of the six reference traits.
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed); template-present (no introduction needed): none. Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Order of work:** fix traits already available from founders first; then introduce missing loci one at a time or in compatible groups, checking the locus set on both fusion gametes. Prefer Lv8 for absent loci when preservation of other loci on the chromosome matters. After fusion, verify viability and complete structure, then self/cross and select for the required copy count; natural mutation alone cannot create an absent locus or Ch/Br alleles. Exact fees, availability and visibility come from the in-game preview.

#### Strawberry (草莓) — `strawberry`


**Reference snapshot:** ploidy 4 (viable/fertile 3–5); native seasons: Spring; vanilla maturity 8 d, regrowth 4 d; template reference loci: ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed).


##### Multi-season adaptation

- ColdTolerance (Cold Tolerance): unavailable — the locus is not registered in this Schema; Lv5/Lv8 cannot add it.
- HeatTolerance (Heat Tolerance): unavailable — the locus is not registered in this Schema; Lv5/Lv8 cannot add it.
- No multi-season extension is available from the native set through current Schema tolerance loci.
- **Four-season outlook:** Summer, Fall, Winter remain unavailable under the current Schema; no Lv5/Lv8 path can add the missing tolerance locus.

##### Continuous harvest

- ContinuousHarvest (Continuous Harvest): all 4 copies must be Ch; any ch/missing copy suppresses. Cycle: when all copies are Ch, native repeat uses base 4 d and R shortens it by max(1, round(days / speed, AwayFromZero)); without full expression it is single-harvest. Route: the template carries it and the default founder pool includes the favorable allele. Select carriers from the default/named pools and self/cross to the required copies; do not expect mutation to create extra copies at an absent locus.

##### Bird resistance

- BirdResistance (Bird Resistance): copies: 1 = 60%, 2+ = 100%; use both copies (≥2) for 100%, not just one.  Route: the template carries it and the default founder pool includes the favorable allele. Select carriers from the default/named pools and self/cross to the required copies; do not expect mutation to create extra copies at an absent locus.

##### Integrated route and limits

- **Traditional reach from the default founders:** ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: none of the six reference traits; template-present (no introduction needed): ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance).
- **Order of work:** fix traits already available from founders first; then introduce missing loci one at a time or in compatible groups, checking the locus set on both fusion gametes. Prefer Lv8 for absent loci when preservation of other loci on the chromosome matters. After fusion, verify viability and complete structure, then self/cross and select for the required copy count; natural mutation alone cannot create an absent locus or Ch/Br alleles. Exact fees, availability and visibility come from the in-game preview.

#### Tomato (西红柿) — `tomato`


**Reference snapshot:** ploidy 2 (viable/fertile 2–2); native seasons: Summer; vanilla maturity 11 d, regrowth 4 d; template reference loci: ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).


##### Multi-season adaptation

- ColdTolerance (Cold Tolerance): Spring, Fall (grow/survive ≥50%: 1 copy; plant ≥75%: 2 copies); Winter (grow/survive ≥75%: 2 copies; plant ≥100%: 2 copies); Route: engineering only; use an authorized donor (Kale). Lv8 inserts into both fusion gametes; Lv5 replaces chromosome 3 on both sides.
- HeatTolerance (Heat Tolerance): does not add a season from this crop's native set under the official matrix, even at full expression.
- **Four-season outlook:** all four seasons have a native or registered/locus-based route, subject to meeting copy thresholds (planting thresholds still need the stated copies).

##### Continuous harvest

- ContinuousHarvest (Continuous Harvest): all 2 copies must be Ch; any ch/missing copy suppresses. Cycle: when all copies are Ch, native repeat uses base 4 d and R shortens it by max(1, round(days / speed, AwayFromZero)); without full expression it is single-harvest. Route: the template carries it and the default founder pool includes the favorable allele. Select carriers from the default/named pools and self/cross to the required copies; do not expect mutation to create extra copies at an absent locus.

##### Bird resistance

- BirdResistance (Bird Resistance): copies: 1 = 60%, 2+ = 100%; use both copies (≥2) for 100%, not just one.  Route: not in the template or founder pools; engineering only. Use Lv8 single-gene insertion into both fusion gametes with an authorized donor (Potato), or Lv5 chromosome replacement on both sides (chromosome 3).

##### Integrated route and limits

- **Traditional reach from the default founders:** ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: ColdTolerance (Cold Tolerance), HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance), BirdResistance (Bird Resistance); template-present (no introduction needed): ContinuousHarvest (Continuous Harvest), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** none of the six reference traits.
- **Order of work:** fix traits already available from founders first; then introduce missing loci one at a time or in compatible groups, checking the locus set on both fusion gametes. Prefer Lv8 for absent loci when preservation of other loci on the chromosome matters. After fusion, verify viability and complete structure, then self/cross and select for the required copy count; natural mutation alone cannot create an absent locus or Ch/Br alleles. Exact fees, availability and visibility come from the in-game preview.

#### Grape (葡萄) — `grape`


**Reference snapshot:** ploidy 3 (viable/fertile 2–4); native seasons: Fall; vanilla maturity 10 d, regrowth 3 d; template reference loci: ColdTolerance (Cold Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed).


##### Multi-season adaptation

- ColdTolerance (Cold Tolerance): Spring, Winter (grow/survive ≥50%: 2 copies; plant ≥75%: 2 copies); Route: the template/founders can supply it; self/cross and select at least the needed copy count.
- HeatTolerance (Heat Tolerance): unavailable — the locus is not registered in this Schema; Lv5/Lv8 cannot add it.
- **Four-season outlook:** Summer remains unavailable under the current Schema; no Lv5/Lv8 path can add the missing tolerance locus.

##### Continuous harvest

- ContinuousHarvest (Continuous Harvest): all 3 copies must be Ch; any ch/missing copy suppresses. Cycle: when all copies are Ch, native repeat uses base 3 d and R shortens it by max(1, round(days / speed, AwayFromZero)); without full expression it is single-harvest. Route: the template carries it and the default founder pool includes the favorable allele. Select carriers from the default/named pools and self/cross to the required copies; do not expect mutation to create extra copies at an absent locus.

##### Bird resistance

- BirdResistance (Bird Resistance): copies: 1 = 60%, 2+ = 100%; use both copies (≥2) for 100%, not just one.  Route: the template carries it and the default founder pool includes the favorable allele. Select carriers from the default/named pools and self/cross to the required copies; do not expect mutation to create extra copies at an absent locus.

##### Integrated route and limits

- **Traditional reach from the default founders:** ColdTolerance (Cold Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed).
- **Lv5/Lv8 engineering range:** new introduction via a compatible donor: none of the six reference traits; template-present (no introduction needed): ColdTolerance (Cold Tolerance), ContinuousHarvest (Continuous Harvest), BirdResistance (Bird Resistance), RegrowthRate (Regrowth Speed). Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.
- **Not available under the current Schema:** HeatTolerance (Heat Tolerance), DroughtTolerance (Drought Tolerance).
- **Order of work:** fix traits already available from founders first; then introduce missing loci one at a time or in compatible groups, checking the locus set on both fusion gametes. Prefer Lv8 for absent loci when preservation of other loci on the chromosome matters. After fusion, verify viability and complete structure, then self/cross and select for the required copy count; natural mutation alone cannot create an absent locus or Ch/Br alleles. Exact fees, availability and visibility come from the in-game preview.

### 7. Generation, dependencies and consistency checks


The generator is an independent .NET console tool under `tools/CropDocs` (targeting the same `net6.0` runtime as Core). It references only the Core project for catalog loading, schema validation and phenotype evaluation; it does not reference the game, SMAPI, Host, Base or third-party assemblies and introduces no runtime mod dependency. It is intentionally outside the solution so normal mod builds and package contents do not change.


**Commands (run from the repository root):**

```powershell
dotnet build tools/CropDocs/CropDocs.csproj -c Release
dotnet run --project tools/CropDocs -c Release --
dotnet run --project tools/CropDocs -c Release -- --check
```


Without `--check`, the tool writes `Docs/Other/Player/CROPS.md` atomically. With `--check`, it generates in memory and compares bytes; it exits 0 only on an exact match and exits 1 on a difference or missing file, without writing. `--output <path>` can target another path (relative to the repository root). Errors are explicit for missing files, invalid JSON, schema/definition mismatches, missing localization/placeholder definitions, unparseable policy, missing vanilla entries or invalid representative genotypes.


**Inputs and computation path:**

- `StardewGenetics.Base/assets/genetics.json` — formal Schemas, species/templates, founder populations, bindings, effects, traits, dosage, mutations, interactions and development rules.
- `StardewGenetics.Base/assets/founder_sources.json` — official source-to-founder-population mappings; wild mappings are marked reserved.
- `StardewGenetics.Base/Gameplay/CropResistanceRules.cs` — official season-extension matrix and drought thresholds, parsed directly from `CropResistanceRules.OfficialPolicy`; no second balance definition is kept by this tool.
- `StardewGenetics.Base/i18n/default.json` and `zh.json` — crop, locus and effect display names in both languages.
- `tools/CropDocs/data/vanilla_crops.json` — compact, deterministic snapshot of the vanilla crops' seasons, `DaysInPhase`, `RegrowDays` and harvest method, decoded from the installed Stardew Valley `1.6.15.24356` `Content/Data/Crops.xnb` (XNB SHA-256 `F8A4479265A9218BADF47D3324BFE6F2BE3F0EDE453CB06DB278CF77721AA4C8`). It carries no genetic rules or names.
- Core `IGeneticsQuery.EvaluatePhenotype` — used for every dose/ceiling table; representative genotypes are built from the official template by setting the target locus copies, then validated before evaluation.


The same analysis model renders the English section first and the Chinese section second; both have the same table rows, crop order and numeric values. No timestamps, hostnames, absolute paths or random values are included, so repeated runs produce identical bytes. To refresh after a formal genetic asset/policy/localization/game-data change, run generation, then `--check`; review the diff and the automated/real-game status separately.

## 简体中文



### 1. 适用范围、数据来源与三类遗传数据


本参考仅覆盖 **46 种官方常规作物**。数据来自正式遗传内容资产、Core 的定义/Schema/物种模板/始祖群与表型计算、官方作物环境策略源码、官方始祖来源资产、Base 中英文资源，以及由已安装的星露谷物语 1.6.15 作物数据解码出的紧凑快照。生成过程确定：相同输入产生完全相同的文件。


其余 **14** 种官方物种是预留野生模板，不是新增的正式作物。普通野外采集、四季野种（495–498）及混合种子（770）保持原版未管理行为；已有野生遗传绑定保留。合法且未显式配置的第三方常规作物在启动时使用可配置默认作物模板获得独立物种，显式映射优先；本文件不列出这些动态物种，特殊或歧义作物仍可能需要专用内容包。受管理植株的巨型化仍被阻止。不要与冻结的 0.8.x 实现混装。


生成表说明当前规则下理论上可达的范围，不改变平衡、不新增玩法、不发放内容，也不保证随机结果。费用、可见性与当前材料状态以游戏内界面为准。自动化证据仅为验收候选，实机验收另行跟踪。


#### 三类必须区分的遗传数据

| 类型 | 含义 | 用途 |
| --- | --- | --- |
| 物种模板 | 物种默认遗传结构（`InitialGenes`）：配置了哪些位点以及默认等位基因副本。 | 构建默认材料；不是每粒种子的固定基因型。 |
| 始祖群 | 初始材料抽取时使用的实际概率分布：默认 `InitialPopulation` 与命名 `FounderPopulations`。 | 说明新材料中出现携带者/等位基因的频率。命名群体可包含默认池没有的等位基因。 |
| 个体基因型 | 某个具体材料实际携带的等位基因、染色体副本数、稀疏相位与缺失副本。 | 决定该材料的表型、工程合法性与后代；可与模板及始祖分布都不同。 |


Schema 中登记某位点，不等于物种模板携带它；模板含有利等位基因，不等于某粒种子携带它；始祖群中概率为正，也不等于某个材料携带它。因此可达性表将 Schema 登记、模板存在、始祖群存在与具体个体的实际基因型分开。


### 2. 全局遗传规则


#### 染色体与倍性


Schema 定义染色体编号与长度。正常个体记录每条染色体的副本数与倍性。44 种标准 Schema 官方作物的模板为二倍体；草莓为 4 条染色体的四倍体；葡萄为 3 条染色体的三倍体。准确染色体数量/长度及每种作物的合法范围见各作物档案。


**必须使用实际配置的发育规则，不能想当然套用通用窗口。** Core 的一般倍性讨论给出 `max(2, p−1)..p+1` 的外层窗口，但正式物种 `DevelopmentRule` 才是权威规则，且当前更严格：全部标准 Schema 作物的存活/可育倍性**只有 2**，草莓为 **3–5**，葡萄为 **2–4**。超出物种实际存活/可育范围的后代不是正常种子/植株。Schema 登记某位点不会改变该范围。


官方 `RequiredLoci` 列表为空；缺失/额外染色体允许值为零，随机发育失败率为零。即使某条染色体没有可见基因，它也参与副本数校验。


#### 位点、等位基因与基因型


位点由 ID 和固定染色体坐标共同定义。等位基因显式列出并带显性等级；同源副本的同一坐标上存放该位点的等位基因。单个位点的基因型是该位点的等位基因多重集合；在该位点上 `Aa` 与 `aA` 等价。同一条染色体上的多个位点，其顺序与真实副本位置构成相位；仅调换等位基因排列可能改变连锁/重组结果。缺失副本或缺失位点对工程材料是合法状态，但不等同于有利纯合。


工程中间材料可以是稀疏的（只携带部分位点）、不平衡的（各位点副本数不一致），或带有零副本染色体。最终正常子代必须通过物种发育规则，并对它实际携带的位点满足完整结构检查。缺失副本永不会被自动补齐。


#### 显性、隐性与剂量表达


表达规则来自正式资产并由 Core 计算。性状规则按等位基因副本条件匹配并带优先级；同一效果取最高优先级的匹配规则。剂量规则把等位基因值按染色体副本累计，应用基线、上下限与优先级，再与其他规则聚合。规则可能不存在（无效果）、存在但为零，或被阻断；运行时策略只接受有限且未阻断的数值。互作规则可按等位基因条件与同染色体相位执行加、乘或阻断，并从原始基因型快照读取，不递归推断。


遗传数据通常用显性处理标准二倍体性状，并用染色体副本剂量处理多倍体。每种作物的“Core 表型：按有利副本数”表由 Core 用代表基因型计算（0..N 个有利副本，其余副本携带另一等位基因），并包含已配置互作。这些数值是表型上限，不保证每种等位基因组合都可达。


#### 模板、始祖群与个体


对每个物种，模板是固定默认结构。默认始祖群从 `InitialPopulation` 按权重抽取；命名始祖群可以是加权基因型列表，也可以按每个染色体副本独立抽取等位基因的分布。等位基因分布池中每个副本独立抽取，因此某位点的有利副本数服从二项分布；加权基因型池保留其联合基因型条目。具体材料保存抽取后的真实基因型，而不是概率分布。作物档案给出每个始祖池的等位基因边际频率及目标位点的有利副本数分布，不枚举整个基因组的所有组合。


#### 自交、杂交与突变


传统育种使用同物种自交或杂交（包括自然授粉与育种工作台）。它可以重组并固定亲本已有的等位基因，但不能产生亲本没有的位点。普通跨物种组合未开放；经授权的工程供体属于另一条工程路径，不是日常传统育种。


自然突变只发生在配置的成熟触发点，按方向规则改变已有的等位基因副本，不会创建新位点或改变倍性/染色体数。必须先通过稳定性门槛。六个参考性状中，当前正式资产在对应位点存在时为 Cold/Heat/Drought 与 RegrowthRate 配置了有利自然突变方向，ContinuousHarvest 与 BirdResistance 没有自然突变方向。Lv5/Lv8 工程不属于自然突变，供体授权也不会遗传给后代。


#### Lv5 完整配子工程


遗传学 Lv5 的完整配子工作台可从成熟种子/收获物提取完整配子（消耗来源材料），查看/选择/保存完整配子，提取或删除染色体副本，授权供体配子，将供体染色体插入目标配子，并融合两枚已选完整配子，产生必须通过真实结构/存活检查的种子。它不直接编辑种子、植株或收获物，也不提供单位点选择或精准等位基因替换。Lv5 不得用旧单等位基因载体代替。


Lv5 供体必须带有显式 `core.ignore_species_restriction` 权限，操作保持目标的物种身份。要引入目标原本缺失的位点，Lv5 导入整条供体染色体（通常先删除目标该号染色体副本），因此保留染色体副本数，但可能替换/丢失这条染色体副本上的其他位点。参与融合的两枚配子都必须携带完整融合所要求的位点集合；默认严格融合会拒绝仅在单侧出现的位点（`IncompatibleCopies`）。授权供体不等于允许任意跨 Schema 融合。


#### Lv8 配子单基因工程


遗传学 Lv8 仅对配子提供单基因提取（只保留该基因片段）、单基因删除、向目标原本缺失但 Schema 已登记的合法位点或空缺副本插入基因副本、以及按真实副本位置精准替换等位基因。要引入目标缺失的位点，两枚融合配子都必须获得该位点；单侧插入会被严格完整融合拒绝。目标 Schema 未登记的位点不能引入。最终正常子代仍必须通过结构与存活检查。


#### 遗传结构、存活与融合限制

- 完整融合要求两侧位点集合/副本检查一致，并要求子代满足目标物种的发育规则。稀疏或不平衡的中间材料可以保存/编辑，但在补全且存活前不是正常可存活后代。
- 对六个参考位点，档案中的“Core 表型：按有利副本数”表给出定量上限，可达性矩阵给出达到各阈值所需的有利副本数。这些上限以拥有相应等位基因和合法完整结构为前提，不表示已经获得。
- 官方作物档案的存活范围固定；工程结果不可存活时会被正常存活评估拒绝。官方作物没有必需存活位点；缺失可选位点本身属于结构/历史问题，不会仅因此触发必需位点失败。

#### 科研难度与信息可见性

| 难度 | 可见信息 |
| --- | --- |
| 休闲 | 完整遗传信息，包括染色体结构、性状条件、实际基因型、精确预测与评价。 |
| 普通 | 基因型、等位基因、参考信息、显隐性、倍性、家系、精确表型及预测；隐藏染色体结构与性状条件。 |
| 困难 | 物种身份、表型及数值、倍性、家系与用途评价；隐藏基因型与精确预测。 |
| 硬核 | 仅物种身份与定性可观察表型。 |


难度只改变玩家看到的信息，不改变底层基因、概率、阈值或结果。本参考按完整规则知识编写，不覆盖游戏内可见性档位。只读观察与界面查询不会创建知识、写入材料或授予工程权限。


#### 旧载体、旧存档与图鉴数据


旧单等位基因载体仅作为历史材料继续可读，不会被转换成完整配子，也不会被冒充为完整配子；旧空白载体配方不再向新玩家发放。已学配方、旧物品、记录与回执保留。Alpha.5 在读档时使用显式一次性定义迁移；进入当前定义后主动删除的位点不会恢复。无法立即重建的旧图鉴条目连同知识/检测等级原样保留，不猜测、不删除；以后精确观察可解析它们。未知或不一致的旧数据按失败关闭处理。本文件不改变这些兼容规则。


### 3. 抗逆与功能型性状参考


本节数值均由 Core 表型计算与官方作物环境策略源码生成。下面六个参考性状与可达性矩阵及作物档案一致。各作物的剂量表包含仅能通过工程引入的位点，并不表示该位点当前存在或一定能获得。


#### ColdTolerance 与 HeatTolerance


耐寒与耐暑可扩展真实作物的跨季生长/存活与播种。阈值使用未四舍五入原值并包含边界值。原版适宜季节、温室、姜岛、原版室内花盆及其他不限季节环境保持原版；抗性不会绕过土地、地点、占用、特殊作物或第三方独立限制。具有多个原版适宜季节的作物会逐个原版季节检查，任一合法路径满足目标季节即可。


##### 完整四季路径矩阵

| 原版季节 \ 目标季节 | 春 | 夏 | 秋 | 冬 |
| --- | --- | --- | --- | --- |
| 春 | 原版（始终允许） | 耐暑: 生长/存活 ≥50%, 播种 ≥75% | 耐寒或耐暑: 生长/存活 ≥50%, 播种 ≥75% | 耐寒: 生长/存活 ≥50%, 播种 ≥75% |
| 夏 | 耐寒: 生长/存活 ≥50%, 播种 ≥75% | 原版（始终允许） | 耐寒: 生长/存活 ≥50%, 播种 ≥75% | 耐寒: 生长/存活 ≥75%, 播种 ≥100% |
| 秋 | 耐寒或耐暑: 生长/存活 ≥50%, 播种 ≥75% | 耐暑: 生长/存活 ≥50%, 播种 ≥75% | 原版（始终允许） | 耐寒: 生长/存活 ≥50%, 播种 ≥75% |
| 冬 | 耐暑: 生长/存活 ≥50%, 播种 ≥75% | 耐暑: 生长/存活 ≥75%, 播种 ≥100% | 耐暑: 生长/存活 ≥50%, 播种 ≥75% | 原版（始终允许） |


普通跨季扩展（春/秋与夏、春/秋与冬、夏与春/秋）要求**生长/存活 ≥50%**、**播种 ≥75%**。夏冬极端跨季要求**生长/存活 ≥75%**、**播种 100%**。春→秋与秋→春取耐寒和耐暑的较高值（单元格写“耐寒或耐暑”）；二者来自不同位点，因此取实际表达的较高值。上表按单一原版季节列出；多原版季节作物取合法路径并集，任一原版季节满足阈值即可。


阈值包含边界并使用原值：49.9999% 不满足 50% 生长阈值，而 50% 满足。满足生长/存活不代表自动满足播种；特别是标准二倍体单拷贝 60% 可满足部分跨季生长/存活，但不能满足 75% 的跨季播种阈值。具体副本要求见各作物矩阵。


##### Core 表型：按 Schema 与有利副本数

| 性状 | Schema / 倍性 | 0 副本 | 1 副本 | 2 副本 | 3 副本 | 4 副本 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 葡萄 (倍性 3) | 0% | 40% | 80% | 100% | — |
| ColdTolerance (耐寒) | 标准 (倍性 2) | 0% | 60% | 100% | — | — |
| ColdTolerance (耐寒) | 草莓 (倍性 4) | 未登记 | — | — | — | — |
| HeatTolerance (耐暑) | 葡萄 (倍性 3) | 未登记 | — | — | — | — |
| HeatTolerance (耐暑) | 标准 (倍性 2) | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 草莓 (倍性 4) | 未登记 | — | — | — | — |


各位点在不同 Schema 的登记不同：标准 Schema 有 Cold 与 Heat；草莓两者都未登记；葡萄登记 Cold 但没有 Heat。`ColdTolerance`/`HeatTolerance` 是参考名称，正式位点 ID 为 `Cold` 与 `Heat`。


#### DroughtTolerance


耐旱是对连续缺水天数的确定性保护，不是每日概率。官方策略读取当前表达的 Drought 值；低于第一阈值的数值在缺水日仍按原版不生长。实际降雨、洒水器或手动浇水会重置连续缺水计数。保护只调整每日生长使用的水分参数，不写地块湿润、天气或洒水器状态，也不会自行调用生长、收获或成熟。

| 表达值 | 保护 |
| --- | --- |
| < 60% | 0 (原版缺水行为) |
| 60% 至 < 100% | 1 个连续缺水日仍可生长 |
| ≥ 100% | 2 个连续缺水日仍可生长 |


达到规定的连续缺水天数后才提供保护；超过保护天数后恢复原版不生长。连续缺水状态由 Host 私有的 `Crop.modData` 保存（不是 Core 存档字段），不会修改地块或天气。各作物剂量表/矩阵给出对应 Schema 中产生 60% 或 100% 所需的副本数。


##### Core 表型：按 Schema 与有利副本数

| 性状 | Schema / 倍性 | 0 副本 | 1 副本 | 2 副本 | 3 副本 | 4 副本 |
| --- | --- | --- | --- | --- | --- | --- |
| DroughtTolerance (抗旱) | 葡萄 (倍性 3) | 未登记 | — | — | — | — |
| DroughtTolerance (抗旱) | 标准 (倍性 2) | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 草莓 (倍性 4) | 未登记 | — | — | — | — |


#### ContinuousHarvest


持续收获是全应有副本隐性条件。真实染色体结构上每个应有副本都必须携带有利等位基因 `Ch`；任何不利 `ch`、缺失副本、被抑制或剂量不足都会阻止表达。只携带部分 `Ch` 但未完整表达的材料会显示为“携带但未表达”，并按一次性收获处理。不能因为 Schema/模板知道某位点就把缺失副本算作有利纯合。官方 16 种原版重复收获作物的模板均固定为全部副本 `Ch`；原本一次性收获作物的官方模板不含该位点。


只有完整表达才在收获后保留植株。原版重复收获作物采用原版再生天数作为基础周期；原本一次性收获作物改为使用可靠的原版成熟天数。令 `M` 为原版 `DaysInPhase` 总和（不应用遗传初速和肥料二次修正），`lower = max(2, ceil(0.75 × M))`：若存在有效 RegrowthRate 速度，`period = max(lower, ceil(M / speed))`；没有有效速度时候选值保持为 `M`，因此结果是 `M`，而不是把 75% 下限当默认值。成熟数据缺失、负数、全零、求和溢出或结果溢出时回退为一次性收获。未表达时，原版重复收获作物也会在收获后移除。


新周期仅在成功收获后经既有收获事务初始化一次；它不是首次生长修改、不会新增生长阶段，也不会逐日重算。当前官方定义没有该位点的自然突变方向；它只能通过初始模板/始祖材料，或在 Schema 与供体允许时通过工程进入家系。


##### Core 表型：按 Schema 与有利副本数

| 性状 | Schema / 倍性 | 0 副本 | 1 副本 | 2 副本 | 3 副本 | 4 副本 |
| --- | --- | --- | --- | --- | --- | --- |
| ContinuousHarvest (持续收获) | 葡萄 (倍性 3) | 0 | 0 | 0 | 1 | — |
| ContinuousHarvest (持续收获) | 标准 (倍性 2) | 0 | 0 | 1 | — | — |
| ContinuousHarvest (持续收获) | 草莓 (倍性 4) | 0 | 0 | 0 | 0 | 1 |


#### BirdResistance


抗鸟害按有利 `Br` 副本数计算：0 个 = 0% 保护，恰好 1 个 = 60%，2 个及以上 = 100%。只有原版乌鸦已经选中受管理作物、经过稻草人保护检查并准备销毁时才会判定。抗性不会新增乌鸦、重选目标、追加攻击，也不会改变稻草人、未管理作物或该最终分支之外的移除。抵抗成功只取消本次已选中的销毁；抵抗失败/无法确认时使用既有受管理作物移除与生命周期路径。


部分抗性使用绑定存档/材料/地块/日期的独立确定性随机，不扰动 `Game1.random`；0% 不提供保护，100% 免疫。当前官方定义没有该位点的自然突变方向；获取途径为初始模板/始祖材料或授权的工程。各作物表给出准确副本数，以及该位点是在模板、始祖群中，还是只能通过工程引入。


##### Core 表型：按 Schema 与有利副本数

| 性状 | Schema / 倍性 | 0 副本 | 1 副本 | 2 副本 | 3 副本 | 4 副本 |
| --- | --- | --- | --- | --- | --- | --- |
| BirdResistance (抗鸟害) | 葡萄 (倍性 3) | 0% | 60% | 100% | 100% | — |
| BirdResistance (抗鸟害) | 标准 (倍性 2) | 0% | 60% | 100% | — | — |
| BirdResistance (抗鸟害) | 草莓 (倍性 4) | 0% | 60% | 100% | 100% | 100% |


#### RegrowthRate


RegrowthRate 缩短收获后的再生周期，不改变首次生长。对原版重复收获作物，每次成功收获都从原版 `RegrowDays` 计算 `max(1, round(vanillaRegrowDays / speed, AwayFromZero))`；结果只初始化一次，不会跨周期累计，也不会在读档/切换地图时重算。对原本一次性收获的作物，单独 R 没有收获周期效果；只有持续收获完整表达后，R 才作为上述新周期公式中的 `speed` 生效。速度小于等于零、非有限或结果溢出时回退原版周期。


官方作物时间快照中，一次性作物的原版 `RegrowDays` 为 `-1`（显示为无/一次性），其他作物为正的再生天数。下表给出 0..N 个有利副本下的 Core 速度倍率；矩阵与作物档案标明哪些作物原本重复收获，哪些需要同时获得持续收获与 R。


##### Core 表型：按 Schema 与有利副本数

| 性状 | Schema / 倍性 | 0 副本 | 1 副本 | 2 副本 | 3 副本 | 4 副本 |
| --- | --- | --- | --- | --- | --- | --- |
| RegrowthRate (再生速度) | 葡萄 (倍性 3) | ×1 | ×1.12 | ×1.3 | ×1.5 | — |
| RegrowthRate (再生速度) | 标准 (倍性 2) | ×1 | ×1.12 | ×1.45 | — | — |
| RegrowthRate (再生速度) | 草莓 (倍性 4) | ×1 | ×1.12 | ×1.3 | ×1.5 | ×1.5 |


#### 当前版本已接入与未接入的效果


下表是当前 Alpha.5-F 代码状态摘要，不代表实机验收通过。“已接入”表示当前游戏或 Core 突变/分离路径在自动化测试下消费该效果，真实游戏行为仍待验收。“部分接入”表示有限的玩家反馈/偏好路径（品鉴反馈和/或 NPC 偏好匹配），不是直接改变原版数值。“未直接接入”表示该数值只供表型/用途评价及已配置偏好内容使用，尚无直接的原版生命/体力/售价/机器/外观挂钩。

| 效果 | 状态 | 范围与边界 |
| --- | --- | --- |
| 生长速度 | 已接入（自动化候选；实机待验收） | 仅首次生长，不改变再生；原版生长速度从当前作物数据读取，不硬编码。 |
| 再生速度 | 已接入（自动化候选；实机待验收） | 原版再生及原本一次性作物在持续收获完整表达后的再生；每次收获初始化一次。 |
| 额外产量 | 已接入（自动化候选；实机待验收） | 在原版数量之后增加主要收获物；整数部分固定、小数部分一次抽取；普通副产物不放大。 |
| 市场价值 | 已接入（自动化候选；实机待验收） | 物品出售/出货价格路径；种子定价可另行使用繁育价值种子定价策略。 |
| 花色 | 已接入（自动化候选；实机待验收） | 已绑定可染色花卉/作物的颜色与彩色收获输出；不改变彩色物品的遗传信息。 |
| 耐寒 | 已接入（自动化候选；实机待验收） | 按上文影响真实跨季生长/存活、播种或确定性连续缺水保护；不写土壤/天气。 |
| 耐暑 | 已接入（自动化候选；实机待验收） | 按上文影响真实跨季生长/存活、播种或确定性连续缺水保护；不写土壤/天气。 |
| 抗旱 | 已接入（自动化候选；实机待验收） | 按上文影响真实跨季生长/存活、播种或确定性连续缺水保护；不写土壤/天气。 |
| 持续收获 | 已接入（自动化候选；实机待验收） | 所有作物再生的完整表达触发器；原版重复收获作物采用原版再生天数，原本一次性作物采用新周期公式，任一 ch 抑制表达且不进入再生。 |
| 抗鸟害 | 已接入（自动化候选；实机待验收） | 仅最终乌鸦销毁分支；0/60/100% 阈值；不新增乌鸦、重选目标或攻击次数。 |
| 遗传稳定性 | 已接入（自动化候选；实机待验收） | 由 Stability 决定的成熟突变门槛；不会消除分离，也不保证不稳定基因型不会产生不同后代。 |
| 重组倾向 | 已接入（自动化候选；实机待验收） | Core 分离/重组率逻辑；表型展示值，不是 Host 售价或外观挂钩。 |
| 甜度 | 部分/仅间接接入 | 品鉴反馈/记录及已配置 NPC 偏好匹配；无直接的原版生命/体力/售价/机器效果。 |
| 酸度 | 部分/仅间接接入 | 品鉴反馈/记录及已配置 NPC 偏好匹配；无直接的原版生命/体力/售价/机器效果。 |
| 香气 | 部分/仅间接接入 | 品鉴反馈/记录及已配置 NPC 偏好匹配；无直接的原版生命/体力/售价/机器效果。 |
| 辣度 | 部分/仅间接接入 | 品鉴反馈/记录及已配置 NPC 偏好匹配；无直接的原版生命/体力/售价/机器效果。 |
| 营养 | 无直接游戏效果 | 仅表型/用途评价与已配置 NPC 偏好内容；食用生命/体力尚未由本模组倍增。 |
| 恢复 | 无直接游戏效果 | 仅表型/用途评价与已配置 NPC 偏好内容；食用生命/体力尚未由本模组倍增。 |
| 加工加成 | 无直接游戏效果 | 仅表型/用途评价与已配置 NPC 偏好内容；加工运行时（机器时间/产量/价格）仍暂缓。 |
| 果实光泽 | 无直接游戏效果 | 仅表型/用途评价与已配置 NPC 偏好内容；无外观或售价挂钩。 |


### 4. 46 种作物育种可达性分析


每个作物、每个参考性状的表按以下十项回答：(1) 物种模板是否含目标位点；(2) 默认始祖群是否含有利等位基因；(3) 不使用工程或突变时，默认始祖材料的普通自交/杂交能否获得该性状；(4) 当前成熟突变规则能否获得有利等位基因；(5) Lv5 染色体工程能否引入目标位点；(6) Lv8 单基因工程能否引入；(7) 是否存在兼容供体；(8) 理论表型上限是多少；(9) 达到实际游戏效果阈值需要什么条件；(10) 当前 Schema 或遗传结构限制是什么？


**定义。** 默认始祖群指 `InitialPopulation`；命名 `FounderPopulations` 在各作物档案中单独列出。“传统”指模板存在且默认始祖群含有利等位基因，不借助突变或工程。“突变”指当前 `stardew.maturity` 规则可把该位点现有等位基因变为有利等位基因；突变不能创建缺失位点，且仍受稳定性门槛约束。工程列中的“模板已有”表示模板已携带位点，无需引入；“是”表示该级别可引入；“否（Schema）”表示物种 Schema 未登记；“否（无供体）”表示没有官方同 Schema 供体携带有利等位基因。所有工程供体都必须有显式 `core.ignore_species_restriction` 授权，最终正常子代必须通过完整结构与存活检查。


**不得混淆三个层次。** 理论上限（如“全部副本 Ch”或“连续缺水保护 2 天”）是拥有所需等位基因和合法结构时的最大表型。遗传结构合法性指物种 Schema、发育规则以及完整配子/子代结构是否允许该结构。实际可达性指模板/始祖群、突变、传统育种或带真实供体的 Lv5/Lv8 能否产生它。特别地，Schema 已登记位点经常**不在**物种模板中，也**不能**通过传统育种获得；对应行会显示仅工程路径或 Schema 限制。


#### 汇总计数（46 种官方作物）

| 性状 | 模板 | 默认始祖 | 传统 | 突变 | Lv5 新引入 | Lv8 新引入 | 有供体 | Schema 缺失 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 6 | 6 | 6 | 6 | 39 | 39 | 45 | 1 |
| HeatTolerance (耐暑) | 10 | 10 | 10 | 10 | 34 | 34 | 44 | 2 |
| DroughtTolerance (抗旱) | 6 | 6 | 6 | 6 | 38 | 38 | 44 | 2 |
| ContinuousHarvest (持续收获) | 16 | 16 | 16 | 0 | 30 | 30 | 46 | 0 |
| BirdResistance (抗鸟害) | 3 | 3 | 3 | 0 | 43 | 43 | 46 | 0 |
| RegrowthRate (再生速度) | 16 | 16 | 16 | 16 | 30 | 30 | 46 | 0 |


#### ColdTolerance (耐寒)


##### 可达性判定矩阵

| 作物 | 模板 | 默认始祖 | 传统 | 突变 | Lv5 | Lv8 | 兼容供体 | 理论上限 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 防风草 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 青豆 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 花椰菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 土豆 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 大蒜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 未碾米 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 芋头 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 甘蓝菜 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 洋蓟（同 Schema） | 100% 抗性 |
| 大黄 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 草莓 | 否 | 否 | 否 | 否（位点缺失） | 否（Schema） | 否（Schema） | 无 | —（未登记） |
| 甜瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 西红柿 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 蓝莓 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 辣椒 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 小麦 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 萝卜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 红叶卷心菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 杨桃 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 菠萝 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 咖啡豆 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 仙人掌果 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 玉米 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 啤酒花 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 葡萄 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 自身（葡萄；同物种/Schema） | 100% 抗性 |
| 苋菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 茄子 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 洋蓟 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 南瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 小白菜 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 山药 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 蔓越莓 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 甜菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 远古水果 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 郁金香 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 蓝爵 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 虞美人 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 夏季亮片 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 向日葵 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 玫瑰仙子 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 宝石甜莓 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 纤维 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 齐瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 胡萝卜 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 夏季南瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 西兰花 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甘蓝菜（同 Schema） | 100% 抗性 |
| 霜瓜 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 甘蓝菜（同 Schema） | 100% 抗性 |


##### 游戏效果阈值与结构限制

| 作物 | 阈值与所需副本 | Schema / 遗传结构限制 |
| --- | --- | --- |
| 防风草 | 工程引入后：秋、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 青豆 | 工程引入后：秋、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 花椰菜 | 工程引入后：秋、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 土豆 | 工程引入后：秋、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：抗鸟害）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 大蒜 | 工程引入后：秋、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 未碾米 | 工程引入后：秋、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 芋头 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 冬：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 甘蓝菜 | 秋、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 大黄 | 工程引入后：秋、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 草莓 | 不可用：该位点未在当前 Schema 登记。 | 位点 `Cold` 未在 `StardewGenetics.Base.schema.crop.strawberry.v1` 登记。Lv5/Lv8 不能引入，且不允许跨 Schema 融合；需另行批准修改 Schema/模板。 |
| 甜瓜 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 冬：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 西红柿 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 冬：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蓝莓 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 冬：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 辣椒 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 冬：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 小麦 | 工程引入后：春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 萝卜 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 冬：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 红叶卷心菜 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 冬：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 杨桃 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 冬：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 菠萝 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 冬：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 咖啡豆 | 工程引入后：秋、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 仙人掌果 | 工程引入后：按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 玉米 | 工程引入后：春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 啤酒花 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 冬：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 葡萄 | 春、冬：生长/存活 ≥50% (2 副本)，播种 ≥75% (2 副本). | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–4）。缺失副本不会自动补齐。 |
| 苋菜 | 工程引入后：春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 茄子 | 工程引入后：春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 洋蓟 | 春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 南瓜 | 工程引入后：春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 小白菜 | 春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 山药 | 工程引入后：春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蔓越莓 | 工程引入后：春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 甜菜 | 工程引入后：春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 远古水果 | 工程引入后：冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 郁金香 | 工程引入后：秋、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蓝爵 | 工程引入后：秋、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 虞美人 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 冬：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 夏季亮片 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 冬：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 向日葵 | 工程引入后：春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 玫瑰仙子 | 工程引入后：春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 宝石甜莓 | 工程引入后：春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 纤维 | 工程引入后：按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 齐瓜 | 工程引入后：按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 胡萝卜 | 秋、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 夏季南瓜 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 冬：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 西兰花 | 工程引入后：春、冬：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 霜瓜 | 按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |


#### HeatTolerance (耐暑)


##### 可达性判定矩阵

| 作物 | 模板 | 默认始祖 | 传统 | 突变 | Lv5 | Lv8 | 兼容供体 | 理论上限 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 防风草 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 青豆 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 花椰菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 土豆 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 大蒜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 未碾米 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 芋头 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 甘蓝菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 大黄 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 草莓 | 否 | 否 | 否 | 否（位点缺失） | 否（Schema） | 否（Schema） | 无 | —（未登记） |
| 甜瓜 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 蓝莓（同 Schema） | 100% 抗性 |
| 西红柿 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 蓝莓 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 甜瓜（同 Schema） | 100% 抗性 |
| 辣椒 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 甜瓜（同 Schema） | 100% 抗性 |
| 小麦 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 甜瓜（同 Schema） | 100% 抗性 |
| 萝卜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 红叶卷心菜 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 甜瓜（同 Schema） | 100% 抗性 |
| 杨桃 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 甜瓜（同 Schema） | 100% 抗性 |
| 菠萝 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 甜瓜（同 Schema） | 100% 抗性 |
| 咖啡豆 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 甜瓜（同 Schema） | 100% 抗性 |
| 仙人掌果 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 玉米 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 甜瓜（同 Schema） | 100% 抗性 |
| 啤酒花 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 葡萄 | 否 | 否 | 否 | 否（位点缺失） | 否（Schema） | 否（Schema） | 无 | —（未登记） |
| 苋菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 茄子 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 洋蓟 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 南瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 小白菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 山药 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 蔓越莓 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 甜菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 远古水果 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 郁金香 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 蓝爵 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 虞美人 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 夏季亮片 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 向日葵 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 玫瑰仙子 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 宝石甜莓 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 纤维 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 齐瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 胡萝卜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 夏季南瓜 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 甜瓜（同 Schema） | 100% 抗性 |
| 西兰花 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |
| 霜瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 甜瓜（同 Schema） | 100% 抗性 |


##### 游戏效果阈值与结构限制

| 作物 | 阈值与所需副本 | Schema / 遗传结构限制 |
| --- | --- | --- |
| 防风草 | 工程引入后：夏、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 青豆 | 工程引入后：夏、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 花椰菜 | 工程引入后：夏、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 土豆 | 工程引入后：夏、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：抗鸟害）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 大蒜 | 工程引入后：夏、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 未碾米 | 工程引入后：夏、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 芋头 | 工程引入后：按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 甘蓝菜 | 工程引入后：夏、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐寒、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 大黄 | 工程引入后：夏、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 草莓 | 不可用：该位点未在当前 Schema 登记。 | 位点 `Heat` 未在 `StardewGenetics.Base.schema.crop.strawberry.v1` 登记。Lv5/Lv8 不能引入，且不允许跨 Schema 融合；需另行批准修改 Schema/模板。 |
| 甜瓜 | 按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 西红柿 | 工程引入后：按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蓝莓 | 按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 辣椒 | 按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 小麦 | 春：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 萝卜 | 工程引入后：按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 红叶卷心菜 | 按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 杨桃 | 按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 菠萝 | 按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 咖啡豆 | 秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 仙人掌果 | 工程引入后：按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 玉米 | 春：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 啤酒花 | 工程引入后：按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 葡萄 | 不可用：该位点未在当前 Schema 登记。 | 位点 `Heat` 未在 `StardewGenetics.Base.schema.crop.grape.v1` 登记。Lv5/Lv8 不能引入，且不允许跨 Schema 融合；需另行批准修改 Schema/模板。 |
| 苋菜 | 工程引入后：春、夏：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 茄子 | 工程引入后：春、夏：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 洋蓟 | 工程引入后：春、夏：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐寒、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 南瓜 | 工程引入后：春、夏：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 小白菜 | 工程引入后：春、夏：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐寒、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 山药 | 工程引入后：春、夏：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蔓越莓 | 工程引入后：春、夏：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 甜菜 | 工程引入后：春、夏：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 远古水果 | 工程引入后：按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 郁金香 | 工程引入后：夏、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蓝爵 | 工程引入后：夏、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 虞美人 | 工程引入后：按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 夏季亮片 | 工程引入后：按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 向日葵 | 工程引入后：春：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 玫瑰仙子 | 工程引入后：春、夏：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 宝石甜莓 | 工程引入后：春、夏：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 纤维 | 工程引入后：按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 齐瓜 | 工程引入后：按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 胡萝卜 | 工程引入后：夏、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐寒、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 夏季南瓜 | 按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 西兰花 | 工程引入后：春、夏：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 霜瓜 | 工程引入后：春、秋：生长/存活 ≥50% (1 副本)，播种 ≥75% (2 副本); 夏：生长/存活 ≥75% (2 副本)，播种 ≥100% (2 副本). | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐寒）。最终子代必须完整且可存活/可育（倍性 2–2）。 |


#### DroughtTolerance (抗旱)


##### 可达性判定矩阵

| 作物 | 模板 | 默认始祖 | 传统 | 突变 | Lv5 | Lv8 | 兼容供体 | 理论上限 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 防风草 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 青豆 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 花椰菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 土豆 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 大蒜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 未碾米 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 芋头 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 甘蓝菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 大黄 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 草莓 | 否 | 否 | 否 | 否（位点缺失） | 否（Schema） | 否（Schema） | 无 | —（未登记） |
| 甜瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 西红柿 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 蓝莓 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 辣椒 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 小麦 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 咖啡豆（同 Schema） | 2 个缺水保护日 |
| 萝卜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 红叶卷心菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 杨桃 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 菠萝 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 咖啡豆 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 小麦（同 Schema） | 2 个缺水保护日 |
| 仙人掌果 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 小麦（同 Schema） | 2 个缺水保护日 |
| 玉米 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 小麦（同 Schema） | 2 个缺水保护日 |
| 啤酒花 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 葡萄 | 否 | 否 | 否 | 否（位点缺失） | 否（Schema） | 否（Schema） | 无 | —（未登记） |
| 苋菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 茄子 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 洋蓟 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 南瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 小白菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 山药 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 蔓越莓 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 甜菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 远古水果 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 郁金香 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 蓝爵 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 虞美人 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 夏季亮片 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 向日葵 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 玫瑰仙子 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 宝石甜莓 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 纤维 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 齐瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 胡萝卜 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 小麦（同 Schema） | 2 个缺水保护日 |
| 夏季南瓜 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 小麦（同 Schema） | 2 个缺水保护日 |
| 西兰花 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |
| 霜瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 小麦（同 Schema） | 2 个缺水保护日 |


##### 游戏效果阈值与结构限制

| 作物 | 阈值与所需副本 | Schema / 遗传结构限制 |
| --- | --- | --- |
| 防风草 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 青豆 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 花椰菜 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 土豆 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 大蒜 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 未碾米 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 芋头 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 甘蓝菜 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 大黄 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 草莓 | 不可用：该位点未在当前 Schema 登记。 | 位点 `Drought` 未在 `StardewGenetics.Base.schema.crop.strawberry.v1` 登记。Lv5/Lv8 不能引入，且不允许跨 Schema 融合；需另行批准修改 Schema/模板。 |
| 甜瓜 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 西红柿 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蓝莓 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：加工、稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 辣椒 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 小麦 | 1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 萝卜 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 红叶卷心菜 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：加工、稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 杨桃 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：加工、稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 菠萝 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 咖啡豆 | 1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 仙人掌果 | 1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 玉米 | 1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 啤酒花 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：加工、稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 葡萄 | 不可用：该位点未在当前 Schema 登记。 | 位点 `Drought` 未在 `StardewGenetics.Base.schema.crop.grape.v1` 登记。Lv5/Lv8 不能引入，且不允许跨 Schema 融合；需另行批准修改 Schema/模板。 |
| 苋菜 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 茄子 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 洋蓟 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 南瓜 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：加工、稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 小白菜 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 山药 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：加工、稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蔓越莓 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：加工、稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 甜菜 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 远古水果 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：加工、稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 郁金香 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蓝爵 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 虞美人 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 夏季亮片 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 向日葵 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：加工、稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 玫瑰仙子 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 宝石甜莓 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 纤维 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 齐瓜 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 胡萝卜 | 1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 夏季南瓜 | 1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 西兰花 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 霜瓜 | 工程引入后：1 个连续缺水日：≥60%（1 副本）; 2 个连续缺水日：≥100%（2 副本）. | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 4 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：稳定性）。最终子代必须完整且可存活/可育（倍性 2–2）。 |


#### ContinuousHarvest (持续收获)


##### 可达性判定矩阵

| 作物 | 模板 | 默认始祖 | 传统 | 突变 | Lv5 | Lv8 | 兼容供体 | 理论上限 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 防风草 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 青豆 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 西红柿（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 花椰菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 土豆 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 大蒜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 未碾米 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 芋头 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 甘蓝菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 大黄 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 草莓 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 自身（草莓；同物种/Schema） | 全部 4 个副本为 Ch（数值 1） |
| 甜瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 西红柿 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 蓝莓 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 辣椒 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 小麦 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 萝卜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 红叶卷心菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 杨桃 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 菠萝 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 咖啡豆 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 仙人掌果 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 玉米 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 啤酒花 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 葡萄 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 自身（葡萄；同物种/Schema） | 全部 3 个副本为 Ch（数值 1） |
| 苋菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 茄子 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 洋蓟 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 南瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 小白菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 山药 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 蔓越莓 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 甜菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 远古水果 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 郁金香 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 蓝爵 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 虞美人 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 夏季亮片 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 向日葵 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 玫瑰仙子 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 宝石甜莓 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 纤维 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 齐瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 胡萝卜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 夏季南瓜 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 西兰花 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |
| 霜瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | 全部 2 个副本为 Ch（数值 1） |


##### 游戏效果阈值与结构限制

| 作物 | 阈值与所需副本 | Schema / 遗传结构限制 |
| --- | --- | --- |
| 防风草 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 4 天；最大 R ×1.45 = 3 天；下限 3 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 青豆 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 3 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 花椰菜 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 12 天；最大 R ×1.45 = 9 天；下限 9 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 土豆 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 6 天；最大 R ×1.45 = 5 天；下限 5 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 大蒜 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 4 天；最大 R ×1.45 = 3 天；下限 3 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、辣度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 未碾米 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 8 天；最大 R ×1.45 = 6 天；下限 6 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 芋头 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 10 天；最大 R ×1.45 = 8 天；下限 8 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 甘蓝菜 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 6 天；最大 R ×1.45 = 5 天；下限 5 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 大黄 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 13 天；最大 R ×1.45 = 10 天；下限 10 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 草莓 | 全部 4 个副本为 Ch；表达时原版重复收获作物采用基础 4 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 3–5）。缺失副本不会自动补齐。 |
| 甜瓜 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 12 天；最大 R ×1.45 = 9 天；下限 9 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 西红柿 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 4 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 蓝莓 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 4 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 辣椒 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 3 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 小麦 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 4 天；最大 R ×1.45 = 3 天；下限 3 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 萝卜 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 6 天；最大 R ×1.45 = 5 天；下限 5 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、辣度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 红叶卷心菜 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 9 天；最大 R ×1.45 = 7 天；下限 7 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 杨桃 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 13 天；最大 R ×1.45 = 10 天；下限 10 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 菠萝 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 7 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 咖啡豆 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 2 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 仙人掌果 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 3 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 玉米 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 4 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 啤酒花 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 1 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 葡萄 | 全部 3 个副本为 Ch；表达时原版重复收获作物采用基础 3 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–4）。缺失副本不会自动补齐。 |
| 苋菜 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 7 天；最大 R ×1.45 = 6 天；下限 6 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 茄子 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 5 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 洋蓟 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 8 天；最大 R ×1.45 = 6 天；下限 6 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 南瓜 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 13 天；最大 R ×1.45 = 10 天；下限 10 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 小白菜 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 4 天；最大 R ×1.45 = 3 天；下限 3 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 山药 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 10 天；最大 R ×1.45 = 8 天；下限 8 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蔓越莓 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 5 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 甜菜 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 6 天；最大 R ×1.45 = 5 天；下限 5 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 远古水果 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 7 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 郁金香 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 6 天；最大 R ×1.45 = 5 天；下限 5 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蓝爵 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 7 天；最大 R ×1.45 = 6 天；下限 6 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 虞美人 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 7 天；最大 R ×1.45 = 6 天；下限 6 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 夏季亮片 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 8 天；最大 R ×1.45 = 6 天；下限 6 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 向日葵 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 8 天；最大 R ×1.45 = 6 天；下限 6 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 玫瑰仙子 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 12 天；最大 R ×1.45 = 9 天；下限 9 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 宝石甜莓 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 24 天；最大 R ×1.45 = 18 天；下限 18 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 纤维 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 7 天；最大 R ×1.45 = 6 天；下限 6 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 齐瓜 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 4 天；最大 R ×1.45 = 3 天；下限 3 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 胡萝卜 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 3 天；最大 R ×1.45 = 3 天；下限 3 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 夏季南瓜 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 3 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 西兰花 | 全部 2 个副本为 Ch；表达时原版重复收获作物采用基础 4 天并受 RegrowthRate 影响；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 霜瓜 | 工程引入后：全部 2 个副本为 Ch。新周期：无 R = 7 天；最大 R ×1.45 = 6 天；下限 6 天。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 1 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：生长速度、甜度、产量）。最终子代必须完整且可存活/可育（倍性 2–2）。 |


#### BirdResistance (抗鸟害)


##### 可达性判定矩阵

| 作物 | 模板 | 默认始祖 | 传统 | 突变 | Lv5 | Lv8 | 兼容供体 | 理论上限 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 防风草 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 青豆 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 花椰菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 土豆 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 自身（土豆；同物种/Schema） | 100% 抗性 |
| 大蒜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 未碾米 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 芋头 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 甘蓝菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 大黄 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 草莓 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 自身（草莓；同物种/Schema） | 100% 抗性 |
| 甜瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 西红柿 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 蓝莓 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 辣椒 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 小麦 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 萝卜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 红叶卷心菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 杨桃 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 菠萝 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 咖啡豆 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 仙人掌果 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 玉米 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 啤酒花 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 葡萄 | 是 | 是 | 是 | 否（无突变规则） | 模板已有 | 模板已有 | 自身（葡萄；同物种/Schema） | 100% 抗性 |
| 苋菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 茄子 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 洋蓟 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 南瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 小白菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 山药 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 蔓越莓 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 甜菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 远古水果 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 郁金香 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 蓝爵 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 虞美人 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 夏季亮片 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 向日葵 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 玫瑰仙子 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 宝石甜莓 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 纤维 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 齐瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 胡萝卜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 夏季南瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 西兰花 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |
| 霜瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 土豆（同 Schema） | 100% 抗性 |


##### 游戏效果阈值与结构限制

| 作物 | 阈值与所需副本 | Schema / 遗传结构限制 |
| --- | --- | --- |
| 防风草 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 青豆 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 花椰菜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 土豆 | 1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 大蒜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 未碾米 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 芋头 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 甘蓝菜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐寒、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 大黄 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 草莓 | 1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 3–5）。缺失副本不会自动补齐。 |
| 甜瓜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 西红柿 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蓝莓 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 辣椒 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 小麦 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 萝卜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 红叶卷心菜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 杨桃 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 菠萝 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 咖啡豆 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 仙人掌果 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 玉米 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 啤酒花 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 葡萄 | 1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–4）。缺失副本不会自动补齐。 |
| 苋菜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 茄子 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 洋蓟 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐寒、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 南瓜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 小白菜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐寒、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 山药 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蔓越莓 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 甜菜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 远古水果 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 郁金香 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蓝爵 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 虞美人 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 夏季亮片 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 向日葵 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 玫瑰仙子 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：恢复）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 宝石甜莓 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 纤维 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 齐瓜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 胡萝卜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐寒、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 夏季南瓜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐暑、营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 西兰花 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：营养）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 霜瓜 | 工程引入后：1 副本 = 60%；2+ 副本 = 100%；达到 60%/100% 所需最少副本数 = 1/2。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 3 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：耐寒）。最终子代必须完整且可存活/可育（倍性 2–2）。 |


#### RegrowthRate (再生速度)


##### 可达性判定矩阵

| 作物 | 模板 | 默认始祖 | 传统 | 突变 | Lv5 | Lv8 | 兼容供体 | 理论上限 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 防风草 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 青豆 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 西红柿（同 Schema） | ×1.45 |
| 花椰菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 土豆 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 大蒜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 未碾米 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 芋头 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 甘蓝菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 大黄 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 草莓 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 自身（草莓；同物种/Schema） | ×1.5 |
| 甜瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 西红柿 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 青豆（同 Schema） | ×1.45 |
| 蓝莓 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 青豆（同 Schema） | ×1.45 |
| 辣椒 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 青豆（同 Schema） | ×1.45 |
| 小麦 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 萝卜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 红叶卷心菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 杨桃 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 菠萝 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 青豆（同 Schema） | ×1.45 |
| 咖啡豆 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 青豆（同 Schema） | ×1.45 |
| 仙人掌果 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 青豆（同 Schema） | ×1.45 |
| 玉米 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 青豆（同 Schema） | ×1.45 |
| 啤酒花 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 青豆（同 Schema） | ×1.45 |
| 葡萄 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 自身（葡萄；同物种/Schema） | ×1.5 |
| 苋菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 茄子 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 青豆（同 Schema） | ×1.45 |
| 洋蓟 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 南瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 小白菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 山药 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 蔓越莓 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 青豆（同 Schema） | ×1.45 |
| 甜菜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 远古水果 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 青豆（同 Schema） | ×1.45 |
| 郁金香 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 蓝爵 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 虞美人 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 夏季亮片 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 向日葵 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 玫瑰仙子 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 宝石甜莓 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 纤维 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 齐瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 胡萝卜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |
| 夏季南瓜 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 青豆（同 Schema） | ×1.45 |
| 西兰花 | 是 | 是 | 是 | 是 | 模板已有 | 模板已有 | 青豆（同 Schema） | ×1.45 |
| 霜瓜 | 否 | 否 | 否 | 否（位点缺失） | 是 | 是 | 青豆（同 Schema） | ×1.45 |


##### 游戏效果阈值与结构限制

| 作物 | 阈值与所需副本 | Schema / 遗传结构限制 |
| --- | --- | --- |
| 防风草 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 青豆 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(3 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 花椰菜 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气、市场价值）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 土豆 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 大蒜 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 未碾米 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 芋头 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 甘蓝菜 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 大黄 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：酸度、市场价值）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 草莓 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.3; 3 副本 = ×1.5; 4 副本 = ×1.5. 原版重复收获在 Ch 表达时：周期 = max(1, round(4 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 3–5）。缺失副本不会自动补齐。 |
| 甜瓜 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 西红柿 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(4 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 蓝莓 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(4 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 辣椒 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(3 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 小麦 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 萝卜 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 红叶卷心菜 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气、市场价值）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 杨桃 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气、市场价值）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 菠萝 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(7 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 咖啡豆 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(2 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 仙人掌果 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(3 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 玉米 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(4 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 啤酒花 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(1 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 葡萄 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.3; 3 副本 = ×1.5. 原版重复收获在 Ch 表达时：周期 = max(1, round(3 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–4）。缺失副本不会自动补齐。 |
| 苋菜 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气、市场价值）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 茄子 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(5 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 洋蓟 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气、市场价值）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 南瓜 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气、市场价值）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 小白菜 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 山药 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蔓越莓 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(5 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 甜菜 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：市场价值）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 远古水果 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(7 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 郁金香 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 蓝爵 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 虞美人 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 夏季亮片 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 向日葵 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 玫瑰仙子 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 宝石甜莓 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：市场价值）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 纤维 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上没有其他模板位点）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 齐瓜 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 胡萝卜 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：香气）。最终子代必须完整且可存活/可育（倍性 2–2）。 |
| 夏季南瓜 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(3 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 西兰花 | 0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 原版重复收获在 Ch 表达时：周期 = max(1, round(4 / speed, AwayFromZero))；未表达则不进入再生。 | 模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 2–2）。缺失副本不会自动补齐。 |
| 霜瓜 | 工程引入后：0 副本 = ×1; 1 副本 = ×1.12; 2 副本 = ×1.45. 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。 | 模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 2 号染色体，可能丢失该染色体上的其他位点（该染色体上的其他模板位点：市场价值）。最终子代必须完整且可存活/可育（倍性 2–2）。 |


### 5. 46 种官方作物档案


索引保留此前兼容性清单中的作物名称、种子角色 ID（含实验幼苗）、收获物 ID、完整配子 ID、初始倍性与合法存活范围。下方各档案进一步给出染色体、Schema、原版季节/周期、模板基因型/等位基因、始祖分布、直接表达规则、Core 目标性状剂量、效果接入状态及获取/可达性说明。

| 作物 | 标识 | 种子角色 ID（含幼苗） | 收获物 ID | 配子 ID | 初始倍性 | 合法存活倍性 |
| --- | --- | --- | --- | --- | --- | --- |
| 防风草 | parsnip | (O)472, (O)StardewGenetics.Base_Seedling_parsnip | (O)24 | (O)StardewGenetics.Base_Gamete_parsnip | 2 | 2–2 |
| 青豆 | green_bean | (O)473, (O)StardewGenetics.Base_Seedling_green_bean | (O)188 | (O)StardewGenetics.Base_Gamete_green_bean | 2 | 2–2 |
| 花椰菜 | cauliflower | (O)474, (O)StardewGenetics.Base_Seedling_cauliflower | (O)190 | (O)StardewGenetics.Base_Gamete_cauliflower | 2 | 2–2 |
| 土豆 | potato | (O)475, (O)StardewGenetics.Base_Seedling_potato | (O)192 | (O)StardewGenetics.Base_Gamete_potato | 2 | 2–2 |
| 大蒜 | garlic | (O)476, (O)StardewGenetics.Base_Seedling_garlic | (O)248 | (O)StardewGenetics.Base_Gamete_garlic | 2 | 2–2 |
| 未碾米 | rice | (O)273, (O)StardewGenetics.Base_Seedling_rice | (O)271 | (O)StardewGenetics.Base_Gamete_rice | 2 | 2–2 |
| 芋头 | taro | (O)831, (O)StardewGenetics.Base_Seedling_taro | (O)830 | (O)StardewGenetics.Base_Gamete_taro | 2 | 2–2 |
| 甘蓝菜 | kale | (O)477, (O)StardewGenetics.Base_Seedling_kale | (O)250 | (O)StardewGenetics.Base_Gamete_kale | 2 | 2–2 |
| 大黄 | rhubarb | (O)478, (O)StardewGenetics.Base_Seedling_rhubarb | (O)252 | (O)StardewGenetics.Base_Gamete_rhubarb | 2 | 2–2 |
| 草莓 | strawberry | (O)745, (O)StardewGenetics.Base_Seedling_strawberry | (O)400 | (O)StardewGenetics.Base_Gamete_strawberry | 4 | 3–5 |
| 甜瓜 | melon | (O)479, (O)StardewGenetics.Base_Seedling_melon | (O)254 | (O)StardewGenetics.Base_Gamete_melon | 2 | 2–2 |
| 西红柿 | tomato | (O)480, (O)StardewGenetics.Base_Seedling_tomato | (O)256 | (O)StardewGenetics.Base_Gamete_tomato | 2 | 2–2 |
| 蓝莓 | blueberry | (O)481, (O)StardewGenetics.Base_Seedling_blueberry | (O)258 | (O)StardewGenetics.Base_Gamete_blueberry | 2 | 2–2 |
| 辣椒 | hot_pepper | (O)482, (O)StardewGenetics.Base_Seedling_hot_pepper | (O)260 | (O)StardewGenetics.Base_Gamete_hot_pepper | 2 | 2–2 |
| 小麦 | wheat | (O)483, (O)StardewGenetics.Base_Seedling_wheat | (O)262 | (O)StardewGenetics.Base_Gamete_wheat | 2 | 2–2 |
| 萝卜 | radish | (O)484, (O)StardewGenetics.Base_Seedling_radish | (O)264 | (O)StardewGenetics.Base_Gamete_radish | 2 | 2–2 |
| 红叶卷心菜 | red_cabbage | (O)485, (O)StardewGenetics.Base_Seedling_red_cabbage | (O)266 | (O)StardewGenetics.Base_Gamete_red_cabbage | 2 | 2–2 |
| 杨桃 | starfruit | (O)486, (O)StardewGenetics.Base_Seedling_starfruit | (O)268 | (O)StardewGenetics.Base_Gamete_starfruit | 2 | 2–2 |
| 菠萝 | pineapple | (O)833, (O)StardewGenetics.Base_Seedling_pineapple | (O)832 | (O)StardewGenetics.Base_Gamete_pineapple | 2 | 2–2 |
| 咖啡豆 | coffee_bean | (O)433, (O)StardewGenetics.Base_Seedling_coffee_bean | (O)433 | (O)StardewGenetics.Base_Gamete_coffee_bean | 2 | 2–2 |
| 仙人掌果 | cactus_fruit | (O)802, (O)StardewGenetics.Base_Seedling_cactus_fruit | (O)90 | (O)StardewGenetics.Base_Gamete_cactus_fruit | 2 | 2–2 |
| 玉米 | corn | (O)487, (O)StardewGenetics.Base_Seedling_corn | (O)270 | (O)StardewGenetics.Base_Gamete_corn | 2 | 2–2 |
| 啤酒花 | hops | (O)302, (O)StardewGenetics.Base_Seedling_hops | (O)304 | (O)StardewGenetics.Base_Gamete_hops | 2 | 2–2 |
| 葡萄 | grape | (O)301, (O)StardewGenetics.Base_Seedling_grape | (O)398 | (O)StardewGenetics.Base_Gamete_grape | 3 | 2–4 |
| 苋菜 | amaranth | (O)299, (O)StardewGenetics.Base_Seedling_amaranth | (O)300 | (O)StardewGenetics.Base_Gamete_amaranth | 2 | 2–2 |
| 茄子 | eggplant | (O)488, (O)StardewGenetics.Base_Seedling_eggplant | (O)272 | (O)StardewGenetics.Base_Gamete_eggplant | 2 | 2–2 |
| 洋蓟 | artichoke | (O)489, (O)StardewGenetics.Base_Seedling_artichoke | (O)274 | (O)StardewGenetics.Base_Gamete_artichoke | 2 | 2–2 |
| 南瓜 | pumpkin | (O)490, (O)StardewGenetics.Base_Seedling_pumpkin | (O)276 | (O)StardewGenetics.Base_Gamete_pumpkin | 2 | 2–2 |
| 小白菜 | bok_choy | (O)491, (O)StardewGenetics.Base_Seedling_bok_choy | (O)278 | (O)StardewGenetics.Base_Gamete_bok_choy | 2 | 2–2 |
| 山药 | yam | (O)492, (O)StardewGenetics.Base_Seedling_yam | (O)280 | (O)StardewGenetics.Base_Gamete_yam | 2 | 2–2 |
| 蔓越莓 | cranberry | (O)493, (O)StardewGenetics.Base_Seedling_cranberry | (O)282 | (O)StardewGenetics.Base_Gamete_cranberry | 2 | 2–2 |
| 甜菜 | beet | (O)494, (O)StardewGenetics.Base_Seedling_beet | (O)284 | (O)StardewGenetics.Base_Gamete_beet | 2 | 2–2 |
| 远古水果 | ancient_fruit | (O)499, (O)StardewGenetics.Base_Seedling_ancient_fruit | (O)454 | (O)StardewGenetics.Base_Gamete_ancient_fruit | 2 | 2–2 |
| 郁金香 | tulip | (O)427, (O)StardewGenetics.Base_Seedling_tulip | (O)591 | (O)StardewGenetics.Base_Gamete_tulip | 2 | 2–2 |
| 蓝爵 | blue_jazz | (O)429, (O)StardewGenetics.Base_Seedling_blue_jazz | (O)597 | (O)StardewGenetics.Base_Gamete_blue_jazz | 2 | 2–2 |
| 虞美人 | poppy | (O)453, (O)StardewGenetics.Base_Seedling_poppy | (O)376 | (O)StardewGenetics.Base_Gamete_poppy | 2 | 2–2 |
| 夏季亮片 | summer_spangle | (O)455, (O)StardewGenetics.Base_Seedling_summer_spangle | (O)593 | (O)StardewGenetics.Base_Gamete_summer_spangle | 2 | 2–2 |
| 向日葵 | sunflower | (O)431, (O)StardewGenetics.Base_Seedling_sunflower | (O)421 | (O)StardewGenetics.Base_Gamete_sunflower | 2 | 2–2 |
| 玫瑰仙子 | fairy_rose | (O)425, (O)StardewGenetics.Base_Seedling_fairy_rose | (O)595 | (O)StardewGenetics.Base_Gamete_fairy_rose | 2 | 2–2 |
| 宝石甜莓 | sweet_gem_berry | (O)347, (O)StardewGenetics.Base_Seedling_sweet_gem_berry | (O)417 | (O)StardewGenetics.Base_Gamete_sweet_gem_berry | 2 | 2–2 |
| 纤维 | fiber | (O)885, (O)StardewGenetics.Base_Seedling_fiber | (O)771 | (O)StardewGenetics.Base_Gamete_fiber | 2 | 2–2 |
| 齐瓜 | qi_fruit | (O)890, (O)StardewGenetics.Base_Seedling_qi_fruit | (O)889 | (O)StardewGenetics.Base_Gamete_qi_fruit | 2 | 2–2 |
| 胡萝卜 | carrot | (O)CarrotSeeds, (O)StardewGenetics.Base_Seedling_carrot | (O)Carrot | (O)StardewGenetics.Base_Gamete_carrot | 2 | 2–2 |
| 夏季南瓜 | summer_squash | (O)StardewGenetics.Base_Seedling_summer_squash, (O)SummerSquashSeeds | (O)SummerSquash | (O)StardewGenetics.Base_Gamete_summer_squash | 2 | 2–2 |
| 西兰花 | broccoli | (O)BroccoliSeeds, (O)StardewGenetics.Base_Seedling_broccoli | (O)Broccoli | (O)StardewGenetics.Base_Gamete_broccoli | 2 | 2–2 |
| 霜瓜 | powdermelon | (O)PowdermelonSeeds, (O)StardewGenetics.Base_Seedling_powdermelon | (O)Powdermelon | (O)StardewGenetics.Base_Gamete_powdermelon | 2 | 2–2 |


#### 防风草 (Parsnip) — `parsnip`

| 字段 | 值 |
| --- | --- |
| 名称 | Parsnip / 防风草 |
| 物种 ID | `StardewGenetics.Base.species.crop.parsnip` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)472, (O)StardewGenetics.Base_Seedling_parsnip |
| 收获物 ID | (O)24 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_parsnip |
| 植株角色 ID | 472, StardewGenetics.Base_Seedling_parsnip |
| 原版适宜季节 | 春 |
| 原版成熟 / 再生 | 4 天成熟（1+1+1+1）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`GrowthRate` = a/a；`Nutrition` = e/e；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`GrowthRate` {A, a}；`Nutrition` {E, e}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、市场价值、酸度、香气、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `GrowthRate` {A 10%/a 90%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 55%/s 45%}; `Sweetness` {Sw 32.5%/sw 67.5%}; `Yield` {B 10%/b 90%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。
- `heirloom`: 加权基因型：2 条，总权重 4. 等位基因边际频率: `GrowthRate` {A 37.5%/a 62.5%}; `Nutrition` {E 0%/e 100%}; `Stability` {S 87.5%/s 12.5%}; `Sweetness` {Sw 37.5%/sw 62.5%}; `Yield` {B 0%/b 100%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。
- `wild`: 等位基因分布：3 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `GrowthRate` {A 20%/a 80%}; `Nutrition` {E 0%/e 100%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 0%/b 100%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**甜度
- **模板位点中尚无直接游戏效果的效果：**营养
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**stardew.shop:Festival_NightMarket_MagicBoat_Day1 → `wild`；stardew.shop:SeedShop → `heirloom`。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 青豆 (Green Bean) — `green_bean`

| 字段 | 值 |
| --- | --- |
| 名称 | Green Bean / 青豆 |
| 物种 ID | `StardewGenetics.Base.species.crop.green_bean` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)473, (O)StardewGenetics.Base_Seedling_green_bean |
| 收获物 ID | (O)188 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_green_bean |
| 植株角色 ID | 473, StardewGenetics.Base_Seedling_green_bean |
| 原版适宜季节 | 春 |
| 原版成熟 / 再生 | 10 天成熟（1+1+1+3+4）；3 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`ContinuousHarvest` = Ch/Ch；`GrowthRate` = a/a；`RegrowthRate` = r/r；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = B/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`ContinuousHarvest` {Ch, ch}；`GrowthRate` {A, a}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**辣度、市场价值、酸度、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 29%/ar 71%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 12%/a 88%}; `RegrowthRate` {R 16%/r 84%}; `Stability` {S 55%/s 45%}; `Sweetness` {Sw 28.5%/sw 71.5%}; `Yield` {B 14%/b 86%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:72%/1:24%/2:4%].
- `commercial`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:81%/1:18%/2:1%].
- `efficiency`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 30%/a 70%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:49%/1:42%/2:9%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、遗传稳定性、生长速度、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、BirdResistance (抗鸟害)；模板已有（无需引入）：ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:任意 → `commercial`；stardew.shop:Joja → `efficiency`。
- **命名始祖群中的有利路线：**commercial:ContinuousHarvest=200%; commercial:RegrowthRate=20%; efficiency:ContinuousHarvest=200%; efficiency:RegrowthRate=60%.


#### 花椰菜 (Cauliflower) — `cauliflower`

| 字段 | 值 |
| --- | --- |
| 名称 | Cauliflower / 花椰菜 |
| 物种 ID | `StardewGenetics.Base.species.crop.cauliflower` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)474, (O)StardewGenetics.Base_Seedling_cauliflower |
| 收获物 ID | (O)190 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_cauliflower |
| 植株角色 ID | 474, StardewGenetics.Base_Seedling_cauliflower |
| 原版适宜季节 | 春 |
| 原版成熟 / 再生 | 12 天成熟（1+2+4+4+1）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`GrowthRate` = a/a；`MarketValue` = v/v；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`GrowthRate` {A, a}；`MarketValue` {V, v}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、酸度、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 29%/ar 71%}; `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 16%/v 84%}; `Stability` {S 55%/s 45%}; `Sweetness` {Sw 32.5%/sw 67.5%}; `Yield` {B 12%/b 88%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。
- `commercial`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 20%/v 80%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。
- `efficiency`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 30%/a 70%}; `MarketValue` {V 10%/v 90%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.35（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、市场价值、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**stardew.shop:任意 → `commercial`；stardew.shop:Joja → `efficiency`。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 土豆 (Potato) — `potato`

| 字段 | 值 |
| --- | --- |
| 名称 | Potato / 土豆 |
| 物种 ID | `StardewGenetics.Base.species.crop.potato` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)475, (O)StardewGenetics.Base_Seedling_potato |
| 收获物 ID | (O)192 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_potato |
| 植株角色 ID | 475, StardewGenetics.Base_Seedling_potato |
| 原版适宜季节 | 春 |
| 原版成熟 / 再生 | 6 天成熟（1+1+1+2+1）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`BirdResistance` = br/br；`GrowthRate` = A/a；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`BirdResistance` {Br, br}；`GrowthRate` {A, a}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、市场价值、酸度、营养、恢复、耐寒、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 31%/ar 69%}; `BirdResistance` {Br 5%/br 95%}; `GrowthRate` {A 16%/a 84%}; `Stability` {S 56%/s 44%}; `Sweetness` {Sw 30.5%/sw 69.5%}; `Yield` {B 13.5%/b 86.5%}. 目标位点有利副本数分布：抗鸟害 Br copies [0:90%/1:10%/2:0%].
- `commercial`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `BirdResistance` {Br 5%/br 95%}; `GrowthRate` {A 10%/a 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：抗鸟害 Br copies [0:90.25%/1:9.5%/2:0.25%].
- `efficiency`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `BirdResistance` {Br 5%/br 95%}; `GrowthRate` {A 30%/a 70%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. 目标位点有利副本数分布：抗鸟害 Br copies [0:90.25%/1:9.5%/2:0.25%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `BirdResistance` (抗鸟害) | Br, br | 若 `BirdResistance` Br =1 → 抗鸟害 = 0.6（优先级 0）<br>若 `BirdResistance` Br ≥2 → 抗鸟害 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 模板 | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**抗鸟害、遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**BirdResistance (抗鸟害)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)；模板已有（无需引入）：BirdResistance (抗鸟害)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**stardew.shop:任意 → `commercial`；stardew.shop:Joja → `efficiency`。
- **命名始祖群中的有利路线：**commercial:BirdResistance=10%; efficiency:BirdResistance=10%.


#### 大蒜 (Garlic) — `garlic`

| 字段 | 值 |
| --- | --- |
| 名称 | Garlic / 大蒜 |
| 物种 ID | `StardewGenetics.Base.species.crop.garlic` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)476, (O)StardewGenetics.Base_Seedling_garlic |
| 收获物 ID | (O)248 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_garlic |
| 植株角色 ID | 476, StardewGenetics.Base_Seedling_garlic |
| 原版适宜季节 | 春 |
| 原版成熟 / 再生 | 4 天成熟（1+1+1+1）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`GrowthRate` = a/a；`Spiciness` = sp/sp；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`GrowthRate` {A, a}；`Spiciness` {Sp, sp}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、持续收获、再生速度、市场价值、酸度、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 38%/ar 62%}; `GrowthRate` {A 14%/a 86%}; `Spiciness` {Sp 34%/sp 66%}; `Stability` {S 54%/s 46%}; `Yield` {B 10%/b 90%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Spiciness` (辣度) | Sp, sp | 若 `Spiciness` Sp ≥1 → 辣度 = 0.6（优先级 0）<br>若 `Spiciness` Sp ≥2 → 辣度 = 0.9（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气、辣度
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 未碾米 (Unmilled Rice) — `rice`

| 字段 | 值 |
| --- | --- |
| 名称 | Unmilled Rice / 未碾米 |
| 物种 ID | `StardewGenetics.Base.species.crop.rice` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)273, (O)StardewGenetics.Base_Seedling_rice |
| 收获物 ID | (O)271 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_rice |
| 植株角色 ID | 273, StardewGenetics.Base_Seedling_rice |
| 原版适宜季节 | 春 |
| 原版成熟 / 再生 | 8 天成熟（1+2+2+3）；无（一次性收获） |
| 原版收获方式 | 镰刀 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`GrowthRate` = a/a；`Nutrition` = e/e；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`GrowthRate` {A, a}；`Nutrition` {E, e}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、市场价值、酸度、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 31%/ar 69%}; `GrowthRate` {A 12%/a 88%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 55%/s 45%}; `Sweetness` {Sw 32.5%/sw 67.5%}; `Yield` {B 12%/b 88%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**营养
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 芋头 (Taro Root) — `taro`

| 字段 | 值 |
| --- | --- |
| 名称 | Taro Root / 芋头 |
| 物种 ID | `StardewGenetics.Base.species.crop.taro` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)831, (O)StardewGenetics.Base_Seedling_taro |
| 收获物 ID | (O)830 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_taro |
| 植株角色 ID | 831, StardewGenetics.Base_Seedling_taro |
| 原版适宜季节 | 夏 |
| 原版成熟 / 再生 | 10 天成熟（1+2+3+4）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`GrowthRate` = a/a；`Healing` = h/h；`Nutrition` = e/e；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`GrowthRate` {A, a}；`Healing` {H, h}；`Nutrition` {E, e}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、市场价值、酸度、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 32%/ar 68%}; `GrowthRate` {A 10%/a 90%}; `Healing` {H 20%/h 80%}; `Nutrition` {E 18%/e 82%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 14%/b 86%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Healing` (恢复) | H, h | 若 `Healing` H ≥1 → 恢复 = 1.15（优先级 0）<br>若 `Healing` H ≥2 → 恢复 = 1.3（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**恢复、营养
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 甘蓝菜 (Kale) — `kale`

| 字段 | 值 |
| --- | --- |
| 名称 | Kale / 甘蓝菜 |
| 物种 ID | `StardewGenetics.Base.species.crop.kale` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)477, (O)StardewGenetics.Base_Seedling_kale |
| 收获物 ID | (O)250 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_kale |
| 植株角色 ID | 477, StardewGenetics.Base_Seedling_kale |
| 原版适宜季节 | 春 |
| 原版成熟 / 再生 | 6 天成熟（1+2+2+1）；无（一次性收获） |
| 原版收获方式 | 镰刀 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`Cold` = c/c；`GrowthRate` = a/a；`Nutrition` = e/e；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`Cold` {C, c}；`GrowthRate` {A, a}；`Nutrition` {E, e}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、持续收获、辣度、再生速度、市场价值、酸度、恢复、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 30%/ar 70%}; `Cold` {C 48%/c 52%}; `GrowthRate` {A 14%/a 86%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 54%/s 46%}; `Yield` {B 12%/b 88%}. 目标位点有利副本数分布：耐寒 C copies [0:28%/1:48%/2:24%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Cold` (耐寒) | C, c | 若 `Cold` C =1 → 耐寒 = 0.6（优先级 0）<br>若 `Cold` C ≥2 → 耐寒 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 模板 | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**耐寒、遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气
- **模板位点中尚无直接游戏效果的效果：**营养
- **自默认始祖的普通育种可达：**ColdTolerance (耐寒)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：ColdTolerance (耐寒)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Cold` c→C (stardew.maturity, weight 0.01)；仍受稳定性门槛约束。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 大黄 (Rhubarb) — `rhubarb`

| 字段 | 值 |
| --- | --- |
| 名称 | Rhubarb / 大黄 |
| 物种 ID | `StardewGenetics.Base.species.crop.rhubarb` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)478, (O)StardewGenetics.Base_Seedling_rhubarb |
| 收获物 ID | (O)252 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_rhubarb |
| 植株角色 ID | 478, StardewGenetics.Base_Seedling_rhubarb |
| 原版适宜季节 | 春 |
| 原版成熟 / 再生 | 13 天成熟（2+2+2+3+4）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Acidity` = Ac/Ac；`GrowthRate` = a/a；`MarketValue` = v/v；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Acidity` {Ac, ac}；`GrowthRate` {A, a}；`MarketValue` {V, v}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、持续收获、辣度、再生速度、香气、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Acidity` {Ac 42%/ac 58%}; `GrowthRate` {A 14%/a 86%}; `MarketValue` {V 12%/v 88%}; `Stability` {S 54%/s 46%}; `Yield` {B 12%/b 88%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。
- `desert`: 等位基因分布：5 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Acidity` {Ac 40%/ac 60%}; `GrowthRate` {A 20%/a 80%}; `MarketValue` {V 30%/v 70%}; `Stability` {S 60%/s 40%}; `Yield` {B 20%/b 80%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.35（优先级 1） |
| `Acidity` (酸度) | Ac, ac | 若 `Acidity` Ac ≥1 → 酸度 = 0.6（优先级 0）<br>若 `Acidity` Ac ≥2 → 酸度 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、市场价值、额外产量
- **模板位点中部分/间接接入的效果：**酸度
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**stardew.shop:Sandy → `desert`。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 草莓 (Strawberry) — `strawberry`

| 字段 | 值 |
| --- | --- |
| 名称 | Strawberry / 草莓 |
| 物种 ID | `StardewGenetics.Base.species.crop.strawberry` |
| Schema | `StardewGenetics.Base.schema.crop.strawberry.v1` (v1) |
| 染色体（条数；长度） | 4 (1:1600, 2:1600, 3:1600, 4:600) |
| 倍性 | 4 初始；存活 3–5；可育 3–5 |
| 种子角色 ID（含幼苗） | (O)745, (O)StardewGenetics.Base_Seedling_strawberry |
| 收获物 ID | (O)400 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_strawberry |
| 植株角色 ID | 745, StardewGenetics.Base_Seedling_strawberry |
| 原版适宜季节 | 春 |
| 原版成熟 / 再生 | 8 天成熟（1+1+2+2+2）；4 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Acidity` = Ac/Ac/ac/ac；`Aroma` = Ar/Ar/ar/ar；`BirdResistance` = br/br/br/br；`ContinuousHarvest` = Ch/Ch/Ch/Ch；`Gloss` = Gl/gl/gl/gl；`GrowthRate` = a/a/a/a；`Healing` = h/h/h/h；`MarketValue` = V/v/v/v；`Nutrition` = e/e/e/e；`Processing` = p/p/p/p；`Recombination` = Rm/rm/rm/rm；`RegrowthRate` = r/r/r/r；`Stability` = S/S/s/s；`Sweetness` = Sw/Sw/sw/sw；`Yield` = b/b/b/b。


**模板位点与可用等位基因集合：**`Acidity` {Ac, ac}；`Aroma` {Ar, ar}；`BirdResistance` {Br, br}；`ContinuousHarvest` {Ch, ch}；`Gloss` {Gl, gl}；`GrowthRate` {A, a}；`Healing` {H, h}；`MarketValue` {V, v}；`Nutrition` {E, e}；`Processing` {P, p}；`Recombination` {Rm, rm}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Sweetness` {Sw, sw, Sx}；`Yield` {B, b}。


**Schema 中但不在模板的位点：**无。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：26 条，总权重 100. 等位基因边际频率: `Acidity` {Ac 46%/ac 54%}; `Aroma` {Ar 46%/ar 54%}; `BirdResistance` {Br 5%/br 95%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 39%/gl 61%}; `GrowthRate` {A 9%/a 91%}; `Healing` {H 15%/h 85%}; `MarketValue` {V 14%/v 86%}; `Nutrition` {E 15%/e 85%}; `Processing` {P 12%/p 88%}; `Recombination` {Rm 41%/rm 59%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 46%/sw 54%/Sx 0%}; `Yield` {B 9%/b 91%}. 目标位点有利副本数分布：抗鸟害 Br copies [0:82%/1:16%/2:2%/3:0%/4:0%]; 持续收获 Ch copies [0:0%/1:0%/2:0%/3:0%/4:100%]; 再生速度 R copies [0:64%/1:32%/2:4%/3:0%/4:0%].
- `wild`: 等位基因分布：4 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Acidity` {Ac 50%/ac 50%}; `Aroma` {Ar 50%/ar 50%}; `BirdResistance` {Br 5%/br 95%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 25%/gl 75%}; `GrowthRate` {A 10%/a 90%}; `Healing` {H 0%/h 100%}; `MarketValue` {V 25%/v 75%}; `Nutrition` {E 0%/e 100%}; `Processing` {P 0%/p 100%}; `Recombination` {Rm 25%/rm 75%}; `RegrowthRate` {R 0%/r 100%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 70%/sw 30%/Sx 0%}; `Yield` {B 0%/b 100%}. 目标位点有利副本数分布：抗鸟害 Br copies [0:81.45%/1:17.15%/2:1.35%/3:0.0475%/4:0.000625%]; 持续收获 Ch copies [0:0%/1:0%/2:0%/3:0%/4:100%]; 再生速度 R copies [0:100%/1:0%/2:0%/3:0%/4:0%].
- `special`: 等位基因分布：4 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Acidity` {Ac 50%/ac 50%}; `Aroma` {Ar 50%/ar 50%}; `BirdResistance` {Br 5%/br 95%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 25%/gl 75%}; `GrowthRate` {A 15%/a 85%}; `Healing` {H 0%/h 100%}; `MarketValue` {V 25%/v 75%}; `Nutrition` {E 0%/e 100%}; `Processing` {P 0%/p 100%}; `Recombination` {Rm 25%/rm 75%}; `RegrowthRate` {R 0%/r 100%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 58%/sw 40%/Sx 2%}; `Yield` {B 20%/b 80%}. 目标位点有利副本数分布：抗鸟害 Br copies [0:81.45%/1:17.15%/2:1.35%/3:0.0475%/4:0.000625%]; 持续收获 Ch copies [0:0%/1:0%/2:0%/3:0%/4:100%]; 再生速度 R copies [0:100%/1:0%/2:0%/3:0%/4:0%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `Sweetness` (甜度) | Sw, sw, Sx | 剂量（Codominance，ChromosomeCopies）：Sw=0.8, Sx=1.2, sw=0；基线 0；夹取 0–1；优先级 0 |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.5（优先级 0） |
| `Yield` (产量) | B, b | 剂量（Codominance，ChromosomeCopies）：B=1, b=0；基线 0；夹取 0–1；优先级 0 |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.08（优先级 1）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.2（优先级 2）<br>若 `GrowthRate` A ≥3 → 生长速度 = 1.45（优先级 3）<br>若 `GrowthRate` A ≥4 → 生长速度 = 2（优先级 4） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `Acidity` (酸度) | Ac, ac | 剂量（Codominance，ChromosomeCopies）：Ac=1, ac=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.3（优先级 1）<br>若 `RegrowthRate` R ≥3 → 再生速度 = 1.5（优先级 2） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `Processing` (加工) | P, p | 若 `Processing` P ≥1 → 加工加成 = 0.12（优先级 0）<br>若 `Processing` P ≥2 → 加工加成 = 0.25（优先级 1） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.35（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Gloss` (光泽) | Gl, gl | 若 `Gloss` Gl ≥1 → 果实光泽 = 0.6（优先级 0）<br>若 `Gloss` Gl ≥3 → 果实光泽 = 0.9（优先级 1） |
| `BirdResistance` (抗鸟害) | Br, br | 若 `BirdResistance` Br =1 → 抗鸟害 = 0.6（优先级 0）<br>若 `BirdResistance` Br ≥2 → 抗鸟害 = 1（优先级 1） |
| `Healing` (恢复) | H, h | 若 `Healing` H ≥1 → 恢复 = 1.15（优先级 0）<br>若 `Healing` H ≥2 → 恢复 = 1.3（优先级 1） |
| `Recombination` (重组) | Rm, rm | 若 `Recombination` Rm ≥1 → 重组倾向 = 0.5（优先级 0）<br>若 `Recombination` Rm ≥2 → 重组倾向 = 0.75（优先级 1） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `phenotype` → `StardewGenetics.Base.effect.aroma`: [`Sweetness` Sw + `Aroma` Ar 同染色体副本] 加 0.2 (priority 0).
- `phenotype` → `StardewGenetics.Base.effect.market_value_multiplier`: `Sweetness` Sx ≥1 乘 1.15 (priority 0).
- `phenotype` → `StardewGenetics.Base.effect.yield_bonus`: `Sweetness` Sx ≥1 乘 0.85 (priority 0).
- `segregation` → `recombination_rate`: 始终 加 0.08 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.04 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | Schema 未登记 | — | — | — | — | — |
| HeatTolerance (耐暑) | Schema 未登记 | — | — | — | — | — |
| DroughtTolerance (抗旱) | Schema 未登记 | — | — | — | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 0 | 0 | 1 |
| BirdResistance (抗鸟害) | 模板 | 0% | 60% | 100% | 100% | 100% |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.3 | ×1.5 | ×1.5 |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**抗鸟害、持续收获、遗传稳定性、生长速度、市场价值、重组倾向、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**酸度、香气、甜度
- **模板位点中尚无直接游戏效果的效果：**果实光泽、恢复、营养、加工加成
- **自默认始祖的普通育种可达：**ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：六个参考性状均无；模板已有（无需引入）：ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)。
- **有利自然突变规则：**`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:Festival_EggFestival_Pierre → `special`。
- **命名始祖群中的有利路线：**wild:BirdResistance=20%; wild:ContinuousHarvest=400%; special:BirdResistance=20%; special:ContinuousHarvest=400%.


#### 甜瓜 (Melon) — `melon`

| 字段 | 值 |
| --- | --- |
| 名称 | Melon / 甜瓜 |
| 物种 ID | `StardewGenetics.Base.species.crop.melon` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)479, (O)StardewGenetics.Base_Seedling_melon |
| 收获物 ID | (O)254 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_melon |
| 植株角色 ID | 479, StardewGenetics.Base_Seedling_melon |
| 原版适宜季节 | 夏 |
| 原版成熟 / 再生 | 12 天成熟（1+2+3+3+3）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`GrowthRate` = a/a；`Heat` = T/T；`Nutrition` = e/e；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`GrowthRate` {A, a}；`Heat` {T, t}；`Nutrition` {E, e}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、市场价值、酸度、恢复、耐寒、抗鸟害、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 31%/ar 69%}; `GrowthRate` {A 12%/a 88%}; `Heat` {T 100%/t 0%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32.5%/sw 67.5%}; `Yield` {B 15.5%/b 84.5%}. 目标位点有利副本数分布：耐暑 T copies [0:0%/1:0%/2:100%].
- `commercial`: 等位基因分布：7 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 100%/t 0%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：耐暑 T copies [0:0%/1:0%/2:100%].
- `efficiency`: 等位基因分布：7 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 30%/a 70%}; `Heat` {T 100%/t 0%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. 目标位点有利副本数分布：耐暑 T copies [0:0%/1:0%/2:100%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Heat` (耐暑) | T, t | 若 `Heat` T =1 → 耐暑 = 0.6（优先级 0）<br>若 `Heat` T ≥2 → 耐暑 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 模板 | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、耐暑、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**营养
- **自默认始祖的普通育种可达：**HeatTolerance (耐暑)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：HeatTolerance (耐暑)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Heat` t→T (stardew.maturity, weight 0.01)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:任意 → `commercial`；stardew.shop:Joja → `efficiency`。
- **命名始祖群中的有利路线：**commercial:HeatTolerance=200%; efficiency:HeatTolerance=200%.


#### 西红柿 (Tomato) — `tomato`

| 字段 | 值 |
| --- | --- |
| 名称 | Tomato / 西红柿 |
| 物种 ID | `StardewGenetics.Base.species.crop.tomato` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)480, (O)StardewGenetics.Base_Seedling_tomato |
| 收获物 ID | (O)256 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_tomato |
| 植株角色 ID | 480, StardewGenetics.Base_Seedling_tomato |
| 原版适宜季节 | 夏 |
| 原版成熟 / 再生 | 11 天成熟（2+2+2+2+3）；4 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Acidity` = Ac/ac；`Aroma` = ar/ar；`ContinuousHarvest` = Ch/Ch；`GrowthRate` = a/a；`RegrowthRate` = r/r；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Acidity` {Ac, ac}；`Aroma` {Ar, ar}；`ContinuousHarvest` {Ch, ch}；`GrowthRate` {A, a}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**辣度、市场价值、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：26 条，总权重 100. 等位基因边际频率: `Acidity` {Ac 46%/ac 54%}; `Aroma` {Ar 32%/ar 68%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 16%/a 84%}; `RegrowthRate` {R 14%/r 86%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 16%/b 84%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:72%/1:28%/2:0%].
- `commercial`: 等位基因分布：7 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Acidity` {Ac 45%/ac 55%}; `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:81%/1:18%/2:1%].
- `efficiency`: 等位基因分布：7 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Acidity` {Ac 45%/ac 55%}; `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 30%/a 70%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:49%/1:42%/2:9%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `Acidity` (酸度) | Ac, ac | 若 `Acidity` Ac ≥1 → 酸度 = 0.6（优先级 0）<br>若 `Acidity` Ac ≥2 → 酸度 = 0.9（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、遗传稳定性、生长速度、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**酸度、香气、甜度
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、BirdResistance (抗鸟害)；模板已有（无需引入）：ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:任意 → `commercial`；stardew.shop:Joja → `efficiency`。
- **命名始祖群中的有利路线：**commercial:ContinuousHarvest=200%; commercial:RegrowthRate=20%; efficiency:ContinuousHarvest=200%; efficiency:RegrowthRate=60%.


#### 蓝莓 (Blueberry) — `blueberry`

| 字段 | 值 |
| --- | --- |
| 名称 | Blueberry / 蓝莓 |
| 物种 ID | `StardewGenetics.Base.species.crop.blueberry` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)481, (O)StardewGenetics.Base_Seedling_blueberry |
| 收获物 ID | (O)258 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_blueberry |
| 植株角色 ID | 481, StardewGenetics.Base_Seedling_blueberry |
| 原版适宜季节 | 夏 |
| 原版成熟 / 再生 | 13 天成熟（1+3+3+4+2）；4 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Acidity` = ac/ac；`ContinuousHarvest` = Ch/Ch；`GrowthRate` = a/a；`Heat` = T/T；`Processing` = p/p；`RegrowthRate` = r/r；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Acidity` {Ac, ac}；`ContinuousHarvest` {Ch, ch}；`GrowthRate` {A, a}；`Heat` {T, t}；`Processing` {P, p}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**辣度、市场价值、香气、营养、恢复、耐寒、抗鸟害、抗旱、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Acidity` {Ac 32%/ac 68%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 12%/a 88%}; `Heat` {T 100%/t 0%}; `Processing` {P 12%/p 88%}; `RegrowthRate` {R 14%/r 86%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 16%/b 84%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 耐暑 T copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:72%/1:28%/2:0%].
- `commercial`: 等位基因分布：8 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Acidity` {Ac 40%/ac 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 100%/t 0%}; `Processing` {P 20%/p 80%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 耐暑 T copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:81%/1:18%/2:1%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `Acidity` (酸度) | Ac, ac | 若 `Acidity` Ac ≥1 → 酸度 = 0.6（优先级 0）<br>若 `Acidity` Ac ≥2 → 酸度 = 0.9（优先级 1） |
| `Heat` (耐暑) | T, t | 若 `Heat` T =1 → 耐暑 = 0.6（优先级 0）<br>若 `Heat` T ≥2 → 耐暑 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `Processing` (加工) | P, p | 若 `Processing` P ≥1 → 加工加成 = 0.12（优先级 0）<br>若 `Processing` P ≥2 → 加工加成 = 0.25（优先级 1） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 模板 | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、遗传稳定性、生长速度、耐暑、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**酸度、甜度
- **模板位点中尚无直接游戏效果的效果：**加工加成
- **自默认始祖的普通育种可达：**HeatTolerance (耐暑)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、DroughtTolerance (抗旱)、BirdResistance (抗鸟害)；模板已有（无需引入）：HeatTolerance (耐暑)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Heat` t→T (stardew.maturity, weight 0.01)；`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:任意 → `commercial`。
- **命名始祖群中的有利路线：**commercial:ContinuousHarvest=200%; commercial:HeatTolerance=200%; commercial:RegrowthRate=20%.


#### 辣椒 (Hot Pepper) — `hot_pepper`

| 字段 | 值 |
| --- | --- |
| 名称 | Hot Pepper / 辣椒 |
| 物种 ID | `StardewGenetics.Base.species.crop.hot_pepper` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)482, (O)StardewGenetics.Base_Seedling_hot_pepper |
| 收获物 ID | (O)260 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_hot_pepper |
| 植株角色 ID | 482, StardewGenetics.Base_Seedling_hot_pepper |
| 原版适宜季节 | 夏 |
| 原版成熟 / 再生 | 5 天成熟（1+1+1+1+1）；3 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`ContinuousHarvest` = Ch/Ch；`GrowthRate` = a/a；`Heat` = T/T；`RegrowthRate` = r/r；`Spiciness` = Sp/Sp；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`ContinuousHarvest` {Ch, ch}；`GrowthRate` {A, a}；`Heat` {T, t}；`RegrowthRate` {R, r}；`Spiciness` {Sp, sp}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、市场价值、酸度、香气、营养、恢复、耐寒、抗鸟害、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 12%/a 88%}; `Heat` {T 100%/t 0%}; `RegrowthRate` {R 15.5%/r 84.5%}; `Spiciness` {Sp 46%/sp 54%}; `Stability` {S 56%/s 44%}; `Yield` {B 16%/b 84%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 耐暑 T copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:69%/1:31%/2:0%].
- `commercial`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 100%/t 0%}; `RegrowthRate` {R 10%/r 90%}; `Spiciness` {Sp 50%/sp 50%}; `Stability` {S 60%/s 40%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 耐暑 T copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:81%/1:18%/2:1%].
- `efficiency`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 30%/a 70%}; `Heat` {T 100%/t 0%}; `RegrowthRate` {R 30%/r 70%}; `Spiciness` {Sp 50%/sp 50%}; `Stability` {S 50%/s 50%}; `Yield` {B 30%/b 70%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 耐暑 T copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:49%/1:42%/2:9%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `Spiciness` (辣度) | Sp, sp | 若 `Spiciness` Sp ≥1 → 辣度 = 0.6（优先级 0）<br>若 `Spiciness` Sp ≥2 → 辣度 = 0.9（优先级 1） |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `Heat` (耐暑) | T, t | 若 `Heat` T =1 → 耐暑 = 0.6（优先级 0）<br>若 `Heat` T ≥2 → 耐暑 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 模板 | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、遗传稳定性、生长速度、耐暑、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**辣度
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**HeatTolerance (耐暑)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、DroughtTolerance (抗旱)、BirdResistance (抗鸟害)；模板已有（无需引入）：HeatTolerance (耐暑)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Heat` t→T (stardew.maturity, weight 0.01)；`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:任意 → `commercial`；stardew.shop:Joja → `efficiency`。
- **命名始祖群中的有利路线：**commercial:ContinuousHarvest=200%; commercial:HeatTolerance=200%; commercial:RegrowthRate=20%; efficiency:ContinuousHarvest=200%; efficiency:HeatTolerance=200%; efficiency:RegrowthRate=60%.


#### 小麦 (Wheat) — `wheat`

| 字段 | 值 |
| --- | --- |
| 名称 | Wheat / 小麦 |
| 物种 ID | `StardewGenetics.Base.species.crop.wheat` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)483, (O)StardewGenetics.Base_Seedling_wheat |
| 收获物 ID | (O)262 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_wheat |
| 植株角色 ID | 483, StardewGenetics.Base_Seedling_wheat |
| 原版适宜季节 | 夏、秋 |
| 原版成熟 / 再生 | 4 天成熟（1+1+1+1）；无（一次性收获） |
| 原版收获方式 | 镰刀 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`Drought` = D/d；`GrowthRate` = a/a；`Heat` = T/t；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`Drought` {D, d}；`GrowthRate` {A, a}；`Heat` {T, t}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、持续收获、辣度、再生速度、市场价值、酸度、营养、恢复、耐寒、抗鸟害、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 30%/ar 70%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 16%/a 84%}; `Heat` {T 50%/t 50%}; `Stability` {S 54%/s 46%}; `Yield` {B 16%/b 84%}. 目标位点有利副本数分布：抗旱 D copies [0:24%/1:52%/2:24%]; 耐暑 T copies [0:24%/1:52%/2:24%].
- `commercial`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 50%/t 50%}; `Stability` {S 60%/s 40%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：抗旱 D copies [0:25%/1:50%/2:25%]; 耐暑 T copies [0:25%/1:50%/2:25%].
- `efficiency`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 30%/a 70%}; `Heat` {T 50%/t 50%}; `Stability` {S 50%/s 50%}; `Yield` {B 30%/b 70%}. 目标位点有利副本数分布：抗旱 D copies [0:25%/1:50%/2:25%]; 耐暑 T copies [0:25%/1:50%/2:25%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Heat` (耐暑) | T, t | 若 `Heat` T =1 → 耐暑 = 0.6（优先级 0）<br>若 `Heat` T ≥2 → 耐暑 = 1（优先级 1） |
| `Drought` (抗旱) | D, d | 若 `Drought` D =1 → 抗旱 = 0.6（优先级 0）<br>若 `Drought` D ≥2 → 抗旱 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 模板 | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 模板 | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**抗旱、遗传稳定性、生长速度、耐暑、额外产量
- **模板位点中部分/间接接入的效果：**香气
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**HeatTolerance (耐暑)、DroughtTolerance (抗旱)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：HeatTolerance (耐暑)、DroughtTolerance (抗旱)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Heat` t→T (stardew.maturity, weight 0.01)；`Drought` d→D (stardew.maturity, weight 0.01)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:任意 → `commercial`；stardew.shop:Joja → `efficiency`。
- **命名始祖群中的有利路线：**commercial:DroughtTolerance=100%; commercial:HeatTolerance=100%; efficiency:DroughtTolerance=100%; efficiency:HeatTolerance=100%.


#### 萝卜 (Radish) — `radish`

| 字段 | 值 |
| --- | --- |
| 名称 | Radish / 萝卜 |
| 物种 ID | `StardewGenetics.Base.species.crop.radish` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)484, (O)StardewGenetics.Base_Seedling_radish |
| 收获物 ID | (O)264 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_radish |
| 植株角色 ID | 484, StardewGenetics.Base_Seedling_radish |
| 原版适宜季节 | 夏 |
| 原版成熟 / 再生 | 6 天成熟（2+1+2+1）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`GrowthRate` = a/a；`Nutrition` = e/e；`Spiciness` = Sp/Sp；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`GrowthRate` {A, a}；`Nutrition` {E, e}；`Spiciness` {Sp, sp}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、再生速度、市场价值、酸度、香气、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `GrowthRate` {A 12%/a 88%}; `Nutrition` {E 20%/e 80%}; `Spiciness` {Sp 43%/sp 57%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 30%/sw 70%}; `Yield` {B 15.5%/b 84.5%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `Spiciness` (辣度) | Sp, sp | 若 `Spiciness` Sp ≥1 → 辣度 = 0.6（优先级 0）<br>若 `Spiciness` Sp ≥2 → 辣度 = 0.9（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**辣度、甜度
- **模板位点中尚无直接游戏效果的效果：**营养
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 红叶卷心菜 (Red Cabbage) — `red_cabbage`

| 字段 | 值 |
| --- | --- |
| 名称 | Red Cabbage / 红叶卷心菜 |
| 物种 ID | `StardewGenetics.Base.species.crop.red_cabbage` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)485, (O)StardewGenetics.Base_Seedling_red_cabbage |
| 收获物 ID | (O)266 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_red_cabbage |
| 植株角色 ID | 485, StardewGenetics.Base_Seedling_red_cabbage |
| 原版适宜季节 | 夏 |
| 原版成熟 / 再生 | 9 天成熟（2+1+2+2+2）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`GrowthRate` = a/a；`Heat` = T/T；`MarketValue` = v/v；`Processing` = p/p；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`GrowthRate` {A, a}；`Heat` {T, t}；`MarketValue` {V, v}；`Processing` {P, p}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、酸度、营养、恢复、耐寒、抗鸟害、抗旱、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 32%/ar 68%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 100%/t 0%}; `MarketValue` {V 12%/v 88%}; `Processing` {P 14%/p 86%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 14%/b 86%}. 目标位点有利副本数分布：耐暑 T copies [0:0%/1:0%/2:100%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.35（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Heat` (耐暑) | T, t | 若 `Heat` T =1 → 耐暑 = 0.6（优先级 0）<br>若 `Heat` T ≥2 → 耐暑 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `Processing` (加工) | P, p | 若 `Processing` P ≥1 → 加工加成 = 0.12（优先级 0）<br>若 `Processing` P ≥2 → 加工加成 = 0.25（优先级 1） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 模板 | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、耐暑、市场价值、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**加工加成
- **自默认始祖的普通育种可达：**HeatTolerance (耐暑)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：HeatTolerance (耐暑)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Heat` t→T (stardew.maturity, weight 0.01)；仍受稳定性门槛约束。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 杨桃 (Starfruit) — `starfruit`

| 字段 | 值 |
| --- | --- |
| 名称 | Starfruit / 杨桃 |
| 物种 ID | `StardewGenetics.Base.species.crop.starfruit` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)486, (O)StardewGenetics.Base_Seedling_starfruit |
| 收获物 ID | (O)268 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_starfruit |
| 植株角色 ID | 486, StardewGenetics.Base_Seedling_starfruit |
| 原版适宜季节 | 夏 |
| 原版成熟 / 再生 | 13 天成熟（2+3+2+3+3）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`GrowthRate` = a/a；`Heat` = T/T；`MarketValue` = V/v；`Processing` = p/p；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`GrowthRate` {A, a}；`Heat` {T, t}；`MarketValue` {V, v}；`Processing` {P, p}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、酸度、营养、恢复、耐寒、抗鸟害、抗旱、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 28.5%/ar 71.5%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 100%/t 0%}; `MarketValue` {V 15.5%/v 84.5%}; `Processing` {P 16%/p 84%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 30%/sw 70%}; `Yield` {B 11%/b 89%}. 目标位点有利副本数分布：耐暑 T copies [0:0%/1:0%/2:100%].
- `desert`: 等位基因分布：8 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 20%/a 80%}; `Heat` {T 60%/t 40%}; `MarketValue` {V 30%/v 70%}; `Processing` {P 20%/p 80%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 20%/b 80%}. 目标位点有利副本数分布：耐暑 T copies [0:16%/1:48%/2:36%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.35（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Heat` (耐暑) | T, t | 若 `Heat` T =1 → 耐暑 = 0.6（优先级 0）<br>若 `Heat` T ≥2 → 耐暑 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `Processing` (加工) | P, p | 若 `Processing` P ≥1 → 加工加成 = 0.12（优先级 0）<br>若 `Processing` P ≥2 → 加工加成 = 0.25（优先级 1） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 模板 | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、耐暑、市场价值、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**加工加成
- **自默认始祖的普通育种可达：**HeatTolerance (耐暑)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：HeatTolerance (耐暑)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Heat` t→T (stardew.maturity, weight 0.01)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:Sandy → `desert`。
- **命名始祖群中的有利路线：**desert:HeatTolerance=120%.


#### 菠萝 (Pineapple) — `pineapple`

| 字段 | 值 |
| --- | --- |
| 名称 | Pineapple / 菠萝 |
| 物种 ID | `StardewGenetics.Base.species.crop.pineapple` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)833, (O)StardewGenetics.Base_Seedling_pineapple |
| 收获物 ID | (O)832 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_pineapple |
| 植株角色 ID | 833, StardewGenetics.Base_Seedling_pineapple |
| 原版适宜季节 | 夏 |
| 原版成熟 / 再生 | 14 天成熟（1+3+3+4+3）；7 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Acidity` = ac/ac；`Aroma` = ar/ar；`ContinuousHarvest` = Ch/Ch；`GrowthRate` = a/a；`Heat` = T/T；`RegrowthRate` = R/r；`Stability` = S/s；`Sweetness` = Sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Acidity` {Ac, ac}；`Aroma` {Ar, ar}；`ContinuousHarvest` {Ch, ch}；`GrowthRate` {A, a}；`Heat` {T, t}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**辣度、市场价值、营养、恢复、耐寒、抗鸟害、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `Acidity` {Ac 30%/ac 70%}; `Aroma` {Ar 28.5%/ar 71.5%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 100%/t 0%}; `RegrowthRate` {R 15.5%/r 84.5%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 42.5%/sw 57.5%}; `Yield` {B 16%/b 84%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 耐暑 T copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:69%/1:31%/2:0%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `Acidity` (酸度) | Ac, ac | 若 `Acidity` Ac ≥1 → 酸度 = 0.6（优先级 0）<br>若 `Acidity` Ac ≥2 → 酸度 = 0.9（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Heat` (耐暑) | T, t | 若 `Heat` T =1 → 耐暑 = 0.6（优先级 0）<br>若 `Heat` T ≥2 → 耐暑 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 模板 | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、遗传稳定性、生长速度、耐暑、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**酸度、香气、甜度
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**HeatTolerance (耐暑)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、DroughtTolerance (抗旱)、BirdResistance (抗鸟害)；模板已有（无需引入）：HeatTolerance (耐暑)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Heat` t→T (stardew.maturity, weight 0.01)；`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 咖啡豆 (Coffee Bean) — `coffee_bean`

| 字段 | 值 |
| --- | --- |
| 名称 | Coffee Bean / 咖啡豆 |
| 物种 ID | `StardewGenetics.Base.species.crop.coffee_bean` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)433, (O)StardewGenetics.Base_Seedling_coffee_bean |
| 收获物 ID | (O)433 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_coffee_bean |
| 植株角色 ID | 433, StardewGenetics.Base_Seedling_coffee_bean |
| 原版适宜季节 | 春、夏 |
| 原版成熟 / 再生 | 10 天成熟（1+2+2+3+2）；2 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = Ar/ar；`ContinuousHarvest` = Ch/Ch；`Drought` = D/d；`GrowthRate` = a/a；`Heat` = T/t；`RegrowthRate` = r/r；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`ContinuousHarvest` {Ch, ch}；`Drought` {D, d}；`GrowthRate` {A, a}；`Heat` {T, t}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、辣度、市场价值、酸度、营养、恢复、耐寒、抗鸟害、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 12%/a 88%}; `Heat` {T 50%/t 50%}; `RegrowthRate` {R 18%/r 82%}; `Stability` {S 58%/s 42%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 抗旱 D copies [0:24%/1:52%/2:24%]; 耐暑 T copies [0:24%/1:52%/2:24%]; 再生速度 R copies [0:68%/1:28%/2:4%].
- `rare`: 等位基因分布：7 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 55%/ar 45%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 55%/d 45%}; `GrowthRate` {A 20%/a 80%}; `Heat` {T 55%/t 45%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 60%/s 40%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 抗旱 D copies [0:20.25%/1:49.5%/2:30.25%]; 耐暑 T copies [0:20.25%/1:49.5%/2:30.25%]; 再生速度 R copies [0:49%/1:42%/2:9%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Heat` (耐暑) | T, t | 若 `Heat` T =1 → 耐暑 = 0.6（优先级 0）<br>若 `Heat` T ≥2 → 耐暑 = 1（优先级 1） |
| `Drought` (抗旱) | D, d | 若 `Drought` D =1 → 抗旱 = 0.6（优先级 0）<br>若 `Drought` D ≥2 → 抗旱 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 模板 | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 模板 | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、抗旱、遗传稳定性、生长速度、耐暑、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**香气
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、BirdResistance (抗鸟害)；模板已有（无需引入）：HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Heat` t→T (stardew.maturity, weight 0.01)；`Drought` d→D (stardew.maturity, weight 0.01)；`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:Traveler → `rare`。
- **命名始祖群中的有利路线：**rare:ContinuousHarvest=200%; rare:DroughtTolerance=110%; rare:HeatTolerance=110%; rare:RegrowthRate=60%.


#### 仙人掌果 (Cactus Fruit) — `cactus_fruit`

| 字段 | 值 |
| --- | --- |
| 名称 | Cactus Fruit / 仙人掌果 |
| 物种 ID | `StardewGenetics.Base.species.crop.cactus_fruit` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)802, (O)StardewGenetics.Base_Seedling_cactus_fruit |
| 收获物 ID | (O)90 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_cactus_fruit |
| 植株角色 ID | 802, StardewGenetics.Base_Seedling_cactus_fruit |
| 原版适宜季节 | 春、夏、秋、冬 |
| 原版成熟 / 再生 | 12 天成熟（2+2+2+3+3）；3 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`ContinuousHarvest` = Ch/Ch；`Drought` = D/D；`GrowthRate` = a/a；`Healing` = h/h；`Nutrition` = E/e；`RegrowthRate` = r/r；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`ContinuousHarvest` {Ch, ch}；`Drought` {D, d}；`GrowthRate` {A, a}；`Healing` {H, h}；`Nutrition` {E, e}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**辣度、市场价值、酸度、香气、耐寒、抗鸟害、耐暑、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 84%/d 16%}; `GrowthRate` {A 14%/a 86%}; `Healing` {H 18%/h 82%}; `Nutrition` {E 22%/e 78%}; `RegrowthRate` {R 16%/r 84%}; `Stability` {S 58%/s 42%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 12%/b 88%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 抗旱 D copies [0:4%/1:24%/2:72%]; 再生速度 R copies [0:72%/1:24%/2:4%].
- `wild`: 等位基因分布：8 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 80%/d 20%}; `GrowthRate` {A 10%/a 90%}; `Healing` {H 20%/h 80%}; `Nutrition` {E 25%/e 75%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 抗旱 D copies [0:4%/1:32%/2:64%]; 再生速度 R copies [0:81%/1:18%/2:1%].
- `desert`: 等位基因分布：8 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 100%/d 0%}; `GrowthRate` {A 20%/a 80%}; `Healing` {H 15%/h 85%}; `Nutrition` {E 25%/e 75%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 20%/b 80%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 抗旱 D copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:81%/1:18%/2:1%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Healing` (恢复) | H, h | 若 `Healing` H ≥1 → 恢复 = 1.15（优先级 0）<br>若 `Healing` H ≥2 → 恢复 = 1.3（优先级 1） |
| `Drought` (抗旱) | D, d | 若 `Drought` D =1 → 抗旱 = 0.6（优先级 0）<br>若 `Drought` D ≥2 → 抗旱 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 模板 | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、抗旱、遗传稳定性、生长速度、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**甜度
- **模板位点中尚无直接游戏效果的效果：**恢复、营养
- **自默认始祖的普通育种可达：**DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、BirdResistance (抗鸟害)；模板已有（无需引入）：DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Drought` d→D (stardew.maturity, weight 0.01)；`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:Sandy → `desert`；stardew.wild:任意 → `wild` [预留（普通野外采集运行时关闭）]。
- **命名始祖群中的有利路线：**wild:ContinuousHarvest=200%; wild:DroughtTolerance=160%; wild:RegrowthRate=20%; desert:ContinuousHarvest=200%; desert:DroughtTolerance=200%; desert:RegrowthRate=20%.


#### 玉米 (Corn) — `corn`

| 字段 | 值 |
| --- | --- |
| 名称 | Corn / 玉米 |
| 物种 ID | `StardewGenetics.Base.species.crop.corn` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)487, (O)StardewGenetics.Base_Seedling_corn |
| 收获物 ID | (O)270 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_corn |
| 植株角色 ID | 487, StardewGenetics.Base_Seedling_corn |
| 原版适宜季节 | 夏、秋 |
| 原版成熟 / 再生 | 14 天成熟（2+3+3+3+3）；4 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`ContinuousHarvest` = Ch/Ch；`Drought` = D/d；`GrowthRate` = a/a；`Heat` = T/t；`RegrowthRate` = r/r；`Stability` = S/s；`Sweetness` = Sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`ContinuousHarvest` {Ch, ch}；`Drought` {D, d}；`GrowthRate` {A, a}；`Heat` {T, t}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**辣度、市场价值、酸度、香气、营养、恢复、耐寒、抗鸟害、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 16%/a 84%}; `Heat` {T 50%/t 50%}; `RegrowthRate` {R 14%/r 86%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 42%/sw 58%}; `Yield` {B 12%/b 88%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 抗旱 D copies [0:24%/1:52%/2:24%]; 耐暑 T copies [0:24%/1:52%/2:24%]; 再生速度 R copies [0:72%/1:28%/2:0%].
- `commercial`: 等位基因分布：7 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 10%/a 90%}; `Heat` {T 50%/t 50%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 抗旱 D copies [0:25%/1:50%/2:25%]; 耐暑 T copies [0:25%/1:50%/2:25%]; 再生速度 R copies [0:81%/1:18%/2:1%].
- `efficiency`: 等位基因分布：7 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 30%/a 70%}; `Heat` {T 50%/t 50%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 抗旱 D copies [0:25%/1:50%/2:25%]; 耐暑 T copies [0:25%/1:50%/2:25%]; 再生速度 R copies [0:49%/1:42%/2:9%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `Heat` (耐暑) | T, t | 若 `Heat` T =1 → 耐暑 = 0.6（优先级 0）<br>若 `Heat` T ≥2 → 耐暑 = 1（优先级 1） |
| `Drought` (抗旱) | D, d | 若 `Drought` D =1 → 抗旱 = 0.6（优先级 0）<br>若 `Drought` D ≥2 → 抗旱 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 模板 | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 模板 | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、抗旱、遗传稳定性、生长速度、耐暑、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**甜度
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、BirdResistance (抗鸟害)；模板已有（无需引入）：HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Heat` t→T (stardew.maturity, weight 0.01)；`Drought` d→D (stardew.maturity, weight 0.01)；`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:任意 → `commercial`；stardew.shop:Joja → `efficiency`。
- **命名始祖群中的有利路线：**commercial:ContinuousHarvest=200%; commercial:DroughtTolerance=100%; commercial:HeatTolerance=100%; commercial:RegrowthRate=20%; efficiency:ContinuousHarvest=200%; efficiency:DroughtTolerance=100%; efficiency:HeatTolerance=100%; efficiency:RegrowthRate=60%.


#### 啤酒花 (Hops) — `hops`

| 字段 | 值 |
| --- | --- |
| 名称 | Hops / 啤酒花 |
| 物种 ID | `StardewGenetics.Base.species.crop.hops` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)302, (O)StardewGenetics.Base_Seedling_hops |
| 收获物 ID | (O)304 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_hops |
| 植株角色 ID | 302, StardewGenetics.Base_Seedling_hops |
| 原版适宜季节 | 夏 |
| 原版成熟 / 再生 | 11 天成熟（1+1+2+3+4）；1 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = Ar/ar；`ContinuousHarvest` = Ch/Ch；`GrowthRate` = a/a；`Processing` = p/p；`RegrowthRate` = r/r；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`ContinuousHarvest` {Ch, ch}；`GrowthRate` {A, a}；`Processing` {P, p}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、辣度、市场价值、酸度、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 42%/ar 58%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 16%/a 84%}; `Processing` {P 12%/p 88%}; `RegrowthRate` {R 18%/r 82%}; `Stability` {S 54%/s 46%}; `Yield` {B 16%/b 84%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:68%/1:28%/2:4%].
- `commercial`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `Processing` {P 20%/p 80%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:81%/1:18%/2:1%].
- `efficiency`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 30%/a 70%}; `Processing` {P 20%/p 80%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 50%/s 50%}; `Yield` {B 30%/b 70%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:49%/1:42%/2:9%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `Processing` (加工) | P, p | 若 `Processing` P ≥1 → 加工加成 = 0.12（优先级 0）<br>若 `Processing` P ≥2 → 加工加成 = 0.25（优先级 1） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、遗传稳定性、生长速度、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**香气
- **模板位点中尚无直接游戏效果的效果：**加工加成
- **自默认始祖的普通育种可达：**ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、BirdResistance (抗鸟害)；模板已有（无需引入）：ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:任意 → `commercial`；stardew.shop:Joja → `efficiency`。
- **命名始祖群中的有利路线：**commercial:ContinuousHarvest=200%; commercial:RegrowthRate=20%; efficiency:ContinuousHarvest=200%; efficiency:RegrowthRate=60%.


#### 葡萄 (Grape) — `grape`

| 字段 | 值 |
| --- | --- |
| 名称 | Grape / 葡萄 |
| 物种 ID | `StardewGenetics.Base.species.crop.grape` |
| Schema | `StardewGenetics.Base.schema.crop.grape.v1` (v1) |
| 染色体（条数；长度） | 3 (1:1600, 2:1600, 3:1600) |
| 倍性 | 3 初始；存活 2–4；可育 2–4 |
| 种子角色 ID（含幼苗） | (O)301, (O)StardewGenetics.Base_Seedling_grape |
| 收获物 ID | (O)398 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_grape |
| 植株角色 ID | 301, StardewGenetics.Base_Seedling_grape |
| 原版适宜季节 | 秋 |
| 原版成熟 / 再生 | 10 天成熟（1+1+2+3+3）；3 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Acidity` = Ac/ac/ac；`Aroma` = Ar/ar/ar；`BirdResistance` = br/br/br；`Cold` = C/c/c；`ContinuousHarvest` = Ch/Ch/Ch；`Gloss` = Gl/gl/gl；`GrowthRate` = a/a/a；`MarketValue` = v/v/v；`Processing` = p/p/p；`Recombination` = Rm/rm/rm；`RegrowthRate` = r/r/r；`Stability` = S/s/s；`Sweetness` = Sg/Sg/sg；`Yield` = b/b/b。


**模板位点与可用等位基因集合：**`Acidity` {Ac, ac}；`Aroma` {Ar, ar, Mu}；`BirdResistance` {Br, br}；`Cold` {C, c}；`ContinuousHarvest` {Ch, ch}；`Gloss` {Gl, gl}；`GrowthRate` {A, a}；`MarketValue` {V, v}；`Processing` {P, p}；`Recombination` {Rm, rm}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Sweetness` {Sg, sg}；`Yield` {B, b}。


**Schema 中但不在模板的位点：**无。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：27 条，总权重 100. 等位基因边际频率: `Acidity` {Ac 44%/ac 56%}; `Aroma` {Ar 36%/ar 64%/Mu 0%}; `BirdResistance` {Br 5%/br 95%}; `Cold` {C 37.33%/c 62.67%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 38.67%/gl 61.33%}; `GrowthRate` {A 12%/a 88%}; `MarketValue` {V 12%/v 88%}; `Processing` {P 13.33%/p 86.67%}; `Recombination` {Rm 40%/rm 60%}; `RegrowthRate` {R 16%/r 84%}; `Stability` {S 49.33%/s 50.67%}; `Sweetness` {Sg 45.33%/sg 54.67%}; `Yield` {B 8%/b 92%}. 目标位点有利副本数分布：抗鸟害 Br copies [0:86%/1:13%/2:1%/3:0%]; 耐寒 C copies [0:24%/1:44%/2:28%/3:4%]; 持续收获 Ch copies [0:0%/1:0%/2:0%/3:100%]; 再生速度 R copies [0:60%/1:32%/2:8%/3:0%].
- `wild`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Acidity` {Ac 33.33%/ac 66.67%}; `Aroma` {Ar 80%/ar 20%/Mu 0%}; `BirdResistance` {Br 5%/br 95%}; `Cold` {C 33.33%/c 66.67%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 33.33%/gl 66.67%}; `GrowthRate` {A 20%/a 80%}; `MarketValue` {V 0%/v 100%}; `Processing` {P 0%/p 100%}; `Recombination` {Rm 33.33%/rm 66.67%}; `RegrowthRate` {R 0%/r 100%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sg 70%/sg 30%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：抗鸟害 Br copies [0:85.74%/1:13.54%/2:0.7125%/3:0.0125%]; 耐寒 C copies [0:0%/1:100%/2:0%/3:0%]; 持续收获 Ch copies [0:0%/1:0%/2:0%/3:100%]; 再生速度 R copies [0:100%/1:0%/2:0%/3:0%].
- `commercial`: 等位基因分布：5 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Acidity` {Ac 33.33%/ac 66.67%}; `Aroma` {Ar 33.33%/ar 66.67%/Mu 0%}; `BirdResistance` {Br 5%/br 95%}; `Cold` {C 33.33%/c 66.67%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 33.33%/gl 66.67%}; `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 20%/v 80%}; `Processing` {P 0%/p 100%}; `Recombination` {Rm 33.33%/rm 66.67%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 33.33%/s 66.67%}; `Sweetness` {Sg 66.67%/sg 33.33%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：抗鸟害 Br copies [0:85.74%/1:13.54%/2:0.7125%/3:0.0125%]; 耐寒 C copies [0:0%/1:100%/2:0%/3:0%]; 持续收获 Ch copies [0:0%/1:0%/2:0%/3:100%]; 再生速度 R copies [0:72.9%/1:24.3%/2:2.7%/3:0.1%].
- `efficiency`: 等位基因分布：5 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Acidity` {Ac 33.33%/ac 66.67%}; `Aroma` {Ar 33.33%/ar 66.67%/Mu 0%}; `BirdResistance` {Br 5%/br 95%}; `Cold` {C 33.33%/c 66.67%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 33.33%/gl 66.67%}; `GrowthRate` {A 30%/a 70%}; `MarketValue` {V 0%/v 100%}; `Processing` {P 20%/p 80%}; `Recombination` {Rm 33.33%/rm 66.67%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 33.33%/s 66.67%}; `Sweetness` {Sg 66.67%/sg 33.33%}; `Yield` {B 30%/b 70%}. 目标位点有利副本数分布：抗鸟害 Br copies [0:85.74%/1:13.54%/2:0.7125%/3:0.0125%]; 耐寒 C copies [0:0%/1:100%/2:0%/3:0%]; 持续收获 Ch copies [0:0%/1:0%/2:0%/3:100%]; 再生速度 R copies [0:34.3%/1:44.1%/2:18.9%/3:2.7%].
- `muscat`: 等位基因分布：5 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Acidity` {Ac 33.33%/ac 66.67%}; `Aroma` {Ar 45%/ar 53%/Mu 2%}; `BirdResistance` {Br 5%/br 95%}; `Cold` {C 33.33%/c 66.67%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `Gloss` {Gl 33.33%/gl 66.67%}; `GrowthRate` {A 0%/a 100%}; `MarketValue` {V 25%/v 75%}; `Processing` {P 20%/p 80%}; `Recombination` {Rm 33.33%/rm 66.67%}; `RegrowthRate` {R 0%/r 100%}; `Stability` {S 33.33%/s 66.67%}; `Sweetness` {Sg 66.67%/sg 33.33%}; `Yield` {B 15%/b 85%}. 目标位点有利副本数分布：抗鸟害 Br copies [0:85.74%/1:13.54%/2:0.7125%/3:0.0125%]; 耐寒 C copies [0:0%/1:100%/2:0%/3:0%]; 持续收获 Ch copies [0:0%/1:0%/2:0%/3:100%]; 再生速度 R copies [0:100%/1:0%/2:0%/3:0%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `Sweetness` (甜度) | Sg, sg | 剂量（Codominance，ChromosomeCopies）：Sg=1, sg=0；基线 0；夹取 0–1；优先级 0 |
| `Acidity` (酸度) | Ac, ac | 剂量（Codominance，ChromosomeCopies）：Ac=1, ac=0；基线 0；夹取 0–1；优先级 0 |
| `Aroma` (香气) | Ar, ar, Mu | 剂量（Codominance，ChromosomeCopies）：Ar=0.6, Mu=1, ar=0；基线 0；夹取 0–1；优先级 0 |
| `Yield` (产量) | B, b | 剂量（Codominance，ChromosomeCopies）：B=1, b=0；基线 0；夹取 0–1；优先级 0 |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.06（优先级 1）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.25（优先级 2）<br>若 `GrowthRate` A ≥3 → 生长速度 = 1.75（优先级 3） |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.3（优先级 1）<br>若 `RegrowthRate` R ≥3 → 再生速度 = 1.5（优先级 2） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `Processing` (加工) | P, p | 若 `Processing` P ≥1 → 加工加成 = 0.12（优先级 0）<br>若 `Processing` P ≥2 → 加工加成 = 0.25（优先级 1）<br>若 `Processing` P ≥3 → 加工加成 = 0.35（优先级 2） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.3（优先级 1）<br>若 `MarketValue` V ≥3 → 市场价值 = 1.5（优先级 2） |
| `Gloss` (光泽) | Gl, gl | 若 `Gloss` Gl ≥1 → 果实光泽 = 0.6（优先级 0）<br>若 `Gloss` Gl ≥2 → 果实光泽 = 0.8（优先级 1）<br>若 `Gloss` Gl ≥3 → 果实光泽 = 0.9（优先级 2） |
| `Recombination` (重组) | Rm, rm | 若 `Recombination` Rm ≥1 → 重组倾向 = 0.5（优先级 0）<br>若 `Recombination` Rm ≥2 → 重组倾向 = 0.75（优先级 1） |
| `BirdResistance` (抗鸟害) | Br, br | 若 `BirdResistance` Br =1 → 抗鸟害 = 0.6（优先级 0）<br>若 `BirdResistance` Br ≥2 → 抗鸟害 = 1（优先级 1） |
| `Cold` (耐寒) | C, c | 剂量（Codominance，ChromosomeCopies）：C=1.2, c=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `phenotype` → `StardewGenetics.Base.effect.aroma`: [`Sweetness` Sg + `Aroma` Mu 同染色体副本] 加 0.2 (priority 0).
- `phenotype` → `StardewGenetics.Base.effect.processing_bonus`: `Aroma` Mu ≥1 加 0.05 (priority 0).
- `phenotype` → `StardewGenetics.Base.effect.market_value_multiplier`: `Aroma` Mu ≥1 乘 1.2 (priority 0).
- `segregation` → `recombination_rate`: 始终 加 0.08 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.04 (priority 1).
- `phenotype` → `StardewGenetics.Base.effect.sweetness`: `Yield` B ≥2 乘 0.85 (priority 0).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 模板 | 0% | 40% | 80% | 100% | — |
| HeatTolerance (耐暑) | Schema 未登记 | — | — | — | — | — |
| DroughtTolerance (抗旱) | Schema 未登记 | — | — | — | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 0 | 1 | — |
| BirdResistance (抗鸟害) | 模板 | 0% | 60% | 100% | 100% | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.3 | ×1.5 | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**抗鸟害、耐寒、持续收获、遗传稳定性、生长速度、市场价值、重组倾向、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**酸度、香气、甜度
- **模板位点中尚无直接游戏效果的效果：**果实光泽、加工加成
- **自默认始祖的普通育种可达：**ColdTolerance (耐寒)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：六个参考性状均无；模板已有（无需引入）：ColdTolerance (耐寒)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**HeatTolerance (耐暑)、DroughtTolerance (抗旱)。
- **有利自然突变规则：**`Cold` c→C (stardew.maturity, weight 0.01)；`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:任意 → `commercial`；stardew.shop:Festival_NightMarket_MagicBoat_Day3 → `muscat`；stardew.shop:Joja → `efficiency`；stardew.wild:任意 → `wild` [预留（普通野外采集运行时关闭）]。
- **命名始祖群中的有利路线：**wild:BirdResistance=15%; wild:ColdTolerance=100%; wild:ContinuousHarvest=300%; commercial:BirdResistance=15%; commercial:ColdTolerance=100%; commercial:ContinuousHarvest=300%; commercial:RegrowthRate=30%; efficiency:BirdResistance=15%; efficiency:ColdTolerance=100%; efficiency:ContinuousHarvest=300%; efficiency:RegrowthRate=90%; muscat:BirdResistance=15%; muscat:ColdTolerance=100%; muscat:ContinuousHarvest=300%.


#### 苋菜 (Amaranth) — `amaranth`

| 字段 | 值 |
| --- | --- |
| 名称 | Amaranth / 苋菜 |
| 物种 ID | `StardewGenetics.Base.species.crop.amaranth` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)299, (O)StardewGenetics.Base_Seedling_amaranth |
| 收获物 ID | (O)300 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_amaranth |
| 植株角色 ID | 299, StardewGenetics.Base_Seedling_amaranth |
| 原版适宜季节 | 秋 |
| 原版成熟 / 再生 | 7 天成熟（1+2+2+2）；无（一次性收获） |
| 原版收获方式 | 镰刀 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`GrowthRate` = a/a；`MarketValue` = v/v；`Nutrition` = e/e；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`GrowthRate` {A, a}；`MarketValue` {V, v}；`Nutrition` {E, e}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、持续收获、辣度、再生速度、酸度、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 32.5%/ar 67.5%}; `GrowthRate` {A 12%/a 88%}; `MarketValue` {V 14%/v 86%}; `Nutrition` {E 22%/e 78%}; `Stability` {S 54%/s 46%}; `Yield` {B 15.5%/b 84.5%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.35（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、市场价值、额外产量
- **模板位点中部分/间接接入的效果：**香气
- **模板位点中尚无直接游戏效果的效果：**营养
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 茄子 (Eggplant) — `eggplant`

| 字段 | 值 |
| --- | --- |
| 名称 | Eggplant / 茄子 |
| 物种 ID | `StardewGenetics.Base.species.crop.eggplant` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)488, (O)StardewGenetics.Base_Seedling_eggplant |
| 收获物 ID | (O)272 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_eggplant |
| 植株角色 ID | 488, StardewGenetics.Base_Seedling_eggplant |
| 原版适宜季节 | 秋 |
| 原版成熟 / 再生 | 5 天成熟（1+1+1+1+1）；5 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`ContinuousHarvest` = Ch/Ch；`GrowthRate` = a/a；`MarketValue` = v/v；`Nutrition` = e/e；`RegrowthRate` = r/r；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`ContinuousHarvest` {Ch, ch}；`GrowthRate` {A, a}；`MarketValue` {V, v}；`Nutrition` {E, e}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**辣度、酸度、香气、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 12%/a 88%}; `MarketValue` {V 14%/v 86%}; `Nutrition` {E 18%/e 82%}; `RegrowthRate` {R 14%/r 86%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 16%/b 84%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:72%/1:28%/2:0%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.35（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、遗传稳定性、生长速度、市场价值、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**甜度
- **模板位点中尚无直接游戏效果的效果：**营养
- **自默认始祖的普通育种可达：**ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、BirdResistance (抗鸟害)；模板已有（无需引入）：ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 洋蓟 (Artichoke) — `artichoke`

| 字段 | 值 |
| --- | --- |
| 名称 | Artichoke / 洋蓟 |
| 物种 ID | `StardewGenetics.Base.species.crop.artichoke` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)489, (O)StardewGenetics.Base_Seedling_artichoke |
| 收获物 ID | (O)274 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_artichoke |
| 植株角色 ID | 489, StardewGenetics.Base_Seedling_artichoke |
| 原版适宜季节 | 秋 |
| 原版成熟 / 再生 | 8 天成熟（2+2+1+2+1）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`Cold` = c/c；`GrowthRate` = a/a；`MarketValue` = v/v；`Nutrition` = e/e；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`Cold` {C, c}；`GrowthRate` {A, a}；`MarketValue` {V, v}；`Nutrition` {E, e}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、持续收获、辣度、再生速度、酸度、恢复、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 30%/ar 70%}; `Cold` {C 48%/c 52%}; `GrowthRate` {A 14%/a 86%}; `MarketValue` {V 10%/v 90%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 54%/s 46%}; `Yield` {B 14%/b 86%}. 目标位点有利副本数分布：耐寒 C copies [0:28%/1:48%/2:24%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.35（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Cold` (耐寒) | C, c | 若 `Cold` C =1 → 耐寒 = 0.6（优先级 0）<br>若 `Cold` C ≥2 → 耐寒 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 模板 | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**耐寒、遗传稳定性、生长速度、市场价值、额外产量
- **模板位点中部分/间接接入的效果：**香气
- **模板位点中尚无直接游戏效果的效果：**营养
- **自默认始祖的普通育种可达：**ColdTolerance (耐寒)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：ColdTolerance (耐寒)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Cold` c→C (stardew.maturity, weight 0.01)；仍受稳定性门槛约束。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 南瓜 (Pumpkin) — `pumpkin`

| 字段 | 值 |
| --- | --- |
| 名称 | Pumpkin / 南瓜 |
| 物种 ID | `StardewGenetics.Base.species.crop.pumpkin` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)490, (O)StardewGenetics.Base_Seedling_pumpkin |
| 收获物 ID | (O)276 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_pumpkin |
| 植株角色 ID | 490, StardewGenetics.Base_Seedling_pumpkin |
| 原版适宜季节 | 秋 |
| 原版成熟 / 再生 | 13 天成熟（1+2+3+4+3）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`GrowthRate` = a/a；`MarketValue` = v/v；`Processing` = p/p；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`GrowthRate` {A, a}；`MarketValue` {V, v}；`Processing` {P, p}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、酸度、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 32%/ar 68%}; `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 16%/v 84%}; `Processing` {P 12%/p 88%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 14%/b 86%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。
- `commercial`: 等位基因分布：7 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 20%/v 80%}; `Processing` {P 20%/p 80%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 10%/b 90%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。
- `efficiency`: 等位基因分布：7 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Aroma` {Ar 40%/ar 60%}; `GrowthRate` {A 30%/a 70%}; `MarketValue` {V 10%/v 90%}; `Processing` {P 20%/p 80%}; `Stability` {S 50%/s 50%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 30%/b 70%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.35（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `Processing` (加工) | P, p | 若 `Processing` P ≥1 → 加工加成 = 0.12（优先级 0）<br>若 `Processing` P ≥2 → 加工加成 = 0.25（优先级 1） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、市场价值、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**加工加成
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**stardew.shop:任意 → `commercial`；stardew.shop:Joja → `efficiency`。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 小白菜 (Bok Choy) — `bok_choy`

| 字段 | 值 |
| --- | --- |
| 名称 | Bok Choy / 小白菜 |
| 物种 ID | `StardewGenetics.Base.species.crop.bok_choy` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)491, (O)StardewGenetics.Base_Seedling_bok_choy |
| 收获物 ID | (O)278 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_bok_choy |
| 植株角色 ID | 491, StardewGenetics.Base_Seedling_bok_choy |
| 原版适宜季节 | 秋 |
| 原版成熟 / 再生 | 4 天成熟（1+1+1+1）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`Cold` = c/c；`GrowthRate` = a/a；`Nutrition` = e/e；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`Cold` {C, c}；`GrowthRate` {A, a}；`Nutrition` {E, e}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、市场价值、酸度、恢复、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 30%/ar 70%}; `Cold` {C 48%/c 52%}; `GrowthRate` {A 14%/a 86%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 30%/sw 70%}; `Yield` {B 12%/b 88%}. 目标位点有利副本数分布：耐寒 C copies [0:28%/1:48%/2:24%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Cold` (耐寒) | C, c | 若 `Cold` C =1 → 耐寒 = 0.6（优先级 0）<br>若 `Cold` C ≥2 → 耐寒 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 模板 | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**耐寒、遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**营养
- **自默认始祖的普通育种可达：**ColdTolerance (耐寒)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：ColdTolerance (耐寒)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Cold` c→C (stardew.maturity, weight 0.01)；仍受稳定性门槛约束。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 山药 (Yam) — `yam`

| 字段 | 值 |
| --- | --- |
| 名称 | Yam / 山药 |
| 物种 ID | `StardewGenetics.Base.species.crop.yam` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)492, (O)StardewGenetics.Base_Seedling_yam |
| 收获物 ID | (O)280 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_yam |
| 植株角色 ID | 492, StardewGenetics.Base_Seedling_yam |
| 原版适宜季节 | 秋 |
| 原版成熟 / 再生 | 10 天成熟（1+3+3+3）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`GrowthRate` = a/a；`Healing` = h/h；`Nutrition` = e/e；`Processing` = p/p；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`GrowthRate` {A, a}；`Healing` {H, h}；`Nutrition` {E, e}；`Processing` {P, p}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、市场价值、酸度、耐寒、抗鸟害、耐暑、抗旱、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 30%/ar 70%}; `GrowthRate` {A 10%/a 90%}; `Healing` {H 20%/h 80%}; `Nutrition` {E 18%/e 82%}; `Processing` {P 12%/p 88%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 30%/sw 70%}; `Yield` {B 14%/b 86%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Healing` (恢复) | H, h | 若 `Healing` H ≥1 → 恢复 = 1.15（优先级 0）<br>若 `Healing` H ≥2 → 恢复 = 1.3（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `Processing` (加工) | P, p | 若 `Processing` P ≥1 → 加工加成 = 0.12（优先级 0）<br>若 `Processing` P ≥2 → 加工加成 = 0.25（优先级 1） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**恢复、营养、加工加成
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 蔓越莓 (Cranberries) — `cranberry`

| 字段 | 值 |
| --- | --- |
| 名称 | Cranberries / 蔓越莓 |
| 物种 ID | `StardewGenetics.Base.species.crop.cranberry` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)493, (O)StardewGenetics.Base_Seedling_cranberry |
| 收获物 ID | (O)282 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_cranberry |
| 植株角色 ID | 493, StardewGenetics.Base_Seedling_cranberry |
| 原版适宜季节 | 秋 |
| 原版成熟 / 再生 | 7 天成熟（1+2+1+1+2）；5 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Acidity` = Ac/Ac；`ContinuousHarvest` = Ch/Ch；`GrowthRate` = a/a；`Processing` = p/p；`RegrowthRate` = r/r；`Stability` = S/s；`Yield` = B/b。


**模板位点与可用等位基因集合：**`Acidity` {Ac, ac}；`ContinuousHarvest` {Ch, ch}；`GrowthRate` {A, a}；`Processing` {P, p}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、辣度、市场价值、香气、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Acidity` {Ac 44%/ac 56%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 14%/a 86%}; `Processing` {P 12%/p 88%}; `RegrowthRate` {R 14%/r 86%}; `Stability` {S 54%/s 46%}; `Yield` {B 18%/b 82%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:72%/1:28%/2:0%].
- `commercial`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Acidity` {Ac 40%/ac 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `Processing` {P 20%/p 80%}; `RegrowthRate` {R 10%/r 90%}; `Stability` {S 60%/s 40%}; `Yield` {B 10%/b 90%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:81%/1:18%/2:1%].
- `efficiency`: 等位基因分布：6 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `Acidity` {Ac 40%/ac 60%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 30%/a 70%}; `Processing` {P 20%/p 80%}; `RegrowthRate` {R 30%/r 70%}; `Stability` {S 50%/s 50%}; `Yield` {B 30%/b 70%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:49%/1:42%/2:9%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `Acidity` (酸度) | Ac, ac | 若 `Acidity` Ac ≥1 → 酸度 = 0.6（优先级 0）<br>若 `Acidity` Ac ≥2 → 酸度 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `Processing` (加工) | P, p | 若 `Processing` P ≥1 → 加工加成 = 0.12（优先级 0）<br>若 `Processing` P ≥2 → 加工加成 = 0.25（优先级 1） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、遗传稳定性、生长速度、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**酸度
- **模板位点中尚无直接游戏效果的效果：**加工加成
- **自默认始祖的普通育种可达：**ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、BirdResistance (抗鸟害)；模板已有（无需引入）：ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**stardew.shop:任意 → `commercial`；stardew.shop:Joja → `efficiency`。
- **命名始祖群中的有利路线：**commercial:ContinuousHarvest=200%; commercial:RegrowthRate=20%; efficiency:ContinuousHarvest=200%; efficiency:RegrowthRate=60%.


#### 甜菜 (Beet) — `beet`

| 字段 | 值 |
| --- | --- |
| 名称 | Beet / 甜菜 |
| 物种 ID | `StardewGenetics.Base.species.crop.beet` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)494, (O)StardewGenetics.Base_Seedling_beet |
| 收获物 ID | (O)284 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_beet |
| 植株角色 ID | 494, StardewGenetics.Base_Seedling_beet |
| 原版适宜季节 | 秋 |
| 原版成熟 / 再生 | 6 天成熟（1+1+2+2）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`GrowthRate` = a/a；`MarketValue` = v/v；`Stability` = S/s；`Sweetness` = Sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`GrowthRate` {A, a}；`MarketValue` {V, v}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、酸度、香气、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `GrowthRate` {A 12%/a 88%}; `MarketValue` {V 14%/v 86%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 14%/b 86%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。
- `desert`: 等位基因分布：5 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `GrowthRate` {A 20%/a 80%}; `MarketValue` {V 30%/v 70%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 20%/b 80%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.35（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、市场价值、额外产量
- **模板位点中部分/间接接入的效果：**甜度
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**stardew.shop:Sandy → `desert`。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 远古水果 (Ancient Fruit) — `ancient_fruit`

| 字段 | 值 |
| --- | --- |
| 名称 | Ancient Fruit / 远古水果 |
| 物种 ID | `StardewGenetics.Base.species.crop.ancient_fruit` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)499, (O)StardewGenetics.Base_Seedling_ancient_fruit |
| 收获物 ID | (O)454 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_ancient_fruit |
| 植株角色 ID | 499, StardewGenetics.Base_Seedling_ancient_fruit |
| 原版适宜季节 | 春、夏、秋 |
| 原版成熟 / 再生 | 28 天成熟（2+7+7+7+5）；7 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`ContinuousHarvest` = Ch/Ch；`GrowthRate` = a/a；`MarketValue` = V/v；`Processing` = p/p；`RegrowthRate` = r/r；`Stability` = S/S；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`ContinuousHarvest` {Ch, ch}；`GrowthRate` {A, a}；`MarketValue` {V, v}；`Processing` {P, p}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**辣度、酸度、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 31%/ar 69%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 16%/v 84%}; `Processing` {P 14%/p 86%}; `RegrowthRate` {R 13.5%/r 86.5%}; `Stability` {S 100%/s 0%}; `Sweetness` {Sw 32.5%/sw 67.5%}; `Yield` {B 11%/b 89%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:73%/1:27%/2:0%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.35（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `Processing` (加工) | P, p | 若 `Processing` P ≥1 → 加工加成 = 0.12（优先级 0）<br>若 `Processing` P ≥2 → 加工加成 = 0.25（优先级 1） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、遗传稳定性、生长速度、市场价值、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**加工加成
- **自默认始祖的普通育种可达：**ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、BirdResistance (抗鸟害)；模板已有（无需引入）：ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 郁金香 (Tulip) — `tulip`

| 字段 | 值 |
| --- | --- |
| 名称 | Tulip / 郁金香 |
| 物种 ID | `StardewGenetics.Base.species.crop.tulip` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)427, (O)StardewGenetics.Base_Seedling_tulip |
| 收获物 ID | (O)591 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_tulip |
| 植株角色 ID | 427, StardewGenetics.Base_Seedling_tulip |
| 原版适宜季节 | 春 |
| 原版成熟 / 再生 | 6 天成熟（1+1+2+2）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`FlowerColor` = F/F；`GrowthRate` = a/a；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`FlowerColor` {F, f}；`GrowthRate` {A, a}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、持续收获、辣度、再生速度、市场价值、酸度、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 38%/ar 62%}; `FlowerColor` {F 70%/f 30%}; `GrowthRate` {A 10%/a 90%}; `Stability` {S 56%/s 44%}; `Yield` {B 6%/b 94%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `FlowerColor` (花色) | F, f | 若 `FlowerColor` F =2 → 花色 = #FF5000（优先级 0）<br>若 `FlowerColor` F =0 → 花色 = #FFF600（优先级 0）<br>若 `FlowerColor` F =1 → 花色 = #FF9EC1（优先级 0） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**花色、遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 蓝爵 (Blue Jazz) — `blue_jazz`

| 字段 | 值 |
| --- | --- |
| 名称 | Blue Jazz / 蓝爵 |
| 物种 ID | `StardewGenetics.Base.species.crop.blue_jazz` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)429, (O)StardewGenetics.Base_Seedling_blue_jazz |
| 收获物 ID | (O)597 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_blue_jazz |
| 植株角色 ID | 429, StardewGenetics.Base_Seedling_blue_jazz |
| 原版适宜季节 | 春 |
| 原版成熟 / 再生 | 7 天成熟（1+2+2+2）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`FlowerColor` = F/F；`GrowthRate` = a/a；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`FlowerColor` {F, f}；`GrowthRate` {A, a}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、持续收获、辣度、再生速度、市场价值、酸度、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 38%/ar 62%}; `FlowerColor` {F 70%/f 30%}; `GrowthRate` {A 10%/a 90%}; `Stability` {S 56%/s 44%}; `Yield` {B 6%/b 94%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `FlowerColor` (花色) | F, f | 若 `FlowerColor` F =2 → 花色 = #237FFF（优先级 0）<br>若 `FlowerColor` F =0 → 花色 = #BFE4FF（优先级 0）<br>若 `FlowerColor` F =1 → 花色 = #70CFFF（优先级 0） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**花色、遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 虞美人 (Poppy) — `poppy`

| 字段 | 值 |
| --- | --- |
| 名称 | Poppy / 虞美人 |
| 物种 ID | `StardewGenetics.Base.species.crop.poppy` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)453, (O)StardewGenetics.Base_Seedling_poppy |
| 收获物 ID | (O)376 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_poppy |
| 植株角色 ID | 453, StardewGenetics.Base_Seedling_poppy |
| 原版适宜季节 | 夏 |
| 原版成熟 / 再生 | 7 天成熟（1+2+2+2）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`FlowerColor` = F/F；`GrowthRate` = a/a；`Healing` = H/h；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`FlowerColor` {F, f}；`GrowthRate` {A, a}；`Healing` {H, h}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、持续收获、辣度、再生速度、市场价值、酸度、营养、耐寒、抗鸟害、耐暑、抗旱、加工、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 30.5%/ar 69.5%}; `FlowerColor` {F 70%/f 30%}; `GrowthRate` {A 10%/a 90%}; `Healing` {H 16%/h 84%}; `Stability` {S 55%/s 45%}; `Yield` {B 8%/b 92%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Healing` (恢复) | H, h | 若 `Healing` H ≥1 → 恢复 = 1.15（优先级 0）<br>若 `Healing` H ≥2 → 恢复 = 1.3（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `FlowerColor` (花色) | F, f | 若 `FlowerColor` F =2 → 花色 = #DC3232（优先级 0）<br>若 `FlowerColor` F =0 → 花色 = #FEFEFE（优先级 0）<br>若 `FlowerColor` F =1 → 花色 = #FFAA00（优先级 0） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**花色、遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气
- **模板位点中尚无直接游戏效果的效果：**恢复
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 夏季亮片 (Summer Spangle) — `summer_spangle`

| 字段 | 值 |
| --- | --- |
| 名称 | Summer Spangle / 夏季亮片 |
| 物种 ID | `StardewGenetics.Base.species.crop.summer_spangle` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)455, (O)StardewGenetics.Base_Seedling_summer_spangle |
| 收获物 ID | (O)593 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_summer_spangle |
| 植株角色 ID | 455, StardewGenetics.Base_Seedling_summer_spangle |
| 原版适宜季节 | 夏 |
| 原版成熟 / 再生 | 8 天成熟（1+2+3+2）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`FlowerColor` = F/F；`GrowthRate` = a/a；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`FlowerColor` {F, f}；`GrowthRate` {A, a}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、持续收获、辣度、再生速度、市场价值、酸度、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 38%/ar 62%}; `FlowerColor` {F 70%/f 30%}; `GrowthRate` {A 10%/a 90%}; `Stability` {S 56%/s 44%}; `Yield` {B 6%/b 94%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `FlowerColor` (花色) | F, f | 若 `FlowerColor` F =2 → 花色 = #FF00EE（优先级 0）<br>若 `FlowerColor` F =0 → 花色 = #FF907A（优先级 0）<br>若 `FlowerColor` F =1 → 花色 = #FFD400（优先级 0） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**花色、遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 向日葵 (Sunflower) — `sunflower`

| 字段 | 值 |
| --- | --- |
| 名称 | Sunflower / 向日葵 |
| 物种 ID | `StardewGenetics.Base.species.crop.sunflower` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)431, (O)StardewGenetics.Base_Seedling_sunflower |
| 收获物 ID | (O)421 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_sunflower |
| 植株角色 ID | 431, StardewGenetics.Base_Seedling_sunflower |
| 原版适宜季节 | 夏、秋 |
| 原版成熟 / 再生 | 8 天成熟（1+2+3+2）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`FlowerColor` = F/F；`GrowthRate` = a/a；`Processing` = p/p；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`FlowerColor` {F, f}；`GrowthRate` {A, a}；`Processing` {P, p}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、持续收获、辣度、再生速度、市场价值、酸度、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 34%/ar 66%}; `FlowerColor` {F 70%/f 30%}; `GrowthRate` {A 10%/a 90%}; `Processing` {P 16%/p 84%}; `Stability` {S 54%/s 46%}; `Yield` {B 8%/b 92%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `Processing` (加工) | P, p | 若 `Processing` P ≥1 → 加工加成 = 0.12（优先级 0）<br>若 `Processing` P ≥2 → 加工加成 = 0.25（优先级 1） |
| `FlowerColor` (花色) | F, f | 若 `FlowerColor` F =2 → 花色 = #FFD400（优先级 0）<br>若 `FlowerColor` F =0 → 花色 = #FFE066（优先级 0）<br>若 `FlowerColor` F =1 → 花色 = #FFB000（优先级 0） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**花色、遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气
- **模板位点中尚无直接游戏效果的效果：**加工加成
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 玫瑰仙子 (Fairy Rose) — `fairy_rose`

| 字段 | 值 |
| --- | --- |
| 名称 | Fairy Rose / 玫瑰仙子 |
| 物种 ID | `StardewGenetics.Base.species.crop.fairy_rose` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)425, (O)StardewGenetics.Base_Seedling_fairy_rose |
| 收获物 ID | (O)595 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_fairy_rose |
| 植株角色 ID | 425, StardewGenetics.Base_Seedling_fairy_rose |
| 原版适宜季节 | 秋 |
| 原版成熟 / 再生 | 12 天成熟（1+4+4+3）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = Ar/ar；`FlowerColor` = F/F；`GrowthRate` = a/a；`Healing` = H/h；`Stability` = S/s。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`FlowerColor` {F, f}；`GrowthRate` {A, a}；`Healing` {H, h}；`Stability` {S, s}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**产量、甜度、持续收获、辣度、再生速度、市场价值、酸度、营养、耐寒、抗鸟害、耐暑、抗旱、加工、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 42%/ar 58%}; `FlowerColor` {F 70%/f 30%}; `GrowthRate` {A 14%/a 86%}; `Healing` {H 16%/h 84%}; `Stability` {S 54%/s 46%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Healing` (恢复) | H, h | 若 `Healing` H ≥1 → 恢复 = 1.15（优先级 0）<br>若 `Healing` H ≥2 → 恢复 = 1.3（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |
| `FlowerColor` (花色) | F, f | 若 `FlowerColor` F =2 → 花色 = #BB00FF（优先级 0）<br>若 `FlowerColor` F =0 → 花色 = #47E3FF（优先级 0）<br>若 `FlowerColor` F =1 → 花色 = #FF7F90（优先级 0） |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**花色、遗传稳定性、生长速度
- **模板位点中部分/间接接入的效果：**香气
- **模板位点中尚无直接游戏效果的效果：**恢复
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 宝石甜莓 (Sweet Gem Berry) — `sweet_gem_berry`

| 字段 | 值 |
| --- | --- |
| 名称 | Sweet Gem Berry / 宝石甜莓 |
| 物种 ID | `StardewGenetics.Base.species.crop.sweet_gem_berry` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)347, (O)StardewGenetics.Base_Seedling_sweet_gem_berry |
| 收获物 ID | (O)417 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_sweet_gem_berry |
| 植株角色 ID | 347, StardewGenetics.Base_Seedling_sweet_gem_berry |
| 原版适宜季节 | 秋 |
| 原版成熟 / 再生 | 24 天成熟（2+4+6+6+6）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`GrowthRate` = a/a；`MarketValue` = V/v；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`GrowthRate` {A, a}；`MarketValue` {V, v}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、酸度、香气、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 18%/v 82%}; `Stability` {S 55%/s 45%}; `Sweetness` {Sw 42.5%/sw 57.5%}; `Yield` {B 8%/b 92%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。
- `rare`: 等位基因分布：5 个位点按每个副本独立抽取；其他模板位点保持固定. 等位基因边际频率: `GrowthRate` {A 10%/a 90%}; `MarketValue` {V 40%/v 60%}; `Stability` {S 60%/s 40%}; `Sweetness` {Sw 65%/sw 35%}; `Yield` {B 10%/b 90%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.35（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、市场价值、额外产量
- **模板位点中部分/间接接入的效果：**甜度
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**stardew.shop:Traveler → `rare`。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 纤维 (Fiber) — `fiber`

| 字段 | 值 |
| --- | --- |
| 名称 | Fiber / 纤维 |
| 物种 ID | `StardewGenetics.Base.species.crop.fiber` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)885, (O)StardewGenetics.Base_Seedling_fiber |
| 收获物 ID | (O)771 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_fiber |
| 植株角色 ID | 885, StardewGenetics.Base_Seedling_fiber |
| 原版适宜季节 | 春、夏、秋、冬 |
| 原版成熟 / 再生 | 7 天成熟（1+2+2+2）；无（一次性收获） |
| 原版收获方式 | 镰刀 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`GrowthRate` = a/a；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`GrowthRate` {A, a}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、持续收获、辣度、再生速度、市场价值、酸度、香气、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `GrowthRate` {A 12%/a 88%}; `Stability` {S 56%/s 44%}; `Yield` {B 13.5%/b 86.5%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**无
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 齐瓜 (Qi Fruit) — `qi_fruit`

| 字段 | 值 |
| --- | --- |
| 名称 | Qi Fruit / 齐瓜 |
| 物种 ID | `StardewGenetics.Base.species.crop.qi_fruit` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)890, (O)StardewGenetics.Base_Seedling_qi_fruit |
| 收获物 ID | (O)889 |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_qi_fruit |
| 植株角色 ID | 890, StardewGenetics.Base_Seedling_qi_fruit |
| 原版适宜季节 | 春、夏、秋、冬 |
| 原版成熟 / 再生 | 4 天成熟（1+1+1+1）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`GrowthRate` = a/a；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`GrowthRate` {A, a}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、市场价值、酸度、营养、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 28.5%/ar 71.5%}; `GrowthRate` {A 10%/a 90%}; `Stability` {S 56%/s 44%}; `Sweetness` {Sw 27.5%/sw 72.5%}; `Yield` {B 13.5%/b 86.5%}. 模板不携带任何参考目标位点，因此没有目标有利副本分布。


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：** 本作物六个参考性状均无。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 胡萝卜 (Carrot) — `carrot`

| 字段 | 值 |
| --- | --- |
| 名称 | Carrot / 胡萝卜 |
| 物种 ID | `StardewGenetics.Base.species.crop.carrot` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)CarrotSeeds, (O)StardewGenetics.Base_Seedling_carrot |
| 收获物 ID | (O)Carrot |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_carrot |
| 植株角色 ID | CarrotSeeds, StardewGenetics.Base_Seedling_carrot |
| 原版适宜季节 | 春 |
| 原版成熟 / 再生 | 3 天成熟（1+1+1）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`Cold` = C/c；`Drought` = D/d；`GrowthRate` = a/a；`Nutrition` = e/e；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`Cold` {C, c}；`Drought` {D, d}；`GrowthRate` {A, a}；`Nutrition` {E, e}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、市场价值、酸度、恢复、抗鸟害、耐暑、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 32%/ar 68%}; `Cold` {C 50%/c 50%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 10%/a 90%}; `Nutrition` {E 20%/e 80%}; `Stability` {S 54%/s 46%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 14%/b 86%}. 目标位点有利副本数分布：耐寒 C copies [0:24%/1:52%/2:24%]; 抗旱 D copies [0:24%/1:52%/2:24%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Cold` (耐寒) | C, c | 若 `Cold` C =1 → 耐寒 = 0.6（优先级 0）<br>若 `Cold` C ≥2 → 耐寒 = 1（优先级 1） |
| `Drought` (抗旱) | D, d | 若 `Drought` D =1 → 抗旱 = 0.6（优先级 0）<br>若 `Drought` D ≥2 → 抗旱 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 模板 | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 模板 | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**耐寒、抗旱、遗传稳定性、生长速度、额外产量
- **模板位点中部分/间接接入的效果：**香气、甜度
- **模板位点中尚无直接游戏效果的效果：**营养
- **自默认始祖的普通育种可达：**ColdTolerance (耐寒)、DroughtTolerance (抗旱)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：HeatTolerance (耐暑)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：ColdTolerance (耐寒)、DroughtTolerance (抗旱)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Cold` c→C (stardew.maturity, weight 0.01)；`Drought` d→D (stardew.maturity, weight 0.01)；仍受稳定性门槛约束。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 夏季南瓜 (Summer Squash) — `summer_squash`

| 字段 | 值 |
| --- | --- |
| 名称 | Summer Squash / 夏季南瓜 |
| 物种 ID | `StardewGenetics.Base.species.crop.summer_squash` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)StardewGenetics.Base_Seedling_summer_squash, (O)SummerSquashSeeds |
| 收获物 ID | (O)SummerSquash |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_summer_squash |
| 植株角色 ID | StardewGenetics.Base_Seedling_summer_squash, SummerSquashSeeds |
| 原版适宜季节 | 夏 |
| 原版成熟 / 再生 | 6 天成熟（1+1+1+1+2）；3 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`ContinuousHarvest` = Ch/Ch；`Drought` = D/d；`GrowthRate` = a/a；`Heat` = T/t；`Nutrition` = e/e；`RegrowthRate` = R/r；`Stability` = S/s；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`ContinuousHarvest` {Ch, ch}；`Drought` {D, d}；`GrowthRate` {A, a}；`Heat` {T, t}；`Nutrition` {E, e}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**辣度、市场价值、酸度、香气、恢复、耐寒、抗鸟害、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `ContinuousHarvest` {Ch 100%/ch 0%}; `Drought` {D 50%/d 50%}; `GrowthRate` {A 14%/a 86%}; `Heat` {T 50%/t 50%}; `Nutrition` {E 20%/e 80%}; `RegrowthRate` {R 18%/r 82%}; `Stability` {S 58%/s 42%}; `Sweetness` {Sw 32%/sw 68%}; `Yield` {B 12%/b 88%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 抗旱 D copies [0:24%/1:52%/2:24%]; 耐暑 T copies [0:24%/1:52%/2:24%]; 再生速度 R copies [0:68%/1:28%/2:4%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Heat` (耐暑) | T, t | 若 `Heat` T =1 → 耐暑 = 0.6（优先级 0）<br>若 `Heat` T ≥2 → 耐暑 = 1（优先级 1） |
| `Drought` (抗旱) | D, d | 若 `Drought` D =1 → 抗旱 = 0.6（优先级 0）<br>若 `Drought` D ≥2 → 抗旱 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 模板 | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 模板 | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、抗旱、遗传稳定性、生长速度、耐暑、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**甜度
- **模板位点中尚无直接游戏效果的效果：**营养
- **自默认始祖的普通育种可达：**HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、BirdResistance (抗鸟害)；模板已有（无需引入）：HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Heat` t→T (stardew.maturity, weight 0.01)；`Drought` d→D (stardew.maturity, weight 0.01)；`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 西兰花 (Broccoli) — `broccoli`

| 字段 | 值 |
| --- | --- |
| 名称 | Broccoli / 西兰花 |
| 物种 ID | `StardewGenetics.Base.species.crop.broccoli` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)BroccoliSeeds, (O)StardewGenetics.Base_Seedling_broccoli |
| 收获物 ID | (O)Broccoli |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_broccoli |
| 植株角色 ID | BroccoliSeeds, StardewGenetics.Base_Seedling_broccoli |
| 原版适宜季节 | 秋 |
| 原版成熟 / 再生 | 8 天成熟（1+2+2+3）；4 天再生 |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Aroma` = ar/ar；`ContinuousHarvest` = Ch/Ch；`GrowthRate` = a/a；`Nutrition` = e/e；`RegrowthRate` = r/r；`Stability` = S/s；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Aroma` {Ar, ar}；`ContinuousHarvest` {Ch, ch}；`GrowthRate` {A, a}；`Nutrition` {E, e}；`RegrowthRate` {R, r}；`Stability` {S, s}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**甜度、辣度、市场价值、酸度、恢复、耐寒、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：25 条，总权重 100. 等位基因边际频率: `Aroma` {Ar 32%/ar 68%}; `ContinuousHarvest` {Ch 100%/ch 0%}; `GrowthRate` {A 12%/a 88%}; `Nutrition` {E 22%/e 78%}; `RegrowthRate` {R 14%/r 86%}; `Stability` {S 54%/s 46%}; `Yield` {B 14%/b 86%}. 目标位点有利副本数分布：持续收获 Ch copies [0:0%/1:0%/2:100%]; 再生速度 R copies [0:72%/1:28%/2:0%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `ContinuousHarvest` (持续收获) | Ch, ch | 若 `ContinuousHarvest` ch ≥1 → 持续收获 = 0（优先级 1）<br>剂量（Codominance，ChromosomeCopies）：Ch=1, ch=0；基线 0；夹取 0–1；优先级 0 |
| `RegrowthRate` (再生速度) | R, r | 若 `RegrowthRate` R ≥1 → 再生速度 = 1.12（优先级 0）<br>若 `RegrowthRate` R ≥2 → 再生速度 = 1.45（优先级 1） |
| `Aroma` (香气) | Ar, ar | 若 `Aroma` Ar ≥1 → 香气 = 0.6（优先级 0）<br>若 `Aroma` Ar ≥2 → 香气 = 0.9（优先级 1） |
| `Nutrition` (营养) | E, e | 若 `Nutrition` E ≥1 → 营养 = 1.15（优先级 0）<br>若 `Nutrition` E ≥2 → 营养 = 1.3（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 模板 | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 模板 | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**持续收获、遗传稳定性、生长速度、再生速度、额外产量
- **模板位点中部分/间接接入的效果：**香气
- **模板位点中尚无直接游戏效果的效果：**营养
- **自默认始祖的普通育种可达：**ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、BirdResistance (抗鸟害)；模板已有（无需引入）：ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`RegrowthRate` r→R (stardew.maturity, weight 0.015)；仍受稳定性门槛约束。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


#### 霜瓜 (Powdermelon) — `powdermelon`

| 字段 | 值 |
| --- | --- |
| 名称 | Powdermelon / 霜瓜 |
| 物种 ID | `StardewGenetics.Base.species.crop.powdermelon` |
| Schema | `StardewGenetics.Base.schema.crop.standard.v1` (v1) |
| 染色体（条数；长度） | 5 (1:1600, 2:1600, 3:1600, 4:1100, 5:1000) |
| 倍性 | 2 初始；存活 2–2；可育 2–2 |
| 种子角色 ID（含幼苗） | (O)PowdermelonSeeds, (O)StardewGenetics.Base_Seedling_powdermelon |
| 收获物 ID | (O)Powdermelon |
| 完整配子 ID | (O)StardewGenetics.Base_Gamete_powdermelon |
| 植株角色 ID | PowdermelonSeeds, StardewGenetics.Base_Seedling_powdermelon |
| 原版适宜季节 | 冬 |
| 原版成熟 / 再生 | 7 天成熟（1+1+1+2+2）；无（一次性收获） |
| 原版收获方式 | 手摘 |


**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：`Cold` = C/C；`GrowthRate` = a/a；`MarketValue` = v/v；`Stability` = S/S；`Sweetness` = sw/sw；`Yield` = b/b。


**模板位点与可用等位基因集合：**`Cold` {C, c}；`GrowthRate` {A, a}；`MarketValue` {V, v}；`Stability` {S, s}；`Sweetness` {Sw, sw}；`Yield` {B, b}。


**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**持续收获、辣度、再生速度、酸度、香气、营养、恢复、抗鸟害、耐暑、抗旱、加工、花色、重组。


##### 始祖群分布

- 默认（`InitialPopulation`）: 加权基因型：24 条，总权重 100. 等位基因边际频率: `Cold` {C 100%/c 0%}; `GrowthRate` {A 14%/a 86%}; `MarketValue` {V 11.5%/v 88.5%}; `Stability` {S 100%/s 0%}; `Sweetness` {Sw 40%/sw 60%}; `Yield` {B 15.5%/b 84.5%}. 目标位点有利副本数分布：耐寒 C copies [0:0%/1:0%/2:100%].


##### 模板位点的表达规则

| 位点 | 等位基因 | 性状 / 剂量规则 |
| --- | --- | --- |
| `GrowthRate` (生长速度) | A, a | 若 `GrowthRate` A ≥1 → 生长速度 = 1.12（优先级 0）<br>若 `GrowthRate` A ≥2 → 生长速度 = 1.45（优先级 1） |
| `Yield` (产量) | B, b | 若 `Yield` B ≥1 → 额外产量 = 0.1（优先级 0）<br>若 `Yield` B ≥2 → 额外产量 = 0.4（优先级 1） |
| `Sweetness` (甜度) | Sw, sw | 若 `Sweetness` Sw ≥1 → 甜度 = 0.6（优先级 0）<br>若 `Sweetness` Sw ≥2 → 甜度 = 0.9（优先级 1） |
| `MarketValue` (市场价值) | V, v | 若 `MarketValue` V ≥1 → 市场价值 = 1.1（优先级 0）<br>若 `MarketValue` V ≥2 → 市场价值 = 1.35（优先级 1） |
| `Cold` (耐寒) | C, c | 若 `Cold` C =1 → 耐寒 = 0.6（优先级 0）<br>若 `Cold` C ≥2 → 耐寒 = 1（优先级 1） |
| `Stability` (稳定性) | S, s | 剂量（Codominance，ChromosomeCopies）：S=1, s=0；基线 0；夹取 0–1；优先级 0 |


**适用于本作物的互作**（Core 按原始基因型快照应用）：

- `segregation` → `recombination_rate`: 始终 加 0.1 (priority 0).
- `segregation` → `recombination_rate`: `Recombination` Rm ≥1 加 0.05 (priority 1).


##### Core 表型：按有利副本数（参考性状）

| 性状 | 位点状态 | 0 | 1 | 2 | 3 | 4 |
| --- | --- | --- | --- | --- | --- | --- |
| ColdTolerance (耐寒) | 模板 | 0% | 60% | 100% | — | — |
| HeatTolerance (耐暑) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| DroughtTolerance (抗旱) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| ContinuousHarvest (持续收获) | 仅 Schema（不在模板） | 0 | 0 | 1 | — | — |
| BirdResistance (抗鸟害) | 仅 Schema（不在模板） | 0% | 60% | 100% | — | — |
| RegrowthRate (再生速度) | 仅 Schema（不在模板） | ×1 | ×1.12 | ×1.45 | — | — |


这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。


##### 已接入效果与获取途径

- **模板位点中已接入游戏/Core 路径的效果：**耐寒、遗传稳定性、生长速度、市场价值、额外产量
- **模板位点中部分/间接接入的效果：**甜度
- **模板位点中尚无直接游戏效果的效果：**无
- **自默认始祖的普通育种可达：**ColdTolerance (耐寒)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：ColdTolerance (耐寒)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **有利自然突变规则：**`Cold` c→C (stardew.maturity, weight 0.01)；仍受稳定性门槛约束。
- **官方始祖来源映射：**无。
- **命名始祖群中的有利路线：**没有任何参考目标位点具有正频率。


### 6. 育种规划示例


以下六个示例使用与矩阵相同的作物模型、Core 表型与官方阈值。它们是规划草图，不是新规则或保证；游戏内材料资格、供体授权、背包容量、费用、科研可见性和事务检查仍然生效。提交材料或金币前请以游戏内预测/预览为准。


#### 防风草 (Parsnip) — `parsnip`


**参考快照：** 倍性 2（存活/可育 2–2）；原版季节：春；原版成熟 4 天，再生 无；模板参考位点：无。


##### 多季节适应

- ColdTolerance (耐寒): 秋, 冬 (grow/survive ≥50%: 1 副本; plant ≥75%: 2 副本); 路线：仅工程；使用已授权供体（甘蓝菜）。Lv8 向两枚融合配子插入；Lv5 在两侧替换 3 号染色体。
- HeatTolerance (耐暑): 夏, 秋 (grow/survive ≥50%: 1 副本; plant ≥75%: 2 副本); 路线：仅工程；使用已授权供体（甜瓜）。Lv8 向两枚融合配子插入；Lv5 在两侧替换 3 号染色体。
- **四季展望：** 四个季节均有原版或已登记位点路径，前提是满足副本阈值（播种阈值仍需达到指定副本数）。

##### 持续收获

- ContinuousHarvest (持续收获): 全部 2 个真实副本必须为 Ch；任一 ch/缺失副本都会抑制。 周期：原本一次性收获；全部副本 Ch 完整表达后，无 R 时新周期为 4 天；最大 R ×1.45 时为 3 天（下限 3 天）。 路线：模板与始祖群均没有，仅工程可得。使用 Lv8，把供体位点插入两枚融合配子（需已授权供体：青豆）；或 Lv5 在两侧替换 1 号染色体。

##### 抗鸟害

- BirdResistance (抗鸟害): 副本数：1 = 60%，2+ = 100%；要达到 100% 需 2 个及以上，而非只保留 1 个。  路线：模板与始祖群均没有，仅工程可得。使用 Lv8，把供体位点插入两枚融合配子（需已授权供体：土豆）；或 Lv5 在两侧替换 3 号染色体。

##### 综合路线与限制

- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **操作顺序：** 先固定始祖群已有的性状；再逐个或按兼容组合引入缺失位点，并检查两枚融合配子的位点集合。若需保留同染色体其他位点，缺失位点优先使用 Lv8；融合后确认存活与完整结构，再自交/杂交并选育到所需副本数。自然突变不能创建缺失位点或 Ch/Br 等位基因。具体费用、可用性与可见性以游戏内预览为准。

#### 土豆 (Potato) — `potato`


**参考快照：** 倍性 2（存活/可育 2–2）；原版季节：春；原版成熟 6 天，再生 无；模板参考位点：BirdResistance (抗鸟害)。


##### 多季节适应

- ColdTolerance (耐寒): 秋, 冬 (grow/survive ≥50%: 1 副本; plant ≥75%: 2 副本); 路线：仅工程；使用已授权供体（甘蓝菜）。Lv8 向两枚融合配子插入；Lv5 在两侧替换 3 号染色体。
- HeatTolerance (耐暑): 夏, 秋 (grow/survive ≥50%: 1 副本; plant ≥75%: 2 副本); 路线：仅工程；使用已授权供体（甜瓜）。Lv8 向两枚融合配子插入；Lv5 在两侧替换 3 号染色体。
- **四季展望：** 四个季节均有原版或已登记位点路径，前提是满足副本阈值（播种阈值仍需达到指定副本数）。

##### 持续收获

- ContinuousHarvest (持续收获): 全部 2 个真实副本必须为 Ch；任一 ch/缺失副本都会抑制。 周期：原本一次性收获；全部副本 Ch 完整表达后，无 R 时新周期为 6 天；最大 R ×1.45 时为 5 天（下限 5 天）。 路线：模板与始祖群均没有，仅工程可得。使用 Lv8，把供体位点插入两枚融合配子（需已授权供体：青豆）；或 Lv5 在两侧替换 1 号染色体。

##### 抗鸟害

- BirdResistance (抗鸟害): 副本数：1 = 60%，2+ = 100%；要达到 100% 需 2 个及以上，而非只保留 1 个。  路线：模板已携带，默认始祖群包含有利等位基因。从默认/命名群体选择携带者并自交/杂交到所需副本数；不要指望突变在缺失位点处创建额外副本。

##### 综合路线与限制

- **自默认始祖的普通育种可达：**BirdResistance (抗鸟害)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、RegrowthRate (再生速度)；模板已有（无需引入）：BirdResistance (抗鸟害)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **操作顺序：** 先固定始祖群已有的性状；再逐个或按兼容组合引入缺失位点，并检查两枚融合配子的位点集合。若需保留同染色体其他位点，缺失位点优先使用 Lv8；融合后确认存活与完整结构，再自交/杂交并选育到所需副本数。自然突变不能创建缺失位点或 Ch/Br 等位基因。具体费用、可用性与可见性以游戏内预览为准。

#### 花椰菜 (Cauliflower) — `cauliflower`


**参考快照：** 倍性 2（存活/可育 2–2）；原版季节：春；原版成熟 12 天，再生 无；模板参考位点：无。


##### 多季节适应

- ColdTolerance (耐寒): 秋, 冬 (grow/survive ≥50%: 1 副本; plant ≥75%: 2 副本); 路线：仅工程；使用已授权供体（甘蓝菜）。Lv8 向两枚融合配子插入；Lv5 在两侧替换 3 号染色体。
- HeatTolerance (耐暑): 夏, 秋 (grow/survive ≥50%: 1 副本; plant ≥75%: 2 副本); 路线：仅工程；使用已授权供体（甜瓜）。Lv8 向两枚融合配子插入；Lv5 在两侧替换 3 号染色体。
- **四季展望：** 四个季节均有原版或已登记位点路径，前提是满足副本阈值（播种阈值仍需达到指定副本数）。

##### 持续收获

- ContinuousHarvest (持续收获): 全部 2 个真实副本必须为 Ch；任一 ch/缺失副本都会抑制。 周期：原本一次性收获；全部副本 Ch 完整表达后，无 R 时新周期为 12 天；最大 R ×1.45 时为 9 天（下限 9 天）。 路线：模板与始祖群均没有，仅工程可得。使用 Lv8，把供体位点插入两枚融合配子（需已授权供体：青豆）；或 Lv5 在两侧替换 1 号染色体。

##### 抗鸟害

- BirdResistance (抗鸟害): 副本数：1 = 60%，2+ = 100%；要达到 100% 需 2 个及以上，而非只保留 1 个。  路线：模板与始祖群均没有，仅工程可得。使用 Lv8，把供体位点插入两枚融合配子（需已授权供体：土豆）；或 Lv5 在两侧替换 3 号染色体。

##### 综合路线与限制

- **自默认始祖的普通育种可达：**六个参考性状均不可达。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)；模板已有（无需引入）：无。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **操作顺序：** 先固定始祖群已有的性状；再逐个或按兼容组合引入缺失位点，并检查两枚融合配子的位点集合。若需保留同染色体其他位点，缺失位点优先使用 Lv8；融合后确认存活与完整结构，再自交/杂交并选育到所需副本数。自然突变不能创建缺失位点或 Ch/Br 等位基因。具体费用、可用性与可见性以游戏内预览为准。

#### 草莓 (Strawberry) — `strawberry`


**参考快照：** 倍性 4（存活/可育 3–5）；原版季节：春；原版成熟 8 天，再生 4 天；模板参考位点：ContinuousHarvest (持续收获), BirdResistance (抗鸟害), RegrowthRate (再生速度)。


##### 多季节适应

- ColdTolerance (耐寒): 不可用：当前 Schema 未登记该位点；Lv5/Lv8 不能引入。
- HeatTolerance (耐暑): 不可用：当前 Schema 未登记该位点；Lv5/Lv8 不能引入。
- 按当前 Schema 的抗性位点，无法从原版季节集合扩展多季节。
- **四季展望：** 夏、秋、冬 在当前 Schema 下仍不可用；没有 Lv5/Lv8 路径可添加缺失的抗性位点。

##### 持续收获

- ContinuousHarvest (持续收获): 全部 4 个真实副本必须为 Ch；任一 ch/缺失副本都会抑制。 周期：全部副本为 Ch 时，原版重复收获采用基础 4 天，R 按 max(1, round(天数 / 速度, AwayFromZero)) 缩短；未完整表达时按一次性收获处理。 路线：模板已携带，默认始祖群包含有利等位基因。从默认/命名群体选择携带者并自交/杂交到所需副本数；不要指望突变在缺失位点处创建额外副本。

##### 抗鸟害

- BirdResistance (抗鸟害): 副本数：1 = 60%，2+ = 100%；要达到 100% 需 2 个及以上，而非只保留 1 个。  路线：模板已携带，默认始祖群包含有利等位基因。从默认/命名群体选择携带者并自交/杂交到所需副本数；不要指望突变在缺失位点处创建额外副本。

##### 综合路线与限制

- **自默认始祖的普通育种可达：**ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：六个参考性状均无；模板已有（无需引入）：ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)。
- **操作顺序：** 先固定始祖群已有的性状；再逐个或按兼容组合引入缺失位点，并检查两枚融合配子的位点集合。若需保留同染色体其他位点，缺失位点优先使用 Lv8；融合后确认存活与完整结构，再自交/杂交并选育到所需副本数。自然突变不能创建缺失位点或 Ch/Br 等位基因。具体费用、可用性与可见性以游戏内预览为准。

#### 西红柿 (Tomato) — `tomato`


**参考快照：** 倍性 2（存活/可育 2–2）；原版季节：夏；原版成熟 11 天，再生 4 天；模板参考位点：ContinuousHarvest (持续收获), RegrowthRate (再生速度)。


##### 多季节适应

- ColdTolerance (耐寒): 春, 秋 (grow/survive ≥50%: 1 副本; plant ≥75%: 2 副本); 冬 (grow/survive ≥75%: 2 副本; plant ≥100%: 2 副本); 路线：仅工程；使用已授权供体（甘蓝菜）。Lv8 向两枚融合配子插入；Lv5 在两侧替换 3 号染色体。
- HeatTolerance (耐暑): 按官方矩阵，即使完整表达也不会为本作物原版季节集合增加新季节。
- **四季展望：** 四个季节均有原版或已登记位点路径，前提是满足副本阈值（播种阈值仍需达到指定副本数）。

##### 持续收获

- ContinuousHarvest (持续收获): 全部 2 个真实副本必须为 Ch；任一 ch/缺失副本都会抑制。 周期：全部副本为 Ch 时，原版重复收获采用基础 4 天，R 按 max(1, round(天数 / 速度, AwayFromZero)) 缩短；未完整表达时按一次性收获处理。 路线：模板已携带，默认始祖群包含有利等位基因。从默认/命名群体选择携带者并自交/杂交到所需副本数；不要指望突变在缺失位点处创建额外副本。

##### 抗鸟害

- BirdResistance (抗鸟害): 副本数：1 = 60%，2+ = 100%；要达到 100% 需 2 个及以上，而非只保留 1 个。  路线：模板与始祖群均没有，仅工程可得。使用 Lv8，把供体位点插入两枚融合配子（需已授权供体：土豆）；或 Lv5 在两侧替换 3 号染色体。

##### 综合路线与限制

- **自默认始祖的普通育种可达：**ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：ColdTolerance (耐寒)、HeatTolerance (耐暑)、DroughtTolerance (抗旱)、BirdResistance (抗鸟害)；模板已有（无需引入）：ContinuousHarvest (持续收获)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**六个参考性状均无。
- **操作顺序：** 先固定始祖群已有的性状；再逐个或按兼容组合引入缺失位点，并检查两枚融合配子的位点集合。若需保留同染色体其他位点，缺失位点优先使用 Lv8；融合后确认存活与完整结构，再自交/杂交并选育到所需副本数。自然突变不能创建缺失位点或 Ch/Br 等位基因。具体费用、可用性与可见性以游戏内预览为准。

#### 葡萄 (Grape) — `grape`


**参考快照：** 倍性 3（存活/可育 2–4）；原版季节：秋；原版成熟 10 天，再生 3 天；模板参考位点：ColdTolerance (耐寒), ContinuousHarvest (持续收获), BirdResistance (抗鸟害), RegrowthRate (再生速度)。


##### 多季节适应

- ColdTolerance (耐寒): 春, 冬 (grow/survive ≥50%: 2 副本; plant ≥75%: 2 副本); 路线：模板/始祖群可提供；自交/杂交并选育到所需副本数。
- HeatTolerance (耐暑): 不可用：当前 Schema 未登记该位点；Lv5/Lv8 不能引入。
- **四季展望：** 夏 在当前 Schema 下仍不可用；没有 Lv5/Lv8 路径可添加缺失的抗性位点。

##### 持续收获

- ContinuousHarvest (持续收获): 全部 3 个真实副本必须为 Ch；任一 ch/缺失副本都会抑制。 周期：全部副本为 Ch 时，原版重复收获采用基础 3 天，R 按 max(1, round(天数 / 速度, AwayFromZero)) 缩短；未完整表达时按一次性收获处理。 路线：模板已携带，默认始祖群包含有利等位基因。从默认/命名群体选择携带者并自交/杂交到所需副本数；不要指望突变在缺失位点处创建额外副本。

##### 抗鸟害

- BirdResistance (抗鸟害): 副本数：1 = 60%，2+ = 100%；要达到 100% 需 2 个及以上，而非只保留 1 个。  路线：模板已携带，默认始祖群包含有利等位基因。从默认/命名群体选择携带者并自交/杂交到所需副本数；不要指望突变在缺失位点处创建额外副本。

##### 综合路线与限制

- **自默认始祖的普通育种可达：**ColdTolerance (耐寒)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)。
- **Lv5/Lv8 工程范围：** 经兼容供体新引入：六个参考性状均无；模板已有（无需引入）：ColdTolerance (耐寒)、ContinuousHarvest (持续收获)、BirdResistance (抗鸟害)、RegrowthRate (再生速度)。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。
- **当前 Schema 下不可用：**HeatTolerance (耐暑)、DroughtTolerance (抗旱)。
- **操作顺序：** 先固定始祖群已有的性状；再逐个或按兼容组合引入缺失位点，并检查两枚融合配子的位点集合。若需保留同染色体其他位点，缺失位点优先使用 Lv8；融合后确认存活与完整结构，再自交/杂交并选育到所需副本数。自然突变不能创建缺失位点或 Ch/Br 等位基因。具体费用、可用性与可见性以游戏内预览为准。

### 7. 生成、依赖与一致性检查


生成器是位于 `tools/CropDocs` 的独立 .NET 控制台工具（与 Core 同为 `net6.0` 目标框架），仅引用 Core 项目加载目录、校验 Schema 并计算表型；不引用游戏、SMAPI、Host、Base 或第三方程序集，也不新增运行时模组依赖。它刻意不加入解决方案，因此不改变正常模组构建与包内容。


**命令（从仓库根目录运行）：**

```powershell
dotnet build tools/CropDocs/CropDocs.csproj -c Release
dotnet run --project tools/CropDocs -c Release --
dotnet run --project tools/CropDocs -c Release -- --check
```


不带 `--check` 时，工具原子写入 `Docs/Other/Player/CROPS.md`；带 `--check` 时在内存生成并逐字节比较，仅完全一致时退出 0，存在差异或文件缺失时退出 1 且不写入。可用 `--output <路径>` 指向其他路径（相对仓库根目录）。缺失文件、非法 JSON、Schema/定义不匹配、缺失本地化/占位定义、策略无法解析、缺少原版条目或代表基因型非法时，均给出明确错误。


**输入与计算路径：**

- `StardewGenetics.Base/assets/genetics.json` — formal Schemas, species/templates, founder populations, bindings, effects, traits, dosage, mutations, interactions and development rules.
- `StardewGenetics.Base/assets/founder_sources.json` — official source-to-founder-population mappings; wild mappings are marked reserved.
- `StardewGenetics.Base/Gameplay/CropResistanceRules.cs` — official season-extension matrix and drought thresholds, parsed directly from `CropResistanceRules.OfficialPolicy`; no second balance definition is kept by this tool.
- `StardewGenetics.Base/i18n/default.json` and `zh.json` — crop, locus and effect display names in both languages.
- `tools/CropDocs/data/vanilla_crops.json` — compact, deterministic snapshot of the vanilla crops' seasons, `DaysInPhase`, `RegrowDays` and harvest method, decoded from the installed Stardew Valley `1.6.15.24356` `Content/Data/Crops.xnb` (XNB SHA-256 `F8A4479265A9218BADF47D3324BFE6F2BE3F0EDE453CB06DB278CF77721AA4C8`). It carries no genetic rules or names.
- Core `IGeneticsQuery.EvaluatePhenotype` — used for every dose/ceiling table; representative genotypes are built from the official template by setting the target locus copies, then validated before evaluation.


同一分析模型先渲染英文、后渲染中文；两种语言具有相同的表格行、作物顺序与数值。输出不含时间戳、主机名、绝对路径或随机值，因此重复运行产生相同字节。正式遗传资产/策略/本地化/游戏数据变化后，请重新生成并运行 `--check`；差异审查与自动化/实机状态应分别记录。
