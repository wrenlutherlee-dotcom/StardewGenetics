using System.Globalization;

namespace StardewGenetics.Base;

/// <summary>一次成功送礼前的只读偏好评估计划；仅在原版 receiveGift 正常返回后才提交发现与反馈。</summary>
internal sealed record NpcGiftPreferencePlan(
    NpcPreferenceProfile Profile,
    NpcPreferenceEvaluation Evaluation,
    IReadOnlyList<NpcPreferenceDiscoveryEntry> Discoveries);

/// <summary>送礼偏好 HUD 文本格式化：沿用通用模板，区分普通/休闲完整反馈与困难/硬核模糊反馈。</summary>
internal static class NpcPreferenceFeedbackFormatter
{
    internal static string Format(NpcGiftPreferencePlan? plan,IReadOnlyList<NpcPreferenceDiscoveryEntry>? added,
        ResearchDifficulty difficulty,GeneticsBrowserText text)
    {
        if(plan==null||text==null)return string.Empty;
        var evaluation=plan.Evaluation;
        var lines=new List<string>();
        if(difficulty is ResearchDifficulty.Hard or ResearchDifficulty.Hardcore)
        {
            lines.Add(text.Text(evaluation.MatchLevel==NpcPreferenceMatchLevel.HighMatch
                ?"npc.gift.feedback.vague.high"
                :"npc.gift.feedback.vague.severe"));
            if(evaluation.BonusEligible)lines.Add(text.Text("npc.gift.feedback.vague.bonus"));
            return string.Join("\n",lines);
        }
        lines.Add(text.Text(evaluation.MatchLevel==NpcPreferenceMatchLevel.HighMatch
            ?"npc.gift.feedback.match.high"
            :"npc.gift.feedback.match.severe"));
        if(evaluation.TasteChanged)
        {
            lines.Add(text.Format("npc.gift.feedback.taste",
                NpcPreferencePresentation.TasteName(evaluation.VanillaTaste,text),
                NpcPreferencePresentation.TasteName(evaluation.FinalTaste,text)));
        }
        if(evaluation.EffectiveTraits.Count>0)
        {
            string names=string.Join(", ",evaluation.EffectiveTraits.Select(trait=>text.EffectName(trait.EffectId)));
            lines.Add(text.Format("npc.gift.feedback.traits",names));
        }
        if(added!=null&&added.Count>0)
        {
            var seen=new HashSet<string>(StringComparer.Ordinal);
            var summaries=new List<string>();
            foreach(var entry in added)
            {
                if(entry==null||string.IsNullOrWhiteSpace(entry.EffectId)||!seen.Add(entry.EffectId))continue;
                var preference=plan.Profile.Preferences.FirstOrDefault(item=>
                    string.Equals(item.EffectId,entry.EffectId,StringComparison.Ordinal));
                summaries.Add(preference==null
                    ?text.EffectName(entry.EffectId)
                    :NpcPreferencePresentation.ShortPreferenceSummary(preference,text));
            }
            if(summaries.Count>0)
                lines.Add(text.Format("npc.gift.feedback.discovered",string.Join("; ",summaries)));
        }
        if(evaluation.BonusEligible)
            lines.Add(text.Format("npc.gift.feedback.bonus",evaluation.BonusPercent));
        return string.Join("\n",lines);
    }
}

/// <summary>NPC 偏好详情只读展示结果；所有内容均已按当前难度与发现状态过滤。</summary>
internal sealed record NpcPreferenceDetailView(string Note,IReadOnlyList<PresentationSection> Sections);

/// <summary>NPC 偏好页面只读数据源；由运行期按当前内容配置、共享发现与难度构建。</summary>
internal sealed class NpcPreferencePageSource
{
    internal ResearchDifficulty Difficulty {get;init;}=ResearchDifficulty.Normal;
    internal IReadOnlyList<NpcPreferenceProfile> Profiles {get;init;}=Array.Empty<NpcPreferenceProfile>();
    internal IReadOnlySet<string> DiscoveredKeys {get;init;}=new HashSet<string>(StringComparer.Ordinal);
    internal Func<string,string?>? DisplayNameResolver {get;init;}
}

/// <summary>NPC 偏好展示辅助：按难度投影偏好参数，困难/硬核不泄露未掌握的具体偏好参数。</summary>
internal static class NpcPreferencePresentation
{
    internal static string DiscoveryKey(string npcId,string effectId)=>npcId+"\u0001"+effectId;

    internal static IReadOnlySet<string> DiscoveryKeys(CodexSaveState? state)
    {
        var keys=new HashSet<string>(StringComparer.Ordinal);
        if(state?.NpcPreferenceDiscoveries==null)return keys;
        foreach(var entry in state.NpcPreferenceDiscoveries)
        {
            if(entry==null||string.IsNullOrWhiteSpace(entry.NpcId)||string.IsNullOrWhiteSpace(entry.EffectId))
                continue;
            keys.Add(DiscoveryKey(entry.NpcId,entry.EffectId));
        }
        return keys;
    }

