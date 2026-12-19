using StardewGenetics.Core.Contracts;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>
/// Alpha R05-R1 Base 补充回归：有符号玩家 ID 职业/解锁策略、实验植株在共享资格与列表映射中的可见性，
/// 以及失败后刷新仍保留单人会话音存档门禁与只读规则。
/// </summary>
public sealed class AlphaR05R1BreedingBaseTests
{
    private static string RepoRoot()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null)
        {
            if(File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))return Path.Combine(directory.FullName,
                "StardewGenetics.Base");
            directory=directory.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    private static string ReadBaseFile(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{RepoRoot()}.Concat(parts).ToArray()))
            .Replace("\r\n","\n");

    [Fact]
    public void SignedPlayerIdsAreAcceptedByBaseProfessionUnlockAndPolicyEngine()
    {
        var negative=new HostEngineeringUnlockContext(-42,"save-r1",HostEngineeringOperation.Extraction,
            BaseOfficialContent.ParsnipSpeciesId,"mat-1","(O)24",null,null,5,600,"spring");
        Assert.True(GameplayProfessionPolicies.EvaluateEngineeringUnlock(negative,
            HostEngineeringOperation.Extraction,0,_=>0));
        Assert.False(GameplayProfessionPolicies.EvaluateEngineeringUnlock(negative,
            HostEngineeringOperation.GeneEditing,0,_=>0));
        Assert.False(GameplayProfessionPolicies.EvaluateEngineeringUnlock(negative,
            HostEngineeringOperation.Extraction,0,_=>-1));
        Assert.False(GameplayProfessionPolicies.EvaluateEngineeringUnlock(negative,
            HostEngineeringOperation.Extraction,0,null));

        var registry=new HostGameplayPolicyRegistry();
        Assert.True(GameplayProfessionPolicies.Register(registry.ForOwner(BaseOfficialContent.OwnerId),
            BaseBreedingConfig.Default(),GeneticsSkillConfig.Default(),(_,_)=>false,key=>"en:"+key,
            _=>10));
        var engine=registry.TryFreeze()!;
        var unlockContext=new HostEngineeringUnlockContext(-9007199254740993L,"save-r1",
            HostEngineeringOperation.Extraction,BaseOfficialContent.ParsnipSpeciesId,"mat-1","(O)24",
            BaseOfficialContent.InheritanceCarrierId,null,5,600,"spring");
        Assert.True(engine.EvaluateEngineeringUnlocks(unlockContext,out var failed,out var error),error);
        Assert.Empty(failed);
        var extraction=new HostGameplayPolicyContext(-9007199254740993L,"save-r1",
            HostGameplayOperationKind.Extraction,1,BaseOfficialContent.ParsnipSpeciesId,"mat-1","(O)24",
            null,5,600,"spring",null,1,1,BaseOfficialContent.LoadedCarrierQualifiedItemId);
        var fee=engine.EvaluateEngineeringFee(extraction);
        Assert.True(fee.Success,fee.ErrorCode);
        Assert.Null(fee.ErrorCode);
    }

    [Fact]
    public void ExperimentalSeedlingRemainsRelevantInSharedEligibilityAndListMappingsAfterFailureState()
    {
        var env=new R03EligibilityEnv(seed:(core,save)=>
            R03EligibilityEnv.Track(save,core,BaseOfficialContent.ParsnipSpeciesId,"seedling-parent"));
        string itemId=BaseOfficialContent.SeedlingQualifiedItemId("parsnip");
        var nursery=env.QueryItem(itemId,"seedling-parent",1,HostMaterialUse.BreedingNursery);
        var parent=env.QueryItem(itemId,"seedling-parent",1,HostMaterialUse.BreedingParent);
        Assert.Equal(HostMaterialLookupStatus.Available,parent.Status);
        Assert.True(parent.Relevant);
        Assert.True(parent.Eligible);
        Assert.Null(parent.ReasonCode);

        var breeding=MaterialEligibilityRules.EvaluateBreedingItem(nursery,parent);
        Assert.True(breeding.Relevant);
        Assert.True(breeding.CanParent);
        Assert.False(breeding.CanNursery);
        Assert.NotNull(breeding.NurseryReasonKey);

        // 种质资源库列表必须继续显示该相关材料及禁用原因，而不是因不可存入或事务失败整项消失。
        var bank=env.QueryItem(itemId,"seedling-parent",1,HostMaterialUse.GeneBankDeposit);
        Assert.True(bank.Relevant);
        Assert.False(bank.Eligible);
        Assert.Equal(HostMaterialEligibilityLogic.ReasonBankSeedlingNotAllowed,bank.ReasonCode);
        var bankList=MaterialEligibilityRules.EvaluateGeneBankItem(bank);
        Assert.True(bankList.Relevant);
        Assert.False(bankList.CanDeposit);
        Assert.Equal("bank.inventory.reason.seedling-not-allowed",bankList.ReasonKey);

        // 事务失败未提交时 Core 快照与检查点重载后绑定/资格保持可用。
        string checkpoint=env.Checkpoint();
        env.Reload(checkpoint);
        var reloadedParent=env.QueryItem(itemId,"seedling-parent",1,HostMaterialUse.BreedingParent);
        Assert.True(reloadedParent.Relevant);
        Assert.True(reloadedParent.Eligible);
    }

    [Fact]
    public void RuntimeSourceKeepsSinglePlayerGatesAndRefreshesAfterEveryBreedingResult()
    {
        string breeding=ReadBaseFile("BreedingRuntime.cs");
        Assert.Contains("pendingUiRefresh=true;",breeding,StringComparison.Ordinal);
        Assert.Contains("if(!status.IsInitialized||!status.IsSaveSessionAvailable)",breeding,
            StringComparison.Ordinal);
        Assert.Contains("if(!status.CanWrite)",breeding,StringComparison.Ordinal);
        Assert.Contains("SubmitBreedingOperation(BaseOfficialContent.OwnerId,request)",breeding,
            StringComparison.Ordinal);
        Assert.DoesNotContain("playerId<0",breeding,StringComparison.Ordinal);
        string policies=ReadBaseFile("Gameplay","GameplayProfessionPolicies.cs");
        Assert.DoesNotContain("context.PlayerId<0",policies,StringComparison.Ordinal);
    }
}
