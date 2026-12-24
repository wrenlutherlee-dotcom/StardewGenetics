using System.Security.Cryptography;
using System.Text;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Host;

/// <summary>最终游戏作物数据已确认的种子与收获对象；不修改游戏资产。</summary>
internal sealed record HostDefaultCropCandidate(string SeedId,string HarvestId,bool OrdinarySeed);

/// <summary>在显式注册完成后、规则冻结前为未映射常规作物注册独立物种，复用模板结构和领域规则。</summary>
internal static class HostDefaultCropRegistration
{
    private const string Adapter="stardew";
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
        var reserved=new HashSet<string>(core.Bindings.Export()
            .Where(binding=>binding.AdapterId==Adapter)
            .Select(binding=>ObjectId(binding.ObjectId)).OfType<string>(),StringComparer.Ordinal);
        var allCrops=crops.Where(crop=>!string.IsNullOrEmpty(crop.SeedId)&&
                !string.IsNullOrEmpty(crop.HarvestId)&&ObjectId(crop.SeedId)==crop.SeedId&&
                ObjectId(crop.HarvestId)==crop.HarvestId&&!ExcludedSeeds.Contains(crop.SeedId))
            .Distinct().ToArray();
        var candidates=allCrops.Where(crop=>!reserved.Contains(crop.SeedId)&&
            !reserved.Contains(crop.HarvestId)).ToArray();
        // 对所有有效数据记录检查身份冲突，包括只有一侧显式映射的其他作物。
        var usage=allCrops.SelectMany(crop=>new[]{crop.SeedId,crop.HarvestId}
                .Distinct(StringComparer.Ordinal).Select(id=>(Id:id,Seed:crop.SeedId)))
            .GroupBy(pair=>pair.Id,StringComparer.Ordinal)
            .ToDictionary(group=>group.Key,group=>group.Select(pair=>pair.Seed)
                .Distinct(StringComparer.Ordinal).Count(),StringComparer.Ordinal);
        var seedUsage=allCrops.GroupBy(crop=>crop.SeedId,StringComparer.Ordinal)
            .ToDictionary(group=>group.Key,group=>group.Count(),StringComparer.Ordinal);
        core.InheritanceDefinitions.TryGetCapability(templateSpeciesId,out var inheritance);
        int registered=0;

        // 注册失败不发布部分候选 Core；不吞掉注册错误。
        static void Require(RegistrationStatus status,string id)
        {
            if(status!=RegistrationStatus.Registered)
                throw new InvalidOperationException($"Default crop genetics registration failed: {id} ({status}).");
        }

        foreach(var crop in candidates.OrderBy(crop=>crop.SeedId,StringComparer.Ordinal)
            .ThenBy(crop=>crop.HarvestId,StringComparer.Ordinal))
        {
            if(!crop.OrdinarySeed||seedUsage[crop.SeedId]!=1||
                usage[crop.SeedId]!=1||usage[crop.HarvestId]!=1)
            {
                diagnostic($"Default crop genetics skipped unsupported or ambiguous crop '{crop.SeedId}' -> '{crop.HarvestId}'.");
                continue;
            }
            string species=SpeciesId(owner,crop.SeedId);
            if(core.Definitions.TryGetSpecies(species,out _))
            {
                diagnostic($"Default crop genetics skipped '{crop.SeedId}': generated species ID is already explicitly defined.");
                continue;
            }
            Require(registry.RegisterSpecies(template with { Id=species,FounderPopulations=null }),species);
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
            foreach(var (id,role) in new[]{
                (seed,MaterialRoles.Seed),(seed,MaterialRoles.Item),(crop.SeedId,MaterialRoles.Plant),
                (harvest,MaterialRoles.Harvest),(harvest,MaterialRoles.Item)
            }.Distinct())
                Require(registry.RegisterBinding(new SpeciesBinding(Adapter,id,role,species)),species);
            registered++;
        }
        return registered;
    }
}
