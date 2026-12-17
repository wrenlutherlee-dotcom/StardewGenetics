using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>
/// A3.5 多人容器/商店/出货/消耗：覆盖普通/大箱子转移、堆叠/拆分/整批、竞争、锁定与漂移、
/// 商店回购/次日库存、主/迷你出货与结算、食用/赠礼/丢弃/销毁、幂等/隔离/保存冻结与门禁。
/// 以上均为纯逻辑/内存替身验证，不证明真实 SMAPI 双机、原版互斥锁/副作用或存档持久化。
/// </summary>
public sealed class HostRemoteStorageTransactionTests
{
    private const string Adapter="stardew.inventory";
    private const string SaveId="save";
    private const string BindingKey="StardewGenetics.Host/material";
    private const long Guest=2,Now=100;
    private static readonly GeneticHandshake Handshake=new(1,"stardew:42","runtime");

    private static string Binding(string material)=>MaterialBindingCodec.Encode(new(1,SaveId,material));

    private sealed class FakeItem
    {
        internal string? Binding;
        internal int Quantity=1;
        internal int Quality;
        internal string QualifiedItemId="(O)400";
        internal string ItemId="400";
        internal int Category;
        internal uint? PackedColor;

        internal string Fingerprint=>Compute(false);
        internal string StableFingerprint=>Compute(true);

        internal FakeItem Clone()=>new()
        {
            Binding=Binding,Quantity=Quantity,Quality=Quality,QualifiedItemId=QualifiedItemId,
            ItemId=ItemId,Category=Category,PackedColor=PackedColor
        };

        internal string Compute(bool stable)
        {
            var data=stable||Binding==null
                ?Array.Empty<string[]>()
                :new[]{new[]{BindingKey,Binding}};
            var bytes=JsonSerializer.SerializeToUtf8Bytes(new
            {
                QualifiedItemId,Quality,Color=PackedColor,Data=data
            });
            return Convert.ToHexString(SHA256.HashData(bytes));
        }
    }

    private sealed class FakeGround
    {
        internal string Location="farm";
        internal FakeItem Item=new();
    }

    private sealed class FakeContainer
    {
        internal string Kind;internal string Location;internal int TileX,TileY;
        internal long SharedOwner=1;
        internal bool SeparateWalletAware;
        internal bool LocationLoaded=true,Accessible=true,MutexHeld=true,Open=true;
        internal int Capacity;
        internal List<FakeItem?> Shared;
        internal readonly Dictionary<long,List<FakeItem?>> Separate=new();
        internal int LastShippedIndex=-1;

        internal FakeContainer(string kind,string location,int tileX,int tileY,int capacity,
            bool mutex=true,bool open=false,bool separateWalletAware=false,long sharedOwner=1)
        {
            Kind=kind;Location=location;TileX=tileX;TileY=tileY;Capacity=capacity;
            MutexHeld=mutex;Open=open;SeparateWalletAware=separateWalletAware;SharedOwner=sharedOwner;
            Shared=Enumerable.Repeat<FakeItem?>(null,capacity).ToList();
        }

        internal List<FakeItem?> ListFor(long actor,bool separate)
        {
            if(!(separate&&SeparateWalletAware))return Shared;
            if(!Separate.TryGetValue(actor,out var list))
                Separate[actor]=list=Enumerable.Repeat<FakeItem?>(null,Capacity).ToList();
            return list;
        }
    }

    private sealed record ContainerRef(FakeContainer Container,List<FakeItem?> List);

    private sealed class FakeWorld : IHostRemoteStorageWorld
    {
        internal readonly Fixture fixture;
        internal readonly List<FakeContainer> Containers=new();
        internal readonly List<FakeGround> Grounds=new();
        internal bool GiftCanReceive=true,GiftEligible=true;
        internal bool ThrowAfterContainerMutation,FailRollback;
        internal int GiftTileX=3,GiftTileY=3;
        internal int SharedWallet=1000;
        internal readonly Dictionary<long,int> Wallets=new();

        internal FakeWorld(Fixture fixture)=>this.fixture=fixture;

        internal FakeContainer Add(FakeContainer container)
        {
            Containers.Add(container);
            return container;
        }

        private FakeContainer? Find(string? kind,string? location,int tileX,int tileY)
            =>Containers.FirstOrDefault(c=>c.Kind==kind&&c.Location==location&&
                c.TileX==tileX&&c.TileY==tileY);

        public RemoteFieldPlayerSnapshot? ObservePlayer(long actor)
        {
            if(actor!=Guest||!fixture.GuestSessionValid)return null;
            var slots=new List<RemoteFieldSlotObservation>();
            for(int i=0;i<Fixture.Capacity;i++)
                slots.Add(Observe(i,fixture.HostObserved[i]));
            return new(Guest,true,fixture.GuestLocation,fixture.GuestTileX,fixture.GuestTileY,
                "",false,false,Array.AsReadOnly(slots.ToArray()),null,fixture.SeparateWallet);
        }

        public RemoteStorageContainerSnapshot? ObserveContainer(string kind,long actor,string location,
            int tileX,int tileY)
        {
            var container=Find(kind,location,tileX,tileY);
            if(container==null)return null;
            var list=container.ListFor(actor,fixture.SeparateWallet);
            long owner=fixture.SeparateWallet&&container.SeparateWalletAware?actor:container.SharedOwner;
            var slots=new List<RemoteFieldSlotObservation>(list.Count);
            for(int i=0;i<list.Count;i++)slots.Add(Observe(i,list[i]));
            return new(true,kind,location,tileX,tileY,owner,container.LocationLoaded,
                container.Accessible,container.MutexHeld,fixture.SeparateWallet,container.Open,
                container.Capacity,container.LastShippedIndex,Array.AsReadOnly(slots.ToArray()),
                new ContainerRef(container,list));
        }

        public RemoteStorageGiftTargetSnapshot? ObserveGiftTarget(long actor,string location,
            int tileX,int tileY)
            =>new(actor==Guest,location,tileX,tileY,GiftCanReceive,GiftEligible);

        public bool GroundSlotAvailable(InventoryAddress address)
        {
            if(!HostGroundSlotAddress.TryParse(address,out var location,out var materialId))return false;
            foreach(var ground in Grounds)
            {
                if(ground.Location!=location||ground.Item.Binding==null)continue;
                if(MaterialBindingCodec.TryDecode(ground.Item.Binding,out var binding)&&
                    binding!=null&&binding.MaterialId==materialId)return false;
            }
            return true;
        }

        public bool TryQuoteSell(long actor,string mode,RemoteFieldSlotObservation item,int quantity,
            out int amount)
        {
            amount=0;
            if(quantity<=0)return false;
            int unit=item.QualifiedItemId=="(O)400"?25:10;
            amount=checked(unit*quantity);
            return true;
        }

        public bool TryQuoteBuy(long actor,string mode,RemoteFieldSlotObservation item,int quantity,
            out int amount)
        {
            amount=0;
            if(quantity<=0)return false;
            amount=checked(50*quantity);
            return true;
        }

        public bool CanPay(long actor,int amount)=>Wallet(actor,fixture.SeparateWallet)>=amount;

        internal int Wallet(long actor,bool separate)
            =>separate?(Wallets.TryGetValue(actor,out var value)?value:0):SharedWallet;

        internal void SetWallet(long actor,bool separate,int value)
        {
            if(separate)Wallets[actor]=value;
            else SharedWallet=value;
        }

        internal void AddWallet(long actor,bool separate,int delta)
            =>SetWallet(actor,separate,checked(Wallet(actor,separate)+delta));

        public IRemoteFieldDriver? CreateDriver(RemoteStorageMutationPlan plan)
            =>new FakeDriver(this,plan);

        internal static RemoteFieldSlotObservation Observe(int index,FakeItem? item)
            =>item==null
                ?new(index,null,0,null,null,null,null,0,null)
                :new(index,item.Binding,item.Quantity,item.Fingerprint,item.StableFingerprint,
                    item.QualifiedItemId,item.ItemId,item.Category,item.PackedColor,item.Quality);
    }

    private sealed class FakeSlotState
    {
        internal FakeItem? Reference;
        internal string? Binding;
        internal int Quantity,Quality,Category;
        internal string QualifiedItemId="";
        internal string ItemId="";
        internal uint? PackedColor;

        internal static FakeSlotState Capture(FakeItem? item)
            =>item==null?new FakeSlotState():new FakeSlotState
            {
                Reference=item,Binding=item.Binding,Quantity=item.Quantity,Quality=item.Quality,
                QualifiedItemId=item.QualifiedItemId,ItemId=item.ItemId,Category=item.Category,
                PackedColor=item.PackedColor
            };

        internal void RestoreFields(FakeItem item)
        {
            item.Binding=Binding;item.Quantity=Quantity;item.Quality=Quality;
            item.QualifiedItemId=QualifiedItemId;item.ItemId=ItemId;
            item.Category=Category;item.PackedColor=PackedColor;
        }

        internal bool Matches(FakeItem? item)
        {
            if(Reference==null)return item==null;
            return ReferenceEquals(item,Reference)&&item.Binding==Binding&&
                item.Quantity==Quantity&&item.Quality==Quality&&
                item.QualifiedItemId==QualifiedItemId&&item.ItemId==ItemId&&
                item.Category==Category&&item.PackedColor==PackedColor;
        }
    }

    private sealed class FakeDriver : IRemoteFieldDriver
    {
        private readonly FakeWorld world;
        private readonly RemoteStorageMutationPlan plan;
        private bool applied,walletApplied,lastShippedApplied,slotApplied;
        private int previousLastShipped,effectBaseline,previousWallet,expectedWallet;
        private FakeSlotState? previousState;
        private FakeItem? createdItem;
        private FakeContainer? container;
        private List<FakeItem?>? list;
        private int slotIndex=-1;
        private RemoteStorageHostMutationKind slotMutationKind;
        private FakeGround? addedGround;

        internal FakeDriver(FakeWorld world,RemoteStorageMutationPlan plan)
        {this.world=world;this.plan=plan;}

        public RemoteFieldMutationStatus ApplyHostField()
        {
            var mutation=plan.HostMutation;
            if(mutation!=null&&mutation.Kind==RemoteStorageHostMutationKind.ConsumeEffect)
            {
                effectBaseline=world.fixture.GuestStore.EffectCount(plan.Operation);
                applied=true;
                return RemoteFieldMutationStatus.Applied;
            }
            switch(mutation?.Kind)
            {
                case null:
                case RemoteStorageHostMutationKind.None:
                    applied=true;
                    return RemoteFieldMutationStatus.Applied;
                case RemoteStorageHostMutationKind.ApplyWallet:
                    previousWallet=world.Wallet(plan.Actor,plan.SeparateWallet);
                    world.AddWallet(plan.Actor,plan.SeparateWallet,mutation.MoneyDelta);
                    walletApplied=true;
                    expectedWallet=previousWallet+mutation.MoneyDelta;
                    applied=true;
                    return RemoteFieldMutationStatus.Applied;
                case RemoteStorageHostMutationKind.AddGround:
                {
                    var item=new FakeItem
                    {
                        Binding=mutation.Binding,Quantity=mutation.Quantity,Quality=mutation.Quality,
                        QualifiedItemId=mutation.QualifiedItemId??"(O)400",
                        ItemId=mutation.ItemId??"400",PackedColor=mutation.PackedColor
                    };
                    addedGround=new FakeGround {Location=plan.Location,Item=item};
                    world.Grounds.Add(addedGround);
                    applied=true;
                    return RemoteFieldMutationStatus.Applied;
                }
                case RemoteStorageHostMutationKind.SetContainerSlot:
                case RemoteStorageHostMutationKind.ClearContainerSlot:
                {
                    if(plan.Container?.WorldToken is not ContainerRef cr)return RemoteFieldMutationStatus.Rejected;
                    container=cr.Container;list=cr.List;slotIndex=plan.ContainerSlot;
                    if(slotIndex<0||slotIndex>=list.Count)return RemoteFieldMutationStatus.Rejected;
                    previousState=FakeSlotState.Capture(list[slotIndex]);
                    slotMutationKind=mutation.Kind;
                    if(container.Kind==HostRemoteStorageOperations.MainShipping)
                    {
                        previousLastShipped=container.LastShippedIndex;
                        lastShippedApplied=true;
                        container.LastShippedIndex=mutation.Kind==RemoteStorageHostMutationKind.SetContainerSlot?
                            slotIndex:-1;
                    }
                    if(mutation.Kind==RemoteStorageHostMutationKind.ClearContainerSlot)
                        list[slotIndex]=null;
                    else if(previousState.Reference==null)
                    {
                        createdItem=new FakeItem
                        {
                            Binding=mutation.Binding,Quantity=mutation.Quantity,Quality=mutation.Quality,
                            QualifiedItemId=mutation.QualifiedItemId??"(O)400",
                            ItemId=mutation.ItemId??"400",PackedColor=mutation.PackedColor
                        };
                        list[slotIndex]=createdItem;
                    }
                    else
                    {
                        previousState.Reference.Binding=mutation.Binding;
                        previousState.Reference.Quantity=mutation.Quantity;
                        list[slotIndex]=previousState.Reference;
                    }
                    slotApplied=true;
                    if(world.ThrowAfterContainerMutation)
                        throw new InvalidOperationException("Injected host mutation failure.");
                    if(mutation.MoneyDelta!=0)
                    {
                        previousWallet=world.Wallet(plan.Actor,plan.SeparateWallet);
                        world.AddWallet(plan.Actor,plan.SeparateWallet,mutation.MoneyDelta);
                        walletApplied=true;
                        expectedWallet=previousWallet+mutation.MoneyDelta;
                    }
                    applied=true;
                    return RemoteFieldMutationStatus.Applied;
                }
                default:return RemoteFieldMutationStatus.Rejected;
            }
        }

