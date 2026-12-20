namespace StardewGenetics.Base;

/// <summary>偏好发现写入结果；仅 Applied 时 Added 包含本次真正新增的记录。</summary>
internal sealed record NpcPreferenceDiscoveryCommitResult(
    CodexMutationResult Status,
    IReadOnlyList<NpcPreferenceDiscoveryEntry> Added);

/// <summary>有效匹配性状证据；仅包含实际表达且数值可评价的性状，不包含基因名称猜测。</summary>
internal sealed record NpcPreferenceTraitEvidence(
    string EffectId,
    decimal Weight,
    int CriterionScoreFixed);

/// <summary>一次 NPC 赠与偏好评价结果；包含原版喜好、匹配等级、最终喜好、额外奖励与有效匹配性状。</summary>
internal sealed record NpcPreferenceEvaluation(
    string NpcId,
    int VanillaTaste,
    int FinalTaste,
    NpcPreferenceMatchLevel MatchLevel,
    int? ScoreFixed,
    bool BonusEligible,
    int BonusPercent,
    IReadOnlyList<NpcPreferenceTraitEvidence> EffectiveTraits)
{
    internal bool HasSpecialResult=>MatchLevel!=NpcPreferenceMatchLevel.Normal&&EffectiveTraits.Count>0;
    internal bool TasteChanged=>FinalTaste!=VanillaTaste;
}

/// <summary>
/// NPC 遗传性状偏好纯逻辑引擎：复用客观表型输入与评价曲线/定点舍入，
/// 按原版喜好表最多调整一个等级，原版厌恶保持不变；缺失、阻塞与非数值性状按中性中点计入权重，
/// 不视为负面，也不因重新归一化让单一已表达性状单独产生虚高的多性状匹配。
/// </summary>
internal static class NpcPreferenceEngine
{
    internal const int MissingPreferenceNeutralScore=5000;
    internal static readonly EvaluationPhenotypeInput Unavailable=EvaluationPhenotypeInput.Unavailable();

    /// <summary>评价单个 NPC 档案对给定表型的匹配并计算最终原版礼物喜好等级与额外奖励。</summary>
    internal static NpcPreferenceEvaluation Evaluate(NpcPreferenceProfile? profile,
        EvaluationPhenotypeInput? phenotype,NpcPreferenceThresholds thresholds,int vanillaTaste,
        string? npcIdOverride=null)
    {
        string npcId=profile?.NpcId??npcIdOverride??string.Empty;
        if(profile==null||profile.Preferences.Count==0||thresholds==null||
            !IsStandardTaste(vanillaTaste)||phenotype==null||
            phenotype.Status!=EvaluationInputStatus.Trusted)
            return Normal(npcId,vanillaTaste);
        decimal totalWeight=0m;
        decimal weighted=0m;
        decimal missingWeight=0m;
        var scored=new List<(NpcTraitPreferenceDefinition Preference,int Score)>();
        foreach(var preference in profile.Preferences)
        {
            if(preference==null||string.IsNullOrWhiteSpace(preference.EffectId)||preference.Weight<=0m)continue;
            totalWeight+=preference.Weight;
            if(!phenotype.Effects.TryGetValue(preference.EffectId,out var entry)||entry==null||
                entry.Presence!=PhenotypePresence.PresentNumeric||!entry.NumericValue.HasValue)
            {
                missingWeight+=preference.Weight;
                continue;
            }
            int score;
            try{score=EvaluationMath.EvaluateCurve(preference.Curve,entry.NumericValue.Value);}
            catch(OverflowException){missingWeight+=preference.Weight;continue;}
            weighted+=preference.Weight*score;
            scored.Add((preference,score));
        }
        if(scored.Count==0||totalWeight<=0m)return Normal(npcId,vanillaTaste);
        weighted+=missingWeight*MissingPreferenceNeutralScore;
        int raw;
        try{raw=Math.Clamp(EvaluationMath.RoundAwayFromZero(weighted/totalWeight),0,EvaluationMath.MaxScore);}
        catch(OverflowException){return Normal(npcId,vanillaTaste);}
        var level=raw>=thresholds.HighMatchMin
            ?NpcPreferenceMatchLevel.HighMatch
            :raw<=thresholds.SevereMismatchMax
                ?NpcPreferenceMatchLevel.SevereMismatch
                :NpcPreferenceMatchLevel.Normal;
        int finalTaste=AdjustTaste(vanillaTaste,level);
        var effective=new List<NpcPreferenceTraitEvidence>();
        if(level==NpcPreferenceMatchLevel.HighMatch)
        {
            foreach(var (preference,score) in scored.Where(item=>item.Score>=thresholds.HighMatchMin)
                .OrderByDescending(item=>item.Score).ThenBy(item=>item.Preference.EffectId,StringComparer.Ordinal))
                effective.Add(new(preference.EffectId,preference.Weight,score));
        }
        else if(level==NpcPreferenceMatchLevel.SevereMismatch)
        {
            foreach(var (preference,score) in scored.Where(item=>item.Score<=thresholds.SevereMismatchMax)
                .OrderBy(item=>item.Score).ThenBy(item=>item.Preference.EffectId,StringComparer.Ordinal))
                effective.Add(new(preference.EffectId,preference.Weight,score));
        }
        int bonusPercent=vanillaTaste==(int)NpcGiftTaste.Love&&level==NpcPreferenceMatchLevel.HighMatch
            ?thresholds.HighMatchLoveBonusPercent
            :0;
        return new(npcId,vanillaTaste,finalTaste,level,raw,bonusPercent>0,bonusPercent,
            Array.AsReadOnly(effective.ToArray()));
    }

