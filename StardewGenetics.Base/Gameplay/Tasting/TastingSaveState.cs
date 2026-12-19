using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StardewGenetics.Base;

/// <summary>genetics-tasting-v1 编码结果。</summary>
internal enum TastingEncodeStatus
{
    Ok=0,
    Invalid=1,
    SizeLimitExceeded=2
}

/// <summary>
/// 品鉴存档状态的增量索引与规范 JSON 长度缓存：
/// 校验/建索引一次后，每次首次品鉴仅需 O(1) 查找、容量/大小增量校验与追加，不复制历史列表、不全量排序/序列化。
/// 长度公式与 TastingSaveStateCodec 的确定性 DTO 序列化字节/字符形状保持一致（由回归测试核对）。
/// </summary>
internal sealed class TastingStateIndex
{
    internal const string EmptyStateJson="{\"Version\":1,\"SharedKnowledge\":[],\"Players\":[]}";
    internal const string EmptyPlayerPrefix="{\"PlayerId\":\"";
    internal const string EmptyPlayerSuffix="\",\"Records\":[]}";
    internal const string RecordPrefix="{\"FingerprintVersion\":";
    internal const string RecordStackPrefix=",\"StackFingerprint\":\"";
    internal const string RecordDayPrefix="\",\"FirstTastedDay\":";
    internal const string RecordKnowledgePrefix=",\"KnowledgeId\":\"";
    internal const string KnowledgePrefix="{\"KnowledgeId\":\"";
    internal const string KnowledgeSensoryPrefix="\",\"Sensory\":[";
    internal const string KnowledgeConclusionPrefix="],\"Conclusion\":";
    internal const string ObservationPrefix="{\"EffectId\":\"";
    internal const string ObservationBandPrefix="\",\"Band\":";

    internal static long ShellJsonLength=>EmptyStateJson.Length;

    internal static long RecordJsonLength(TastingRecord record)=>RecordPrefix.Length+
        record.FingerprintVersion.ToString(CultureInfo.InvariantCulture).Length+
        RecordStackPrefix.Length+record.StackFingerprint.Length+
        RecordDayPrefix.Length+record.FirstTastedDay.ToString(CultureInfo.InvariantCulture).Length+
        RecordKnowledgePrefix.Length+record.KnowledgeId.Length+2;

    internal static long ObservationJsonLength(SensoryObservation observation)=>ObservationPrefix.Length+
        EncodedStringLength(observation.EffectId)+ObservationBandPrefix.Length+
        ((int)observation.Band).ToString(CultureInfo.InvariantCulture).Length+1;

    private static int EncodedStringLength(string value)=>
        value.All(c=>c>=0x20&&c<=0x7E&&c!='"'&&c!='\\')
            ?value.Length
            :JsonSerializer.Serialize(value).Length-2;

    internal static long KnowledgeJsonLength(TastingKnowledge knowledge)
    {
        long observations=0;
        foreach(var observation in knowledge.Observations)
            observations+=ObservationJsonLength(observation);
        int count=knowledge.Observations.Count;
        return KnowledgePrefix.Length+knowledge.KnowledgeId.Length+KnowledgeSensoryPrefix.Length+
            observations+(count>0?count-1:0)+KnowledgeConclusionPrefix.Length+
            ((int)knowledge.Conclusion).ToString(CultureInfo.InvariantCulture).Length+1;
    }

    internal static long EmptyPlayerJsonLength(string playerId)=>
        EmptyPlayerPrefix.Length+playerId.Length+EmptyPlayerSuffix.Length;

    internal static long ArrayJsonLength(int count,long elementChars)=>
        2+(count==0?0:elementChars+count-1);

    internal static long ComputeTotalJsonLength(long sharedElementsChars,int sharedCount,
        long playersElementsChars,int playerCount)=>
        ShellJsonLength+(sharedCount==0?0:sharedElementsChars+sharedCount-1)+
        (playerCount==0?0:playersElementsChars+playerCount-1);

