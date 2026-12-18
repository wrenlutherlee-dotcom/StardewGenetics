namespace StardewGenetics.Base;

/// <summary>技能注册尝试的显式结果；不依赖具体第三方框架类型。</summary>
internal enum GeneticsSkillRegistrationOutcome
{
    NotAttempted,
    Registered,
    AlreadyAttempted,
    DependencyUnavailable,
    InvalidConfig,
    SkillIdConflict,
    QueryKeyConflict,
    ProfessionIdCollision,
    IdContractMismatch,
    RegistrationFailed,
    VerificationFailed
}

/// <summary>技能注册结果及可供日志/诊断使用的说明。</summary>
internal sealed record GeneticsSkillRegistrationResult(
    GeneticsSkillRegistrationOutcome Outcome,
    string Message,
    string? DependencyVersion = null,
    IReadOnlyDictionary<string,int>? ProfessionIds = null);

/// <summary>技能注册尝试的只进状态门：进程内仅允许开始一次，失败后不自动重试。</summary>
internal enum GeneticsSkillRegistrationState
{
    NotStarted,
    InProgress,
    Registered,
    Failed
}

/// <summary>防止重复注册及不确定失败后重试的纯状态门。</summary>
internal sealed class GeneticsSkillRegistrationGate
{
    internal GeneticsSkillRegistrationState State {get;private set;}=GeneticsSkillRegistrationState.NotStarted;

    /// <summary>尝试占用唯一注册机会；已开始、成功或失败后均返回 false。</summary>
    internal bool TryBegin()
    {
        if(State!=GeneticsSkillRegistrationState.NotStarted)return false;
        State=GeneticsSkillRegistrationState.InProgress;
        return true;
    }

    /// <summary>结束当前尝试并固化成功/失败终态；非进行中状态忽略。</summary>
    internal void Complete(bool registered)
    {
        if(State!=GeneticsSkillRegistrationState.InProgress)return;
        State=registered?GeneticsSkillRegistrationState.Registered:GeneticsSkillRegistrationState.Failed;
    }
}

/// <summary>单个职业的计划映射，含稳定完整字符串 ID 与派生整数 ID。</summary>
internal sealed record GeneticsProfessionPlan(
    string Key,
    string FullId,
    int Level,
    string? ParentKey,
    string NameKey,
    string DescriptionKey,
    string IconSpriteKey,
    int VanillaId);

/// <summary>SpaceCore 职业二选一分支计划（等级、两项职业及可选前置职业）。</summary>
internal sealed record GeneticsProfessionPairPlan(int Level,string FirstKey,string SecondKey,string? RequiresKey);

/// <summary>技能注册的纯数据计划，与 SpaceCore 所需的槽位顺序和曲线/ID 契约保持一致。</summary>
internal sealed class GeneticsSkillRegistrationPlan
{
    internal static readonly string[] RequiredProfessionOrder=
    {
        "breeder","researcher","selection_expert","propagation_expert","gene_engineer","geneticist"
    };

    internal static readonly IReadOnlyList<int> ReservedVanillaProfessionIds=
        Enumerable.Range(0,32).ToArray();

    internal string SkillId {get;private init;}="";
    internal string NameKey {get;private init;}="";
    internal string DescriptionKey {get;private init;}="";
    internal string IconTexture {get;private init;}="";
    internal string IconSpriteKey {get;private init;}="";
    internal int MaxLevel {get;private init;}
    internal int[] ExperienceCurve {get;private init;}=Array.Empty<int>();
    internal string PlayerLevelQueryKey {get;private init;}="";
    internal IReadOnlyList<GeneticsProfessionPlan> Professions {get;private init;}=Array.Empty<GeneticsProfessionPlan>();
    internal IReadOnlyList<GeneticsProfessionPairPlan> ProfessionPairs {get;private init;}=Array.Empty<GeneticsProfessionPairPlan>();
    internal IReadOnlyDictionary<string,GeneticsProfessionPlan> ByKey {get;private init;}=
        new Dictionary<string,GeneticsProfessionPlan>(StringComparer.Ordinal);

