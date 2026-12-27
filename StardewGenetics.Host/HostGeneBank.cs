using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>种质库的权威持久化命名空间、地址与共享常量；不依赖游戏类型。</summary>
internal static class HostGeneBank
{
    internal const string OwnerId="StardewGenetics.Host";
    internal const string ExtensionKey="gene-bank-v1";
    internal const int ExtensionVersion=1;
    internal const string MaterialBindingKey=HostStackContract.MaterialBindingKey;
    internal const string AdapterId="stardew.inventory";
    internal const string BankContainerId="gene-bank";
    internal const string ItemRole="item";
    internal const string SeedlingRole=HostBreeding.SeedlingRole;
    internal const int MaximumPayloadLength=4_000_000;
    internal const int MaximumRecords=50_000;
    internal const int MaximumIdentifierLength=256;
    internal const int MaximumModDataEntries=64;
    internal const int MaximumModDataValueLength=4096;

    internal static bool ValidIdentifier(string? value)
    {
        if(string.IsNullOrWhiteSpace(value)||value.Length>MaximumIdentifierLength||
            value.Trim().Length!=value.Length)return false;
        foreach(char c in value)
        {
            if(char.IsControl(c)||char.IsWhiteSpace(c))return false;
        }
        return true;
    }

    internal static bool ValidQuality(int quality)=>quality is 0 or 1 or 2 or 4;

    /// <summary>
    /// 解析种质库可保存的显式物品映射：个体材料使用 item/seedling 角色，完整配子使用 gamete 角色。
    /// 指定 kind 时只接受对应材料角色的无载体映射；kind 为空时保留旧调用方的 item/seedling 优先顺序。
    /// </summary>
    internal static SpeciesBinding? FindItemMapping(SpeciesBindings? bindings,string? qualifiedItemId,
        GeneticMaterialKind? kind=null)
    {
        if(bindings==null||string.IsNullOrWhiteSpace(qualifiedItemId))return null;
        if(kind==GeneticMaterialKind.Gamete)
        {
            var gamete=bindings.Find("stardew",qualifiedItemId,MaterialRoles.Gamete);
            return gamete!=null&&gamete.CarrierDefinitionId==null?gamete:null;
        }
        var mapping=bindings.Find("stardew",qualifiedItemId,ItemRole);
        if(mapping!=null&&mapping.CarrierDefinitionId==null)return mapping;
        var seedling=bindings.Find("stardew",qualifiedItemId,SeedlingRole);
        if(seedling!=null&&seedling.CarrierDefinitionId==null)return seedling;
        if(kind==null)
        {
            var gamete=bindings.Find("stardew",qualifiedItemId,MaterialRoles.Gamete);
            if(gamete!=null&&gamete.CarrierDefinitionId==null)return gamete;
        }
        return null;
    }
}

/// <summary>种质库保存的原版物品模板；保留品质、花色以及非遗传 ModData。</summary>
internal sealed class HostGeneBankTemplate : IEquatable<HostGeneBankTemplate>
{
    private readonly KeyValuePair<string,string>[] modData;

    internal HostGeneBankTemplate(string qualifiedItemId,int quality,HostGeneBankColor? color,
        IEnumerable<KeyValuePair<string,string>>? modData)
    {
        QualifiedItemId=qualifiedItemId??string.Empty;
        Quality=quality;
        Color=color;
        this.modData=(modData??Array.Empty<KeyValuePair<string,string>>())
            .OrderBy(pair=>pair.Key,StringComparer.Ordinal).ToArray();
    }

    internal string QualifiedItemId {get;}
    internal int Quality {get;}
    internal HostGeneBankColor? Color {get;}
    internal IReadOnlyList<KeyValuePair<string,string>> ModData=>modData;

    internal bool Valid()
    {
        if(!HostGeneBank.ValidIdentifier(QualifiedItemId)||!HostGeneBank.ValidQuality(Quality)||
            modData.Length>HostGeneBank.MaximumModDataEntries)return false;
        var keys=new HashSet<string>(StringComparer.Ordinal);
        foreach(var pair in modData)
        {
            if(!HostGeneBank.ValidIdentifier(pair.Key)||pair.Key==HostGeneBank.MaterialBindingKey||
                pair.Key==HostEngineeringKeys.CarrierBinding||
                !keys.Add(pair.Key)||pair.Value==null||pair.Value.Length>HostGeneBank.MaximumModDataValueLength)
                return false;
        }
        return true;
    }

    internal string Fingerprint()
    {
        string payload=JsonSerializer.Serialize(new
        {
            QualifiedItemId,
            Quality,
            Color=Color==null?null:new[]{Color.Red,Color.Green,Color.Blue,Color.Alpha},
            ModData=modData.Select(pair=>new[]{pair.Key,pair.Value}).ToArray()
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
    }

    public bool Equals(HostGeneBankTemplate? other)
    {
        if(other==null)return false;
        if(!string.Equals(QualifiedItemId,other.QualifiedItemId,StringComparison.Ordinal)||
            Quality!=other.Quality||!Equals(Color,other.Color)||modData.Length!=other.modData.Length)
            return false;
        for(int i=0;i<modData.Length;i++)
            if(modData[i].Key!=other.modData[i].Key||modData[i].Value!=other.modData[i].Value)return false;
        return true;
    }

    public override bool Equals(object? obj)=>Equals(obj as HostGeneBankTemplate);
    public override int GetHashCode()=>HashCode.Combine(QualifiedItemId,Quality,Color,
        modData.Length==0?0:modData[0].GetHashCode());
}

/// <summary>单个权威种质库记录；记录地址与材料身份保持一致。</summary>
internal sealed record HostGeneBankRecordState(
    string RecordId,
    string MaterialId,
    int Quantity,
    HostGeneBankTemplate Template,
    bool Protected)
{
    /// <summary>B6.2 起种质库可保存已装载单等位基因承载物批次；旧档缺省为普通遗传材料</summary>
    public bool Carrier {get;init;}
}

/// <summary>权威种质库不可变状态快照；记录按地址稳定排序。</summary>
internal sealed class HostGeneBankState
{
    internal static readonly HostGeneBankState Empty=new(Array.Empty<HostGeneBankRecordState>());
    private readonly HostGeneBankRecordState[] records;
    private readonly Dictionary<string,HostGeneBankRecordState> byRecord;
    private readonly Dictionary<string,HostGeneBankRecordState> byMaterial;

    internal HostGeneBankState(IEnumerable<HostGeneBankRecordState> source)
    {
        records=source.OrderBy(record=>record.RecordId,StringComparer.Ordinal).ToArray();
        byRecord=new(StringComparer.Ordinal);
        byMaterial=new(StringComparer.Ordinal);
        foreach(var record in records)
        {
            if(record==null)continue;
            byRecord.TryAdd(record.RecordId,record);
            if(record.MaterialId!=null)byMaterial.TryAdd(record.MaterialId,record);
        }
    }

    internal IReadOnlyList<HostGeneBankRecordState> Records=>records;
    internal HostGeneBankRecordState? Find(string? recordId)=>
        recordId!=null&&byRecord.TryGetValue(recordId,out var record)?record:null;
    internal HostGeneBankRecordState? FindByMaterial(string? materialId)=>
        materialId!=null&&byMaterial.TryGetValue(materialId,out var record)?record:null;

    internal HostGeneBankState With(IEnumerable<HostGeneBankRecordState> newRecords)=>new(newRecords);
}

/// <summary>种质库扩展数据载荷的严格编解码；失败拒绝而不静默重置。</summary>
internal static class HostGeneBankStateCodec
{
    private static readonly JsonSerializerOptions Options=new()
    {
        WriteIndented=false,
        PropertyNameCaseInsensitive=false,
        Converters={new JsonStringEnumConverter()}
    };

    private sealed class ColorDto
    {
        public byte Red {get;set;}
        public byte Green {get;set;}
        public byte Blue {get;set;}
        public byte Alpha {get;set;}=255;
    }

    private sealed class ModDataEntryDto
    {
        public string Key {get;set;}="";
        public string Value {get;set;}="";
    }

    private sealed class RecordDto
    {
        public string RecordId {get;set;}="";
        public string MaterialId {get;set;}="";
        public int Quantity {get;set;}
        public string QualifiedItemId {get;set;}="";
        public int Quality {get;set;}
        public ColorDto? Color {get;set;}
        public List<ModDataEntryDto>? ModData {get;set;}
        public bool Protected {get;set;}
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public bool Carrier {get;set;}
    }

    private sealed class PayloadDto
    {
        public int Version {get;set;}
        public List<RecordDto>? Records {get;set;}
    }

    internal static string Encode(HostGeneBankState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if(!TryValidate(state,out var error))throw new InvalidOperationException(error);
        var payload=new PayloadDto
        {
            Version=HostGeneBank.ExtensionVersion,
            Records=state.Records.Select(record=>new RecordDto
            {
                RecordId=record.RecordId,
                MaterialId=record.MaterialId,
                Quantity=record.Quantity,
                QualifiedItemId=record.Template.QualifiedItemId,
                Quality=record.Template.Quality,
                Color=record.Template.Color==null?null:new ColorDto
                {
                    Red=record.Template.Color.Red,
                    Green=record.Template.Color.Green,
                    Blue=record.Template.Color.Blue,
                    Alpha=record.Template.Color.Alpha
                },
                ModData=record.Template.ModData.Select(pair=>new ModDataEntryDto
                {
                    Key=pair.Key,
                    Value=pair.Value
                }).ToList(),
                Protected=record.Protected,
                Carrier=record.Carrier
            }).ToList()
        };
        return JsonSerializer.Serialize(payload,Options);
    }

    internal static bool TryDecode(string? payload,out HostGeneBankState? state,out string? error)
    {
        state=null;
        error=null;
        if(string.IsNullOrWhiteSpace(payload)||payload.Length>HostGeneBank.MaximumPayloadLength)
        {
            error="host.bank.payload_invalid";
            return false;
        }
        PayloadDto? dto;
        try{dto=JsonSerializer.Deserialize<PayloadDto>(payload,Options);}
        catch(JsonException){error="host.bank.payload_invalid";return false;}
        catch(NotSupportedException){error="host.bank.payload_invalid";return false;}
        catch(ArgumentException){error="host.bank.payload_invalid";return false;}
        if(dto==null||dto.Version!=HostGeneBank.ExtensionVersion||dto.Records==null)
        {
            error="host.bank.payload_invalid";
            return false;
        }
        if(dto.Records.Count>HostGeneBank.MaximumRecords)
        {
            error="host.bank.too_many_records";
            return false;
        }
        var records=new List<HostGeneBankRecordState>(dto.Records.Count);
        foreach(var record in dto.Records)
        {
            if(record==null||record.ModData==null||record.ModData.Any(entry=>entry==null))
            {
                error="host.bank.payload_invalid";
                return false;
            }
            var color=record.Color==null?null:new HostGeneBankColor(record.Color.Red,record.Color.Green,
                record.Color.Blue,record.Color.Alpha);
            var template=new HostGeneBankTemplate(record.QualifiedItemId,record.Quality,color,
                record.ModData.Select(entry=>new KeyValuePair<string,string>(entry.Key,entry.Value)));
            records.Add(new HostGeneBankRecordState(record.RecordId,record.MaterialId,record.Quantity,
                template,record.Protected){Carrier=record.Carrier});
        }
        var candidate=new HostGeneBankState(records);
        if(!TryValidate(candidate,out error))return false;
        state=candidate;
        return true;
    }

    internal static bool TryValidate(HostGeneBankState? state,out string? error)
    {
        error=null;
        if(state==null||state.Records==null)
        {
            error="host.bank.payload_invalid";
            return false;
        }
        if(state.Records.Count>HostGeneBank.MaximumRecords)
        {
            error="host.bank.too_many_records";
            return false;
        }
        var recordIds=new HashSet<string>(StringComparer.Ordinal);
        var materialIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var record in state.Records)
        {
            if(record==null||!HostGeneBank.ValidIdentifier(record.RecordId)||
                !HostGeneBank.ValidIdentifier(record.MaterialId)||record.RecordId!=record.MaterialId||
                record.Quantity<=0||record.Template==null||!record.Template.Valid()||
                !recordIds.Add(record.RecordId)||!materialIds.Add(record.MaterialId))
            {
                error="host.bank.payload_invalid";
                return false;
            }
        }
        return true;
    }

    internal static bool TryReadExtension(CoreSaveState? core,out HostGeneBankState? state,out int revision,
        out string? error)
    {
        state=null;
        revision=0;
        error=null;
        if(core==null)
        {
            error="host.bank.unavailable";
            return false;
        }
        var entry=core.Extensions.Read(HostGeneBank.OwnerId,HostGeneBank.ExtensionKey);
        if(entry==null)
        {
            state=HostGeneBankState.Empty;
            return true;
        }
        if(entry.Version!=HostGeneBank.ExtensionVersion||entry.Revision<=0)
        {
            error="host.bank.extension_version";
            return false;
        }
        if(!TryDecode(entry.Payload,out var decoded,out error)||decoded==null)return false;
        state=decoded;
        revision=(int)Math.Min(entry.Revision,int.MaxValue);
        return true;
    }

    internal static bool TryWriteExtension(CoreSaveState? candidate,HostGeneBankState state,int expectedRevision)
    {
        if(candidate==null||!TryValidate(state,out _)||expectedRevision<0)return false;
        try
        {
            return candidate.Extensions.TryWrite(HostGeneBank.OwnerId,HostGeneBank.ExtensionKey,
                HostGeneBank.ExtensionVersion,Encode(state),expectedRevision);
        }
        catch(InvalidOperationException)
        {
            return false;
        }
    }
}

/// <summary>种质库与 Core 生命周期的联合不变量：所有记录为已存储，所有 stored 材料必须有记录。</summary>
internal static class HostGeneBankInvariant
{
    internal static bool Validate(HostGeneBankState? bank,CoreSaveState? core,SpeciesBindings? bindings,
        out string? error,StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance=null)
    {
        error=null;
        if(!HostGeneBankStateCodec.TryValidate(bank,out error)||bank==null)return false;
        if(core==null||bindings==null)
        {
            error="host.bank.unavailable";
            return false;
        }
        var recorded=new HashSet<string>(StringComparer.Ordinal);
        foreach(var record in bank.Records)
        {
            if(record.Carrier)
            {
                var carrier=core.Lifecycle.FindCarrier(record.MaterialId);
                if(carrier?.Carrier?.Payload==null||carrier.Carrier.MaterialId!=record.MaterialId)
                {
                    error="host.bank.material_missing";
                    return false;
                }
                if(carrier.State!="core.stored")
                {
                    error="host.bank.material_state";
                    return false;
                }
                if(carrier.Quantity!=record.Quantity)
                {
                    error="host.bank.quantity_mismatch";
                    return false;
                }
                if(!string.Equals(carrier.Carrier.Payload.ResourceId,record.Template.QualifiedItemId,
                    StringComparison.Ordinal)||
                    StardewGenetics.Core.Inheritance.InheritanceCarrierValidation.Validate(
                        carrier.Carrier,inheritance).Count!=0)
                {
                    error="host.bank.template_mapping";
                    return false;
                }
                recorded.Add(record.MaterialId);
                continue;
            }
            var material=core.Lifecycle.Find(record.MaterialId);
            if(material==null||material.Record.MaterialId!=record.MaterialId)
            {
                error="host.bank.material_missing";
                return false;
            }
            if(material.State!="core.stored")
            {
                error="host.bank.material_state";
                return false;
            }
            if(material.Quantity!=record.Quantity)
            {
                error="host.bank.quantity_mismatch";
                return false;
            }
            if(material.Record.Material.Kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete))
            {
                error="host.bank.material_kind";
                return false;
            }
            var mapping=HostGeneBank.FindItemMapping(bindings,record.Template.QualifiedItemId,
                material.Record.Material.Kind);
            if(mapping==null||
                !string.Equals(mapping.SpeciesId,material.Record.Material.Identity.SpeciesId,StringComparison.Ordinal))
            {
                error="host.bank.template_mapping";
                return false;
            }
            recorded.Add(record.MaterialId);
        }
        foreach(var material in core.Lifecycle.Export().Materials)
        {
            if(material==null||material.State!="core.stored")continue;
            string? id=material.Record.MaterialId;
            if(string.IsNullOrWhiteSpace(id)||!recorded.Contains(id))
            {
                error="host.bank.orphan_stored";
                return false;
            }
        }
        foreach(var carrier in core.Lifecycle.ExportCarriers())
        {
            if(carrier==null||carrier.State!="core.stored")continue;
            string? id=carrier.Carrier?.MaterialId;
            if(string.IsNullOrWhiteSpace(id)||!recorded.Contains(id))
            {
                error="host.bank.orphan_stored";
                return false;
            }
        }
        return true;
    }
}

