using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewValley.GameData.Crops;

namespace StardewGenetics.Host;

/// <summary>原版普通 Grab 作物收获的品质、数量与幸运翻倍计算结果。</summary>
internal sealed record SmapiVanillaHarvestResult(
    int Quantity,int Quality,int MaximumStackSize,string? OrdinarySideProductId=null);

/// <summary>
/// 按 Stardew Valley 1.6 Crop.harvest 的随机数调用顺序计算普通收获结果。
/// 不修改 Crop、玩家库存、经验或游戏随机状态。
/// </summary>
internal static class SmapiVanillaHarvestCalculator
{
    /// <summary>复现原版品质、基础堆叠、额外收获及团队幸运翻倍规则。</summary>
    internal static bool TryCalculate(Crop crop,HoeDirt soil,Farmer player,
        out SmapiVanillaHarvestResult? result,bool isForcedScytheHarvest=false)
    {
        result=null;
        if(crop==null||soil==null||player==null||
            !ReferenceEquals(soil.crop,crop)||crop.GetData() is not { } data)
            return false;

        try
        {
            int xTile=(int)crop.tilePosition.X;
            int yTile=(int)crop.tilePosition.Y;
            Random random=Utility.CreateRandom(
                (double)xTile*7.0,(double)yTile*11.0,
                Game1.stats.DaysPlayed,Game1.uniqueIDForThisGame);

            int fertilizerQualityLevel=soil.GetFertilizerQualityBoostLevel();
            double chanceForGoldQuality=
                0.2*((double)player.FarmingLevel/10.0)+
                0.2*(double)fertilizerQualityLevel*
                (((double)player.FarmingLevel+2.0)/12.0)+0.01;
            double chanceForSilverQuality=Math.Min(0.75,chanceForGoldQuality*2.0);

            int quality=0;
            if(fertilizerQualityLevel>=3&&random.NextDouble()<chanceForGoldQuality/2.0)
                quality=4;
            else if(random.NextDouble()<chanceForGoldQuality)
                quality=2;
            else if(random.NextDouble()<chanceForSilverQuality||fertilizerQualityLevel>=3)
                quality=1;

            quality=MathHelper.Clamp(quality,data.HarvestMinQuality,data.HarvestMaxQuality??quality);

            int quantity=1;
            int minStack=data.HarvestMinStack;
            int maxStack=Math.Max(minStack,data.HarvestMaxStack);
            if(data.HarvestMaxIncreasePerFarmingLevel>0f)
                maxStack+=(int)((float)player.FarmingLevel*data.HarvestMaxIncreasePerFarmingLevel);
            if(minStack>1||maxStack>1)
                quantity=random.Next(minStack,maxStack+1);

            if(data.ExtraHarvestChance>0.0)
            {
                double extraChance=Math.Min(0.9,data.ExtraHarvestChance);
                while(random.NextDouble()<extraChance)
                    quantity=checked(quantity+1);
            }

            double luckChance=
                player.team.AverageLuckLevel()/1500.0+
                player.team.AverageDailyLuck()/1200.0+
                9.999999747378752E-05;
            // 原版镰刀分支不执行 Grab 的幸运翻倍抽样。
            bool scytheRoute=isForcedScytheHarvest||crop.GetHarvestMethod()==HarvestMethod.Scythe;
            if(HostVanillaHarvestLuck.ShouldDouble(scytheRoute,luckChance,random.NextDouble))
                quantity=checked(quantity*2);

            // 原版向日葵在首件花朵后将额外输出改成种子；不能把随机原版种子
            // 复制为额外遗传花朵或未经受精的种子。种子完全由既有 Core 周期结果交付。
            quantity=HostVanillaHarvestSideProducts.PrimaryQuantity(crop.indexOfHarvest.Value,quantity);
            Item sample=ItemRegistry.Create(crop.indexOfHarvest.Value,1,quality);
            int maximumStack=sample.maximumStackSize();
            if(quantity<=0||maximumStack<=0||quantity>maximumStack)
                return false;

            string? sideProduct=HostVanillaHarvestSideProducts.Roll(crop.indexOfHarvest.Value,
                random.NextDouble);
            result=new SmapiVanillaHarvestResult(quantity,quality,maximumStack,sideProduct);
            return true;
        }
        catch(ArgumentException)
        {
            return false;
        }
        catch(InvalidOperationException)
        {
            return false;
        }
        catch(OverflowException)
        {
            return false;
        }
    }
}
