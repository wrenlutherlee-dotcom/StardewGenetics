using System.Text.RegularExpressions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Base.Tests;

/// <summary>Alpha R05-R2 专项：背包/箱子遗传详情只读检视、关闭恢复原界面与育种批次一键领取/列表收敛。</summary>
public sealed class AlphaR05R2BaseTests
{
    private static string ReadBase(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{B2TestSupport.BaseDirectory()}.Concat(parts).ToArray()))
            .Replace("\r\n","\n");

    private static HostBreedingBatchView Batch(string id,string status,long submitted,long ready,
        int attempts,int outputs,int claimed=0)=>new(id,"Self",B4PredictionEnv.SelfRule,B4PredictionEnv.SpeciesId,
            Enum.Parse<HostBreedingBatchStatus>(status),submitted,ready,attempts,outputs,
            Array.Empty<HostBreedingParentView>(),Array.Empty<HostBreedingAttemptView>(),
            Array.Empty<HostBreedingOutputView>())
        {ClaimedOutputCount=claimed};

    [Fact]
    public void InventoryInspectTargetOnlySelectsLiveHoveredInventoryItem()
    {
        var item=new object();
        var other=new object();
        Assert.True(InventoryInspectTarget.IsInventoryMenu(true,false,0,0));
        Assert.True(InventoryInspectTarget.IsInventoryMenu(false,true,0,0));
        Assert.False(InventoryInspectTarget.IsInventoryMenu(false,true,1,0));
        Assert.False(InventoryInspectTarget.IsInventoryMenu(false,false,0,0));
        Assert.Same(item,InventoryInspectTarget.Select(true,item,_=>true));
        Assert.Null(InventoryInspectTarget.Select<object>(true,null,_=>true));
        Assert.Null(InventoryInspectTarget.Select(true,other,_=>false));
        Assert.Null(InventoryInspectTarget.Select(false,item,_=>true));
        // 工具/非遗传物品仍会交给 MaterialInspectEntry 拒绝，空槽直接无目标；不创建绑定。
        var lookup=new HostMaterialEntityLookup(HostMaterialLookupStatus.Unbound,ObjectId:"(T)Axe");
        Assert.False(MaterialInspectEntry.Evaluate(lookup).Allowed);
        var emptyLookup=new HostMaterialEntityLookup(HostMaterialLookupStatus.Unavailable);
        Assert.False(MaterialInspectEntry.Evaluate(emptyLookup).Allowed);

        string runtime=ReadBase("CodexRuntime.cs");
        Assert.Contains("internal static bool IsVanillaInventoryOpen()",runtime,StringComparison.Ordinal);
        Assert.Contains("gameMenu.currentTab==GameMenu.inventoryTab",runtime,StringComparison.Ordinal);
        Assert.Contains("ResolveOpenInventoryHoveredItem",runtime,StringComparison.Ordinal);
        int inventoryResolver=runtime.IndexOf("internal Item? ResolveOpenInventoryHoveredItem()",StringComparison.Ordinal);
        int inventoryResolverEnd=runtime.IndexOf("internal object? ResolveInspectTarget()",inventoryResolver,StringComparison.Ordinal);
        string resolver=runtime[inventoryResolver..inventoryResolverEnd];
        Assert.Contains("page.inventory.getItemAt(Game1.getMouseX(),Game1.getMouseY())",resolver,StringComparison.Ordinal);
        Assert.Contains("InventoryInspectTarget.Select",resolver,StringComparison.Ordinal);
        Assert.Contains("player.Items.Any(slot=>ReferenceEquals(slot,item))",resolver,StringComparison.Ordinal);
        Assert.Contains("Game1.activeClickableMenu is ItemGrabMenu grab",resolver,StringComparison.Ordinal);
        Assert.Contains("ResolveHoveredContainerItem(grab.ItemsToGrabMenu)",resolver,StringComparison.Ordinal);
        Assert.Contains("ResolveHoveredContainerItem(grab.inventory)",resolver,StringComparison.Ordinal);
        Assert.Contains("menu.actualInventory.Any(slot=>ReferenceEquals(slot,item))",resolver,StringComparison.Ordinal);
        Assert.DoesNotContain("CursorSlotItem",resolver,StringComparison.Ordinal);
        Assert.DoesNotContain("CurrentItem",resolver,StringComparison.Ordinal);
        int targetStart=runtime.IndexOf("internal object? ResolveInspectTarget()",StringComparison.Ordinal);
        int targetEnd=runtime.IndexOf("private static bool IsLiveInspectedItem",targetStart,StringComparison.Ordinal);
        string target=runtime[targetStart..targetEnd];
        Assert.Contains("if(IsVanillaInspectMenuOpen())return ResolveOpenInventoryHoveredItem();",target,StringComparison.Ordinal);
        Assert.Contains("if(Game1.activeClickableMenu!=null)return null;",target,StringComparison.Ordinal);
        Assert.Contains("HoeDirt",target,StringComparison.Ordinal);
        Assert.Contains("IndoorPot",target,StringComparison.Ordinal);
        Assert.Contains("Hover.RecentAt(Game1.getMouseX(),Game1.getMouseY())",target,StringComparison.Ordinal);

        string entry=ReadBase("ModEntry.cs");
        int pressed=entry.IndexOf("private void OnButtonPressed",StringComparison.Ordinal);
        int inspect=entry.IndexOf("MatchKey(config.InspectKey",pressed,StringComparison.Ordinal);
        int menuGuard=entry.IndexOf("if(Game1.activeClickableMenu!=null)return;",pressed,StringComparison.Ordinal);
        Assert.True(inspect>pressed&&menuGuard>inspect,"检视键必须在菜单拦截前放行");
        Assert.Contains("if(!Game1.player.IsLocalPlayer)return;",entry[pressed..inspect],StringComparison.Ordinal);
        Assert.Contains("var inventoryOpen=CodexRuntime.IsVanillaInspectMenuOpen();",entry,StringComparison.Ordinal);
        Assert.Contains("returnMenu:inventoryOpen?Game1.activeClickableMenu:null",entry,StringComparison.Ordinal);
        Assert.DoesNotContain("ButtonReleased",entry,StringComparison.Ordinal);
        Assert.DoesNotContain("OnButtonReleased",entry,StringComparison.Ordinal);
        Assert.DoesNotContain("pendingInspectShift",entry,StringComparison.Ordinal);
        Assert.Equal("LeftShift",BaseConfig.DefaultInspectKey);
        int openCalls=Regex.Matches(entry,@"browserUi\.OpenMaterialDetail\(").Count;
        Assert.Equal(1,openCalls);

        string ui=ReadBase("Ui","GeneticsBrowserUi.cs");
        Assert.Contains("IClickableMenu? returnMenu=null",ui,StringComparison.Ordinal);
        Assert.Contains("returnMenu.AddDependency();",ui,StringComparison.Ordinal);
        Assert.Contains("screen.ReturnMenu=detached;",ui,StringComparison.Ordinal);
        Assert.Contains("Game1.activeClickableMenu=returnMenu;",ui,StringComparison.Ordinal);
        Assert.Contains("returnMenu.RemoveDependency();",ui,StringComparison.Ordinal);
        Assert.Contains("closedMenu",ui,StringComparison.Ordinal);
        // 背包详情分支不得调用 exitThisMenu 销毁原背包。
        int retain=ui.IndexOf("if(returnMenu!=null&&ReferenceEquals(Game1.activeClickableMenu,returnMenu))",StringComparison.Ordinal);
        int elseBranch=ui.IndexOf("exitThisMenu(false)",retain,StringComparison.Ordinal);
        Assert.True(retain>0&&elseBranch>retain);
        Assert.Contains("detached=returnMenu;",ui[retain..elseBranch],StringComparison.Ordinal);

        // 自动摘要仅修改当前绘制结果；默认 LeftShift 继续打开详情而非控制摘要。
        string tooltipHook=ReadBase("Ui","SmapiTooltipHook.cs");
        Assert.Contains("HoverPrefix(ref StringBuilder text,Item? hoveredItem)",tooltipHook,StringComparison.Ordinal);
        Assert.Contains("text=new StringBuilder(combined);",tooltipHook,StringComparison.Ordinal);
        Assert.DoesNotContain("DescriptionPostfix",tooltipHook,StringComparison.Ordinal);
        Assert.DoesNotContain("__args",tooltipHook,StringComparison.Ordinal);
        Assert.DoesNotContain("LeftShift",tooltipHook,StringComparison.Ordinal);
        string world=ReadBase("Ui","WorldCropTooltipRuntime.cs");
        Assert.Contains("Draw(RenderedHudEventArgs",world,StringComparison.Ordinal);
        Assert.DoesNotContain("LeftShift",world,StringComparison.Ordinal);
    }

    [Fact]
    public void OneClickClaimIteratesInStableOrderStopsOnFailureAndKeepsSuccessfulResults()
    {
        var harness=new B4ViewModelHarness(null);
        var batches=new List<HostBreedingBatchView>{
            Batch("b2","Ready",5,6,2,2),
            Batch("b1","Ready",3,4,1,1),
            Batch("b3","Ready",5,6,1,1),
            Batch("b4","InProgress",5,9,1,1),
            Batch("b5","Ready",5,6,1,0),
            Batch("b6","Claimed",1,2,1,1,1),
            Batch("b7","Ready",5,6,2,2,1),
            Batch("b8","Failed",1,2,1,1)
        };
        harness.Source=harness.Source with {Batches=batches,CoreRevision=1,BreedingRevision=1};
        harness.Vm.Refresh();
        Assert.True(harness.Vm.CanClaimAll);
        Assert.Equal("Claim all",harness.Vm.ClaimAllLabel);
        // 已终结/部分领取批次摘要正确显示。
        var partialEntry=harness.Vm.Batches.Single(entry=>entry.BatchId=="b7");
        Assert.Equal(1,partialEntry.RemainingOutputCount);
        Assert.True(partialEntry.CanClaim);
        Assert.Contains("claimed 1",partialEntry.Summary,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(harness.Vm.Batches,entry=>entry.BatchId=="b6");
        Assert.DoesNotContain(harness.Vm.Batches,entry=>entry.BatchId=="b8");

        var submitted=new List<string>();
        bool recurseOnce=true;
        harness.Operations.Handler=request=>
        {
            submitted.Add(request.BatchId!);
            if(recurseOnce)
            {
                recurseOnce=false;
                // 领取进行中再次触发一键领取必须被防重入守卫忽略。
                harness.Vm.ClaimAllBatches();
            }
            if(request.BatchId=="b2")
                return new HostBreedingOperationResult(HostOperationStatus.Rejected,"host.breeding.no_space");
            var current=harness.Source.Batches!.ToArray();
            int index=Array.FindIndex(current,item=>item.BatchId==request.BatchId);
            var target=current[index];
            int remaining=target.RemainingOutputCount;
            current[index]=target with {Status=HostBreedingBatchStatus.Claimed,ClaimedOutputCount=target.OutputCount};
            harness.Source=harness.Source with {Batches=current,
                CoreRevision=harness.Source.CoreRevision+1,BreedingRevision=harness.Source.BreedingRevision+1};
            return new HostBreedingOperationResult(HostOperationStatus.Completed,BatchId:request.BatchId,
                CreatedCount:remaining,OutputCount:remaining);
        };
        harness.Vm.ClaimAllBatches();
        // 稳定顺序：SubmittedDay, ReadyDay, BatchId；b1 成功后 b2 因背包不足失败并停止后续（b3/b7 不再尝试）。
        Assert.Equal(new[]{"b1","b2"},submitted);
        Assert.Equal(2,harness.Operations.Requests.Count);
        Assert.All(harness.Operations.Requests,request=>Assert.Equal(HostBreedingAction.ClaimBatch,request.Action));
        Assert.True(harness.Vm.LastActionFailed);
        Assert.Contains("Claimed 1 batch(es), 1 product(s).",harness.Vm.LastActionLabel,StringComparison.Ordinal);
        Assert.Contains("Stopped:",harness.Vm.LastActionLabel,StringComparison.Ordinal);
        Assert.Contains("Not enough empty backpack slots",harness.Vm.LastActionLabel,StringComparison.OrdinalIgnoreCase);
        // 统一刷新：已成功领取的 b1 退出列表，失败与未尝试批次保留。
        Assert.DoesNotContain(harness.Vm.Batches,entry=>entry.BatchId=="b1");
        Assert.Contains(harness.Vm.Batches,entry=>entry.BatchId=="b2");
        Assert.Contains(harness.Vm.Batches,entry=>entry.BatchId=="b3");
        Assert.Contains(harness.Vm.Batches,entry=>entry.BatchId=="b7");
        Assert.Contains(harness.Vm.Batches,entry=>entry.BatchId=="b4");
        Assert.True(harness.Vm.CanClaimAll);
    }

    [Fact]
    public void OneClickClaimSuccessDisablesWhenEmptyAndRejectsRepeatedClicks()
    {
        var harness=new B4ViewModelHarness(null);
        var batches=new List<HostBreedingBatchView>{
            Batch("b2","Ready",5,6,2,2),
            Batch("b1","Ready",3,4,1,1),
            Batch("b7","Ready",5,6,2,2,1),
            Batch("b4","InProgress",1,9,1,1),
            Batch("b5","Ready",5,6,1,0)
        };
        harness.Source=harness.Source with {Batches=batches};
        harness.Vm.Refresh();
        var submitted=new List<string>();
        harness.Operations.Handler=request=>
        {
            submitted.Add(request.BatchId!);
            var current=harness.Source.Batches!.ToArray();
            int index=Array.FindIndex(current,item=>item.BatchId==request.BatchId);
            var target=current[index];
            int remaining=target.RemainingOutputCount;
            current[index]=target with {Status=HostBreedingBatchStatus.Claimed,ClaimedOutputCount=target.OutputCount};
            harness.Source=harness.Source with {Batches=current,
                CoreRevision=harness.Source.CoreRevision+1,BreedingRevision=harness.Source.BreedingRevision+1};
            return new HostBreedingOperationResult(HostOperationStatus.Completed,BatchId:request.BatchId,
                CreatedCount:remaining,OutputCount:remaining);
        };
        harness.Vm.ClaimAllBatches();
        Assert.Equal(new[]{"b1","b2","b7"},submitted);
        Assert.Equal(1,harness.Operations.Requests.Count(request=>request.BatchId=="b7"));
        Assert.False(harness.Vm.LastActionFailed);
        Assert.Contains("Claimed 3 batch(es), 4 product(s).",harness.Vm.LastActionLabel,StringComparison.Ordinal);
        // 全部可领取批次完成后按钮置灰；未完成/无产物批次保留但不可一键领取。
        Assert.False(harness.Vm.CanClaimAll);
        Assert.Equal(0.45f,harness.Vm.ClaimAllOpacity);
        Assert.Contains(harness.Vm.Batches,entry=>entry.BatchId=="b4");
        Assert.Contains(harness.Vm.Batches,entry=>entry.BatchId=="b5");
        submitted.Clear();
        harness.Vm.ClaimAllBatches();
        Assert.Empty(submitted);
        Assert.Contains("No claimable batches.",harness.Vm.LastActionLabel,StringComparison.Ordinal);

        // 单批领取保持不变，只提交指定批次。
        var b4=harness.Vm.Batches.Single(entry=>entry.BatchId=="b4");
        Assert.False(b4.CanClaim);
        // 无写权限（客机/只读）时一键领取不可用且不提交事务。
        harness.Source=harness.Source with {CanWrite=false,IsGuestReadOnly=true,ReadOnlyReason="host only"};
        harness.Vm.Refresh();
        Assert.False(harness.Vm.CanClaimAll);
        Assert.Equal(0.45f,harness.Vm.ClaimAllOpacity);
        harness.Vm.ClaimAllBatches();
        Assert.Empty(submitted);

        // 视图模型/视图/本地化接线：批次列表顶部一键领取按钮、绑定属性与中英对称键。
        string model=ReadBase("Gameplay","BreedingViewModels.cs");
        Assert.Contains("public void ClaimAllBatches()",model,StringComparison.Ordinal);
        Assert.Contains("if(claimingAll)return;",model,StringComparison.Ordinal);
        Assert.Contains(".OrderBy(entry=>entry.Batch.SubmittedDay)",model,StringComparison.Ordinal);
        Assert.Contains(".ThenBy(entry=>entry.Batch.ReadyDay)",model,StringComparison.Ordinal);
        Assert.Contains(".ThenBy(entry=>entry.Batch.BatchId,StringComparer.Ordinal)",model,StringComparison.Ordinal);
        Assert.Contains("workbench.action.claim-all.success",model,StringComparison.Ordinal);
        Assert.Contains("workbench.action.claim-all.stopped",model,StringComparison.Ordinal);
        Assert.Contains("HostBreedingBatchStatus.Claimed or HostBreedingBatchStatus.Failed",model,StringComparison.Ordinal);
        Assert.DoesNotContain("RealRemoteWritesEnabled",model,StringComparison.Ordinal);
        string view=ReadBase("assets","views","BreedingWorkbench.sml");
        Assert.Contains("text={ClaimAllLabel}",view,StringComparison.Ordinal);
        Assert.Contains("opacity={ClaimAllOpacity}",view,StringComparison.Ordinal);
        Assert.Contains("click=|^ClaimAllBatches()|",view,StringComparison.Ordinal);
        int header=view.IndexOf("text={BatchesHeader}",StringComparison.Ordinal);
        int claimAll=view.IndexOf("text={ClaimAllLabel}",StringComparison.Ordinal);
        int repeat=view.IndexOf("*repeat={Batches}",StringComparison.Ordinal);
        Assert.True(header>0&&claimAll>header&&repeat>claimAll,"一键领取按钮位于批次列表顶部");
        string en=ReadBase("i18n","default.json");
        string zh=ReadBase("i18n","zh.json");
        foreach(string key in new[]{"workbench.batch.claim-all","workbench.action.claim-all.success",
                    "workbench.action.claim-all.stopped","workbench.action.claim-all.empty",
                    "workbench.batch.summary.partial"})
        {
            Assert.Contains("\""+key+"\"",en,StringComparison.Ordinal);
            Assert.Contains("\""+key+"\"",zh,StringComparison.Ordinal);
        }
        string service=File.ReadAllText(Path.Combine(B2TestSupport.RepoRoot(),"StardewGenetics.Host","HostBreedingService.cs"));
        Assert.Contains("Claimed or HostBreedingPersistedStatus.Failed)continue;",service,StringComparison.Ordinal);
        string planner=File.ReadAllText(Path.Combine(B2TestSupport.RepoRoot(),"StardewGenetics.Host","HostBreedingPlanner.cs"));
        Assert.Contains("最终育种产物仅为尚待领取的子代种子",planner,StringComparison.Ordinal);
        Assert.Contains("foreach(var (output,allocation) in claimed)",planner,StringComparison.Ordinal);
        Assert.Contains("complete=true;",planner,StringComparison.Ordinal);
        Assert.Contains("complete=false;",planner,StringComparison.Ordinal);
        Assert.Contains("complete?HostBreedingPersistedStatus.Claimed:HostBreedingPersistedStatus.InProgress",planner,StringComparison.Ordinal);
    }
}
