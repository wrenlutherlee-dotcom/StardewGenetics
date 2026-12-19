namespace StardewGenetics.Base;

/// <summary>
/// B7.2 品鉴领域账本：
/// 以增量索引与增量大小校验预检，所有条件满足后才原位追加个人记录与共享知识，
/// 保证个人首次品鉴与共享感官知识同时成功或同时不写入；不复制/排序/序列化全部历史，
/// 不自动删除历史记录、不产生半完成记录或悬空共享引用、不越过容量或序列化大小限制。
/// </summary>
internal static class TastingLedger
{
    /// <summary>将配置的每玩家容量限制到安全硬上限；非正值回退默认值。</summary>
    internal static int NormalizeMaxRecordsPerPlayer(int configured)
    {
        if(configured<=0)return TastingContract.DefaultMaxRecordsPerPlayer;
        return Math.Min(configured,TastingContract.HardMaxRecordsPerPlayer);
    }

    /// <summary>尝试记录一次已成功食用的品鉴；仅首次堆叠等价类别提交状态并返回成功。</summary>
    internal static TastingMutationResult TryRecord(TastingSaveState? state,bool writable,string? playerId,
        int day,int configuredMaxRecordsPerPlayer,TastingStackIdentity? identity,TastingKnowledge? knowledge)
    {
        if(!writable||state==null)
            return new(TastingOutcomeStatus.PersistenceUnavailable,Error:"tasting.persistence_unavailable");
        if(!TastingSaveStateCodec.ValidPlayerId(playerId)||day<0)
            return new(TastingOutcomeStatus.Invalid,Error:"tasting.input_invalid");
        if(identity==null||identity.Version!=TastingContract.StackFingerprintVersion||
            !TastingSaveStateCodec.ValidSha256(identity.Fingerprint))
            return new(TastingOutcomeStatus.UntrustedInput,Error:"tasting.stack_fingerprint_untrusted");
        if(knowledge==null||knowledge.Observations==null||
            knowledge.Observations.Count>TastingContract.MaximumSensoryEntriesPerKnowledge||
            !Enum.IsDefined(typeof(TastingConclusion),knowledge.Conclusion)||
            !TastingSaveStateCodec.ValidSha256(knowledge.KnowledgeId))
            return new(TastingOutcomeStatus.UntrustedInput,Error:"tasting.knowledge_untrusted");
        var observations=new List<SensoryObservation>(knowledge.Observations.Count);
        var effectIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var observation in knowledge.Observations)
        {
            if(observation==null||!TastingSaveStateCodec.ValidEffectId(observation.EffectId)||
                !Enum.IsDefined(typeof(SensoryBand),observation.Band)||
                !effectIds.Add(observation.EffectId))
                return new(TastingOutcomeStatus.UntrustedInput,Error:"tasting.knowledge_untrusted");
            observations.Add(observation);
        }
        observations.Sort((left,right)=>StringComparer.Ordinal.Compare(left.EffectId,right.EffectId));
        if(!string.Equals(TastingKnowledgeFingerprint.Compute(observations,knowledge.Conclusion),
                knowledge.KnowledgeId,StringComparison.Ordinal))
            return new(TastingOutcomeStatus.UntrustedInput,Error:"tasting.knowledge_fingerprint_mismatch");

        var stateStatus=TastingStateIndex.Ensure(state,out var index,out _);
        if(stateStatus==TastingEncodeStatus.SizeLimitExceeded)
            return new(TastingOutcomeStatus.CapacityExceeded,Error:"tasting.serialized_size");
        if(stateStatus!=TastingEncodeStatus.Ok||index==null)
            return new(TastingOutcomeStatus.Invalid,Error:"tasting.state_invalid");

        bool hasPlayer=index.PlayerById.TryGetValue(playerId!,out var player)&&player!=null;
        if(hasPlayer&&player!.TryGetRecord(identity.Version,identity.Fingerprint,out var existing)&&
            existing!=null)
            return new(TastingOutcomeStatus.Duplicate,KnowledgeId:existing.KnowledgeId);

