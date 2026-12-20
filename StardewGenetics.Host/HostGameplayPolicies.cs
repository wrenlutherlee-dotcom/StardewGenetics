using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Host;

/// <summary>宿主权威玩法的日期与环境快照；由 Main 线程读取，不接受调用方请求声明。</summary>
internal sealed record HostGameplayPolicyEnvironment(long GameDay,int TimeOfDay,string? Season=null);

/// <summary>Host 通用玩法策略注册与计算错误代码（稳定、可本地化映射）。</summary>
internal static class HostGameplayPolicyErrors
{
    internal const string InvalidContext="host.gameplay_policy.invalid_context";
    internal const string BaseConflict="host.gameplay_policy.base_conflict";
    internal const string BaseMissing="host.gameplay_policy.base_missing";
    internal const string PolicyInvalid="host.gameplay_policy.policy_invalid";
    internal const string TooManyPolicies="host.gameplay_policy.too_many_policies";
    internal const string Overflow="host.gameplay_policy.overflow";
    internal const string RemainderCapacity="host.gameplay_policy.remainder_capacity";
    internal const string Corrupt="host.gameplay_policy.corrupt";
    internal const string Capacity="host.gameplay_policy.capacity";
    internal const string FeeMismatch="host.gameplay_policy.fee_mismatch";
    internal const string UnlockInvalid="host.gameplay_policy.unlock_invalid";
}

/// <summary>B6.2 工程解锁规则已冻结注册记录；求值仅返回是否允许，不接触实体或存档</summary>
internal sealed record HostGameplayPolicyUnlockRegistration(
    string Id,
    string OwnerId,
    HostGameplayPolicyScope Scope,
    string Name,
    string? Description,
    int Version,
    Func<HostEngineeringUnlockContext,bool> Evaluate);

/// <summary>Alpha.2 通用玩法解锁规则已冻结注册记录；使用通用玩法上下文，不接触实体或存档</summary>
internal sealed record HostGameplayPolicyGameplayUnlockRegistration(
    string Id,
    string OwnerId,
    HostGameplayPolicyScope Scope,
    string Name,
    string? Description,
    int Version,
    Func<HostGameplayPolicyContext,bool> Evaluate);

/// <summary>已冻结的玩法策略注册记录；基础规则与调整策略共用注册规范。</summary>
internal sealed record HostGameplayPolicyRegistration(
    bool IsBaseRule,
    HostGameplayPolicyKind Kind,
    HostGameplayPolicyScope Scope,
    string Id,
    string OwnerId,
    string Name,
    string? Description,
    int Version,
    int BaseValue,
    Func<HostGameplayPolicyContext,HostGameplayPolicyAdjustment>? Evaluate);

/// <summary>
/// 初始化窗口内的玩法策略注册表：按所有者命名空间隔离、重复 ID 拒绝、容量有界、冻结后只读。
/// 注册项只能是受约束的只读上下文到倍率的纯计算委托，不提供任意事务修改入口。
/// </summary>
internal sealed class HostGameplayPolicyRegistry
{
    internal const int MaximumRegistrations=128;
    internal const int MaximumIdentifierLength=200;
    internal const int MaximumNameLength=200;
    internal const int MaximumDescriptionLength=1000;
    internal const int MaximumConditionLength=256;
    internal const int MaximumBaseGoldValue=1_000_000;
    internal const int MaximumBaseUnits=1000;

    private readonly object sync=new();
    private readonly List<HostGameplayPolicyRegistration> entries=new();
    private readonly List<HostGameplayPolicyUnlockRegistration> unlocks=new();
    private readonly List<HostGameplayPolicyGameplayUnlockRegistration> gameplayUnlocks=new();
    private readonly HashSet<string> ids=new(StringComparer.Ordinal);
    private HostGameplayPolicyEngine? engine;
    private bool frozen;

    internal bool IsOpen{get{lock(sync)return !frozen;}}
    internal int Count{get{lock(sync)return entries.Count;}}

    /// <summary>创建绑定到指定所有者的注册视图；调用者仍须先通过 Host 已安装/初始化窗口校验。</summary>
    internal IGeneticsHostPolicyRegistry ForOwner(string ownerId)=>new ScopedRegistry(this,ownerId);

    internal HostGameplayPolicyRegistrationStatus Register(string ownerId,HostGameplayPolicyRegistration candidate)
    {
        lock(sync)
        {
            if(frozen)return HostGameplayPolicyRegistrationStatus.Closed;
            if(candidate==null||!ValidOwnerId(ownerId))return HostGameplayPolicyRegistrationStatus.Unauthorized;
            if(!ValidScopedId(ownerId,candidate.Id))return HostGameplayPolicyRegistrationStatus.ForeignNamespace;
            if(!ValidateRegistration(ownerId,candidate))return HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate;
            if(entries.Count+unlocks.Count+gameplayUnlocks.Count>=MaximumRegistrations)
                return HostGameplayPolicyRegistrationStatus.LimitReached;
            if(!ids.Add(candidate.Id))return HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate;
            entries.Add(candidate);
            return HostGameplayPolicyRegistrationStatus.Registered;
        }
    }

    internal HostGameplayPolicyRegistrationStatus RegisterUnlock(string ownerId,
        HostGameplayPolicyUnlockRegistration? candidate)
    {
        lock(sync)
        {
            if(frozen)return HostGameplayPolicyRegistrationStatus.Closed;
            if(candidate==null||!ValidOwnerId(ownerId))return HostGameplayPolicyRegistrationStatus.Unauthorized;
            if(!ValidScopedId(ownerId,candidate.Id))return HostGameplayPolicyRegistrationStatus.ForeignNamespace;
            if(!string.Equals(candidate.OwnerId,ownerId,StringComparison.Ordinal)||
                candidate.Scope==null||candidate.Scope.Operation is not (HostGameplayOperationKind.Extraction or
                    HostGameplayOperationKind.GeneEditing)||
                candidate.Scope.Variant!=null||candidate.Evaluate==null||
                string.IsNullOrWhiteSpace(candidate.Name)||candidate.Name.Length>MaximumNameLength||
                candidate.Name.Trim()!=candidate.Name||
                (candidate.Description!=null&&candidate.Description.Length>MaximumDescriptionLength)||
                !ValidCondition(candidate.Scope.SpeciesId)||
                !ValidCondition(candidate.Scope.ItemId)||candidate.Version<1)
                return HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate;
            if(entries.Count+unlocks.Count+gameplayUnlocks.Count>=MaximumRegistrations)
                return HostGameplayPolicyRegistrationStatus.LimitReached;
            if(!ids.Add(candidate.Id))return HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate;
            unlocks.Add(candidate);
            return HostGameplayPolicyRegistrationStatus.Registered;
        }
    }

    internal HostGameplayPolicyRegistrationStatus RegisterGameplayUnlock(string ownerId,
        HostGameplayPolicyGameplayUnlockRegistration? candidate)
    {
        lock(sync)
        {
            if(frozen)return HostGameplayPolicyRegistrationStatus.Closed;
            if(candidate==null||!ValidOwnerId(ownerId))return HostGameplayPolicyRegistrationStatus.Unauthorized;
            if(!ValidScopedId(ownerId,candidate.Id))return HostGameplayPolicyRegistrationStatus.ForeignNamespace;
            if(!string.Equals(candidate.OwnerId,ownerId,StringComparison.Ordinal)||
                candidate.Scope==null||!SupportsGameplayUnlock(candidate.Scope.Operation)||
                candidate.Evaluate==null||string.IsNullOrWhiteSpace(candidate.Name)||
                candidate.Name.Length>MaximumNameLength||candidate.Name.Trim()!=candidate.Name||
                (candidate.Description!=null&&candidate.Description.Length>MaximumDescriptionLength)||
                !ValidCondition(candidate.Scope.SpeciesId)||!ValidCondition(candidate.Scope.ItemId)||
                !ValidCondition(candidate.Scope.Variant)||candidate.Version<1)
                return HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate;
            if(entries.Count+unlocks.Count+gameplayUnlocks.Count>=MaximumRegistrations)
                return HostGameplayPolicyRegistrationStatus.LimitReached;
            if(!ids.Add(candidate.Id))return HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate;
            gameplayUnlocks.Add(candidate);
            return HostGameplayPolicyRegistrationStatus.Registered;
        }
    }