/// <summary>种质库虚拟库存槽规范地址；用于与物理库存一起参与联合库存事务。</summary>
internal static class HostGeneBankAddress
{
    internal static InventoryAddress Create(string recordId)
    {
        if(!HostGeneBank.ValidIdentifier(recordId))
            throw new ArgumentException("Invalid gene bank record id.",nameof(recordId));
        return new(HostGeneBank.AdapterId,HostGeneBank.BankContainerId,recordId);
    }

    internal static bool TryParse(InventoryAddress? address,out string recordId)
    {
        recordId=string.Empty;
        if(address==null||address.AdapterId!=HostGeneBank.AdapterId||
            address.ContainerId!=HostGeneBank.BankContainerId||
            !HostGeneBank.ValidIdentifier(address.SlotId))return false;
        recordId=address.SlotId;
        return true;
    }

    internal static bool IsCanonical(InventoryAddress? address)=>TryParse(address,out _);
}

/// <summary>将权威种质库记录投影为联合库存只读观察槽。</summary>
internal static class HostGeneBankObservation
{
    internal static IReadOnlyList<ObservedInventorySlot> Build(string saveId,HostGeneBankState? bank,
        SpeciesBindings? bindings,Func<string,TrackedMaterial?>? find=null)
    {
        if(bank==null||bindings==null||string.IsNullOrWhiteSpace(saveId))
            return Array.Empty<ObservedInventorySlot>();
        var result=new List<ObservedInventorySlot>(bank.Records.Count);
        foreach(var record in bank.Records)
        {
            if(record.Carrier)
            {
                result.Add(new ObservedInventorySlot(
                    HostGeneBankAddress.Create(record.RecordId),
                    null,
                    record.Quantity,
                    PhysicalFingerprint:record.Template.Fingerprint(),
                    RequireSpeciesMapping:false)
                {
                    InheritanceCarrierBinding=StardewGenetics.Core.Inheritance.InheritanceCarrierBindingCodec.Encode(
                        new(1,saveId,record.MaterialId)),
                    CarrierResourceId=record.Template.QualifiedItemId
                });
                continue;
            }
            var material=find?.Invoke(record.MaterialId);
            var kind=material?.Record.Material.Kind;
            var mapping=HostGeneBank.FindItemMapping(bindings,record.Template.QualifiedItemId,kind);
            string? speciesId=mapping?.SpeciesId;
            var observedKind=kind??(mapping!=null&&mapping.Role==MaterialRoles.Gamete
                ?GeneticMaterialKind.Gamete:GeneticMaterialKind.Individual);
            string binding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,record.MaterialId));
            result.Add(new ObservedInventorySlot(
                HostGeneBankAddress.Create(record.RecordId),
                binding,
                record.Quantity,
                SpeciesId:speciesId,
                Kind:observedKind,
                PhysicalFingerprint:record.Template.Fingerprint(),
                RequireSpeciesMapping:true,
                CarrierDefinitionId:mapping?.CarrierDefinitionId));
        }
        return result.AsReadOnly();
    }
}

/// <summary>构建公共只读种质库快照；不暴露写存储或未验证记录。</summary>
internal static class HostGeneBankSnapshotBuilder
{
    internal static HostGeneBankSnapshot Build(long coreRevision,HostGeneBankState bank,int bankRevision,
        string saveId,CoreSaveState core,SpeciesBindings bindings,Func<HostGeneBankTemplate,string>? displayName,
        StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance=null)
    {
        if(!HostGeneBankInvariant.Validate(bank,core,bindings,out var invariantError,inheritance))
            return new(HostGeneBankReadStatus.Corrupt,invariantError);
        var records=new List<HostGeneBankRecord>(bank.Records.Count);
        foreach(var record in bank.Records)
        {
            HostMaterialEntityLookup lookup;
            if(record.Carrier)
            {
                var carrier=core.Lifecycle.FindCarrier(record.MaterialId);
                if(carrier?.Carrier?.Payload==null)
                    return new(HostGeneBankReadStatus.Corrupt,"host.bank.lookup_failed");
                lookup=new HostMaterialEntityLookup(HostMaterialLookupStatus.UnsupportedEntity,
                    record.MaterialId,carrier.Carrier.Payload.SourceSpeciesId,
                    record.Template.QualifiedItemId,"carrier",HostMaterialEntityKind.Item);
            }
            else
            {
                string binding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,record.MaterialId));
                lookup=HostMaterialEntityLookupLogic.ResolveItem(binding,record.Template.QualifiedItemId,
                    record.Quantity,saveId,bindings,core.Lifecycle.Find);
                if(!lookup.Resolved||lookup.Material==null)
                    return new(HostGeneBankReadStatus.Corrupt,"host.bank.lookup_failed");
            }
            string name=record.Template.QualifiedItemId;
            try
            {
                var resolved=displayName?.Invoke(record.Template);
                if(!string.IsNullOrWhiteSpace(resolved))name=resolved;
            }
            catch(Exception)
            {
            }
            records.Add(new HostGeneBankRecord(record.RecordId,record.MaterialId,record.Quantity,
                record.Template.QualifiedItemId,name,record.Template.Quality,record.Template.Color,
                record.Protected,lookup){IsCarrier=record.Carrier});
        }
        return new HostGeneBankSnapshot(HostGeneBankReadStatus.Available,null,coreRevision,bankRevision,
            records.AsReadOnly());
    }
}

/// <summary>
/// B6.3 种质库存入来源分类纯规则：已装载载体必须使用载体绑定并指向活动受管载体；
/// 空白承载物（无绑定）与普通非遗传物品（无受管绑定）不进入种质库。
/// </summary>
internal static class HostGeneBankSourceRules
{
    internal static bool IsCarrierBindingPresent(string? materialBindingRaw,string? carrierBindingRaw)=>
        string.IsNullOrWhiteSpace(materialBindingRaw)&&!string.IsNullOrWhiteSpace(carrierBindingRaw);

    internal static bool TryResolveCarrierSource(string? carrierBindingRaw,string itemId,int quantity,
        HostGeneBankTemplate? template,string saveId,Func<string,TrackedCarrier?>? findCarrier,
        InheritanceDefinitionRegistry? inheritance,out string? carrierId)
    {
        carrierId=null;
        if(string.IsNullOrWhiteSpace(carrierBindingRaw)||template==null||!template.Valid()||
            quantity<=0||string.IsNullOrWhiteSpace(saveId)||findCarrier==null||inheritance==null||
            !string.Equals(template.QualifiedItemId,itemId,StringComparison.Ordinal))return false;
        var resolved=InheritanceCarrierBindingCodec.Resolve(carrierBindingRaw,saveId,quantity,findCarrier,itemId);
        if(resolved.Status!=InheritanceCarrierBindingStatus.Resolved||
            resolved.Carrier?.Carrier?.Payload==null||resolved.Carrier.State!="core.active"||
            string.IsNullOrWhiteSpace(resolved.Carrier.Carrier.MaterialId)||
            InheritanceCarrierValidation.Validate(resolved.Carrier.Carrier,inheritance).Count!=0||
            !string.Equals(resolved.Carrier.Carrier.Payload.ResourceId,itemId,StringComparison.Ordinal))
            return false;
        carrierId=resolved.Carrier.Carrier.MaterialId;
        return true;
    }
}

