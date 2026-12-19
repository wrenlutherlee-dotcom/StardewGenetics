using System.Text.Json;
using System.Text.Json.Serialization;

namespace StardewGenetics.Base;

internal sealed class GeneBankSharedTrait
{
    public string EffectId {get;set;}="";
    public string Label {get;set;}="";
    public string Value {get;set;}="";
}

internal sealed class GeneBankSharedRow
{
    public string Label {get;set;}="";
    public string Value {get;set;}="";
}

internal sealed class GeneBankSharedSection
{
    public string Header {get;set;}="";
    public List<GeneBankSharedRow> Rows {get;set;}=new();
}

/// <summary>主机发送给客机的已过滤种质库展示数据；不包含未掌握或被难度隐藏的遗传字段。</summary>
internal sealed class GeneBankSharedRecord
{
    public string RecordId {get;set;}="";
    public string MaterialId {get;set;}="";
    public string ItemName {get;set;}="";
    public int Quantity {get;set;}
    public int Quality {get;set;}
    public string QualityLabel {get;set;}="";
    public bool Protected {get;set;}
    public string SpeciesId {get;set;}="";
    public string SpeciesName {get;set;}="";
    public string RoleLabel {get;set;}="";
    public string KnowledgeLabel {get;set;}="";
    public List<GeneBankSharedTrait> Traits {get;set;}=new();
    public bool PloidyVisible {get;set;}
    public int? VisiblePloidy {get;set;}
    public string PloidyText {get;set;}="";
    /// <summary>线缆兼容字段名沿用旧 MasteredAllowed；语义为当前难度允许展示实际基因型。</summary>
    [JsonPropertyName("MasteredAllowed")]
    public bool GenotypeAllowed {get;set;}
    /// <summary>线缆兼容字段名沿用旧 GenotypeMasteredVisible；语义为已投影可见的实际基因型。</summary>
    [JsonPropertyName("GenotypeMasteredVisible")]
    public bool GenotypeVisible {get;set;}
    public string? GenotypeKey {get;set;}
    public string GenotypeText {get;set;}="";
    public string AlleleText {get;set;}="";
    public bool LineageAllowed {get;set;}
    public string LineageKey {get;set;}="";
    public string LineageText {get;set;}="";
    public int? VisibleGeneration {get;set;}
    public string GenerationText {get;set;}="";
    public string PhenotypeSignature {get;set;}="";
    public string SearchText {get;set;}="";
    public string DetailNote {get;set;}="";
    public bool IsCarrier {get;set;}
    public string CarrierSummary {get;set;}="";
    public List<GeneBankSharedSection> Sections {get;set;}=new();
}

internal sealed record GeneBankGuestSyncMessage
{
    public int Version {get;set;}=GeneBankGuestSession.SyncProtocolVersion;
    public string SessionId {get;set;}="";
    public long Revision {get;set;}
    public ResearchDifficulty Difficulty {get;set;}=ResearchDifficulty.Normal;
    public long CodexRevision {get;set;}
    public List<GeneBankSharedRecord>? Records {get;set;}
}

internal sealed class GeneBankSyncRequest
{
    public int Version {get;set;}=GeneBankGuestSession.SyncProtocolVersion;
}

/// <summary>客机只读共享种质库会话：校验版本、会话绑定、递增修订与载荷边界。</summary>
internal sealed class GeneBankGuestSession
{
    internal const int SyncProtocolVersion=1;
    internal const int MaximumRecords=50_000;
    internal const int MaximumTextLength=4096;
    internal const int MaximumSearchLength=65_536;
    internal const int MaximumTraits=64;
    internal const int MaximumSections=32;
    internal const int MaximumRows=256;

    internal string? SessionId {get;private set;}
    internal long Revision {get;private set;}
    internal bool IsSynchronized {get;private set;}
    internal ResearchDifficulty Difficulty {get;private set;}=ResearchDifficulty.Normal;
    internal long CodexRevision {get;private set;}
    internal IReadOnlyList<GeneBankSharedRecord> Records {get;private set;}=Array.Empty<GeneBankSharedRecord>();

    internal bool MatchesCodexState(ResearchDifficulty difficulty,long codexRevision)=>
        IsSynchronized&&Difficulty==difficulty&&CodexRevision==codexRevision;

    internal void Reset()
    {
        SessionId=null;
        Revision=0;
        IsSynchronized=false;
        Difficulty=ResearchDifficulty.Normal;
        CodexRevision=0;
        Records=Array.Empty<GeneBankSharedRecord>();
    }

    internal bool Apply(GeneBankGuestSyncMessage? message)=>
        Apply(message,message?.Difficulty??ResearchDifficulty.Normal,message?.CodexRevision??-1);

