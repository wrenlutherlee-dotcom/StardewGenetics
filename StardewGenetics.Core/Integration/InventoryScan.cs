using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Inheritance;

namespace StardewGenetics.Core.Integration;

public sealed record ObservedInventorySlot(InventoryAddress Address,string? Binding,int Quantity,
    string? SpeciesId=null,GeneticMaterialKind? Kind=null,string? PhysicalFingerprint=null,bool RequireSpeciesMapping=false,string? CarrierDefinitionId=null)
{
    /// <summary>B6.2 起已装载单等位基因承载物的版本化绑定原文；与材料 Binding 互斥</summary>
    public string? InheritanceCarrierBinding {get;init;}
    /// <summary>承载物物品的实际资源物品 ID，用于校验载荷 ResourceId 与物品一致</summary>
    public string? CarrierResourceId {get;init;}
}
public sealed record InventoryScanIssue(InventoryAddress Address,string Code);
public sealed record InventoryScanResult(GeneticInventorySnapshot? Snapshot,IReadOnlyList<InventoryScanIssue> Issues);

/// <summary>尚未登记但已由内容映射明确归属物种的实体材料候选。</summary>
public sealed record UnboundMaterialCandidate(
    InventoryAddress Address,string SpeciesId,int Quantity,string PhysicalFingerprint);

/// <summary>只读发现结果；任何异常都会阻止调用方使用候选列表。</summary>
public sealed record UnboundMaterialDiscoveryResult(
    IReadOnlyList<UnboundMaterialCandidate> Candidates,
    IReadOnlyList<InventoryScanIssue> Issues);

/// <summary>只读扫描指定容器范围；存在异常时不产生可提交快照。</summary>
public static class InventoryScan
{
    /// <summary>
    /// 从一次完整观察中发现尚未绑定、且具有显式物种映射的实体材料。
    /// 已绑定物品必须先通过 Scan 验证；本方法不创建遗传记录，也不修改物品。
    /// </summary>
    public static UnboundMaterialDiscoveryResult DiscoverUnbound(
        string adapterId,
        IEnumerable<ObservedInventorySlot> observed,
        Func<string,bool> speciesExists)
    {
        if(string.IsNullOrWhiteSpace(adapterId))
            throw new ArgumentException("Invalid adapter ID.",nameof(adapterId));
        ArgumentNullException.ThrowIfNull(observed);
        ArgumentNullException.ThrowIfNull(speciesExists);

        var candidates=new List<UnboundMaterialCandidate>();
        var issues=new List<InventoryScanIssue>();
        var addresses=new HashSet<InventoryAddress>();
        foreach(var item in observed)
        {
            if(item==null)
            {
                issues.Add(new(new(adapterId,"unknown","unknown"),"null-observation"));
                continue;
            }
            var address=item.Address;
            if(address==null||address.AdapterId!=adapterId||
                string.IsNullOrWhiteSpace(address.ContainerId)||
                string.IsNullOrWhiteSpace(address.SlotId)||!addresses.Add(address))
            {
                issues.Add(new(address??new(adapterId,string.Empty,string.Empty),"invalid-address"));
                continue;
            }

            // 已绑定对象由常规扫描器负责解析及验证；通用配子承载物也不是始祖。
            if(item.Binding!=null||item.InheritanceCarrierBinding!=null||item.CarrierDefinitionId!=null||
                item.Kind==GeneticMaterialKind.Gamete||
                !item.RequireSpeciesMapping||string.IsNullOrWhiteSpace(item.SpeciesId))
                continue;

            if(item.Quantity<=0)
            {
                issues.Add(new(address,"invalid-quantity"));
                continue;
            }
            if(!speciesExists(item.SpeciesId))
            {
                issues.Add(new(address,"unknown-species"));
                continue;
            }
            if(string.IsNullOrWhiteSpace(item.PhysicalFingerprint))
            {
                issues.Add(new(address,"missing-physical-fingerprint"));
                continue;
            }
            candidates.Add(new(address,item.SpeciesId,item.Quantity,item.PhysicalFingerprint));
        }

        var distinctIssues=issues.Distinct().ToArray();
        return new(distinctIssues.Length==0
                ?Array.AsReadOnly(candidates.ToArray())
                :Array.Empty<UnboundMaterialCandidate>(),
            Array.AsReadOnly(distinctIssues));
    }

