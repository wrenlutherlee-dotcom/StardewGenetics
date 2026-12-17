using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>
/// A3.4 多人普通田间生命周期：覆盖始祖登记、种植、Grab/镰刀收获、多产量、再生、花色、
/// 授粉子代、普通副产物、工具/枯死移除、地面全量拾取/明确销毁、竞争/幂等/隔离/查询与门禁边界。
/// 不证明真实 SMAPI 双机、NetFields 同步或保存持久化。
/// </summary>
public sealed class HostRemoteFieldTransactionTests
{
    private const string Adapter="stardew.inventory";
    private const string SaveId="save";
    private const string BindingKey="StardewGenetics.Host/material";
    private const long Guest=2, Now=100;
    private static readonly GeneticHandshake Handshake=new(1,"stardew:42","runtime");
    private static readonly byte[] Secret=Enumerable.Repeat((byte)9,32).ToArray();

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
        internal string MaterialId="";
        internal string Binding="";
        internal int Quantity=1;
        internal string QualifiedItemId="(O)400";
        internal string ItemId="400";
        internal int Category;
        internal int Quality;
        internal uint? PackedColor;
        internal string Fingerprint="";
        internal string StableFingerprint="";
    }

    private sealed class FakeGuestGround
    {
        internal string Location="farm";
        internal FakeItem Item=new();
        internal bool Cleared;
    }

    private sealed class FakePlantSite
    {
        internal bool LocationLoaded=true,Exists=true,IsHoeDirt=true,HasCrop;
        internal string DirtFingerprint=new string('d',64);
        internal string? MaterialId;
        internal string? Binding;
        internal string? SeedItemId;
    }

    private sealed class FakeCrop
    {
        internal string Location="farm";
        internal int TileX=2,TileY=3;
        internal string MaterialId="plant";
        internal long Cycle;
        internal string Fingerprint="";
        internal bool Dead,Regrows,IsFlower,ScytheCrop,Removed,RegrowApplied;
        internal int RegrowDays=0,OutputQuantity=1,OutputQuality,MaxStack=999;
        internal string? OrdinarySideProductId;
        internal string SeedPlantObjectId="472";
        internal string HarvestObjectId="(O)400";
        internal string SpeciesId="pack.plant";
    }

    private sealed class FakeWorld : IHostRemoteFieldWorld
    {
        private readonly Fixture fixture;
        internal readonly Dictionary<(string X,int Y,int Z),FakePlantSite> Sites=new();
        internal readonly Dictionary<(string X,int Y,int Z),FakeCrop> Crops=new();
        internal readonly List<FakeGround> Grounds=new();
        internal readonly HashSet<InventoryAddress> UnavailableGroundSlots=new();
        internal bool FailApplyRejected,FailApplyRecovery,FailVerifyAfter,FailRollback;

        internal FakeWorld(Fixture fixture)=>this.fixture=fixture;

        public RemoteFieldPlayerSnapshot? ObservePlayer(long actor)
        {
            if(actor!=Guest||!fixture.GuestSessionValid)return null;
            var slots=new List<RemoteFieldSlotObservation>();
            for(int i=0;i<Fixture.Capacity;i++)
            {
                var item=fixture.HostObserved[i];
                slots.Add(item==null
                    ?new(i,null,0,null,null,null,null,0,null)
                    :new(i,item.Binding,item.Quantity,item.Fingerprint,item.StableFingerprint,
                        item.QualifiedItemId,item.ItemId,item.Category,item.PackedColor));
            }
            return new(Guest,true,fixture.GuestLocation,fixture.GuestTileX,fixture.GuestTileY,
                fixture.GuestToolId,fixture.GuestScythe,fixture.GuestDestructive,
                Array.AsReadOnly(slots.ToArray()));
        }

        public RemoteFieldPlantSiteSnapshot? ObservePlantSite(string location,int tileX,int tileY)
        {
            if(!Sites.TryGetValue((location,tileX,tileY),out var site))
                return new(true,location,tileX,tileY,false,false,false,false,null);
            return new(true,location,tileX,tileY,site.LocationLoaded,site.Exists,site.IsHoeDirt,
                site.HasCrop,site.DirtFingerprint,site);
        }

        public RemoteFieldCropSnapshot? ObserveCrop(long actor,string location,int tileX,int tileY,
            bool forcedScythe=false)
        {
            if(!Crops.TryGetValue((location,tileX,tileY),out var crop))return null;
            return new(true,location,tileX,tileY,true,true,true,!crop.Removed,
                Binding(crop.MaterialId),crop.Fingerprint,crop.SeedPlantObjectId,crop.SpeciesId,
                crop.HarvestObjectId,crop.Cycle,crop.Dead,!crop.Removed,crop.Regrows,crop.RegrowDays,
                crop.IsFlower,crop.ScytheCrop,crop.OutputQuantity,crop.OutputQuality,crop.MaxStack,
                crop.OrdinarySideProductId,crop);
        }

        public RemoteFieldGroundSnapshot? ObserveGround(string location,string materialId)
        {
            FakeGround? match=null;
            foreach(var ground in Grounds)
            {
                if(ground.Location!=location)continue;
                if(!MaterialBindingCodec.TryDecode(ground.Binding,out var binding)||binding==null||
                    binding.SaveId!=SaveId||binding.MaterialId!=materialId)continue;
                if(match!=null)return null;
                match=ground;
            }
            if(match==null)return null;
            return new(true,location,materialId,match.Binding,match.Quantity,match.Fingerprint,
                match.StableFingerprint,match.QualifiedItemId,match.ItemId,match.Category,
                match.PackedColor,false,match);

        }

        public bool GroundSlotAvailable(InventoryAddress address)
        {
            if(UnavailableGroundSlots.Contains(address))return false;
            if(HostGroundSlotAddress.TryParse(address,out var location,out var materialId))
            {
                foreach(var ground in Grounds)
                {
                    if(ground.Location!=location)continue;
                    if(MaterialBindingCodec.TryDecode(ground.Binding,out var binding)&&binding!=null&&
                        binding.SaveId==SaveId&&binding.MaterialId==materialId)return false;
                }
            }
            return true;
        }

        public bool EnsureHarvestCycle(long actor,RemoteFieldCropSnapshot crop)=>true;

        public IRemoteFieldDriver CreateDriver(RemoteFieldMutationPlan plan)=>new FakeDriver(this,plan);

        internal FakeGround AddGround(string location,string materialId,int quantity,
            string qualifiedItemId="(O)400",uint? packedColor=null)
        {
            string binding=Binding(materialId);
            var item=new FakeItem
            {
                Binding=binding,Quantity=quantity,QualifiedItemId=qualifiedItemId,
                ItemId=qualifiedItemId.StartsWith("(O)")?qualifiedItemId[3..]:qualifiedItemId,
                PackedColor=packedColor
            };
            var ground=new FakeGround
            {
                Location=location,MaterialId=materialId,Binding=binding,Quantity=quantity,
                QualifiedItemId=item.QualifiedItemId,ItemId=item.ItemId,
                Category=item.Category,PackedColor=packedColor,
                Fingerprint=item.Fingerprint,StableFingerprint=item.StableFingerprint
            };
            Grounds.Add(ground);
            return ground;
        }
    }

    private sealed class FakeDriver : IRemoteFieldDriver
    {
        private readonly FakeWorld world;
        private readonly RemoteFieldMutationPlan plan;
        private bool applied;
        private FakePlantSite? siteSnapshot;
        private FakeCrop? cropSnapshot;
        private readonly List<FakeGround> addedGrounds=new();
        private FakeGround? removedGround;
        private int removedGroundIndex=-1;
        private bool cropRemoved,cropRegrown;

        internal FakeDriver(FakeWorld world,RemoteFieldMutationPlan plan)
        {this.world=world;this.plan=plan;}

        public RemoteFieldMutationStatus ApplyHostField()
        {
            if(world.FailApplyRejected)return RemoteFieldMutationStatus.Rejected;
            if(world.FailApplyRecovery)return RemoteFieldMutationStatus.RecoveryRequired;
            return plan.Operation switch
            {
                HostRemoteFieldOperations.Plant=>ApplyPlant(),
                HostRemoteFieldOperations.Harvest=>ApplyHarvest(),
                HostRemoteFieldOperations.Remove=>ApplyRemove(),
                HostRemoteFieldOperations.GroundPickup=>ApplyGround(),
                HostRemoteFieldOperations.GroundDestroy=>ApplyGround(),
                _=>RemoteFieldMutationStatus.Rejected
            };
        }

        private RemoteFieldMutationStatus ApplyPlant()
        {
            if(plan.Site?.WorldToken is not FakePlantSite site||site.HasCrop)return RemoteFieldMutationStatus.Rejected;
            siteSnapshot=new FakePlantSite
            {
                LocationLoaded=site.LocationLoaded,Exists=site.Exists,IsHoeDirt=site.IsHoeDirt,
                HasCrop=site.HasCrop,DirtFingerprint=site.DirtFingerprint,
                MaterialId=site.MaterialId,Binding=site.Binding,SeedItemId=site.SeedItemId
            };
            site.HasCrop=true;site.MaterialId=plan.MaterialId;
            site.Binding=Binding(plan.MaterialId!);site.SeedItemId=plan.SeedItemId;
            applied=true;
            return RemoteFieldMutationStatus.Applied;
        }

        private RemoteFieldMutationStatus ApplyHarvest()
        {
            if(plan.Crop?.WorldToken is not FakeCrop crop||crop.Removed||crop.Fingerprint!=plan.Crop.CropFingerprint)
                return RemoteFieldMutationStatus.Rejected;
            cropSnapshot=new FakeCrop
            {
                Location=crop.Location,TileX=crop.TileX,TileY=crop.TileY,MaterialId=crop.MaterialId,
                Cycle=crop.Cycle,Fingerprint=crop.Fingerprint,Dead=crop.Dead,Regrows=crop.Regrows,
                IsFlower=crop.IsFlower,ScytheCrop=crop.ScytheCrop,Removed=crop.Removed,
                RegrowApplied=crop.RegrowApplied,RegrowDays=crop.RegrowDays,
                OutputQuantity=crop.OutputQuantity,OutputQuality=crop.OutputQuality,MaxStack=crop.MaxStack,
                OrdinarySideProductId=crop.OrdinarySideProductId,SeedPlantObjectId=crop.SeedPlantObjectId,
                HarvestObjectId=crop.HarvestObjectId,SpeciesId=crop.SpeciesId
            };
            foreach(var output in plan.GroundOutputs)
            {
                string binding=Binding(output.MaterialId);
                var item=new FakeItem
                {
                    Binding=binding,Quantity=output.Quantity,Quality=output.Quality,
                    QualifiedItemId=output.QualifiedItemId,
                    ItemId=output.QualifiedItemId.StartsWith("(O)")?output.QualifiedItemId[3..]:output.QualifiedItemId,
                    PackedColor=output.PackedColor
                };
                var ground=new FakeGround
                {
                    Location=plan.Location,MaterialId=output.MaterialId,Binding=binding,
                    Quantity=output.Quantity,QualifiedItemId=output.QualifiedItemId,
                    ItemId=item.ItemId,Category=item.Category,Quality=item.Quality,PackedColor=output.PackedColor,
                    Fingerprint=item.Fingerprint,StableFingerprint=item.StableFingerprint
                };
                world.Grounds.Add(ground);addedGrounds.Add(ground);
            }
            if(plan.OrdinaryOutput is { } ordinary)
            {
                var item=new FakeItem
                {
                    Quantity=ordinary.Quantity,QualifiedItemId=ordinary.QualifiedItemId,
                    ItemId=ordinary.QualifiedItemId.StartsWith("(O)")?ordinary.QualifiedItemId[3..]:ordinary.QualifiedItemId
                };
                var ground=new FakeGround
                {
                    Location=plan.Location,MaterialId="",Binding="",Quantity=ordinary.Quantity,
                    QualifiedItemId=ordinary.QualifiedItemId,ItemId=item.ItemId,
                    Fingerprint=item.Fingerprint,StableFingerprint=item.StableFingerprint
                };
                world.Grounds.Add(ground);addedGrounds.Add(ground);
            }
            if(plan.Regrows) { cropRemoved=false; cropRegrown=true; crop.RegrowApplied=true; }
            else { crop.Removed=true; cropRemoved=true; }
            applied=true;
            return RemoteFieldMutationStatus.Applied;
        }

        private RemoteFieldMutationStatus ApplyRemove()
        {
            if(plan.Crop?.WorldToken is not FakeCrop crop||crop.Removed||crop.Fingerprint!=plan.Crop.CropFingerprint)
                return RemoteFieldMutationStatus.Rejected;
            cropSnapshot=new FakeCrop { Removed=crop.Removed,RegrowApplied=crop.RegrowApplied,Fingerprint=crop.Fingerprint };
            crop.Removed=true;cropRemoved=true;applied=true;
            return RemoteFieldMutationStatus.Applied;
        }

        private RemoteFieldMutationStatus ApplyGround()
        {
            if(plan.Ground?.WorldToken is not FakeGround ground||
                !world.Grounds.Contains(ground))return RemoteFieldMutationStatus.Rejected;
            removedGroundIndex=world.Grounds.IndexOf(ground);
            world.Grounds.RemoveAt(removedGroundIndex);
            removedGround=ground;applied=true;
            return RemoteFieldMutationStatus.Applied;
        }

        public bool VerifyHostAfter()
        {
            if(!applied||world.FailVerifyAfter)return false;
            return plan.Operation switch
            {
                HostRemoteFieldOperations.Plant=>siteSnapshot!=null&&
                    ((plan.Site?.WorldToken) is FakePlantSite site&&site.HasCrop&&
                        site.MaterialId==plan.MaterialId),
                HostRemoteFieldOperations.Harvest=>cropSnapshot!=null&&
                    addedGrounds.All(world.Grounds.Contains)&&
                    (plan.Regrows
                        ?((plan.Crop?.WorldToken) is FakeCrop crop&&crop.RegrowApplied&&!crop.Removed)
                        :((plan.Crop?.WorldToken) is FakeCrop removed&&removed.Removed)),
                HostRemoteFieldOperations.Remove=>(plan.Crop?.WorldToken) is FakeCrop remove&&remove.Removed,
                HostRemoteFieldOperations.GroundPickup or HostRemoteFieldOperations.GroundDestroy=>
                    removedGround!=null&&!world.Grounds.Contains(removedGround),
                _=>false
            };
        }

        public bool TryRollbackHost()
        {
            if(!applied)return true;
            if(world.FailRollback)return false;
            switch(plan.Operation)
            {
                case HostRemoteFieldOperations.Plant:
                    if(siteSnapshot==null||plan.Site?.WorldToken is not FakePlantSite site)return false;
                    site.HasCrop=siteSnapshot.HasCrop;site.MaterialId=siteSnapshot.MaterialId;
                    site.Binding=siteSnapshot.Binding;site.SeedItemId=siteSnapshot.SeedItemId;
                    break;
                case HostRemoteFieldOperations.Harvest:
                    foreach(var ground in addedGrounds)world.Grounds.Remove(ground);
                    addedGrounds.Clear();
                    if(plan.Crop?.WorldToken is FakeCrop crop&&cropSnapshot!=null)
                    {
                        if(cropRemoved){crop.Removed=false;cropRegrown=false;crop.RegrowApplied=cropSnapshot.RegrowApplied;}
                        if(cropRegrown){crop.RegrowApplied=cropSnapshot.RegrowApplied;}
                    }
                    break;
                case HostRemoteFieldOperations.Remove:
                    if(plan.Crop?.WorldToken is FakeCrop remove&&cropSnapshot!=null)
                        remove.Removed=cropSnapshot.Removed;
                    break;
                case HostRemoteFieldOperations.GroundPickup:
                case HostRemoteFieldOperations.GroundDestroy:
                    if(removedGround!=null&&!world.Grounds.Contains(removedGround))
                        world.Grounds.Insert(Math.Min(Math.Max(removedGroundIndex,0),world.Grounds.Count),removedGround);
                    break;
                default:return false;
            }
            applied=false;
            return true;
        }

        public bool Complete()=>true;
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

    private sealed class FakeGuestStore : IRemoteFieldInventoryStore<FakeItem>
    {
        private readonly Fixture fixture;
        internal readonly FakeItem?[] Slots=new FakeItem?[Fixture.Capacity];
        internal readonly List<FakeGuestGround> Grounds=new();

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

        public object? LocateGround(string location,string binding,int quantity,string fingerprint)
        {
            FakeGuestGround? match=null;
            foreach(var ground in Grounds)
            {
                if(ground.Cleared||ground.Location!=location||ground.Item.Binding!=binding||
                    ground.Item.Quantity!=quantity||ground.Item.Fingerprint!=fingerprint)continue;
                if(match!=null)return null;
                match=ground;
            }
            return match;
        }

        public FakeItem? ReadGround(object token)
            =>token is FakeGuestGround ground&&!ground.Cleared?ground.Item:null;

        public bool ClearGround(object token)
        {
            if(token is not FakeGuestGround ground||ground.Cleared)return false;
            ground.Cleared=true;
            return true;
        }

        public void AttachGround(object token,FakeItem item)
        {
            if(token is not FakeGuestGround ground)throw new InvalidOperationException("Unknown ground token.");
            ground.Cleared=false;ground.Item=item;
        }
    }

    private sealed class ColorHandler : ITraitEffectHandler
    {
        public string EffectId=>"pack.color";
        public IReadOnlyList<TraitEffectIntent> Plan(TraitEffectContext context)=>
            new[]{new TraitEffectIntent(EffectId,FlowerColorSelection.Action,context.SubjectId,
                JsonSerializer.Serialize(context.Effect.DiscreteValues.Single()))};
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
        internal readonly HostRemoteTransactionCoordinator Coordinator;
        internal readonly HostRemoteFieldService Service;
        internal int Quarantined;
        internal bool GateOpen=true,GuestSessionValid=true;
        internal string GuestLocation="farm";
        internal int GuestTileX=2,GuestTileY=3;
        internal string? GuestToolId="";
        internal bool GuestScythe,GuestDestructive;

        internal Fixture(Action<GeneticsCore,CoreSaveState>? setup=null,DevelopmentRule? development=null)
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
            Assert.Empty(Core.ReproductionRules.Register(new("pack.cross","pack.plant",
                ReproductionMode.CrossFertilization,TransferMode.Pollination,Array.Empty<string>())));
            Assert.True(Core.Development.Register(development??new("pack.plant",2,4,2,4,new[]{"Color"},
                Array.Empty<string>(),Array.Empty<string>())));
            Assert.True(Core.Phenotypes.Register(new("pack.color",EffectAggregation.DiscreteSet)));
            Assert.True(Core.Traits.Register(new TraitRule("pack.red",schema,"pack.color",
                new[]{new AlleleCondition("Color","A",1)},0,DiscreteValue:"#FF0000")));
            Assert.True(Core.Traits.Register(new TraitRule("pack.blue",schema,"pack.color",
                new[]{new AlleleCondition("Color","A",0,0)},0,DiscreteValue:"#0000FF")));
            Assert.True(Core.Effects.Register(new("pack.color",EffectValueKind.Discrete,
                new[]{FlowerColorSelection.Trigger})));
            Assert.True(Core.EffectHandlers.Register(new ColorHandler()));
            Core.FreezeRules();
            Save=Core.CreateSave(SaveId);
            setup?.Invoke(Core,Save);
            Backing=new InMemoryCoreTransactionStore(Save.Export(0));
            Store=new FaultingStore(Backing);
            World=new FakeWorld(this);
            GuestStore=new FakeGuestStore(this);
            Coordinator=new HostRemoteTransactionCoordinator(Store,Restore,Adapter,SaveId,
                _=>HostSlots(),Find,()=>Quarantined++,
                canOperate:()=>GateOpen);
            Service=new HostRemoteFieldService(Core,Store,Restore,
                id=>Find(id),Adapter,SaveId,
                ()=>new GeneticTime("game",1000+Store.Read().Revision),
                Coordinator,World,Secret);
        }

        internal static void Track(GeneticsCore core,CoreSaveState save,string id,int quantity=1,
            params string[] alleles)
        {
            var record=core.InitialMaterials.Create("pack.plant");
            if(alleles.Length>0)
                record=record with {Material=record.Material with {
                    Genes=new Dictionary<string,IReadOnlyList<string>>{["Color"]=alleles}}};
            save.Lifecycle.Track(record,id,quantity,new GeneticTime("game",1),"create-"+id);
        }

        internal CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>Core.TryRestoreSave(SaveId,snapshot,out var state)?state:null;

        internal TrackedMaterial? Find(string id)=>Restore(Store.Read())?.Lifecycle.Find(id);

        internal IReadOnlyList<RemoteSlotExpectation> HostSlots()
            =>Enumerable.Range(0,Capacity).Select(i=>Expectation(HostObserved[i],i)).ToArray();

        internal IReadOnlyList<RemoteSlotExpectation> GuestSlots()
            =>Enumerable.Range(0,Capacity).Select(i=>Expectation(GuestStore.Slots[i],i)).ToArray();

        internal static RemoteSlotExpectation Expectation(FakeItem? item,int index)
            =>item==null?new(index,null,0,null,null)
                :new(index,item.Binding,item.Quantity,item.Fingerprint,item.StableFingerprint);

        internal static FakeItem SeedItem(string? materialId,int quantity)
            =>new()
            {
                Binding=materialId==null?null:Binding(materialId),Quantity=quantity,
                QualifiedItemId="(O)472",ItemId="472",Category=-74
            };

        internal void SetHostSlot(int index,FakeItem? item)=>HostObserved[index]=item?.Clone();
        internal void SetGuestSlot(int index,FakeItem? item)=>GuestStore.Slots[index]=item;

        internal void SetBoth(int index,FakeItem? item)
        {
            SetHostSlot(index,item);
            SetGuestSlot(index,item?.Clone());
        }

        internal void SyncGuestToHost()
        {
            for(int i=0;i<Capacity;i++)
                HostObserved[i]=GuestStore.Slots[i]?.Clone();
        }

        internal void AddSite(string location,int x,int y,bool hasCrop=false,bool loaded=true,
            string? dirt=null)
            =>World.Sites[(location,x,y)]=new FakePlantSite
            {
                LocationLoaded=loaded,Exists=loaded,IsHoeDirt=true,HasCrop=hasCrop,
                DirtFingerprint=dirt??new string('d',64)
            };

        internal FakeCrop AddCrop(string location,int x,int y,string materialId,long cycle=0,
            Action<FakeCrop>? configure=null)
        {
            var crop=new FakeCrop
            {
                Location=location,TileX=x,TileY=y,MaterialId=materialId,Cycle=cycle
            };
            configure?.Invoke(crop);
            crop.Fingerprint=CropFingerprint(location,x,y,materialId,cycle,crop.Dead);
            World.Crops[(location,x,y)]=crop;
            SetGuestLocation(location,x,y);
            return crop;
        }

        internal static string CropFingerprint(string location,int x,int y,string materialId,long cycle,bool dead)
            =>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                $"{location}|{x}|{y}|{materialId}|{cycle}|{dead}")));

        internal void SetGuestLocation(string location,int x,int y)
        {
            GuestLocation=location;GuestTileX=x;GuestTileY=y;
        }

        internal void AddGround(string location,string materialId,int quantity,string qualifiedItemId="(O)400")
        {
            var host=World.AddGround(location,materialId,quantity,qualifiedItemId);
            var item=new FakeItem
            {
                Binding=host.Binding,Quantity=host.Quantity,QualifiedItemId=host.QualifiedItemId,
                ItemId=host.ItemId,PackedColor=host.PackedColor
            };
            GuestStore.Grounds.Add(new FakeGuestGround {Location=location,Item=item});
        }

        internal void PrepareMaturity(string materialId,long cycle)
        {
            var preparation=new MaturityPreparation(Store,Restore,Core.Mutations,
                new CalculationRandom(Secret));
            var result=preparation.Prepare(materialId,cycle,Core.EffectiveRuleFingerprint!,
                Store.Read().Revision,"stardew.maturity",new GeneticTime("game",5),1.0,out var prepared);
            if(result.Status==TransactionStatus.Prepared&&prepared!=null)
                Assert.Equal(TransactionStatus.Committed,new CoreTransactions(Store,Restore).Commit(prepared).Status);
        }

        internal void PrepareOffspring(string materialId,long cycle,string donorId)
        {
            var transfer=new PollinationPreparation(Store,Restore);
            var donor=Find(donorId)!.Record;
            var candidates=new[]{new PollenCandidate(new ReproductionParent(donorId,donor),1)};
            var result=transfer.Prepare(materialId,cycle,"pack.cross",Store.Read().Revision,
                candidates,10,20,out var prepared);
            Assert.Equal(TransactionStatus.Prepared,result.Status);
            Assert.Equal(TransactionStatus.Committed,transfer.Commit(prepared!).Status);
            var fertilize=new PollinationFertilizationPreparation(Store,Restore);
            Assert.Equal(TransactionStatus.Prepared,
                fertilize.Prepare(materialId,cycle,Store.Read().Revision,11,out var fusion).Status);
            Assert.Equal(TransactionStatus.Committed,fertilize.Commit(fusion!).Status);
            Assert.True(PollinationOffspringReceipt.TryRead(Store,materialId,cycle,out var outcome));
            Assert.Equal(ReproductionStatus.Formed,outcome!.Status);
        }

        internal HostFieldRequestOutcome Handle(string requestId,RemoteFieldRequest request,long now=Now)
            =>Service.Handle(Guest,requestId,request,now);

        internal (HostFieldRequestOutcome Outcome,RemoteExecutionOutcome? Execution,
            RemoteTransactionStatus? Status) Run(string requestId,RemoteFieldRequest request,
            bool executeGuest=true,bool sync=true,long now=Now)
        {
            var outcome=Handle(requestId,request,now);
            if(outcome.Authorization==null)return (outcome,null,outcome.Status);
            RemoteExecutionOutcome? execution=null;
            if(executeGuest)execution=HostRemoteFieldExecution.Execute(outcome.Authorization,Guest,GuestStore);
            RemoteTransactionStatus? status=null;
            if(execution!=null)
            {
                if(sync)SyncGuestToHost();
                status=Report(outcome.Authorization,execution,now);
            }
            return (outcome,execution,status);
        }

        internal RemoteTransactionStatus Report(HostFieldAuthorization authorization,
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

        internal RemoteFieldRequest PlantRequest(int slot,string materialId,int quantity,string location="farm",
            int x=3,int y=4)
        {
            var item=HostObserved[slot]??GuestStore.Slots[slot]!;
            return new(HostRemoteFieldOperations.Plant,slot,Binding(materialId),quantity,item.Fingerprint,
                location,x,y,-1,"","");
        }

        internal RemoteFieldRequest HarvestRequest(FakeCrop crop,string mode="grab",string toolId="")
            =>new(HostRemoteFieldOperations.Harvest,-1,Binding(crop.MaterialId),1,crop.Fingerprint,
                crop.Location,crop.TileX,crop.TileY,-1,mode,toolId);

        internal RemoteFieldRequest RemoveRequest(FakeCrop crop,string mode,string toolId)
            =>new(HostRemoteFieldOperations.Remove,-1,Binding(crop.MaterialId),1,crop.Fingerprint,
                crop.Location,crop.TileX,crop.TileY,-1,mode,toolId);

        internal RemoteFieldRequest GroundRequest(string operation,string location,string materialId,int quantity,
            string fingerprint,int targetIndex=-1)
            =>new(operation,-1,Binding(materialId),quantity,fingerprint,location,-1,-1,targetIndex,"","");

        internal static string NewId()=>Guid.NewGuid().ToString("N");
    }

    private static (HostNetworkSession Host,HostNetworkClient Client) ConnectFieldChain(Fixture fixture,
        bool clientExecutor=true)
    {
        Func<HostInventoryAuthorization,IReadOnlyList<RemoteSlotExpectation>,RemoteExecutionOutcome?>? splitExec=null;
        Func<HostFieldAuthorization,IReadOnlyList<RemoteSlotExpectation>,RemoteExecutionOutcome?>? fieldExec=
            clientExecutor?(authorization,_)=>HostRemoteFieldExecution.Execute(authorization,Guest,fixture.GuestStore):null;
        var host=new HostNetworkSession(Handshake,field:(sender,p)=>fixture.Service.HandlePacket(sender,p,Now),
            execute:(sender,p)=>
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
            });
        var client=new HostNetworkClient(Handshake,Guest,true,
            indices=>indices.Select(i=>Fixture.Expectation(fixture.GuestStore.Slots[i],i)).ToArray(),
            splitExec,fieldExec);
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
    public void FounderRegistrationBindsMappedSeedOnceThroughOwnedExecutionAndCoreCommit()
    {
        var f=new Fixture();
        f.SetBoth(0,Fixture.SeedItem(null,3));
        string requestId=Fixture.NewId();
        var request=new RemoteFieldRequest(HostRemoteFieldOperations.FounderRegister,0,"",3,
            f.HostObserved[0]!.Fingerprint,"",-1,-1,-1,"","");
        Assert.Equal(RemoteTransactionStatus.Authorized,f.Handle(requestId,request).Status);
        var (outcome,execution,status)=f.Run(requestId,request);
        Assert.Equal(RemoteTransactionStatus.Authorized,outcome.Status);
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.True(execution!.Applied);
        Assert.Equal(outcome.Authorization!.After[0].Binding,f.GuestStore.Slots[0]!.Binding);
        Assert.Equal(3,f.GuestStore.Slots[0]!.Quantity);
        string materialId=MaterialBindingCodec.TryDecode(f.GuestStore.Slots[0]!.Binding,out var binding)&&binding!=null
            ?binding.MaterialId:"";
        var material=f.Find(materialId);
        Assert.NotNull(material);
        Assert.Equal("core.active",material!.State);
        Assert.Equal(3,material.Quantity);
        long revision=f.Store.Read().Revision;
        // 已绑定材料不得重复登记，且不会产生新 Core 修订。
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Handle(Fixture.NewId(),request with {SourceFingerprint=f.HostObserved[0]!.Fingerprint,
                SourceQuantity=f.HostObserved[0]!.Quantity}).Status);
        Assert.Equal(revision,f.Store.Read().Revision);
    }

    [Fact]
    public void FounderRejectsUnmappedItemsAndSlotReplacementBeforeExecution()
    {
        var f=new Fixture();
        f.SetBoth(0,new FakeItem {Quantity=1,QualifiedItemId="(O)999",ItemId="999",Category=0});
        var item=f.HostObserved[0]!;
        var invalid=new RemoteFieldRequest(HostRemoteFieldOperations.FounderRegister,0,"",1,
            item.Fingerprint,"",-1,-1,-1,"","");
        Assert.Equal(RemoteTransactionStatus.Rejected,f.Handle(Fixture.NewId(),invalid).Status);
        Assert.Equal(0L,f.Store.Read().Revision);

        f.SetBoth(0,Fixture.SeedItem(null,2));
        var request=new RemoteFieldRequest(HostRemoteFieldOperations.FounderRegister,0,"",2,
            f.HostObserved[0]!.Fingerprint,"",-1,-1,-1,"","");
        var authorization=f.Handle(Fixture.NewId(),request).Authorization!;
        // 授权后槽内材料被替换：客机核对前态失败，绝不改写新材料。
        f.GuestStore.Slots[0]=Fixture.SeedItem(null,1);
        var outcome=HostRemoteFieldExecution.Execute(authorization,Guest,f.GuestStore);
        Assert.False(outcome.Applied);
        Assert.Null(f.GuestStore.Slots[0]!.Binding);
    }

    [Fact]
    public void SingleSeedPlantingTransfersMaterialIdentityAndCommitsOnce()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var request=f.PlantRequest(0,"seed",1);
        var (outcome,execution,status)=f.Run(Fixture.NewId(),request);
        Assert.Equal(RemoteTransactionStatus.Authorized,outcome.Status);
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.True(execution!.Applied);
        Assert.Null(f.GuestStore.Slots[0]);
        var site=f.World.Sites[("farm",3,4)];
        Assert.True(site.HasCrop);
        Assert.Equal("seed",site.MaterialId);
        Assert.Equal(1,f.Find("seed")!.Quantity);
        Assert.Equal("core.active",f.Find("seed")!.State);
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void PlantRejectsNonViableSeedBeforeAuthorizationOrGuestConsumption()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1),
            new DevelopmentRule("pack.plant",3,3,3,3,new[]{"Color"},
                Array.Empty<string>(),Array.Empty<string>()));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var outcome=f.Handle(Fixture.NewId(),f.PlantRequest(0,"seed",1));
        Assert.Equal(RemoteTransactionStatus.Rejected,outcome.Status);
        Assert.Null(outcome.Authorization);
        Assert.Equal(1,f.GuestStore.Slots[0]!.Quantity);
        Assert.False(f.World.Sites[("farm",3,4)].HasCrop);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal("core.active",f.Find("seed")!.State);
    }

    [Fact]
    public void MultiSeedPlantingSplitsNewPlantIdentityAndKeepsRemainingStack()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",3));
        f.SetBoth(0,Fixture.SeedItem("seed",3));
        f.AddSite("farm",3,4);
        var request=f.PlantRequest(0,"seed",3);
        var (outcome,execution,status)=f.Run(Fixture.NewId(),request);
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.True(execution!.Applied);
        var authorization=outcome.Authorization!;
        Assert.Equal(2,authorization.After[0].Quantity);
        Assert.Equal(Binding("seed"),authorization.After[0].Binding);
        Assert.Equal(2,f.GuestStore.Slots[0]!.Quantity);
        var site=f.World.Sites[("farm",3,4)];
        Assert.True(site.HasCrop);
        Assert.NotEqual("seed",site.MaterialId);
        Assert.Equal(2,f.Find("seed")!.Quantity);
        Assert.Equal(1,f.Find(site.MaterialId!)!.Quantity);
        Assert.Equal("core.active",f.Find(site.MaterialId!)!.State);
    }

    [Fact]
    public void PlantingRejectsOccupiedSiteAndWrongLocationWithoutGuestMutation()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",2));
        f.SetBoth(0,Fixture.SeedItem("seed",2));
        f.AddSite("farm",3,4,hasCrop:true);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Handle(Fixture.NewId(),f.PlantRequest(0,"seed",2)).Status);
        Assert.Equal(2,f.GuestStore.Slots[0]!.Quantity);
        f.World.Sites.Clear();
        f.AddSite("farm",3,4);
        f.SetGuestLocation("town",1,1);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Handle(Fixture.NewId(),f.PlantRequest(0,"seed",2)).Status);
        Assert.False(f.World.Sites[("farm",3,4)].HasCrop);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void CompetingPlantingOnSameTileOnlyAllowsSingleAuthorization()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",2));
        f.SetBoth(0,Fixture.SeedItem("seed",2));
        f.AddSite("farm",3,4);
        var first=f.Handle(Fixture.NewId(),f.PlantRequest(0,"seed",2));
        Assert.Equal(RemoteTransactionStatus.Authorized,first.Status);
        var second=f.Handle(Fixture.NewId(),f.PlantRequest(0,"seed",2));
        Assert.Equal(RemoteTransactionStatus.Rejected,second.Status);
        Assert.True(f.World.Sites[("farm",3,4)].HasCrop);
        Assert.Equal(2,f.GuestStore.Slots[0]!.Quantity);
    }

    [Fact]
    public void HostEntityCreationFailureDoesNotConsumeGuestSeed()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        f.World.FailApplyRejected=true;
        var outcome=f.Handle(Fixture.NewId(),f.PlantRequest(0,"seed",1));
        Assert.Equal(RemoteTransactionStatus.Rejected,outcome.Status);
        Assert.Null(outcome.Authorization);
        Assert.NotNull(f.GuestStore.Slots[0]);
        Assert.Equal(1,f.GuestStore.Slots[0]!.Quantity);
        Assert.False(f.World.Sites[("farm",3,4)].HasCrop);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void SeedConsumedThenHostVerifyFailureQuarantinesWithoutBlindRollback()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        f.World.FailVerifyAfter=true;
        var (outcome,_,status)=f.Run(Fixture.NewId(),f.PlantRequest(0,"seed",1));
        Assert.Equal(RemoteTransactionStatus.Quarantined,status);
        Assert.NotNull(outcome.Authorization);
        Assert.Equal(1,f.Quarantined);
        Assert.Null(f.GuestStore.Slots[0]);
        Assert.True(f.World.Sites[("farm",3,4)].HasCrop);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void EntityCreatedThenCoreCommitFailureQuarantines()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        f.Store.FailCommit=true;
        var (outcome,_,status)=f.Run(Fixture.NewId(),f.PlantRequest(0,"seed",1));
        Assert.NotNull(outcome.Authorization);
        Assert.Equal(RemoteTransactionStatus.Quarantined,status);
        Assert.Equal(1,f.Quarantined);
        Assert.True(f.World.Sites[("farm",3,4)].HasCrop);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(1,f.Find("seed")!.Quantity);
    }

    [Fact]
    public void GrabHarvestDeliversPrimaryOutputToGuestBackpackAndCommitsOnce()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var crop=f.AddCrop("farm",2,3,"plant");
        f.PrepareMaturity("plant",0);
        var request=f.HarvestRequest(crop);
        var (outcome,execution,status)=f.Run(Fixture.NewId(),request);
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.True(execution!.Applied);
        var authorization=outcome.Authorization!;
        Assert.Single(authorization.Items);
        Assert.Equal(0,authorization.Items[0].Index);
        Assert.Equal("(O)400",authorization.Items[0].QualifiedItemId);
        var item=f.GuestStore.Slots[0]!;
        Assert.Equal(authorization.After[0].Binding,item.Binding);
        Assert.Equal(1,item.Quantity);
        Assert.True(crop.Removed);
        Assert.Equal(0,item.Category);
        string outputMaterial=MaterialBindingCodec.TryDecode(authorization.After[0].Binding,out var binding)&&binding!=null
            ?binding.MaterialId:"";
        Assert.Equal("core.active",f.Find(outputMaterial)!.State);
        Assert.Equal("core.consumed",f.Find("plant")!.State);
        // 同一成熟周期第二次收获请求被 Core 收获回执拒绝。
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Handle(Fixture.NewId(),request).Status);
    }

    [Fact]
    public void HarvestWithFullBackpackRejectedWithoutFieldOrCoreChange()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var crop=f.AddCrop("farm",2,3,"plant");
        f.PrepareMaturity("plant",0);
        for(int i=0;i<Fixture.Capacity;i++)
            f.SetBoth(i,new FakeItem {Quantity=1,QualifiedItemId="(O)390",ItemId="390"});
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Handle(Fixture.NewId(),f.HarvestRequest(crop)).Status);
        Assert.False(crop.Removed);
        Assert.Equal(1,f.Find("plant")!.Quantity);
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void ScytheHarvestDeliversAllOutputsToGroundOnHost()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var crop=f.AddCrop("farm",2,3,"plant",configure:c=>c.ScytheCrop=true);
        f.GuestScythe=true;f.GuestToolId="(T)47";
        f.PrepareMaturity("plant",0);
        var request=f.HarvestRequest(crop,"scythe","(T)47");
        var outcome=f.Handle(Fixture.NewId(),request);
        Assert.Equal(RemoteTransactionStatus.Committed,outcome.Status);
        Assert.Null(outcome.Authorization);
        var ground=Assert.Single(f.World.Grounds);
        Assert.Equal("(O)400",ground.QualifiedItemId);
        Assert.Equal(1,ground.Quantity);
        Assert.True(crop.Removed);
        Assert.Null(f.GuestStore.Slots[0]);
        string materialId=ground.MaterialId;
        Assert.Equal("core.active",f.Find(materialId)!.State);
        Assert.Equal(2L,f.Store.Read().Revision);
    }

    [Fact]
    public void ForcedScytheGrabCropUsesGroundDeliveryAndHostCommit()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var crop=f.AddCrop("farm",2,3,"plant");
        f.GuestScythe=true;f.GuestToolId="(T)47";
        f.PrepareMaturity("plant",0);
        var outcome=f.Handle(Fixture.NewId(),f.HarvestRequest(crop,"scythe.forced","(T)47"));
        Assert.Equal(RemoteTransactionStatus.Committed,outcome.Status);
        Assert.Single(f.World.Grounds);
        Assert.True(crop.Removed);
    }

    [Fact]
    public void MultiOutputGrabHarvestSplitsGuestAndGroundOutputs()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var crop=f.AddCrop("farm",2,3,"plant",configure:c=>c.OutputQuantity=2);
        f.PrepareMaturity("plant",0);
        var (outcome,execution,status)=f.Run(Fixture.NewId(),f.HarvestRequest(crop));
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.True(execution!.Applied);
        Assert.Single(outcome.Authorization!.Items);
        var guestItem=f.GuestStore.Slots[0]!;
        var ground=Assert.Single(f.World.Grounds);
        Assert.NotEqual(guestItem.Binding,ground.Binding);
        string guestMaterial=MaterialBindingCodec.TryDecode(guestItem.Binding,out var b)&&b!=null?b.MaterialId:"";
        Assert.Equal("core.active",f.Find(guestMaterial)!.State);
        Assert.Equal("core.active",f.Find(ground.MaterialId)!.State);
        Assert.True(crop.Removed);
    }

    [Fact]
    public void RegrowingHarvestKeepsPlantIdentityAndRejectsSameCycleReplay()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var crop=f.AddCrop("farm",2,3,"plant",configure:c=>{c.Regrows=true;c.RegrowDays=4;});
        f.PrepareMaturity("plant",0);
        var request=f.HarvestRequest(crop);
        var (outcome,_,status)=f.Run(Fixture.NewId(),request);
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.Equal("core.active",f.Find("plant")!.State);
        Assert.False(crop.Removed);
        Assert.True(crop.RegrowApplied);
        long revision=f.Store.Read().Revision;
        Assert.Equal(RemoteTransactionStatus.Rejected,f.Handle(Fixture.NewId(),request).Status);
        Assert.Equal(revision,f.Store.Read().Revision);
    }

    [Fact]
    public void FlowerHarvestAuthorizationCarriesAuthoritativeColorAndStableOutput()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var crop=f.AddCrop("farm",2,3,"plant",configure:c=>c.IsFlower=true);
        f.PrepareMaturity("plant",0);
        var (outcome,_,status)=f.Run(Fixture.NewId(),f.HarvestRequest(crop));
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        var spec=Assert.Single(outcome.Authorization!.Items);
        Assert.NotNull(spec.PackedColor);
        var after=outcome.Authorization.After[0];
        Assert.Equal(RemoteFieldStableFingerprint.ComputeItem(spec.QualifiedItemId,spec.Quality,spec.PackedColor),
            after.StableFingerprint);
        Assert.Equal(spec.PackedColor,f.GuestStore.Slots[0]!.PackedColor);
    }

    [Fact]
    public void MultiOutputFlowerHarvestPropagatesColorToGroundAndGuestOutputs()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var crop=f.AddCrop("farm",2,3,"plant",configure:c=>{c.IsFlower=true;c.OutputQuantity=2;});
        f.PrepareMaturity("plant",0);
        var (outcome,_,status)=f.Run(Fixture.NewId(),f.HarvestRequest(crop));
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        var spec=Assert.Single(outcome.Authorization!.Items);
        Assert.NotNull(spec.PackedColor);
        var ground=Assert.Single(f.World.Grounds);
        Assert.NotNull(ground.PackedColor);
        Assert.Equal(spec.PackedColor,ground.PackedColor);
        Assert.Equal(spec.Quality,ground.Quality);
    }

    [Fact]
    public void HarvestDeliversFormedPollinationOffspringOnce()
    {
        var f=new Fixture((core,save)=>{
            Fixture.Track(core,save,"plant",1);
            Fixture.Track(core,save,"donor",1);
        });
        var crop=f.AddCrop("farm",2,3,"plant",configure:c=>c.Regrows=true);
        f.PrepareMaturity("plant",0);
        f.PrepareOffspring("plant",0,"donor");
        var (outcome,execution,status)=f.Run(Fixture.NewId(),f.HarvestRequest(crop));
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.True(execution!.Applied);
        string offspring=PollinationOffspringRegistration.MaterialId("plant",0);
        var ground=Assert.Single(f.World.Grounds);
        Assert.Equal(offspring,ground.MaterialId);
        Assert.Equal("(O)472",ground.QualifiedItemId);
        Assert.Equal("core.active",f.Find(offspring)!.State);
        Assert.Equal(1,f.Find(offspring)!.Quantity);
    }

    [Fact]
    public void OrdinarySideProductUsesUnboundGroundOutputWithoutCoreMaterial()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var crop=f.AddCrop("farm",2,3,"plant",
            configure:c=>c.OrdinarySideProductId="(O)178");
        f.PrepareMaturity("plant",0);
        var (_,_,status)=f.Run(Fixture.NewId(),f.HarvestRequest(crop));
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        var ordinary=Assert.Single(f.World.Grounds,g=>g.QualifiedItemId=="(O)178");
        Assert.Equal("",ordinary.Binding);
        Assert.Equal("",ordinary.MaterialId);
    }

    [Fact]
    public void CompetingHarvestRequestsOnSameCycleDoNotDoubleDeliver()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var crop=f.AddCrop("farm",2,3,"plant");
        f.PrepareMaturity("plant",0);
        var first=f.Handle(Fixture.NewId(),f.HarvestRequest(crop));
        Assert.Equal(RemoteTransactionStatus.Authorized,first.Status);
        var second=f.Handle(Fixture.NewId(),f.HarvestRequest(crop));
        Assert.Equal(RemoteTransactionStatus.Rejected,second.Status);
        Assert.Empty(f.World.Grounds);
        // 第一笔完成执行与提交后仍只有一次收获回执。
        var execution=HostRemoteFieldExecution.Execute(first.Authorization!,Guest,f.GuestStore);
        Assert.True(execution.Applied);
        f.SyncGuestToHost();
        Assert.Equal(RemoteTransactionStatus.Committed,f.Report(first.Authorization!,execution));
        Assert.True(HarvestPreparation.HasAnyReceipt(f.Store,"plant",0));
    }

    [Fact]
    public void HarvestPhysicalFailureQuarantinesAndCompensationFailureIsolates()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var crop=f.AddCrop("farm",2,3,"plant");
        f.PrepareMaturity("plant",0);
        long before=f.Store.Read().Revision;
        f.World.FailApplyRecovery=true;
        var outcome=f.Handle(Fixture.NewId(),f.HarvestRequest(crop));
        Assert.Equal(RemoteTransactionStatus.Quarantined,outcome.Status);
        Assert.Null(outcome.Authorization);
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(before,f.Store.Read().Revision);

        var g=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var crop2=g.AddCrop("farm",2,3,"plant");
        g.PrepareMaturity("plant",0);
        var authorized=g.Handle(Fixture.NewId(),g.HarvestRequest(crop2));
        g.GuestStore.Slots[0]=Fixture.SeedItem(null,1); // 客机执行前态漂移，明确未执行
        var notExecuted=new RemoteExecutionEvidence(authorized.Authorization!.TransactionId,
            authorized.Authorization.Operation,Guest,false,authorized.Authorization.Before,null);
        long beforeSecond=g.Store.Read().Revision;
        g.World.FailRollback=true;
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            g.Coordinator.ReportFieldEvidence(Guest,authorized.Authorization!.RequestId,notExecuted,Now));
        Assert.Equal(1,g.Quarantined);
        // 客机明确未执行但 Host 字段补偿无法证明：保持已改变的物理态并隔离，不虚报恢复。
        Assert.True(crop2.Removed);
        Assert.Equal(beforeSecond,g.Store.Read().Revision);
    }

    [Fact]
    public void ToolAndDeadCropRemovalUseHostAuthoritativeLifecycle()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var crop=f.AddCrop("farm",2,3,"plant");
        f.GuestDestructive=true;f.GuestToolId="(T)278";
        var toolOutcome=f.Handle(Fixture.NewId(),f.RemoveRequest(crop,"destruction","(T)278"));
        Assert.Equal(RemoteTransactionStatus.Committed,toolOutcome.Status);
        Assert.True(crop.Removed);
        Assert.Equal("core.destroyed",f.Find("plant")!.State);
        Assert.Equal(1L,f.Store.Read().Revision);

        var g=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var dead=g.AddCrop("farm",2,3,"plant",configure:c=>c.Dead=true);
        g.GuestScythe=true;g.GuestToolId="(T)47";
        var deathOutcome=g.Handle(Fixture.NewId(),g.RemoveRequest(dead,"death","(T)47"));
        Assert.Equal(RemoteTransactionStatus.Committed,deathOutcome.Status);
        Assert.True(dead.Removed);
        Assert.Equal("core.dead",g.Find("plant")!.State);
        Assert.Equal(BiologicalStatus.Dead,g.Find("plant")!.BiologicalStatus);

        var h=new Fixture((core,save)=>Fixture.Track(core,save,"plant",1));
        var wrong=h.AddCrop("farm",2,3,"plant");
        h.GuestDestructive=false;h.GuestToolId="(T)278";
        Assert.Equal(RemoteTransactionStatus.Rejected,
            h.Handle(Fixture.NewId(),h.RemoveRequest(wrong,"destruction","(T)278")).Status);
        Assert.False(wrong.Removed);
    }

    [Fact]
    public void GroundFullPickupPreservesMaterialIdentityWithoutCoreTransaction()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"drop",2));
        f.AddGround("farm","drop",2);
        var ground=f.World.Grounds.Single();
        var request=f.GroundRequest(HostRemoteFieldOperations.GroundPickup,"farm","drop",2,
            ground.Fingerprint);
        var (outcome,execution,status)=f.Run(Fixture.NewId(),request);
        Assert.Equal(RemoteTransactionStatus.Committed,status);
        Assert.True(execution!.Applied);
        var item=f.GuestStore.Slots[0]!;
        Assert.Equal(Binding("drop"),item.Binding);
        Assert.Equal(2,item.Quantity);
        Assert.Equal(ground.Fingerprint,item.Fingerprint);
        Assert.True(ReferenceEquals(item,f.GuestStore.Grounds.Single().Item));
        Assert.Empty(f.World.Grounds);
        Assert.Equal("core.active",f.Find("drop")!.State);
        Assert.Equal(2,f.Find("drop")!.Quantity);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void GroundPickupRejectsFullBagAndCompetingPickup()
    {
        var full=new Fixture((core,save)=>Fixture.Track(core,save,"drop",1));
        full.AddGround("farm","drop",1);
        for(int i=0;i<Fixture.Capacity;i++)
            full.SetBoth(i,new FakeItem {Quantity=1,QualifiedItemId="(O)390",ItemId="390"});
        var ground=full.World.Grounds.Single();
        Assert.Equal(RemoteTransactionStatus.Rejected,
            full.Handle(Fixture.NewId(),full.GroundRequest(HostRemoteFieldOperations.GroundPickup,
                "farm","drop",1,ground.Fingerprint)).Status);
        Assert.Single(full.World.Grounds);

        var race=new Fixture((core,save)=>Fixture.Track(core,save,"drop",1));
        race.AddGround("farm","drop",1);
        var drop=race.World.Grounds.Single();
        var request=race.GroundRequest(HostRemoteFieldOperations.GroundPickup,"farm","drop",1,drop.Fingerprint);
        Assert.Equal(RemoteTransactionStatus.Authorized,race.Handle(Fixture.NewId(),request).Status);
        Assert.Equal(RemoteTransactionStatus.Rejected,race.Handle(Fixture.NewId(),request).Status);
    }

    [Fact]
    public void ExplicitGroundDestroyRequiresRealObservationAndUnknownMissingDoesNotDestroy()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"drop",1));
        f.AddGround("farm","drop",1);
        var ground=f.World.Grounds.Single();
        var request=f.GroundRequest(HostRemoteFieldOperations.GroundDestroy,"farm","drop",1,ground.Fingerprint);
        var outcome=f.Handle(Fixture.NewId(),request);
        Assert.Equal(RemoteTransactionStatus.Committed,outcome.Status);
        Assert.Empty(f.World.Grounds);
        Assert.Equal("core.destroyed",f.Find("drop")!.State);
        Assert.Equal(1L,f.Store.Read().Revision);

        // 扫描缺失不是销毁证据：同一请求在没有真实地面实体时拒绝且不改变生命周期。
        var unknown=new Fixture((core,save)=>Fixture.Track(core,save,"drop",1));
        Assert.Equal(RemoteTransactionStatus.Rejected,
            unknown.Handle(Fixture.NewId(),new RemoteFieldRequest(HostRemoteFieldOperations.GroundDestroy,
                -1,Binding("drop"),1,new string('0',64),"farm",-1,-1,-1,"","")).Status);
        Assert.Equal("core.active",unknown.Find("drop")!.State);
        Assert.Equal(0L,unknown.Store.Read().Revision);
    }

    [Fact]
    public void ExpiredDisconnectedAndOutOfOrderFieldTransactionsStaySafeAndRecoverByObservation()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var requestId=Fixture.NewId();
        var outcome=f.Handle(requestId,f.PlantRequest(0,"seed",1));
        var auth=outcome.Authorization!;
        // 过期但尚未收到证据：转待确认，不盲目重签。
        f.Coordinator.Expire(Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,f.Coordinator.StatusOf(auth.TransactionId));
        var lookup=f.Service.Handle(Guest,requestId,f.PlantRequest(0,"seed",1),Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1,queryOnly:true);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,lookup.Status);
        // 已执行但结果与同步均丢失：断线后只读复核根据真实后态提交，不再重复执行。
        var execution=HostRemoteFieldExecution.Execute(auth,Guest,f.GuestStore);
        Assert.True(execution.Applied);
        f.SyncGuestToHost();
        f.Coordinator.MarkDisconnected(Guest);
        Assert.Equal(RemoteTransactionStatus.Committed,
            f.Coordinator.Reconcile(Guest,Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1));
        Assert.Equal(1L,f.Store.Read().Revision);
        // 迟到未执行证据不能重开已提交终态。
        var late=new RemoteExecutionEvidence(auth.TransactionId,auth.Operation,Guest,false,auth.Before,null);
        Assert.Equal(RemoteTransactionStatus.Committed,
            f.Coordinator.ReportFieldEvidence(Guest,requestId,late,Now));
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void SaveSuspendAndCoreRevisionDriftPreventFieldCommit()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var first=f.Handle(Fixture.NewId(),f.PlantRequest(0,"seed",1));
        Assert.Equal(RemoteTransactionStatus.Authorized,first.Status);
        f.Coordinator.Suspend();
        Assert.True(f.Coordinator.HasUnresolvedTransaction);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            f.Coordinator.StatusOf(first.Authorization!.TransactionId));
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Handle(Fixture.NewId(),f.PlantRequest(0,"seed",1)).Status);

        var g=new Fixture((core,save)=>{
            Fixture.Track(core,save,"seed",1);
            Fixture.Track(core,save,"other",1);
        });
        g.SetBoth(0,Fixture.SeedItem("seed",1));
        g.AddSite("farm",3,4);
        var authorized=g.Handle(Fixture.NewId(),g.PlantRequest(0,"seed",1));
        Assert.Equal(RemoteTransactionStatus.Authorized,authorized.Status);
        g.PrepareMaturity("other",0);
        long driftedRevision=g.Store.Read().Revision;
        var execution=HostRemoteFieldExecution.Execute(authorized.Authorization!,Guest,g.GuestStore);
        Assert.True(execution.Applied);
        g.SyncGuestToHost();
        Assert.Equal(RemoteTransactionStatus.Quarantined,g.Report(authorized.Authorization!,execution));
        Assert.Equal(1,g.Quarantined);
        Assert.Equal(driftedRevision,g.Store.Read().Revision);
        Assert.False(g.Store.Find(authorized.Authorization!.TransactionId)!=null);
    }

    [Fact]
    public void FieldNetworkChainAuthorizesExecutesCommitsAndQueriesWithoutSideEffects()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var (host,client)=ConnectFieldChain(f);
        var request=f.PlantRequest(0,"seed",1);
        string requestId=Fixture.NewId();
        var application=client.RequestField(requestId,request)!;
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
        Assert.Equal(1L,f.Store.Read().Revision);
        // 相同请求 ID 相同内容重放/查询不重新授权或执行；不同内容冲突。
        Assert.Null(Receive(host,client.RequestField(requestId,request)!));
        NetworkPacket? queryReply=null;
        host.Drain(Now,true,true,_=>true,(_,packet)=>queryReply=packet);
        Assert.NotNull(queryReply);
        Assert.NotEqual("authorization",queryReply!.Kind);
        Assert.Equal(NetworkStatus.Committed.ToString(),queryReply.Status);
        Assert.Equal(1L,f.Store.Read().Revision);
        var other=request with {Location="town",TileX=1,TileY=1};
        var conflict=Receive(host,application with {Payload=other.Encode()!});
        Assert.Equal(NetworkStatus.Conflict.ToString(),conflict.Status);
        // 显式历史查询封包独立于申请与授权，不产生新候选、授权或物理写入。
        var queryPacket=client.QueryField(requestId)!;
        Assert.Equal("query",queryPacket.Kind);
        Assert.Null(Receive(host,queryPacket));
        NetworkPacket? explicitQuery=null;
        host.Drain(Now,true,true,_=>true,(_,packet)=>explicitQuery=packet);
        Assert.NotNull(explicitQuery);
        Assert.Equal(NetworkStatus.Committed.ToString(),explicitQuery!.Status);
        Assert.Equal("",explicitQuery.Payload);
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void ClosedWriteGateClientWithoutExecutorReportsNotExecutedAndLeavesNoChanges()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var (host,client)=ConnectFieldChain(f,clientExecutor:false);
        var request=f.PlantRequest(0,"seed",1);
        string requestId=Fixture.NewId();
        Assert.Null(Receive(host,client.RequestField(requestId,request)!));
        NetworkPacket? authorization=null;
        host.Drain(Now,true,true,_=>true,(_,packet)=>authorization=packet);
        var report=client.Receive(authorization!,true,Now)!;
        Assert.Equal(NetworkStatus.NotExecuted.ToString(),report.Status);
        var reply=Receive(host,report);
        Assert.Equal(NetworkStatus.Rejected.ToString(),reply.Status);
        Assert.Equal(1,f.GuestStore.Slots[0]!.Quantity);
        Assert.False(f.World.Sites[("farm",3,4)].HasCrop);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void MalformedTamperedAndNonOwnerFieldRequestsAreRejected()
    {
        var f=new Fixture();
        // 严格编码：字段顺序或非法来源槽均不可被解码为不同请求。
        var request=new RemoteFieldRequest(HostRemoteFieldOperations.FounderRegister,0,"",1,
            new string('A',64),"",-1,-1,-1,"","");
        string canonical=request.Encode()!;
        Assert.Equal(request,RemoteFieldRequest.Decode(canonical));
        Assert.Null(RemoteFieldRequest.Decode(canonical.Replace("\"Operation\":","\"Operation\" : ")));
        Assert.Null(RemoteFieldRequest.Decode((request with {SourceIndex=99}).Encode()??""));
        // 篡改请求摘要的授权无法解码。
        f.SetBoth(0,Fixture.SeedItem(null,1));
        var token=Fixture.NewId();
        var valid=new RemoteFieldRequest(HostRemoteFieldOperations.FounderRegister,0,"",1,
            f.HostObserved[0]!.Fingerprint,"",-1,-1,-1,"","");
        var auth=f.Handle(token,valid).Authorization!;
        Assert.NotNull(HostFieldAuthorization.Decode(auth.Encode()!));
        string tampered=auth.Encode()!.Replace("\"FieldQuantity\":0","\"FieldQuantity\":1");
        Assert.Null(HostFieldAuthorization.Decode(tampered));
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Coordinator.LookupField(Guest,token,valid.Operation,new string('B',64),Now).Status);
        // 非所属玩家不能以他人行动者身份提交执行证据或查询他人授权。
        var evidence=new RemoteExecutionEvidence(auth.TransactionId,auth.Operation,3,false,auth.Before,null);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Coordinator.ReportFieldEvidence(3,token,evidence,Now));
        var query=f.Service.Handle(3,token,valid,Now,queryOnly:true);
        Assert.Equal(RemoteTransactionStatus.Rejected,query.Status);
        Assert.Null(query.Authorization);
    }

    [Fact]
    public void QueryNeverCreatesCandidateMaterialIdentityOrAuthorization()
    {
        var f=new Fixture();
        f.SetBoth(0,Fixture.SeedItem(null,1));
        var request=new RemoteFieldRequest(HostRemoteFieldOperations.FounderRegister,0,"",1,
            f.HostObserved[0]!.Fingerprint,"",-1,-1,-1,"","");
        string token=Fixture.NewId();
        var query=f.Service.Handle(Guest,token,request,Now,queryOnly:true);
        Assert.Equal(RemoteTransactionStatus.Rejected,query.Status);
        Assert.Null(query.Authorization);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.False(f.Coordinator.HasOpenTransaction);
        Assert.Null(f.GuestStore.Slots[0]!.Binding);
    }

    [Fact]
    public void StatefulFieldRoundTripsAndAuthorizationBindingRejectWrongHashOrActor()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",2));
        f.SetBoth(0,Fixture.SeedItem("seed",2));
        f.AddSite("farm",3,4);
        var request=f.PlantRequest(0,"seed",2);
        string token=Fixture.NewId();
        var outcome=f.Handle(token,request);
        var auth=outcome.Authorization!;
        Assert.Equal(auth.RequestHash,request.ContentHash());
        var wrongHash=auth with {RequestHash=new string('C',64)};
        Assert.NotEqual(auth.RequestHash,wrongHash.RequestHash);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            f.Coordinator.LookupField(Guest,token,request.Operation,wrongHash.RequestHash,Now).Status);
        string tampered=auth.Encode()!.Replace("\"FieldQuantity\":1","\"FieldQuantity\":2");
        Assert.Null(HostFieldAuthorization.Decode(tampered));
        Assert.Null(f.Coordinator.LookupField(3,token,request.Operation,request.ContentHash()!,Now).Authorization);
        // 授权前后槽位与请求摘要必须一致；历史查询命中只返回状态不含授权。
        var lookup=f.Coordinator.LookupField(Guest,token,request.Operation,request.ContentHash()!,Now);
        Assert.Equal(RemoteTransactionStatus.Authorized,lookup.Status);
        Assert.NotNull(lookup.Authorization);
        var query=f.Service.Handle(Guest,token,request,Now,queryOnly:true);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,query.Status);
        Assert.Null(query.Authorization);
    }

    [Fact]
    public void FieldAuthorizationWireRejectsTamperedPayloadAndUnknownOperation()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var request=f.PlantRequest(0,"seed",1);
        var response=f.Service.HandlePacket(Guest,new NetworkPacket("request",1,Handshake.SaveId,
            Handshake.RuntimeRevision,Guest,"", "", "", 0,Fixture.NewId(),request.Operation,"",
            request.Encode()!),Now)!;
        // 直接业务处理返回授权载荷本身；再包入完整认证传输封包验证严格解码。
        var authorization=HostFieldAuthorization.Decode(response.Payload)!;
        var packet=new NetworkPacket("authorization",1,Handshake.SaveId,Handshake.RuntimeRevision,
            Guest,new string('a',32),new string('b',32),new string('c',32),Now+1000,
            authorization.RequestId,authorization.Operation,NetworkStatus.Authorized.ToString(),
            authorization.Encode()!);
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(packet),out var decoded,allowPayload:true));
        Assert.Equal("authorization",decoded!.Kind);
        string tampered=authorization.Encode()!.Replace("\"FieldQuantity\":1","\"FieldQuantity\":2");
        var bad=packet with {Payload=tampered};
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(bad),out _,allowPayload:true));
        var unknown=request with {Operation="field.unknown"};
        Assert.Null(RemoteFieldRequest.Decode(unknown.Encode()??""));
    }

    [Fact]
    public void UncertainEvidenceQuarantinesEvenAfterExpiryAndBlocksSaveGate()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var authorization=f.Handle(Fixture.NewId(),f.PlantRequest(0,"seed",1)).Authorization!;
        var uncertain=new RemoteExecutionEvidence(authorization.TransactionId,
            authorization.Operation,Guest,false,authorization.Before,null){Uncertain=true};
        long expired=Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1;
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            f.Coordinator.ReportFieldEvidence(Guest,authorization.RequestId,uncertain,expired));
        Assert.True(f.Coordinator.HasUnresolvedTransaction);
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            f.Coordinator.ReportFieldEvidence(Guest,authorization.RequestId,uncertain,expired));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(0L,f.Store.Read().Revision);
        var lookup=f.Service.Handle(Guest,authorization.RequestId,f.PlantRequest(0,"seed",1),expired,queryOnly:true);
        Assert.Equal(RemoteTransactionStatus.Quarantined,lookup.Status);
        Assert.Null(lookup.Authorization);
    }

    [Fact]
    public void SaveSessionFreezesOnUnresolvedFieldTransactionAndPendingQueryDoesNotWrite()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var checkpoint=TransactionCheckpointCodec.Encode(new InMemoryCoreTransactionStore(f.Save.Export(0)).Export());
        using var session=HostSaveSession.Open(f.Core,SaveId,checkpoint);
        var lifecycle=new HostSaveLifecycle(session);
        HostRemoteTransactionCoordinator? coordinator=null;
        coordinator=new HostRemoteTransactionCoordinator(session.Store,f.Restore,Adapter,SaveId,
            _=>f.HostSlots(),id=>f.Core.TryRestoreSave(SaveId,session.Store.Read(),out var state)&&state!=null
                ?state!.Lifecycle.Find(id):null,
            ()=>{session.BlockTransactions();f.Quarantined++;},canOperate:()=>session.SessionUsable);
        session.SetExternalGate(()=>!coordinator.HasOpenTransaction);
        var service=new HostRemoteFieldService(f.Core,session.Store,f.Restore,
            id=>f.Core.TryRestoreSave(SaveId,session.Store.Read(),out var state)&&state!=null
                ?state!.Lifecycle.Find(id):null,
            Adapter,SaveId,()=>new GeneticTime("game",1000),coordinator,f.World,Secret);
        string requestId=Fixture.NewId();
        var outcome=service.Handle(Guest,requestId,f.PlantRequest(0,"seed",1),Now);
        Assert.Equal(RemoteTransactionStatus.Authorized,outcome.Status);
        Assert.True(coordinator.HasUnresolvedTransaction);
        // 保存开始：挂起网络/协调器并冻结 Host 会话；不伪称取消原版保存。
        coordinator.Suspend();
        lifecycle.FreezeForUnresolvedRemoteSave();
        Assert.False(session.SessionUsable);
        Assert.False(session.CanBeginTransaction);
        var lookup=service.Handle(Guest,requestId,f.PlantRequest(0,"seed",1),Now,queryOnly:true);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,lookup.Status);
        Assert.Null(lookup.Authorization);
        var execution=HostRemoteFieldExecution.Execute(outcome.Authorization!,Guest,f.GuestStore);
        Assert.True(execution.Applied);
        f.SyncGuestToHost();
        var evidence=new RemoteExecutionEvidence(outcome.Authorization!.TransactionId,
            outcome.Authorization.Operation,Guest,true,outcome.Authorization.Before,execution.Result);
        Assert.Equal(RemoteTransactionStatus.Executed,
            coordinator.ReportFieldEvidence(Guest,requestId,evidence,Now));
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.Verify(outcome.Authorization.TransactionId,Now));
        Assert.Null(session.Store.Find(outcome.Authorization.TransactionId));
    }

    [Fact]
    public void RecoveryRequiredFieldIssueIsRecordedForLookupReplayAndLateEvidence()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        f.World.FailApplyRecovery=true;
        string requestId=Fixture.NewId();
        var request=f.PlantRequest(0,"seed",1);
        var outcome=f.Handle(requestId,request);
        Assert.Equal(RemoteTransactionStatus.Quarantined,outcome.Status);
        Assert.Null(outcome.Authorization);
        Assert.Equal(1,f.Quarantined);
        Assert.True(f.Coordinator.HasUnresolvedTransaction);
        var lookup=f.Coordinator.LookupField(Guest,requestId,request.Operation,request.ContentHash()!,Now);
        Assert.Equal(RemoteTransactionStatus.Quarantined,lookup.Status);
        Assert.Null(lookup.Authorization);
        var query=f.Service.Handle(Guest,requestId,request,Now,queryOnly:true);
        Assert.Equal(RemoteTransactionStatus.Quarantined,query.Status);
        Assert.Null(query.Authorization);
        // 隔离事务不重签授权或创建候选；重复请求保持隔离且不修改客机库存。
        Assert.Equal(RemoteTransactionStatus.Quarantined,f.Handle(requestId,request).Status);
        Assert.NotNull(f.GuestStore.Slots[0]);
        Assert.False(f.World.Sites[("farm",3,4)].HasCrop);
        Assert.Equal(0L,f.Store.Read().Revision);
        // 迟到/不确定证据不提交、不重开终态、不重复触发隔离回调。
        string transactionId=HostInventoryAuthorization.TransactionIdOf(Guest,requestId);
        var notExecuted=new RemoteExecutionEvidence(transactionId,request.Operation,Guest,false,
            new[]{new RemoteSlotExpectation(0,null,0,null,null)},null);
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            f.Coordinator.ReportFieldEvidence(Guest,requestId,notExecuted,Now));
        var uncertain=new RemoteExecutionEvidence(transactionId,request.Operation,Guest,false,
            new[]{new RemoteSlotExpectation(0,null,0,null,null)},null){Uncertain=true};
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            f.Coordinator.ReportFieldEvidence(Guest,requestId,uncertain,Now));
        Assert.Equal(RemoteTransactionStatus.Quarantined,f.Coordinator.Verify(transactionId,Now));
        Assert.Equal(RemoteTransactionStatus.Quarantined,f.Coordinator.Reconcile(Guest,Now));
        Assert.Equal(RemoteTransactionStatus.Quarantined,f.Coordinator.StatusOf(transactionId));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void RecoveryRequiredFieldIssueParticipatesInSaveFreeze()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        f.World.FailApplyRecovery=true;
        var checkpoint=TransactionCheckpointCodec.Encode(new InMemoryCoreTransactionStore(f.Save.Export(0)).Export());
        using var session=HostSaveSession.Open(f.Core,SaveId,checkpoint);
        var lifecycle=new HostSaveLifecycle(session);
        HostRemoteTransactionCoordinator? coordinator=null;
        coordinator=new HostRemoteTransactionCoordinator(session.Store,f.Restore,Adapter,SaveId,
            _=>f.HostSlots(),id=>f.Core.TryRestoreSave(SaveId,session.Store.Read(),out var state)&&state!=null
                ?state!.Lifecycle.Find(id):null,
            ()=>{session.BlockTransactions();f.Quarantined++;},canOperate:()=>session.SessionUsable);
        session.SetExternalGate(()=>!coordinator.HasOpenTransaction);
        var service=new HostRemoteFieldService(f.Core,session.Store,f.Restore,
            id=>f.Core.TryRestoreSave(SaveId,session.Store.Read(),out var state)&&state!=null
                ?state!.Lifecycle.Find(id):null,
            Adapter,SaveId,()=>new GeneticTime("game",1000),coordinator,f.World,Secret);
        string requestId=Fixture.NewId();
        var request=f.PlantRequest(0,"seed",1);
        var outcome=service.Handle(Guest,requestId,request,Now);
        Assert.Equal(RemoteTransactionStatus.Quarantined,outcome.Status);
        Assert.Null(outcome.Authorization);
        Assert.True(coordinator.HasUnresolvedTransaction);
        Assert.False(session.SessionUsable);
        lifecycle.FreezeForUnresolvedRemoteSave();
        Assert.False(session.CanBeginTransaction);
        var lookup=service.Handle(Guest,requestId,request,Now,queryOnly:true);
        Assert.Equal(RemoteTransactionStatus.Quarantined,lookup.Status);
        Assert.Null(lookup.Authorization);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            service.Handle(Guest,Fixture.NewId(),f.PlantRequest(0,"seed",1),Now).Status);
        Assert.Equal(0L,session.Store.Read().Revision);
    }

    [Fact]
    public void ReconnectedClientRetransmitsFieldEvidenceWithoutReExecuting()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var (host,client)=ConnectFieldChain(f);
        var request=f.PlantRequest(0,"seed",1);
        string requestId=Fixture.NewId();
        Assert.Null(Receive(host,client.RequestField(requestId,request)!));
        NetworkPacket? authorization=null;
        host.Drain(Now,true,true,_=>true,(_,packet)=>authorization=packet);
        var report=client.Receive(authorization!,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        Assert.Null(f.GuestStore.Slots[0]);
        f.SyncGuestToHost();
        // 模拟断线：结果未送达 Host，重连后重传既有证据而非重新执行库存写入。
        host.Disconnect(Guest);
        client.Clear();
        long reconnect=Now+25000;
        var hello=client.Tick(reconnect)!;
        var challenge=Receive(host,hello,reconnect);
        var confirm=client.Receive(challenge,true,reconnect)!;
        var ready=Receive(host,confirm,reconnect);
        _=client.Receive(ready,true,reconnect);
        var retransmit=client.NextRetransmission(reconnect);
        Assert.NotNull(retransmit);
        Assert.Equal("execution",retransmit!.Kind);
        var reply=Receive(host,retransmit,reconnect);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Null(f.GuestStore.Slots[0]);
    }

    [Fact]
    public void MismatchedOuterOperationFieldRequestAndQueryAreRejectedBeforeSideEffects()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var request=f.PlantRequest(0,"seed",1);
        string requestId=Fixture.NewId();
        string payload=request.Encode()!;
        foreach(string kind in new[]{"request","query"})
        {
            var packet=new NetworkPacket(kind,1,Handshake.SaveId,Handshake.RuntimeRevision,Guest,
                "","","",0,requestId,HostRemoteFieldOperations.Harvest,"",payload);
            var response=f.Service.HandlePacket(Guest,packet,Now);
            Assert.NotNull(response);
            Assert.Equal(kind=="query"?NetworkStatus.Conflict:NetworkStatus.Rejected,
                Enum.Parse<NetworkStatus>(response!.Status));
            Assert.Equal(requestId,response.RequestId);
            Assert.Equal(HostRemoteFieldOperations.Harvest,response.Operation);
            Assert.Equal("",response.Payload);
            Assert.Equal(0L,f.Store.Read().Revision);
            Assert.False(f.World.Sites[("farm",3,4)].HasCrop);
            Assert.Equal(Binding("seed"),f.GuestStore.Slots[0]!.Binding);
            Assert.Equal(1,f.GuestStore.Slots[0]!.Quantity);
            Assert.False(f.Coordinator.HasOpenTransaction);
            Assert.False(f.Coordinator.HasUnresolvedTransaction);
            Assert.Null(f.Coordinator.LookupField(Guest,requestId,
                HostRemoteFieldOperations.Harvest,request.ContentHash()!,Now).Status);
        }
    }

    [Fact]
    public void FieldClientResultOperationMismatchAndLateStatusesKeepTerminalState()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var (host,client)=ConnectFieldChain(f);
        var request=f.PlantRequest(0,"seed",1);
        string requestId=Fixture.NewId();
        Assert.Null(Receive(host,client.RequestField(requestId,request)!));
        NetworkPacket? authorization=null;
        host.Drain(Now,true,true,_=>true,(_,packet)=>authorization=packet);
        var report=client.Receive(authorization!,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        f.SyncGuestToHost();
        var reply=Receive(host,report);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        client.Receive(reply,true,Now);
        Assert.Equal(NetworkStatus.Committed,client.FieldResult(requestId));
        foreach(var stale in new[]{
            reply with {Status=NetworkStatus.Pending.ToString()},
            reply with {Status=NetworkStatus.Rejected.ToString()},
            reply with {Status=NetworkStatus.Quarantined.ToString()},
            reply with {Operation=HostRemoteFieldOperations.Harvest,
                Status=NetworkStatus.Rejected.ToString()}})
        {
            client.Receive(stale,true,Now);
            Assert.Equal(NetworkStatus.Committed,client.FieldResult(requestId));
        }
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Null(f.GuestStore.Slots[0]);
    }

    [Fact]
    public void FieldClientRequestCacheIsBoundedAndRejectsCrossOperationRequestIdReuse()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var (_,client)=ConnectFieldChain(f);
        var request=new RemoteFieldRequest(HostRemoteFieldOperations.FounderRegister,0,"",1,
            new string('A',64),"",-1,-1,-1,"","");
        Assert.True(request.Valid());
        string firstId="";
        for(int i=0;i<HostNetworkSession.MaxRequests;i++)
        {
            string id=Fixture.NewId();
            if(i==0)firstId=id;
            Assert.NotNull(client.RequestField(id,request));
        }
        // 容量耗尽安全拒绝且不淘汰既有请求证据（仍可按原请求查询）。
        Assert.Null(client.RequestField(Fixture.NewId(),request));
        Assert.NotNull(client.QueryField(firstId));
        // 同一 RequestId 不被其他业务操作复用，也不覆盖原操作记录。
        var split=new RemoteSplitRequest(0,2,1,Binding("seed"),2,new string('B',64));
        Assert.True(split.Valid());
        Assert.Null(client.RequestSplit(firstId,split));
        var storage=new RemoteStorageRequest(HostRemoteStorageOperations.ConsumeFood,0,
            Binding("seed"),1,new string('A',64),-1,"",0,"","farm",-1,-1,"",-1,"",0,"",1,"");
        Assert.True(storage.Valid());
        Assert.Null(client.RequestStorage(firstId,storage));
        Assert.NotNull(client.QueryField(firstId));
        Assert.Null(client.QuerySplit(firstId));
    }

    [Fact]
    public void FieldQueryTimeoutDoesNotRejectOrConfirmEvidenceAndRetransmitStillWorks()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var (host,client)=ConnectFieldChain(f);
        var request=f.PlantRequest(0,"seed",1);
        string requestId=Fixture.NewId();
        Assert.Null(Receive(host,client.RequestField(requestId,request)!));
        NetworkPacket? authorization=null;
        host.Drain(Now,true,true,_=>true,(_,packet)=>authorization=packet);
        Assert.NotNull(authorization);
        var report=client.Receive(authorization!,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        var query=client.QueryField(requestId)!;
        Assert.Null(Receive(host,query));
        var outbox=new List<NetworkPacket>();
        long timedOutAt=Now+HostNetworkSession.QueueMs;
        host.Drain(timedOutAt,true,true,_=>true,(_,packet)=>outbox.Add(packet));
        var timeout=Assert.Single(outbox);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),timeout.Status);
        client.Receive(timeout,true,timedOutAt);
        Assert.Equal(NetworkStatus.Authorized,client.FieldResult(requestId));
        Assert.Equal(RemoteTransactionStatus.Authorized,AuthStatus(f,authorization!));
        Assert.Equal(0L,f.Store.Read().Revision);
        // 重连后仍可重传原执行报告并提交，不重复执行。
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
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void FieldWrongDigestQueryReturnsConflictWithoutChangingTransactionState()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var (host,client)=ConnectFieldChain(f);
        var request=f.PlantRequest(0,"seed",1);
        string requestId=Fixture.NewId();
        Assert.Null(Receive(host,client.RequestField(requestId,request)!));
        NetworkPacket? authorization=null;
        host.Drain(Now,true,true,_=>true,(_,packet)=>authorization=packet);
        Assert.NotNull(authorization);
        var changed=request with {Location="town",TileX=1,TileY=1};
        var query=client.QueryField(requestId)! with {Payload=changed.Encode()!};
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
        var decoded=HostFieldAuthorization.Decode(authorization.Payload)!;
        return f.Coordinator.StatusOf(decoded.TransactionId)??RemoteTransactionStatus.Rejected;
    }

    private static NetworkPacket ReconnectFieldClient(HostNetworkSession host,HostNetworkClient client,long now)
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
    public void FieldQueryMissBeforeRequestDoesNotBlockLaterAuthorizationAndCommit()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var (host,client)=ConnectFieldChain(f);
        var request=f.PlantRequest(0,"seed",1);
        string requestId=Fixture.NewId();
        var pending=client.RequestField(requestId,request)!;
        Assert.Equal("request",pending.Kind);
        Assert.Null(Receive(host,client.QueryField(requestId)!));
        var outbox=new List<NetworkPacket>();
        host.Drain(Now,true,true,_=>true,(_,p)=>outbox.Add(p));
        var miss=Assert.Single(outbox);
        Assert.Equal("result",miss.Kind);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),miss.Status);
        client.Receive(miss,true,Now);
        Assert.Null(client.FieldResult(requestId));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.False(f.Coordinator.HasOpenTransaction);
        // 原始申请随后抵达并正常授权执行提交。
        Assert.Null(Receive(host,client.RequestField(requestId,request)!));
        outbox.Clear();
        host.Drain(Now,true,true,_=>true,(_,p)=>outbox.Add(p));
        var authorization=Assert.Single(outbox);
        Assert.Equal("authorization",authorization.Kind);
        var report=client.Receive(authorization,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        f.SyncGuestToHost();
        var reply=Receive(host,report);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void LateFieldQueryMissDoesNotOverwriteAuthorizedOrConfirmEvidence()
    {
        var f=new Fixture((core,save)=>Fixture.Track(core,save,"seed",1));
        f.SetBoth(0,Fixture.SeedItem("seed",1));
        f.AddSite("farm",3,4);
        var (host,client)=ConnectFieldChain(f);
        var request=f.PlantRequest(0,"seed",1);
        string requestId=Fixture.NewId();
        var pending=client.RequestField(requestId,request)!;
        Assert.Null(Receive(host,client.QueryField(requestId)!));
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
        Assert.Equal(NetworkStatus.Authorized,client.FieldResult(requestId));
        long reconnect=Now+40000;
        ReconnectFieldClient(host,client,reconnect);
        var retransmit=client.NextRetransmission(reconnect)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),retransmit.Status);
        Assert.Equal(report.RequestId,retransmit.RequestId);
        f.SyncGuestToHost();
        var reply=Receive(host,retransmit,now:reconnect);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(1L,f.Store.Read().Revision);
    }
}
