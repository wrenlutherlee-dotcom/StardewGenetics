using System.Globalization;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>从宿主权威模板创建继承身份的实验植株/种子物品；不提交核心或库存事务。</summary>
internal static class HostBreedingItemFactory
{
    internal static Item? CreateFromTemplate(HostGeneBankTemplate template,string saveId,
        GeneticInventorySlot output,SpeciesBindings bindings,HostBreedingBindingIndex mappings,
        Func<string,TrackedMaterial?> find)
    {
        if(!Context.IsMainPlayer||template==null||!template.Valid()||output==null||output.Quantity<=0||
            string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(output.MaterialId)||
            bindings==null||mappings==null||find==null)return null;
        string? species=mappings.UniqueSpeciesForItem(template.QualifiedItemId);
        var material=find(output.MaterialId);
        if(string.IsNullOrWhiteSpace(species)||material==null||material.State!="core.active"||
            material.Record.MaterialId!=output.MaterialId||material.Quantity!=output.Quantity||
            material.Record.Material.Kind!=GeneticMaterialKind.Individual||
            material.Record.Material.Identity.SpeciesId!=species)return null;
        Item? item=null;
        try{item=ItemRegistry.Create(template.QualifiedItemId,output.Quantity,template.Quality);}
        catch(Exception){return null;}
        if(item==null||item.QualifiedItemId!=template.QualifiedItemId||item.Stack!=output.Quantity||
            item.Stack>item.maximumStackSize())return null;
        if(item is StardewValley.Object obj&&obj.Quality!=template.Quality)return null;
        if(template.Color!=null)
        {
            if(item is not StardewValley.Object coloredSource)return null;
            var target=new Color(template.Color.Red,template.Color.Green,template.Color.Blue,
                template.Color.Alpha);
            var colored=new ColoredObject(coloredSource.ItemId,output.Quantity,target)
            {
                Quality=template.Quality
            };
            if(colored.QualifiedItemId!=template.QualifiedItemId||colored.Stack!=output.Quantity||
                colored.color.Value!=target)return null;
            item=colored;
        }
        else if(item is ColoredObject)return null;
        foreach(var pair in template.ModData)
        {
            if(pair.Key==SmapiMaterialBinding.Key)return null;
            item.modData[pair.Key]=pair.Value;
        }
        if(item.modData.ContainsKey(SmapiMaterialBinding.Key)||
            !SmapiMaterialBinding.TryBind(item,saveId,output.MaterialId,output.Quantity,
                SmapiItemFingerprint.Compute(item),null,find,species,GeneticMaterialKind.Individual))
            return null;
        return SmapiMaterialBinding.Resolve(item,saveId,find,species,GeneticMaterialKind.Individual)
            .Status==MaterialBindingStatus.Resolved?item:null;
    }
}

/// <summary>育种联合库存适配器：精确写入玩家槽并联合校验扩展记录、虚拟槽与 Core 候选。</summary>
internal sealed class HostBreedingRuntimeAdapter : IRecoverableGeneticInventoryAdapter
{
    private readonly HostJointInventoryAdapter joint;
    private readonly int moneyBefore;
    private readonly int moneyAfter;
    private readonly HostSlotMutation? moneyMutation;