    internal static string DisplayName(NpcPreferenceProfile profile,Func<string,string?>? resolver)
    {
        if(!string.IsNullOrWhiteSpace(profile.DisplayName))return profile.DisplayName!;
        string? resolved=null;
        try{resolved=resolver?.Invoke(profile.NpcId);}
        catch(Exception){resolved=null;}
        if(!string.IsNullOrWhiteSpace(resolved))return resolved!.Trim();
        return GeneticsBrowserText.ShortId(profile.NpcId);
    }

    internal static NpcPreferenceDetailView BuildDetail(NpcPreferenceProfile profile,
        IReadOnlySet<string>? discoveredKeys,ResearchDifficulty difficulty,GeneticsBrowserText text)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(text);
        var discovered=discoveredKeys??new HashSet<string>(StringComparer.Ordinal);
        string note;
        var sections=new List<PresentationSection>();
        if(difficulty==ResearchDifficulty.Casual)
        {
            note=text.Text("npc.detail.note.casual");
            sections.Add(BuildPreferenceSection(profile.Preferences,text));
        }
        else if(difficulty==ResearchDifficulty.Normal)
        {
            var visible=profile.Preferences.Where(preference=>
                discovered.Contains(DiscoveryKey(profile.NpcId,preference.EffectId))).ToArray();
            if(visible.Length==0)
            {
                note=text.Text("npc.detail.note.normal-undiscovered");
            }
            else
            {
                note=text.Text("npc.detail.note.normal-discovered");
                sections.Add(BuildPreferenceSection(visible,text));
            }
        }
        else
        {
            bool any=profile.Preferences.Any(preference=>
                discovered.Contains(DiscoveryKey(profile.NpcId,preference.EffectId)));
            note=text.Text(any?"npc.detail.note.vague-known":"npc.detail.note.vague-unknown");
        }
        return new(note,Array.AsReadOnly(sections.ToArray()));
    }

    private static PresentationSection BuildPreferenceSection(
        IEnumerable<NpcTraitPreferenceDefinition> preferences,GeneticsBrowserText text)
    {
        var rows=new List<PresentationRow>();
        foreach(var preference in preferences)
        {
            string label=text.EffectName(preference.EffectId);
            string direction=DirectionText(preference.Curve,text);
            string weight=text.Format("npc.preference.weight",FormatDecimal(preference.Weight));
            rows.Add(new(label,direction+" · "+weight));
        }
        return new(text.Text("npc.detail.section.preferences"),Array.AsReadOnly(rows.ToArray()));
    }

    internal static string DirectionText(EvaluationCurveDefinition curve,GeneticsBrowserText text)
    {
        switch(curve.Kind)
        {
            case EvaluationCurveKind.Positive:
                return text.Format("npc.preference.direction.positive",
                    FormatDecimal(curve.Min),FormatDecimal(curve.Max));
            case EvaluationCurveKind.Inverse:
                return text.Format("npc.preference.direction.inverse",
                    FormatDecimal(curve.Min),FormatDecimal(curve.Max));
            case EvaluationCurveKind.Optimal:
                return text.Format("npc.preference.direction.optimal",
                    FormatDecimal(curve.Min),FormatDecimal(curve.IdealMin),
                    FormatDecimal(curve.IdealMax),FormatDecimal(curve.Max));
            case EvaluationCurveKind.Threshold:
                return text.Format("npc.preference.direction.threshold",
                    curve.Thresholds.Count.ToString(CultureInfo.InvariantCulture));
            default:
                return string.Empty;
        }
    }

    internal static string ShortPreferenceSummary(NpcTraitPreferenceDefinition preference,GeneticsBrowserText text)=>
        text.EffectName(preference.EffectId)+" — "+DirectionText(preference.Curve,text);

    internal static string TasteName(int taste,GeneticsBrowserText text)=>
        text.Text(NpcPreferenceEngine.TasteNameKey(taste));

    internal static string FormatDecimal(decimal? value)=>
        (value??0m).ToString("0.###",CultureInfo.InvariantCulture);
}

/// <summary>NPC 偏好页面列表条目；仅公开稳定标识解析后的显示名。</summary>
internal sealed class NpcPreferenceEntryItem : ObservableObject
{
    private bool selected;

    internal NpcPreferenceEntryItem(NpcPreferenceProfile profile,string displayName)
    {
        Profile=profile;
        DisplayName=displayName;
    }