    internal Dictionary<string,TastingKnowledge> KnowledgeById {get;}=new(StringComparer.Ordinal);
    internal Dictionary<string,PlayerTastingState> PlayerById {get;}=new(StringComparer.Ordinal);
    internal Dictionary<string,int> PlayerRecordCounts {get;}=new(StringComparer.Ordinal);
    internal List<TastingKnowledge>? BoundSharedList {get;private set;}
    internal List<PlayerTastingState>? BoundPlayersList {get;private set;}
    internal long SharedElementsChars {get;set;}
    internal long SharedArrayJsonLength {get;set;}
    internal long PlayersElementsChars {get;set;}
    internal long PlayersArrayJsonLength {get;set;}
    internal long TotalJsonLength {get;set;}

    internal bool MatchesShape(TastingSaveState state)
    {
        if(!ReferenceEquals(BoundSharedList,state.SharedKnowledge)||
            !ReferenceEquals(BoundPlayersList,state.Players)||
            KnowledgeById.Count!=state.SharedKnowledge.Count||
            PlayerById.Count!=state.Players.Count)
            return false;
        foreach(var player in state.Players)
        {
            if(player==null||!PlayerById.TryGetValue(player.PlayerId,out var indexed)||
                !ReferenceEquals(indexed,player)||
                !PlayerRecordCounts.TryGetValue(player.PlayerId,out int count)||
                player.RecordCount!=count)
                return false;
        }
        return true;
    }

    internal static TastingEncodeStatus Ensure(TastingSaveState? state,out TastingStateIndex? index,
        out string? error)
    {
        index=null;
        error=null;
        if(state==null||state.Version!=TastingContract.SaveSchemaVersion||
            state.SharedKnowledge==null||state.Players==null)
        {
            error="state.invalid";
            return TastingEncodeStatus.Invalid;
        }
        if(state.Index is { } cached&&cached.MatchesShape(state))
        {
            index=cached;
            return TastingEncodeStatus.Ok;
        }
        return Build(state,assumeValidated:false,out index,out error);
    }

    internal static TastingEncodeStatus AttachValidated(TastingSaveState state,out TastingStateIndex? index,
        out string? error)=>Build(state,assumeValidated:true,out index,out error);