    internal static bool SupportsGameplayUnlock(HostGameplayOperationKind operation)=>
        Enum.IsDefined(typeof(HostGameplayOperationKind),operation)&&
        operation is HostGameplayOperationKind.Nursery or HostGameplayOperationKind.ArtificialHybridization or
            HostGameplayOperationKind.Extraction or HostGameplayOperationKind.GeneEditing or
            HostGameplayOperationKind.BatchClaim or HostGameplayOperationKind.UprootPlant or
            HostGameplayOperationKind.ExperimentalPlanting;

    /// <summary>冻结注册并构建不可变计算引擎；重复调用返回同一引擎，冻结后所有注册关闭。</summary>
    internal HostGameplayPolicyEngine? TryFreeze(Action<string>? log=null)
    {
        lock(sync)
        {
            frozen=true;
            if(engine==null)
            {
                var sorted=entries.OrderBy(item=>item.Id,StringComparer.Ordinal).ToArray();
                var unlockSorted=unlocks.OrderBy(item=>item.Id,StringComparer.Ordinal).ToArray();
                var gameplayUnlockSorted=gameplayUnlocks.OrderBy(item=>item.Id,StringComparer.Ordinal).ToArray();
                engine=new HostGameplayPolicyEngine(sorted,log,unlockSorted,gameplayUnlockSorted);
            }
            return engine;
        }
    }

    internal void Close()
    {
        lock(sync)frozen=true;
    }

    internal HostGameplayPolicySnapshot Snapshot()
    {
        lock(sync)
        {
            var rules=entries.Where(item=>item.IsBaseRule).OrderBy(item=>item.Id,StringComparer.Ordinal)
                .Select(item=>new HostGameplayBaseRuleDefinition(item.Id,item.Kind,item.Scope,item.BaseValue,
                    item.Name,item.Version,item.Description)).ToArray();
            var policies=entries.Where(item=>!item.IsBaseRule).OrderBy(item=>item.Id,StringComparer.Ordinal)
                .Select(item=>new HostGameplayPolicyDefinition(item.Id,item.Kind,item.Scope,item.Name,
                    item.Version,item.Description)).ToArray();
            var unlockSnapshot=unlocks.OrderBy(item=>item.Id,StringComparer.Ordinal)
                .Select(item=>new HostEngineeringUnlockDefinition(item.Id,item.Scope,item.Name,
                    item.Version,item.Description)).ToArray();
            var gameplayUnlockSnapshot=gameplayUnlocks.OrderBy(item=>item.Id,StringComparer.Ordinal)
                .Select(item=>new HostGameplayUnlockDefinition(item.Id,item.Scope,item.Name,
                    item.Version,item.Description)).ToArray();
            return new HostGameplayPolicySnapshot(frozen,rules,policies)
            {
                EngineeringUnlocks=unlockSnapshot,
                GameplayUnlocks=gameplayUnlockSnapshot
            };
        }
    }

    internal static bool ValidOwnerId(string? ownerId)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||ownerId.Length>MaximumIdentifierLength)return false;
        if(ownerId.Equals("core",StringComparison.OrdinalIgnoreCase)||
            ownerId.StartsWith("core.",StringComparison.OrdinalIgnoreCase))return false;
        foreach(string segment in ownerId.Split('.'))
        {
            if(segment.Length==0)return false;
            foreach(char c in segment)
                if(!((c>='a'&&c<='z')||(c>='A'&&c<='Z')||(c>='0'&&c<='9')||c=='_'||c=='-'))return false;
        }
        return true;
    }

    internal static bool ValidScopedId(string ownerId,string? id)
    {
        if(string.IsNullOrWhiteSpace(id)||id.Length>MaximumIdentifierLength)return false;
        string prefix=ownerId+".";
        if(!id.StartsWith(prefix,StringComparison.Ordinal)||id.Length<=prefix.Length)return false;
        foreach(char c in id)
            if(!((c>='a'&&c<='z')||(c>='A'&&c<='Z')||(c>='0'&&c<='9')||c=='.'||c=='_'||c=='-'))return false;
        return true;
    }

    internal static bool Supports(HostGameplayOperationKind operation,HostGameplayPolicyKind kind)=>operation switch
    {
        HostGameplayOperationKind.Nursery=>kind is HostGameplayPolicyKind.GoldFee or
            HostGameplayPolicyKind.MaterialConsumption or HostGameplayPolicyKind.OutputQuantity,
        HostGameplayOperationKind.ArtificialHybridization=>kind==HostGameplayPolicyKind.GoldFee,
        HostGameplayOperationKind.ClonalProduction=>kind==HostGameplayPolicyKind.OutputQuantity,
        HostGameplayOperationKind.Extraction=>kind==HostGameplayPolicyKind.GoldFee,
        HostGameplayOperationKind.GeneEditing=>kind is HostGameplayPolicyKind.GoldFee or
            HostGameplayPolicyKind.ModificationSurcharge,
        _=>false
    };

    internal static bool SupportsBaseRule(HostGameplayOperationKind operation,HostGameplayPolicyKind kind)=>
        operation switch
        {
            HostGameplayOperationKind.Nursery=>Supports(operation,kind),
            HostGameplayOperationKind.ArtificialHybridization=>kind==HostGameplayPolicyKind.GoldFee,
            HostGameplayOperationKind.Extraction=>kind==HostGameplayPolicyKind.GoldFee,
            HostGameplayOperationKind.GeneEditing=>kind is HostGameplayPolicyKind.GoldFee or
                HostGameplayPolicyKind.ModificationSurcharge,
            _=>false
        };

    internal static bool SupportsPolicy(HostGameplayOperationKind operation,HostGameplayPolicyKind kind)=>
        operation switch
        {
            HostGameplayOperationKind.Extraction=>kind==HostGameplayPolicyKind.GoldFee,
            HostGameplayOperationKind.GeneEditing=>kind==HostGameplayPolicyKind.GoldFee,
            _=>Supports(operation,kind)
        };

    private static bool ValidateRegistration(string ownerId,HostGameplayPolicyRegistration item)
    {
        if(!Enum.IsDefined(typeof(HostGameplayPolicyKind),item.Kind)||
            item.Scope==null||!Enum.IsDefined(typeof(HostGameplayOperationKind),item.Scope.Operation)||
            !string.Equals(item.OwnerId,ownerId,StringComparison.Ordinal)||
            string.IsNullOrWhiteSpace(item.Name)||item.Name.Length>MaximumNameLength||
            item.Name.Trim()!=item.Name||
            (item.Description!=null&&item.Description.Length>MaximumDescriptionLength)||
            item.Version<1)
            return false;
        if(item.IsBaseRule)
        {
            if(!SupportsBaseRule(item.Scope.Operation,item.Kind))return false;
            int maximum=item.Kind==HostGameplayPolicyKind.GoldFee?MaximumBaseGoldValue:MaximumBaseUnits;
            int minimum=item.Kind==HostGameplayPolicyKind.GoldFee?0:1;
            if(item.BaseValue<minimum||item.BaseValue>maximum)return false;
            if(item.Evaluate!=null)return false;
        }
        else
        {
            if(!SupportsPolicy(item.Scope.Operation,item.Kind)||item.Evaluate==null||item.BaseValue!=0)return false;
        }
        if(!ValidCondition(item.Scope.SpeciesId)||!ValidCondition(item.Scope.ItemId)||!ValidCondition(item.Scope.Variant))
            return false;
        if(item.Scope.Variant!=null&&item.Kind!=HostGameplayPolicyKind.GoldFee&&
            item.Scope.Operation!=HostGameplayOperationKind.ArtificialHybridization)return false;
        return true;
    }

    private static bool ValidCondition(string? value)
    {
        if(value==null)return true;
        if(string.IsNullOrWhiteSpace(value)||value.Length>MaximumConditionLength||value.Trim()!=value)
            return false;
        return value.All(c=>!char.IsControl(c));
    }

    private sealed class ScopedRegistry : IGeneticsHostPolicyRegistry
    {
        private readonly HostGameplayPolicyRegistry owner;
        private readonly string ownerId;
        internal ScopedRegistry(HostGameplayPolicyRegistry owner,string ownerId)
        {this.owner=owner;this.ownerId=ownerId;}

        public HostGameplayPolicyRegistrationStatus RegisterBaseRule(HostGameplayBaseRuleDefinition? rule)
        {
            if(rule==null||string.IsNullOrWhiteSpace(rule.Id))return HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate;
            return owner.Register(ownerId,new HostGameplayPolicyRegistration(true,rule.Kind,rule.Scope,
                rule.Id,ownerId,rule.Name??string.Empty,rule.Description,rule.Version,rule.BaseValue,null));
        }

        public HostGameplayPolicyRegistrationStatus RegisterGoldFeePolicy(HostGameplayPolicyDefinition? policy,
            Func<HostGameplayPolicyContext,HostGameplayPolicyAdjustment>? evaluate)=>
            RegisterPolicy(policy,HostGameplayPolicyKind.GoldFee,evaluate);

        public HostGameplayPolicyRegistrationStatus RegisterMaterialConsumptionPolicy(
            HostGameplayPolicyDefinition? policy,
            Func<HostGameplayPolicyContext,HostGameplayPolicyAdjustment>? evaluate)=>
            RegisterPolicy(policy,HostGameplayPolicyKind.MaterialConsumption,evaluate);

        public HostGameplayPolicyRegistrationStatus RegisterOutputQuantityPolicy(
            HostGameplayPolicyDefinition? policy,
            Func<HostGameplayPolicyContext,HostGameplayPolicyAdjustment>? evaluate)=>
            RegisterPolicy(policy,HostGameplayPolicyKind.OutputQuantity,evaluate);

        public HostGameplayPolicyRegistrationStatus RegisterEngineeringUnlock(
            HostEngineeringUnlockDefinition? definition,
            Func<HostEngineeringUnlockContext,bool>? evaluate)
        {
            if(definition==null||string.IsNullOrWhiteSpace(definition.Id))
                return HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate;
            return owner.RegisterUnlock(ownerId,new HostGameplayPolicyUnlockRegistration(
                definition.Id,ownerId,definition.Scope,definition.Name??string.Empty,
                definition.Description,definition.Version,evaluate!));
        }

        public HostGameplayPolicyRegistrationStatus RegisterGameplayUnlock(
            HostGameplayUnlockDefinition? definition,
            Func<HostGameplayPolicyContext,bool>? evaluate)
        {
            if(definition==null||string.IsNullOrWhiteSpace(definition.Id))
                return HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate;
            return owner.RegisterGameplayUnlock(ownerId,new HostGameplayPolicyGameplayUnlockRegistration(
                definition.Id,ownerId,definition.Scope,definition.Name??string.Empty,
                definition.Description,definition.Version,evaluate!));
        }

        private HostGameplayPolicyRegistrationStatus RegisterPolicy(HostGameplayPolicyDefinition? policy,
            HostGameplayPolicyKind expectedKind,
            Func<HostGameplayPolicyContext,HostGameplayPolicyAdjustment>? evaluate)
        {
            if(policy==null||string.IsNullOrWhiteSpace(policy.Id)||evaluate==null||policy.Kind!=expectedKind)
                return HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate;
            return owner.Register(ownerId,new HostGameplayPolicyRegistration(false,policy.Kind,policy.Scope,
                policy.Id,ownerId,policy.Name??string.Empty,policy.Description,policy.Version,0,evaluate));
        }
    }
}