    /// <summary>由已批准配置构造注册计划；配置无效或职业顺序不完整时返回 null。</summary>
    internal static GeneticsSkillRegistrationPlan? Build(GeneticsSkillConfig? config)
    {
        if(config==null||!config.Valid())return null;
        var definitions=config.Professions.ToDictionary(item=>item.Key,StringComparer.Ordinal);
        if(RequiredProfessionOrder.Any(key=>!definitions.ContainsKey(key)))return null;
        var professions=new List<GeneticsProfessionPlan>(RequiredProfessionOrder.Length);
        foreach(string key in RequiredProfessionOrder)
        {
            var definition=definitions[key];
            professions.Add(new GeneticsProfessionPlan(
                definition.Key,
                definition.FullId,
                definition.Level,
                definition.ParentKey,
                definition.NameKey,
                definition.DescriptionKey,
                definition.IconSpriteKey,
                GeneticsProfessionIdContract.ProfessionVanillaId(config.SkillId,definition.FullId)));
        }
        var pairs=new[]
        {
            new GeneticsProfessionPairPlan(5,"breeder","researcher",null),
            new GeneticsProfessionPairPlan(10,"selection_expert","propagation_expert","breeder"),
            new GeneticsProfessionPairPlan(10,"gene_engineer","geneticist","researcher")
        };
        return new GeneticsSkillRegistrationPlan
        {
            SkillId=config.SkillId,
            NameKey=config.NameKey,
            DescriptionKey=config.DescriptionKey,
            IconTexture=config.IconTexture,
            IconSpriteKey=config.IconSpriteKey,
            MaxLevel=config.MaxLevel,
            ExperienceCurve=config.ExperienceCurve.ToArray(),
            PlayerLevelQueryKey=PlayerLevelQueryKeyFor(config.SkillId),
            Professions=professions.ToArray(),
            ProfessionPairs=pairs,
            ByKey=professions.ToDictionary(item=>item.Key,StringComparer.Ordinal)
        };
    }

    /// <summary>按 SpaceCore 1.28.4 契约（skill.Id.ToUpper()）生成状态查询键以保持预检/复核一致。</summary>
    internal static string PlayerLevelQueryKeyFor(string skillId)=>
        "PLAYER_"+skillId.ToUpper()+"_LEVEL";

    /// <summary>
    /// 注册前纯预检：校验配置、技能 ID 重复（SpaceCore 字典 OrdinalIgnoreCase）、
    /// 状态查询键占用及整数职业 ID 与保留原版/既有职业冲突。返回 Registered 表示预检通过且 plan 非空。
    /// </summary>
    internal static GeneticsSkillRegistrationOutcome Preflight(
        GeneticsSkillConfig? config,
        IEnumerable<string>? existingSkillIds,
        Func<string,bool>? queryKeyExists,
        IEnumerable<int>? occupiedProfessionIds,
        out GeneticsSkillRegistrationPlan? plan,
        out string message)
    {
        plan=null;
        if(config==null||!config.Valid())
        {
            message="Genetics skill configuration is missing or invalid.";
            return GeneticsSkillRegistrationOutcome.InvalidConfig;
        }
        var candidate=Build(config);
        if(candidate==null)
        {
            message="Genetics skill configuration could not be mapped to the required profession layout.";
            return GeneticsSkillRegistrationOutcome.InvalidConfig;
        }
        if(existingSkillIds!=null&&existingSkillIds.Any(id=>
            !string.IsNullOrWhiteSpace(id)&&
            string.Equals(id.Trim(),candidate.SkillId,StringComparison.OrdinalIgnoreCase)))
        {
            message=$"Skill ID '{candidate.SkillId}' is already registered.";
            return GeneticsSkillRegistrationOutcome.SkillIdConflict;
        }
        if(queryKeyExists!=null&&queryKeyExists(candidate.PlayerLevelQueryKey))
        {
            message=$"Game state query '{candidate.PlayerLevelQueryKey}' is already registered.";
            return GeneticsSkillRegistrationOutcome.QueryKeyConflict;
        }
        var expectedIds=new HashSet<int>();
        foreach(var profession in candidate.Professions)
        {
            if(!expectedIds.Add(profession.VanillaId)||
                ReservedVanillaProfessionIds.Contains(profession.VanillaId)||
                (occupiedProfessionIds!=null&&occupiedProfessionIds.Contains(profession.VanillaId)))
            {
                message=$"Profession integer ID {profession.VanillaId} for '{profession.FullId}' collides with another profession.";
                return GeneticsSkillRegistrationOutcome.ProfessionIdCollision;
            }
        }
        plan=candidate;
        message=$"Genetics skill preflight passed for '{candidate.SkillId}'.";
        return GeneticsSkillRegistrationOutcome.Registered;
    }
}

/// <summary>
/// 职业整数 ID 契约：稳定字符串的确定性哈希异或
/// （与 SpaceCore 1.28.4 的 GetDeterministicHashCode 及职业 GetVanillaId 一致），
/// 用于稳定映射与运行时复核。
/// </summary>
internal static class GeneticsProfessionIdContract
{
    /// <summary>计算跨进程稳定的 32 位字符串哈希（与 SpaceCore 1.28.4 使用的算法一致）。</summary>
    internal static int DeterministicHashCode(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        unchecked
        {
            int first=352654597;
            int second=first;
            for(int index=0;index<value.Length;index+=2)
            {
                first=((first<<5)+first)^value[index];
                if(index==value.Length-1)break;
                second=((second<<5)+second)^value[index+1];
            }
            return first+second*1566083941;
        }
    }

    /// <summary>由技能完整 ID 与职业完整 ID 派生 SpaceCore 存档使用的整数职业 ID。</summary>
    internal static int ProfessionVanillaId(string skillId,string professionId)=>
        DeterministicHashCode(skillId)^DeterministicHashCode(professionId);
}

