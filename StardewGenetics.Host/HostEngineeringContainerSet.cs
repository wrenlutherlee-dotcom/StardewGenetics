using System.Globalization;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Objects;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Host;

/// <summary>
/// 工程显式容器集合：只观察当前主机玩家背包、权威种质库与玩家明确选择/合法访问的普通箱子；
/// 拒绝冰箱、全局共享、出货/祝尼魔等特殊容器及第三方自动化来源，不自动扫描全农场箱子。
/// </summary>
internal sealed class HostEngineeringContainerSet
{
    private sealed record Binding(HostEngineeringContainerMeta Meta,Chest? Chest,GameLocation? Location,
        Vector2 Tile,IList<Item>? Items,Func<bool>? Available);

    private readonly GeneticsCore core;
    private readonly Farmer player;
    private readonly string saveId;
    private readonly Dictionary<string,Binding> bindings;
    private readonly HashSet<string> blankResourceIds;

    private HostEngineeringContainerSet(GeneticsCore core,Farmer player,string saveId,
        Dictionary<string,Binding> bindings)
    {
        this.core=core;this.player=player;this.saveId=saveId;this.bindings=bindings;
        blankResourceIds=new HashSet<string>(core.InheritanceDefinitions.ExportCarriers()
            .Select(c=>c.BlankResourceId),StringComparer.Ordinal);
    }

    internal HostEngineeringContainerMeta? FindMeta(string publicId)=>
        bindings.TryGetValue(publicId,out var binding)?binding.Meta:null;

    private static IReadOnlyList<GameLocation> PersistentLocations()
    {
        var seen=new HashSet<GameLocation>(ReferenceEqualityComparer.Instance);
        Utility.ForEachLocation(location=>{seen.Add(location);return true;},
            includeInteriors:true,includeGenerated:false);
        return seen.ToArray();
    }

    private static bool IsOrdinaryChest(Chest? chest)=>
        chest!=null&&chest.playerChest.Value&&!chest.fridge.Value&&chest.GlobalInventoryId==null&&
        chest.SpecialChestType is Chest.SpecialChestTypes.None or Chest.SpecialChestTypes.BigChest;

    /// <summary>B6.3-E 载体批次转移专用：仅允许与 B6.2 工程容器白名单一致的合法普通箱访问（打开对应箱子或相邻合法访问）</summary>
    internal static bool IsAccessibleOrdinaryChest(Farmer player,InventoryAddress address)
    {
        if(!Context.IsMainPlayer||player==null||!ReferenceEquals(player,Game1.player))return false;
        if(!HostInventoryAddressEvidence.TryChestSlot(address,out string locationName,out int x,out int y,out _))
            return false;
        var locations=PersistentLocations().Where(map=>map.NameOrUniqueName==locationName).ToArray();
        if(locations.Length!=1)return false;
        var location=locations[0];
        var tile=new Vector2(x,y);
        if(!location.Objects.TryGetValue(tile,out var obj)||obj is not Chest chest||!IsOrdinaryChest(chest))
            return false;
        bool menuAccess=Game1.activeClickableMenu is ItemGrabMenu menu&&
            ReferenceEquals(menu.context,chest)&&ReferenceEquals(menu.sourceItem,chest)&&
            ReferenceEquals(player.currentLocation,location);
        bool near=ReferenceEquals(player.currentLocation,location)&&
            Vector2.Distance(player.Tile,tile)<=2.5f;
        return menuAccess||near;
    }