/// <summary>
/// B6.3 种质库已装载载体的只读筛选与可见性投影：按四档可见性移除隐藏字段，
/// 并拒绝用隐藏字段作为筛选条件（避免通过筛选结果推断隐藏遗传信息）。
/// </summary>
internal static class HostGeneBankCarrierQuery
{
    internal static IReadOnlyList<HostGeneBankCarrierEntry>? Build(HostGeneBankState bank,
        CoreSaveState core,HostGeneBankCarrierFilter? filter,out string? error)
    {
        error=null;
        var visibility=filter?.Visibility??HostEngineeringInfoVisibility.Full;
        if(filter==null||!HostCarrierVisibilityProjection.ValidVisibility(visibility)||
            !HostCarrierVisibilityProjection.ValidFilterValue(filter.SpeciesId)||
            !HostCarrierVisibilityProjection.ValidFilterValue(filter.LocusId)||
            !HostCarrierVisibilityProjection.ValidFilterValue(filter.AlleleId)||
            !HostCarrierVisibilityProjection.ValidFilterValue(filter.DefinitionId))
        {
            error="host.bank.invalid_request";
            return null;
        }
        if(HostCarrierVisibilityProjection.RestrictedFilter(visibility,filter.LocusId,
            filter.AlleleId,filter.DefinitionId))
        {
            error="host.bank.filter_restricted";
            return null;
        }
        if(core==null||bank==null)
        {
            error="host.bank.unavailable";
            return null;
        }
        var entries=new List<HostGeneBankCarrierEntry>();
        foreach(var record in bank.Records)
        {
            if(!record.Carrier)continue;
            var carrier=core.Lifecycle.FindCarrier(record.MaterialId);
            if(carrier?.Carrier?.Payload==null||carrier.State!="core.stored"||
                carrier.Quantity!=record.Quantity)
            {
                error="host.bank.record_changed";
                return null;
            }
            var visible=HostCarrierVisibilityProjection.Project(carrier.Carrier.Payload,visibility);
            if(filter.SpeciesId!=null&&!string.Equals(filter.SpeciesId,visible.SpeciesId,StringComparison.Ordinal))
                continue;
            if(filter.DefinitionId!=null&&!string.Equals(filter.DefinitionId,visible.DefinitionId,StringComparison.Ordinal))
                continue;
            if(filter.LocusId!=null&&!string.Equals(filter.LocusId,visible.LocusId,StringComparison.Ordinal))
                continue;
            if(filter.AlleleId!=null&&!string.Equals(filter.AlleleId,visible.AlleleId,StringComparison.Ordinal))
                continue;
            entries.Add(new HostGeneBankCarrierEntry(record.RecordId,record.MaterialId,record.Quantity,
                record.Template.QualifiedItemId,record.Protected,visibility,visible.SpeciesId,
                visible.DefinitionId,visible.ResourceId,visible.LocusId,visible.SourceCopyPosition,
                visible.AlleleId,visible.SourceMaterialId,visible.TraceId,visible.ExtractedAtClockId,
                visible.ExtractedAtTick));
        }
        return entries.AsReadOnly();
    }
}

internal static class HostGeneBankConfirmationToken
{
    internal const string Prefix="gene-bank.confirm.v1";
    internal static string Compute(string saveId,params string[] parts)
    {
        var builder=new StringBuilder();
        void Append(string? value)
        {
            string text=value??string.Empty;
            builder.Append(text.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(text).Append('|');
        }
        Append(Prefix);
        Append(saveId);
        foreach(var part in parts)Append(part);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }
}

/// <summary>种质库事务事件载荷；同时供恢复日志验证规范计划形状。</summary>
internal sealed record HostGeneBankEventPayload(
    string Kind,
    string RulesRevision,
    GeneticInventoryPlan Plan,
    GeneticTime Time,
    string RecordId,
    string MaterialId,
    string? SourceMaterialId,
    int SourceQuantity,
    int Quantity,
    int? SplitQuantity,
    string? TargetRecordId,
    string? OutputMaterialId,
    string? TargetKind,
    string? TargetMaterialId,
    int? TargetBeforeQuantity,
    int MaximumStack,
    string? MixedFamilyId);

/// <summary>种质库操作规划所需的新材料/事件身份，由宿主确定性派生或在测试中注入。</summary>
internal sealed record HostGeneBankIds(
    string TransactionId,
    string OperationId,
    string Event0,
    string Event1,
    string Event2,
    string Event3,
    string Event4,
    string NewMaterialId,
    string? MixedFamilyId);

/// <summary>已观察的合法种质库存入来源槽。</summary>
internal sealed record HostGeneBankSourceSlot(
    InventoryAddress Address,
    int SlotIndex,
    string MaterialId,
    int Quantity,
    HostGeneBankTemplate Template,
    int MaximumStack,
    string PhysicalFingerprint,
    string BindingRaw)
{
    /// <summary>B6.3 来源为已装载载体（而不是普通遗传材料）</summary>
    public bool IsCarrier {get;init;}
    /// <summary>载体绑定原文；与材料 BindingRaw 互斥，仅 IsCarrier=true 时使用</summary>
    public string? CarrierBindingRaw {get;init;}
}

/// <summary>可选择的取出目标背包槽；空槽或已绑定遗传材料的堆叠。</summary>
internal sealed record HostGeneBankTargetSlot(
    InventoryAddress Address,
    int SlotIndex,
    bool Empty,
    string? MaterialId,
    int Quantity,
    HostGeneBankTemplate? Template,
    int MaximumStack,
    string? PhysicalFingerprint,
    string? BindingRaw)
{
    /// <summary>B6.3 目标为已装载载体堆叠</summary>
    public bool IsCarrier {get;init;}
    /// <summary>目标载体绑定原文；仅 IsCarrier=true 时使用</summary>
    public string? CarrierBindingRaw {get;init;}
}

/// <summary>规划结果类别。</summary>
internal enum HostGeneBankPlanStatus
{
    Prepared,
    ConfirmationRequired,
    NoChange,
    Rejected
}

/// <summary>宿主种质库规划结果；仅 Prepared 可提交。</summary>
internal sealed class HostGeneBankPlanOutcome
{
    internal HostGeneBankPlanStatus Status {get;init;}
    internal HostOperationStatus OperationStatus {get;init;}=HostOperationStatus.Completed;
    internal string? ErrorCode {get;init;}
    internal PreparedTransaction? Core {get;init;}
    internal GeneticInventoryPlan? Inventory {get;init;}
    internal GeneticInventorySnapshot? Projected {get;init;}
    internal HostGeneBankState? AfterBank {get;init;}
    internal int AfterBankRevision {get;init;}
    internal long AfterCoreRevision {get;init;}
    internal HostGeneBankConfirmationFlags Confirmations {get;init;}
    internal string? ConfirmationToken {get;init;}
    internal int TargetSlot {get;init;}=-1;
    internal IReadOnlyList<string> AffectedRecordIds {get;init;}=Array.Empty<string>();
    internal HostGeneBankTemplate? OutputTemplate {get;init;}
    internal bool CoreOnly {get;init;}
    internal bool CommitCoreOnly {get;init;}

    internal static HostGeneBankPlanOutcome Reject(string code,HostOperationStatus status=HostOperationStatus.Rejected)=>
        new() {Status=HostGeneBankPlanStatus.Rejected,OperationStatus=status,ErrorCode=code};
    internal static HostGeneBankPlanOutcome Confirmation(HostGeneBankConfirmationFlags flags,string token,
        int targetSlot,string recordId)=>new()
    {
        Status=HostGeneBankPlanStatus.ConfirmationRequired,
        OperationStatus=HostOperationStatus.ConfirmationRequired,
        ErrorCode="host.bank.confirmation_required",
        Confirmations=flags,
        ConfirmationToken=token,
        TargetSlot=targetSlot,
        AffectedRecordIds=new[]{recordId}
    };
    internal static HostGeneBankPlanOutcome NoChange(string recordId)=>new()
    {
        Status=HostGeneBankPlanStatus.NoChange,
        OperationStatus=HostOperationStatus.Completed,
        AffectedRecordIds=new[]{recordId}
    };
}

/// <summary>
/// 权威种质库纯逻辑规划器：在 Core 事务候选中同时更新生命周期状态与种质库扩展记录，
/// 生成物理/虚拟联合库存计划并校验数量、身份和恢复证据边界；不执行游戏实体写入。
/// </summary>
internal sealed class HostGeneBankPlanner
{
    private readonly ICoreTransactionStore store;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly SpeciesBindings bindings;
    private readonly MaterialMergeService merge;
    private readonly string rulesFingerprint;
    private readonly string saveId;
    private readonly string playerContainerId;
    private readonly Func<HostGeneBankTemplate,int> maxStack;
    private readonly StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance;

    internal HostGeneBankPlanner(ICoreTransactionStore store,Func<CoreSaveSnapshot,CoreSaveState?> restore,
        SpeciesBindings bindings,MaterialMergeService merge,string rulesFingerprint,string saveId,
        string playerContainerId,Func<HostGeneBankTemplate,int> maxStack,
        StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance=null)
    {
        this.inheritance=inheritance;
        this.store=store??throw new ArgumentNullException(nameof(store));
        this.restore=restore??throw new ArgumentNullException(nameof(restore));
        this.bindings=bindings??throw new ArgumentNullException(nameof(bindings));
        this.merge=merge??throw new ArgumentNullException(nameof(merge));
        if(string.IsNullOrWhiteSpace(rulesFingerprint))throw new ArgumentException("Rules fingerprint required.",nameof(rulesFingerprint));
        if(string.IsNullOrWhiteSpace(saveId))throw new ArgumentException("Save ID required.",nameof(saveId));
        if(string.IsNullOrWhiteSpace(playerContainerId))throw new ArgumentException("Player container required.",nameof(playerContainerId));
        this.rulesFingerprint=rulesFingerprint;
        this.saveId=saveId;
        this.playerContainerId=playerContainerId;
        this.maxStack=maxStack??throw new ArgumentNullException(nameof(maxStack));
    }

    private bool LoadCurrent(out CoreSaveSnapshot raw,out CoreSaveState state,out HostGeneBankState bank,
        out int bankRevision,out HostGeneBankPlanOutcome? failure)
    {
        raw=store.Read();
        failure=null;
        var restored=restore(raw);
        if(restored==null)
        {
            state=null!;bank=HostGeneBankState.Empty;bankRevision=0;
            failure=HostGeneBankPlanOutcome.Reject("host.bank.unavailable",HostOperationStatus.Unavailable);
            return false;
        }
        state=restored;
        if(!HostGeneBankStateCodec.TryReadExtension(state,out var decoded,out int revision,out var error)||decoded==null)
        {
            bank=HostGeneBankState.Empty;bankRevision=0;
            failure=HostGeneBankPlanOutcome.Reject(error??"host.bank.corrupt",HostOperationStatus.Unavailable);
            return false;
        }
        bank=decoded;bankRevision=revision;
        if(!HostGeneBankInvariant.Validate(bank,state,bindings,out error,inheritance))
        {
            failure=HostGeneBankPlanOutcome.Reject(error??"host.bank.corrupt",HostOperationStatus.Unavailable);
            return false;
        }
        return true;
    }

    private bool CheckRevisions(HostGeneBankRequest request,CoreSaveSnapshot raw,int bankRevision,
        out HostGeneBankPlanOutcome? failure)
    {
        failure=null;
        if(request.ExpectedCoreRevision!=raw.Revision||request.ExpectedBankRevision!=bankRevision)
        {
            failure=HostGeneBankPlanOutcome.Reject("host.bank.stale");
            return false;
        }
        return true;
    }