        public bool VerifyHostAfter()
        {
            if(!applied)return false;
            var mutation=plan.HostMutation;
            bool walletOk=!walletApplied||world.Wallet(plan.Actor,plan.SeparateWallet)==expectedWallet;
            if(!walletOk)return false;
            switch(mutation?.Kind)
            {
                case null:
                case RemoteStorageHostMutationKind.None:
                case RemoteStorageHostMutationKind.ApplyWallet:
                    return true;
                case RemoteStorageHostMutationKind.ConsumeEffect:
                    return world.fixture.GuestStore.EffectCount(plan.Operation)==effectBaseline+1;
                case RemoteStorageHostMutationKind.AddGround:
                    return addedGround!=null&&world.Grounds.Contains(addedGround);
                case RemoteStorageHostMutationKind.SetContainerSlot:
                    if(container==null||list==null||slotIndex<0||slotIndex>=list.Count)return false;
                    if(container.Kind==HostRemoteStorageOperations.MainShipping&&
                        container.LastShippedIndex!=slotIndex)return false;
                    var item=list[slotIndex];
                    return item!=null&&item.Binding==mutation.Binding&&item.Quantity==mutation.Quantity&&
                        item.QualifiedItemId==mutation.QualifiedItemId&&
                        item.Quality==mutation.Quality&&item.PackedColor==mutation.PackedColor;
                case RemoteStorageHostMutationKind.ClearContainerSlot:
                    if(container==null||list==null||slotIndex<0||slotIndex>=list.Count)return false;
                    if(container.Kind==HostRemoteStorageOperations.MainShipping&&
                        container.LastShippedIndex!=-1)return false;
                    return list[slotIndex]==null;
                default:return false;
            }
        }