/// <summary>
/// Host 管理的余数记录：按玩家、操作、资源/产物类型、有效策略组合与版本隔离。
/// 当前组合键匹配时为活跃；当前未匹配、职业暂失、模组暂卸载、配置改变或版本升级仅视为可恢复冻结，
/// 现有契约无法从当前注册表证明永久失效，因此不存在自动废弃路径。
/// </summary>
internal sealed record HostGameplayRemainderEntry(
    long PlayerId,
    HostGameplayOperationKind Operation,
    HostGameplayPolicyKind Kind,
    string ResourceKey,
    string CombinationKey,
    long Units);

/// <summary>不可变、规范排序的有界余数状态；零余数仅在匹配评估中删除，非零余数不会被自动逐出，容量满时拒绝新状态。</summary>
internal sealed class HostGameplayRemainderState
{
    internal static readonly HostGameplayRemainderState Empty=new(Array.Empty<HostGameplayRemainderEntry>());
    private readonly HostGameplayRemainderEntry[] entries;

    internal HostGameplayRemainderState(IEnumerable<HostGameplayRemainderEntry>? source)
    {
        entries=(source??Array.Empty<HostGameplayRemainderEntry>()).Where(item=>item!=null)
            .OrderBy(item=>item.Operation).ThenBy(item=>item.Kind).ThenBy(item=>item.PlayerId)
            .ThenBy(item=>item.ResourceKey,StringComparer.Ordinal)
            .ThenBy(item=>item.CombinationKey,StringComparer.Ordinal).ToArray();
    }

    internal IReadOnlyList<HostGameplayRemainderEntry> Entries=>entries;
    internal int Count=>entries.Length;

    internal HostGameplayRemainderEntry? Find(long playerId,HostGameplayOperationKind operation,
        HostGameplayPolicyKind kind,string resourceKey,string combinationKey)=>
        entries.FirstOrDefault(item=>item.PlayerId==playerId&&item.Operation==operation&&item.Kind==kind&&
            string.Equals(item.ResourceKey,resourceKey,StringComparison.Ordinal)&&
            string.Equals(item.CombinationKey,combinationKey,StringComparison.Ordinal));

    internal HostGameplayRemainderState Set(HostGameplayRemainderEntry entry)
    {
        var list=entries.Where(item=>!(item.PlayerId==entry.PlayerId&&item.Operation==entry.Operation&&
            item.Kind==entry.Kind&&string.Equals(item.ResourceKey,entry.ResourceKey,StringComparison.Ordinal)&&
            string.Equals(item.CombinationKey,entry.CombinationKey,StringComparison.Ordinal))).ToList();
        list.Add(entry);
        return new HostGameplayRemainderState(list);
    }

    internal HostGameplayRemainderState Remove(long playerId,HostGameplayOperationKind operation,
        HostGameplayPolicyKind kind,string resourceKey,string combinationKey)
    {
        var list=entries.Where(item=>!(item.PlayerId==playerId&&item.Operation==operation&&item.Kind==kind&&
            string.Equals(item.ResourceKey,resourceKey,StringComparison.Ordinal)&&
            string.Equals(item.CombinationKey,combinationKey,StringComparison.Ordinal))).ToArray();
        return list.Length==entries.Length?this:new HostGameplayRemainderState(list);
    }

    internal bool SameAs(HostGameplayRemainderState? other)
    {
        if(other==null||other.entries.Length!=entries.Length)return false;
        for(int i=0;i<entries.Length;i++)
            if(!entries[i].Equals(other.entries[i]))return false;
        return true;
    }
}

/// <summary>余数状态在 Core 检查点扩展数据中的编解码与严格校验（无独立持久化/事务引擎）。</summary>
internal static class HostGameplayRemainderCodec
{
    internal const string OwnerId="StardewGenetics.Host";
    internal const string ExtensionKey="gameplay-policy-remainders-v1";
    internal const int ExtensionVersion=1;
    internal const int MaximumEntries=256;
    internal const int MaximumPayloadLength=262_144;
    internal const long Scale=1_000_000_000_000L;
    private const int MaximumResourceKeyLength=512;

    private static readonly JsonSerializerOptions Options=new()
    {
        WriteIndented=false,
        PropertyNameCaseInsensitive=false,
        Converters={new JsonStringEnumConverter()}
    };

    private sealed class EntryDto
    {
        public long PlayerId {get;set;}
        public HostGameplayOperationKind Operation {get;set;}
        public HostGameplayPolicyKind Kind {get;set;}
        public string ResourceKey {get;set;}="";
        public string CombinationKey {get;set;}="";
        public long Units {get;set;}
    }

    private sealed class PayloadDto
    {
        public int Version {get;set;}
        public List<EntryDto>? Entries {get;set;}
    }

    internal static string Encode(HostGameplayRemainderState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if(!TryValidate(state,out var error))throw new InvalidOperationException(error);
        var payload=new PayloadDto
        {
            Version=ExtensionVersion,
            Entries=state.Entries.Select(item=>new EntryDto
            {
                PlayerId=item.PlayerId,
                Operation=item.Operation,
                Kind=item.Kind,
                ResourceKey=item.ResourceKey,
                CombinationKey=item.CombinationKey,
                Units=item.Units
            }).ToList()
        };
        return JsonSerializer.Serialize(payload,Options);
    }