        int maxRecords=NormalizeMaxRecordsPerPlayer(configuredMaxRecordsPerPlayer);
        int currentCount=hasPlayer?player!.RecordCount:0;
        if(currentCount>=maxRecords)
            return new(TastingOutcomeStatus.CapacityExceeded,Error:"tasting.player_capacity");

        bool hasShared=index.KnowledgeById.TryGetValue(knowledge.KnowledgeId,out var existingKnowledge)&&
            existingKnowledge!=null;
        if(hasShared&&!MatchesKnowledge(existingKnowledge!,observations,knowledge.Conclusion))
            return new(TastingOutcomeStatus.Invalid,Error:"tasting.knowledge_conflict");
        bool addShared=!hasShared;
        if(addShared&&state.SharedKnowledge.Count>=TastingContract.SharedKnowledgeCapacity)
            return new(TastingOutcomeStatus.CapacityExceeded,Error:"tasting.shared_capacity");
        if(!hasPlayer&&state.Players.Count>=TastingContract.MaximumPlayers)
            return new(TastingOutcomeStatus.CapacityExceeded,Error:"tasting.player_capacity");

        var newKnowledge=new TastingKnowledge(knowledge.KnowledgeId,
            Array.AsReadOnly(observations.ToArray()),knowledge.Conclusion);
        var newRecord=new TastingRecord(identity.Version,identity.Fingerprint,day,knowledge.KnowledgeId);
        long knowledgeChars=addShared?TastingStateIndex.KnowledgeJsonLength(newKnowledge):0;
        long newSharedElements=index.SharedElementsChars+knowledgeChars;
        int newSharedCount=state.SharedKnowledge.Count+(addShared?1:0);
        long newSharedArrayLength=TastingStateIndex.ArrayJsonLength(newSharedCount,newSharedElements);
        if(newSharedArrayLength>TastingContract.MaximumSharedKnowledgeJsonLength)
            return new(TastingOutcomeStatus.CapacityExceeded,Error:"tasting.serialized_size");

        long recordChars=TastingStateIndex.RecordJsonLength(newRecord);
        long newPlayersElements;
        int newPlayerCount;
        long updatedPlayerRecordElements=0;
        long updatedPlayerLength=0;
        int updatedPlayerRecordCount=0;
        if(hasPlayer)
        {
            updatedPlayerRecordCount=player!.RecordCount+1;
            updatedPlayerRecordElements=player.SerializedRecordElementsChars+recordChars;
            updatedPlayerLength=TastingStateIndex.EmptyPlayerJsonLength(player.PlayerId)+
                updatedPlayerRecordElements+updatedPlayerRecordCount-1;
            if(updatedPlayerLength>TastingContract.MaximumPlayerRecordsJsonLength)
                return new(TastingOutcomeStatus.CapacityExceeded,Error:"tasting.serialized_size");
            newPlayersElements=index.PlayersElementsChars-player.SerializedPlayerJsonLength+
                updatedPlayerLength;
            newPlayerCount=state.Players.Count;
        }
        else
        {
            updatedPlayerRecordCount=1;
            updatedPlayerRecordElements=recordChars;
            updatedPlayerLength=TastingStateIndex.EmptyPlayerJsonLength(playerId!)+recordChars;
            if(updatedPlayerLength>TastingContract.MaximumPlayerRecordsJsonLength)
                return new(TastingOutcomeStatus.CapacityExceeded,Error:"tasting.serialized_size");
            newPlayersElements=index.PlayersElementsChars+updatedPlayerLength;
            newPlayerCount=state.Players.Count+1;
        }
        long newPlayersArrayLength=TastingStateIndex.ArrayJsonLength(newPlayerCount,newPlayersElements);
        long newTotalLength=TastingStateIndex.ComputeTotalJsonLength(newSharedElements,newSharedCount,
            newPlayersElements,newPlayerCount);
        if(newTotalLength>TastingContract.MaximumJsonLength)
            return new(TastingOutcomeStatus.CapacityExceeded,Error:"tasting.serialized_size");

