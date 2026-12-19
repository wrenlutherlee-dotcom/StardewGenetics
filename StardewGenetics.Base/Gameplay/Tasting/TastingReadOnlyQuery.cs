namespace StardewGenetics.Base;

/// <summary>面向玩家的合法品鉴知识只读视图；不包含基因型或非感官贡献。</summary>
internal sealed record TastingKnowledgeView(
    TastingKnowledge Knowledge,
    bool PersonalRecord,
    int? FirstTastedDay);

/// <summary>
/// B7.2 品鉴记录只读查询：仅读取既有 genetics-tasting-v1 状态，不写入、不修改指纹、
/// 不改变首次品鉴语义，也不建立平行记录系统。
/// </summary>
internal static class TastingReadOnlyQuery
{
    /// <summary>
    /// 按当前玩家与堆叠等价身份查找合法共享感官知识：
    /// 优先返回当前玩家的个人记录；否则若其他玩家已发现同一堆叠等价类别，返回农场共享知识；
    /// 未品鉴或输入不可信时返回 null。
    /// </summary>
    internal static TastingKnowledgeView? Find(TastingSaveState? state,string? playerId,
        TastingStackIdentity? identity)
    {
        if(state==null||identity==null||state.SharedKnowledge==null||state.Players==null)return null;
        if(identity.Version!=TastingContract.StackFingerprintVersion||
            !TastingSaveStateCodec.ValidSha256(identity.Fingerprint))return null;
        var knowledgeById=new Dictionary<string,TastingKnowledge>(StringComparer.Ordinal);
        foreach(var knowledge in state.SharedKnowledge)
        {
            if(knowledge==null||string.IsNullOrWhiteSpace(knowledge.KnowledgeId))continue;
            knowledgeById.TryAdd(knowledge.KnowledgeId,knowledge);
        }
        if(knowledgeById.Count==0)return null;
        if(!string.IsNullOrWhiteSpace(playerId))
        {
            var personal=state.Players.FirstOrDefault(player=>
                player!=null&&string.Equals(player.PlayerId,playerId,StringComparison.Ordinal));
            var record=personal?.Records.FirstOrDefault(item=>
                item!=null&&item.FingerprintVersion==identity.Version&&
                string.Equals(item.StackFingerprint,identity.Fingerprint,StringComparison.Ordinal));
            if(record!=null&&knowledgeById.TryGetValue(record.KnowledgeId,out var knowledge))
                return new TastingKnowledgeView(knowledge,true,record.FirstTastedDay);
        }
        TastingRecord? matched=null;
        string? matchedPlayer=null;
        foreach(var player in state.Players)
        {
            if(player==null||string.IsNullOrWhiteSpace(player.PlayerId))continue;
            foreach(var record in player.Records)
            {
                if(record==null||record.FingerprintVersion!=identity.Version||
                    !string.Equals(record.StackFingerprint,identity.Fingerprint,StringComparison.Ordinal))
                    continue;
                if(matched==null||record.FirstTastedDay<matched.FirstTastedDay||
                    record.FirstTastedDay==matched.FirstTastedDay&&
                    string.CompareOrdinal(player.PlayerId,matchedPlayer)<0)
                {
                    matched=record;
                    matchedPlayer=player.PlayerId;
                }
            }
        }
        if(matched!=null&&knowledgeById.TryGetValue(matched.KnowledgeId,out var shared))
            return new TastingKnowledgeView(shared,false,matched.FirstTastedDay);
        return null;
    }
}

/// <summary>品鉴知识只读展示文本格式化；仅使用合法感官观察与鲜食感官结论。</summary>
internal static class TastingKnowledgePresenter
{
    /// <summary>取得感官观察的本地化文本行（标签/数值）。</summary>
    internal static PresentationRow ObservationRow(SensoryObservation observation,GeneticsBrowserText text)
    {
        string label=text.EffectName(observation.EffectId);
        if(string.IsNullOrWhiteSpace(label))label=GeneticsBrowserText.ShortId(observation.EffectId);
        string shortId=GeneticsBrowserText.ShortId(observation.EffectId);
        string bandKey=BandKey(observation.Band);
        string specificKey="tasting.sensory."+shortId+"."+bandKey;
        string specific=text.Text(specificKey);
        string value=!string.Equals(specific,specificKey,StringComparison.Ordinal)
            ?specific
            :text.Text("tasting.band."+bandKey);
        if(string.Equals(value,"tasting.band."+bandKey,StringComparison.Ordinal))value=bandKey;
        return new PresentationRow(label,value);
    }

    /// <summary>取得品鉴感官结论的本地化名称；未形成结论时返回合法无结论文本。</summary>
    internal static string ConclusionLabel(TastingConclusion conclusion,GeneticsBrowserText text)
    {
        if(conclusion==TastingConclusion.None)return text.Text("tasting.conclusion.none");
        string suffix=conclusion switch
        {
            TastingConclusion.Unsuitable=>"unsuitable",
            TastingConclusion.Ordinary=>"ordinary",
            TastingConclusion.Good=>"good",
            TastingConclusion.Excellent=>"excellent",
            TastingConclusion.Outstanding=>"outstanding",
            _=>"ordinary"
        };
        string gradeKey="evaluation.grade."+suffix;
        string grade=text.Text(gradeKey);
        if(string.Equals(grade,gradeKey,StringComparison.Ordinal))grade=suffix;
        return text.Format("tasting.conclusion.sensory",grade);
    }

    private static string BandKey(SensoryBand band)=>band switch
    {
        SensoryBand.None=>"none",
        SensoryBand.Subtle=>"subtle",
        SensoryBand.Moderate=>"moderate",
        SensoryBand.Strong=>"strong",
        SensoryBand.Intense=>"intense",
        _=>"none"
    };
}