    internal bool Apply(GeneBankGuestSyncMessage? message,ResearchDifficulty expectedDifficulty,
        long expectedCodexRevision)
    {
        if(message==null||message.Version!=SyncProtocolVersion||
            !GeneBankSharedSync.ValidToken(message.SessionId)||message.Revision<0||
            !Enum.IsDefined(typeof(ResearchDifficulty),message.Difficulty)||
            !Enum.IsDefined(typeof(ResearchDifficulty),expectedDifficulty)||
            message.Difficulty!=expectedDifficulty||
            expectedCodexRevision<0||message.CodexRevision!=expectedCodexRevision||
            message.Records==null||message.Records.Count>MaximumRecords)return false;
        if(SessionId!=null&&!string.Equals(SessionId,message.SessionId,StringComparison.Ordinal))return false;
        if(IsSynchronized&&message.Revision<=Revision)return false;
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var record in message.Records)
        {
            if(!GeneBankSharedSync.Valid(record)||!seen.Add(record.RecordId))return false;
            // 客机再次按当前难度校验主机投影：禁止难度不允许的实际基因型/倍性/家系标记进入共享视图。
            if(!GeneticsVisibility.Allows(message.Difficulty,GeneticInfoAccess.ActualGenotype)&&
                (record.GenotypeAllowed||record.GenotypeVisible||record.GenotypeKey!=null))return false;
            if(!GeneticsVisibility.Allows(message.Difficulty,GeneticInfoAccess.MaterialPloidy)&&
                (record.PloidyVisible||record.VisiblePloidy.HasValue))return false;
            if(!GeneticsVisibility.Allows(message.Difficulty,GeneticInfoAccess.LineageAndGeneration)&&
                (record.LineageAllowed||!string.IsNullOrEmpty(record.LineageKey)||
                    record.VisibleGeneration.HasValue))return false;
        }
        SessionId=message.SessionId;
        Revision=message.Revision;
        Difficulty=message.Difficulty;
        CodexRevision=message.CodexRevision;
        IsSynchronized=true;
        Records=message.Records.ToArray();
        return true;
    }
}

internal static class GeneBankSharedSync
{
    internal static bool ValidToken(string? value)
    {
        if(string.IsNullOrWhiteSpace(value)||value.Length>128)return false;
        foreach(char c in value)if(char.IsControl(c)||char.IsWhiteSpace(c))return false;
        return true;
    }

    private static bool Text(string? value,int maximum=GeneBankGuestSession.MaximumTextLength)=>
        value!=null&&value.Length<=maximum;

    internal static bool Valid(GeneBankSharedRecord? record)
    {
        if(record==null||!ValidToken(record.RecordId)||!ValidToken(record.MaterialId)||
            !Text(record.ItemName)||record.Quantity<=0||
            record.Quality is not (0 or 1 or 2 or 4)||!Text(record.QualityLabel)||
            !Text(record.SpeciesId)||!Text(record.SpeciesName)||!Text(record.RoleLabel)||
            !Text(record.KnowledgeLabel)||!Text(record.PloidyText)||
            !Text(record.GenotypeText)||!Text(record.AlleleText)||!Text(record.LineageText)||
            !Text(record.GenerationText)||!Text(record.PhenotypeSignature)||
            !Text(record.SearchText,GeneBankGuestSession.MaximumSearchLength)||!Text(record.DetailNote)||
            !Text(record.CarrierSummary)||
            record.Traits==null||record.Traits.Count>GeneBankGuestSession.MaximumTraits||
            record.Sections==null||record.Sections.Count>GeneBankGuestSession.MaximumSections)return false;
        if(record.GenotypeKey!=null&&!ValidToken(record.GenotypeKey))return false;
        if(record.GenotypeVisible&&!record.GenotypeAllowed)return false;
        if(!record.GenotypeVisible&&record.GenotypeKey!=null)return false;
        if(record.LineageKey!=null&&!Text(record.LineageKey,256))return false;
        foreach(var trait in record.Traits)
        {
            if(trait==null||!Text(trait.EffectId,256)||!Text(trait.Label)||!Text(trait.Value))return false;
        }
        foreach(var section in record.Sections)
        {
            if(section==null||!Text(section.Header)||section.Rows==null||
                section.Rows.Count>GeneBankGuestSession.MaximumRows)return false;
            foreach(var row in section.Rows)
                if(row==null||!Text(row.Label)||!Text(row.Value))return false;
        }
        return true;
    }

    internal static GeneBankSharedRecord FromView(GeneBankRecordView view)
    {
        var record=new GeneBankSharedRecord
        {
            RecordId=view.RecordId,
            MaterialId=view.MaterialId,
            ItemName=view.ItemName,
            Quantity=view.Quantity,
            Quality=view.Quality,
            QualityLabel=view.QualityLabel,
            Protected=view.Protected,
            SpeciesId=view.SpeciesId,
            SpeciesName=view.SpeciesName,
            RoleLabel=view.RoleLabel,
            KnowledgeLabel=view.KnowledgeLabel,
            PloidyVisible=view.PloidyVisible,
            VisiblePloidy=view.PloidyVisible?view.VisiblePloidy:null,
            PloidyText=view.VisiblePloidyText,
            GenotypeAllowed=view.GenotypeAllowed,
            GenotypeVisible=view.GenotypeVisible,
            GenotypeKey=view.GenotypeVisible?view.VisibleGenotypeKey:null,
            GenotypeText=view.VisibleGenotypeText,
            AlleleText=view.VisibleAlleleText,
            LineageAllowed=view.LineageAllowed,
            LineageKey=view.LineageAllowed?view.VisibleLineageKey:string.Empty,
            LineageText=view.VisibleLineageText,
            VisibleGeneration=view.LineageAllowed?view.VisibleGeneration:null,
            GenerationText=view.VisibleGenerationText,
            PhenotypeSignature=view.PhenotypeSignature,
            SearchText=view.SearchText,
            DetailNote=view.Detail.Note,
            IsCarrier=view.IsCarrier,
            CarrierSummary=view.CarrierSummary
        };
        record.Traits.AddRange(view.VisibleTraits.Select(trait=>new GeneBankSharedTrait
        {
            EffectId=trait.EffectId,
            Label=trait.Label,
            Value=trait.Value
        }));
        foreach(var section in view.Detail.Sections)
        {
            var shared=new GeneBankSharedSection { Header=section.Header };
            shared.Rows.AddRange(section.Rows.Select(row=>new GeneBankSharedRow
            {
                Label=row.Label,
                Value=row.Value
            }));
            record.Sections.Add(shared);
        }
        return record;
    }