    internal static bool TryDecode(string? payload,out HostGameplayRemainderState? state,out string? error)
    {
        state=null;
        error=null;
        if(string.IsNullOrWhiteSpace(payload)||payload.Length>MaximumPayloadLength)
        {
            error=HostGameplayPolicyErrors.Corrupt;
            return false;
        }
        PayloadDto? dto;
        try{dto=JsonSerializer.Deserialize<PayloadDto>(payload,Options);}
        catch(JsonException){error=HostGameplayPolicyErrors.Corrupt;return false;}
        catch(NotSupportedException){error=HostGameplayPolicyErrors.Corrupt;return false;}
        catch(ArgumentException){error=HostGameplayPolicyErrors.Corrupt;return false;}
        if(dto==null||dto.Version!=ExtensionVersion||dto.Entries==null)
        {
            error=HostGameplayPolicyErrors.Corrupt;
            return false;
        }
        if(dto.Entries.Count>MaximumEntries)
        {
            error=HostGameplayPolicyErrors.Corrupt;
            return false;
        }
        var entries=new List<HostGameplayRemainderEntry>(dto.Entries.Count);
        foreach(var item in dto.Entries)
        {
            if(item==null)
            {
                error=HostGameplayPolicyErrors.Corrupt;
                return false;
            }
            entries.Add(new HostGameplayRemainderEntry(item.PlayerId,item.Operation,item.Kind,
                item.ResourceKey??string.Empty,item.CombinationKey??string.Empty,item.Units));
        }
        var candidate=new HostGameplayRemainderState(entries);
        if(!TryValidate(candidate,out error))return false;
        state=candidate;
        return true;
    }

    internal static bool TryValidate(HostGameplayRemainderState? state,out string? error)
    {
        error=null;
        if(state==null||state.Entries==null||state.Count>MaximumEntries)
        {
            error=HostGameplayPolicyErrors.Corrupt;
            return false;
        }
        var keys=new HashSet<(long,HostGameplayOperationKind,HostGameplayPolicyKind,string,string)>();
        foreach(var entry in state.Entries)
        {
            if(entry==null||
                !Enum.IsDefined(typeof(HostGameplayOperationKind),entry.Operation)||
                !Enum.IsDefined(typeof(HostGameplayPolicyKind),entry.Kind)||
                !HostGameplayPolicyRegistry.Supports(entry.Operation,entry.Kind)||
                !ValidResourceKey(entry.ResourceKey)||!ValidCombinationKey(entry.CombinationKey)||
                entry.Units<=0||entry.Units>=Scale)
            {
                error=HostGameplayPolicyErrors.Corrupt;
                return false;
            }
            if(!keys.Add((entry.PlayerId,entry.Operation,entry.Kind,entry.ResourceKey,entry.CombinationKey)))
            {
                error=HostGameplayPolicyErrors.Corrupt;
                return false;
            }
        }
        return true;
    }

    internal static bool TryReadExtension(CoreSaveState? core,out HostGameplayRemainderState state,out int revision,
        out string? error)
    {
        state=HostGameplayRemainderState.Empty;
        revision=0;
        error=null;
        if(core==null){error=HostGameplayPolicyErrors.Corrupt;return false;}
        var entry=core.Extensions.Read(OwnerId,ExtensionKey);
        if(entry==null)return true;
        if(entry.Version!=ExtensionVersion||entry.Revision<=0)
        {
            error=HostGameplayPolicyErrors.Corrupt;
            return false;
        }
        if(!TryDecode(entry.Payload,out var decoded,out error)||decoded==null)return false;
        state=decoded;
        revision=(int)Math.Min(entry.Revision,int.MaxValue);
        return true;
    }

    internal static bool TryWriteExtension(CoreSaveState? candidate,HostGameplayRemainderState state,
        int expectedRevision)
    {
        if(candidate==null||!TryValidate(state,out _)||expectedRevision<0)return false;
        try
        {
            return candidate.Extensions.TryWrite(OwnerId,ExtensionKey,ExtensionVersion,Encode(state),
                expectedRevision);
        }
        catch(InvalidOperationException)
        {
            return false;
        }
    }

    private static bool ValidResourceKey(string? value)=>
        !string.IsNullOrWhiteSpace(value)&&value.Length<=MaximumResourceKeyLength&&
        value.All(c=>!char.IsControl(c));

    internal static bool ValidCombinationKey(string? value)=>
        !string.IsNullOrWhiteSpace(value)&&value.Length==64&&
        value.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F');
}

/// <summary>一次引擎计算的内部结果：失败时仅错误代码；成功时携带完整报价与候选余数状态。</summary>
internal sealed record HostGameplayEvaluation(
    bool Success,
    string? ErrorCode,
    HostGameplayQuote? Quote,
    HostGameplayRemainderState? NextRemainders,
    bool RemainderChanged,
    int GoldCost,
    int? MaterialConsumption,
    int? OutputQuantity,
    bool HasGoldBaseRule,
    int GoldBaseRuleValue)
{
    internal static HostGameplayEvaluation Fail(string code)=>
        new(false,code,null,null,false,0,null,null,false,0);
}

/// <summary>B6.2 工程费用权威报价：基础费用 + 有效改造附加费用之和后乘 GoldFee 综合倍率并向上取整</summary>
internal sealed record HostEngineeringFeeQuote(
    int BaseCost,
    int ModificationCount,
    int ModificationSurchargeTotal,
    int Subtotal,
    int FinalCost,
    decimal Multiplier,
    IReadOnlyList<HostGameplayPolicyLine> Policies);

internal sealed record HostEngineeringFeeEvaluation(
    bool Success,string? ErrorCode,HostEngineeringFeeQuote? Quote)
{
    internal static HostEngineeringFeeEvaluation Fail(string code)=>new(false,code,null);
}

/// <summary>
/// 冻结后的纯玩法策略计算器：稳定排序、固定精度乘法组合、统一取整、溢出与非法值拒绝、
/// 确定性余数累计；预览与执行共用同一 Evaluate 路径且不直接修改任何实体。
/// </summary>
internal sealed class HostGameplayPolicyEngine
{
    internal const int Scale=10_000;
    internal const long RemainderScale=HostGameplayRemainderCodec.Scale;
    internal const int MaximumPoliciesPerKind=32;
    internal const decimal GoldMinimum=0m;
    internal const decimal GoldMaximum=10m;
    internal const decimal MaterialMinimum=0.01m;
    internal const decimal MaterialMaximum=4m;
    internal const decimal OutputMinimum=1m;
    internal const decimal OutputMaximum=10m;
    internal const decimal CombinedMaximum=1_000_000m;

    private readonly HostGameplayPolicyRegistration[] entries;
    private readonly HostGameplayPolicyUnlockRegistration[] unlocks;
    private readonly HostGameplayPolicyGameplayUnlockRegistration[] gameplayUnlocks;
    private readonly Action<string>? log;
    private static readonly BigInteger FixedScale=new(RemainderScale);

    internal HostGameplayPolicyEngine(HostGameplayPolicyRegistration[]? entries,Action<string>? log=null,
        HostGameplayPolicyUnlockRegistration[]? unlocks=null,
        HostGameplayPolicyGameplayUnlockRegistration[]? gameplayUnlocks=null)
    {
        this.entries=(entries??Array.Empty<HostGameplayPolicyRegistration>())
            .Where(item=>item!=null).OrderBy(item=>item.Id,StringComparer.Ordinal).ToArray();
        this.unlocks=(unlocks??Array.Empty<HostGameplayPolicyUnlockRegistration>())
            .Where(item=>item!=null).OrderBy(item=>item.Id,StringComparer.Ordinal).ToArray();
        this.gameplayUnlocks=(gameplayUnlocks??Array.Empty<HostGameplayPolicyGameplayUnlockRegistration>())
            .Where(item=>item!=null).OrderBy(item=>item.Id,StringComparer.Ordinal).ToArray();
        this.log=log;
    }

    internal HostGameplayPolicySnapshot Snapshot(bool frozen=true)=>new(frozen,
        entries.Where(item=>item.IsBaseRule).Select(item=>new HostGameplayBaseRuleDefinition(item.Id,item.Kind,
            item.Scope,item.BaseValue,item.Name,item.Version,item.Description)).ToArray(),
        entries.Where(item=>!item.IsBaseRule).Select(item=>new HostGameplayPolicyDefinition(item.Id,item.Kind,
            item.Scope,item.Name,item.Version,item.Description)).ToArray())
    {
        EngineeringUnlocks=unlocks.Select(item=>new HostEngineeringUnlockDefinition(item.Id,item.Scope,
            item.Name,item.Version,item.Description)).ToArray(),
        GameplayUnlocks=gameplayUnlocks.Select(item=>new HostGameplayUnlockDefinition(item.Id,item.Scope,
            item.Name,item.Version,item.Description)).ToArray()
    };