    internal HostBreedingRuntimeAdapter(HostJointInventoryContext context,HostBreedingState beforeState,
        HostBreedingState afterState,HostBreedingBindingIndex mappings,
        IReadOnlyList<ObservedInventorySlot> beforeSlots,IReadOnlyList<ObservedInventorySlot> afterSlots,
        IReadOnlyDictionary<InventoryAddress,HostGeneBankTemplate>? outputTemplates,
        int moneyBefore,int moneyAfter,Action<PlayerSlotWriteStatus>? onMoneyFault=null)
    {
        if(context==null)throw new ArgumentNullException(nameof(context));
        if(mappings==null)throw new ArgumentNullException(nameof(mappings));
        if(!GeneticInventoryValidation.TryProject(context.Baseline,context.Plan,out var projected)||projected==null)
            throw new ArgumentException("Invalid breeding joint inventory plan.");
        this.moneyBefore=moneyBefore;
        this.moneyAfter=moneyAfter;
        var player=context.Player;
        var saveId=context.SaveId;
        var bindings=context.Bindings;
        var baseline=context.Baseline;
        var expected=context.Plan;
        var guard=context.Guard;
        var container="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        bool physicalApplied=false;
        IReadOnlyList<PlayerSlotWrite>? writes=null;
        bool moneyAttempted=false;
        var templates=outputTemplates??new Dictionary<InventoryAddress,HostGeneBankTemplate>();

        bool MatchesMoney(int value)=>
            Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&player.Money==value;
        HostSlotMutation? BuildMoneyMutation()
        {
            if(moneyBefore==moneyAfter)return null;
            return new HostSlotMutation(
                ()=>{
                    if(!MatchesMoney(moneyBefore))return false;
                    moneyAttempted=true;
                    player.Money=moneyAfter;
                    return MatchesMoney(moneyAfter);
                },
                ()=>{
                    if(!moneyAttempted)return true;
                    if(MatchesMoney(moneyBefore))return true;
                    if(!MatchesMoney(moneyAfter))return false;
                    player.Money=moneyBefore;
                    return MatchesMoney(moneyBefore);
                });
        }
        moneyMutation=BuildMoneyMutation();

        GeneticInventorySnapshot ReadPhysical()
        {
            if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
                !ReferenceEquals(Game1.player,player))
                throw new InvalidOperationException("Breeding inventory session unavailable.");
            var revision=physicalApplied?projected.Revision:baseline.Revision;
            var find=physicalApplied?context.Candidate:context.Current;
            var slots=physicalApplied?afterSlots:beforeSlots;
            var scan=SmapiJointInventoryScanner.ScanPlayerInventory(player,saveId,revision,bindings,find,out _,slots,
                physicalApplied?context.CandidateCarrier:context.CurrentCarrier,context.Inheritance);
            return scan.Snapshot??throw new InvalidOperationException("Invalid breeding physical inventory.");
        }