    internal static GeneBankRecordView ToView(GeneBankSharedRecord record,string statusLabel,
        string title,string helpText,GeneticsBrowserText text)
    {
        var sections=record.Sections.Select(section=>new PresentationSection(section.Header,
            section.Rows.Select(row=>new PresentationRow(row.Label,row.Value)).ToArray())).ToArray();
        var detail=new MaterialDetailViewModel(
            string.IsNullOrWhiteSpace(title)?text.Text("material.title"):title,
            record.ItemName,
            record.KnowledgeLabel,
            record.DetailNote,
            sections,
            helpText);
        var traits=record.Traits.Select(trait=>new GeneBankVisibleTrait(trait.EffectId,trait.Label,trait.Value)).ToArray();
        var geneSearch=record.GenotypeAllowed&&record.GenotypeVisible
            ?GeneBankSearch.ParseVisibleGenotype(record.GenotypeText,text)
            :Array.Empty<GeneBankGeneSearchEntry>();
        var knowledge=record.KnowledgeLabel switch
        {
            _ when record.KnowledgeLabel==text.Text("codex.status.mastered")=>KnowledgeLevel.Mastered,
            _ when record.KnowledgeLabel==text.Text("codex.status.observed")=>KnowledgeLevel.Observed,
            _ when record.KnowledgeLabel==text.Text("codex.status.encountered")=>KnowledgeLevel.Encountered,
            _=>KnowledgeLevel.Unknown
        };
        _=statusLabel;
        return new GeneBankRecordView
        {
            RecordId=record.RecordId,
            MaterialId=record.MaterialId,
            ItemName=record.ItemName,
            Quantity=record.Quantity,
            Quality=record.Quality,
            QualityLabel=record.QualityLabel,
            Protected=record.Protected,
            SpeciesId=record.SpeciesId,
            SpeciesName=record.SpeciesName,
            RoleLabel=record.RoleLabel,
            Knowledge=knowledge,
            KnowledgeLabel=record.KnowledgeLabel,
            VisibleTraits=traits,
            PloidyVisible=record.PloidyVisible,
            VisiblePloidy=record.PloidyVisible?record.VisiblePloidy:null,
            VisiblePloidyText=record.PloidyText,
            GenotypeAllowed=record.GenotypeAllowed,
            GenotypeVisible=record.GenotypeVisible,
            VisibleGenotypeKey=record.GenotypeVisible?record.GenotypeKey:null,
            VisibleGenotypeText=record.GenotypeAllowed
                ?record.GenotypeVisible?record.GenotypeText:text.Text("codex.state.unknown")
                :text.Text("codex.state.restricted"),
            VisibleAlleleText=record.GenotypeAllowed
                ?record.GenotypeVisible?record.AlleleText:text.Text("codex.state.unknown")
                :text.Text("codex.state.restricted"),
            LineageAllowed=record.LineageAllowed,
            VisibleLineageKey=record.LineageAllowed?record.LineageKey:string.Empty,
            VisibleLineageText=record.LineageText,
            VisibleGeneration=record.LineageAllowed?record.VisibleGeneration:null,
            VisibleGenerationText=record.GenerationText,
            PhenotypeSignature=record.PhenotypeSignature,
            SearchText=record.SearchText,
            GeneSearch=geneSearch,
            IsCarrier=record.IsCarrier,
            CarrierSummary=record.CarrierSummary??string.Empty,
            Detail=detail
        };
    }

    internal static GeneBankGuestSyncMessage CreateMessage(string sessionId,long revision,
        IReadOnlyList<GeneBankRecordView> views,ResearchDifficulty difficulty=ResearchDifficulty.Normal,
        long codexRevision=0)=>
        new()
        {
            Version=GeneBankGuestSession.SyncProtocolVersion,
            SessionId=sessionId,
            Revision=revision,
            Difficulty=difficulty,
            CodexRevision=codexRevision,
            Records=views.Select(FromView).ToList()
        };

    internal static string Encode(GeneBankGuestSyncMessage message)=>JsonSerializer.Serialize(message);
}