    private static TastingEncodeStatus Build(TastingSaveState state,bool assumeValidated,
        out TastingStateIndex? index,out string? error)
    {
        index=null;
        error=null;
        if(state.Version!=TastingContract.SaveSchemaVersion||state.SharedKnowledge==null||
            state.Players==null||state.SharedKnowledge.Count>TastingContract.SharedKnowledgeCapacity||
            state.Players.Count>TastingContract.MaximumPlayers)
        {
            error="state.invalid";
            return TastingEncodeStatus.Invalid;
        }
        var built=new TastingStateIndex();
        long sharedElements=0;
        foreach(var knowledge in state.SharedKnowledge)
        {
            if(knowledge==null||!TastingSaveStateCodec.ValidSha256(knowledge.KnowledgeId)||
                knowledge.Observations==null||
                knowledge.Observations.Count>TastingContract.MaximumSensoryEntriesPerKnowledge||
                !Enum.IsDefined(typeof(TastingConclusion),knowledge.Conclusion))
            {
                error="state.knowledge_invalid";
                return TastingEncodeStatus.Invalid;
            }
            if(!assumeValidated)
            {
                var effectIds=new HashSet<string>(StringComparer.Ordinal);
                foreach(var observation in knowledge.Observations)
                {
                    if(observation==null||!TastingSaveStateCodec.ValidEffectId(observation.EffectId)||
                        !Enum.IsDefined(typeof(SensoryBand),observation.Band)||
                        !effectIds.Add(observation.EffectId))
                    {
                        error="state.knowledge_invalid";
                        return TastingEncodeStatus.Invalid;
                    }
                }
                string expected=TastingKnowledgeFingerprint.Compute(knowledge.Observations,
                    knowledge.Conclusion);
                if(!string.Equals(expected,knowledge.KnowledgeId,StringComparison.Ordinal))
                {
                    error="state.knowledge_fingerprint_mismatch";
                    return TastingEncodeStatus.Invalid;
                }
            }
            if(!built.KnowledgeById.TryAdd(knowledge.KnowledgeId,knowledge))
            {
                error="state.knowledge_duplicate";
                return TastingEncodeStatus.Invalid;
            }
            sharedElements+=KnowledgeJsonLength(knowledge);
        }
        long sharedArray=ArrayJsonLength(state.SharedKnowledge.Count,sharedElements);
        if(sharedArray>TastingContract.MaximumSharedKnowledgeJsonLength)
        {
            error="state.shared_size_limit";
            return TastingEncodeStatus.SizeLimitExceeded;
        }
        long playersElements=0;
        foreach(var player in state.Players)
        {
            if(player==null||!TastingSaveStateCodec.ValidPlayerId(player.PlayerId)||
                player.RecordCount>TastingContract.HardMaxRecordsPerPlayer)
            {
                error="state.player_invalid";
                return TastingEncodeStatus.Invalid;
            }
            if(built.PlayerById.ContainsKey(player.PlayerId))
            {
                error="state.player_duplicate";
                return TastingEncodeStatus.Invalid;
            }
            long recordElements=0;
            var keys=new HashSet<(int,string)>();
            foreach(var record in player.Records)
            {
                if(record==null||record.FingerprintVersion!=TastingContract.StackFingerprintVersion||
                    !TastingSaveStateCodec.ValidSha256(record.StackFingerprint)||
                    record.FirstTastedDay<0||
                    !TastingSaveStateCodec.ValidSha256(record.KnowledgeId)||
                    !built.KnowledgeById.ContainsKey(record.KnowledgeId)||
                    !keys.Add((record.FingerprintVersion,record.StackFingerprint)))
                {
                    error="state.record_invalid";
                    return TastingEncodeStatus.Invalid;
                }
                recordElements+=RecordJsonLength(record);
            }
            long playerLength=EmptyPlayerJsonLength(player.PlayerId)+
                (player.RecordCount==0?0:recordElements+player.RecordCount-1);
            if(playerLength>TastingContract.MaximumPlayerRecordsJsonLength)
            {
                error="state.player_size_limit";
                return TastingEncodeStatus.SizeLimitExceeded;
            }
            player.SerializedRecordElementsChars=recordElements;
            player.SerializedPlayerJsonLength=playerLength;
            built.PlayerById[player.PlayerId]=player;
            built.PlayerRecordCounts[player.PlayerId]=player.RecordCount;
            playersElements+=playerLength;
        }
        long playersArray=ArrayJsonLength(state.Players.Count,playersElements);
        long total=ComputeTotalJsonLength(sharedElements,state.SharedKnowledge.Count,
            playersElements,state.Players.Count);
        if(total>TastingContract.MaximumJsonLength)
        {
            error="state.total_size_limit";
            return TastingEncodeStatus.SizeLimitExceeded;
        }
        built.SharedElementsChars=sharedElements;
        built.SharedArrayJsonLength=sharedArray;
        built.PlayersElementsChars=playersElements;
        built.PlayersArrayJsonLength=playersArray;
        built.TotalJsonLength=total;
        built.BoundSharedList=state.SharedKnowledge;
        built.BoundPlayersList=state.Players;
        state.Index=built;
        index=built;
        return TastingEncodeStatus.Ok;
    }
}

/// <summary>
/// genetics-tasting-v1 严格编解码：
/// 版本、字段、枚举、唯一性、知识指纹一致性、无悬空引用、容量与独立/总序列化大小全部校验；
/// 未知版本、损坏或超限数据拒绝解码并保留原始内容，由运行时暂停不安全写入。
/// </summary>
internal static class TastingSaveStateCodec
{
    private static readonly JsonSerializerOptions Options=new()
    {
        PropertyNameCaseInsensitive=false,
        WriteIndented=false
    };

