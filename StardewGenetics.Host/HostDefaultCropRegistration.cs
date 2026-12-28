using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Host;

/// <summary>最终游戏作物数据已确认的种子与收获对象；不修改游戏资产。</summary>
internal sealed record HostDefaultCropCandidate(string SeedId,string HarvestId,bool OrdinarySeed,bool Regrows=false);

/// <summary>自动模板作物的独立配子物品定义标识（仅数据，不含游戏类型）。</summary>
internal sealed record HostDefaultCropGameteItem(string ItemId,string QualifiedItemId,string SpeciesId,string SeedId);

/// <summary>在显式注册完成后、规则冻结前为未映射常规作物注册独立物种，复用模板结构和领域规则。</summary>
internal static class HostDefaultCropRegistration
{
    private const string Adapter="stardew";
    internal const string AutoGameteItemPrefix="StardewGenetics.Host_Gamete_";
    internal const string AutoGameteTextureAsset="Mods/StardewGenetics.Host/Sprites/auto_gamete";
    internal const string AutoGameteModContentPath="assets/sprites/auto_gamete.png";
    internal const string AutoGameteName="Complete Genetic Gamete";
    internal const string AutoGameteDescription="A complete gamete preserving its real chromosomes, copy positions, alleles and genetic origin.";
    private static readonly HashSet<string> ExcludedSeeds=new(StringComparer.Ordinal)
    {
        "495","496","497","498","770","MixedFlowerSeeds"
    };

    /// <summary>仅接受普通 Object ID；规范化游戏收获数据的可选 (O) 前缀。</summary>
    internal static string? ObjectId(string? id)
    {
        if(string.IsNullOrWhiteSpace(id)||id!=id.Trim())return null;
        if(id.StartsWith("(O)",StringComparison.Ordinal))id=id[3..];
        return id.Length==0||id.StartsWith("(",StringComparison.Ordinal)?null:id;
    }