        bool VerifyAfter()
        {
            if(moneyBefore!=moneyAfter&&!MatchesMoney(moneyAfter))return false;
            var revision=projected.Revision;
            var scan=SmapiJointInventoryScanner.ScanPlayerInventory(player,saveId,revision,bindings,context.Candidate,out _,afterSlots,
                context.CandidateCarrier,context.Inheritance);
            return scan.Snapshot!=null&&scan.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots);
        }

        IReadOnlyList<PlayerSlotWrite>? PrepareWrites(GeneticInventoryPlan plan)
        {
            var scan=SmapiJointInventoryScanner.ScanPlayerInventory(player,saveId,baseline.Revision,bindings,context.Current,
                out var observations,beforeSlots,context.CurrentCarrier,context.Inheritance);
            if(scan.Snapshot==null||scan.Snapshot.Slots.Count!=baseline.Slots.Count||
                !scan.Snapshot.Slots.ToHashSet().SetEquals(baseline.Slots))return null;
            var expectedGuard=PhysicalInventoryGuard.ForPlan(baseline,plan,observations);
            if(expectedGuard==null||guard.Revision!=expectedGuard.Revision||
                !guard.Requirements.ToHashSet().SetEquals(expectedGuard.Requirements))return null;
            var covered=observations.Select(slot=>slot.Address.ContainerId)
                .Append(container).Append(HostBreeding.ContainerId)
                .Concat(plan.Changes.Where(change=>change.Address!=null)
                    .Select(change=>change.Address.ContainerId))
                .Distinct(StringComparer.Ordinal).ToArray();
            if(!guard.Matches(baseline.Revision,observations,covered,baseline.AdapterId))return null;
            var list=new List<PlayerSlotWrite>();
            foreach(var change in plan.Changes)
            {
                if(change==null||change.Address==null)return null;
                if(HostBreedingAddress.IsCanonical(change.Address))
                {
                    if(change.Before!=change.After&&change.OutputQuality!=null||change.OutputFlowerColor!=null)
                        return null;
                    continue;
                }
                if(!HostBreedingIntentValidation.PlayerAddress(change.Address)||
                    change.Address.ContainerId!=container)return null;
                if(!int.TryParse(change.Address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int slot)||
                    slot<0||slot>=player.Items.Count)return null;
                var physical=SmapiPhysicalItemSlot.Player(player,slot,()=>ReferenceEquals(player,Game1.player));
                if(!physical.Available())return null;
                var old=physical.Read();
                if(change.Before==null&&change.After!=null)
                {
                    if(old!=null||!templates.TryGetValue(change.Address,out var template))return null;
                    var replacement=HostBreedingItemFactory.CreateFromTemplate(template,saveId,change.After,
                        bindings,mappings,context.Candidate);
                    if(replacement==null||replacement.Stack!=change.After.Quantity)return null;
                    list.Add(new PlayerSlotWrite(change.Address,null,null,0,replacement));
                }
                else if(change.Before!=null&&change.After==null)
                {
                    if(old==null)return null;
                    var observed=observations.SingleOrDefault(item=>item.Address==change.Address);
                    string fingerprint=SmapiItemFingerprint.Compute(old);
                    if(observed==null||observed.PhysicalFingerprint!=fingerprint||
                        old.Stack!=change.Before.Quantity||
                        !old.modData.TryGetValue(SmapiMaterialBinding.Key,out var bindingRaw)||
                        observed.Binding!=bindingRaw)return null;
                    list.Add(new PlayerSlotWrite(change.Address,old,fingerprint,change.Before.Quantity,null));
                }
                else if(change.Before!=null&&change.After!=null)
                {
                    if(old==null||change.After.Quantity<=0||
                        change.After.Quantity>old.maximumStackSize())return null;
                    var observed=observations.SingleOrDefault(item=>item.Address==change.Address);
                    string fingerprint=SmapiItemFingerprint.Compute(old);
                    if(observed==null||observed.PhysicalFingerprint!=fingerprint||
                        old.Stack!=change.Before.Quantity||
                        !old.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
                        string.IsNullOrWhiteSpace(observed.Binding)||observed.Binding!=raw)return null;
                    string stable=SmapiItemFingerprint.Compute(old,true);
                    if(string.IsNullOrWhiteSpace(stable))return null;
                    if(change.Before.MaterialId==change.After.MaterialId)
                    {
                        if(change.After.Quantity>=change.Before.Quantity)return null;
                        list.Add(new PlayerSlotWrite(change.Address,old,fingerprint,change.Before.Quantity,null,
                            StateChange:new(change.After.Quantity,raw,raw,stable)));
                    }
                    else if(change.After.Quantity>change.Before.Quantity&&
                        templates.TryGetValue(change.Address,out var template)&&template!=null&&
                        template.Valid()&&HostStackContract.TemplateStackCompatible(template,
                            SmapiItemFingerprint.View(old),true))
                    {
                        var beforeMaterial=context.Current(change.Before.MaterialId);
                        var afterMaterial=context.Candidate(change.After.MaterialId);
                        string? species=HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(
                            bindings,old.QualifiedItemId);
                        if(beforeMaterial==null||beforeMaterial.State!="core.active"||
                            beforeMaterial.Quantity!=change.Before.Quantity||
                            beforeMaterial.Record.MaterialId!=change.Before.MaterialId||
                            beforeMaterial.Record.Material.Kind!=GeneticMaterialKind.Individual||
                            afterMaterial==null||afterMaterial.State!="core.active"||
                            afterMaterial.Quantity!=change.After.Quantity||
                            afterMaterial.Record.MaterialId!=change.After.MaterialId||
                            afterMaterial.Record.Material.Kind!=GeneticMaterialKind.Individual||
                            string.IsNullOrWhiteSpace(species)||
                            afterMaterial.Record.Material.Identity.SpeciesId!=species)return null;
                        string nextBinding=MaterialBindingCodec.Encode(new(1,saveId,change.After.MaterialId));
                        list.Add(new PlayerSlotWrite(change.Address,old,fingerprint,change.Before.Quantity,null,
                            StateChange:new(change.After.Quantity,raw,nextBinding,stable)));
                    }
                    else
                    {
                        // 材料完全消耗后释放的来源槽可在同一事务中写入新幼苗：校验来源材料已终结后整体替换物品实例。
                        if(change.After.Quantity<=0||
                            !templates.TryGetValue(change.Address,out var replacementTemplate)||
                            replacementTemplate==null||!replacementTemplate.Valid())return null;
                        var beforeMaterial=context.Current(change.Before.MaterialId);
                        var consumedMaterial=context.Candidate(change.Before.MaterialId);
                        if(beforeMaterial==null||beforeMaterial.State!="core.active"||
                            beforeMaterial.Quantity!=change.Before.Quantity||
                            beforeMaterial.Record.MaterialId!=change.Before.MaterialId||
                            beforeMaterial.Record.Material.Kind!=GeneticMaterialKind.Individual||
                            consumedMaterial==null||consumedMaterial.State!="core.consumed")return null;
                        var replacement=HostBreedingItemFactory.CreateFromTemplate(replacementTemplate,saveId,
                            change.After,bindings,mappings,context.Candidate);
                        if(replacement==null||replacement.Stack!=change.After.Quantity)return null;
                        list.Add(new PlayerSlotWrite(change.Address,old,fingerprint,change.Before.Quantity,
                            replacement));
                    }
                }
                else return null;
            }
            return list.AsReadOnly();
        }

        PlayerSlotWriteStatus ApplyPhysical(GeneticInventoryPlan plan)
        {
            if(writes==null)return PlayerSlotWriteStatus.Rejected;
            if(moneyBefore!=moneyAfter)
            {
                if(!MatchesMoney(moneyBefore)||
                    !context.Journal.RecordBreedingMoneyEvidence(plan.TransactionId,moneyBefore,moneyAfter))
                    return PlayerSlotWriteStatus.Rejected;
            }
            if(writes.Count==0)
            {
                var mutations=new List<HostSlotMutation>();
                if(moneyMutation!=null)mutations.Add(moneyMutation);
                mutations.Add(new HostSlotMutation(VerifyAfter,()=>true));
                var status=HostSlotMutationBatch.Apply(mutations);
                if(status==PlayerSlotWriteStatus.Applied)physicalApplied=true;
                return status;
            }
            var writeStatus=SmapiWritablePlayerSlots.Apply(player,writes,null,VerifyAfter,moneyMutation);
            if(writeStatus==PlayerSlotWriteStatus.Applied)physicalApplied=true;
            return writeStatus;
        }

        joint=new HostJointInventoryAdapter(baseline,expected,context.Checkpoint,context.Journal,
            ReadPhysical,ApplyPhysical,plan=>
            {
                writes=PrepareWrites(plan);
                return writes!=null;
            });
    }

    public string Id=>joint.Id;
    public GeneticInventorySnapshot Read()=>joint.Read();
    public InventoryApplyState GetApplyState(string transactionId)=>joint.GetApplyState(transactionId);
    public bool TryApply(GeneticInventoryPlan plan)=>joint.TryApply(plan);
    public bool WasRejectedCleanly(string transactionId)=>joint.WasRejectedCleanly(transactionId);
}