    private bool ValidateTemplateMapping(HostGeneBankTemplate template,string speciesId,GeneticMaterialKind kind)
    {
        if(!template.Valid())return false;
        var mapping=HostGeneBank.FindItemMapping(bindings,template.QualifiedItemId,kind);
        return mapping!=null&&string.Equals(mapping.SpeciesId,speciesId,StringComparison.Ordinal);
    }

    private static bool IsFreshMaterialId(string? id,CoreSaveState state,HostGeneBankState bank,
        GeneticInventorySnapshot inventory,string? forbidden)
    {
        if(!HostGeneBank.ValidIdentifier(id)||id==forbidden||state.Lifecycle.Find(id!)!=null||
            state.Lifecycle.FindCarrier(id!)!=null||
            bank.FindByMaterial(id)!=null)return false;
        return !inventory.Slots.Any(slot=>slot.MaterialId==id);
    }

    private bool ValidateCarrierTemplate(HostGeneBankTemplate? template,TrackedCarrier? carrier)
    {
        if(template==null||!template.Valid()||carrier?.Carrier?.Payload==null||inheritance==null)
            return false;
        return string.Equals(carrier.Carrier.Payload.ResourceId,template.QualifiedItemId,StringComparison.Ordinal)&&
            InheritanceCarrierValidation.Validate(carrier.Carrier,inheritance).Count==0;
    }

    private static bool BankMatchesInventory(GeneticInventorySnapshot? inventory,HostGeneBankState bank)
    {
        if(inventory==null||!GeneticInventoryValidation.Valid(inventory)||
            inventory.AdapterId!=HostGeneBank.AdapterId)return false;
        var bankSlots=new Dictionary<InventoryAddress,GeneticInventorySlot>();
        foreach(var slot in inventory.Slots)
        {
            if(slot==null||!HostGeneBankAddress.IsCanonical(slot.Address))continue;
            if(!bankSlots.TryAdd(slot.Address,slot))return false;
        }
        if(bankSlots.Count!=bank.Records.Count)return false;
        foreach(var record in bank.Records)
        {
            var address=HostGeneBankAddress.Create(record.RecordId);
            if(!bankSlots.TryGetValue(address,out var slot)||slot.MaterialId!=record.MaterialId||
                slot.Quantity!=record.Quantity)return false;
        }
        return true;
    }

    private static InventoryAddress PlayerAddress(string container,int slot)=>
        new(HostGeneBank.AdapterId,container,slot.ToString(CultureInfo.InvariantCulture));

    private static bool PlayerAddressMatches(InventoryAddress? address,string container,int slot)=>
        address!=null&&address.AdapterId==HostGeneBank.AdapterId&&address.ContainerId==container&&
        address.SlotId==slot.ToString(CultureInfo.InvariantCulture);

    private HostGeneBankPlanOutcome PrepareJoint(HostGeneBankRequest request,CoreSaveSnapshot raw,
        CoreSaveState current,HostGeneBankState bank,HostGeneBankState next,int bankRevision,
        GeneticInventorySnapshot inventory,GeneticInventoryPlan plan,HostGeneBankEventPayload payload,
        string eventType,string subjectId,string transactionId,string fingerprint,
        Func<CoreSaveState,bool> applyLifecycle,HostGeneBankTemplate? outputTemplate,
        IReadOnlyList<string> affected,int targetSlot)
    {
        var transactions=new CoreTransactions(store,restore);
        var events=new[]{new GeneticEventDraft(eventType,subjectId,JsonSerializer.Serialize(payload))};
        var result=transactions.Prepare(transactionId,fingerprint,raw.Revision,state=>
        {
            if(!applyLifecycle(state))return false;
            return HostGeneBankStateCodec.TryWriteExtension(state,next,bankRevision);
        },out var prepared,events);
        if(result.Status!=TransactionStatus.Prepared||prepared==null)
            return HostGeneBankPlanOutcome.Reject("host.bank.transaction_rejected");
        if(!InventoryTransactionValidation.TryValidate(raw,prepared,inventory,plan,restore,out var projected)||
            projected==null)
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        if(!CoreSaveCodec.TryDecode(prepared.CandidateJson,out var candidateSnapshot)||candidateSnapshot==null)
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        var candidateState=restore(candidateSnapshot);
        if(candidateState==null||
            !HostGeneBankStateCodec.TryReadExtension(candidateState,out var writtenBank,out int writtenRevision,
                out _)||writtenBank==null||writtenRevision!=bankRevision+1||
            HostGeneBankStateCodec.Encode(writtenBank)!=HostGeneBankStateCodec.Encode(next)||
            !HostGeneBankInvariant.Validate(writtenBank,candidateState,bindings,out _,inheritance))
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        return new HostGeneBankPlanOutcome
        {
            Status=HostGeneBankPlanStatus.Prepared,
            OperationStatus=HostOperationStatus.Completed,
            Core=prepared,
            Inventory=plan,
            Projected=projected,
            AfterBank=next,
            AfterBankRevision=bankRevision+1,
            AfterCoreRevision=raw.Revision+1,
            AffectedRecordIds=affected,
            OutputTemplate=outputTemplate,
            TargetSlot=targetSlot
        };
    }