    private static readonly JsonDocumentOptions DocumentOptions=new()
    {
        MaxDepth=32
    };

    private sealed class SaveDto
    {
        public int? Version {get;set;}
        public List<KnowledgeDto>? SharedKnowledge {get;set;}
        public List<PlayerDto>? Players {get;set;}

        [JsonExtensionData]
        public Dictionary<string,JsonElement>? Additional {get;set;}
    }

    private sealed class KnowledgeDto
    {
        public string? KnowledgeId {get;set;}
        public List<SensoryDto>? Sensory {get;set;}
        public int? Conclusion {get;set;}

        [JsonExtensionData]
        public Dictionary<string,JsonElement>? Additional {get;set;}
    }

    private sealed class SensoryDto
    {
        public string? EffectId {get;set;}
        public int? Band {get;set;}

        [JsonExtensionData]
        public Dictionary<string,JsonElement>? Additional {get;set;}
    }

    private sealed class PlayerDto
    {
        public string? PlayerId {get;set;}
        public List<RecordDto>? Records {get;set;}

        [JsonExtensionData]
        public Dictionary<string,JsonElement>? Additional {get;set;}
    }

    private sealed class RecordDto
    {
        public int? FingerprintVersion {get;set;}
        public string? StackFingerprint {get;set;}
        public int? FirstTastedDay {get;set;}
        public string? KnowledgeId {get;set;}

        [JsonExtensionData]
        public Dictionary<string,JsonElement>? Additional {get;set;}
    }

    /// <summary>校验并规范化状态；非法时返回 false。</summary>
    internal static bool TryNormalize(TastingSaveState? state,out TastingSaveState? normalized)
    {
        normalized=null;
        if(TryEncode(state,out var json)!=TastingEncodeStatus.Ok||json==null)return false;
        return TryDecode(json,out normalized)&&normalized!=null;
    }

    /// <summary>编码状态；失败区分非法结构与序列化大小超限，不产生部分写入数据。</summary>
    internal static TastingEncodeStatus TryEncode(TastingSaveState? state,out string? json)
    {
        json=null;
        var status=BuildDto(state,out var dto,out var index);
        if(status!=TastingEncodeStatus.Ok||dto==null||index==null)
            return status;
        json=JsonSerializer.Serialize(dto,Options);
        if(json.Length!=index.TotalJsonLength)
            return TastingEncodeStatus.Invalid;
        if(json.Length>TastingContract.MaximumJsonLength)
            return TastingEncodeStatus.SizeLimitExceeded;
        return TastingEncodeStatus.Ok;
    }

    internal static string Encode(TastingSaveState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return TryEncode(state,out var json) switch
        {
            TastingEncodeStatus.Ok=>json!,
            TastingEncodeStatus.SizeLimitExceeded=>
                throw new InvalidOperationException("Tasting save state exceeds maximum size."),
            _=>throw new InvalidOperationException("Invalid tasting save state.")
        };
    }