    public static InventoryScanResult Scan(string adapterId,long revision,string saveId,
        IEnumerable<ObservedInventorySlot> observed,Func<string,TrackedMaterial?> find,CarrierService? carriers=null,
        Func<string,TrackedCarrier?>? findCarrier=null,InheritanceDefinitionRegistry? inheritance=null)
    {
        if(string.IsNullOrWhiteSpace(adapterId)||revision<0||string.IsNullOrWhiteSpace(saveId))
            throw new ArgumentException("Invalid scan scope.");
        var issues=new List<InventoryScanIssue>();
        var slots=new List<GeneticInventorySlot>();
        var addresses=new HashSet<InventoryAddress>();
        var identities=new Dictionary<string,InventoryAddress>(StringComparer.Ordinal);
        foreach(var item in observed)
        {
            var a=item.Address;
            if(a.AdapterId!=adapterId||string.IsNullOrWhiteSpace(a.ContainerId)||string.IsNullOrWhiteSpace(a.SlotId)||!addresses.Add(a))
            {issues.Add(new(a,"invalid-address"));continue;}
            if(item.CarrierDefinitionId!=null && (carriers==null || !carriers.IsValid(new GeneticCarrier("scan",item.CarrierDefinitionId))))
            {issues.Add(new(a,"invalid-carrier-definition"));continue;}
            if(item.Binding!=null&&item.InheritanceCarrierBinding!=null)
            {issues.Add(new(a,"multiple-bindings"));continue;}
            if(item.InheritanceCarrierBinding!=null)
            {
                // 未提供载体查询的旧调用路径不把已装载载体当作普通材料或空槽；
                // 需要完整载体守恒的宿主路径必须显式提供服务查询。
                if(findCarrier==null)continue;
                if(string.IsNullOrWhiteSpace(item.CarrierResourceId)||string.IsNullOrWhiteSpace(item.PhysicalFingerprint))
                {issues.Add(new(a,"unmapped-carrier"));continue;}
                var resolved=InheritanceCarrierBindingCodec.Resolve(item.InheritanceCarrierBinding,saveId,
                    item.Quantity,findCarrier,item.CarrierResourceId);
                if(resolved.Status!=InheritanceCarrierBindingStatus.Resolved||resolved.Carrier?.Carrier?.MaterialId==null)
                {issues.Add(new(a,resolved.Status.ToString()));continue;}
                if(inheritance!=null&&InheritanceCarrierValidation.Validate(resolved.Carrier.Carrier,inheritance).Count!=0)
                {issues.Add(new(a,"InvalidCarrier"));continue;}
                var carrierId=resolved.Carrier.Carrier.MaterialId!;
                if(identities.TryGetValue(carrierId,out var firstCarrier))
                {
                    issues.Add(new(firstCarrier,"duplicate-material"));
                    issues.Add(new(a,"duplicate-material"));
                    continue;
                }
                identities.Add(carrierId,a);
                slots.Add(new(a,carrierId,item.Quantity));
                continue;
            }
            if(item.Binding==null)continue;
            if(item.RequireSpeciesMapping&&item.CarrierDefinitionId==null&&string.IsNullOrWhiteSpace(item.SpeciesId))
            {issues.Add(new(a,"unmapped-species"));continue;}
            var result=MaterialBindingCodec.Resolve(item.Binding,saveId,item.Quantity,find,item.SpeciesId,item.Kind);
            if(result.Status!=MaterialBindingStatus.Resolved)
            {issues.Add(new(a,result.Status.ToString()));continue;}
            if(item.CarrierDefinitionId!=null && !carriers!.IsValid(new GeneticCarrier("scan",item.CarrierDefinitionId,result.Material!.Record)))
            {issues.Add(new(a,"invalid-carrier-content"));continue;}
            var id=result.Material!.Record.MaterialId!;
            if(identities.TryGetValue(id,out var first))
            {
                issues.Add(new(first,"duplicate-material"));
                issues.Add(new(a,"duplicate-material"));
                continue;
            }
            identities.Add(id,a);
            slots.Add(new(a,id,item.Quantity));
        }
        var snapshot=new GeneticInventorySnapshot(adapterId,revision,Array.AsReadOnly(slots.ToArray()));
        return new(issues.Count==0&&GeneticInventoryValidation.Valid(snapshot)?snapshot:null,
            Array.AsReadOnly(issues.Distinct().ToArray()));
    }
}