    /// <summary>按当前权威只读上下文评估全部匹配工程解锁规则；任一项拒绝/异常即锁定，未注册规则默认开放</summary>
    internal bool EvaluateEngineeringUnlocks(HostEngineeringUnlockContext? context,
        out IReadOnlyList<string> failed,out string? error)
    {
        var list=new List<string>();
        failed=list;
        error=null;
        if(context==null||!Enum.IsDefined(typeof(HostEngineeringOperation),context.Operation)||
            string.IsNullOrWhiteSpace(context.SaveId))
        {
            error=HostGameplayPolicyErrors.InvalidContext;
            return false;
        }
        HostGameplayOperationKind operation=context.Operation==HostEngineeringOperation.Extraction
            ?HostGameplayOperationKind.Extraction:HostGameplayOperationKind.GeneEditing;
        foreach(var rule in unlocks)
        {
            if(rule.Scope==null||rule.Scope.Operation!=operation)continue;
            if(rule.Scope.SpeciesId!=null&&!string.Equals(rule.Scope.SpeciesId,context.SpeciesId,StringComparison.Ordinal))
                continue;
            if(rule.Scope.ItemId!=null&&!string.Equals(rule.Scope.ItemId,context.ItemId,StringComparison.Ordinal))
                continue;
            bool allowed;
            try{allowed=rule.Evaluate(context);}
            catch(Exception ex)
            {
                error=HostGameplayPolicyErrors.UnlockInvalid;
                Log($"{error}: unlock rule '{rule.Id}' threw {ex.GetType().Name}: {ex.Message}");
                return false;
            }
            if(!allowed)list.Add(rule.Id);
        }
        return list.Count==0;
    }

    /// <summary>
    /// Alpha.2 按当前权威只读上下文评估全部匹配通用玩法解锁规则；任一项拒绝/异常即锁定。
    /// 未注册任何匹配规则时返回 true（独立 Host/第三方通用遗传能力不被 Base 技术强制限制）。
    /// </summary>
    internal bool EvaluateGameplayUnlocks(HostGameplayPolicyContext? context,
        out IReadOnlyList<string> failed,out string? error)
    {
        var list=new List<string>();
        failed=list;
        error=null;
        if(context==null||!Enum.IsDefined(typeof(HostGameplayOperationKind),context.Operation)||
            string.IsNullOrWhiteSpace(context.SaveId))
        {
            error=HostGameplayPolicyErrors.InvalidContext;
            return false;
        }
        foreach(var rule in gameplayUnlocks)
        {
            if(rule.Scope==null||rule.Scope.Operation!=context.Operation)continue;
            if(rule.Scope.SpeciesId!=null&&!string.Equals(rule.Scope.SpeciesId,context.SpeciesId,StringComparison.Ordinal))
                continue;
            if(rule.Scope.ItemId!=null&&!string.Equals(rule.Scope.ItemId,context.ItemId,StringComparison.Ordinal))
                continue;
            if(rule.Scope.Variant!=null&&!string.Equals(rule.Scope.Variant,context.Variant,StringComparison.Ordinal))
                continue;
            bool allowed;
            try{allowed=rule.Evaluate(context);}
            catch(Exception ex)
            {
                error=HostGameplayPolicyErrors.UnlockInvalid;
                Log($"{error}: gameplay unlock rule '{rule.Id}' threw {ex.GetType().Name}: {ex.Message}");
                return false;
            }
            if(!allowed)list.Add(rule.Id);
        }
        return list.Count==0;
    }

    /// <summary>
    /// B6.2 工程权威费用计算：基础费用取匹配 GoldFee 基础规则；编辑附加费用取匹配
    /// ModificationSurcharge 基础规则 × Core 校验后的实际替换数；综合 GoldFee 策略倍率一次向上取整。
    /// 不写入余数或任何实体状态；非法策略/缺失基础/溢出拒绝。
    /// </summary>
    internal HostEngineeringFeeEvaluation EvaluateEngineeringFee(HostGameplayPolicyContext? context)
    {
        if(context==null||!Enum.IsDefined(typeof(HostGameplayOperationKind),context.Operation)||
            context.Operation is not (HostGameplayOperationKind.Extraction or HostGameplayOperationKind.GeneEditing)||
            string.IsNullOrWhiteSpace(context.SaveId)||context.Quantity<1)
            return HostEngineeringFeeEvaluation.Fail(HostGameplayPolicyErrors.InvalidContext);
        var lines=new List<HostGameplayPolicyLine>();
        var (rule,active)=ResolveBaseAndPolicies(context,HostGameplayPolicyKind.GoldFee,false,lines,
            out string? error,out _);
        if(error!=null)return HostEngineeringFeeEvaluation.Fail(error);
        if(rule==null)return HostEngineeringFeeEvaluation.Fail(HostGameplayPolicyErrors.BaseMissing);
        int baseCost=rule.BaseValue;
        if(baseCost<0)return HostEngineeringFeeEvaluation.Fail(HostGameplayPolicyErrors.PolicyInvalid);
        int modifications=0,surcharge=0;
        if(context.Operation==HostGameplayOperationKind.GeneEditing)
        {
            modifications=context.EffectiveModificationCount;
            if(modifications<1)return HostEngineeringFeeEvaluation.Fail(HostGameplayPolicyErrors.InvalidContext);
            var surchargeLines=new List<HostGameplayPolicyLine>();
            var (surchargeRule,surchargePolicies)=ResolveBaseAndPolicies(context,
                HostGameplayPolicyKind.ModificationSurcharge,false,surchargeLines,out error,out _);
            if(error!=null)return HostEngineeringFeeEvaluation.Fail(error);
            if(surchargeRule==null||surchargePolicies.Count!=0)
                return HostEngineeringFeeEvaluation.Fail(HostGameplayPolicyErrors.BaseMissing);
            if(surchargeRule.BaseValue<0)
                return HostEngineeringFeeEvaluation.Fail(HostGameplayPolicyErrors.PolicyInvalid);
            try
            {
                BigInteger total=(BigInteger)surchargeRule.BaseValue*modifications;
                if(total>int.MaxValue)return HostEngineeringFeeEvaluation.Fail(HostGameplayPolicyErrors.Overflow);
                surcharge=(int)total;
            }
            catch(OverflowException)
            {
                return HostEngineeringFeeEvaluation.Fail(HostGameplayPolicyErrors.Overflow);
            }
        }
        var combined=CombineMultipliers(HostGameplayPolicyKind.GoldFee,active,out error);
        if(error!=null)return HostEngineeringFeeEvaluation.Fail(error);
        try
        {
            BigInteger subtotal=(BigInteger)baseCost+surcharge;
            if(subtotal>int.MaxValue)return HostEngineeringFeeEvaluation.Fail(HostGameplayPolicyErrors.Overflow);
            BigInteger numerator=subtotal*combined.Numerator;
            BigInteger ceiling=(numerator+combined.Denominator-1)/combined.Denominator;
            if(ceiling<0||ceiling>int.MaxValue)
                return HostEngineeringFeeEvaluation.Fail(HostGameplayPolicyErrors.Overflow);
            return new(true,null,new HostEngineeringFeeQuote(baseCost,modifications,surcharge,
                (int)subtotal,(int)ceiling,combined.Display,lines.AsReadOnly()));
        }
        catch(OverflowException)
        {
            return HostEngineeringFeeEvaluation.Fail(HostGameplayPolicyErrors.Overflow);
        }
    }