/// <summary>已接入的遗传学职业效果纯计算；唯一已有安全入口为育种家降低传统育苗费用。</summary>
internal static class GeneticsProfessionEffects
{
    /// <summary>
    /// 计算育苗单价：仅当已激活育种家时应用传统育种成本倍率；结果取整并向零成本侧有界，
    /// 不修改配置原值、不产生负数或提高基础价格。配置无效时安全回退基础价格。
    /// </summary>
    internal static int ResolveNurseryFeePerItem(int baseFee,GeneticsProfessionEffectConfig? effects,bool hasBreeder)
    {
        if(baseFee<=0)return Math.Max(0,baseFee);
        if(!hasBreeder||effects==null||!effects.Valid())return baseFee;
        double multiplier=effects.TraditionalBreedingCostMultiplier;
        if(multiplier>=1.0)return baseFee;
        int discounted=(int)Math.Round(baseFee*(decimal)multiplier,MidpointRounding.AwayFromZero);
        return Math.Clamp(discounted,0,baseFee);
    }

    /// <summary>
    /// 计算选育专家激活时的实验批次最大值：仅按配置加成百分比向上限内扩展并向下取整，
    /// 不修改基础配置、不超过 Host 允许的最大尝试数（默认 100）；配置无效或职业未激活时回退基础值。
    /// </summary>
    internal static int ResolveBatchCapacity(int baseMaximum,GeneticsProfessionEffectConfig? effects,
        bool hasSelectionExpert,int hostMaximum=100)
    {
        int safeBase=Math.Clamp(baseMaximum,1,Math.Max(1,hostMaximum));
        if(!hasSelectionExpert||effects==null||!effects.Valid())return safeBase;
        int bonus=effects.SelectionBatchCapacityBonusPercent;
        if(bonus<=0)return safeBase;
        long expanded=(long)safeBase*(100L+bonus)/100L;
        return (int)Math.Clamp(expanded,safeBase,hostMaximum);
    }

    /// <summary>
    /// 计算研究员激活时的科研经验加成：基础值乘 (100+百分比)/100 后向下取整，单次结算只取整一次；
    /// 不作用于实践经验。配置无效或职业未激活时返回基础值。
    /// </summary>
    internal static int ResolveResearchExperience(int baseExperience,GeneticsProfessionEffectConfig? effects,
        bool hasResearcher)
    {
        int safeBase=Math.Max(0,baseExperience);
        if(!hasResearcher||effects==null||!effects.Valid())return safeBase;
        int bonus=effects.ResearcherResearchExperienceBonusPercent;
        if(bonus<=0)return safeBase;
        long adjusted=(long)safeBase*(100L+bonus)/100L;
        return (int)Math.Clamp(adjusted,0,10_000_000);
    }
}

/// <summary>技能图标切片布局：112×16 原图含技能与六职业 16×16 图块，技能页图标按 10×10 最近邻采样。</summary>
internal static class GeneticsSkillSpriteLayout
{
    internal const int TileSize=16;
    internal const int SheetWidth=112;
    internal const int SheetHeight=16;
    internal const int PageIconSize=10;
    private static readonly string[] TileKeys=
    {
        "skill","breeder","researcher","selection_expert","propagation_expert","gene_engineer","geneticist"
    };

    /// <summary>获取精灵键对应的 16×16 图块索引；未知键返回 false。</summary>
    internal static bool TryGetTileIndex(string? spriteKey,out int index)
    {
        index=Array.IndexOf(TileKeys,spriteKey??string.Empty);
        return index>=0;
    }

    /// <summary>获取精灵键对应的原图源矩形；未知键返回 false。</summary>
    internal static bool TryGetTileRect(string? spriteKey,out int x,out int y,out int width,out int height)
    {
        x=y=width=height=0;
        if(!TryGetTileIndex(spriteKey,out int index))return false;
        x=index*TileSize;
        y=0;
        width=TileSize;
        height=TileSize;
        return x+width<=SheetWidth&&y+height<=SheetHeight;
    }

    /// <summary>
    /// 将 10×10 技能页图标目标像素映射到 16×16 源图块（最近邻采样，保持透明边缘与像素轮廓）。
    /// </summary>
    internal static void MapPageIconPixel(int destinationX,int destinationY,out int sourceX,out int sourceY)
    {
        if(destinationX<0||destinationX>=PageIconSize)
            throw new ArgumentOutOfRangeException(nameof(destinationX));
        if(destinationY<0||destinationY>=PageIconSize)
            throw new ArgumentOutOfRangeException(nameof(destinationY));
        sourceX=Math.Clamp(((destinationX*2+1)*TileSize)/(PageIconSize*2),0,TileSize-1);
        sourceY=Math.Clamp(((destinationY*2+1)*TileSize)/(PageIconSize*2),0,TileSize-1);
    }
}