    private static NpcPreferenceEvaluation Normal(string npcId,int vanillaTaste)=>
        new(npcId,vanillaTaste,vanillaTaste,NpcPreferenceMatchLevel.Normal,null,false,0,
            Array.Empty<NpcPreferenceTraitEvidence>());

    /// <summary>按已确认喜好表最多调整一个等级；原版厌恶始终厌恶，未知/特殊喜好保持原版。</summary>
    internal static int AdjustTaste(int vanillaTaste,NpcPreferenceMatchLevel level)
    {
        if(!IsStandardTaste(vanillaTaste))return vanillaTaste;
        if(level==NpcPreferenceMatchLevel.Normal)return vanillaTaste;
        int step=level==NpcPreferenceMatchLevel.HighMatch?1:-1;
        // 由厌恶到最爱的顺序：向上调整一个等级更受欢迎，向下调整一个等级更不受欢迎。
        int[] tiers={(int)NpcGiftTaste.Hate,(int)NpcGiftTaste.Dislike,
            (int)NpcGiftTaste.Neutral,(int)NpcGiftTaste.Like,(int)NpcGiftTaste.Love};
        int index=Array.IndexOf(tiers,vanillaTaste);
        if(index<0)return vanillaTaste;
        if(vanillaTaste==(int)NpcGiftTaste.Hate)return vanillaTaste;
        int next=Math.Clamp(index+step,0,tiers.Length-1);
        return tiers[next];
    }

    internal static bool IsStandardTaste(int taste)=>taste is
        (int)NpcGiftTaste.Love or (int)NpcGiftTaste.Like or (int)NpcGiftTaste.Neutral or
        (int)NpcGiftTaste.Dislike or (int)NpcGiftTaste.Hate;

    internal static string TasteNameKey(int taste)=>taste switch
    {
        (int)NpcGiftTaste.Love=>"npc.taste.love",
        (int)NpcGiftTaste.Like=>"npc.taste.like",
        (int)NpcGiftTaste.Neutral=>"npc.taste.neutral",
        (int)NpcGiftTaste.Dislike=>"npc.taste.dislike",
        (int)NpcGiftTaste.Hate=>"npc.taste.hate",
        _=>"npc.taste.special"
    };

    /// <summary>仅为实际送礼中显著匹配的有效性状生成发现记录；不一次解锁未在礼物中体现的偏好。</summary>
    internal static IReadOnlyList<NpcPreferenceDiscoveryEntry> CreateDiscoveries(
        NpcPreferenceEvaluation? evaluation)
    {
        if(evaluation==null||!evaluation.HasSpecialResult)return Array.Empty<NpcPreferenceDiscoveryEntry>();
        var evidence=evaluation.MatchLevel==NpcPreferenceMatchLevel.HighMatch
            ?NpcPreferenceDiscoveryEvidence.HighMatch
            :NpcPreferenceDiscoveryEvidence.SevereMismatch;
        var result=new List<NpcPreferenceDiscoveryEntry>(evaluation.EffectiveTraits.Count);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var trait in evaluation.EffectiveTraits)
        {
            if(string.IsNullOrWhiteSpace(trait.EffectId)||!seen.Add(trait.EffectId))continue;
            result.Add(new NpcPreferenceDiscoveryEntry
            {
                NpcId=evaluation.NpcId,
                EffectId=trait.EffectId,
                Evidence=evidence
            });
        }
        return result.AsReadOnly();
    }
}