    /// <summary>
    /// 计算一次玩法操作；legacyGoldFeePerUnit 仅在无基础规则且无匹配策略时用于兼容旧接口费用；
    /// allowLegacyFallback=false 用于预览，要求基础规则存在（失败关闭）。不修改 currentRemainders。
    /// </summary>
    internal HostGameplayEvaluation Evaluate(HostGameplayPolicyContext? context,int legacyGoldFeePerUnit,
        bool allowLegacyFallback,HostGameplayRemainderState? currentRemainders)
    {
        if(!ValidContext(context,out string? contextError))
        {
            Log($"{HostGameplayPolicyErrors.InvalidContext}: {contextError}");
            return HostGameplayEvaluation.Fail(HostGameplayPolicyErrors.InvalidContext);
        }
        var state=currentRemainders??HostGameplayRemainderState.Empty;
        if(!HostGameplayRemainderCodec.TryValidate(state,out _))
        {
            Log(HostGameplayPolicyErrors.Corrupt);
            return HostGameplayEvaluation.Fail(HostGameplayPolicyErrors.Corrupt);
        }
        var operation=context!.Operation;
        var lines=new List<HostGameplayPolicyLine>();
        var nextState=state;
        bool changed=false;

        int goldBasePerUnit=0,goldBaseCost=0,goldCost=0;
        decimal goldMultiplier=1m;
        int? materialBase=null,materialActual=null;
        decimal materialMultiplier=1m;
        int? outputBase=null,outputActual=null;
        decimal outputMultiplier=1m;
        bool hasGoldBaseRule=false;
        int goldBaseRuleValue=0;

        if(operation!=HostGameplayOperationKind.ClonalProduction)
        {
            var gold=EvaluateGoldFee(context,legacyGoldFeePerUnit,allowLegacyFallback,lines,out string? goldError,
                out hasGoldBaseRule,out goldBaseRuleValue);
            if(goldError!=null)return HostGameplayEvaluation.Fail(goldError);
            goldBasePerUnit=gold.BasePerUnit;
            goldBaseCost=gold.BaseTotal;
            goldCost=gold.Actual;
            goldMultiplier=gold.Multiplier;
        }
        if(operation==HostGameplayOperationKind.Nursery)
        {
            var consumption=EvaluateAccumulated(context,HostGameplayPolicyKind.MaterialConsumption,allowLegacyFallback,
                state,ref nextState,ref changed,lines,out string? consumptionError);
            if(consumptionError!=null)return HostGameplayEvaluation.Fail(consumptionError);
            materialBase=consumption.BaseTotal;
            materialActual=consumption.Actual;
            materialMultiplier=consumption.Multiplier;
            var output=EvaluateAccumulated(context,HostGameplayPolicyKind.OutputQuantity,allowLegacyFallback,
                state,ref nextState,ref changed,lines,out string? outputError);
            if(outputError!=null)return HostGameplayEvaluation.Fail(outputError);
            outputBase=output.BaseTotal;
            outputActual=output.Actual;
            outputMultiplier=output.Multiplier;
        }
        else if(operation==HostGameplayOperationKind.ClonalProduction)
        {
            var output=EvaluateClonalOutput(context,state,ref nextState,ref changed,lines,out string? outputError);
            if(outputError!=null)return HostGameplayEvaluation.Fail(outputError);
            outputBase=output.BaseTotal;
            outputActual=output.Actual;
            outputMultiplier=output.Multiplier;
        }

        var quote=new HostGameplayQuote(operation,context.Quantity,goldBasePerUnit,goldBaseCost,goldCost,
            goldMultiplier,materialBase,materialActual,materialMultiplier,outputBase,outputActual,
            outputMultiplier,lines.AsReadOnly());
        return new HostGameplayEvaluation(true,null,quote,nextState,changed,goldCost,materialActual,outputActual,
            hasGoldBaseRule,goldBaseRuleValue);
    }

    private sealed record KindResult(int BasePerUnit,int BaseTotal,int Actual,decimal Multiplier,
        string CombinationKey,bool HasActiveEffectivePolicies);
    private sealed record GoldResult(int BasePerUnit,int BaseTotal,int Actual,decimal Multiplier);

    private bool ValidContext(HostGameplayPolicyContext? context,out string? error)
    {
        error=null;
        if(context==null||string.IsNullOrWhiteSpace(context.SaveId)||
            !Enum.IsDefined(typeof(HostGameplayOperationKind),context.Operation)||
            context.Operation is not (HostGameplayOperationKind.Nursery or
                HostGameplayOperationKind.ArtificialHybridization or HostGameplayOperationKind.ClonalProduction)||
            context.Quantity<1||context.BaseConsumptionQuantity<0||context.BaseOutputQuantity<0)
        {
            error="missing or invalid operation context";
            return false;
        }
        if(context.Operation==HostGameplayOperationKind.ClonalProduction&&context.BaseOutputQuantity<1)
        {
            error="clonal production requires a positive base output quantity";
            return false;
        }
        return true;
    }

    private GoldResult EvaluateGoldFee(HostGameplayPolicyContext context,int legacyGoldFeePerUnit,
        bool allowLegacyFallback,List<HostGameplayPolicyLine> lines,out string? error,
        out bool hasBaseRule,out int baseRuleValue)
    {
        error=null;
        hasBaseRule=false;
        baseRuleValue=0;
        var (rule,active)=ResolveBaseAndPolicies(context,HostGameplayPolicyKind.GoldFee,allowLegacyFallback,
            lines,out error,out bool legacy);
        if(error!=null)return new GoldResult(0,0,0,1m);
        int basePerUnit;
        string baseDescriptor;
        int baseVersion;
        if(rule!=null)
        {
            hasBaseRule=true;
            baseRuleValue=rule.BaseValue;
            basePerUnit=rule.BaseValue;
            baseDescriptor=rule.Id;
            baseVersion=rule.Version;
        }
        else
        {
            basePerUnit=context.Operation==HostGameplayOperationKind.Nursery?Math.Max(0,legacyGoldFeePerUnit):0;
            baseDescriptor="legacy";
            baseVersion=1;
        }
        try
        {
            var combined=CombineMultipliers(HostGameplayPolicyKind.GoldFee,active,out error);
            if(error!=null)return new GoldResult(0,0,0,1m);
            BigInteger baseTotal=(BigInteger)basePerUnit*context.Quantity;
            if(baseTotal>int.MaxValue)
            {
                error=HostGameplayPolicyErrors.Overflow;
                Log($"{error}: base gold cost overflow for {context.Operation}");
                return new GoldResult(0,0,0,1m);
            }
            BigInteger numerator=baseTotal*combined.Numerator;
            BigInteger denominator=combined.Denominator;
            BigInteger rounded=(2*numerator+denominator)/(2*denominator);
            if(rounded>int.MaxValue||rounded<0)
            {
                error=HostGameplayPolicyErrors.Overflow;
                Log($"{error}: final gold cost overflow for {context.Operation}");
                return new GoldResult(0,0,0,1m);
            }
            _=baseDescriptor;
            _=baseVersion;
            return new GoldResult(basePerUnit,(int)baseTotal,(int)rounded,combined.Display);
        }
        catch(OverflowException)
        {
            error=HostGameplayPolicyErrors.Overflow;
            Log($"{error}: gold fee arithmetic overflow for {context.Operation}");
            return new GoldResult(0,0,0,1m);
        }
    }

    private KindResult EvaluateAccumulated(HostGameplayPolicyContext context,HostGameplayPolicyKind kind,
        bool allowLegacyFallback,HostGameplayRemainderState state,ref HostGameplayRemainderState nextState,
        ref bool changed,List<HostGameplayPolicyLine> lines,out string? error)
    {
        error=null;
        var (rule,active)=ResolveBaseAndPolicies(context,kind,allowLegacyFallback,lines,out error,out bool legacy);
        if(error!=null)return new KindResult(0,0,0,1m,"",false);
        int basePerUnit=rule!=null?rule.BaseValue:1;
        string baseDescriptor=rule!=null?rule.Id:(legacy?"legacy":"host.inherent");
        int baseVersion=rule!=null?rule.Version:1;
        int baseRuleValue=rule!=null?rule.BaseValue:0;
        try
        {
            BigInteger baseTotal=(BigInteger)basePerUnit*context.Quantity;
            if(baseTotal>int.MaxValue)
            {
                error=HostGameplayPolicyErrors.Overflow;
                Log($"{error}: base value overflow for {context.Operation}/{kind}");
                return new KindResult(0,0,0,1m,"",false);
            }
            var combined=CombineMultipliers(kind,active,out error);
            if(error!=null)return new KindResult(0,0,0,1m,"",false);
            bool hasActive=active.Count>0;
            if(!hasActive)
            {
                // 未匹配到有效倍率策略时保持基础规则，不触碰余数状态；
                // 当前未匹配/策略暂失/卸载不能证明条目永久失效，非零余额必须冻结保留。
                string baseKey=CombinationKey(context,kind,baseDescriptor,baseVersion,baseRuleValue,active);
                return new KindResult(basePerUnit,(int)baseTotal,(int)baseTotal,1m,baseKey,false);
            }
            BigInteger unitFixed=(BigInteger)basePerUnit*combined.Numerator*FixedScale/combined.Denominator;
            BigInteger totalUnits=unitFixed*context.Quantity;
            string combinationKey=CombinationKey(context,kind,baseDescriptor,baseVersion,baseRuleValue,active);
            string resourceKey=ResourceKey(context,kind);
            long oldUnits=0;
            var existing=state.Find(context.PlayerId,context.Operation,kind,resourceKey,combinationKey);
            if(existing!=null)oldUnits=existing.Units;
            totalUnits+=oldUnits;
            BigInteger actualBig=totalUnits/RemainderScale;
            if(actualBig>int.MaxValue||actualBig<0)
            {
                error=HostGameplayPolicyErrors.Overflow;
                Log($"{error}: accumulated value overflow for {context.Operation}/{kind}");
                return new KindResult(0,0,0,1m,combinationKey,true);
            }
            long remainder=(long)(totalUnits%RemainderScale);
            if(remainder==0)
            {
                if(existing!=null)
                {
                    nextState=nextState.Remove(context.PlayerId,context.Operation,kind,resourceKey,combinationKey);
                    changed=true;
                }
            }
            else
            {
                if(existing==null&&nextState.Count>=HostGameplayRemainderCodec.MaximumEntries)
                {
                    error=HostGameplayPolicyErrors.RemainderCapacity;
                    LogRemainderCapacity(context,kind,resourceKey,nextState,combinationKey);
                    return new KindResult(0,0,0,1m,combinationKey,true);
                }
                var entry=new HostGameplayRemainderEntry(context.PlayerId,context.Operation,kind,resourceKey,
                    combinationKey,remainder);
                if(existing==null||existing.Units!=remainder)
                {
                    nextState=nextState.Set(entry);
                    changed=true;
                }
            }
            return new KindResult(basePerUnit,(int)baseTotal,(int)actualBig,combined.Display,combinationKey,true);
        }
        catch(OverflowException)
        {
            error=HostGameplayPolicyErrors.Overflow;
            Log($"{error}: accumulated arithmetic overflow for {context.Operation}/{kind}");
            return new KindResult(0,0,0,1m,"",false);
        }
    }

