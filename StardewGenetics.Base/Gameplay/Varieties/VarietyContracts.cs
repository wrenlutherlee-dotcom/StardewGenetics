using System.Globalization;
using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Base;

/// <summary>B9.1 品种登记持久化与身份契约常量；仅保存身份键与玩家登记信息，不保存派生表型。</summary>
internal static class VarietyContract
{
    internal const string SaveDataKey="genetics-varieties-v1";
    internal const int SaveSchemaVersion=1;
    internal const int MaxNameLength=32;
    internal const int MaxVarieties=4096;
    internal const int MaxSpeciesIdLength=256;
    internal const int MaxVarietyIdLength=64;
    internal const int MaxGenotypeKeyLength=32768;
    internal const int MaximumJsonLength=4_000_000;
    internal const string GenotypeKeyPrefix="sg-variety-genotype-v1;";
    internal const string VarietyIdPrefix="var-";
}

/// <summary>品种登记记录：最小稳定身份、名称与首次登记游戏日；不包含基因型副本、表型或材料实例绑定。</summary>
internal sealed record VarietyRecord(
    string VarietyId,
    string SpeciesId,
    string GenotypeKey,
    string Name,
    int RegisteredDay);

/// <summary>genetics-varieties-v1 存档状态。</summary>
internal sealed class VarietySaveState
{
    public int Version {get;set;}=VarietyContract.SaveSchemaVersion;
    public List<VarietyRecord> Varieties {get;set;}=new();
}

/// <summary>品种档案加载状态；损坏或未知版本保持只读并保留原始文本。</summary>
internal enum VarietyLoadStatus
{
    Fresh=0,
    Loaded=1,
    Invalid=2,
    ReadFailed=3
}

/// <summary>品种登记写入会话角色；仅主机可写，客机在多人冻结期间保持只读且不同步新品种数据。</summary>
internal enum VarietySessionRole
{
    None=0,
    Host=1,
    Guest=2
}

/// <summary>品种身份解析错误；缺失第三方定义与非法材料区分返回，不静默丢弃已有记录。</summary>
internal enum VarietyIdentityError
{
    None=0,
    Unavailable=1,
    InvalidMaterial=2,
    UnsupportedMaterial=3,
    UnknownSpecies=4,
    UnknownSchema=5,
    ContentOutdated=6
}

/// <summary>品种管理操作结果状态；覆盖注册、重复、改名、注销及各类失败反馈。</summary>
internal enum VarietyMutationStatus
{
    Registered=0,
    Duplicate=1,
    Renamed=2,
    Removed=3,
    NoChange=4,
    NotFound=5,
    NameEmpty=6,
    NameTooLong=7,
    NameInvalidCharacters=8,
    InvalidMaterial=9,
    UnsupportedMaterial=10,
    ContentOutdated=11,
    CapacityExceeded=12,
    SizeLimitExceeded=13,
    ReadOnly=14,
    Unavailable=15,
    GenotypeNotVisible=16,
    GenotypeNotKnown=17
}

/// <summary>品种操作结果；Registered/Renamed/Removed 携带当前或变更后记录，Duplicate 携带已有记录。</summary>
internal sealed record VarietyMutationResult(VarietyMutationStatus Status,VarietyRecord? Record=null)
{
    internal bool Changed=>Status is VarietyMutationStatus.Registered or VarietyMutationStatus.Renamed
        or VarietyMutationStatus.Removed;
}

/// <summary>品种名称校验错误。</summary>
internal enum VarietyNameError
{
    None=0,
    Empty=1,
    TooLong=2,
    InvalidCharacters=3
}

/// <summary>品种名称校验：去除首尾空白，拒绝空值、超长、控制/格式/行分隔字符及未配对代理项。</summary>
internal static class VarietyNameRules
{
    internal static bool TryNormalize(string? input,out string normalized,out VarietyNameError error)
    {
        normalized=string.Empty;
        error=VarietyNameError.None;
        if(input==null)
        {
            error=VarietyNameError.Empty;
            return false;
        }
        string trimmed=input.Trim();
        if(trimmed.Length==0)
        {
            error=VarietyNameError.Empty;
            return false;
        }
        if(trimmed.Length>VarietyContract.MaxNameLength)
        {
            error=VarietyNameError.TooLong;
            return false;
        }
        for(int index=0;index<trimmed.Length;index++)
        {
            char value=trimmed[index];
            if(char.IsControl(value)||char.IsSurrogate(value))
            {
                error=VarietyNameError.InvalidCharacters;
                return false;
            }
            var category=CharUnicodeInfo.GetUnicodeCategory(value);
            if(category is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                error=VarietyNameError.InvalidCharacters;
                return false;
            }
        }
        normalized=trimmed;
        return true;
    }

    internal static VarietyMutationStatus ToMutationStatus(VarietyNameError error)=>error switch
    {
        VarietyNameError.Empty=>VarietyMutationStatus.NameEmpty,
        VarietyNameError.TooLong=>VarietyMutationStatus.NameTooLong,
        VarietyNameError.InvalidCharacters=>VarietyMutationStatus.NameInvalidCharacters,
        _=>VarietyMutationStatus.NoChange
    };
}

/// <summary>由合法遗传记录解析出的完整品种身份；仅内存传递，不保存实例 ID、表型或规则指纹。</summary>
internal sealed record ResolvedVarietyIdentity(
    string SpeciesId,
    string SchemaId,
    int SchemaVersion,
    int Ploidy,
    string GenotypeKey);

/// <summary>稳定的品种身份字典索引结构；解析后的基因型键用于精确查找。</summary>
internal sealed class VarietyGenotypeDescriptor : IEquatable<VarietyGenotypeDescriptor>
{
    internal VarietyGenotypeDescriptor(string speciesId,string schemaId,int schemaVersion,
        GeneticMaterialKind kind,int ploidy)
    {
        SpeciesId=speciesId;
        SchemaId=schemaId;
        SchemaVersion=schemaVersion;
        Kind=kind;
        Ploidy=ploidy;
    }

    internal string SpeciesId {get;}
    internal string SchemaId {get;}
    internal int SchemaVersion {get;}
    internal GeneticMaterialKind Kind {get;}
    internal int Ploidy {get;}

    public bool Equals(VarietyGenotypeDescriptor? other)=>
        other!=null&&string.Equals(SpeciesId,other.SpeciesId,StringComparison.Ordinal)&&
        string.Equals(SchemaId,other.SchemaId,StringComparison.Ordinal)&&
        SchemaVersion==other.SchemaVersion&&Kind==other.Kind&&Ploidy==other.Ploidy;

    public override bool Equals(object? obj)=>Equals(obj as VarietyGenotypeDescriptor);

    public override int GetHashCode()=>HashCode.Combine(SpeciesId,SchemaId,SchemaVersion,Kind,Ploidy);
}