    internal NpcPreferenceProfile Profile {get;}
    public string NpcId=>Profile.NpcId;
    public string DisplayName {get;}
    public bool Selected
    {
        get=>selected;
        internal set
        {
            if(selected==value)return;
            selected=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayLine));
            OnPropertyChanged(nameof(Opacity));
        }
    }
    public string DisplayLine=>(selected?"* ":"  ")+DisplayName;
    public float Opacity=>selected?1f:0.62f;
}

/// <summary>
/// 图鉴内嵌的 NPC 偏好只读页面视图模型：仅展示当前难度允许的偏好信息，
/// 不写入偏好、不触发送礼结算、不新增独立图鉴界面。
/// </summary>
internal sealed class NpcPreferencePageViewModel : ObservableObject
{
    private readonly Func<NpcPreferencePageSource> sourceReader;
    private readonly GeneticsBrowserText text;
    private NpcPreferencePageSource source=new();
    private IReadOnlyList<NpcPreferenceEntryItem> entries=Array.Empty<NpcPreferenceEntryItem>();
    private NpcPreferenceEntryItem? selected;
    private NpcPreferenceDetailView? detail;

    internal NpcPreferencePageViewModel(Func<NpcPreferencePageSource> sourceReader,GeneticsBrowserText text)
    {
        this.sourceReader=sourceReader??throw new ArgumentNullException(nameof(sourceReader));
        this.text=text??throw new ArgumentNullException(nameof(text));
        Refresh();
    }

    public string Title=>text.Text("npc.title");
    public string Subtitle=>text.Text("npc.subtitle");
    public string OpenEntryLabel=>text.Text("npc.page.open");
    public string BackToCodexLabel=>text.Text("npc.page.back");
    public string ListHeader=>text.Text("npc.list.header");
    public string DetailHeader=>text.Text("npc.detail.header");
    public string EmptyMessage=>text.Text("npc.list.empty");
    public string EntriesHeader=>text.Format("npc.results",entries.Count);
    public IReadOnlyList<NpcPreferenceEntryItem> Entries=>entries;
    public bool HasEntries=>entries.Count>0;
    public bool IsEmpty=>entries.Count==0;
    public bool HasSelected=>selected!=null;
    public string SelectedTitle=>selected?.DisplayName??text.Text("npc.detail.empty-title");
    public string SelectedSubtitle=>string.Empty;
    public string SelectedNote=>detail?.Note??string.Empty;
    public bool HasSelectedNote=>!string.IsNullOrWhiteSpace(SelectedNote);
    public IReadOnlyList<PresentationSection> SelectedSections=>
        detail?.Sections??Array.Empty<PresentationSection>();

    /// <summary>重新读取当前偏好配置、发现记录与难度，并保持原选中项（若仍存在）。</summary>
    public void Refresh()
    {
        string? previousId=selected?.NpcId;
        NpcPreferencePageSource next;
        try{next=sourceReader()??new NpcPreferencePageSource();}
        catch(Exception){next=new NpcPreferencePageSource();}
        source=next;
        entries=source.Profiles
            .OrderBy(profile=>NpcPreferencePresentation.DisplayName(profile,source.DisplayNameResolver),
                StringComparer.OrdinalIgnoreCase)
            .ThenBy(profile=>profile.NpcId,StringComparer.Ordinal)
            .Select(profile=>new NpcPreferenceEntryItem(profile,
                NpcPreferencePresentation.DisplayName(profile,source.DisplayNameResolver)))
            .ToArray();
        selected=entries.FirstOrDefault(item=>string.Equals(item.NpcId,previousId,StringComparison.Ordinal))
            ??entries.FirstOrDefault();
        if(selected!=null)selected.Selected=true;
        RebuildDetail();
        NotifyAll();
    }

    public void SelectEntry(NpcPreferenceEntryItem? item)
    {
        if(item==null||selected!=null&&string.Equals(item.NpcId,selected.NpcId,StringComparison.Ordinal))return;
        if(selected!=null)selected.Selected=false;
        selected=item;
        item.Selected=true;
        RebuildDetail();
        NotifyAll();
    }

    private void RebuildDetail()
    {
        if(selected==null)
        {
            detail=null;
            return;
        }
        try
        {
            detail=NpcPreferencePresentation.BuildDetail(selected.Profile,source.DiscoveredKeys,
                source.Difficulty,text);
        }
        catch(Exception)
        {
            detail=new NpcPreferenceDetailView(text.Text("npc.detail.note.vague-unknown"),
                Array.Empty<PresentationSection>());
        }
    }

    private void NotifyAll()
    {
        foreach(var property in new[]
                {
                    nameof(Entries),nameof(HasEntries),nameof(IsEmpty),nameof(EntriesHeader),
                    nameof(HasSelected),nameof(SelectedTitle),nameof(SelectedSubtitle),
                    nameof(SelectedNote),nameof(HasSelectedNote),nameof(SelectedSections)
                })
            OnPropertyChanged(property);
    }
}