/// <summary>田间取苗的精确作物与产物证明。</summary>
internal sealed class HostBreedingUprootProof
{
    internal Farmer Player {get;}
    internal GameLocation Location {get;}
    internal Vector2 Tile {get;}
    internal HoeDirt Dirt {get;}
    internal Crop Crop {get;}
    internal bool IsPot {get;}
    internal string SaveId {get;}
    internal string MaterialId {get;}
    internal string SpeciesId {get;}
    internal string SeedObjectId {get;}
    internal string BindingRaw {get;}
    internal int TargetSlot {get;}
    internal HostGeneBankTemplate OutputTemplate {get;}
    internal bool TargetMerge {get;}
    internal string? TargetMaterialId {get;}
    internal int TargetQuantity {get;}
    internal string? TargetPhysicalFingerprint {get;}
    internal string? TargetBindingRaw {get;}

    internal HostBreedingUprootProof(Farmer player,GameLocation location,Vector2 tile,HoeDirt dirt,Crop crop,
        string saveId,string materialId,string speciesId,string seedObjectId,string bindingRaw,int targetSlot,
        HostGeneBankTemplate outputTemplate,bool targetMerge=false,string? targetMaterialId=null,
        int targetQuantity=0,string? targetPhysicalFingerprint=null,string? targetBindingRaw=null)
    {
        Player=player;Location=location;Tile=tile;Dirt=dirt;Crop=crop;IsPot=HostPlantSite.IsPotDirt(location,tile,dirt);
        SaveId=saveId;MaterialId=materialId;SpeciesId=speciesId;SeedObjectId=seedObjectId;
        BindingRaw=bindingRaw;TargetSlot=targetSlot;OutputTemplate=outputTemplate;
        TargetMerge=targetMerge;TargetMaterialId=targetMaterialId;TargetQuantity=targetQuantity;
        TargetPhysicalFingerprint=targetPhysicalFingerprint;TargetBindingRaw=targetBindingRaw;
    }