    /// <summary>解码并校验 genetics-tasting-v1；未知版本/损坏/悬空引用/超限均返回 false 且不修改输入字符串。</summary>
    internal static bool TryDecode(string? json,out TastingSaveState? state)
    {
        state=null;
        if(string.IsNullOrWhiteSpace(json)||json.Length>TastingContract.MaximumJsonLength)return false;
        if(!HasValidJsonShape(json))return false;
        SaveDto? dto;
        try
        {
            dto=JsonSerializer.Deserialize<SaveDto>(json,Options);
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(ArgumentException){return false;}
        if(dto==null||!NoExtra(dto.Additional)||dto.Version!=TastingContract.SaveSchemaVersion||
            dto.SharedKnowledge==null||dto.Players==null||
            dto.SharedKnowledge.Count>TastingContract.SharedKnowledgeCapacity||
            dto.Players.Count>TastingContract.MaximumPlayers)
            return false;
        var candidate=FromDto(dto);
        if(candidate==null)return false;
        state=candidate;
        return true;
    }

    private static TastingSaveState? FromDto(SaveDto dto)
    {
        if(dto.SharedKnowledge==null||dto.Players==null)return null;
        var shared=new List<TastingKnowledge>();
        var sharedIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var knowledgeDto in dto.SharedKnowledge)
        {
            if(knowledgeDto==null||!NoExtra(knowledgeDto.Additional))return null;
            if(!ValidSha256(knowledgeDto.KnowledgeId)||knowledgeDto.Sensory==null||
                knowledgeDto.Sensory.Count>TastingContract.MaximumSensoryEntriesPerKnowledge||
                knowledgeDto.Conclusion is not int conclusionValue||
                !Enum.IsDefined(typeof(TastingConclusion),conclusionValue))
                return null;
            var observations=new List<SensoryObservation>();
            var effectIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(var sensoryDto in knowledgeDto.Sensory)
            {
                if(sensoryDto==null||!NoExtra(sensoryDto.Additional)||
                    !ValidEffectId(sensoryDto.EffectId)||sensoryDto.Band is not int bandValue||
                    !Enum.IsDefined(typeof(SensoryBand),bandValue)||
                    !effectIds.Add(sensoryDto.EffectId!))
                    return null;
                observations.Add(new SensoryObservation(sensoryDto.EffectId!,(SensoryBand)bandValue));
            }
            observations.Sort((left,right)=>StringComparer.Ordinal.Compare(left.EffectId,right.EffectId));
            if(!sharedIds.Add(knowledgeDto.KnowledgeId!))return null;
            string expected=TastingKnowledgeFingerprint.Compute(observations,(TastingConclusion)conclusionValue);
            if(!string.Equals(expected,knowledgeDto.KnowledgeId,StringComparison.Ordinal))return null;
            shared.Add(new TastingKnowledge(knowledgeDto.KnowledgeId!,
                Array.AsReadOnly(observations.ToArray()),(TastingConclusion)conclusionValue));
        }
        shared.Sort((left,right)=>StringComparer.Ordinal.Compare(left.KnowledgeId,right.KnowledgeId));
        var players=new List<PlayerTastingState>();
        var playerIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var playerDto in dto.Players)
        {
            if(playerDto==null||!NoExtra(playerDto.Additional)||!ValidPlayerId(playerDto.PlayerId)||
                playerDto.Records==null||
                playerDto.Records.Count>TastingContract.HardMaxRecordsPerPlayer||
                !playerIds.Add(playerDto.PlayerId!))
                return null;
            var records=new List<TastingRecord>();
            var recordKeys=new HashSet<(int,string)>();
            foreach(var recordDto in playerDto.Records)
            {
                if(recordDto==null||!NoExtra(recordDto.Additional)||
                    recordDto.FingerprintVersion!=TastingContract.StackFingerprintVersion||
                    !ValidSha256(recordDto.StackFingerprint)||
                    recordDto.FirstTastedDay is not int day||day<0||
                    !ValidSha256(recordDto.KnowledgeId)||
                    !sharedIds.Contains(recordDto.KnowledgeId!)||
                    !recordKeys.Add((recordDto.FingerprintVersion.Value,recordDto.StackFingerprint!)))
                    return null;
                records.Add(new TastingRecord(recordDto.FingerprintVersion.Value,
                    recordDto.StackFingerprint!,day,recordDto.KnowledgeId!));
            }
            records.Sort((left,right)=>StringComparer.Ordinal.Compare(left.StackFingerprint,right.StackFingerprint));
            players.Add(new PlayerTastingState(playerDto.PlayerId!,records));
        }
        players.Sort((left,right)=>StringComparer.Ordinal.Compare(left.PlayerId,right.PlayerId));
        var state=new TastingSaveState
        {
            Version=TastingContract.SaveSchemaVersion,
            SharedKnowledge=shared,
            Players=players
        };
        if(TastingStateIndex.AttachValidated(state,out var index,out _)!=TastingEncodeStatus.Ok||index==null)
            return null;
        return state;
    }

    private static TastingEncodeStatus BuildDto(TastingSaveState? state,out SaveDto? dto,
        out TastingStateIndex? index)
    {
        dto=null;
        index=null;
        var status=TastingStateIndex.Ensure(state,out index,out _);
        if(status!=TastingEncodeStatus.Ok||state==null||index==null)return status;
        var sharedDto=new List<KnowledgeDto>(state.SharedKnowledge.Count);
        foreach(var knowledge in state.SharedKnowledge.OrderBy(item=>item.KnowledgeId,StringComparer.Ordinal))
        {
            var observations=knowledge.Observations.OrderBy(item=>item.EffectId,StringComparer.Ordinal)
                .Select(item=>new SensoryDto {EffectId=item.EffectId,Band=(int)item.Band}).ToList();
            sharedDto.Add(new KnowledgeDto
            {
                KnowledgeId=knowledge.KnowledgeId,
                Sensory=observations,
                Conclusion=(int)knowledge.Conclusion
            });
        }
        var playersDto=new List<PlayerDto>(state.Players.Count);
        foreach(var player in state.Players.OrderBy(item=>item.PlayerId,StringComparer.Ordinal))
        {
            var recordsDto=player.Records.OrderBy(item=>item.StackFingerprint,StringComparer.Ordinal)
                .Select(record=>new RecordDto
                {
                    FingerprintVersion=record.FingerprintVersion,
                    StackFingerprint=record.StackFingerprint,
                    FirstTastedDay=record.FirstTastedDay,
                    KnowledgeId=record.KnowledgeId
                }).ToList();
            playersDto.Add(new PlayerDto {PlayerId=player.PlayerId,Records=recordsDto});
        }
        dto=new SaveDto
        {
            Version=TastingContract.SaveSchemaVersion,
            SharedKnowledge=sharedDto,
            Players=playersDto
        };
        return TastingEncodeStatus.Ok;
    }

    internal static bool ValidSha256(string? value)
    {
        if(value==null||value.Length!=64)return false;
        foreach(char c in value)
        {
            if(!(c>='0'&&c<='9'||c>='A'&&c<='F'))return false;
        }
        return true;
    }

    internal static bool ValidEffectId(string? value)
    {
        if(string.IsNullOrWhiteSpace(value)||value.Length>TastingContract.MaxEffectIdLength)return false;
        foreach(char c in value)
        {
            if(char.IsLetterOrDigit(c)||c is '.' or '_' or '-')continue;
            return false;
        }
        return true;
    }

    internal static bool ValidPlayerId(string? value)
    {
        if(string.IsNullOrWhiteSpace(value)||value.Length>TastingContract.MaxPlayerIdLength)return false;
        if(!long.TryParse(value,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out long parsed))
            return false;
        return string.Equals(parsed.ToString(CultureInfo.InvariantCulture),value,StringComparison.Ordinal);
    }

    private static bool NoExtra(Dictionary<string,JsonElement>? additional)=>additional==null||additional.Count==0;

    private static bool HasValidJsonShape(string json)
    {
        try
        {
            using var document=JsonDocument.Parse(json,DocumentOptions);
            if(document.RootElement.ValueKind!=JsonValueKind.Object)return false;
            return !HasDuplicateProperties(document.RootElement);
        }
        catch(JsonException){return false;}
    }

    private static bool HasDuplicateProperties(JsonElement element)
    {
        switch(element.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var property in element.EnumerateObject())
                {
                    if(!names.Add(property.Name))return true;
                    if(HasDuplicateProperties(property.Value))return true;
                }
                return false;
            }
            case JsonValueKind.Array:
                foreach(var item in element.EnumerateArray())
                {
                    if(HasDuplicateProperties(item))return true;
                }
                return false;
            default:
                return false;
        }
    }
}