    private KindResult EvaluateClonalOutput(HostGameplayPolicyContext context,HostGameplayRemainderState state,
        ref HostGameplayRemainderState nextState,ref bool changed,List<HostGameplayPolicyLine> lines,
        out string? error)
    {
        error=null;
        var (rule,active)=ResolveBaseAndPolicies(context,HostGameplayPolicyKind.OutputQuantity,true,lines,
            out error,out _);
        if(error!=null)return new KindResult(0,0,0,1m,"",false);
        if(rule!=null)
        {
            error=HostGameplayPolicyErrors.BaseConflict;
            Log($"{error}: clonal production uses Host inherent base rules only");
            return new KindResult(0,0,0,1m,"",false);
        }
        int baseOutput=context.BaseOutputQuantity;
        try
        {
            var combined=CombineMultipliers(HostGameplayPolicyKind.OutputQuantity,active,out error);
            if(error!=null)return new KindResult(0,0,0,1m,"",false);
            bool hasActive=active.Count>0;
            string combinationKey=CombinationKey(context,HostGameplayPolicyKind.OutputQuantity,
                "host.inherent",1,0,active);
            if(!hasActive)
            {
                // 无生效产出策略时仅按基础产出执行，冻结保留旧非零余额，
                // 不因当前未匹配/策略暂失/卸载或版本变化而静默丢弃。
                return new KindResult(baseOutput,baseOutput,baseOutput,1m,combinationKey,false);
            }
            BigInteger unitFixed=(BigInteger)baseOutput*combined.Numerator*FixedScale/combined.Denominator;
            string resourceKey=ResourceKey(context,HostGameplayPolicyKind.OutputQuantity);
            long oldUnits=0;
            var existing=state.Find(context.PlayerId,context.Operation,HostGameplayPolicyKind.OutputQuantity,
                resourceKey,combinationKey);
            if(existing!=null)oldUnits=existing.Units;
            BigInteger totalUnits=unitFixed+oldUnits;
            BigInteger actualBig=totalUnits/RemainderScale;
            if(actualBig>int.MaxValue||actualBig<1)
            {
                error=actualBig<1?HostGameplayPolicyErrors.Capacity:HostGameplayPolicyErrors.Overflow;
                Log($"{error}: clonal output value out of range");
                return new KindResult(0,0,0,1m,combinationKey,true);
            }
            long remainder=(long)(totalUnits%RemainderScale);
            if(remainder==0)
            {
                if(existing!=null)
                {
                    nextState=nextState.Remove(context.PlayerId,context.Operation,
                        HostGameplayPolicyKind.OutputQuantity,resourceKey,combinationKey);
                    changed=true;
                }
            }
            else
            {
                if(existing==null&&nextState.Count>=HostGameplayRemainderCodec.MaximumEntries)
                {
                    error=HostGameplayPolicyErrors.RemainderCapacity;
                    LogRemainderCapacity(context,HostGameplayPolicyKind.OutputQuantity,
                        resourceKey,nextState,combinationKey);
                    return new KindResult(0,0,0,1m,combinationKey,true);
                }
                var entry=new HostGameplayRemainderEntry(context.PlayerId,context.Operation,
                    HostGameplayPolicyKind.OutputQuantity,resourceKey,combinationKey,remainder);
                if(existing==null||existing.Units!=remainder)
                {
                    nextState=nextState.Set(entry);
                    changed=true;
                }
            }
            return new KindResult(baseOutput,baseOutput,(int)actualBig,combined.Display,combinationKey,true);
        }
        catch(OverflowException)
        {
            error=HostGameplayPolicyErrors.Overflow;
            Log($"{error}: clonal output arithmetic overflow");
            return new KindResult(0,0,0,1m,"",false);
        }
    }

    private sealed record ActivePolicy(HostGameplayPolicyRegistration Policy,long Units);

    private (HostGameplayPolicyRegistration? Rule,List<ActivePolicy> Active) ResolveBaseAndPolicies(
        HostGameplayPolicyContext context,HostGameplayPolicyKind kind,bool allowLegacyFallback,
        List<HostGameplayPolicyLine> lines,out string? error,out bool legacy)
    {
        error=null;
        legacy=false;
        var rules=entries.Where(item=>item.IsBaseRule&&item.Kind==kind&&ScopeMatches(item.Scope,context))
            .ToArray();
        if(rules.Length>1)
        {
            error=HostGameplayPolicyErrors.BaseConflict;
            Log($"{error}: {rules.Length} base rules match {context.Operation}/{kind}: "+
                string.Join(",",rules.Select(item=>item.Id)));
            return (null,new List<ActivePolicy>());
        }
        var policies=entries.Where(item=>!item.IsBaseRule&&item.Kind==kind&&ScopeMatches(item.Scope,context))
            .ToArray();
        if(policies.Length>MaximumPoliciesPerKind)
        {
            error=HostGameplayPolicyErrors.TooManyPolicies;
            Log($"{error}: {policies.Length} policies match {context.Operation}/{kind}");
            return (null,new List<ActivePolicy>());
        }
        var active=new List<ActivePolicy>();
        foreach(var policy in policies) // entries sorted by Id; stable multiplication order
        {
            HostGameplayPolicyAdjustment adjustment;
            try
            {
                adjustment=policy.Evaluate!(context);
            }
            catch(Exception ex)
            {
                error=HostGameplayPolicyErrors.PolicyInvalid;
                Log($"{error}: policy '{policy.Id}' threw {ex.GetType().Name}: {ex.Message}");
                return (null,new List<ActivePolicy>());
            }
            if(!ValidAdjustment(kind,adjustment,out string? reason))
            {
                error=HostGameplayPolicyErrors.PolicyInvalid;
                Log($"{error}: policy '{policy.Id}' returned invalid adjustment ({reason})");
                return (null,new List<ActivePolicy>());
            }
            bool effective=adjustment.Active&&adjustment.Multiplier!=1m;
            lines.Add(new HostGameplayPolicyLine(policy.Id,policy.OwnerId,kind,policy.Name,policy.Description,
                policy.Version,adjustment.Multiplier,adjustment.Active,effective,adjustment.Note));
            if(effective)active.Add(new ActivePolicy(policy,Units(adjustment.Multiplier)));
        }
        if(rules.Length==0)
        {
            // 种子制造机无性繁殖的基础产出由 Host 从原版机器权威结果读取，允许仅注册调整策略。
            if(context.Operation==HostGameplayOperationKind.ClonalProduction)
                return (null,active);
            if(policies.Length>0)
            {
                error=HostGameplayPolicyErrors.BaseMissing;
                Log($"{error}: policies exist without a matching base rule for {context.Operation}/{kind}");
                return (null,new List<ActivePolicy>());
            }
            // 材料消耗与产出数量的 1:1 基础语义是 Host 固有操作规则（且没有玩家可指定字段），
            // 可直接作为基础值；金币费用预览必须存在可信模组注册的基础规则。
            if(!allowLegacyFallback&&kind is HostGameplayPolicyKind.GoldFee or
                HostGameplayPolicyKind.ModificationSurcharge)
            {
                error=HostGameplayPolicyErrors.BaseMissing;
                Log($"{error}: no authoritative base rule for {context.Operation}/{kind}");
                return (null,new List<ActivePolicy>());
            }
            legacy=true;
            return (null,active);
        }
        return (rules[0],active);
    }