    private static string PayloadFingerprint(HostGeneBankEventPayload payload,string fingerprintSeed)
    {
        string json=JsonSerializer.Serialize(payload);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprintSeed+"|"+json)));
    }

    private static bool ValidTime(GeneticTime? time)=>
        time!=null&&!string.IsNullOrWhiteSpace(time.ClockId)&&time.Tick>=0;

    /// <summary>规划整叠或指定数量存入当前背包合法槽位。</summary>
    internal HostGeneBankPlanOutcome PlanDeposit(HostGeneBankRequest request,HostGeneBankSourceSlot source,
        GeneticInventorySnapshot inventory,HostGeneBankIds ids,GeneticTime time)
    {
        if(request==null||request.Action!=HostGeneBankAction.DepositInventory||
            string.IsNullOrWhiteSpace(request.RequestId)||request.SourceSlot<0||
            request.TargetSlot!=-1||request.RecordId!=null||request.TargetRecordId!=null||
            request.ProtectionValue.HasValue||request.Quantity<=0||source==null||
            source.SlotIndex!=request.SourceSlot||source.Address.ContainerId!=playerContainerId||
            !PlayerAddressMatches(source.Address,playerContainerId,source.SlotIndex)||
            ids==null||string.IsNullOrWhiteSpace(ids.TransactionId)||
            string.IsNullOrWhiteSpace(ids.OperationId)||string.IsNullOrWhiteSpace(ids.Event0)||
            string.IsNullOrWhiteSpace(ids.NewMaterialId)||!ValidTime(time))
            return HostGeneBankPlanOutcome.Reject("host.bank.invalid_request",HostOperationStatus.InvalidRequest);
        if(!LoadCurrent(out var raw,out var current,out var bank,out int bankRevision,out var failure))
            return failure??HostGeneBankPlanOutcome.Reject("host.bank.unavailable",HostOperationStatus.Unavailable);
        if(failure!=null)return failure;
        if(!CheckRevisions(request,raw,bankRevision,out failure))
            return failure??HostGeneBankPlanOutcome.Reject("host.bank.stale");
        if(failure!=null)return failure;
        if(!string.Equals(request.ExpectedMaterialId,source.MaterialId,StringComparison.Ordinal)||
            request.ExpectedQuantity!=source.Quantity)
            return HostGeneBankPlanOutcome.Reject("host.bank.source_changed");
        bool carrier=source.IsCarrier;
        if(carrier!= (source.CarrierBindingRaw!=null))
            return HostGeneBankPlanOutcome.Reject("host.bank.source_changed");
        if(carrier)
        {
            if(inheritance==null||string.IsNullOrWhiteSpace(source.CarrierBindingRaw))
                return HostGeneBankPlanOutcome.Reject("host.bank.source_changed");
            var trackedCarrier=current.Lifecycle.FindCarrier(source.MaterialId);
            if(trackedCarrier?.Carrier?.Payload==null||trackedCarrier.State!="core.active"||
                trackedCarrier.Quantity!=source.Quantity||
                trackedCarrier.Carrier.MaterialId!=source.MaterialId)
                return HostGeneBankPlanOutcome.Reject("host.bank.source_changed");
            if(!ValidateCarrierTemplate(source.Template,trackedCarrier)||
                !string.Equals(source.Template.Fingerprint(),source.PhysicalFingerprint,StringComparison.Ordinal))
                return HostGeneBankPlanOutcome.Reject("host.bank.unsupported_item");
            var resolvedCarrier=InheritanceCarrierBindingCodec.Resolve(source.CarrierBindingRaw,saveId,
                source.Quantity,current.Lifecycle.FindCarrier,source.Template.QualifiedItemId);
            if(resolvedCarrier.Status!=InheritanceCarrierBindingStatus.Resolved||
                resolvedCarrier.Carrier?.Carrier?.MaterialId!=source.MaterialId)
                return HostGeneBankPlanOutcome.Reject("host.bank.source_changed");
        }
        else
        {
            var material=current.Lifecycle.Find(source.MaterialId);
            var kind=material?.Record.Material.Kind;
            if(material==null||material.Record.MaterialId!=source.MaterialId||material.State!="core.active"||
                material.Quantity!=source.Quantity||
                kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete))
                return HostGeneBankPlanOutcome.Reject("host.bank.source_changed");
            var speciesId=material.Record.Material.Identity.SpeciesId;
            if(!ValidateTemplateMapping(source.Template,speciesId,kind.Value)||
                !string.Equals(source.Template.Fingerprint(),source.PhysicalFingerprint,StringComparison.Ordinal))
                return HostGeneBankPlanOutcome.Reject("host.bank.unsupported_item");
            var resolved=MaterialBindingCodec.Resolve(source.BindingRaw,saveId,source.Quantity,
                current.Lifecycle.Find,speciesId,kind);
            if(resolved.Status!=MaterialBindingStatus.Resolved)
                return HostGeneBankPlanOutcome.Reject("host.bank.source_changed");
        }
        if(request.Quantity>source.Quantity||source.MaximumStack<=0||
            source.Quantity>source.MaximumStack)
            return HostGeneBankPlanOutcome.Reject("host.bank.invalid_quantity",HostOperationStatus.InvalidRequest);
        if(!BankMatchesInventory(inventory,bank))
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        var sourceSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==source.Address);
        if(sourceSlot==null||sourceSlot.MaterialId!=source.MaterialId||sourceSlot.Quantity!=source.Quantity)
            return HostGeneBankPlanOutcome.Reject("host.bank.source_changed");
        int quantity=request.Quantity;
        bool whole=quantity==source.Quantity;
        string recordId=whole?source.MaterialId:ids.NewMaterialId;
        if(!whole&&!IsFreshMaterialId(recordId,current,bank,inventory,source.MaterialId))
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        if(bank.Find(recordId)!=null)
            return HostGeneBankPlanOutcome.Reject("host.bank.duplicate_record");
        var bankAddress=HostGeneBankAddress.Create(recordId);
        if(inventory.Slots.Any(slot=>slot.Address==bankAddress)||
            inventory.Slots.Any(slot=>slot.MaterialId==recordId&&!whole))
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        var nextBank=bank.With(bank.Records.Append(new HostGeneBankRecordState(recordId,recordId,quantity,
            source.Template,false){Carrier=carrier}));
        if(!HostGeneBankStateCodec.TryValidate(nextBank,out _))
            return HostGeneBankPlanOutcome.Reject("host.bank.payload_invalid");
        var changes=new List<InventorySlotChange>();
        if(whole)
        {
            changes.Add(new InventorySlotChange(source.Address,sourceSlot,null));
            changes.Add(new InventorySlotChange(bankAddress,null,new GeneticInventorySlot(bankAddress,recordId,quantity)));
        }
        else
        {
            changes.Add(new InventorySlotChange(source.Address,sourceSlot,
                new GeneticInventorySlot(source.Address,source.MaterialId,source.Quantity-quantity)));
            changes.Add(new InventorySlotChange(bankAddress,null,new GeneticInventorySlot(bankAddress,recordId,quantity)));
        }
        var plan=new GeneticInventoryPlan(ids.TransactionId,HostGeneBank.AdapterId,inventory.Revision,
            changes.AsReadOnly());
        var payload=new HostGeneBankEventPayload("deposit",rulesFingerprint,plan,time,recordId,
            recordId,source.MaterialId,source.Quantity,quantity,whole?null:quantity,
            null,whole?null:recordId,"bank",null,null,source.MaximumStack,null);
        string fingerprint=PayloadFingerprint(payload,ids.TransactionId);
        return PrepareJoint(request,raw,current,bank,nextBank,bankRevision,inventory,plan,payload,
            "core.gene_bank.deposit",recordId,ids.TransactionId,fingerprint,
            state=>carrier
                ?whole
                    ?state.Lifecycle.ChangeCarrierState(source.MaterialId,"core.stored",time,ids.Event0,
                        ids.OperationId,"gene-bank.deposit")
                    :state.Lifecycle.SplitCarrier(source.MaterialId,ids.NewMaterialId,quantity,time,
                        ids.Event0,ids.Event1)!=null&&
                        state.Lifecycle.ChangeCarrierState(ids.NewMaterialId,"core.stored",time,ids.Event2,
                            ids.OperationId,"gene-bank.deposit")
                :whole
                    ?state.Lifecycle.ChangeState(source.MaterialId,"core.stored",time,ids.Event0,ids.OperationId,
                        "gene-bank.deposit")
                    :state.Lifecycle.SplitBatch(source.MaterialId,ids.NewMaterialId,quantity,time,ids.Event0,ids.Event1)!=null&&
                        state.Lifecycle.ChangeState(ids.NewMaterialId,"core.stored",time,ids.Event2,ids.OperationId,
                            "gene-bank.deposit"),
            source.Template,new[]{recordId},-1);
    }

    private sealed record WithdrawTargetEvaluation(HostGeneBankTargetSlot Target,bool Merge,bool Mixed)
    {
        internal string TargetMaterialId=>Target.MaterialId??string.Empty;
    }

    private sealed record WithdrawMergeAllocation(HostGeneBankTargetSlot Target,int Quantity);

    private bool TryEvaluateWithdrawTarget(string recordId,HostGeneBankRecordState record,TrackedMaterial recordMaterial,
        HostGeneBankTargetSlot candidate,CoreSaveState current,int quantity,string? mixedFamilyId,
        out WithdrawTargetEvaluation? evaluation)
    {
        evaluation=null;
        if(candidate==null||candidate.SlotIndex<0||
            !PlayerAddressMatches(candidate.Address,playerContainerId,candidate.SlotIndex)||
            candidate.Address.ContainerId!=playerContainerId)return false;
        if(candidate.Empty)
        {
            int maximum=maxStack(record.Template);
            if(maximum<=0||quantity>maximum)return false;
            evaluation=new WithdrawTargetEvaluation(candidate,false,false);
            return true;
        }
        if(candidate.MaterialId==null||candidate.Template==null||candidate.Quantity<=0||
            !record.Template.Equals(candidate.Template)||candidate.MaximumStack<=0)return false;
        if((long)candidate.Quantity+quantity>Math.Min(candidate.MaximumStack,maxStack(record.Template)))
            return false;
        var targetMaterial=current.Lifecycle.Find(candidate.MaterialId);
        var kind=recordMaterial.Record.Material.Kind;
        if(targetMaterial==null||targetMaterial.Record.MaterialId!=candidate.MaterialId||
            targetMaterial.State!="core.active"||targetMaterial.Quantity!=candidate.Quantity||
            kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete)||
            targetMaterial.Record.Material.Kind!=kind)return false;
        if(candidate.BindingRaw!=null)
        {
            var resolved=MaterialBindingCodec.Resolve(candidate.BindingRaw,saveId,candidate.Quantity,
                current.Lifecycle.Find,targetMaterial.Record.Material.Identity.SpeciesId,
                kind);
            if(resolved.Status!=MaterialBindingStatus.Resolved)return false;
        }
        bool sameLineage=recordMaterial.Record.Lineage==targetMaterial.Record.Lineage;
        return TryPrepareMergeWithFamily(recordMaterial.Record,targetMaterial.Record,sameLineage,mixedFamilyId,
            out _,out bool mixed)&&(evaluation=new WithdrawTargetEvaluation(candidate,true,mixed))!=null;
    }

    private bool TryPrepareMergeWithFamily(GeneticRecord first,GeneticRecord second,bool sameLineage,
        string? mixedFamilyId,out MaterialMergeResult? result,out bool mixed)
    {
        mixed=!sameLineage;
        if(mixed&&string.IsNullOrWhiteSpace(mixedFamilyId))
        {
            result=null;
            return false;
        }
        result=merge.Prepare(first,second,MergePolicy.SameGenotype,mixed?mixedFamilyId:null);
        return result.Allowed;
    }

    /// <summary>
    /// 评估载体取出的目标背包槽：空槽可新建，占用槽必须模板一致且 Core 判定载荷完全等价
    /// （InheritanceCarrierRules.Equivalent）；绝不按名称或外观猜测合并兼容性。
    /// </summary>
    private bool TryEvaluateCarrierWithdrawTarget(HostGeneBankRecordState record,TrackedCarrier recordCarrier,
        HostGeneBankTargetSlot candidate,CoreSaveState current,int quantity,out WithdrawTargetEvaluation? evaluation)
    {
        evaluation=null;
        if(candidate==null||candidate.SlotIndex<0||
            !PlayerAddressMatches(candidate.Address,playerContainerId,candidate.SlotIndex)||
            candidate.Address.ContainerId!=playerContainerId||
            recordCarrier?.Carrier?.Payload==null||inheritance==null)return false;
        if(candidate.Empty)
        {
            int maximum=maxStack(record.Template);
            if(maximum<=0||quantity>maximum)return false;
            evaluation=new WithdrawTargetEvaluation(candidate,false,false);
            return true;
        }
        if(!candidate.IsCarrier||string.IsNullOrWhiteSpace(candidate.CarrierBindingRaw)||
            candidate.MaterialId==null||candidate.Template==null||candidate.Quantity<=0||
            !record.Template.Equals(candidate.Template)||candidate.MaximumStack<=0)return false;
        if((long)candidate.Quantity+quantity>Math.Min(candidate.MaximumStack,maxStack(record.Template)))
            return false;
        var targetCarrier=current.Lifecycle.FindCarrier(candidate.MaterialId);
        if(targetCarrier?.Carrier?.Payload==null||targetCarrier.State!="core.active"||
            targetCarrier.Quantity!=candidate.Quantity||
            targetCarrier.Carrier.MaterialId!=candidate.MaterialId||
            !ValidateCarrierTemplate(candidate.Template,targetCarrier)||
            !InheritanceCarrierRules.Equivalent(recordCarrier.Carrier,targetCarrier.Carrier))
            return false;
        var resolved=InheritanceCarrierBindingCodec.Resolve(candidate.CarrierBindingRaw,saveId,candidate.Quantity,
            current.Lifecycle.FindCarrier,candidate.Template.QualifiedItemId);
        if(resolved.Status!=InheritanceCarrierBindingStatus.Resolved||
            resolved.Carrier?.Carrier?.MaterialId!=candidate.MaterialId)return false;
        evaluation=new WithdrawTargetEvaluation(candidate,true,false);
        return true;
    }

    /// <summary>
    /// 规划兼容堆叠与空槽共同承载的自动取出：优先把数量填入已有同模板兼容堆叠，
    /// 剩余数量进入一个空槽；复用同一 Core 合并/拆分/状态语义与恢复载荷校验。
    /// </summary>
    private HostGeneBankPlanOutcome PlanSplitWithdraw(HostGeneBankRequest request,CoreSaveSnapshot raw,
        CoreSaveState current,HostGeneBankState bank,int bankRevision,HostGeneBankRecordState record,
        HostGeneBankTargetSlot? emptyTarget,IReadOnlyList<WithdrawMergeAllocation> mergePlans,int remaining,
        GeneticInventorySnapshot inventory,HostGeneBankIds ids,GeneticTime time)
    {
        if(mergePlans==null||mergePlans.Count==0||remaining<0||(emptyTarget==null&&remaining>0)||
            mergePlans.Count==1&&remaining==0)
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        int quantity=request.Quantity;
        bool whole=quantity==record.Quantity;
        int totalMerged=mergePlans.Sum(item=>item.Quantity);
        if(totalMerged+remaining!=quantity||
            mergePlans.Any(item=>item==null||item.Target==null||item.Target.MaterialId==null||item.Quantity<=0))
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        var bankAddress=HostGeneBankAddress.Create(record.RecordId);
        var bankSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==bankAddress);
        if(bankSlot==null||bankSlot.MaterialId!=record.MaterialId||bankSlot.Quantity!=record.Quantity)
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        int maximumStack=maxStack(record.Template);
        if(maximumStack<=0)return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        int firstSlot=mergePlans[0].Target.SlotIndex;
        if(record.Protected)
        {
            string token=HostGeneBankConfirmationToken.Compute(saveId,
                "withdraw-split",record.RecordId,record.MaterialId,
                record.Quantity.ToString(CultureInfo.InvariantCulture),
                quantity.ToString(CultureInfo.InvariantCulture),
                string.Join(",",mergePlans.Select(item=>item.Target.SlotIndex.ToString(CultureInfo.InvariantCulture)+
                    ":"+item.Quantity.ToString(CultureInfo.InvariantCulture))),
                remaining.ToString(CultureInfo.InvariantCulture),
                emptyTarget?.SlotIndex.ToString(CultureInfo.InvariantCulture)??string.Empty,
                raw.Revision.ToString(CultureInfo.InvariantCulture),
                bankRevision.ToString(CultureInfo.InvariantCulture));
            if(string.IsNullOrWhiteSpace(request.ConfirmationToken))
                return HostGeneBankPlanOutcome.Confirmation(HostGeneBankConfirmationFlags.ProtectedRecord,token,
                    firstSlot,record.RecordId);
            if(!string.Equals(request.ConfirmationToken,token,StringComparison.Ordinal))
                return HostGeneBankPlanOutcome.Reject("host.bank.confirmation_stale");
        }
        else if(!string.IsNullOrWhiteSpace(request.ConfirmationToken))
            return HostGeneBankPlanOutcome.Reject("host.bank.confirmation_unexpected");
        string activeSourceId=whole?record.MaterialId:ids.NewMaterialId;
        if(string.IsNullOrWhiteSpace(activeSourceId)||
            (!whole&&!IsFreshMaterialId(activeSourceId,current,bank,inventory,record.RecordId)))
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        var reserved=new HashSet<string>(StringComparer.Ordinal){activeSourceId,record.MaterialId};
        var mergedIds=new List<string>(mergePlans.Count);
        for(int index=0;index<mergePlans.Count;index++)
        {
            var allocation=mergePlans[index];
            var targetSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==allocation.Target.Address);
            if(targetSlot==null||targetSlot.MaterialId!=allocation.Target.MaterialId||
                targetSlot.Quantity!=allocation.Target.Quantity)
                return HostGeneBankPlanOutcome.Reject("host.bank.target_changed");
            string mergedId="host.bank.withdraw-merge."+HostStableIdentity.Fingerprint(
                ids.TransactionId,"merge-material",index.ToString(CultureInfo.InvariantCulture),
                allocation.Target.Address.SlotId);
            if(reserved.Contains(mergedId)||!IsFreshMaterialId(mergedId,current,bank,inventory,null))
                return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
            reserved.Add(mergedId);
            mergedIds.Add(mergedId);
        }
        if(remaining>0)
        {
            if(emptyTarget==null||!emptyTarget.Empty||inventory.Slots.Any(slot=>slot.Address==emptyTarget.Address)||
                remaining>maximumStack||emptyTarget.SlotIndex<0)
                return HostGeneBankPlanOutcome.Reject("host.bank.no_space");
        }
        var nextBank=whole?bank.With(bank.Records.Where(item=>item.RecordId!=record.RecordId)):
            bank.With(bank.Records.Select(item=>item.RecordId==record.RecordId?
                item with {Quantity=item.Quantity-quantity}:item));
        if(!HostGeneBankStateCodec.TryValidate(nextBank,out _))
            return HostGeneBankPlanOutcome.Reject("host.bank.payload_invalid");
        var changes=new List<InventorySlotChange>();
        changes.Add(new InventorySlotChange(bankAddress,bankSlot,whole?null:
            new GeneticInventorySlot(bankAddress,record.MaterialId,record.Quantity-quantity)));
        for(int index=0;index<mergePlans.Count;index++)
        {
            var allocation=mergePlans[index];
            var targetSlot=inventory.Slots.Single(slot=>slot.Address==allocation.Target.Address);
            changes.Add(new InventorySlotChange(targetSlot.Address,targetSlot,
                new GeneticInventorySlot(targetSlot.Address,mergedIds[index],targetSlot.Quantity+allocation.Quantity)));
        }
        if(remaining>0&&emptyTarget!=null)
        {
            changes.Add(new InventorySlotChange(emptyTarget.Address,null,
                new GeneticInventorySlot(emptyTarget.Address,activeSourceId,remaining)));
        }
        var plan=new GeneticInventoryPlan(ids.TransactionId,HostGeneBank.AdapterId,inventory.Revision,
            changes.AsReadOnly());
        if(!GeneticInventoryValidation.TryProject(inventory,plan,out _))
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        string? outputMaterialId=remaining>0?activeSourceId:mergedIds[^1];
        var payload=new HostGeneBankEventPayload("withdraw",rulesFingerprint,plan,time,record.RecordId,
            record.MaterialId,record.MaterialId,record.Quantity,quantity,whole?null:quantity,null,
            outputMaterialId,"split",mergePlans[0].Target.MaterialId,mergePlans[0].Target.Quantity,
            maximumStack,null);
        string fingerprint=PayloadFingerprint(payload,ids.TransactionId);
        string Event(int index,string stage)=>"host.bank.withdraw-event."+HostStableIdentity.Fingerprint(
            ids.TransactionId,index.ToString(CultureInfo.InvariantCulture),stage);
        return PrepareJoint(request,raw,current,bank,nextBank,bankRevision,inventory,plan,payload,
            "core.gene_bank.withdraw",record.RecordId,ids.TransactionId,fingerprint,
            state=>
            {
                if(whole)
                {
                    if(!state.Lifecycle.ChangeState(activeSourceId,"core.active",time,ids.Event0,
                        ids.OperationId,"gene-bank.withdraw.merge"))return false;
                }
                else
                {
                    if(state.Lifecycle.SplitBatch(record.MaterialId,activeSourceId,quantity,time,
                        ids.Event0,ids.Event1)==null)return false;
                    if(!state.Lifecycle.ChangeState(activeSourceId,"core.active",time,ids.Event2,
                        ids.OperationId,"gene-bank.withdraw"))return false;
                }
                for(int index=0;index<mergePlans.Count;index++)
                {
                    var allocation=mergePlans[index];
                    if(state.Lifecycle.MergeBatches(activeSourceId,allocation.Target.MaterialId!,
                        mergedIds[index],allocation.Quantity,merge,MergePolicy.SameGenotype,time,
                        Event(index,"source"),Event(index,"target"),Event(index,"output"),null)==null)
                        return false;
                }
                var remainder=state.Lifecycle.Find(activeSourceId);
                if(remaining>0)
                    return remainder!=null&&remainder.State=="core.active"&&remainder.Quantity==remaining;
                return remainder==null||remainder.State!="core.active";
            },record.Template,new[]{record.RecordId},firstSlot);
    }

    /// <summary>规划从种质库记录取出到背包空槽或兼容堆叠（自动选择或指定目标槽）。</summary>
    internal HostGeneBankPlanOutcome PlanWithdraw(HostGeneBankRequest request,
        IReadOnlyList<HostGeneBankTargetSlot>? targets,GeneticInventorySnapshot inventory,HostGeneBankIds ids,
        GeneticTime time)
    {
        if(request==null||request.Action!=HostGeneBankAction.WithdrawToInventory||
            string.IsNullOrWhiteSpace(request.RequestId)||!HostGeneBank.ValidIdentifier(request.RecordId)||
            request.SourceSlot!=-1||request.TargetRecordId!=null||request.ProtectionValue.HasValue||
            request.Quantity<=0||targets==null||ids==null||
            string.IsNullOrWhiteSpace(ids.TransactionId)||string.IsNullOrWhiteSpace(ids.OperationId)||
            string.IsNullOrWhiteSpace(ids.Event0)||string.IsNullOrWhiteSpace(ids.Event1)||
            string.IsNullOrWhiteSpace(ids.Event2)||string.IsNullOrWhiteSpace(ids.Event3)||
            !ValidTime(time))
            return HostGeneBankPlanOutcome.Reject("host.bank.invalid_request",HostOperationStatus.InvalidRequest);
        if(!LoadCurrent(out var raw,out var current,out var bank,out int bankRevision,out var failure))
            return failure??HostGeneBankPlanOutcome.Reject("host.bank.unavailable",HostOperationStatus.Unavailable);
        if(failure!=null)return failure;
        if(!CheckRevisions(request,raw,bankRevision,out failure))
            return failure??HostGeneBankPlanOutcome.Reject("host.bank.stale");
        if(failure!=null)return failure;
        var record=bank.Find(request.RecordId);
        if(record==null)return HostGeneBankPlanOutcome.Reject("host.bank.record_missing");
        if(record.Protected&&!request.ManualOperation)
            return HostGeneBankPlanOutcome.Reject("host.bank.manual_operation_required");
        if(request.ExpectedMaterialId!=null&&
            !string.Equals(request.ExpectedMaterialId,record.MaterialId,StringComparison.Ordinal))
            return HostGeneBankPlanOutcome.Reject("host.bank.record_changed");
        if(request.ExpectedQuantity!=record.Quantity||request.Quantity>record.Quantity)
            return HostGeneBankPlanOutcome.Reject("host.bank.invalid_quantity",
                request.ExpectedQuantity!=record.Quantity?HostOperationStatus.Rejected:HostOperationStatus.InvalidRequest);
        bool carrier=record.Carrier;
        TrackedMaterial? recordMaterial=null;
        TrackedCarrier? recordCarrier=null;
        if(carrier)
        {
            if(inheritance==null)return HostGeneBankPlanOutcome.Reject("host.bank.template_mapping");
            recordCarrier=current.Lifecycle.FindCarrier(record.MaterialId);
            if(recordCarrier?.Carrier?.Payload==null||recordCarrier.State!="core.stored"||
                recordCarrier.Quantity!=record.Quantity||
                recordCarrier.Carrier.MaterialId!=record.MaterialId)
                return HostGeneBankPlanOutcome.Reject("host.bank.record_changed");
            if(!ValidateCarrierTemplate(record.Template,recordCarrier))
                return HostGeneBankPlanOutcome.Reject("host.bank.template_mapping");
        }
        else
        {
            recordMaterial=current.Lifecycle.Find(record.MaterialId);
            var kind=recordMaterial?.Record.Material.Kind;
            if(recordMaterial==null||recordMaterial.State!="core.stored"||
                recordMaterial.Quantity!=record.Quantity||
                kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete))
                return HostGeneBankPlanOutcome.Reject("host.bank.record_changed");
            if(!ValidateTemplateMapping(record.Template,recordMaterial.Record.Material.Identity.SpeciesId,kind.Value))
                return HostGeneBankPlanOutcome.Reject("host.bank.template_mapping");
        }
        if(!BankMatchesInventory(inventory,bank))
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        var bankAddress=HostGeneBankAddress.Create(record.RecordId);
        var bankSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==bankAddress);
        if(bankSlot==null||bankSlot.MaterialId!=record.MaterialId||bankSlot.Quantity!=record.Quantity)
            return HostGeneBankPlanOutcome.Reject("host.bank.record_changed");
        int quantity=request.Quantity;
        bool whole=quantity==record.Quantity;
        bool EvaluateTarget(HostGeneBankTargetSlot candidate,int targetQuantity,
            out WithdrawTargetEvaluation? evaluation)=>
            carrier
                ?TryEvaluateCarrierWithdrawTarget(record,recordCarrier!,candidate,current,targetQuantity,out evaluation)
                :TryEvaluateWithdrawTarget(record.RecordId,record,recordMaterial!,candidate,current,targetQuantity,
                    ids.MixedFamilyId,out evaluation);
        var ordered=targets.Where(target=>target!=null).OrderBy(target=>target.SlotIndex).ToArray();
        if(ordered.Select(target=>target.SlotIndex).Distinct().Count()!=ordered.Length||
            ordered.Any(target=>target.Address==null))
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        WithdrawTargetEvaluation? selected=null;
        bool explicitTarget=request.TargetSlot>=0;
        if(!explicitTarget&&!carrier)
        {
            var mergePlans=new List<WithdrawMergeAllocation>();
            int remainingSplit=quantity;
            int maximumStack=maxStack(record.Template);
            if(maximumStack>0)
            {
                foreach(var candidate in ordered)
                {
                    if(remainingSplit<=0)break;
                    if(candidate.Empty||candidate.MaterialId==null||candidate.Template==null||
                        !candidate.Template.Equals(record.Template)||candidate.MaximumStack<=0)continue;
                    if(!EvaluateTarget(candidate,1,out var evaluation)||evaluation==null||
                        !evaluation.Merge||evaluation.Mixed)continue;
                    int capacity=Math.Min(candidate.MaximumStack,maximumStack)-candidate.Quantity;
                    if(capacity<=0)continue;
                    int take=Math.Min(remainingSplit,capacity);
                    if(take<=0)continue;
                    mergePlans.Add(new WithdrawMergeAllocation(candidate,take));
                    remainingSplit-=take;
                }
            }
            if(mergePlans.Count>0)
            {
                HostGeneBankTargetSlot? splitEmpty=null;
                if(remainingSplit>0&&maximumStack>0&&remainingSplit<=maximumStack)
                {
                    foreach(var candidate in ordered)
                    {
                        if(!candidate.Empty||candidate.SlotIndex<0)continue;
                        if(inventory.Slots.Any(slot=>slot.Address==candidate.Address))continue;
                        splitEmpty=candidate;
                        break;
                    }
                }
                bool useSplit=mergePlans.Count>1||(remainingSplit>0&&splitEmpty!=null);
                if(useSplit)
                {
                    if(remainingSplit>0&&splitEmpty==null)
                        return HostGeneBankPlanOutcome.Reject("host.bank.no_space");
                    return PlanSplitWithdraw(request,raw,current,bank,bankRevision,record,splitEmpty,
                        mergePlans,remainingSplit,inventory,ids,time);
                }
            }
        }
        if(explicitTarget)
        {
            var candidate=ordered.SingleOrDefault(target=>target.SlotIndex==request.TargetSlot);
            if(candidate==null)return HostGeneBankPlanOutcome.Reject("host.bank.target_changed");
            bool emptyExpected=string.IsNullOrEmpty(request.ExpectedTargetMaterialId)&&
                request.ExpectedTargetQuantity==0;
            bool exact=request.ExpectedTargetMaterialId!=null&&
                request.ExpectedTargetQuantity==candidate.Quantity;
            if(candidate.Empty?(!emptyExpected):
                !(exact&&request.ExpectedTargetMaterialId==candidate.MaterialId))
                return HostGeneBankPlanOutcome.Reject("host.bank.target_changed");
            if(!EvaluateTarget(candidate,quantity,out selected)||selected==null)
                return HostGeneBankPlanOutcome.Reject("host.bank.target_unavailable");
        }
        else
        {
            WithdrawTargetEvaluation? emptyCandidate=null,mixedCandidate=null;
            foreach(var candidate in ordered)
            {
                if(!EvaluateTarget(candidate,quantity,out var evaluation)||evaluation==null)continue;
                if(!evaluation.Merge)
                {
                    emptyCandidate??=evaluation;
                    continue;
                }
                if(!evaluation.Mixed)
                {
                    selected=evaluation;
                    break;
                }
                mixedCandidate??=evaluation;
            }
            selected??=emptyCandidate??mixedCandidate;
            if(selected==null)return HostGeneBankPlanOutcome.Reject("host.bank.no_space");
        }
        var target=selected.Target;
        bool needsProtected=record.Protected;
        bool needsMixed=selected.Merge&&selected.Mixed;
        var confirmations=(needsProtected?HostGeneBankConfirmationFlags.ProtectedRecord:HostGeneBankConfirmationFlags.None)|
            (needsMixed?HostGeneBankConfirmationFlags.MixedLineage:HostGeneBankConfirmationFlags.None);
        if(confirmations!=HostGeneBankConfirmationFlags.None)
        {
            string token=HostGeneBankConfirmationToken.Compute(saveId,
                "withdraw",record.RecordId,record.MaterialId,record.Quantity.ToString(CultureInfo.InvariantCulture),
                quantity.ToString(CultureInfo.InvariantCulture),target.SlotIndex.ToString(CultureInfo.InvariantCulture),
                target.Address.SlotId,target.Empty?"empty":"occupied",target.MaterialId??string.Empty,
                target.Quantity.ToString(CultureInfo.InvariantCulture),target.PhysicalFingerprint??string.Empty,
                record.Protected?"1":"0",needsMixed?"1":"0",raw.Revision.ToString(CultureInfo.InvariantCulture),
                bankRevision.ToString(CultureInfo.InvariantCulture));
            if(string.IsNullOrWhiteSpace(request.ConfirmationToken))
                return HostGeneBankPlanOutcome.Confirmation(confirmations,token,target.SlotIndex,record.RecordId);
            if(!string.Equals(request.ConfirmationToken,token,StringComparison.Ordinal))
                return HostGeneBankPlanOutcome.Reject("host.bank.confirmation_stale");
        }
        else if(!string.IsNullOrWhiteSpace(request.ConfirmationToken))
            return HostGeneBankPlanOutcome.Reject("host.bank.confirmation_unexpected");
        string? outputMaterialId=null;
        TrackedMaterial? targetMaterial=null;
        TrackedCarrier? targetCarrier=null;
        MaterialMergeResult? mergeResult=null;
        if(selected.Merge)
        {
            if(carrier)
            {
                targetCarrier=current.Lifecycle.FindCarrier(target.MaterialId!);
                if(targetCarrier?.Carrier?.Payload==null||targetCarrier.State!="core.active"||
                    targetCarrier.Quantity!=target.Quantity||
                    targetCarrier.Carrier.MaterialId!=target.MaterialId)
                    return HostGeneBankPlanOutcome.Reject("host.bank.target_changed");
                if(selected.Mixed||
                    !InheritanceCarrierRules.Equivalent(recordCarrier!.Carrier,targetCarrier.Carrier))
                    return HostGeneBankPlanOutcome.Reject("host.bank.merge_incompatible");
            }
            else
            {
                targetMaterial=current.Lifecycle.Find(target.MaterialId!);
                if(targetMaterial==null||targetMaterial.State!="core.active"||
                    targetMaterial.Quantity!=target.Quantity||
                    targetMaterial.Record.Material.Kind!=recordMaterial!.Record.Material.Kind)
                    return HostGeneBankPlanOutcome.Reject("host.bank.target_changed");
                bool same=recordMaterial!.Record.Lineage==targetMaterial.Record.Lineage;
                if(!TryPrepareMergeWithFamily(recordMaterial.Record,targetMaterial.Record,same,ids.MixedFamilyId,
                    out mergeResult,out bool mixed)||mergeResult==null||!mergeResult.Allowed||
                    mixed!=selected.Mixed)
                    return HostGeneBankPlanOutcome.Reject("host.bank.merge_incompatible");
            }
            outputMaterialId=ids.NewMaterialId;
            if(!IsFreshMaterialId(outputMaterialId,current,bank,inventory,null))
                return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        }
        else if(!whole)
        {
            outputMaterialId=ids.NewMaterialId;
            if(!IsFreshMaterialId(outputMaterialId,current,bank,inventory,null))
                return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        }
        if(outputMaterialId!=null&&bank.Find(outputMaterialId)!=null)
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        var nextBank=whole?bank.With(bank.Records.Where(item=>item.RecordId!=record.RecordId)):
            bank.With(bank.Records.Select(item=>item.RecordId==record.RecordId?
                item with {Quantity=item.Quantity-quantity}:item));
        if(!HostGeneBankStateCodec.TryValidate(nextBank,out _))
            return HostGeneBankPlanOutcome.Reject("host.bank.payload_invalid");
        var targetAddress=target.Address;
        var changes=new List<InventorySlotChange>();
        if(!selected.Merge)
        {
            if(whole)
            {
                changes.Add(new InventorySlotChange(bankAddress,bankSlot,null));
                changes.Add(new InventorySlotChange(targetAddress,null,
                    new GeneticInventorySlot(targetAddress,record.MaterialId,quantity)));
            }
            else
            {
                changes.Add(new InventorySlotChange(bankAddress,bankSlot,
                    new GeneticInventorySlot(bankAddress,record.MaterialId,record.Quantity-quantity)));
                changes.Add(new InventorySlotChange(targetAddress,null,
                    new GeneticInventorySlot(targetAddress,outputMaterialId!,quantity)));
            }
        }
        else
        {
            var targetSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==targetAddress);
            if(targetSlot==null||targetSlot.MaterialId!=target.MaterialId||targetSlot.Quantity!=target.Quantity)
                return HostGeneBankPlanOutcome.Reject("host.bank.target_changed");
            changes.Add(new InventorySlotChange(bankAddress,bankSlot,whole?null:
                new GeneticInventorySlot(bankAddress,record.MaterialId,record.Quantity-quantity)));
            changes.Add(new InventorySlotChange(targetAddress,targetSlot,
                new GeneticInventorySlot(targetAddress,outputMaterialId!,target.Quantity+quantity)));
        }
        var plan=new GeneticInventoryPlan(ids.TransactionId,HostGeneBank.AdapterId,inventory.Revision,
            changes.AsReadOnly());
        string? targetKind=selected.Merge?"merge":"empty";
        var payload=new HostGeneBankEventPayload("withdraw",rulesFingerprint,plan,time,record.RecordId,
            record.MaterialId,record.MaterialId,record.Quantity,quantity,
            whole?null:quantity,
            null,outputMaterialId,targetKind,selected.Merge?target.MaterialId:null,
            selected.Merge?target.Quantity:null,maxStack(record.Template),
            selected.Mixed?ids.MixedFamilyId:null);
        string fingerprint=PayloadFingerprint(payload,ids.TransactionId);
        var output=outputMaterialId;
        return PrepareJoint(request,raw,current,bank,nextBank,bankRevision,inventory,plan,payload,
            "core.gene_bank.withdraw",record.RecordId,ids.TransactionId,fingerprint,
            state=>
            {
                if(carrier)
                {
                    if(selected.Merge)
                    {
                        if(!state.Lifecycle.ChangeCarrierState(record.MaterialId,"core.active",time,ids.Event0,
                            ids.OperationId,"gene-bank.withdraw.merge"))return false;
                        if(state.Lifecycle.MergeCarriers(record.MaterialId,targetCarrier!.Carrier.MaterialId!,
                            output!,quantity,time,ids.Event1,ids.Event2,ids.Event3)==null)return false;
                        if(!whole)
                            return state.Lifecycle.ChangeCarrierState(record.MaterialId,"core.stored",time,ids.Event4,
                                ids.OperationId,"gene-bank.withdraw.remainder");
                        return true;
                    }
                    if(whole)
                        return state.Lifecycle.ChangeCarrierState(record.MaterialId,"core.active",time,ids.Event0,
                            ids.OperationId,"gene-bank.withdraw");
                    return state.Lifecycle.SplitCarrier(record.MaterialId,output!,quantity,time,ids.Event0,ids.Event1)!=null&&
                        state.Lifecycle.ChangeCarrierState(output!,"core.active",time,ids.Event2,ids.OperationId,
                            "gene-bank.withdraw");
                }
                if(selected.Merge)
                {
                    if(!state.Lifecycle.ChangeState(record.MaterialId,"core.active",time,ids.Event0,ids.OperationId,
                        "gene-bank.withdraw.merge"))return false;
                    if(state.Lifecycle.MergeBatches(record.MaterialId,targetMaterial!.Record.MaterialId!,
                        output!,quantity,merge,MergePolicy.SameGenotype,time,ids.Event1,ids.Event2,ids.Event3,
                        selected.Mixed?ids.MixedFamilyId:null)==null)return false;
                    if(!whole)
                        return state.Lifecycle.ChangeState(record.MaterialId,"core.stored",time,ids.Event4,
                            ids.OperationId,"gene-bank.withdraw.remainder");
                    return true;
                }
                if(whole)
                    return state.Lifecycle.ChangeState(record.MaterialId,"core.active",time,ids.Event0,ids.OperationId,
                        "gene-bank.withdraw");
                return state.Lifecycle.SplitBatch(record.MaterialId,output!,quantity,time,ids.Event0,ids.Event1)!=null&&
                    state.Lifecycle.ChangeState(output!,"core.active",time,ids.Event2,ids.OperationId,
                        "gene-bank.withdraw");
            },record.Template,new[]{record.RecordId},target.SlotIndex);
    }

    /// <summary>规划两条权威种质库记录的整批合并；混合家系与受保护记录需绑定范围令牌确认。</summary>
    internal HostGeneBankPlanOutcome PlanMergeRecords(HostGeneBankRequest request,GeneticInventorySnapshot inventory,
        HostGeneBankIds ids,GeneticTime time)
    {
        if(request==null||request.Action!=HostGeneBankAction.MergeRecords||
            string.IsNullOrWhiteSpace(request.RequestId)||!HostGeneBank.ValidIdentifier(request.RecordId)||
            !HostGeneBank.ValidIdentifier(request.TargetRecordId)||request.RecordId==request.TargetRecordId||
            request.SourceSlot!=-1||request.TargetSlot!=-1||request.ProtectionValue.HasValue||
            request.Quantity!=1||ids==null||string.IsNullOrWhiteSpace(ids.TransactionId)||
            string.IsNullOrWhiteSpace(ids.OperationId)||string.IsNullOrWhiteSpace(ids.Event0)||
            string.IsNullOrWhiteSpace(ids.Event1)||string.IsNullOrWhiteSpace(ids.Event2)||
            string.IsNullOrWhiteSpace(ids.NewMaterialId)||!ValidTime(time))
            return HostGeneBankPlanOutcome.Reject("host.bank.invalid_request",HostOperationStatus.InvalidRequest);
        if(!LoadCurrent(out var raw,out var current,out var bank,out int bankRevision,out var failure))
            return failure??HostGeneBankPlanOutcome.Reject("host.bank.unavailable",HostOperationStatus.Unavailable);
        if(failure!=null)return failure;
        if(!CheckRevisions(request,raw,bankRevision,out failure))
            return failure??HostGeneBankPlanOutcome.Reject("host.bank.stale");
        if(failure!=null)return failure;
        var source=bank.Find(request.RecordId);
        var target=bank.Find(request.TargetRecordId);
        if(source==null||target==null)return HostGeneBankPlanOutcome.Reject("host.bank.record_missing");
        if(source.Protected||target.Protected)
            return HostGeneBankPlanOutcome.Reject("host.bank.protected_merge_forbidden");
        if(request.ExpectedQuantity!=source.Quantity||request.ExpectedTargetQuantity!=target.Quantity)
            return HostGeneBankPlanOutcome.Reject("host.bank.record_changed");
        if(!source.Template.Equals(target.Template))
            return HostGeneBankPlanOutcome.Reject("host.bank.merge_incompatible");
        int maximum=maxStack(source.Template);
        if(maximum<=0||source.Quantity+target.Quantity>maximum)
            return HostGeneBankPlanOutcome.Reject("host.bank.merge_overflow");
        bool carrier=source.Carrier;
        if(source.Carrier!=target.Carrier)
            return HostGeneBankPlanOutcome.Reject("host.bank.merge_incompatible");
        bool mixed=false;
        if(carrier)
        {
            if(inheritance==null)
                return HostGeneBankPlanOutcome.Reject("host.bank.template_mapping");
            var sourceCarrier=current.Lifecycle.FindCarrier(source.MaterialId);
            var targetCarrier=current.Lifecycle.FindCarrier(target.MaterialId);
            if(sourceCarrier?.Carrier?.Payload==null||targetCarrier?.Carrier?.Payload==null||
                sourceCarrier.State!="core.stored"||targetCarrier.State!="core.stored"||
                sourceCarrier.Quantity!=source.Quantity||targetCarrier.Quantity!=target.Quantity)
                return HostGeneBankPlanOutcome.Reject("host.bank.record_changed");
            if(!ValidateCarrierTemplate(source.Template,sourceCarrier)||
                !ValidateCarrierTemplate(target.Template,targetCarrier))
                return HostGeneBankPlanOutcome.Reject("host.bank.template_mapping");
            if(!InheritanceCarrierRules.Equivalent(sourceCarrier.Carrier,targetCarrier.Carrier))
                return HostGeneBankPlanOutcome.Reject("host.bank.merge_incompatible");
        }
        else
        {
            var sourceMaterial=current.Lifecycle.Find(source.MaterialId);
            var targetMaterial=current.Lifecycle.Find(target.MaterialId);
            var kind=sourceMaterial?.Record.Material.Kind;
            if(sourceMaterial==null||targetMaterial==null||sourceMaterial.State!="core.stored"||
                targetMaterial.State!="core.stored"||sourceMaterial.Quantity!=source.Quantity||
                targetMaterial.Quantity!=target.Quantity||
                kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete)||
                targetMaterial.Record.Material.Kind!=kind)
                return HostGeneBankPlanOutcome.Reject("host.bank.record_changed");
            if(!ValidateTemplateMapping(source.Template,sourceMaterial.Record.Material.Identity.SpeciesId,kind.Value)||
                !ValidateTemplateMapping(target.Template,targetMaterial.Record.Material.Identity.SpeciesId,kind.Value))
                return HostGeneBankPlanOutcome.Reject("host.bank.template_mapping");
            bool sameLineage=sourceMaterial.Record.Lineage==targetMaterial.Record.Lineage;
            if(!TryPrepareMergeWithFamily(sourceMaterial.Record,targetMaterial.Record,sameLineage,ids.MixedFamilyId,
                out var mergeResult,out mixed)||mergeResult==null||!mergeResult.Allowed)
                return HostGeneBankPlanOutcome.Reject("host.bank.merge_incompatible");
        }
        if(!BankMatchesInventory(inventory,bank))
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        var confirmations=mixed?HostGeneBankConfirmationFlags.MixedLineage:HostGeneBankConfirmationFlags.None;
        if(confirmations!=HostGeneBankConfirmationFlags.None)
        {
            string token=HostGeneBankConfirmationToken.Compute(saveId,
                "merge",source.RecordId,source.Quantity.ToString(CultureInfo.InvariantCulture),
                target.RecordId,target.Quantity.ToString(CultureInfo.InvariantCulture),
                mixed?"1":"0",
                raw.Revision.ToString(CultureInfo.InvariantCulture),
                bankRevision.ToString(CultureInfo.InvariantCulture),
                maximum.ToString(CultureInfo.InvariantCulture));
            if(string.IsNullOrWhiteSpace(request.ConfirmationToken))
                return HostGeneBankPlanOutcome.Confirmation(confirmations,token,-1,source.RecordId);
            if(!string.Equals(request.ConfirmationToken,token,StringComparison.Ordinal))
                return HostGeneBankPlanOutcome.Reject("host.bank.confirmation_stale");
        }
        else if(!string.IsNullOrWhiteSpace(request.ConfirmationToken))
            return HostGeneBankPlanOutcome.Reject("host.bank.confirmation_unexpected");
        string outputMaterialId=ids.NewMaterialId;
        if(!IsFreshMaterialId(outputMaterialId,current,bank,inventory,null))
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        int total=source.Quantity+target.Quantity;
        var nextBank=bank.With(bank.Records.Where(item=>item.RecordId!=source.RecordId&&item.RecordId!=target.RecordId)
            .Append(new HostGeneBankRecordState(outputMaterialId,outputMaterialId,total,source.Template,false)
            {
                Carrier=carrier
            }));
        if(!HostGeneBankStateCodec.TryValidate(nextBank,out _))
            return HostGeneBankPlanOutcome.Reject("host.bank.payload_invalid");
        var sourceAddress=HostGeneBankAddress.Create(source.RecordId);
        var targetAddress=HostGeneBankAddress.Create(target.RecordId);
        var outputAddress=HostGeneBankAddress.Create(outputMaterialId);
        var sourceSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==sourceAddress);
        var targetSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==targetAddress);
        if(sourceSlot==null||sourceSlot.MaterialId!=source.MaterialId||sourceSlot.Quantity!=source.Quantity||
            targetSlot==null||targetSlot.MaterialId!=target.MaterialId||targetSlot.Quantity!=target.Quantity)
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        var changes=new[]
        {
            new InventorySlotChange(sourceAddress,sourceSlot,null),
            new InventorySlotChange(targetAddress,targetSlot,null),
            new InventorySlotChange(outputAddress,null,new GeneticInventorySlot(outputAddress,outputMaterialId,total))
        };
        var plan=new GeneticInventoryPlan(ids.TransactionId,HostGeneBank.AdapterId,inventory.Revision,
            Array.AsReadOnly(changes));
        var payload=new HostGeneBankEventPayload("merge",rulesFingerprint,plan,time,outputMaterialId,
            outputMaterialId,source.MaterialId,source.Quantity,total,null,target.RecordId,outputMaterialId,
            "bank",target.MaterialId,target.Quantity,maximum,mixed?ids.MixedFamilyId:null);
        string fingerprint=PayloadFingerprint(payload,ids.TransactionId);
        return PrepareJoint(request,raw,current,bank,nextBank,bankRevision,inventory,plan,payload,
            "core.gene_bank.merge",outputMaterialId,ids.TransactionId,fingerprint,
            state=>carrier
                ?state.Lifecycle.MergeCarriers(source.MaterialId,target.MaterialId,outputMaterialId,time,
                    ids.Event0,ids.Event1,ids.Event2)!=null
                :state.Lifecycle.MergeBatches(source.MaterialId,target.MaterialId,outputMaterialId,merge,
                    MergePolicy.SameGenotype,time,ids.Event0,ids.Event1,ids.Event2,
                    mixed?ids.MixedFamilyId:null)!=null,
            source.Template,new[]{outputMaterialId},-1);
    }

    /// <summary>规划共享保护状态切换；只更新种质库权威扩展记录，不改变材料数量或位置。</summary>
    internal HostGeneBankPlanOutcome PlanSetProtection(HostGeneBankRequest request,HostGeneBankIds ids)
    {
        if(request==null||request.Action!=HostGeneBankAction.SetProtection||
            string.IsNullOrWhiteSpace(request.RequestId)||!HostGeneBank.ValidIdentifier(request.RecordId)||
            request.SourceSlot!=-1||request.TargetSlot!=-1||request.TargetRecordId!=null||
            !request.ProtectionValue.HasValue||request.Quantity!=1||ids==null||
            string.IsNullOrWhiteSpace(ids.TransactionId)||string.IsNullOrWhiteSpace(ids.OperationId)||
            string.IsNullOrWhiteSpace(ids.Event0))
            return HostGeneBankPlanOutcome.Reject("host.bank.invalid_request",HostOperationStatus.InvalidRequest);
        if(!LoadCurrent(out var raw,out var current,out var bank,out int bankRevision,out var failure))
            return failure??HostGeneBankPlanOutcome.Reject("host.bank.unavailable",HostOperationStatus.Unavailable);
        if(failure!=null)return failure;
        if(!CheckRevisions(request,raw,bankRevision,out failure))
            return failure??HostGeneBankPlanOutcome.Reject("host.bank.stale");
        if(failure!=null)return failure;
        var record=bank.Find(request.RecordId);
        if(record==null)return HostGeneBankPlanOutcome.Reject("host.bank.record_missing");
        if(request.ExpectedQuantity!=record.Quantity)
            return HostGeneBankPlanOutcome.Reject("host.bank.record_changed");
        bool nextProtected=request.ProtectionValue.Value;
        if(record.Protected==nextProtected)return HostGeneBankPlanOutcome.NoChange(record.RecordId);
        var nextBank=bank.With(bank.Records.Select(item=>item.RecordId==record.RecordId?
            item with {Protected=nextProtected}:item));
        if(!HostGeneBankStateCodec.TryValidate(nextBank,out _))
            return HostGeneBankPlanOutcome.Reject("host.bank.payload_invalid");
        string payload=JsonSerializer.Serialize(new
        {
            kind="protection",
            rulesRevision=rulesFingerprint,
            recordId=record.RecordId,
            previous=record.Protected,
            next=nextProtected,
            bankRevision
        });
        string fingerprint=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ids.TransactionId+"|"+payload)));
        var transactions=new CoreTransactions(store,restore);
        var events=new[]{new GeneticEventDraft("core.gene_bank.protection",record.RecordId,payload)};
        var result=transactions.Prepare(ids.TransactionId,fingerprint,raw.Revision,state=>
            HostGeneBankStateCodec.TryWriteExtension(state,nextBank,bankRevision),out var prepared,events);
        if(result.Status!=TransactionStatus.Prepared||prepared==null)
            return HostGeneBankPlanOutcome.Reject("host.bank.transaction_rejected");
        if(!CoreSaveCodec.TryDecode(prepared.CandidateJson,out var candidateSnapshot)||candidateSnapshot==null)
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        var candidateState=restore(candidateSnapshot);
        if(candidateState==null||
            !HostGeneBankStateCodec.TryReadExtension(candidateState,out var writtenBank,out int writtenRevision,
                out _)||writtenBank==null||writtenRevision!=bankRevision+1||
            HostGeneBankStateCodec.Encode(writtenBank)!=HostGeneBankStateCodec.Encode(nextBank)||
            !HostGeneBankInvariant.Validate(writtenBank,candidateState,bindings,out _,inheritance))
            return HostGeneBankPlanOutcome.Reject("host.bank.plan_invalid");
        return new HostGeneBankPlanOutcome
        {
            Status=HostGeneBankPlanStatus.Prepared,
            OperationStatus=HostOperationStatus.Completed,
            Core=prepared,
            AfterBank=nextBank,
            AfterBankRevision=bankRevision+1,
            AfterCoreRevision=raw.Revision+1,
            AffectedRecordIds=new[]{record.RecordId},
            CoreOnly=true,
            CommitCoreOnly=true
        };
    }
}
