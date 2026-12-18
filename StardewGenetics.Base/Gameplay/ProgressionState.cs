using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StardewGenetics.Base;

/// <summary>B5.3 科研永久成果类别；对应稳定领域事实键，不使用材料实例、名称、槽位或数量。</summary>
internal enum ResearchKind
{
    Species=0,
    Allele=1,
    Trait=2,
    Structure=3,
    RareMutation=4,
    CrossSpeciesHybrid=5,
    StableVariety=6,
    Commission=7,
    GeneEngineering=8
}

/// <summary>
/// 科研奖励登记状态：Unsettled 仅记录贡献、从未尝试或无需发放经验；
/// Attempted 已在单次调用前登记，结果成功/异常均不自动重试；Granted 仅表示接口正常返回。
/// 奖励状态不保存经验数值，也不作为权威经验来源。
/// </summary>
internal enum ResearchRewardState
{
    Unsettled=0,
    Attempted=1,
    Granted=2
}

/// <summary>B5.3 实践经验来源：有效有性繁殖、受控/自然无性繁殖、成功育苗；其余玩法不产生实践。</summary>
internal enum PracticeKind
{
    Sexual=0,
    Asexual=1,
    Nursery=2
}

/// <summary>
/// 个人永久科研成果记录：按玩家+成果稳定标识永久去重，仅保存贡献事实与结算状态，
/// 不保存经验数值、等级、职业或基因组/材料实例副本。
/// </summary>
internal sealed class ResearchAwardRecord
{
    public string AwardId {get;set;}="";
    public string PlayerId {get;set;}="";
    public ResearchKind Kind {get;set;}
    public string FactKey {get;set;}="";
    public int GameDay {get;set;}
    public ResearchRewardState RewardState {get;set;}=ResearchRewardState.Unsettled;

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>有界每日实践经验累计：按玩家和游戏日保存基础值与 1/100 经验固定精度余数，不保存权威经验。</summary>
internal sealed class PracticeStateRecord
{
    public string PlayerId {get;set;}="";
    public int GameDay {get;set;}
    public int BaseAccumulated {get;set;}
    public int PendingUnits {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>近期实践事件幂等记录：有界保存，防止同事件重复发放；清理依赖游戏日过期与容量拒绝，不永久记账。</summary>
internal sealed class RecentPracticeEventRecord
{
    public string EventId {get;set;}="";
    public string PlayerId {get;set;}="";
    public int GameDay {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>稳定科研成果与事件标识生成；确定性、带长度前缀并避免实例/名称/槽位/数量身份。</summary>
internal static class ResearchIdentity
{
    internal const string AwardPrefix="sgra1-";
    internal const string PracticeEventPrefix="sgpe1-";

    internal static string CreateAwardId(string? playerId,ResearchKind kind,string? factKey)
    {
        if(!ContributionIdentity.ValidToken(playerId)||!Enum.IsDefined(typeof(ResearchKind),kind)||
            !ContributionIdentity.ValidToken(factKey))
            throw new ArgumentException("Invalid research award identity input.");
        return HashWithPrefix(AwardPrefix,"sg-research-award-v1",kind.ToString(),playerId!,factKey!);
    }

    internal static string CreatePracticeEventId(string? playerId,string? eventKey,PracticeKind kind)
    {
        if(!ContributionIdentity.ValidToken(playerId)||!ContributionIdentity.ValidToken(eventKey)||
            !Enum.IsDefined(typeof(PracticeKind),kind))
            throw new ArgumentException("Invalid practice event identity input.");
        return HashWithPrefix(PracticeEventPrefix,"sg-practice-event-v1",playerId!,eventKey!,kind.ToString());
    }

    private static string HashWithPrefix(string prefix,params string[] parts)
    {
        var builder=new StringBuilder();
        foreach(var part in parts)
            builder.Append('|').Append(part.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(part);
        byte[] hash=SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()));
        return prefix+Convert.ToHexString(hash).ToLowerInvariant();
    }
}

/// <summary>实践经验固定精度数学：倍率以整数百分比表示，1/100 经验为最小单位，单次按日余数结算，禁止逐次向上取整。</summary>
internal static class PracticeAccumulator
{
    /// <summary>
    /// 计算基础值从 baseBefore 增至 baseAfter 时新增的固定精度单位；各档位倍率仅作用于新增区间，
    /// 因此历史配置变更不重算旧区间，批量与逐次调用在相同余数下严格等价。
    /// </summary>
    internal static bool TryEvaluateIncrementUnits(int baseBefore,int baseAfter,PracticeExperienceConfig? config,
        out long units,out string error)
    {
        units=0;
        error=string.Empty;
        if(config==null||!config.Valid()){error="invalid_config";return false;}
        if(baseBefore<0||baseAfter<baseBefore||baseAfter>PracticeExperienceConfig.MaximumDailyBaseCap)
        {
            error="invalid_base";
            return false;
        }
        if(baseAfter==baseBefore)return true;
        try
        {
            int threshold1=config.Thresholds[0];
            int threshold2=config.Thresholds[1];
            long first=Segment(baseBefore,baseAfter,0,threshold1)*config.MultipliersPercent[0];
            long second=Segment(baseBefore,baseAfter,threshold1,threshold2)*config.MultipliersPercent[1];
            long third=Segment(baseBefore,baseAfter,threshold2,int.MaxValue)*config.MultipliersPercent[2];
            units=checked(first+second+third);
            return true;
        }
        catch(OverflowException)
        {
            units=0;
            error="overflow";
            return false;
        }
    }

    private static long Segment(int before,int after,int lower,int upper)
    {
        long start=Math.Max(before,lower);
        long end=Math.Min(after,upper);
        return Math.Max(0,end-start);
    }

    /// <summary>
    /// 在候选状态上计算新增基础值与待发余数，并输出本次应发整数经验及新的余数。
    /// 所有运算使用 checked 防止溢出；调用方必须先通过配置校验与每日基础上限检查。
    /// </summary>
    internal static bool TryAccrue(int baseBefore,int pendingUnits,int baseIncrement,
        PracticeExperienceConfig config,out int newBase,out int newPending,out int awardedExperience,out string error)
    {
        newBase=baseBefore;
        newPending=pendingUnits;
        awardedExperience=0;
        error=string.Empty;
        if(!config.Valid()){error="invalid_config";return false;}
        if(baseBefore<0||baseBefore>config.DailyBaseCap||pendingUnits<0||
            pendingUnits>=CodexSaveStateCodec.PracticeUnitScale||baseIncrement<0)
        {
            error="invalid_state";
            return false;
        }
        try
        {
            int remaining=Math.Max(0,config.DailyBaseCap-baseBefore);
            int effective=Math.Min(baseIncrement,remaining);
            int baseAfter=checked(baseBefore+effective);
            if(!TryEvaluateIncrementUnits(baseBefore,baseAfter,config,out long units,out error))return false;
            long total=checked(pendingUnits+units);
            awardedExperience=checked((int)(total/CodexSaveStateCodec.PracticeUnitScale));
            newPending=(int)(total%CodexSaveStateCodec.PracticeUnitScale);
            newBase=baseAfter;
            return true;
        }
        catch(OverflowException)
        {
            error="overflow";
            return false;
        }
    }

    /// <summary>按默认/配置分段计算基础值对应固定精度单位，主要用于诊断与测试，不修改状态。</summary>
    internal static bool TryEvaluateTotalUnits(int baseAmount,PracticeExperienceConfig? config,out long units,out string error)
    {
        units=0;
        error=string.Empty;
        if(config==null||!config.Valid()){error="invalid_config";return false;}
        if(baseAmount<0||baseAmount>PracticeExperienceConfig.MaximumDailyBaseCap)
        {
            error="invalid_base";
            return false;
        }
        return TryEvaluateIncrementUnits(0,baseAmount,config,out units,out error);
    }
}
