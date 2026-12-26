using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostQuestDeliveryTests
{
    [Fact]
    public void OnlyExactManagedItemDeliveryWithoutProbeIsRouted()
    {
        Assert.True(HostQuestDeliveryRules.ShouldRoute(true,false,false,true,
            "Jodi","Jodi","(O)190","(O)190",1,1));
        Assert.True(HostQuestDeliveryRules.ShouldRoute(true,false,false,true,
            "Jodi","Jodi","(O)190","(O)190",5,2));

        Assert.False(HostQuestDeliveryRules.ShouldRoute(false,false,false,true,
            "Jodi","Jodi","(O)190","(O)190",1,1));
        Assert.False(HostQuestDeliveryRules.ShouldRoute(true,true,false,true,
            "Jodi","Jodi","(O)190","(O)190",1,1));
        Assert.False(HostQuestDeliveryRules.ShouldRoute(true,false,true,true,
            "Jodi","Jodi","(O)190","(O)190",1,1));
        Assert.False(HostQuestDeliveryRules.ShouldRoute(true,false,false,false,
            "Jodi","Jodi","(O)190","(O)190",1,1));
        Assert.False(HostQuestDeliveryRules.ShouldRoute(true,false,false,true,
            "Pierre","Jodi","(O)190","(O)190",1,1));
        Assert.False(HostQuestDeliveryRules.ShouldRoute(true,false,false,true,
            "Jodi","Jodi","(O)24","(O)190",1,1));
        Assert.False(HostQuestDeliveryRules.ShouldRoute(true,false,false,true,
            "Jodi","Jodi","(O)190","(O)190",0,1));
        Assert.False(HostQuestDeliveryRules.ShouldRoute(true,false,false,true,
            "Jodi","Jodi","(O)190","(O)190",1,0));
        Assert.False(HostQuestDeliveryRules.ShouldRoute(true,false,false,true,
            null,null,null,null,1,1));
    }

    [Fact]
    public void VanillaDeliveryHookIsWiredThroughTheHostConsumptionTransaction()
    {
        string hook=Read("StardewGenetics.Host","SmapiConsumptionHook.cs");
        Assert.Contains("nameof(ItemDeliveryQuest.OnItemOfferedToNpc)",hook,StringComparison.Ordinal);
        Assert.Contains("nameof(QuestDeliveryPrefix)",hook,StringComparison.Ordinal);
        Assert.Contains("nameof(QuestDeliveryFinalizer)",hook,StringComparison.Ordinal);
        Assert.Contains("nameof(Inventory.Reduce)",hook,StringComparison.Ordinal);
        Assert.Contains("nameof(QuestDeliveryReducePrefix)",hook,StringComparison.Ordinal);
        Assert.Contains("consume?.Invoke(player,index,item,__instance.number.Value,\"quest\")==true",hook,
            StringComparison.Ordinal);
        Assert.Contains("gift.Committed=true;",hook,StringComparison.Ordinal);
        Assert.Contains("gift.ReductionSkipped=true;",hook,StringComparison.Ordinal);
        Assert.Contains("__result=count;",hook,StringComparison.Ordinal);
        Assert.Contains("if(__state==null)return __exception;",hook,StringComparison.Ordinal);
        Assert.Contains("if(__exception!=null||!__state.ReductionSkipped)",hook,StringComparison.Ordinal);
        string reduce=Between(hook,"private static bool ReducePrefix(","private static Exception? GiftAttemptFinalizer(");
        Assert.Contains("if(!scope.Committed&&scope.Rejected)",reduce,StringComparison.Ordinal);
        Assert.Contains("scope.ReductionSkipped=true;",reduce,StringComparison.Ordinal);

        string executor=Read("StardewGenetics.Host","HostJointTransactionExecutor.cs");
        Assert.Contains("\"commission\" or \"quest\"",executor,StringComparison.Ordinal);
        string journal=Read("StardewGenetics.Host","HostJointRecoveryJournal.cs");
        Assert.Contains("\"commission\" or \"quest\"",journal,StringComparison.Ordinal);
        string entry=Read("StardewGenetics.Host","ModEntry.cs");
        Assert.Contains("SmapiConsumptionHook.Install(harmony,InterceptManagedConsumption,BlockUncertainCursorMove",
            entry,StringComparison.Ordinal);
    }

    [Fact]
    public void ReadOnlyInspectionDoesNotDependOnWritePermission()
    {
        string session=Read("StardewGenetics.Host","HostSaveSession.cs");
        Assert.Contains("internal bool SessionReadable=>!disposed;",session,StringComparison.Ordinal);
        Assert.Contains("internal bool SessionUsable=>SessionReadable&&!saving&&!writeBlocked&&!recoveryCheckpointPending;",
            session,StringComparison.Ordinal);

        string entry=Read("StardewGenetics.Host","ModEntry.cs");
        foreach(var required in new[]{
            "if(core==null||save==null||!save.SessionReadable||!Context.IsWorldReady||Context.ScreenId!=0||",
            "if(blocked||core==null||save==null||!save.SessionReadable)return false;",
            "!Context.IsMainPlayer||!save.SessionReadable||vanillaPrice<=0)return vanillaPrice;",
            "if(!save.SessionReadable)return new(HostMaterialLookupStatus.Unavailable);"})
            Assert.True(entry.Contains(required,StringComparison.Ordinal),required);

        Assert.Contains("if(!session.SessionReadable)",Read("StardewGenetics.Host","HostGeneBankService.cs"),
            StringComparison.Ordinal);
        Assert.Contains("if(!session.SessionReadable)",Read("StardewGenetics.Host","HostBreedingService.cs"),
            StringComparison.Ordinal);
        Assert.Contains("if(!session.SessionReadable)",Read("StardewGenetics.Host","HostEngineeringService.cs"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void ReadOnlyValidationFailuresAndTransientRetirementRejectionsDoNotFreezeTheSession()
    {
        string entry=Read("StardewGenetics.Host","ModEntry.cs");
        string cursor=Between(entry,"private bool CanMoveManagedCursor(","private void OnInventoryChanged(");
        Assert.DoesNotContain("BlockTransactions()",cursor,StringComparison.Ordinal);
        Assert.Contains("cursor move rejected",cursor,StringComparison.Ordinal);
        string shopTick=Between(entry,"private void OnClosedShopTick(","// 在 Game1 启动原版夜间任务之前");
        Assert.DoesNotContain("BlockTransactions()",shopTick,StringComparison.Ordinal);
        Assert.Contains("SmapiConsumptionHook.RetireClosedBuybacks();",shopTick,StringComparison.Ordinal);

        string commission=Read("StardewGenetics.Host","HostCommissionService.cs");
        string source=Between(commission,"private bool ValidateBoundSource(","internal HostCommissionConsumeResult ConsumeCommissionMaterial(");
        Assert.DoesNotContain("BlockTransactions()",source,StringComparison.Ordinal);
        string escrow=Between(commission,"private bool ValidateEscrowItem(","private JointCommitStatus MoveDonatedToPlayer(");
        Assert.DoesNotContain("BlockTransactions()",escrow,StringComparison.Ordinal);
    }

    [Fact]
    public void HostStatusSeparatesSaveReadabilityFromWritePermission()
    {
        var api=new StartupApi(_=>true,isInitialized:()=>true,saveSessionAvailable:()=>true,
            canWrite:()=>false,role:()=>HostMultiplayerRole.SinglePlayer,
            inspectEntity:(_,_)=>new HostMaterialEntityLookup(HostMaterialLookupStatus.Unbound));
        var status=api.GetStatus();
        Assert.True(status.IsSaveSessionAvailable);
        Assert.False(status.CanWrite);
        Assert.Equal(HostMaterialLookupStatus.Unbound,
            api.InspectEntity("test.owner",new object()).Status);
    }

    private static string Read(params string[] parts)=>File.ReadAllText(
        Path.Combine(new[]{FindRepositoryRoot()}.Concat(parts).ToArray()));

    private static string Between(string value,string start,string end)
    {
        int first=value.IndexOf(start,StringComparison.Ordinal);
        Assert.True(first>=0,start);
        int last=value.IndexOf(end,first,StringComparison.Ordinal);
        Assert.True(last>first,end);
        return value[first..last];
    }

    private static string FindRepositoryRoot()
    {
        for(var directory=new DirectoryInfo(AppContext.BaseDirectory);directory!=null;directory=directory.Parent)
            if(File.Exists(Path.Combine(directory.FullName,"StardewGenetics.sln")))return directory.FullName;
        throw new DirectoryNotFoundException("Repository root was not found.");
    }
}