    private bool TargetMatches()
    {
        if(TargetSlot<0||TargetSlot>=Player.Items.Count)return false;
        if(!TargetMerge)return Player.Items[TargetSlot]==null;
        if(TargetMaterialId==null||TargetQuantity<=0||TargetPhysicalFingerprint==null||TargetBindingRaw==null)
            return false;
        var item=Player.Items[TargetSlot];
        return item!=null&&item.Stack==TargetQuantity&&
            SmapiItemFingerprint.Compute(item)==TargetPhysicalFingerprint&&
            item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)&&
            string.Equals(raw,TargetBindingRaw,StringComparison.Ordinal);
    }

    internal bool IsCurrent()
    {
        bool mainPlayer=Context.IsMainPlayer;
        bool samePlayer=ReferenceEquals(Game1.player,Player);
        bool currentLocation=ReferenceEquals(Game1.currentLocation,Location);
        bool playerLocation=ReferenceEquals(Player.currentLocation,Location);
        bool hasSaveId=!string.IsNullOrWhiteSpace(SaveId);
        bool hasMaterialId=!string.IsNullOrWhiteSpace(MaterialId);
        bool siteMatches=HostPlantSite.Matches(Location,Tile,Dirt,IsPot);
        bool cropIsOriginal=ReferenceEquals(Dirt.crop,Crop);
        bool seedMatches=Crop.netSeedIndex.Value==SeedObjectId;
        bool bindingMatches=Crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)&&raw==BindingRaw;
        bool targetSlotValid=TargetSlot>=0&&TargetSlot<Player.Items.Count;
        bool targetReady=TargetMatches();
        return HostBreedingUprootRules.IsCurrentPlant(mainPlayer,samePlayer,currentLocation,playerLocation,
            hasSaveId,hasMaterialId,siteMatches,cropIsOriginal,seedMatches,bindingMatches,targetSlotValid,
            targetReady);
    }

    /// <summary>
    /// 移除作物后仍可安全写入目标槽的证明：允许土壤作物槽已由本次取苗清空或仍为原作物；
    /// 若目标槽已被占用、地图/土壤/绑定变化或出现其他作物则拒绝，由事务批次补偿已移除的植株。
    /// </summary>
    internal bool CanWriteOutput()
    {
        bool mainPlayer=Context.IsMainPlayer;
        bool samePlayer=ReferenceEquals(Game1.player,Player);
        bool currentLocation=ReferenceEquals(Game1.currentLocation,Location);
        bool playerLocation=ReferenceEquals(Player.currentLocation,Location);
        bool hasSaveId=!string.IsNullOrWhiteSpace(SaveId);
        bool hasMaterialId=!string.IsNullOrWhiteSpace(MaterialId);
        bool siteMatches=HostPlantSite.Matches(Location,Tile,Dirt,IsPot);
        bool cropIsNull=Dirt.crop==null;
        bool cropIsOriginal=ReferenceEquals(Dirt.crop,Crop);
        bool seedMatches=Crop.netSeedIndex.Value==SeedObjectId;
        bool bindingMatches=Crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)&&raw==BindingRaw;
        bool targetSlotValid=TargetSlot>=0&&TargetSlot<Player.Items.Count;
        bool targetReady=TargetMatches();
        return HostBreedingUprootRules.CanWriteOutput(mainPlayer,samePlayer,currentLocation,playerLocation,
            hasSaveId,hasMaterialId,siteMatches,cropIsNull,cropIsOriginal,seedMatches,bindingMatches,
            targetSlotValid,targetReady);
    }
}

