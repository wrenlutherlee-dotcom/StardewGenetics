using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>
/// Alpha R05 回归：世界已种植作物自动遗传摘要、只读求值与缓存失效、物品自动悬停摘要、种质资源库连续取苗 UI 调用链。
/// </summary>
public sealed class AlphaR05UprootAndWorldHoverTests
{
    private static string ReadFile(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{B2TestSupport.RepoRoot()}.Concat(parts).ToArray()));

    [Fact]
    public void WorldCropTooltipRulesRequireLiveWorldTargetAndGeneticBindingWithoutShift()
    {
        Assert.True(WorldCropHoverSelection.CanInspect(saveLoaded:true,worldReady:true,menuOpen:false,
            localPlayer:true,showTooltips:true,itemHovered:false));
        Assert.False(WorldCropHoverSelection.CanInspect(saveLoaded:false,worldReady:true,menuOpen:false,
            localPlayer:true,showTooltips:true,itemHovered:false));
        Assert.False(WorldCropHoverSelection.CanInspect(saveLoaded:true,worldReady:false,menuOpen:false,
            localPlayer:true,showTooltips:true,itemHovered:false));
        Assert.False(WorldCropHoverSelection.CanInspect(saveLoaded:true,worldReady:true,menuOpen:true,
            localPlayer:true,showTooltips:true,itemHovered:false));
        Assert.False(WorldCropHoverSelection.CanInspect(saveLoaded:true,worldReady:true,menuOpen:false,
            localPlayer:false,showTooltips:true,itemHovered:false));
        Assert.False(WorldCropHoverSelection.CanInspect(saveLoaded:true,worldReady:true,menuOpen:false,
            localPlayer:true,showTooltips:false,itemHovered:false));
        Assert.False(WorldCropHoverSelection.CanInspect(saveLoaded:true,worldReady:true,menuOpen:false,
            localPlayer:true,showTooltips:true,itemHovered:true));


        var selection=new WorldCropHoverSelection();
        var location=new object();
        var crop=new object();
        var dirt=new object();
        // 普通未绑定作物（无遗传绑定）不成为检视目标。
        Assert.False(selection.Update(true,location,"Farm",10,12,crop,dirt,false,"472",null,out bool changed));
        Assert.False(changed);
        Assert.False(selection.IsActive);
        Assert.False(selection.Update(true,location,"Farm",10,12,crop,dirt,false,"472","",out changed));
        Assert.False(selection.IsActive);

        // 普通作物与花盆均支持；同一目标不重复触发目标变化。
        Assert.True(selection.Update(true,location,"Farm",10,12,crop,dirt,false,"472","binding-a",out changed));
        Assert.True(changed);
        Assert.True(selection.IsActive);
        Assert.True(selection.Update(true,location,"Farm",10,12,crop,dirt,false,"472","binding-a",out changed));
        Assert.False(changed);
        Assert.Same(crop,selection.Crop);
        Assert.Same(dirt,selection.Dirt);
        Assert.Equal(10,selection.TileX);
        Assert.Equal(12,selection.TileY);
        Assert.False(selection.IsPot);

        // 同一绑定换到花盆/不同土壤或另一个作物引用时必须更新目标。
        var potDirt=new object();
        Assert.True(selection.Update(true,location,"Farm",10,12,crop,potDirt,true,"472","binding-a",out changed));
        Assert.True(changed);
        Assert.True(selection.IsPot);
        Assert.Same(potDirt,selection.Dirt);
        var otherCrop=new object();
        Assert.True(selection.Update(true,location,"Farm",11,12,otherCrop,potDirt,true,"472","binding-a",out changed));
        Assert.True(changed);
        Assert.Same(otherCrop,selection.Crop);
        Assert.Equal(11,selection.TileX);

        // 绑定变化、切换地图、移出作物或菜单/退出存档门禁关闭时立即失效。
        Assert.True(selection.Update(true,location,"Farm",11,12,otherCrop,potDirt,true,"472","binding-b",out changed));
        Assert.True(changed);
        Assert.True(selection.Update(true,new object(),"Greenhouse",11,12,otherCrop,potDirt,true,"472","binding-b",out changed));
        Assert.True(changed);
        Assert.False(selection.Update(true,location,"Greenhouse",11,12,null,potDirt,true,"472","binding-b",out changed));
        Assert.True(changed);
        Assert.False(selection.IsActive);
        Assert.True(selection.Update(true,location,"Farm",10,12,crop,dirt,false,"472","binding-a",out changed));
        Assert.True(changed);
        Assert.False(selection.Update(false,location,"Farm",10,12,crop,dirt,false,"472","binding-a",out changed));
        Assert.True(changed);
        Assert.False(selection.IsActive);
        Assert.Null(selection.Crop);
    }

    [Fact]
    public void WorldCropTooltipEvaluatorReusesVisibilityAndStaysReadOnly()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        string seedId=MappedSeedItemId(catalog,B2TestSupport.SpeciesId("parsnip"));
        var material=B2TestSupport.TrackMaterial(core,core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip")),
            "world-crop-material",1);
        var lookup=B2TestSupport.Lookup(material,HostMaterialEntityKind.Plant,role:MaterialRoles.Plant,
            objectId:seedId);
        var state=new CodexSaveState{Difficulty=ResearchDifficulty.Normal};
        int speciesBefore=state.Species.Count;
        int genotypesBefore=state.Genotypes.Count;

        var normal=WorldCropTooltipEvaluator.Evaluate(lookup,seedId,catalog,core.Query,state,
            ResearchDifficulty.Normal,text,"F8");
        Assert.Equal(GeneticTooltipState.Available,normal.State);
        Assert.NotNull(normal.Suffix);
        Assert.Contains(text.Text("tooltip.species").Split('{')[0],normal.Suffix!,StringComparison.Ordinal);
        Assert.Contains("Parsnip",normal.Suffix!,StringComparison.Ordinal);
        Assert.Contains("2n",normal.Suffix!,StringComparison.Ordinal);
        Assert.Contains(text.Text("tooltip.genotype.known"),normal.Suffix!,StringComparison.Ordinal);
        Assert.Contains(text.Text("tooltip.hint").Split('{')[0],normal.Suffix!,StringComparison.Ordinal);
        Assert.DoesNotContain(text.Text("material.note.restricted"),normal.Suffix!,StringComparison.Ordinal);

        var hard=WorldCropTooltipEvaluator.Evaluate(lookup,seedId,catalog,core.Query,state,
            ResearchDifficulty.Hard,text,"F8");
        Assert.Equal(GeneticTooltipState.Restricted,hard.State);
        Assert.Contains("2n",hard.Suffix!,StringComparison.Ordinal);
        Assert.Contains(text.Text("tooltip.genotype.restricted"),hard.Suffix!,StringComparison.Ordinal);

        // 实验植株物品的合法遗传绑定同样可被 F8/检视入口识别，并复用摘要 Presenter。
        string seedlingItem=BaseOfficialContent.SeedlingQualifiedItemId("parsnip");
        var seedlingLookup=new HostMaterialEntityLookup(HostMaterialLookupStatus.Available,
            material.Record.MaterialId,material.Record.Material.Identity.SpeciesId,seedlingItem,
            HostBreeding.SeedlingRole,HostMaterialEntityKind.Item,material);
        Assert.True(GeneticEntityIdentity.Classify(seedlingLookup,catalog,seedlingItem).IsViewable);
        Assert.True(MaterialInspectEntry.Evaluate(seedlingLookup).Allowed);
        var seedlingSummary=WorldCropTooltipEvaluator.Evaluate(seedlingLookup,seedlingItem,catalog,core.Query,
            state,ResearchDifficulty.Normal,text,"F8");
        Assert.Equal(GeneticTooltipState.Available,seedlingSummary.State);
        Assert.Contains("Parsnip",seedlingSummary.Suffix!,StringComparison.Ordinal);

        var hardcore=WorldCropTooltipEvaluator.Evaluate(lookup,seedId,catalog,core.Query,state,
            ResearchDifficulty.Hardcore,text,"F8");
        Assert.Equal(GeneticTooltipState.Restricted,hardcore.State);
        Assert.NotNull(hardcore.Suffix);
        Assert.Contains(text.Text("tooltip.genotype.restricted"),hardcore.Suffix!,StringComparison.Ordinal);
        Assert.Contains(text.Text("material.note.restricted"),hardcore.Suffix!,StringComparison.Ordinal);
        Assert.DoesNotContain("2n",hardcore.Suffix!,StringComparison.Ordinal);
        Assert.DoesNotContain("F / F",hardcore.Suffix!,StringComparison.Ordinal);

        // 求值不得写入图鉴/知识/持久化状态。
        Assert.Equal(speciesBefore,state.Species.Count);
        Assert.Equal(genotypesBefore,state.Genotypes.Count);
        var stateSource=ReadFile("StardewGenetics.Base","Gameplay","WorldCropTooltipRules.cs");
        Assert.DoesNotContain("ObserveMaterial",stateSource,StringComparison.Ordinal);
        Assert.DoesNotContain("MarkSharedDirty",stateSource,StringComparison.Ordinal);
        Assert.Contains("CodexPresentation.BuildMaterial",stateSource,StringComparison.Ordinal);
        Assert.Contains("GeneticsVisibility",ReadFile("StardewGenetics.Base","Gameplay","CodexPresentation.cs"),
            StringComparison.Ordinal);

        // 普通未绑定对象/无法识别对象隐藏；显式映射但绑定损坏显示无效提示，不泄露遗传内容。
        var unbound=new HostMaterialEntityLookup(HostMaterialLookupStatus.Unbound,ObjectId:seedId,
            Role:MaterialRoles.Plant,EntityKind:HostMaterialEntityKind.Plant);
        var hidden=WorldCropTooltipEvaluator.Evaluate(unbound,seedId,catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null);
        Assert.Equal(GeneticTooltipState.Hidden,hidden.State);
        Assert.Null(hidden.Suffix);

        var ordinary=new HostMaterialEntityLookup(HostMaterialLookupStatus.InvalidBinding,
            ObjectId:"(T)Axe",EntityKind:HostMaterialEntityKind.Item);
        var ordinaryOutcome=WorldCropTooltipEvaluator.Evaluate(ordinary,"(T)Axe",catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null);
        Assert.Equal(GeneticTooltipState.Hidden,ordinaryOutcome.State);
        Assert.Null(ordinaryOutcome.Suffix);

        var broken=new HostMaterialEntityLookup(HostMaterialLookupStatus.InvalidBinding,ObjectId:seedId,
            Role:MaterialRoles.Plant,EntityKind:HostMaterialEntityKind.Plant);
        var invalid=WorldCropTooltipEvaluator.Evaluate(broken,seedId,catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null);
        Assert.Equal(GeneticTooltipState.InvalidBinding,invalid.State);
        Assert.Equal(text.Text(GeneticTooltipRules.InvalidBindingKey),invalid.Suffix);
    }

    [Fact]
    public void WorldHoverRuntimeUsesSmapiCursorTileRenderHudAndCacheInvalidation()
    {
        string runtime=ReadFile("StardewGenetics.Base","Ui","WorldCropTooltipRuntime.cs");
        foreach(string marker in new[]
                {
                    "codexRuntime.Hover.RecentAt(Game1.getMouseX(),Game1.getMouseY()) is Item",
                    "helper.Input.GetCursorPosition()","cursor.Tile","Game1.currentLocation",
                    "location.terrainFeatures.TryGetValue","feature is HoeDirt","location.Objects.TryGetValue",
                    "obj is IndoorPot","IClickableMenu.drawHoverText(e.SpriteBatch,activeSuffix,Game1.smallFont)",
                    "Game1.activeClickableMenu!=null","Context.ScreenId==0","config.ShowGeneticTooltips",
                    "inspection.InspectEntity(BaseOfficialContent.OwnerId,selectedCrop)",
                    "summaryCache.TryGet(selectedCrop","summaryCache.Set(selectedCrop","summaryCache.Clear()",
                    "inspection.InspectionRevision","codexRuntime.CacheVersion",
                    "ReferenceEquals(selection.Location,Game1.currentLocation)",
                    "selection.Update(allowed,location,locationName,tileX,tileY,crop,dirt,pot",
                    "OnSaveLoaded()","OnReturnedToTitle()","OnHostSaveSessionChanged()"
                })
            Assert.Contains(marker,runtime,StringComparison.Ordinal);
        Assert.DoesNotContain("helper.Input.IsDown",runtime,StringComparison.Ordinal);
        // 光标定位必须使用实际悬停地块，不得使用 GrabTile 或玩家工具作用距离。
        Assert.DoesNotContain("cursor.GrabTile",runtime,StringComparison.Ordinal);
        Assert.DoesNotContain("GetToolLocation",runtime,StringComparison.Ordinal);
        Assert.DoesNotContain("tileWithinRadiusOfPlayer",runtime,StringComparison.Ordinal);
        // 悬停只读：不写入、不绑定、不提交事务。
        foreach(string forbidden in new[]
                {
                    "ObserveMaterial","MarkSharedDirty","modData[","TryBind","SubmitOperation",
                    "SubmitGeneBankOperation","WriteSaveData","File.Write","File.Read","CreateBinding"
                })
            Assert.DoesNotContain(forbidden,runtime,StringComparison.Ordinal);

        string entry=ReadFile("StardewGenetics.Base","ModEntry.cs");
        foreach(string marker in new[]
                {
                    "worldCropTooltip=new WorldCropTooltipRuntime(helper,Monitor,config,codexRuntime);",
                    "helper.Events.Display.RenderedHud+=OnRenderedHud;",
                    "worldCropTooltip?.OnSaveLoaded();","worldCropTooltip?.OnReturnedToTitle();",
                    "worldCropTooltip?.OnHostSaveSessionChanged();","worldCropTooltip?.OnUpdateTicked();",
                    "worldCropTooltip?.AttachHost(api,entityInspection);","private void OnRenderedHud(object? sender,RenderedHudEventArgs e)=>worldCropTooltip?.Draw(e);"
                })
            Assert.Contains(marker,entry,StringComparison.Ordinal);
        // 自动追加绘制摘要，不修改原始物品描述或引入 Shift 门禁。
        string hook=ReadFile("StardewGenetics.Base","Ui","SmapiTooltipHook.cs");
        Assert.DoesNotContain("DescriptionPostfix",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("__args",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("__state",hook,StringComparison.Ordinal);
        Assert.Contains("HoverPrefix(ref StringBuilder text,Item? hoveredItem)",hook,StringComparison.Ordinal);
        Assert.Contains("text=new StringBuilder(combined);",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("summaryModifier",hook,StringComparison.Ordinal);
        Assert.Contains("suffixProvider?.Invoke(hoveredItem)",hook,StringComparison.Ordinal);
        Assert.Contains("GeneticTooltipRules.AppendSummary",hook,StringComparison.Ordinal);
        Assert.Contains("parameter.ParameterType==typeof(StringBuilder)",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("SButton",hook,StringComparison.Ordinal);
        Assert.Contains("HoverPrefix",hook,StringComparison.Ordinal);
        Assert.Contains("drawHoverText",hook,StringComparison.Ordinal);
        Assert.Contains("method.Name!=\"drawHoverText\"",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("harmony.Patch(method,postfix",hook,StringComparison.Ordinal);
    }

    private static string MappedSeedItemId(GeneticsCatalog catalog,string speciesId)=>
        catalog.Bindings.First(binding=>binding.AdapterId=="stardew"&&
            binding.Role==MaterialRoles.Seed&&binding.SpeciesId==speciesId&&
            binding.CarrierDefinitionId==null&&binding.ObjectId.StartsWith("(O)",StringComparison.Ordinal)).ObjectId;

    private sealed class FakeGeneBankHost : IGeneBankOperations
    {
        internal GeneBankViewSource Source {get;set;}
        internal List<HostGeneBankRequest> Requests {get;}=new();
        internal Dictionary<string,HostGeneBankOperationResult> Results=new(StringComparer.Ordinal);
        internal Dictionary<string,string> RequestKeys=new(StringComparer.Ordinal);
        internal Dictionary<string,int> Withdrawn=new(StringComparer.Ordinal);
        internal HashSet<int> OccupiedSlots=new();
        internal int SlotCapacity=12;
        internal bool ForceNoSpace;
        internal bool ForceInsufficient;

        internal FakeGeneBankHost(params (string Id,int Quantity)[] records)
        {
            Source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,1,1,
                records.Select(record=>MakeRecord(record.Id,record.Quantity)).ToArray(),
                Array.Empty<GeneBankInventoryItem>(),true,false,null);
        }

        internal static GeneBankRecordView MakeRecord(string id,int quantity)
        {
            var text=B2TestSupport.EnglishText();
            return new GeneBankRecordView
            {
                RecordId=id,MaterialId=id,ItemName=id+" Seeds",Quantity=quantity,Quality=0,
                QualityLabel=GeneBankPresentation.QualityLabel(0,text),Protected=false,
                SpeciesId="species.parsnip",SpeciesName="Parsnip",RoleLabel="Seed",
                Knowledge=KnowledgeLevel.Mastered,KnowledgeLabel="Mastered",
                PloidyVisible=true,VisiblePloidy=2,VisiblePloidyText="2n",
                GenotypeAllowed=true,GenotypeVisible=true,VisibleGenotypeKey="gen-"+id,
                VisibleGenotypeText="gen",VisibleAlleleText="gen",LineageAllowed=true,
                VisibleLineageKey="lineage-"+id,VisibleLineageText="Known",VisibleGeneration=1,
                VisibleGenerationText="Generation 1",PhenotypeSignature="phenotype",
                SearchText=id+" Seeds Parsnip",Detail=new MaterialDetailViewModel("Details",id+" Seeds",
                    "Mastered","",Array.Empty<PresentationSection>(),"Help")
            };
        }

        public HostGeneBankOperationResult Submit(HostGeneBankRequest request)
        {
            Requests.Add(request);
            string key=string.Join("|",(int)request.Action,request.RecordId,request.TargetSlot,request.Quantity,
                request.ExpectedQuantity,request.ExpectedMaterialId,request.ExpectedCoreRevision,
                request.ExpectedBankRevision,request.ConfirmationToken,request.ManualOperation);
            if(RequestKeys.TryGetValue(request.RequestId,out var priorKey))
            {
                if(priorKey!=key)return new HostGeneBankOperationResult(HostOperationStatus.Rejected,"host.request.conflict");
                return Results[request.RequestId] is {Status:HostOperationStatus.Completed} prior
                    ?prior with {Status=HostOperationStatus.Reused}
                    :Results[request.RequestId];
            }
            HostGeneBankOperationResult result;
            if(request.ExpectedCoreRevision!=Source.CoreRevision||request.ExpectedBankRevision!=Source.BankRevision)
                result=new(HostOperationStatus.Rejected,"host.bank.stale");
            else if(ForceInsufficient)
                result=new(HostOperationStatus.Rejected,"host.bank.invalid_quantity");
            else
            {
                var record=Source.Records.FirstOrDefault(item=>item.RecordId==request.RecordId);
                if(record==null)result=new(HostOperationStatus.Rejected,"host.bank.record_missing");
                else if(request.Quantity<=0||request.Quantity>record.Quantity||request.ExpectedQuantity!=record.Quantity)
                    result=new(HostOperationStatus.Rejected,"host.bank.invalid_quantity");
                else
                {
                    int target=request.TargetSlot;
                    if(target<0)
                    {
                        target=Enumerable.Range(0,SlotCapacity).FirstOrDefault(slot=>!OccupiedSlots.Contains(slot),-1);
                    }
                    else if(target>=SlotCapacity||OccupiedSlots.Contains(target))target=-1;
                    if(ForceNoSpace||target<0)result=new(HostOperationStatus.Rejected,"host.bank.no_space");
                    else
                    {
                        bool whole=request.Quantity==record.Quantity;
                        string outputMaterial=whole?record.MaterialId:"out-"+request.RequestId;
                        var remaining=Source.Records.Where(item=>item.RecordId!=record.RecordId).ToList();
                        if(!whole)
                            remaining.Add(MakeRecord(record.RecordId,record.Quantity-request.Quantity));
                        Source=Source with
                        {
                            CoreRevision=Source.CoreRevision+1,BankRevision=Source.BankRevision+1,
                            Records=remaining.OrderBy(item=>item.RecordId,StringComparer.Ordinal).ToArray()
                        };
                        OccupiedSlots.Add(target);
                        Withdrawn[outputMaterial]=Withdrawn.GetValueOrDefault(outputMaterial)+request.Quantity;
                        result=new HostGeneBankOperationResult(HostOperationStatus.Completed,TargetSlot:target,
                            AffectedRecordIds:new[]{record.RecordId});
                    }
                }
            }
            RequestKeys[request.RequestId]=key;
            if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused or
                HostOperationStatus.Rejected or HostOperationStatus.RecoveryRequired)
                Results[request.RequestId]=result;
            return result;
        }
    }

    private static GeneBankViewModel CreateViewModel(FakeGeneBankHost host,GeneBankFavoritesState favorites,
        Func<string>? requestIds=null)
    {
        return new GeneBankViewModel(()=>host.Source,host,favorites,"player-1",null,
            B2TestSupport.EnglishText(),requestIds??(()=>Guid.NewGuid().ToString("N")));
    }

    [Fact]
    public void GeneBankUiConsecutiveWithdrawalsSameMaterialAlternatingReopenAndReloadStayConserved()
    {
        // 同一资源库界面连续成功取苗 10 次（不同材料）。
        var host=new FakeGeneBankHost(Enumerable.Range(0,10).Select(i=>("mat-"+i,2)).ToArray());
        var favorites=new GeneBankFavoritesState();
        var vm=CreateViewModel(host,favorites);
        int total=host.Source.Records.Sum(record=>record.Quantity);
        for(int i=0;i<10;i++)
        {
            string id="mat-"+i;
            var item=vm.Entries.Single(entry=>entry.RecordId==id);
            vm.WithdrawStack(item);
            Assert.DoesNotContain("unavailable",vm.StatusMessage,StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(id,vm.Entries.Select(entry=>entry.RecordId));
        }
        Assert.Equal(10,host.Requests.Count);
        Assert.Equal(10,host.Requests.Select(request=>request.RequestId).Distinct().Count());
        Assert.True(vm.Entries.Count==0,"remaining first: "+string.Join(",",vm.Entries.Select(entry=>entry.RecordId)));
        Assert.Equal(total,host.Withdrawn.Values.Sum());
        Assert.All(host.Requests,request=>
        {
            Assert.True(request.ManualOperation);
            Assert.Equal((long)host.Requests.IndexOf(request)+1,request.ExpectedCoreRevision);
            Assert.Equal((long)host.Requests.IndexOf(request)+1,request.ExpectedBankRevision);
        });

        // 同一材料连续取苗 10 次（每次取 1 个，跨 10 次事务保留剩余库存与绑定）。
        var sameHost=new FakeGeneBankHost(("same-material",10));
        var sameVm=CreateViewModel(sameHost,favorites);
        sameVm.WithdrawQuantityText="1";
        for(int i=0;i<10;i++)
        {
            var item=sameVm.Entries.Single();
            Assert.Equal(10-i,item.View.Quantity);
            sameVm.WithdrawQuantity(item);
            Assert.DoesNotContain("invalid",sameVm.StatusMessage,StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("unavailable",sameVm.StatusMessage,StringComparison.OrdinalIgnoreCase);
        }
        Assert.Equal(10,sameHost.Requests.Count);
        Assert.Equal(10,sameHost.Requests.Select(request=>request.RequestId).Distinct().Count());
        Assert.All(sameHost.Requests,request=>Assert.Equal(1,request.Quantity));
        Assert.Equal(Enumerable.Range(1,10).Reverse(),sameHost.Requests.Select(request=>request.ExpectedQuantity));
        Assert.True(sameVm.Entries.Count==0,"remaining same: "+string.Join(",",sameVm.Entries.Select(entry=>entry.RecordId)));
        Assert.Equal(10,sameHost.Withdrawn.Values.Sum());

        // 不同材料交替取苗。
        var altHost=new FakeGeneBankHost(("a",5),("b",5));
        var altVm=CreateViewModel(altHost,favorites);
        altVm.WithdrawQuantityText="1";
        for(int i=0;i<10;i++)
        {
            string id=i%2==0?"a":"b";
            var item=altVm.Entries.Single(entry=>entry.RecordId==id);
            altVm.WithdrawQuantity(item);
        }
        Assert.Equal(10,altHost.Requests.Count);
        Assert.Equal(5,altHost.Requests.Count(request=>request.RecordId=="a"));
        Assert.Equal(5,altHost.Requests.Count(request=>request.RecordId=="b"));
        Assert.True(altVm.Entries.Count==0,"remaining alt: "+string.Join(",",altVm.Entries.Select(entry=>entry.RecordId)));
        Assert.Equal(10,altHost.Withdrawn.Values.Sum());

        // 关闭并重新打开资源库（重新创建视图模型）后继续取苗；模拟保存重载后新视图模型继续使用新修订。
        var reopenHost=new FakeGeneBankHost(("r1",2),("r2",2),("r3",2));
        var firstVm=CreateViewModel(reopenHost,favorites);
        firstVm.WithdrawStack(firstVm.Entries.Single(entry=>entry.RecordId=="r1"));
        var reopenedVm=CreateViewModel(reopenHost,favorites);
        reopenedVm.WithdrawStack(reopenedVm.Entries.Single(entry=>entry.RecordId=="r2"));
        // 复用同一持久化快照（版本/剩余记录）创建新视图模型模拟读档后会话。
        long bankRevisionBeforeReload=reopenHost.Source.BankRevision;
        var reloadedVm=CreateViewModel(reopenHost,favorites);
        Assert.Equal(bankRevisionBeforeReload,reopenHost.Source.BankRevision);
        reloadedVm.WithdrawStack(reloadedVm.Entries.Single(entry=>entry.RecordId=="r3"));
        Assert.True(reopenHost.Source.Records.Count==0,"remaining reopen: "+string.Join(",",reopenHost.Source.Records.Select(entry=>entry.RecordId)));
        Assert.Equal(6,reopenHost.Withdrawn.Values.Sum());
        Assert.Equal(3,reopenHost.Requests.Select(request=>request.RequestId).Distinct().Count());
    }

    [Fact]
    public void GeneBankUiFailureRecoveryRejectsInsufficientResourcesAndKeepsDuplicateRequestsIdempotent()
    {
        var favorites=new GeneBankFavoritesState();
        // 背包空间不足失败后恢复空间并再次取苗。
        var host=new FakeGeneBankHost(("space-test",3));
        host.ForceNoSpace=true;
        var vm=CreateViewModel(host,favorites);
        vm.WithdrawStack(vm.Entries.Single());
        Assert.Contains("space",vm.StatusMessage,StringComparison.OrdinalIgnoreCase);
        Assert.Single(vm.Entries);
        Assert.Empty(host.Withdrawn);
        Assert.Single(host.Requests);
        host.ForceNoSpace=false;
        vm.WithdrawStack(vm.Entries.Single());
        Assert.Empty(vm.Entries);
        Assert.Equal(3,host.Withdrawn["space-test"]);
        Assert.Equal(2,host.Requests.Count);
        Assert.NotEqual(host.Requests[0].RequestId,host.Requests[1].RequestId);
        Assert.Equal(1L,host.Requests[1].ExpectedCoreRevision);
        Assert.Equal(1L,host.Requests[1].ExpectedBankRevision);

        // 资源不足时正确拒绝且不改动库存/修订。
        var insufficient=new FakeGeneBankHost(("insufficient",2));
        insufficient.ForceInsufficient=true;
        var insufficientVm=CreateViewModel(insufficient,favorites);
        var revisionBefore=insufficient.Source.CoreRevision;
        insufficientVm.WithdrawStack(insufficientVm.Entries.Single());
        Assert.Single(insufficientVm.Entries);
        Assert.Equal(revisionBefore,insufficient.Source.CoreRevision);
        Assert.Empty(insufficient.Withdrawn);
        Assert.Contains("valid quantity",insufficientVm.StatusMessage,StringComparison.OrdinalIgnoreCase);

        // 重复提交同一事务请求按请求标识幂等（不重复扣除/交付）。
        var dupHost=new FakeGeneBankHost(("dup",2));
        var dupVm=CreateViewModel(dupHost,favorites,()=>"duplicate-request");
        dupVm.WithdrawStack(dupVm.Entries.Single());
        Assert.Equal(2,dupHost.Withdrawn["dup"]);
        Assert.Empty(dupHost.Source.Records);
        var original=dupHost.Requests[0];
        int before=dupHost.Requests.Count;
        // 同一请求标识再次提交相同请求由 Host 返回 Reused；不新增写入或数量。
        var previousResult=dupHost.Submit(original);
        Assert.Equal(HostOperationStatus.Reused,previousResult.Status);
        Assert.Equal(before+1,dupHost.Requests.Count);
        Assert.Equal(2,dupHost.Withdrawn["dup"]);
        Assert.Empty(dupHost.Source.Records);
    }
}