    /// <summary>按请求引用的容器构建受限集合；任何不支持/越权/失效容器返回明确错误</summary>
    internal static bool TryCreate(GeneticsCore core,Farmer player,string saveId,
        HostEngineeringRequest? request,out HostEngineeringContainerSet? set,out string? error)
    {
        set=null;error=null;
        if(core==null||player==null||string.IsNullOrWhiteSpace(saveId)||request==null)
        {
            error=HostEngineeringErrors.InvalidRequest;
            return false;
        }
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))
        {
            error="host.main_player_required";
            return false;
        }
        string playerContainer="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        var requested=new HashSet<string>(StringComparer.Ordinal){HostEngineeringAddress.PlayerPublic};
        var refs=new List<HostEngineeringSlotRef?>{request.Source,request.BlankCarrier,request.Output};
        if(request.Replacements!=null)
            foreach(var replacement in request.Replacements)refs.Add(replacement?.Carrier);
        refs.Add(request.Donor);
        refs.Add(request.Partner);
        foreach(var reference in refs)
        {
            if(reference==null)continue;
            if(!HostEngineeringAddress.TryNormalizeRequestContainer(reference.Container,playerContainer,
                out string normalized))
            {
                error=HostEngineeringErrors.ContainerUnsupported;
                return false;
            }
            requested.Add(normalized);
        }
        var bindings=new Dictionary<string,Binding>(StringComparer.Ordinal);
        foreach(string publicId in requested.OrderBy(x=>x,StringComparer.Ordinal))
        {
            if(publicId==HostEngineeringAddress.PlayerPublic)
            {
                var meta=new HostEngineeringContainerMeta(HostEngineeringAddress.PlayerPublic,
                    playerContainer,HostEngineeringContainerKind.Player,player.Items.Count);
                bindings.Add(publicId,new(meta,null,null,default,player.Items,
                    ()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)));
                continue;
            }
            if(publicId==HostEngineeringAddress.GeneBankPublic)
            {
                var meta=new HostEngineeringContainerMeta(HostEngineeringAddress.GeneBankPublic,
                    HostEngineeringAddress.GeneBankInternal,HostEngineeringContainerKind.GeneBank,
                    HostGeneBank.MaximumRecords);
                bindings.Add(publicId,new(meta,null,null,default,null,null));
                continue;
            }
            if(!HostEngineeringAddress.TryParseChestContainer(publicId,out string locationName,
                out int x,out int y))
            {
                error=HostEngineeringErrors.ContainerUnsupported;
                return false;
            }
            var locations=PersistentLocations().Where(map=>map.NameOrUniqueName==locationName).ToArray();
            if(locations.Length!=1)
            {
                error=HostEngineeringErrors.ContainerUnavailable;
                return false;
            }
            var location=locations[0];
            var tile=new Vector2(x,y);
            if(!location.Objects.TryGetValue(tile,out var obj)||obj is not Chest chest)
            {
                error=HostEngineeringErrors.ContainerUnavailable;
                return false;
            }
            if(!IsOrdinaryChest(chest))
            {
                error=HostEngineeringErrors.ContainerForbidden;
                return false;
            }
            bool menuAccess=Game1.activeClickableMenu is ItemGrabMenu menu&&
                ReferenceEquals(menu.context,chest)&&ReferenceEquals(menu.sourceItem,chest)&&
                ReferenceEquals(player.currentLocation,location);
            bool near=ReferenceEquals(player.currentLocation,location)&&
                Vector2.Distance(player.Tile,tile)<=2.5f;
            if(!menuAccess&&!near)
            {
                error=HostEngineeringErrors.ContainerForbidden;
                return false;
            }
            var items=chest.Items;
            int capacity=Math.Max(1,chest.GetActualCapacity());
            if(items.Count>capacity)
            {
                error=HostEngineeringErrors.ContainerUnavailable;
                return false;
            }
            Func<bool> available=()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
                ReferenceEquals(player.currentLocation,location)&&
                location.Objects.TryGetValue(tile,out var current)&&ReferenceEquals(current,chest)&&
                ReferenceEquals(chest.Items,items)&&chest.Items.Count<=capacity;
            var chestMeta=new HostEngineeringContainerMeta(publicId,publicId,
                HostEngineeringContainerKind.Chest,capacity,locationName,x,y);
            bindings.Add(publicId,new(chestMeta,chest,location,tile,items,available));
        }
        set=new HostEngineeringContainerSet(core,player,saveId,bindings);
        return true;
    }

    private int MaximumStack(HostGeneBankTemplate template,int fallback)
    {
        if(fallback>0)return fallback;
        try
        {
            var item=ItemRegistry.Create(template.QualifiedItemId,1,template.Quality);
            if(item!=null&&item.maximumStackSize()>0)return item.maximumStackSize();
        }
        catch(Exception)
        {
        }
        return 999;
    }

    private HostEngineeringSlotData BuildItemSlot(InventoryAddress address,Item item,
        Func<string,TrackedMaterial?> find,Func<string,TrackedCarrier?> findCarrier)
    {
        string? materialRaw=item.modData.TryGetValue(SmapiMaterialBinding.Key,out var materialValue)
            ?materialValue:null;
        string? carrierRaw=item.modData.TryGetValue(SmapiInheritanceCarrierBinding.Key,out var carrierValue)
            ?carrierValue:null;
        int quality=item is StardewValley.Object obj?obj.Quality:0;
        HostGeneBankColor? color=item is ColoredObject colored
            ?new HostGeneBankColor(colored.color.Value.R,colored.color.Value.G,colored.color.Value.B,
                colored.color.Value.A):null;
        var modData=item.modData.Pairs.Select(p=>new KeyValuePair<string,string>(p.Key,p.Value)).ToArray();
        string fingerprint=SmapiItemFingerprint.Compute(item);
        bool supported=SmapiGeneticItemFactory.SupportsBatchItem(item);
        if(materialRaw!=null&&carrierRaw!=null)
            return new HostEngineeringSlotData(address,true,false,item.QualifiedItemId,item.Stack,
                item.maximumStackSize(),quality,color,modData,fingerprint,materialRaw,carrierRaw,
                Invalid:true);
        if(materialRaw!=null)
        {
            var lookup=HostMaterialEntityLookupLogic.ResolveItem(materialRaw,item.QualifiedItemId,item.Stack,
                saveId,core.Bindings,find);
            if(!supported||lookup.Status!=HostMaterialLookupStatus.Available||lookup.Material==null||
                string.IsNullOrWhiteSpace(lookup.Material.Record.MaterialId))
                return new HostEngineeringSlotData(address,true,false,item.QualifiedItemId,item.Stack,
                    item.maximumStackSize(),quality,color,modData,fingerprint,materialRaw,null,
                    Invalid:true);
            return new HostEngineeringSlotData(address,true,false,item.QualifiedItemId,item.Stack,
                item.maximumStackSize(),quality,color,modData,fingerprint,materialRaw,null,
                lookup.Material.Record.MaterialId,HostEngineeringTrackedKind.Material,
                lookup.SpeciesId,lookup.Material.Record.Material.Kind);
        }
        if(carrierRaw!=null)
        {
            var resolved=SmapiInheritanceCarrierBinding.Resolve(item,saveId,findCarrier,item.QualifiedItemId);
            if(!supported||resolved.Status!=InheritanceCarrierBindingStatus.Resolved||
                resolved.Carrier?.Carrier?.Payload==null)
                return new HostEngineeringSlotData(address,true,false,item.QualifiedItemId,item.Stack,
                    item.maximumStackSize(),quality,color,modData,fingerprint,null,carrierRaw,
                    Invalid:true);
            var payload=resolved.Carrier.Carrier.Payload;
            return new HostEngineeringSlotData(address,true,false,item.QualifiedItemId,item.Stack,
                item.maximumStackSize(),quality,color,modData,fingerprint,null,carrierRaw,
                resolved.Carrier.Carrier.MaterialId,HostEngineeringTrackedKind.Carrier,
                payload.SourceSpeciesId,null,payload.DefinitionId);
        }
        return new HostEngineeringSlotData(address,true,false,item.QualifiedItemId,item.Stack,
            item.maximumStackSize(),quality,color,modData,fingerprint,
            IsBlankCarrier:blankResourceIds.Contains(item.QualifiedItemId));
    }

    private HostEngineeringSlotData? BuildBankSlot(HostGeneBankRecordState record,
        HostGeneBankState bank,Func<string,TrackedMaterial?> find,Func<string,TrackedCarrier?> findCarrier)
    {
        var address=HostEngineeringAddress.GeneBank(record.RecordId);
        if(record.Carrier)
        {
            var carrier=findCarrier(record.MaterialId);
            if(carrier?.Carrier?.Payload==null||carrier.Quantity!=record.Quantity)
                return new HostEngineeringSlotData(address,true,false,record.Template.QualifiedItemId,
                    record.Quantity,MaximumStack(record.Template,999),record.Template.Quality,
                    record.Template.Color,record.Template.ModData,record.Template.Fingerprint(),
                    null,InheritanceCarrierBindingCodec.Encode(new(1,saveId,record.MaterialId)),
                    record.MaterialId,HostEngineeringTrackedKind.Carrier,
                    carrier?.Carrier?.Payload?.SourceSpeciesId,null,
                    carrier?.Carrier?.Payload?.DefinitionId,Invalid:true);
            return new HostEngineeringSlotData(address,true,false,record.Template.QualifiedItemId,
                record.Quantity,MaximumStack(record.Template,999),record.Template.Quality,
                record.Template.Color,record.Template.ModData,record.Template.Fingerprint(),
                null,InheritanceCarrierBindingCodec.Encode(new(1,saveId,record.MaterialId)),
                record.MaterialId,HostEngineeringTrackedKind.Carrier,
                carrier.Carrier.Payload.SourceSpeciesId,null,carrier.Carrier.Payload.DefinitionId);
        }
        var material=find(record.MaterialId);
        if(material==null||material.Record.MaterialId!=record.MaterialId||material.Quantity!=record.Quantity)
            return new HostEngineeringSlotData(address,true,false,record.Template.QualifiedItemId,
                record.Quantity,MaximumStack(record.Template,999),record.Template.Quality,
                record.Template.Color,record.Template.ModData,record.Template.Fingerprint(),
                MaterialBindingCodec.Encode(new(1,saveId,record.MaterialId)),null,
                record.MaterialId,HostEngineeringTrackedKind.Material,
                material?.Record.Material.Identity.SpeciesId,material?.Record.Material.Kind,
                Invalid:true);
        return new HostEngineeringSlotData(address,true,false,record.Template.QualifiedItemId,
            record.Quantity,MaximumStack(record.Template,999),record.Template.Quality,
            record.Template.Color,record.Template.ModData,record.Template.Fingerprint(),
            MaterialBindingCodec.Encode(new(1,saveId,record.MaterialId)),null,
            record.MaterialId,HostEngineeringTrackedKind.Material,
            material.Record.Material.Identity.SpeciesId,material.Record.Material.Kind);
    }

    /// <summary>读取当前受限容器的只读完整槽位视图（含空槽与普通物品），不修改实体或核心状态</summary>
    internal HostEngineeringInventoryView ReadView(HostGeneBankState bank,long revision,
        Func<string,TrackedMaterial?> find,Func<string,TrackedCarrier?>? findCarrier)
    {
        findCarrier??=(_=>null);
        var metas=new List<HostEngineeringContainerMeta>();
        var slots=new List<HostEngineeringSlotData>();
        foreach(var binding in bindings.Values.OrderBy(b=>b.Meta.PublicId,StringComparer.Ordinal))
        {
            metas.Add(binding.Meta);
            if(binding.Meta.Kind==HostEngineeringContainerKind.GeneBank)
            {
                foreach(var record in bank.Records)
                {
                    var slot=BuildBankSlot(record,bank,find,findCarrier);
                    if(slot!=null)slots.Add(slot);
                }
                continue;
            }
            var items=binding.Items!;
            for(int index=0;index<binding.Meta.Capacity;index++)
            {
                var address=HostEngineeringAddress.Physical(binding.Meta.InternalContainerId,index);
                var item=index<items.Count?items[index]:null;
                slots.Add(item==null
                    ?new HostEngineeringSlotData(address,true,true)
                    :BuildItemSlot(address,item,find,findCarrier));
            }
        }
        var ordered=slots.OrderBy(s=>s.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(s=>s.Address.SlotId,StringComparer.Ordinal).ToArray();
        return new HostEngineeringInventoryView(revision,metas.AsReadOnly(),ordered);
    }

    internal HostEngineeringInventoryView ReadCurrentView(HostGeneBankState bank,long revision,
        Func<string,TrackedMaterial?> find,Func<string,TrackedCarrier?>? findCarrier)=>
        ReadView(bank,revision,find,findCarrier);

    internal SmapiPhysicalItemSlot? GetPhysicalSlot(HostEngineeringPhysicalWrite write)
    {
        if(!bindings.TryGetValue(write.PublicContainer,out var binding)||binding.Meta.Kind==HostEngineeringContainerKind.GeneBank)
            return null;
        if(write.SlotIndex<0||write.SlotIndex>=binding.Meta.Capacity)return null;
        if(binding.Meta.Kind==HostEngineeringContainerKind.Player)
            return SmapiPhysicalItemSlot.Player(player,write.SlotIndex,
                ()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player));
        if(binding.Items==null||binding.Available==null)return null;
        return SmapiPhysicalItemSlot.List(write.Address,binding.Items,write.SlotIndex,true,binding.Available);
    }

    internal bool ContainerStillAccessible(string publicContainer)=>
        bindings.TryGetValue(publicContainer,out var binding)&&
            (binding.Available==null||binding.Available());

    internal IReadOnlyList<string> PublicContainers=>bindings.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
}
