using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

/// <summary>
/// Alpha R04-A 取苗事务回归：验证移除前证明与移除后槽位写入谓词严格分离，
/// 合法取苗在移除作物后仍能写入目标空槽；状态漂移时批次原子回滚并恢复作物。
/// </summary>
public sealed class AlphaR04UprootAndEligibilityTests
{
    private static bool CurrentPlant(bool cropIsOriginal=true,bool targetEmpty=true,bool seedMatches=true,
        bool bindingMatches=true,bool samePlayer=true,bool sameLocation=true,bool siteMatches=true,
        bool isMainPlayer=true,bool hasSaveId=true,bool hasMaterialId=true,bool slotValid=true)=>
        HostBreedingUprootRules.IsCurrentPlant(isMainPlayer,samePlayer,sameLocation,sameLocation,hasSaveId,
            hasMaterialId,siteMatches,cropIsOriginal,seedMatches,bindingMatches,slotValid,targetEmpty);

    private static bool WriteReady(bool cropIsNull=false,bool cropIsOriginal=true,bool targetEmpty=true,
        bool seedMatches=true,bool bindingMatches=true,bool samePlayer=true,bool sameLocation=true,
        bool siteMatches=true,bool isMainPlayer=true,bool hasSaveId=true,bool hasMaterialId=true,
        bool slotValid=true)=>
        HostBreedingUprootRules.CanWriteOutput(isMainPlayer,samePlayer,sameLocation,sameLocation,hasSaveId,
            hasMaterialId,siteMatches,cropIsNull,cropIsOriginal,seedMatches,bindingMatches,slotValid,targetEmpty);

    [Fact]
    public void RemovalProofRequiresOriginalCropWhileWritePredicateAllowsRemovedOrOriginalSlot()
    {
        Assert.True(CurrentPlant());
        // 取苗动作会先清空 Dirt.crop；移除前证明必须失败，但移除后槽位写入谓词必须成功。
        Assert.False(CurrentPlant(cropIsOriginal:false));
        Assert.True(WriteReady());
        Assert.True(WriteReady(cropIsNull:true,cropIsOriginal:false));
        Assert.True(WriteReady(cropIsNull:false,cropIsOriginal:true));
        // 其他作物出现在地块上（既非空也非原作物）或矛盾状态均禁止写入。
        Assert.False(WriteReady(cropIsNull:false,cropIsOriginal:false));
        Assert.False(WriteReady(cropIsNull:true,cropIsOriginal:true));
    }

    [Fact]
    public void WritePredicateStillRejectsTargetOccupiedOrChangedIdentityAndEnvironment()
    {
        Assert.False(WriteReady(cropIsNull:true,cropIsOriginal:false,targetEmpty:false));
        Assert.False(WriteReady(cropIsNull:true,cropIsOriginal:false,seedMatches:false));
        Assert.False(WriteReady(cropIsNull:true,cropIsOriginal:false,bindingMatches:false));
        Assert.False(WriteReady(cropIsNull:true,cropIsOriginal:false,samePlayer:false));
        Assert.False(WriteReady(cropIsNull:true,cropIsOriginal:false,sameLocation:false));
        Assert.False(WriteReady(cropIsNull:true,cropIsOriginal:false,siteMatches:false));
        Assert.False(WriteReady(cropIsNull:true,cropIsOriginal:false,isMainPlayer:false));
        Assert.False(WriteReady(cropIsNull:true,cropIsOriginal:false,hasSaveId:false));
        Assert.False(WriteReady(cropIsNull:true,cropIsOriginal:false,hasMaterialId:false));
        Assert.False(WriteReady(cropIsNull:true,cropIsOriginal:false,slotValid:false));
        Assert.False(CurrentPlant(targetEmpty:false));
        Assert.False(CurrentPlant(seedMatches:false));
        Assert.False(CurrentPlant(bindingMatches:false));
    }

    [Fact]
    public void UprootBatchCommitsRemovalAndSlotWriteAndRollsBackWhenSlotBecomesUnavailable()
    {
        bool cropPresent=true;
        string? targetSlot=null;
        var remove=new HostSlotMutation(
            ()=>
            {
                if(!cropPresent||targetSlot!=null)return false;
                cropPresent=false;
                return true;
            },
            ()=>
            {
                if(cropPresent)return true;
                cropPresent=true;
                return cropPresent;
            });
        var reserve=new HostSlotMutation(
            ()=>
            {
                // 模拟真实取苗：移除后将 Dirt.crop 视为 null，写入谓词仍须允许目标空槽写入。
                if(targetSlot!=null||!WriteReady(cropIsNull:!cropPresent,cropIsOriginal:cropPresent))return false;
                targetSlot="experimental-seedling";
                return targetSlot=="experimental-seedling";
            },
            ()=>
            {
                if(targetSlot==null)return true;
                targetSlot=null;
                return targetSlot==null;
            });
        var applied=HostSlotMutationBatch.Apply(new[]{remove,reserve});
        Assert.Equal(PlayerSlotWriteStatus.Applied,applied);
        Assert.False(cropPresent);
        Assert.Equal("experimental-seedling",targetSlot);

        // 目标槽在写入前被外部占用：批次必须拒绝并恢复已移除作物，且不写入目标槽。
        bool cropPresent2=true;
        string? targetSlot2=null;
        var remove2=new HostSlotMutation(
            ()=>
            {
                if(!cropPresent2)return false;
                cropPresent2=false;
                return true;
            },
            ()=>
            {
                if(cropPresent2)return true;
                cropPresent2=true;
                return cropPresent2;
            });
        var reserveBlocked=new HostSlotMutation(
            ()=>
            {
                if(targetSlot2!=null)return false;
                return WriteReady(cropIsNull:true,cropIsOriginal:false,targetEmpty:false);
            },
            ()=>true);
        var rejected=HostSlotMutationBatch.Apply(new[]{remove2,reserveBlocked});
        Assert.Equal(PlayerSlotWriteStatus.Rejected,rejected);
        Assert.True(cropPresent2);
        Assert.Null(targetSlot2);
    }

    [Fact]
    public void ProductionToolRemovalIsWiredToSeparateWritePredicateInsteadOfRemovalProof()
    {
        string root=RepoRoot();
        string runtime=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host","HostBreedingRuntime.cs"));
        Assert.Contains("HostBreedingUprootRules.IsCurrentPlant",runtime,StringComparison.Ordinal);
        Assert.Contains("HostBreedingUprootRules.CanWriteOutput",runtime,StringComparison.Ordinal);
        Assert.Contains("ReserveEmptyOutput(proof.Player,proof.TargetSlot,item,\n            requireUnbound:false,proof.CanWriteOutput)",
            runtime.Replace("\r\n","\n",StringComparison.Ordinal),StringComparison.Ordinal);
        Assert.DoesNotContain("ReserveEmptyOutput(proof.Player,proof.TargetSlot,item,\n            requireUnbound:false,proof.IsCurrent)",
            runtime.Replace("\r\n","\n",StringComparison.Ordinal),StringComparison.Ordinal);
    }

    private static string RepoRoot()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null)
        {
            if(File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))return directory.FullName;
            directory=directory.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }
}