internal static class SmapiBreedingUprootMutation
{
    internal static PlayerSlotWriteStatus Apply(HostBreedingUprootProof proof,GeneticInventoryPlan plan,
        string saveId,SpeciesBindings bindings,HostBreedingBindingIndex mappings,
        Func<string,TrackedMaterial?> current,Func<string,TrackedMaterial?> candidate)
    {
        if(proof==null||plan==null||bindings==null||mappings==null||current==null||candidate==null||
            !proof.IsCurrent()||plan.AdapterId!=SmapiInventoryScanner.AdapterId||plan.Changes==null||
            plan.Changes.Count!=2)return PlayerSlotWriteStatus.Rejected;
        var cropAddress=HostPlantSite.Address(proof.Location,proof.Tile,proof.Dirt);
        var playerAddress=new InventoryAddress(SmapiInventoryScanner.AdapterId,
            "player:"+proof.Player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture),
            proof.TargetSlot.ToString(CultureInfo.InvariantCulture));
        var cropChange=plan.Changes.SingleOrDefault(change=>change.Address==cropAddress);
        var playerChange=plan.Changes.SingleOrDefault(change=>change.Address==playerAddress);
        if(cropChange==null||cropChange.Before==null||cropChange.After!=null||
            cropChange.Before.MaterialId!=proof.MaterialId||cropChange.Before.Quantity!=1||
            playerChange==null||playerChange.After==null||playerChange.After.Address!=playerAddress)
            return PlayerSlotWriteStatus.Rejected;
        bool mergeTarget=playerChange.Before!=null;
        if(mergeTarget)
        {
            if(!proof.TargetMerge||proof.TargetSlot<0||proof.TargetSlot>=proof.Player.Items.Count||
                playerChange.Before!.Address!=playerAddress||
                playerChange.Before.MaterialId!=proof.TargetMaterialId||
                playerChange.Before.Quantity!=proof.TargetQuantity||
                string.IsNullOrWhiteSpace(playerChange.After.MaterialId)||
                playerChange.After.MaterialId==playerChange.Before.MaterialId||
                playerChange.After.MaterialId==proof.MaterialId||
                playerChange.After.Quantity!=playerChange.Before.Quantity+1)
                return PlayerSlotWriteStatus.Rejected;
        }
        else if(playerChange.Before!=null||playerChange.After.MaterialId!=proof.MaterialId||
            playerChange.After.Quantity!=1)
            return PlayerSlotWriteStatus.Rejected;
        var before=current(proof.MaterialId);
        if(before==null||before.State!="core.active"||before.Quantity!=1)
            return PlayerSlotWriteStatus.Rejected;
        var removalProof=new SmapiPlantRemovalProof(proof.Player,proof.Location,proof.Tile,proof.Dirt,
            proof.Crop,proof.SaveId,proof.MaterialId,proof.SpeciesId,proof.SeedObjectId,proof.BindingRaw,
            "breeding-uproot",PlantRemovalReason.Destruction,false);
        var attempt=new SmapiCropRemovalAttempt(removalProof);
        bool removed=false;
        var cropMutation=new HostSlotMutation(
            ()=>{
                if(!proof.IsCurrent())return false;
                var status=attempt.TryRemove();
                if(status==PlayerSlotWriteStatus.Applied){removed=true;return true;}
                return false;
            },
            ()=>{
                if(!removed)return true;
                return attempt.TryRestore();
            });
        if(mergeTarget)
        {
            var targetItem=proof.Player.Items[proof.TargetSlot];
            if(targetItem==null||targetItem.Stack!=proof.TargetQuantity||
                SmapiItemFingerprint.Compute(targetItem)!=proof.TargetPhysicalFingerprint||
                !targetItem.modData.TryGetValue(SmapiMaterialBinding.Key,out var targetRaw)||
                targetRaw!=proof.TargetBindingRaw)
                return PlayerSlotWriteStatus.Rejected;
            var targetBefore=current(proof.TargetMaterialId!);
            var mergedAfter=candidate(playerChange.After.MaterialId!);
            if(targetBefore==null||targetBefore.State!="core.active"||
                targetBefore.Quantity!=proof.TargetQuantity||
                targetBefore.Record.MaterialId!=proof.TargetMaterialId||
                targetBefore.Record.Material.Kind!=GeneticMaterialKind.Individual||
                mergedAfter==null||mergedAfter.State!="core.active"||
                mergedAfter.Quantity!=playerChange.After.Quantity||
                mergedAfter.Record.MaterialId!=playerChange.After.MaterialId||
                mergedAfter.Record.Material.Kind!=GeneticMaterialKind.Individual)
                return PlayerSlotWriteStatus.Rejected;
            string stable=SmapiItemFingerprint.Compute(targetItem,true);
            if(string.IsNullOrWhiteSpace(stable))return PlayerSlotWriteStatus.Rejected;
            string nextBinding=MaterialBindingCodec.Encode(new(1,saveId,playerChange.After.MaterialId!));
            bool Available()=>proof.Player.Items.Count>proof.TargetSlot&&
                ReferenceEquals(proof.Player.Items[proof.TargetSlot],targetItem)&&
                SmapiItemFingerprint.Compute(targetItem,true)==stable;
            (int Stack,string? Binding) Read()=>(targetItem.Stack,
                targetItem.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)?raw:null);
            (int Stack,string? Binding) targetBeforeState=(proof.TargetQuantity,proof.TargetBindingRaw);
            (int Stack,string? Binding) targetAfterState=(playerChange.After.Quantity,nextBinding);
            var playerMutation=HostSlotMutationBatch.CreateStateMutation(Available,Read,state=>
            {
                targetItem.Stack=state.Stack;
                targetItem.modData[SmapiMaterialBinding.Key]=state.Binding!;
            },targetBeforeState,targetAfterState);
            return HostSlotMutationBatch.Apply(new[]{cropMutation,playerMutation});
        }
        var after=candidate(proof.MaterialId);
        if(after==null||after.State!="core.active"||after.Quantity!=1||
            after.Record.MaterialId!=proof.MaterialId)
            return PlayerSlotWriteStatus.Rejected;
        var item=HostBreedingItemFactory.CreateFromTemplate(proof.OutputTemplate,saveId,playerChange.After!,
            bindings,mappings,candidate);
        if(item==null||item.Stack!=1)return PlayerSlotWriteStatus.Rejected;
        var reservation=SmapiWritablePlayerSlots.ReserveEmptyOutput(proof.Player,proof.TargetSlot,item,
            requireUnbound:false,proof.CanWriteOutput);
        if(reservation==null)return PlayerSlotWriteStatus.Rejected;
        return HostSlotMutationBatch.Apply(new[]{cropMutation,reservation.Mutation});
    }
}