        long oldSharedElements=index.SharedElementsChars;
        long oldSharedArrayLength=index.SharedArrayJsonLength;
        long oldPlayersElements=index.PlayersElementsChars;
        long oldPlayersArrayLength=index.PlayersArrayJsonLength;
        long oldTotalLength=index.TotalJsonLength;
        long oldPlayerRecordElements=hasPlayer?player!.SerializedRecordElementsChars:0;
        long oldPlayerLength=hasPlayer?player!.SerializedPlayerJsonLength:0;
        bool sharedAdded=false;
        bool recordAdded=false;
        PlayerTastingState? addedPlayer=null;
        try
        {
            if(addShared)
            {
                state.SharedKnowledge.Add(newKnowledge);
                sharedAdded=true;
            }
            if(hasPlayer)
            {
                if(!player!.TryAppendRecord(newRecord))
                    throw new InvalidOperationException("Duplicate tasting record append.");
                recordAdded=true;
                player.SerializedRecordElementsChars=updatedPlayerRecordElements;
                player.SerializedPlayerJsonLength=updatedPlayerLength;
            }
            else
            {
                addedPlayer=new PlayerTastingState(playerId!,new[]{newRecord})
                {
                    SerializedRecordElementsChars=updatedPlayerRecordElements,
                    SerializedPlayerJsonLength=updatedPlayerLength
                };
                state.Players.Add(addedPlayer);
            }
            if(sharedAdded)index.KnowledgeById[newKnowledge.KnowledgeId]=newKnowledge;
            index.SharedElementsChars=newSharedElements;
            index.SharedArrayJsonLength=newSharedArrayLength;
            if(hasPlayer)
                index.PlayerRecordCounts[playerId!]=updatedPlayerRecordCount;
            else
            {
                index.PlayerById[playerId!]=addedPlayer!;
                index.PlayerRecordCounts[playerId!]=1;
            }
            index.PlayersElementsChars=newPlayersElements;
            index.PlayersArrayJsonLength=newPlayersArrayLength;
            index.TotalJsonLength=newTotalLength;
            return new(TastingOutcomeStatus.RecordedFirstTime,state,newKnowledge.KnowledgeId,
                newKnowledge.Observations,newKnowledge.Conclusion,addShared);
        }
        catch
        {
            if(recordAdded)player?.RemoveLastRecord(newRecord);
            if(addedPlayer!=null)state.Players.Remove(addedPlayer);
            if(sharedAdded)state.SharedKnowledge.RemoveAt(state.SharedKnowledge.Count-1);
            if(sharedAdded)index.KnowledgeById.Remove(newKnowledge.KnowledgeId);
            if(hasPlayer)
            {
                player!.SerializedRecordElementsChars=oldPlayerRecordElements;
                player.SerializedPlayerJsonLength=oldPlayerLength;
                index.PlayerRecordCounts[playerId!]=updatedPlayerRecordCount-1;
            }
            else
            {
                index.PlayerById.Remove(playerId!);
                index.PlayerRecordCounts.Remove(playerId!);
            }
            index.SharedElementsChars=oldSharedElements;
            index.SharedArrayJsonLength=oldSharedArrayLength;
            index.PlayersElementsChars=oldPlayersElements;
            index.PlayersArrayJsonLength=oldPlayersArrayLength;
            index.TotalJsonLength=oldTotalLength;
            return new(TastingOutcomeStatus.Invalid,Error:"tasting.commit_failed");
        }
    }

    private static bool MatchesKnowledge(TastingKnowledge existing,IReadOnlyList<SensoryObservation> sorted,
        TastingConclusion conclusion)
    {
        if(existing.Conclusion!=conclusion||existing.Observations.Count!=sorted.Count)return false;
        var existingSorted=existing.Observations.OrderBy(item=>item.EffectId,StringComparer.Ordinal).ToArray();
        for(int index=0;index<sorted.Count;index++)
        {
            if(!string.Equals(existingSorted[index].EffectId,sorted[index].EffectId,StringComparison.Ordinal)||
                existingSorted[index].Band!=sorted[index].Band)
                return false;
        }
        return true;
    }
}