    private sealed record Combined(BigInteger Numerator,BigInteger Denominator,decimal Display);

    private Combined CombineMultipliers(HostGameplayPolicyKind kind,List<ActivePolicy> active,out string? error)
    {
        error=null;
        BigInteger numerator=BigInteger.One;
        BigInteger denominator=BigInteger.One;
        foreach(var item in active)
        {
            numerator*=item.Units;
            denominator*=Scale;
        }
        // 固定 1e-12 精度表示综合倍率并限制上限以避免异常膨胀。
        BigInteger fixedUnits=numerator*FixedScale/denominator;
        BigInteger maximum=(BigInteger)(CombinedMaximum*RemainderScale);
        if(fixedUnits>maximum)
        {
            error=HostGameplayPolicyErrors.Overflow;
            Log($"{error}: combined multiplier overflow for {kind}");
            return new Combined(1,1,1m);
        }
        // 材料消耗组合倍率不得低于单策略最小合法值，避免极小倍率被固定精度截断为零导致永久免费。
        if(kind==HostGameplayPolicyKind.MaterialConsumption&&active.Count>0&&
            fixedUnits<(BigInteger)(MaterialMinimum*RemainderScale))
        {
            error=HostGameplayPolicyErrors.Overflow;
            Log($"{error}: combined material multiplier below minimum for {kind}");
            return new Combined(1,1,1m);
        }
        decimal display=(decimal)fixedUnits/(decimal)RemainderScale;
        return new Combined(numerator,denominator,display);
    }

    private static bool ValidAdjustment(HostGameplayPolicyKind kind,HostGameplayPolicyAdjustment adjustment,
        out string? reason)
    {
        reason=null;
        decimal value=adjustment.Multiplier;
        if(decimal.Round(value,4)!=value)
        {
            reason="more than 4 decimal places";
            return false;
        }
        if(!adjustment.Active)
        {
            if(value!=1m){reason="inactive policy must return multiplier 1";return false;}
            return true;
        }
        decimal minimum,maximum;
        switch(kind)
        {
            case HostGameplayPolicyKind.GoldFee:minimum=GoldMinimum;maximum=GoldMaximum;break;
            case HostGameplayPolicyKind.MaterialConsumption:minimum=MaterialMinimum;maximum=MaterialMaximum;break;
            case HostGameplayPolicyKind.OutputQuantity:minimum=OutputMinimum;maximum=OutputMaximum;break;
            default:reason="unknown kind";return false;
        }
        if(value<minimum||value>maximum)
        {
            reason=string.Create(CultureInfo.InvariantCulture,$"multiplier {value} outside [{minimum},{maximum}]");
            return false;
        }
        return true;
    }

    private static long Units(decimal value)=>decimal.ToInt64(value*Scale);

    private static bool ScopeMatches(HostGameplayPolicyScope? scope,HostGameplayPolicyContext context)
    {
        if(scope==null||scope.Operation!=context.Operation)return false;
        if(scope.SpeciesId!=null&&!string.Equals(scope.SpeciesId,context.SpeciesId,StringComparison.Ordinal))
            return false;
        if(scope.ItemId!=null&&!string.Equals(scope.ItemId,context.ItemId,StringComparison.Ordinal))
            return false;
        if(scope.Variant!=null&&!string.Equals(scope.Variant,context.Variant,StringComparison.Ordinal))
            return false;
        return true;
    }

    private static string ResourceKey(HostGameplayPolicyContext context,HostGameplayPolicyKind kind)
    {
        string species=context.SpeciesId??string.Empty;
        string item=kind==HostGameplayPolicyKind.OutputQuantity
            ?(context.OutputItemId??context.ItemId??string.Empty)
            :(context.ItemId??string.Empty);
        string role=kind==HostGameplayPolicyKind.OutputQuantity?"output":"resource";
        return $"species:{species}|{role}:{item}";
    }

    private static string CombinationKey(HostGameplayPolicyContext context,HostGameplayPolicyKind kind,
        string baseDescriptor,int baseVersion,int baseRuleValue,List<ActivePolicy> active)
    {
        var builder=new StringBuilder();
        builder.Append("stardew-genetics-gameplay-policy-v1|op=").Append((int)context.Operation)
            .Append("|kind=").Append((int)kind)
            .Append("|base=").Append(baseDescriptor)
            .Append("|version=").Append(baseVersion.ToString(CultureInfo.InvariantCulture))
            .Append("|value=").Append(baseRuleValue.ToString(CultureInfo.InvariantCulture));
        foreach(var item in active.OrderBy(entry=>entry.Policy.Id,StringComparer.Ordinal))
        {
            builder.Append("|p=").Append(item.Policy.Id).Append(':')
                .Append(item.Policy.Version.ToString(CultureInfo.InvariantCulture)).Append(':')
                .Append(item.Units.ToString(CultureInfo.InvariantCulture));
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    /// <summary>
    /// 容量满时输出可诊断信息：不把当前未匹配/暂失/卸载/配置或版本变化误判为永久失效，
    /// 不逐出任何非零余额；主动废弃必须由另行批准的显式授权维护操作完成。
    /// </summary>
    private void LogRemainderCapacity(HostGameplayPolicyContext context,HostGameplayPolicyKind kind,
        string resourceKey,HostGameplayRemainderState state,string requestedCombinationKey)
    {
        int samePlayer=state.Entries.Count(entry=>entry.PlayerId==context.PlayerId);
        int sameResourceFrozen=state.Entries.Count(entry=>
            entry.PlayerId==context.PlayerId&&entry.Operation==context.Operation&&entry.Kind==kind&&
            string.Equals(entry.ResourceKey,resourceKey,StringComparison.Ordinal)&&
            !string.Equals(entry.CombinationKey,requestedCombinationKey,StringComparison.Ordinal));
        int distinctPlayers=state.Entries.Select(entry=>entry.PlayerId).Distinct().Count();
        Log($"{HostGameplayPolicyErrors.RemainderCapacity}: capacity {state.Count}/"+
            $"{HostGameplayRemainderCodec.MaximumEntries} reached for player {context.PlayerId} "+
            $"{context.Operation}/{kind} resource '{resourceKey}'; retained nonzero entries={state.Count}, "+
            $"samePlayer={samePlayer}, sameResourceFrozen={sameResourceFrozen}, "+
            $"distinctPlayers={distinctPlayers}, zero=0; nonzero remainders are not evicted, "+
            "permanent invalidity cannot be proven from the current registry, automatic cleanup is disabled, "+
            "and abandoning balances requires an explicitly authorized maintenance operation.");
    }

    private void Log(string message)
    {
        try{log?.Invoke(message);}catch{}
    }
}

/// <summary>可由 Host 服务与测试复用的策略注册辅助：拒绝非安装所有者/冻结后注册。</summary>
internal sealed class HostGameplayPolicyAccess
{
    private readonly HostGameplayPolicyRegistry registry;
    private readonly Func<string,bool> installed;

    internal HostGameplayPolicyAccess(HostGameplayPolicyRegistry registry,Func<string,bool> installed)
    {
        this.registry=registry??throw new ArgumentNullException(nameof(registry));
        this.installed=installed??throw new ArgumentNullException(nameof(installed));
    }

    internal bool Register(string ownerId,Action<IGeneticsHostPolicyRegistry>? register)
    {
        if(register==null||string.IsNullOrWhiteSpace(ownerId)||!HostGameplayPolicyRegistry.ValidOwnerId(ownerId)||
            !installed(ownerId)||!registry.IsOpen)return false;
        try
        {
            register(registry.ForOwner(ownerId));
            return true;
        }
        catch(Exception)
        {
            return false;
        }
    }
}