/// <summary>构造田间取苗联合事务适配器：验证精确地块与目标空槽并复用既有作物移除补偿。</summary>
internal static class HostBreedingUprootAdapterFactory
{
    internal static IRecoverableGeneticInventoryAdapter? Create(HostJointInventoryContext context,
        HostBreedingUprootProof proof,HostBreedingState breedingState,HostBreedingBindingIndex mappings,
        IReadOnlyList<ObservedInventorySlot> beforeSlots,IReadOnlyList<ObservedInventorySlot> afterSlots)
    {
        if(context==null||proof==null||!Context.IsMainPlayer||
            !ReferenceEquals(context.Player,Game1.player)||
            !ReferenceEquals(context.Player,proof.Player)||!proof.IsCurrent()||
            context.SaveId!=proof.SaveId||
            !GeneticInventoryValidation.Valid(context.Baseline)||
            !GeneticInventoryValidation.TryProject(context.Baseline,context.Plan,out _)||
            context.Guard==null||context.Journal==null||
            context.Plan.AdapterId!=SmapiInventoryScanner.AdapterId||context.Plan.Changes.Count!=2)
            return null;
        var cropAddress=HostPlantSite.Address(proof.Location,proof.Tile,proof.Dirt);
        string playerContainer="player:"+context.Player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        bool physicalApplied=false;

        GeneticInventorySnapshot ReadPhysical()
        {
            if(!physicalApplied&&!proof.IsCurrent())
                throw new InvalidOperationException("Uproot proof is stale.");
            long revision=physicalApplied?checked(context.Baseline.Revision+1):context.Baseline.Revision;
            var find=physicalApplied?context.Candidate:context.Current;
            var slots=physicalApplied?afterSlots:beforeSlots;
            var scan=SmapiJointInventoryScanner.Scan(context.Player,context.SaveId,revision,
                context.Bindings,find,out var observations,slots,
                physicalApplied?context.CandidateCarrier:context.CurrentCarrier,context.Inheritance);
            if(scan.Snapshot==null||scan.Issues.Count!=0)
                throw new InvalidOperationException("Uproot inventory scan is incomplete.");
            if(!physicalApplied)
            {
                var covered=observations.Select(slot=>slot.Address.ContainerId)
                    .Append(playerContainer).Append(cropAddress.ContainerId)
                    .Distinct(StringComparer.Ordinal).ToArray();
                if(!context.Guard.Matches(context.Baseline.Revision,observations,
                    covered,context.Baseline.AdapterId))
                    throw new InvalidOperationException("Uproot physical guard no longer matches.");
            }
            return scan.Snapshot;
        }

        PlayerSlotWriteStatus ApplyPhysical(GeneticInventoryPlan plan)
        {
            var status=SmapiBreedingUprootMutation.Apply(proof,plan,context.SaveId,context.Bindings,mappings,
                context.Current,context.Candidate);
            if(status==PlayerSlotWriteStatus.Applied)physicalApplied=true;
            return status;
        }

        try
        {
            return new HostJointInventoryAdapter(context.Baseline,context.Plan,
                context.Checkpoint,context.Journal,ReadPhysical,ApplyPhysical);
        }
        catch(ArgumentException){return null;}
    }
}