        public bool TryRollbackHost()
        {
            if(!applied)return slotApplied||walletApplied||lastShippedApplied||addedGround!=null?false:true;
            if(world.FailRollback)return false;
            try
            {
                if(walletApplied)
                {
                    if(world.Wallet(plan.Actor,plan.SeparateWallet)!=expectedWallet)return false;
                    world.AddWallet(plan.Actor,plan.SeparateWallet,previousWallet-expectedWallet);
                    if(world.Wallet(plan.Actor,plan.SeparateWallet)!=previousWallet)return false;
                    walletApplied=false;
                }
                if(slotApplied&&list!=null&&slotIndex>=0&&slotIndex<list.Count)
                {
                    if(previousState==null)return false;
                    if(previousState.Reference==null)
                    {
                        if(slotMutationKind==RemoteStorageHostMutationKind.ClearContainerSlot)
                        {
                            if(list[slotIndex]!=null)return false;
                        }
                        else
                        {
                            var current=list[slotIndex];
                            if(current==null||createdItem==null||!ReferenceEquals(current,createdItem))
                                return false;
                            list[slotIndex]=null;
                        }
                        if(list[slotIndex]!=null)return false;
                    }
                    else if(slotMutationKind==RemoteStorageHostMutationKind.ClearContainerSlot)
                    {
                        if(list[slotIndex]!=null)return false;
                        list[slotIndex]=previousState.Reference;
                        if(!previousState.Matches(list[slotIndex]))return false;
                    }
                    else
                    {
                        var current=list[slotIndex];
                        if(!ReferenceEquals(current,previousState.Reference))return false;
                        previousState.RestoreFields(current);
                        if(!previousState.Matches(list[slotIndex]))return false;
                    }
                    slotApplied=false;
                }
                if(lastShippedApplied&&container!=null)
                {
                    container.LastShippedIndex=previousLastShipped;
                    lastShippedApplied=false;
                }
                if(addedGround!=null)
                {
                    if(!world.Grounds.Remove(addedGround))return false;
                    addedGround=null;
                }
                if(plan.HostMutation is {Kind:RemoteStorageHostMutationKind.ConsumeEffect}&&
                    world.fixture.GuestStore.EffectCount(plan.Operation)!=effectBaseline)
                    return false;
                applied=false;walletApplied=false;lastShippedApplied=false;slotApplied=false;
                createdItem=null;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public bool Complete()=>VerifyHostAfter();
    }

    private sealed class FakeGuestStore : IRemoteStorageInventoryStore<FakeItem>
    {
        private readonly Fixture fixture;
        internal readonly FakeItem?[] Slots=new FakeItem?[Fixture.Capacity];
        internal readonly Dictionary<string,int> Effects=new(StringComparer.Ordinal);

        internal FakeGuestStore(Fixture fixture)=>this.fixture=fixture;

        public bool SessionValid()=>fixture.GuestSessionValid;
        public bool InRange(int index)=>SessionValid()&&index>=0&&index<Fixture.Capacity;
        public FakeItem? Read(int index)=>InRange(index)?Slots[index]:null;

        public void Write(int index,FakeItem? item)
        {
            if(!InRange(index))throw new InvalidOperationException("Guest slot unavailable.");
            Slots[index]=item;
        }

        public bool IsSupportedItem(FakeItem item)=>true;

        public bool IsOnlyAt(FakeItem item,int index)
            =>InRange(index)&&ReferenceEquals(Slots[index],item)&&
                !Slots.Where((_,slot)=>slot!=index).Any(other=>ReferenceEquals(other,item));

        public bool IsDetached(FakeItem item)=>!Slots.Any(other=>ReferenceEquals(other,item));

        public int Quantity(FakeItem item)=>item.Quantity;

        public void SetQuantity(FakeItem item,int quantity)=>item.Quantity=quantity;

        public string? Binding(FakeItem item)=>item.Binding;
        public void SetBinding(FakeItem item,string? binding)=>item.Binding=binding;
        public string Fingerprint(FakeItem item)=>item.Fingerprint;
        public string StableFingerprint(FakeItem item)=>item.StableFingerprint;

        public FakeItem? CreateItem(string qualifiedItemId,int quantity,int quality,uint? packedColor)
            =>new()
            {
                QualifiedItemId=qualifiedItemId,
                ItemId=qualifiedItemId.StartsWith("(O)")?qualifiedItemId[3..]:qualifiedItemId,
                Quantity=quantity,Quality=quality,PackedColor=packedColor,
                Category=qualifiedItemId=="(O)472"?-74:0
            };

        public bool ApplyOriginalEffect(string operation)
        {
            Effects[operation]=EffectCount(operation)+1;
            return true;
        }

        internal int EffectCount(string operation)
            =>Effects.TryGetValue(operation,out var count)?count:0;
    }

    private sealed class FaultingStore : ICoreTransactionStore
    {
        private readonly ICoreTransactionStore inner;
        internal bool FailCommit;
        internal FaultingStore(ICoreTransactionStore inner)=>this.inner=inner;
        public CoreSaveSnapshot Read()=>inner.Read();
        public TransactionReceipt? Find(string id)=>inner.Find(id);
        public bool TryCommit(long expectedRevision,CoreSaveSnapshot next,TransactionReceipt receipt)
            =>!FailCommit&&inner.TryCommit(expectedRevision,next,receipt);
    }

    private sealed class Fixture
    {
        internal const int Capacity=8;
        internal readonly GeneticsCore Core;
        internal readonly CoreSaveState Save;
        internal readonly InMemoryCoreTransactionStore Backing;
        internal readonly FaultingStore Store;
        internal readonly FakeWorld World;
        internal readonly FakeGuestStore GuestStore;
        internal readonly FakeItem?[] HostObserved=new FakeItem?[Capacity];
        internal readonly FakeContainer Chest,BigChest,MiniShipping,MainShipping,Buyback,Resale;
        internal readonly HostRemoteTransactionCoordinator Coordinator;
        internal readonly HostRemoteStorageService Service;
        internal int Quarantined;
        internal bool GateOpen=true,GuestSessionValid=true,SeparateWallet=false,CloseGateOnQuarantine;

        internal string GuestLocation="farm";
        internal int GuestTileX=2,GuestTileY=3;

        internal Fixture(Action<GeneticsCore,CoreSaveState>? setup=null)
        {
            Core=new GeneticsCore();
            var schema=new SchemaReference("pack.schema",1);
            Assert.Empty(Core.Definitions.RegisterSchema(new GenomeSchema(schema,
                new[]{new ChromosomeSpec(1,100)},
                new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("a",0),new AlleleSpec("A",1)})})));
            Assert.Empty(Core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
                new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"a","a"}})));
            Assert.True(Core.Bindings.Register(new("stardew","(O)472",MaterialRoles.Item,"pack.plant")));
            Assert.True(Core.Bindings.Register(new("stardew","(O)472",MaterialRoles.Seed,"pack.plant")));
            Assert.True(Core.Bindings.Register(new("stardew","472",MaterialRoles.Plant,"pack.plant")));
            Assert.True(Core.Bindings.Register(new("stardew","(O)400",MaterialRoles.Harvest,"pack.plant")));
            Assert.True(Core.Bindings.Register(new("stardew","(O)400",MaterialRoles.Item,"pack.plant")));
            Core.FreezeRules();
            Save=Core.CreateSave(SaveId);
            setup?.Invoke(Core,Save);
            Backing=new InMemoryCoreTransactionStore(Save.Export(0));
            Store=new FaultingStore(Backing);
            World=new FakeWorld(this);
            Chest=World.Add(new FakeContainer(HostRemoteStorageOperations.Chest,"farm",3,4,12,mutex:true,open:true));
            BigChest=World.Add(new FakeContainer(HostRemoteStorageOperations.BigChest,"farm",4,4,16,mutex:true,open:true));
            MiniShipping=World.Add(new FakeContainer(HostRemoteStorageOperations.MiniShipping,"farm",5,4,8,mutex:true,open:true,separateWalletAware:true));
            MainShipping=World.Add(new FakeContainer(HostRemoteStorageOperations.MainShipping,"farm",-1,-1,8,mutex:false,open:true));
            Buyback=World.Add(new FakeContainer(HostRemoteStorageOperations.ShopBuyback,"seedshop",-1,-1,8,mutex:false,open:true));
            Resale=World.Add(new FakeContainer(HostRemoteStorageOperations.ShopResale,"seedshop",-1,-1,8,mutex:false,open:true));
            GuestStore=new FakeGuestStore(this);
            Coordinator=new HostRemoteTransactionCoordinator(Store,Restore,Adapter,SaveId,
                _=>HostSlots(),Find,()=>{Quarantined++;if(CloseGateOnQuarantine)GateOpen=false;},
                canOperate:()=>GateOpen);
            Service=new HostRemoteStorageService(Core,Store,Restore,id=>Find(id),Adapter,SaveId,
                ()=>new GeneticTime("game",1000+Store.Read().Revision),Coordinator,World);
        }

        internal static void Track(GeneticsCore core,CoreSaveState save,string id,int quantity=1)
        {
            var record=core.InitialMaterials.Create("pack.plant");
            save.Lifecycle.Track(record,id,quantity,new GeneticTime("game",1),"create-"+id);
        }

        internal CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>Core.TryRestoreSave(SaveId,snapshot,out var state)?state:null;

        internal TrackedMaterial? Find(string id)=>Restore(Store.Read())?.Lifecycle.Find(id);

        internal IReadOnlyList<RemoteSlotExpectation> HostSlots()
            =>Enumerable.Range(0,Capacity).Select(i=>Expectation(HostObserved[i],i)).ToArray();

        internal static RemoteSlotExpectation Expectation(FakeItem? item,int index)
            =>item==null?new(index,null,0,null,null)
                :new(index,item.Binding,item.Quantity,item.Fingerprint,item.StableFingerprint);

        internal static FakeItem BoundItem(string materialId,int quantity,int quality=0,uint? packedColor=null)
            =>new()
            {
                Binding=Binding(materialId),Quantity=quantity,Quality=quality,
                QualifiedItemId="(O)400",ItemId="400",PackedColor=packedColor
            };

        internal void SetHostSlot(int index,FakeItem? item)=>HostObserved[index]=item?.Clone();
        internal void SetGuestSlot(int index,FakeItem? item)=>GuestStore.Slots[index]=item;
        internal void SetBoth(int index,FakeItem? item)
        {
            HostObserved[index]=item?.Clone();
            GuestStore.Slots[index]=item?.Clone();
        }

        internal void SyncGuestToHost()
        {
            for(int i=0;i<Capacity;i++)HostObserved[i]=GuestStore.Slots[i]?.Clone();
        }

        internal void SetContainerSlot(FakeContainer container,int index,FakeItem? item)
            =>container.ListFor(Guest,SeparateWallet)[index]=item;

        internal FakeItem? GetContainerSlot(FakeContainer container,int index)
            =>container.ListFor(Guest,SeparateWallet)[index];

        internal HostStorageRequestOutcome Handle(string requestId,RemoteStorageRequest request,long now=Now)
            =>Service.Handle(Guest,requestId,request,now);

        internal (HostStorageRequestOutcome Outcome,RemoteExecutionOutcome? Execution,
            RemoteTransactionStatus? Status) Run(string requestId,RemoteStorageRequest request,
            bool executeGuest=true,bool sync=true,long now=Now)
        {
            var outcome=Handle(requestId,request,now);
            if(outcome.Authorization==null)return (outcome,null,outcome.Status);
            RemoteExecutionOutcome? execution=null;
            if(executeGuest)
                execution=HostRemoteStorageExecution.Execute(outcome.Authorization,Guest,GuestStore);
            RemoteTransactionStatus? status=null;
            if(execution!=null)
            {
                if(sync)SyncGuestToHost();
                status=Report(outcome.Authorization,execution,now);
            }
            return (outcome,execution,status);
        }

        internal RemoteTransactionStatus Report(HostStorageAuthorization authorization,
            RemoteExecutionOutcome execution,long now=Now)
        {
            var evidence=new RemoteExecutionEvidence(authorization.TransactionId,
                authorization.Operation,Guest,execution.Applied,authorization.Before,execution.Result)
            {Uncertain=execution.Uncertain};
            var status=Coordinator.ReportFieldEvidence(Guest,authorization.RequestId,evidence,now);
            if(status is RemoteTransactionStatus.Executed or RemoteTransactionStatus.PendingConfirmation)
                status=Coordinator.Verify(authorization.TransactionId,now);
            return status;
        }

        internal RemoteStorageRequest ContainerDeposit(FakeContainer container,int guestSlot,
            int containerSlot,int quantity)
        {
            var source=HostObserved[guestSlot]!;
            var target=GetContainerSlot(container,containerSlot);
            return new(HostRemoteStorageOperations.ContainerTransfer,guestSlot,source.Binding!,
                source.Quantity,source.Fingerprint,-1,"",0,"",container.Location,container.TileX,
                container.TileY,container.Kind,containerSlot,target?.Binding??"",target?.Quantity??0,
                target?.Fingerprint??"",quantity,"deposit");
        }

        internal RemoteStorageRequest ContainerWithdraw(FakeContainer container,int containerSlot,
            int guestSlot,int quantity)
        {
            var source=GetContainerSlot(container,containerSlot)!;
            var target=HostObserved[guestSlot];
            return new(HostRemoteStorageOperations.ContainerTransfer,-1,"",0,"",guestSlot,
                target?.Binding??"",target?.Quantity??0,target?.Fingerprint??"",container.Location,
                container.TileX,container.TileY,container.Kind,containerSlot,source.Binding!,
                source.Quantity,source.Fingerprint,quantity,"withdraw");
        }

        internal RemoteStorageRequest ShippingDeposit(FakeContainer container,int guestSlot,int quantity)
        {
            var source=HostObserved[guestSlot]!;
            string mode=container.Kind==HostRemoteStorageOperations.MainShipping?"main":"mini";
            return new(HostRemoteStorageOperations.ShippingDeposit,guestSlot,source.Binding!,
                source.Quantity,source.Fingerprint,-1,"",0,"",container.Location,container.TileX,
                container.TileY,"",-1,"",0,"",quantity,mode);
        }

        internal RemoteStorageRequest ShippingWithdraw(FakeContainer container,int containerSlot,
            int guestSlot,int quantity)
        {
            var source=GetContainerSlot(container,containerSlot)!;
            var target=HostObserved[guestSlot];
            string mode=container.Kind==HostRemoteStorageOperations.MainShipping?"main":"mini";
            return new(HostRemoteStorageOperations.ShippingWithdraw,-1,"",0,"",guestSlot,
                target?.Binding??"",target?.Quantity??0,target?.Fingerprint??"",container.Location,
                container.TileX,container.TileY,"",containerSlot,source.Binding!,source.Quantity,
                source.Fingerprint,quantity,mode);
        }

        internal RemoteStorageRequest ShopSell(string mode,int guestSlot,int quantity)
        {
            var source=HostObserved[guestSlot]!;
            return new(HostRemoteStorageOperations.ShopSell,guestSlot,source.Binding!,source.Quantity,
                source.Fingerprint,-1,"",0,"","seedshop",-1,-1,"",-1,"",0,"",quantity,mode);
        }

        internal RemoteStorageRequest ShopBuy(string mode,FakeContainer stock,int stockSlot,
            int guestSlot,int quantity)
        {
            var source=GetContainerSlot(stock,stockSlot)!;
            var target=HostObserved[guestSlot];
            return new(HostRemoteStorageOperations.ShopBuy,-1,"",0,"",guestSlot,target?.Binding??"",
                target?.Quantity??0,target?.Fingerprint??"","seedshop",-1,-1,"",stockSlot,
                source.Binding!,source.Quantity,source.Fingerprint,quantity,mode);
        }

        internal RemoteStorageRequest Consume(string operation,int guestSlot,int quantity,string mode,
            string location="farm",int tileX=-1,int tileY=-1)
        {
            var source=HostObserved[guestSlot]!;
            return new(operation,guestSlot,source.Binding!,source.Quantity,source.Fingerprint,-1,
                "",0,"",location,tileX,tileY,"",-1,"",0,"",quantity,mode);
        }

        internal static string NewId()=>Guid.NewGuid().ToString("N");
    }

    private static (HostNetworkSession Host,HostNetworkClient Client) ConnectStorageChain(Fixture fixture,
        bool clientExecutor=true)
    {
        Func<HostStorageAuthorization,IReadOnlyList<RemoteSlotExpectation>,RemoteExecutionOutcome?>? storageExec=
            clientExecutor?(authorization,_)=>HostRemoteStorageExecution.Execute(authorization,Guest,fixture.GuestStore):null;
        HostNetworkSession? host=null;
        host=new HostNetworkSession(Handshake,execute:(sender,p)=>
        {
            var evidence=RemoteExecutionEvidence.Decode(p.Payload)!;
            var status=fixture.Coordinator.ReportFieldEvidence(sender,p.RequestId,evidence,Now);
            if(status is RemoteTransactionStatus.Executed or RemoteTransactionStatus.PendingConfirmation)
                status=fixture.Coordinator.Verify(evidence.TransactionId,Now);
            var wire=status switch
            {
                RemoteTransactionStatus.Committed=>NetworkStatus.Committed,
                RemoteTransactionStatus.Rejected=>NetworkStatus.Rejected,
                RemoteTransactionStatus.PendingConfirmation=>NetworkStatus.Pending,
                RemoteTransactionStatus.Quarantined=>NetworkStatus.Quarantined,
                _=>NetworkStatus.Unavailable
            };
            return p.Reply("result",wire) with {Payload=""};
        },storage:(sender,p)=>fixture.Service.HandlePacket(sender,p,Now));
        var client=new HostNetworkClient(Handshake,Guest,true,
            indices=>indices.Select(i=>Fixture.Expectation(fixture.GuestStore.Slots[i],i)).ToArray(),
            null,null,storageExec);
        var challenge=Receive(host,client.Tick(Now)!);
        var ready=Receive(host,client.Receive(challenge,true,Now)!);
        var probe=client.Receive(ready,true,Now)!;
        Assert.Null(Receive(host,probe));
        host.Drain(Now,true,true,_=>true,(_,_)=>{});
        return (host,client);
    }

    private static NetworkPacket Receive(HostNetworkSession host,NetworkPacket packet,long now=Now)
    {
        Assert.True(host.Admit(Guest,now));
        return host.Receive(Guest,packet,now,true,true)!;
    }

    [Fact]
    public void ContainerFullDepositPreservesMaterialIdentityWithoutCoreTransaction()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",2));
        f.SetBoth(0,Fixture.BoundItem("mat",2));
        string fingerprint=f.HostObserved[0]!.Fingerprint;
        var request=f.ContainerDeposit(f.Chest,0,0,2);
        var (outcome,execution,status)=f.Run(Fixture.NewId(),request);
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.True(execution!.Applied);
        Assert.Null(f.GuestStore.Slots[0]);
        var stored=f.GetContainerSlot(f.Chest,0)!;
        Assert.Equal(Binding("mat"),stored.Binding);
        Assert.Equal(2,stored.Quantity);
        Assert.Equal(fingerprint,stored.Fingerprint);
        Assert.Equal("core.active",f.Find("mat")!.State);
        Assert.Equal(2,f.Find("mat")!.Quantity);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void ContainerPartialDepositSplitsMaterialAndConservesQuantity()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",3));
        f.SetBoth(0,Fixture.BoundItem("mat",3));
        var (_,_,status)=f.Run(Fixture.NewId(),f.ContainerDeposit(f.Chest,0,0,1));
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.Equal(2,f.GuestStore.Slots[0]!.Quantity);
        Assert.Equal(Binding("mat"),f.GuestStore.Slots[0]!.Binding);
        var stored=f.GetContainerSlot(f.Chest,0)!;
        Assert.Equal(1,stored.Quantity);
        Assert.NotEqual(Binding("mat"),stored.Binding);
        string outputId=MaterialBindingCodec.TryDecode(stored.Binding,out var binding)&&binding!=null
            ?binding.MaterialId:"";
        Assert.Equal(2,f.Find("mat")!.Quantity);
        Assert.Equal(1,f.Find(outputId)!.Quantity);
        Assert.Equal("core.active",f.Find(outputId)!.State);
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Equal(3,f.Find("mat")!.Quantity+f.Find(outputId)!.Quantity);
    }

    [Fact]
    public void ContainerBigChestPartialWithdrawSplitsIntoGuestEmptySlot()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",3));
        f.SetContainerSlot(f.BigChest,0,Fixture.BoundItem("mat",3));
        var (_,_,status)=f.Run(Fixture.NewId(),f.ContainerWithdraw(f.BigChest,0,1,1));
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.Equal(2,f.GetContainerSlot(f.BigChest,0)!.Quantity);
        Assert.Equal(Binding("mat"),f.GetContainerSlot(f.BigChest,0)!.Binding);
        var received=f.GuestStore.Slots[1]!;
        Assert.Equal(1,received.Quantity);
        Assert.NotEqual(Binding("mat"),received.Binding);
        string outputId=MaterialBindingCodec.TryDecode(received.Binding,out var binding)&&binding!=null
            ?binding.MaterialId:"";
        Assert.Equal("core.active",f.Find(outputId)!.State);
        Assert.Equal(2,f.Find("mat")!.Quantity);
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void ContainerExplicitMergeUsesCoreMergeAndKeepsStableAttributes()
    {
        var f=new Fixture((core,save)=>{
            Fixture.Track(core,save,"source",2);
            Fixture.Track(core,save,"target",2);
        });
        f.SetBoth(0,Fixture.BoundItem("source",2));
        f.SetContainerSlot(f.Chest,0,Fixture.BoundItem("target",2));
        string targetStable=f.GetContainerSlot(f.Chest,0)!.StableFingerprint;
        var (_,_,status)=f.Run(Fixture.NewId(),f.ContainerDeposit(f.Chest,0,0,1));
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.Equal(1,f.GuestStore.Slots[0]!.Quantity);
        Assert.Equal(Binding("source"),f.GuestStore.Slots[0]!.Binding);
        var merged=f.GetContainerSlot(f.Chest,0)!;
        Assert.Equal(3,merged.Quantity);
        Assert.Equal(targetStable,merged.StableFingerprint);
        Assert.NotEqual(Binding("target"),merged.Binding);
        Assert.Equal(1L,f.Store.Read().Revision);
        string mergedId=MaterialBindingCodec.TryDecode(merged.Binding,out var binding)&&binding!=null
            ?binding.MaterialId:"";
        Assert.Equal(1,f.Find("source")!.Quantity);
        Assert.Equal(3,f.Find(mergedId)!.Quantity);
        Assert.Equal(4,f.Find("source")!.Quantity+f.Find(mergedId)!.Quantity);
    }

    [Fact]
    public void ContainerWithdrawRejectsFullBagAndOccupiedDestinationWithoutMutation()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",1));
        f.SetContainerSlot(f.Chest,0,Fixture.BoundItem("mat",1));
        for(int i=0;i<Fixture.Capacity;i++)
            f.SetBoth(i,new FakeItem {Quantity=1,QualifiedItemId="(O)390",ItemId="390"});
        var request=f.ContainerWithdraw(f.Chest,0,0,1);
        // 请求声明目标槽为空但真实槽已被占用：宿主观察拒绝，不覆盖普通物品。
        Assert.Equal(RemoteTransactionStatus.Rejected,f.Handle(Fixture.NewId(),request).Status);
        Assert.NotNull(f.GetContainerSlot(f.Chest,0));
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void ContainerAccessMutexAndLocationFailuresAreRejectedBeforeMutation()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",1));
        f.SetBoth(0,Fixture.BoundItem("mat",1));
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        f.Chest.MutexHeld=false;
        Assert.Equal(RemoteTransactionStatus.Rejected,f.Handle(Fixture.NewId(),request).Status);
        f.Chest.MutexHeld=true;f.Chest.Accessible=false;
        Assert.Equal(RemoteTransactionStatus.Rejected,f.Handle(Fixture.NewId(),request).Status);
        f.Chest.Accessible=true;
        var wrongLocation=request with {Location="town",TileX=1,TileY=1};
        Assert.Equal(RemoteTransactionStatus.Rejected,f.Handle(Fixture.NewId(),wrongLocation).Status);
        Assert.Null(f.GetContainerSlot(f.Chest,0));
        Assert.Equal(1,f.GuestStore.Slots[0]!.Quantity);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void NonOwnerAndIllegalActorCannotQueryOrReportStorageTransactions()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",1));
        f.SetBoth(0,Fixture.BoundItem("mat",1));
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        string requestId=Fixture.NewId();
        var outcome=f.Handle(requestId,request);
        Assert.Equal(RemoteTransactionStatus.Authorized,outcome.Status);
        // 非归属玩家无法观察该客机库存，也无法查询或提交证据。
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Service.Handle(3,requestId,request,Now,queryOnly:true).Status);
        Assert.Null(f.Service.Handle(3,Fixture.NewId(),request,Now).Authorization);
        var evidence=new RemoteExecutionEvidence(outcome.Authorization!.TransactionId,
            request.Operation,3,false,outcome.Authorization.Before,null);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Coordinator.ReportFieldEvidence(3,requestId,evidence,Now));
        var guestOutcome=f.Run(requestId,request);
        Assert.Equal(RemoteTransactionStatus.Committed,guestOutcome.Status);
    }

    [Fact]
    public void FingerprintDriftAndNotExecutedGuestPreStateRollBackHostChanges()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",1));
        f.SetBoth(0,Fixture.BoundItem("mat",1));
        var wrong=f.ContainerDeposit(f.Chest,0,0,1) with {SourceFingerprint=new string('0',64)};
        Assert.Equal(RemoteTransactionStatus.Rejected,f.Handle(Fixture.NewId(),wrong).Status);
        Assert.Null(f.GetContainerSlot(f.Chest,0));
        // 授权后客机槽位漂移：执行明确未执行，宿主回滚容器变更并拒绝。
        var authorized=f.Handle(Fixture.NewId(),f.ContainerDeposit(f.Chest,0,0,1));
        Assert.Equal(RemoteTransactionStatus.Authorized,authorized.Status);
        f.GuestStore.Slots[0]=Fixture.BoundItem("mat",1);
        f.GuestStore.Slots[0]!.Quantity=2;
        var execution=HostRemoteStorageExecution.Execute(authorized.Authorization!,Guest,f.GuestStore);
        Assert.False(execution.Applied);
        Assert.False(execution.Uncertain);
        // 宿主仍观察到未变化前态时，客机明确未执行可安全拒绝并撤销宿主变更。
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Report(authorized.Authorization!,execution));
        Assert.Null(f.GetContainerSlot(f.Chest,0));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(1,f.Find("mat")!.Quantity);
    }

    [Fact]
    public void ConcurrentRequestsForSameContainerAllowOnlyOneAuthorization()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",2));
        f.SetBoth(0,Fixture.BoundItem("mat",2));
        var stale=f.ContainerDeposit(f.Chest,0,0,1);
        var first=f.Handle(Fixture.NewId(),stale);
        Assert.Equal(RemoteTransactionStatus.Authorized,first.Status);
        var second=f.Handle(Fixture.NewId(),f.ContainerDeposit(f.Chest,0,1,1));
        Assert.Equal(RemoteTransactionStatus.Rejected,second.Status);
        var execution=HostRemoteStorageExecution.Execute(first.Authorization!,Guest,f.GuestStore);
        Assert.True(execution.Applied);
        f.SyncGuestToHost();
        Assert.Equal(RemoteTransactionStatus.Committed,f.Report(first.Authorization!,execution));
        Assert.Equal(1L,f.Store.Read().Revision);
        // 完成首笔后旧前态已漂移，同一前态的后续请求仍拒绝。
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Handle(Fixture.NewId(),stale).Status);
    }

    [Fact]
    public void DuplicateRequestDifferentPayloadAndQueryStayBoundToOriginalDecision()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",1));
        f.SetBoth(0,Fixture.BoundItem("mat",1));
        string requestId=Fixture.NewId();
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        var (outcome,execution,status)=f.Run(requestId,request);
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        long revision=f.Store.Read().Revision;
        // 重复请求返回既有裁决，不再应用或提交。
        Assert.Equal(RemoteTransactionStatus.Committed,f.Handle(requestId,request).Status);
        var query=f.Service.Handle(Guest,requestId,request,Now,queryOnly:true);
        Assert.Equal(RemoteTransactionStatus.Committed,query.Status);
        Assert.Null(query.Authorization);
        // 相同请求标识不同载荷冲突拒绝且不改变状态。
        var changed=request with {Quantity=1,SourceQuantity=1,SourceFingerprint=request.SourceFingerprint};
        changed=changed with {Location="town",TileX=1,TileY=1};
        Assert.Equal(RemoteTransactionStatus.Rejected,f.Handle(requestId,changed).Status);
        Assert.Equal(revision,f.Store.Read().Revision);
        Assert.Null(f.GuestStore.Slots[0]);
    }

    [Fact]
    public void ShopSellRetireConsumesCoreMaterialAndSettlesAmountOnce()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"sell",1));
        f.SetBoth(0,Fixture.BoundItem("sell",1));
        int before=f.World.SharedWallet;
        string requestId=Fixture.NewId();
        var request=f.ShopSell("retire",0,1);
        var (outcome,execution,status)=f.Run(requestId,request);
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.True(execution!.Applied);
        Assert.Null(f.GuestStore.Slots[0]);
        Assert.NotEqual("core.active",f.Find("sell")!.State);
        Assert.Equal(before+25,f.World.SharedWallet);
        Assert.Equal(1L,f.Store.Read().Revision);
        // 重复请求/重复证据不重复扣款或再次消耗。
        Assert.Equal(RemoteTransactionStatus.Committed,f.Handle(requestId,request).Status);
        var replay=new RemoteExecutionEvidence(outcome.Authorization!.TransactionId,
            outcome.Authorization.Operation,Guest,true,outcome.Authorization.Before,execution.Result);
        Assert.Equal(RemoteTransactionStatus.Committed,
            f.Coordinator.ReportFieldEvidence(Guest,requestId,replay,Now));
        Assert.Equal(before+25,f.World.SharedWallet);
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void ShopBuybackSellAndPurchaseRoundTripConserveMaterialAndMoneyOnce()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"shop",2));
        f.SetBoth(0,Fixture.BoundItem("shop",2));
        int start=f.World.SharedWallet;
        var sell=ShopRequest(f,"buyback",0,1);
        var (sellOutcome,_,sellStatus)=f.Run(Fixture.NewId(),sell);
        Assert.Equal(RemoteTransactionStatus.Committed,sellStatus);
        Assert.Equal(1,f.GuestStore.Slots[0]!.Quantity);
        var stocked=f.GetContainerSlot(f.Buyback,0)!;
        Assert.Equal(1,stocked.Quantity);
        Assert.NotEqual(Binding("shop"),stocked.Binding);
        Assert.Equal(start+25,f.World.SharedWallet);
        Assert.Equal(1L,f.Store.Read().Revision);
        string buyId=Fixture.NewId();
        var buy=f.ShopBuy("buyback",f.Buyback,0,1,1);
        var (_,_,buyStatus)=f.Run(buyId,buy);
        Assert.Equal(RemoteTransactionStatus.Committed,buyStatus);
        Assert.Null(f.GetContainerSlot(f.Buyback,0));
        Assert.Equal(1,f.GuestStore.Slots[1]!.Quantity);
        Assert.Equal(start+25-50,f.World.SharedWallet);
        Assert.Equal(1L,f.Store.Read().Revision);
        string boughtMaterial=MaterialBindingCodec.TryDecode(
            f.GuestStore.Slots[1]!.Binding!,out var binding)&&binding!=null?binding.MaterialId:"";
        Assert.Equal("core.active",f.Find(boughtMaterial)!.State);
        Assert.Equal(1,f.Find(boughtMaterial)!.Quantity);
        // 重复购买请求不重复扣款或发放。
        Assert.Equal(RemoteTransactionStatus.Committed,f.Handle(buyId,buy).Status);
        Assert.Equal(start+25-50,f.World.SharedWallet);
    }

    private static RemoteStorageRequest ShopRequest(Fixture f,string mode,int guestSlot,int quantity)
        =>f.ShopSell(mode,guestSlot,quantity);

    [Fact]
    public void ShopResaleStockBuyAndSellConserveIdentityAndRejectInsufficientFunds()
    {
        var f=new Fixture((core,save)=>{
            Fixture.Track(core,save,"resale",1);
            Fixture.Track(core,save,"resale2",1);
        });
        f.SetContainerSlot(f.Resale,0,Fixture.BoundItem("resale",1));
        f.SetHostSlot(1,null);
        int start=f.World.SharedWallet;
        var (_,_,status)=f.Run(Fixture.NewId(),f.ShopBuy("resale",f.Resale,0,1,1));
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.Null(f.GetContainerSlot(f.Resale,0));
        Assert.Equal(Binding("resale"),f.GuestStore.Slots[1]!.Binding);
        Assert.Equal(start-50,f.World.SharedWallet);
        Assert.Equal("core.active",f.Find("resale")!.State);
        // 余额不足时拒绝购买且不修改库存或金额。
        f.SetContainerSlot(f.Resale,0,Fixture.BoundItem("resale2",1));
        f.GuestStore.Slots[2]=null;f.SetHostSlot(2,null);
        f.World.SharedWallet=10;
        int beforeRevision=(int)f.Store.Read().Revision;
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Handle(Fixture.NewId(),f.ShopBuy("resale",f.Resale,0,2,1)).Status);
        Assert.NotNull(f.GetContainerSlot(f.Resale,0));
        Assert.Equal(10,f.World.SharedWallet);
        Assert.Equal(beforeRevision,f.Store.Read().Revision);
    }

    [Fact]
    public void ShippingMainDepositWithdrawAndSettlementAreExactlyOnce()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"ship",1));
        f.SetBoth(0,Fixture.BoundItem("ship",1));
        var (_,_,depositStatus)=f.Run(Fixture.NewId(),f.ShippingDeposit(f.MainShipping,0,1));
        Assert.Equal(RemoteTransactionStatus.Committed,depositStatus);
        Assert.Null(f.GuestStore.Slots[0]);
        Assert.Equal(Binding("ship"),f.GetContainerSlot(f.MainShipping,0)!.Binding);
        Assert.Equal(0,f.MainShipping.LastShippedIndex);
        Assert.Equal(0L,f.Store.Read().Revision);
        // 主出货箱只允许撤回最后一件完整堆叠至空槽。
        f.SetContainerSlot(f.MainShipping,1,Fixture.BoundItem("ship",1));
        f.MainShipping.LastShippedIndex=0;
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Handle(Fixture.NewId(),f.ShippingWithdraw(f.MainShipping,1,1,1)).Status);
        f.SetContainerSlot(f.MainShipping,1,null);
        var (_,_,withdrawStatus)=f.Run(Fixture.NewId(),f.ShippingWithdraw(f.MainShipping,0,1,1));
        Assert.Equal(RemoteTransactionStatus.Committed,withdrawStatus);
        Assert.Null(f.GetContainerSlot(f.MainShipping,0));
        Assert.Equal(-1,f.MainShipping.LastShippedIndex);
        Assert.Equal(Binding("ship"),f.GuestStore.Slots[1]!.Binding);
        Assert.Equal("core.active",f.Find("ship")!.State);
        // 重新进入出货箱后夜间结算：Core 消耗材料并置换为等量未绑定载荷，重复结算无副作用。
        Assert.Equal(RemoteTransactionStatus.Committed,
            f.Run(Fixture.NewId(),f.ShippingDeposit(f.MainShipping,1,1)).Status);
        Assert.True(f.Service.SettleShipping(HostRemoteStorageOperations.MainShipping,Guest,
            "farm",-1,-1,Now));
        var payload=f.GetContainerSlot(f.MainShipping,0)!;
        Assert.Null(payload.Binding);
        Assert.Equal(1,payload.Quantity);
        Assert.NotEqual("core.active",f.Find("ship")!.State);
        long settledRevision=f.Store.Read().Revision;
        Assert.True(f.Service.SettleShipping(HostRemoteStorageOperations.MainShipping,Guest,
            "farm",-1,-1,Now));
        Assert.Equal(settledRevision,f.Store.Read().Revision);
    }

    [Fact]
    public void ShippingMiniBinResolvesSharedAndSeparateWalletsAndRejectsLockedContainer()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mini",1));
        f.SeparateWallet=true;
        f.SetBoth(0,Fixture.BoundItem("mini",1));
        var (_,_,separateStatus)=f.Run(Fixture.NewId(),f.ShippingDeposit(f.MiniShipping,0,1));
        Assert.Equal(RemoteTransactionStatus.Committed,separateStatus);
        Assert.Null(f.MiniShipping.Shared[0]);
        Assert.Equal(Binding("mini"),f.MiniShipping.Separate[Guest][0]!.Binding);
        // 共享钱包使用共享列表，不按访问者复制库存。
        f.MiniShipping.Separate.Clear();
        f.SetBoth(0,Fixture.BoundItem("mini",1));
        f.SeparateWallet=false;
        var sharedRequest=f.ShippingDeposit(f.MiniShipping,0,1);
        f.MiniShipping.MutexHeld=false;
        Assert.Equal(RemoteTransactionStatus.Rejected,f.Handle(Fixture.NewId(),sharedRequest).Status);
        f.MiniShipping.MutexHeld=true;
        var (_,_,sharedStatus)=f.Run(Fixture.NewId(),sharedRequest);
        Assert.Equal(RemoteTransactionStatus.Committed,sharedStatus);
        Assert.Equal(Binding("mini"),f.MiniShipping.Shared[0]!.Binding);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void ClosedShopRetiresBuybackOnceAndDoesNotDoubleConsume()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"buyback",1));
        f.SetContainerSlot(f.Buyback,0,Fixture.BoundItem("buyback",1));
        f.Buyback.Open=false;
        Assert.True(f.Service.ExpireBuyback(Guest,"seedshop",-1,-1,Now));
        Assert.Null(f.GetContainerSlot(f.Buyback,0));
        Assert.NotEqual("core.active",f.Find("buyback")!.State);
        long revision=f.Store.Read().Revision;
        Assert.True(f.Service.ExpireBuyback(Guest,"seedshop",-1,-1,Now));
        Assert.Equal(revision,f.Store.Read().Revision);
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void FoodConsumptionConsumesCoreAndAppliesOriginalEffectOnce()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"food",1));
        f.SetBoth(0,Fixture.BoundItem("food",1));
        string requestId=Fixture.NewId();
        var request=f.Consume(HostRemoteStorageOperations.ConsumeFood,0,1,"");
        var (outcome,execution,status)=f.Run(requestId,request);
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.True(execution!.Applied);
        Assert.Null(f.GuestStore.Slots[0]);
        Assert.Equal(1,f.GuestStore.EffectCount(HostRemoteStorageOperations.ConsumeFood));
        Assert.NotEqual("core.active",f.Find("food")!.State);
        Assert.Equal(1L,f.Store.Read().Revision);
        // 重复请求与重复证据不重复兑现效果。
        Assert.Equal(RemoteTransactionStatus.Committed,f.Handle(requestId,request).Status);
        var replay=new RemoteExecutionEvidence(outcome.Authorization!.TransactionId,
            outcome.Authorization.Operation,Guest,true,outcome.Authorization.Before,execution.Result);
        Assert.Equal(RemoteTransactionStatus.Committed,
            f.Coordinator.ReportFieldEvidence(Guest,requestId,replay,Now));
        Assert.Equal(1,f.GuestStore.EffectCount(HostRemoteStorageOperations.ConsumeFood));
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void GiftConsumptionRequiresEligibleNpcAndAppliesEffectOnce()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"gift",1));
        f.SetBoth(0,Fixture.BoundItem("gift",1));
        f.GuestTileX=2;f.GuestTileY=2;
        f.World.GiftTileX=3;f.World.GiftTileY=3;
        f.World.GiftEligible=false;
        var request=f.Consume(HostRemoteStorageOperations.ConsumeGift,0,1,"","farm",3,3);
        Assert.Equal(RemoteTransactionStatus.Rejected,f.Handle(Fixture.NewId(),request).Status);
        Assert.Equal(0,f.GuestStore.EffectCount(HostRemoteStorageOperations.ConsumeGift));
        f.World.GiftEligible=true;
        string requestId=Fixture.NewId();
        var (_,_,status)=f.Run(requestId,request);
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.Null(f.GuestStore.Slots[0]);
        Assert.Equal(1,f.GuestStore.EffectCount(HostRemoteStorageOperations.ConsumeGift));
        Assert.NotEqual("core.active",f.Find("gift")!.State);
        Assert.Equal(RemoteTransactionStatus.Committed,f.Handle(requestId,request).Status);
        Assert.Equal(1,f.GuestStore.EffectCount(HostRemoteStorageOperations.ConsumeGift));
    }

    [Fact]
    public void DroppingToGroundIsNotMaterialTerminationAndPartialDropSplits()
    {
        var full=new Fixture((core,save)=>Fixture.Track(core,save,"drop",1));
        full.SetBoth(0,Fixture.BoundItem("drop",1));
        var (_,_,fullStatus)=full.Run(Fixture.NewId(),
            full.Consume(HostRemoteStorageOperations.ConsumeDrop,0,1,""));
        Assert.Equal(RemoteTransactionStatus.Committed,fullStatus);
        Assert.Null(full.GuestStore.Slots[0]);
        var ground=Assert.Single(full.World.Grounds);
        Assert.Equal(Binding("drop"),ground.Item.Binding);
        Assert.Equal(1,ground.Item.Quantity);
        Assert.Equal("core.active",full.Find("drop")!.State);
        Assert.Equal(1,full.Find("drop")!.Quantity);
        Assert.Equal(0L,full.Store.Read().Revision);

        var partial=new Fixture((core,save)=>Fixture.Track(core,save,"drop",2));
        partial.SetBoth(0,Fixture.BoundItem("drop",2));
        var (_,_,partialStatus)=partial.Run(Fixture.NewId(),
            partial.Consume(HostRemoteStorageOperations.ConsumeDrop,0,1,""));
        Assert.Equal(RemoteTransactionStatus.Committed,partialStatus);
        Assert.Equal(1,partial.GuestStore.Slots[0]!.Quantity);
        Assert.Equal(Binding("drop"),partial.GuestStore.Slots[0]!.Binding);
        var dropped=Assert.Single(partial.World.Grounds);
        Assert.Equal(1,dropped.Item.Quantity);
        Assert.NotEqual(Binding("drop"),dropped.Item.Binding);
        string droppedMaterial=MaterialBindingCodec.TryDecode(dropped.Item.Binding!,out var binding)&&binding!=null
            ?binding.MaterialId:"";
        Assert.Equal("core.active",partial.Find("drop")!.State);
        Assert.Equal("core.active",partial.Find(droppedMaterial)!.State);
        Assert.Equal(2,partial.Find("drop")!.Quantity+partial.Find(droppedMaterial)!.Quantity);
        Assert.Equal(1L,partial.Store.Read().Revision);
    }

    [Fact]
    public void ExplicitDestroyRequiresFullStackAndDestroysMaterialOnce()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"trash",2));
        f.SetBoth(0,Fixture.BoundItem("trash",2));
        var wrong=f.Consume(HostRemoteStorageOperations.ConsumeDestroy,0,1,"trash");
        Assert.Null(RemoteStorageRequest.Decode(wrong.Encode()??""));
        string requestId=Fixture.NewId();
        var request=f.Consume(HostRemoteStorageOperations.ConsumeDestroy,0,2,"trash");
        var (_,_,status)=f.Run(requestId,request);
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.Null(f.GuestStore.Slots[0]);
        Assert.Equal("core.destroyed",f.Find("trash")!.State);
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Equal(RemoteTransactionStatus.Committed,f.Handle(requestId,request).Status);
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void UncertainExecutionAndConflictingEvidenceQuarantineAndBlockWrites()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",1));
        f.SetBoth(0,Fixture.BoundItem("mat",1));
        f.CloseGateOnQuarantine=true;
        var authorized=f.Handle(Fixture.NewId(),f.ContainerDeposit(f.Chest,0,0,1));
        Assert.Equal(RemoteTransactionStatus.Authorized,authorized.Status);
        var uncertain=new RemoteExecutionEvidence(authorized.Authorization!.TransactionId,
            authorized.Authorization.Operation,Guest,false,authorized.Authorization.Before,null)
        {Uncertain=true};
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            f.Coordinator.ReportFieldEvidence(Guest,authorized.Authorization.RequestId,uncertain,Now));
        Assert.Equal(1,f.Quarantined);
        Assert.True(f.Coordinator.HasUnresolvedTransaction);
        Assert.False(f.GateOpen);
        var late=new RemoteExecutionEvidence(authorized.Authorization.TransactionId,
            authorized.Authorization.Operation,Guest,false,authorized.Authorization.Before,null);
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            f.Coordinator.ReportFieldEvidence(Guest,authorized.Authorization.RequestId,late,Now));
        Assert.NotNull(f.GetContainerSlot(f.Chest,0));
        Assert.Equal(0L,f.Store.Read().Revision);

        var g=new Fixture((core,save)=>Fixture.Track(core,save,"mat",1));
        g.SetBoth(0,Fixture.BoundItem("mat",1));
        var first=g.Handle(Fixture.NewId(),g.ContainerDeposit(g.Chest,0,0,1));
        var applied=new RemoteExecutionEvidence(first.Authorization!.TransactionId,
            first.Authorization.Operation,Guest,true,first.Authorization.Before,
            new[]{new RemoteSlotExpectation(0,null,0,null,null)});
        Assert.Equal(RemoteTransactionStatus.Executed,
            g.Coordinator.ReportFieldEvidence(Guest,first.Authorization.RequestId,applied,Now));
        var conflict=new RemoteExecutionEvidence(first.Authorization.TransactionId,
            first.Authorization.Operation,Guest,false,first.Authorization.Before,null);
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            g.Coordinator.ReportFieldEvidence(Guest,first.Authorization.RequestId,conflict,Now));
        Assert.Equal(1,g.Quarantined);
        Assert.True(g.Coordinator.HasUnresolvedTransaction);
        Assert.Equal(0L,g.Store.Read().Revision);
    }

    [Fact]
    public void NotExecutedShopPurchaseRollsBackStockAndWallet()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"stock",1));
        f.SetContainerSlot(f.Resale,0,Fixture.BoundItem("stock",1));
        int start=f.World.SharedWallet;
        var authorized=f.Handle(Fixture.NewId(),f.ShopBuy("resale",f.Resale,0,0,1));
        Assert.Equal(RemoteTransactionStatus.Authorized,authorized.Status);
        // 授权后客机目标槽被普通物品占用：执行明确未执行，宿主撤销库存与金额副作用。
        f.GuestStore.Slots[0]=new FakeItem {Quantity=1,QualifiedItemId="(O)390",ItemId="390"};
        var execution=HostRemoteStorageExecution.Execute(authorized.Authorization!,Guest,f.GuestStore);
        Assert.False(execution.Applied);
        Assert.False(execution.Uncertain);
        // 宿主仍观察到未变化空槽时，明确未执行可安全拒绝并撤销宿主库存与钱包变更。
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Report(authorized.Authorization!,execution));
        Assert.Equal(Binding("stock"),f.GetContainerSlot(f.Resale,0)!.Binding);
        Assert.Equal(start,f.World.SharedWallet);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void CoreCommitFailureQuarantinesWithoutBlindRollbackOrRetry()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",2));
        f.SetBoth(0,Fixture.BoundItem("mat",2));
        f.Store.FailCommit=true;
        f.CloseGateOnQuarantine=true;
        var (outcome,_,status)=f.Run(Fixture.NewId(),f.ContainerDeposit(f.Chest,0,0,1));
        Assert.Equal(RemoteTransactionStatus.Quarantined,status);
        Assert.NotNull(outcome.Authorization);
        Assert.Equal(1,f.Quarantined);
        Assert.True(f.Coordinator.HasUnresolvedTransaction);
        Assert.Equal(0L,f.Store.Read().Revision);
        // 物理变更已应用但不盲目回滚；新事务因隔离门禁关闭被拒绝。
        Assert.NotNull(f.GetContainerSlot(f.Chest,0));
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Handle(Fixture.NewId(),f.ShippingDeposit(f.MainShipping,0,1)).Status);
    }

    [Fact]
    public void ExpiredAndDisconnectedStorageTransactionRecoversByObservationWithoutRetry()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",1));
        f.SetBoth(0,Fixture.BoundItem("mat",1));
        string requestId=Fixture.NewId();
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        var outcome=f.Handle(requestId,request);
        var authorization=outcome.Authorization!;
        long expired=Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1;
        f.Coordinator.Expire(expired);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            f.Coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            f.Service.Handle(Guest,requestId,request,expired,queryOnly:true).Status);
        // 客机执行后断线：宿主经独立观察复核提交，不再重复执行或签发授权。
        var execution=HostRemoteStorageExecution.Execute(authorization,Guest,f.GuestStore);
        Assert.True(execution.Applied);
        f.SyncGuestToHost();
        f.Coordinator.MarkDisconnected(Guest);
        Assert.Equal(RemoteTransactionStatus.Committed,f.Coordinator.Reconcile(Guest,expired));
        Assert.Equal(0L,f.Store.Read().Revision);
        var late=new RemoteExecutionEvidence(authorization.TransactionId,
            authorization.Operation,Guest,false,authorization.Before,null);
        Assert.Equal(RemoteTransactionStatus.Committed,
            f.Coordinator.ReportFieldEvidence(Guest,requestId,late,expired));
        Assert.Equal(RemoteTransactionStatus.Committed,f.Handle(requestId,request).Status);
    }

    [Fact]
    public void StorageNetworkChainAuthorizesExecutesCommitsQueriesAndRejectsConflict()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"net",1));
        f.SetBoth(0,Fixture.BoundItem("net",1));
        var (host,client)=ConnectStorageChain(f);
        string requestId=Fixture.NewId();
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        var application=client.RequestStorage(requestId,request)!;
        Assert.Null(Receive(host,application));
        NetworkPacket? authorization=null;
        host.Drain(Now,true,true,_=>true,(_,packet)=>authorization=packet);
        Assert.NotNull(authorization);
        Assert.Equal("authorization",authorization!.Kind);
        Assert.Equal(NetworkStatus.Authorized.ToString(),authorization.Status);
        var report=client.Receive(authorization,true,Now)!;
        Assert.Equal("execution",report.Kind);
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        f.SyncGuestToHost();
        var reply=Receive(host,report);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Null(f.GuestStore.Slots[0]);
        Assert.Equal(Binding("net"),f.GetContainerSlot(f.Chest,0)!.Binding);
        // 重复申请按历史查询语义返回既有裁决，不重新执行或授权。
        Assert.Null(Receive(host,client.RequestStorage(requestId,request)!));
        NetworkPacket? queryReply=null;
        host.Drain(Now,true,true,_=>true,(_,packet)=>queryReply=packet);
        Assert.NotNull(queryReply);
        Assert.Equal(NetworkStatus.Committed.ToString(),queryReply!.Status);
        Assert.Equal("",queryReply.Payload);
        var conflict=request with {Location="town",TileX=1,TileY=1};
        var conflictReply=Receive(host,application with {Payload=conflict.Encode()!});
        Assert.Equal(NetworkStatus.Conflict.ToString(),conflictReply.Status);
        // 显式历史查询封包独立于申请，不产生授权或物理写入。
        var queryPacket=client.QueryStorage(requestId)!;
        Assert.Equal("query",queryPacket.Kind);
        Assert.Null(Receive(host,queryPacket));
        NetworkPacket? explicitQuery=null;
        host.Drain(Now,true,true,_=>true,(_,packet)=>explicitQuery=packet);
        Assert.Equal(NetworkStatus.Committed.ToString(),explicitQuery!.Status);
        Assert.Equal("",explicitQuery.Payload);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void CursorPathIsRejectedBecauseRemoteCursorIsNotHostObservable()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"cursor",1));
        f.SetBoth(0,Fixture.BoundItem("cursor",1));
        var request=f.ContainerDeposit(f.Chest,0,0,1) with {SourceIndex=RemoteInventoryView.MaxSlots};
        Assert.Null(RemoteStorageRequest.Decode(request.Encode()??""));
        Assert.Equal(RemoteTransactionStatus.Rejected,f.Handle(Fixture.NewId(),request).Status);
        Assert.Null(f.GetContainerSlot(f.Chest,0));
        Assert.Equal(1,f.GuestStore.Slots[0]!.Quantity);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void PostExecutionStableAttributeDriftQuarantinesWithoutCoreCommit()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"withdraw",1));
        f.SetContainerSlot(f.Chest,0,Fixture.BoundItem("withdraw",1));
        var outcome=f.Handle(Fixture.NewId(),f.ContainerWithdraw(f.Chest,0,0,1));
        Assert.Equal(RemoteTransactionStatus.Authorized,outcome.Status);
        var authorization=outcome.Authorization!;
        var execution=HostRemoteStorageExecution.Execute(authorization,Guest,f.GuestStore);
        Assert.True(execution.Applied);
        f.SyncGuestToHost();
        // Host 独立观察同一绑定/数量但稳定属性漂移：不得提交，进入隔离。
        f.HostObserved[0]!.Quality=1;
        Assert.Equal(RemoteTransactionStatus.Quarantined,f.Report(authorization,execution));
        Assert.Equal(1,f.Quarantined);
        Assert.True(f.Coordinator.HasUnresolvedTransaction);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal("core.active",f.Find("withdraw")!.State);
        Assert.Equal(1,f.Find("withdraw")!.Quantity);
    }

    [Fact]
    public void StorageQuarantineParticipatesInSaveFreezeAndHistoryQuery()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",1));
        f.SetBoth(0,Fixture.BoundItem("mat",1));
        var checkpoint=TransactionCheckpointCodec.Encode(new InMemoryCoreTransactionStore(f.Save.Export(0)).Export());
        using var session=HostSaveSession.Open(f.Core,SaveId,checkpoint);
        var lifecycle=new HostSaveLifecycle(session);
        HostRemoteTransactionCoordinator? coordinator=null;
        coordinator=new HostRemoteTransactionCoordinator(session.Store,f.Restore,Adapter,SaveId,
            _=>f.HostSlots(),id=>f.Core.TryRestoreSave(SaveId,session.Store.Read(),out var state)&&state!=null
                ?state!.Lifecycle.Find(id):null,
            ()=>{session.BlockTransactions();f.Quarantined++;},canOperate:()=>session.SessionUsable);
        session.SetExternalGate(()=>!coordinator.HasOpenTransaction);
        var service=new HostRemoteStorageService(f.Core,session.Store,f.Restore,
            id=>f.Core.TryRestoreSave(SaveId,session.Store.Read(),out var state)&&state!=null
                ?state!.Lifecycle.Find(id):null,
            Adapter,SaveId,()=>new GeneticTime("game",1000),coordinator,f.World);
        string requestId=Fixture.NewId();
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        var outcome=service.Handle(Guest,requestId,request,Now);
        Assert.Equal(RemoteTransactionStatus.Authorized,outcome.Status);
        Assert.True(coordinator.HasUnresolvedTransaction);
        var uncertain=new RemoteExecutionEvidence(outcome.Authorization!.TransactionId,
            outcome.Authorization.Operation,Guest,false,outcome.Authorization.Before,null)
        {Uncertain=true};
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.ReportFieldEvidence(Guest,requestId,uncertain,Now));
        Assert.True(coordinator.HasUnresolvedTransaction);
        Assert.False(session.SessionUsable);
        lifecycle.FreezeForUnresolvedRemoteSave();
        Assert.False(session.CanBeginTransaction);
        var lookup=service.Handle(Guest,requestId,request,Now,queryOnly:true);
        Assert.Equal(RemoteTransactionStatus.Quarantined,lookup.Status);
        Assert.Null(lookup.Authorization);
        Assert.Equal(0L,session.Store.Read().Revision);
    }

    [Fact]
    public void BlockedProductionWorldRejectsAllNewStorageRequestsWithoutMutation()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"blocked",1));
        f.SetBoth(0,Fixture.BoundItem("blocked",1));
        var service=new HostRemoteStorageService(f.Core,f.Store,f.Restore,id=>f.Find(id),
            Adapter,SaveId,()=>new GeneticTime("game",1000),f.Coordinator,
            BlockedRemoteStorageWorld.Instance);
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        var outcome=service.Handle(Guest,Fixture.NewId(),request,Now);
        Assert.Equal(RemoteTransactionStatus.Rejected,outcome.Status);
        Assert.Null(outcome.Authorization);
        Assert.Null(f.GetContainerSlot(f.Chest,0));
        Assert.Equal(1,f.GuestStore.Slots[0]!.Quantity);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.False(f.Coordinator.HasOpenTransaction);
        Assert.False(f.Coordinator.HasUnresolvedTransaction);
    }

    [Fact]
    public void MismatchedOuterOperationStorageRequestQueryAndSessionPacketAreRejectedBeforeSideEffects()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",1));
        f.SetBoth(0,Fixture.BoundItem("mat",1));
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        string requestId=Fixture.NewId();
        string payload=request.Encode()!;
        foreach(string kind in new[]{"request","query"})
        {
            var packet=new NetworkPacket(kind,1,Handshake.SaveId,Handshake.RuntimeRevision,Guest,
                "","","",0,requestId,HostRemoteStorageOperations.ShippingDeposit,"",payload);
            var response=f.Service.HandlePacket(Guest,packet,Now);
            Assert.NotNull(response);
            Assert.Equal(kind=="query"?NetworkStatus.Conflict:NetworkStatus.Rejected,
                Enum.Parse<NetworkStatus>(response!.Status));
            Assert.Equal(requestId,response.RequestId);
            Assert.Equal(HostRemoteStorageOperations.ShippingDeposit,response.Operation);
            Assert.Equal("",response.Payload);
        }
        Assert.Null(f.GetContainerSlot(f.Chest,0));
        Assert.Equal(1,f.GuestStore.Slots[0]!.Quantity);
        Assert.Equal(Binding("mat"),f.GuestStore.Slots[0]!.Binding);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.False(f.Coordinator.HasOpenTransaction);
        Assert.False(f.Coordinator.HasUnresolvedTransaction);
        Assert.Null(f.Coordinator.LookupManaged(Guest,requestId,
            HostRemoteStorageOperations.ShippingDeposit,request.ContentHash()!,Now).Status);
        // 网络会话层在入队/业务处理前拒绝外层封包与内部请求操作不一致。
        var (host,client)=ConnectStorageChain(f);
        var application=client.RequestStorage(Fixture.NewId(),request)!;
        var mismatch=application with {Operation=HostRemoteStorageOperations.ShippingDeposit};
        var sessionReply=Receive(host,mismatch);
        Assert.NotNull(sessionReply);
        Assert.Equal(NetworkStatus.InvalidRequest.ToString(),sessionReply!.Status);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Null(f.GetContainerSlot(f.Chest,0));
        Assert.True(f.GuestStore.Slots[0]!.Quantity==1);
    }

    [Fact]
    public void LargeContainerAbove48SlotsSupportsHighIndexTransfersSplitMergeAndBounds()
    {
        var f=new Fixture((core,save)=>{
            Fixture.Track(core,save,"large",2);
            Fixture.Track(core,save,"bounds",1);
        });
        var large=f.World.Add(new FakeContainer(HostRemoteStorageOperations.BigChest,
            "farm",6,6,70,mutex:true,open:true));
        f.SetBoth(0,Fixture.BoundItem("large",2));
        var (_,_,full)=f.Run(Fixture.NewId(),f.ContainerDeposit(large,0,60,2));
        Assert.Equal(RemoteTransactionStatus.Committed,full);
        Assert.Null(f.GuestStore.Slots[0]);
        var stored=f.GetContainerSlot(large,60)!;
        Assert.Equal(Binding("large"),stored.Binding);
        Assert.Equal(2,stored.Quantity);
        Assert.Equal(0L,f.Store.Read().Revision);
        var (_,_,split)=f.Run(Fixture.NewId(),f.ContainerWithdraw(large,60,1,1));
        Assert.Equal(RemoteTransactionStatus.Committed,split);
        Assert.Equal(1,f.GetContainerSlot(large,60)!.Quantity);
        Assert.Equal(Binding("large"),f.GetContainerSlot(large,60)!.Binding);
        Assert.Equal(1,f.GuestStore.Slots[1]!.Quantity);
        Assert.NotEqual(Binding("large"),f.GuestStore.Slots[1]!.Binding);
        var (_,_,merge)=f.Run(Fixture.NewId(),f.ContainerDeposit(large,1,60,1));
        Assert.Equal(RemoteTransactionStatus.Committed,merge);
        Assert.Null(f.GuestStore.Slots[1]);
        var merged=f.GetContainerSlot(large,60)!;
        Assert.Equal(2,merged.Quantity);
        Assert.NotEqual(Binding("large"),merged.Binding);
        Assert.Equal(2L,f.Store.Read().Revision);
        // 玩家背包限制保持不变，容器按自身容量校验（含 48 以上高索引空槽与最大容量）。
        var highEmpty=new RemoteFieldSlotObservation(60,null,0,null,null,null,null,0,null);
        Assert.False(highEmpty.Valid());
        Assert.False(highEmpty.ValidPlayer());
        Assert.True(highEmpty.ValidContainer(70));
        Assert.False(highEmpty.ValidContainer(60));
        Assert.True(highEmpty.ValidContainer(128));
        Assert.False(highEmpty.ValidContainer(129));
        Assert.False(new RemoteFieldSlotObservation(48,null,0,null,null,null,null,0,null).Valid());
        Assert.True(new RemoteFieldSlotObservation(47,null,0,null,null,null,null,0,null).Valid());
        // 越界请求与超大容量容器观察均拒绝且不产生变更或 Core 修订。
        long beforeRevision=f.Store.Read().Revision;
        f.SetBoth(0,Fixture.BoundItem("bounds",1));
        var source=f.HostObserved[0]!;
        var beyondCapacity=new RemoteStorageRequest(HostRemoteStorageOperations.ContainerTransfer,
            0,source.Binding!,source.Quantity,source.Fingerprint,-1,"",0,"",
            "farm",6,6,HostRemoteStorageOperations.BigChest,70,"",0,"",1,"deposit");
        Assert.NotNull(RemoteStorageRequest.Decode(beyondCapacity.Encode()??""));
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Handle(Fixture.NewId(),beyondCapacity).Status);
        var beyondWire=new RemoteStorageRequest(HostRemoteStorageOperations.ContainerTransfer,
            0,source.Binding!,source.Quantity,source.Fingerprint,-1,"",0,"",
            "farm",6,6,HostRemoteStorageOperations.BigChest,128,"",0,"",1,"deposit");
        Assert.Null(RemoteStorageRequest.Decode(beyondWire.Encode()??""));
        var oversized=f.World.Add(new FakeContainer(HostRemoteStorageOperations.BigChest,
            "farm",7,7,129,mutex:true,open:true));
        var oversizedRequest=f.ContainerDeposit(oversized,0,0,1);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Handle(Fixture.NewId(),oversizedRequest).Status);
        Assert.Equal(beforeRevision,f.Store.Read().Revision);
        Assert.Equal(1,f.GuestStore.Slots[0]!.Quantity);
        Assert.Null(f.GetContainerSlot(large,0));
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void HostOnlyShippingSettlementTerminatesAtMaxContainerCapacity()
    {
        var f=new Fixture((core,save)=>{
            for(int i=0;i<HostRemoteStorageOperations.MaxContainerSlots;i++)
                Fixture.Track(core,save,$"ship{i}",1);
        });
        var big=new FakeContainer(HostRemoteStorageOperations.MainShipping,
            "farm",-1,-1,HostRemoteStorageOperations.MaxContainerSlots,mutex:false,open:true);
        f.World.Containers.Remove(f.MainShipping);
        f.World.Add(big);
        for(int i=0;i<HostRemoteStorageOperations.MaxContainerSlots;i++)
            big.Shared[i]=Fixture.BoundItem($"ship{i}",1);
        Assert.True(f.Service.SettleShipping(HostRemoteStorageOperations.MainShipping,Guest,
            "farm",-1,-1,Now));
        Assert.All(big.Shared,item=>{
            Assert.NotNull(item);
            Assert.Null(item!.Binding);
            Assert.Equal(1,item.Quantity);
        });
        Assert.Equal(HostRemoteStorageOperations.MaxContainerSlots,f.Store.Read().Revision);
        Assert.True(f.Service.SettleShipping(HostRemoteStorageOperations.MainShipping,Guest,
            "farm",-1,-1,Now));
        Assert.Equal(HostRemoteStorageOperations.MaxContainerSlots,f.Store.Read().Revision);
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void HostOnlyBuybackRetirementTerminatesAtMaxContainerCapacity()
    {
        var f=new Fixture((core,save)=>{
            for(int i=0;i<HostRemoteStorageOperations.MaxContainerSlots;i++)
                Fixture.Track(core,save,$"buy{i}",1);
        });
        var big=new FakeContainer(HostRemoteStorageOperations.ShopBuyback,
            "seedshop",-1,-1,HostRemoteStorageOperations.MaxContainerSlots,mutex:false,open:false);
        f.World.Containers.Remove(f.Buyback);
        f.World.Add(big);
        for(int i=0;i<HostRemoteStorageOperations.MaxContainerSlots;i++)
            big.Shared[i]=Fixture.BoundItem($"buy{i}",1);
        Assert.True(f.Service.ExpireBuyback(Guest,"seedshop",-1,-1,Now));
        Assert.All(big.Shared,item=>Assert.Null(item));
        Assert.Equal(HostRemoteStorageOperations.MaxContainerSlots,f.Store.Read().Revision);
        Assert.True(f.Service.ExpireBuyback(Guest,"seedshop",-1,-1,Now));
        Assert.Equal(HostRemoteStorageOperations.MaxContainerSlots,f.Store.Read().Revision);
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void OccupiedContainerMergeNotExecutedRestoresIndependentSlotState()
    {
        var f=new Fixture((core,save)=>{
            Fixture.Track(core,save,"source",2);
            Fixture.Track(core,save,"target",2);
        });
        f.SetBoth(0,Fixture.BoundItem("source",2));
        f.SetContainerSlot(f.Chest,0,Fixture.BoundItem("target",2));
        var original=f.GetContainerSlot(f.Chest,0)!;
        string originalFingerprint=original.Fingerprint;
        string originalStable=original.StableFingerprint;
        var authorized=f.Handle(Fixture.NewId(),f.ContainerDeposit(f.Chest,0,0,1));
        Assert.Equal(RemoteTransactionStatus.Authorized,authorized.Status);
        var merged=f.GetContainerSlot(f.Chest,0)!;
        Assert.Same(original,merged);
        Assert.Equal(3,merged.Quantity);
        Assert.NotEqual(Binding("target"),merged.Binding);
        // 客机本地前态漂移导致明确未执行；Host 独立观察仍为原前态。
        f.GuestStore.Slots[0]!.Quantity=1;
        var execution=HostRemoteStorageExecution.Execute(authorized.Authorization!,Guest,f.GuestStore);
        Assert.False(execution.Applied);
        Assert.False(execution.Uncertain);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Report(authorized.Authorization!,execution));
        var restored=f.GetContainerSlot(f.Chest,0)!;
        Assert.Same(original,restored);
        Assert.Equal(Binding("target"),restored.Binding);
        Assert.Equal(2,restored.Quantity);
        Assert.Equal(originalFingerprint,restored.Fingerprint);
        Assert.Equal(originalStable,restored.StableFingerprint);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(2,f.Find("source")!.Quantity);
        Assert.Equal(2,f.Find("target")!.Quantity);
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void PartialContainerWithdrawNotExecutedRestoresContainerSlot()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"withdraw",3));
        f.SetContainerSlot(f.Chest,0,Fixture.BoundItem("withdraw",3));
        var original=f.GetContainerSlot(f.Chest,0)!;
        string originalFingerprint=original.Fingerprint;
        var authorized=f.Handle(Fixture.NewId(),f.ContainerWithdraw(f.Chest,0,0,1));
        Assert.Equal(RemoteTransactionStatus.Authorized,authorized.Status);
        Assert.Equal(2,f.GetContainerSlot(f.Chest,0)!.Quantity);
        f.GuestStore.Slots[0]=Fixture.BoundItem("withdraw",1);
        var execution=HostRemoteStorageExecution.Execute(authorized.Authorization!,Guest,f.GuestStore);
        Assert.False(execution.Applied);
        Assert.False(execution.Uncertain);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Report(authorized.Authorization!,execution));
        var restored=f.GetContainerSlot(f.Chest,0)!;
        Assert.Same(original,restored);
        Assert.Equal(Binding("withdraw"),restored.Binding);
        Assert.Equal(3,restored.Quantity);
        Assert.Equal(originalFingerprint,restored.Fingerprint);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(3,f.Find("withdraw")!.Quantity);
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void PartialShopPurchaseNotExecutedRestoresStockAndWallet()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"stock",3));
        f.SetContainerSlot(f.Resale,0,Fixture.BoundItem("stock",3));
        var original=f.GetContainerSlot(f.Resale,0)!;
        string originalFingerprint=original.Fingerprint;
        int startWallet=f.World.SharedWallet;
        var authorized=f.Handle(Fixture.NewId(),f.ShopBuy("resale",f.Resale,0,0,1));
        Assert.Equal(RemoteTransactionStatus.Authorized,authorized.Status);
        Assert.Equal(2,f.GetContainerSlot(f.Resale,0)!.Quantity);
        Assert.Equal(startWallet-50,f.World.SharedWallet);
        f.GuestStore.Slots[0]=Fixture.BoundItem("stock",1);
        var execution=HostRemoteStorageExecution.Execute(authorized.Authorization!,Guest,f.GuestStore);
        Assert.False(execution.Applied);
        Assert.False(execution.Uncertain);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Report(authorized.Authorization!,execution));
        var restored=f.GetContainerSlot(f.Resale,0)!;
        Assert.Same(original,restored);
        Assert.Equal(Binding("stock"),restored.Binding);
        Assert.Equal(3,restored.Quantity);
        Assert.Equal(originalFingerprint,restored.Fingerprint);
        Assert.Equal(startWallet,f.World.SharedWallet);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(3,f.Find("stock")!.Quantity);
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void RollbackFailureQuarantinesInsteadOfReturningRejected()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",3));
        f.SetContainerSlot(f.Chest,0,Fixture.BoundItem("mat",3));
        var authorized=f.Handle(Fixture.NewId(),f.ContainerWithdraw(f.Chest,0,0,1));
        Assert.Equal(RemoteTransactionStatus.Authorized,authorized.Status);
        f.GuestStore.Slots[0]=Fixture.BoundItem("mat",1);
        var execution=HostRemoteStorageExecution.Execute(authorized.Authorization!,Guest,f.GuestStore);
        Assert.False(execution.Applied);
        Assert.False(execution.Uncertain);
        f.World.FailRollback=true;
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            f.Report(authorized.Authorization!,execution));
        Assert.Equal(1,f.Quarantined);
        Assert.True(f.Coordinator.HasUnresolvedTransaction);
        Assert.Equal(0L,f.Store.Read().Revision);
        // 补偿无法证明时宿主变更保留并隔离，绝不虚报已恢复为拒绝。
        Assert.Equal(2,f.GetContainerSlot(f.Chest,0)!.Quantity);
        Assert.Equal(3,f.Find("mat")!.Quantity);
    }

    [Fact]
    public void StorageClientResultOperationMismatchAndLateStatusesKeepTerminalState()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"net",1));
        f.SetBoth(0,Fixture.BoundItem("net",1));
        var (host,client)=ConnectStorageChain(f);
        string requestId=Fixture.NewId();
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        var application=client.RequestStorage(requestId,request)!;
        Assert.Null(Receive(host,application));
        NetworkPacket? authorization=null;
        host.Drain(Now,true,true,_=>true,(_,packet)=>authorization=packet);
        Assert.NotNull(authorization);
        var report=client.Receive(authorization!,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        f.SyncGuestToHost();
        var reply=Receive(host,report);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        client.Receive(reply,true,Now);
        Assert.Equal(NetworkStatus.Committed,client.StorageResult(requestId));
        foreach(var stale in new[]{
            reply with {Status=NetworkStatus.Pending.ToString()},
            reply with {Status=NetworkStatus.Rejected.ToString()},
            reply with {Status=NetworkStatus.Quarantined.ToString()},
            reply with {Operation=HostRemoteFieldOperations.Plant,
                Status=NetworkStatus.Rejected.ToString()}})
        {
            client.Receive(stale,true,Now);
            Assert.Equal(NetworkStatus.Committed,client.StorageResult(requestId));
        }
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Null(f.GuestStore.Slots[0]);
        Assert.Equal(Binding("net"),f.GetContainerSlot(f.Chest,0)!.Binding);
    }

    [Fact]
    public void HostMutationMidwayExceptionQuarantinesWithoutFalseRejected()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"mat",2));
        f.SetBoth(0,Fixture.BoundItem("mat",2));
        f.CloseGateOnQuarantine=true;
        f.World.ThrowAfterContainerMutation=true;
        string requestId=Fixture.NewId();
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        var outcome=f.Handle(requestId,request);
        Assert.Equal(RemoteTransactionStatus.Quarantined,outcome.Status);
        Assert.Null(outcome.Authorization);
        Assert.Equal(1,f.Quarantined);
        Assert.True(f.Coordinator.HasUnresolvedTransaction);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.NotNull(f.GetContainerSlot(f.Chest,0));
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            f.Coordinator.LookupManaged(Guest,requestId,request.Operation,
                request.ContentHash()!,Now).Status);
        var query=f.Service.Handle(Guest,requestId,request,Now,queryOnly:true);
        Assert.Equal(RemoteTransactionStatus.Quarantined,query.Status);
        Assert.Null(query.Authorization);
        // 部分商品购买中途异常在扣款前抛出：隔离且不虚报拒绝或重复扣款。
        var g=new Fixture((core,save)=>Fixture.Track(core,save,"stock",3));
        g.SetContainerSlot(g.Resale,0,Fixture.BoundItem("stock",3));
        g.World.ThrowAfterContainerMutation=true;
        int startWallet=g.World.SharedWallet;
        var buy=g.Handle(Fixture.NewId(),g.ShopBuy("resale",g.Resale,0,0,1));
        Assert.Equal(RemoteTransactionStatus.Quarantined,buy.Status);
        Assert.Null(buy.Authorization);
        Assert.Equal(1,g.Quarantined);
        Assert.True(g.Coordinator.HasUnresolvedTransaction);
        Assert.Equal(startWallet,g.World.SharedWallet);
        Assert.Equal(0L,g.Store.Read().Revision);
    }

    [Fact]
    public void StorageQueryTimeoutDoesNotRejectOrConfirmEvidenceAndRetransmitStillWorks()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"net",1));
        f.SetBoth(0,Fixture.BoundItem("net",1));
        var (host,client)=ConnectStorageChain(f);
        string requestId=Fixture.NewId();
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        Assert.Null(Receive(host,client.RequestStorage(requestId,request)!));
        NetworkPacket? authorization=null;
        host.Drain(Now,true,true,_=>true,(_,packet)=>authorization=packet);
        Assert.NotNull(authorization);
        var report=client.Receive(authorization!,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        var query=client.QueryStorage(requestId)!;
        Assert.Null(Receive(host,query));
        var outbox=new List<NetworkPacket>();
        long timedOutAt=Now+HostNetworkSession.QueueMs;
        host.Drain(timedOutAt,true,true,_=>true,(_,packet)=>outbox.Add(packet));
        var timeout=Assert.Single(outbox);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),timeout.Status);
        client.Receive(timeout,true,timedOutAt);
        Assert.Equal(NetworkStatus.Authorized,client.StorageResult(requestId));
        Assert.Equal(RemoteTransactionStatus.Authorized,AuthStatus(f,authorization!));
        Assert.Equal(0L,f.Store.Read().Revision);
        f.SyncGuestToHost();
        host.Disconnect(Guest);
        long reconnect=Now+40000;
        var challenge=Receive(host,client.Tick(reconnect)!,now:reconnect);
        var confirm=client.Receive(challenge,true,reconnect)!;
        var ready=Receive(host,confirm,now:reconnect);
        var probe=client.Receive(ready,true,reconnect)!;
        Assert.Null(Receive(host,probe,now:reconnect));
        host.Drain(reconnect,true,true,_=>true,(_,_)=>{});
        var retransmit=client.NextRetransmission(reconnect)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),retransmit.Status);
        var reply=Receive(host,retransmit,now:reconnect);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(Binding("net"),f.GetContainerSlot(f.Chest,0)!.Binding);
    }

    [Fact]
    public void StorageWrongDigestQueryReturnsConflictWithoutChangingTransactionState()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"net",1));
        f.SetBoth(0,Fixture.BoundItem("net",1));
        var (host,client)=ConnectStorageChain(f);
        string requestId=Fixture.NewId();
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        Assert.Null(Receive(host,client.RequestStorage(requestId,request)!));
        NetworkPacket? authorization=null;
        host.Drain(Now,true,true,_=>true,(_,packet)=>authorization=packet);
        Assert.NotNull(authorization);
        var changed=request with {Location="town",TileX=1,TileY=1};
        var query=client.QueryStorage(requestId)! with {Payload=changed.Encode()!};
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(query),out var decoded,true));
        Assert.Null(Receive(host,decoded!,now:Now));
        var outbox=new List<NetworkPacket>();
        host.Drain(Now,true,true,_=>true,(_,packet)=>outbox.Add(packet));
        var reply=Assert.Single(outbox);
        Assert.Equal(NetworkStatus.Conflict.ToString(),reply.Status);
        Assert.Equal(RemoteTransactionStatus.Authorized,AuthStatus(f,authorization!));
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    private static RemoteTransactionStatus AuthStatus(Fixture f,NetworkPacket authorization)
    {
        var decoded=HostStorageAuthorization.Decode(authorization.Payload)!;
        return f.Coordinator.StatusOf(decoded.TransactionId)??RemoteTransactionStatus.Rejected;
    }

    private static NetworkPacket ReconnectStorageClient(HostNetworkSession host,HostNetworkClient client,long now)
    {
        host.Disconnect(Guest);
        var challenge=Receive(host,client.Tick(now)!,now:now);
        var confirm=client.Receive(challenge,true,now)!;
        var ready=Receive(host,confirm,now:now);
        var probe=client.Receive(ready,true,now)!;
        Assert.Null(Receive(host,probe,now:now));
        host.Drain(now,true,true,_=>true,(_,_)=>{});
        return ready;
    }

    [Fact]
    public void StorageQueryMissBeforeRequestDoesNotBlockLaterAuthorizationAndCommit()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"net",1));
        f.SetBoth(0,Fixture.BoundItem("net",1));
        var (host,client)=ConnectStorageChain(f);
        string requestId=Fixture.NewId();
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        var pending=client.RequestStorage(requestId,request)!;
        Assert.Equal("request",pending.Kind);
        Assert.Null(Receive(host,client.QueryStorage(requestId)!));
        var outbox=new List<NetworkPacket>();
        host.Drain(Now,true,true,_=>true,(_,p)=>outbox.Add(p));
        var miss=Assert.Single(outbox);
        Assert.Equal("result",miss.Kind);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),miss.Status);
        client.Receive(miss,true,Now);
        Assert.Null(client.StorageResult(requestId));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.False(f.Coordinator.HasOpenTransaction);
        Assert.Null(f.GetContainerSlot(f.Chest,0));
        // 原始申请随后抵达并正常授权执行提交。
        Assert.Null(Receive(host,client.RequestStorage(requestId,request)!));
        outbox.Clear();
        host.Drain(Now,true,true,_=>true,(_,p)=>outbox.Add(p));
        var authorization=Assert.Single(outbox);
        Assert.Equal("authorization",authorization.Kind);
        var report=client.Receive(authorization,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        f.SyncGuestToHost();
        var reply=Receive(host,report);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(Binding("net"),f.GetContainerSlot(f.Chest,0)!.Binding);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void LateStorageQueryMissDoesNotOverwriteAuthorizedOrConfirmEvidence()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"net",1));
        f.SetBoth(0,Fixture.BoundItem("net",1));
        var (host,client)=ConnectStorageChain(f);
        string requestId=Fixture.NewId();
        var request=f.ContainerDeposit(f.Chest,0,0,1);
        var pending=client.RequestStorage(requestId,request)!;
        Assert.Null(Receive(host,client.QueryStorage(requestId)!));
        var outbox=new List<NetworkPacket>();
        host.Drain(Now,true,true,_=>true,(_,p)=>outbox.Add(p));
        var miss=Assert.Single(outbox);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),miss.Status);
        outbox.Clear();
        Assert.Null(Receive(host,pending));
        host.Drain(Now,true,true,_=>true,(_,p)=>outbox.Add(p));
        var authorization=Assert.Single(outbox);
        var report=client.Receive(authorization,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        client.Receive(miss,true,Now);
        Assert.Equal(NetworkStatus.Authorized,client.StorageResult(requestId));
        long reconnect=Now+40000;
        ReconnectStorageClient(host,client,reconnect);
        var retransmit=client.NextRetransmission(reconnect)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),retransmit.Status);
        Assert.Equal(report.RequestId,retransmit.RequestId);
        f.SyncGuestToHost();
        var reply=Receive(host,retransmit,now:reconnect);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(Binding("net"),f.GetContainerSlot(f.Chest,0)!.Binding);
    }
}