    /// <summary>由固定所有者和完整种子 ID 派生，不依赖名称、遍历顺序、季节或存档。</summary>
    internal static string SpeciesId(string owner,string seedId)=>
        owner+".species.crop.auto."+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(seedId))).ToLowerInvariant();

    /// <summary>由模组所有者与完整种子 ID 派生稳定独立物品 ID；不依赖名称、顺序或游戏内注册先后。</summary>
    internal static string GameteItemId(string owner,string seedId)
    {
        if(string.IsNullOrWhiteSpace(owner)||string.IsNullOrWhiteSpace(seedId))
            throw new ArgumentException("Owner and seed ID are required for an automatic crop gamete item.");
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(owner+"\u001f"+seedId))).ToLowerInvariant();
        return AutoGameteItemPrefix+hash[..32];
    }

    internal static string GameteQualifiedItemId(string owner,string seedId)=> "(O)"+GameteItemId(owner,seedId);

    /// <summary>供游戏资产层在规则冻结前创建自动配子物品定义；与实际 Register 使用同一候选筛选。</summary>
    internal static IReadOnlyList<HostDefaultCropGameteItem> GameteItemsFor(
        IEnumerable<HostDefaultCropCandidate>? crops,IEnumerable<SpeciesBinding>? bindings,string owner)
    {
        if(string.IsNullOrWhiteSpace(owner))return Array.Empty<HostDefaultCropGameteItem>();
        return SelectCandidates(crops,bindings,null).Select(crop=>new HostDefaultCropGameteItem(
            GameteItemId(owner,crop.SeedId),GameteQualifiedItemId(owner,crop.SeedId),
            SpeciesId(owner,crop.SeedId),crop.SeedId)).ToArray();
    }

    private static HostDefaultCropCandidate[] SelectCandidates(IEnumerable<HostDefaultCropCandidate>? crops,
        IEnumerable<SpeciesBinding>? bindings,Action<string>? diagnostic)
    {
        var reserved=new HashSet<string>((bindings??Array.Empty<SpeciesBinding>()).Where(binding=>binding!=null&&
                binding.AdapterId==Adapter).Select(binding=>ObjectId(binding.ObjectId)).OfType<string>(),
            StringComparer.Ordinal);
        var allCrops=(crops??Array.Empty<HostDefaultCropCandidate>()).Where(crop=>crop!=null&&
                !string.IsNullOrEmpty(crop.SeedId)&&!string.IsNullOrEmpty(crop.HarvestId)&&
                ObjectId(crop.SeedId)==crop.SeedId&&ObjectId(crop.HarvestId)==crop.HarvestId&&
                !ExcludedSeeds.Contains(crop.SeedId)).Distinct().ToArray();
        var candidates=allCrops.Where(crop=>!reserved.Contains(crop.SeedId)&&!reserved.Contains(crop.HarvestId)).ToArray();
        var usage=allCrops.SelectMany(crop=>new[]{crop.SeedId,crop.HarvestId}.Distinct(StringComparer.Ordinal)
                .Select(id=>(Id:id,Seed:crop.SeedId))).GroupBy(pair=>pair.Id,StringComparer.Ordinal)
            .ToDictionary(group=>group.Key,group=>group.Select(pair=>pair.Seed).Distinct(StringComparer.Ordinal).Count(),
                StringComparer.Ordinal);
        var seedUsage=allCrops.GroupBy(crop=>crop.SeedId,StringComparer.Ordinal)
            .ToDictionary(group=>group.Key,group=>group.Count(),StringComparer.Ordinal);
        var selected=new List<HostDefaultCropCandidate>();
        foreach(var crop in candidates.OrderBy(crop=>crop.SeedId,StringComparer.Ordinal)
            .ThenBy(crop=>crop.HarvestId,StringComparer.Ordinal))
        {
            if(!crop.OrdinarySeed||seedUsage[crop.SeedId]!=1||usage[crop.SeedId]!=1||usage[crop.HarvestId]!=1)
            {
                diagnostic?.Invoke($"Default crop genetics skipped unsupported or ambiguous crop '{crop.SeedId}' -> '{crop.HarvestId}'.");
                continue;
            }
            selected.Add(crop);
        }
        return selected.ToArray();
    }

    internal static int Register(GeneticsCore core,IGeneticsRegistry registry,string owner,
        string templateSpeciesId,IEnumerable<HostDefaultCropCandidate> crops,Action<string> diagnostic)
    {
        if(string.IsNullOrWhiteSpace(templateSpeciesId)||
            !templateSpeciesId.StartsWith(owner+".",StringComparison.Ordinal)||
            !core.Definitions.TryGetSpecies(templateSpeciesId,out var template)||template==null)
        {
            diagnostic("Default crop template species is missing or outside the configured owner namespace.");
            return 0;
        }
        var development=core.Development.Export().SingleOrDefault(rule=>rule.SpeciesId==templateSpeciesId);
        var reproduction=core.ReproductionRules.ForSpecies(templateSpeciesId)
            .Where(rule=>rule.CompatibleSpecies.Count==0).ToArray();
        var self=reproduction.Where(rule=>rule.Mode==ReproductionMode.SelfFertilization&&
            rule.Transfer==TransferMode.Pollination).ToArray();
        var cross=reproduction.Where(rule=>rule.Mode==ReproductionMode.CrossFertilization&&
            rule.Transfer==TransferMode.Pollination).ToArray();
        var clone=reproduction.Where(rule=>rule.Mode==ReproductionMode.Clonal&&
            rule.Transfer==TransferMode.Direct).ToArray();
        if(development==null||self.Length!=1||cross.Length!=1||clone.Length!=1)
        {
            diagnostic("Default crop template must define development, self/cross pollination and cloning.");
            return 0;
        }

        // 任何显式对象角色、载体或植株映射均优先（包括代码注册）；不填补部分映射。
        var candidates=SelectCandidates(crops,core.Bindings.Export(),diagnostic);
        core.InheritanceDefinitions.TryGetCapability(templateSpeciesId,out var inheritance);
        int registered=0;

        // 注册失败不发布部分候选 Core；不吞掉注册错误。
        static void Require(RegistrationStatus status,string id)
        {
            if(status!=RegistrationStatus.Registered)
                throw new InvalidOperationException($"Default crop genetics registration failed: {id} ({status}).");
        }

        foreach(var crop in candidates)
        {
            string species=SpeciesId(owner,crop.SeedId);
            if(core.Definitions.TryGetSpecies(species,out _))
            {
                diagnostic($"Default crop genetics skipped '{crop.SeedId}': generated species ID is already explicitly defined.");
                continue;
            }
            Require(registry.RegisterSpecies(CompleteContinuousCrop(template,crop.Regrows,core) with
            {
                Id=species,FounderPopulations=null
            }),species);
            Require(registry.RegisterDevelopment(development with { SpeciesId=species }),species);
            foreach(var (rule,suffix) in new[]{(self[0],"self"),(cross[0],"cross"),(clone[0],"clone")})
                Require(registry.RegisterReproduction(rule with
                {
                    Id=species+".reproduction."+suffix,SpeciesId=species,
                    CompatibleSpecies=Array.Empty<string>()
                }),species);
            if(inheritance!=null)
                Require(registry.RegisterInheritanceCapability(inheritance with
                {
                    SpeciesId=species,
                    ExtractionSourceRoles=inheritance.ExtractionSourceRoles
                        .Where(role=>role==MaterialRoles.Seed||role==MaterialRoles.Harvest).ToArray(),
                    EditableRoles=inheritance.EditableRoles
                        .Where(role=>role==MaterialRoles.Seed||role==MaterialRoles.Harvest).ToArray()
                }),species);
            string seed="(O)"+crop.SeedId,harvest="(O)"+crop.HarvestId;
            // 自动模板作物获得独立、确定性的 Host 配子物品 ID；不再复用种子 ID 或叠加到种子角色。
            foreach(var (id,role) in new[]{
                (seed,MaterialRoles.Seed),(seed,MaterialRoles.Item),(crop.SeedId,MaterialRoles.Plant),
                (harvest,MaterialRoles.Harvest),(harvest,MaterialRoles.Item),
                (GameteQualifiedItemId(owner,crop.SeedId),MaterialRoles.Gamete)
            }.Distinct())
                Require(registry.RegisterBinding(new SpeciesBinding(Adapter,id,role,species)),species);
            registered++;
        }
        return registered;
    }

    /// <summary>
    /// 第三方默认模板可能来自一次性作物，缺少可持续生长所需的连续收获与再生速度位点。
    /// 仅在模板和位点定义允许时补入最保守的默认纯合基因型，不覆盖模板已提供的位点。
    /// </summary>
    private static SpeciesDefinition CompleteContinuousCrop(SpeciesDefinition template,bool regrows,
        GeneticsCore core)
    {
        if(!regrows||!core.Definitions.TryGetSchema(template.Schema,out var schema)||schema==null)
            return template;
        var genes=new Dictionary<string,IReadOnlyList<string>>(template.InitialGenes,StringComparer.Ordinal);
        var added=new List<string>();
        foreach(var (locusId,allele) in new[]{("ContinuousHarvest","Ch"),("RegrowthRate","r")})
        {
            if(genes.ContainsKey(locusId))continue;
            var locus=schema.Loci.FirstOrDefault(item=>string.Equals(item.Id,locusId,StringComparison.Ordinal));
            if(locus==null||!locus.Alleles.Any(item=>string.Equals(item.Id,allele,StringComparison.Ordinal)))continue;
            genes.Add(locusId,Array.AsReadOnly(Enumerable.Repeat(allele,template.InitialPloidy).ToArray()));
            added.Add(locusId);
        }
        if(added.Count==0)return template;
        var population=template.InitialPopulation.Select(entry=>
        {
            var entryGenes=new Dictionary<string,IReadOnlyList<string>>(entry.Genes,StringComparer.Ordinal);
            foreach(var locusId in added)entryGenes.Add(locusId,genes[locusId]);
            return entry with
            {
                Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(entryGenes)
            };
        }).ToArray();
        return template with
        {
            InitialGenes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
            InitialPopulation=Array.AsReadOnly(population)
        };
    }
}
