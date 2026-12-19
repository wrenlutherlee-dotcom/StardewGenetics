using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>恢复日志对种质库意图的只读规范校验；不授权提交或补偿。</summary>
internal static class HostGeneBankIntentValidation
{
    private static bool Text(string? value)=>!string.IsNullOrWhiteSpace(value);

    private static bool PlayerAddress(InventoryAddress? address)
    {
        if(address==null||address.AdapterId!=HostGeneBank.AdapterId||address.ContainerId==null||
            !address.ContainerId.StartsWith("player:",StringComparison.Ordinal))return false;
        var id=address.ContainerId["player:".Length..];
        if(!long.TryParse(id,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out long parsed)||
            parsed.ToString(CultureInfo.InvariantCulture)!=id)return false;
        if(string.IsNullOrWhiteSpace(address.SlotId)||address.SlotId=="cursor")return false;
        return int.TryParse(address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int slot)&&
            slot>=0&&slot.ToString(CultureInfo.InvariantCulture)==address.SlotId;
    }

    private static bool BankChange(InventorySlotChange? change,string recordId,bool allowRemoved,
        bool allowPartial,bool allowAdded,out string error)
    {
        error="invalid";
        if(change==null||change.Address==null||change.OutputQuality!=null||change.OutputFlowerColor!=null||
            !HostGeneBankAddress.TryParse(change.Address,out var addressId)||addressId!=recordId||
            (change.Before!=null&&(change.Before.Address!=change.Address||
                change.Before.MaterialId!=recordId))||
            (change.After!=null&&(change.After.Address!=change.Address||
                change.After.MaterialId!=recordId)))
            return false;
        if(change.Before==null&&change.After!=null)return allowAdded;
        if(change.Before!=null&&change.After==null)return allowRemoved;
        return change.Before!=null&&change.After!=null&&allowPartial;
    }

    private static bool ValidTime(StardewGenetics.Core.History.GeneticTime? time)=>
        time!=null&&!string.IsNullOrWhiteSpace(time.ClockId)&&time.Tick>=0;

    internal static bool IsGeneBankInventoryOnly(JointInventoryIntent? intent)
    {
        if(intent?.Core?.Events is not {Count:1} events||events[0] is not { } evt||
            intent.Inventory is not { } plan||plan.Changes==null)return false;
        if(evt.Type is not ("core.gene_bank.deposit" or "core.gene_bank.withdraw" or "core.gene_bank.merge"))
            return false;
        if(plan.AdapterId!=HostGeneBank.AdapterId||plan.TransactionId!=intent.Core.Id||
            string.IsNullOrWhiteSpace(evt.Payload)||string.IsNullOrWhiteSpace(evt.SubjectId))return false;
        HostGeneBankEventPayload? payload;
        try{payload=JsonSerializer.Deserialize<HostGeneBankEventPayload>(evt.Payload);}
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        if(payload==null||payload.Plan==null||!Text(payload.RulesRevision)||!ValidTime(payload.Time)||
            payload.MaximumStack<=0||payload.Quantity<=0||payload.SourceQuantity<=0||
            !Text(payload.RecordId)||!Text(payload.MaterialId)||
            payload.Plan.TransactionId!=plan.TransactionId||payload.Plan.AdapterId!=plan.AdapterId||
            payload.Plan.ExpectedRevision!=plan.ExpectedRevision||
            payload.Plan.Changes==null||!payload.Plan.Changes.SequenceEqual(plan.Changes))return false;
        string kind=evt.Type["core.gene_bank.".Length..];
        return kind switch
        {
            "deposit"=>payload.Kind=="deposit"&&evt.SubjectId==payload.RecordId&&
                ValidateDeposit(payload,plan),
            "withdraw"=>payload.Kind=="withdraw"&&evt.SubjectId==payload.RecordId&&
                ValidateWithdraw(payload,plan),
            "merge"=>payload.Kind=="merge"&&evt.SubjectId==payload.RecordId&&
                ValidateMerge(payload,plan),
            _=>false
        };
    }

    private static bool ValidateDeposit(HostGeneBankEventPayload payload,GeneticInventoryPlan plan)
    {
        if(plan.Changes.Count!=2||!Text(payload.SourceMaterialId)||payload.SourceQuantity<=0||
            payload.Quantity<=0||payload.SourceQuantity<payload.Quantity||
            payload.MaximumStack<payload.Quantity||payload.TargetKind!="bank"||
            payload.TargetRecordId!=null||payload.TargetMaterialId!=null||
            payload.TargetBeforeQuantity!=null||payload.MixedFamilyId!=null||
            payload.RecordId!=payload.MaterialId)return false;
        var bank=plan.Changes.Where(change=>HostGeneBankAddress.IsCanonical(change?.Address)).ToArray();
        var player=plan.Changes.Where(change=>PlayerAddress(change?.Address)).ToArray();
        if(bank.Length!=1||player.Length!=1)return false;
        var bankChange=bank[0];var playerChange=player[0];
        bool whole=payload.SplitQuantity==null;
        if(whole)
        {
            if(payload.RecordId!=payload.SourceMaterialId||payload.OutputMaterialId!=null)return false;
        }
        else
        {
            if(payload.SplitQuantity!=payload.Quantity||payload.Quantity>=payload.SourceQuantity||
                payload.RecordId==payload.SourceMaterialId||payload.OutputMaterialId!=payload.RecordId)
                return false;
        }
        if(payload.RecordId!=bankChange.Address.SlotId)return false;
        if(!BankChange(bankChange,payload.RecordId,allowRemoved:false,allowPartial:false,allowAdded:true,out _))
            return false;
        if(bankChange.Before!=null||bankChange.After==null||bankChange.After.Quantity!=payload.Quantity)
            return false;
        if(playerChange.Before==null||playerChange.Before.Address!=playerChange.Address||
            playerChange.Before.MaterialId!=payload.SourceMaterialId||
            playerChange.Before.Quantity!=payload.SourceQuantity)return false;
        if(whole)
            return playerChange.After==null;
        return playerChange.After!=null&&playerChange.After.Address==playerChange.Address&&
            playerChange.After.MaterialId==payload.SourceMaterialId&&
            playerChange.After.Quantity==payload.SourceQuantity-payload.Quantity;
    }

    private static bool ValidateWithdraw(HostGeneBankEventPayload payload,GeneticInventoryPlan plan)
    {
        if(payload.TargetKind=="split")return ValidateSplitWithdraw(payload,plan);
        if(plan.Changes.Count!=2||!Text(payload.SourceMaterialId)||payload.SourceQuantity<=0||
            payload.Quantity<=0||payload.SourceQuantity<payload.Quantity||
            payload.RecordId!=payload.MaterialId||payload.RecordId!=payload.SourceMaterialId||
            payload.TargetRecordId!=null||payload.OutputMaterialId!=null&&!Text(payload.OutputMaterialId))
            return false;
        if(payload.SplitQuantity!=null&&
            (payload.SplitQuantity!=payload.Quantity||payload.Quantity>=payload.SourceQuantity))return false;
        if(payload.SplitQuantity==null&&payload.Quantity!=payload.SourceQuantity)return false;
        if(payload.MaximumStack<payload.Quantity)return false;
        var bank=plan.Changes.Where(change=>HostGeneBankAddress.IsCanonical(change?.Address)).ToArray();
        var player=plan.Changes.Where(change=>PlayerAddress(change?.Address)).ToArray();
        if(bank.Length!=1||player.Length!=1)return false;
        var bankChange=bank[0];var playerChange=player[0];
        if(bankChange.Address.SlotId!=payload.RecordId||
            !BankChange(bankChange,payload.RecordId,allowRemoved:true,allowPartial:true,allowAdded:false,out _)||
            bankChange.Before==null||bankChange.Before.Quantity!=payload.SourceQuantity)return false;
        bool whole=payload.Quantity==payload.SourceQuantity;
        if(whole)
        {
            if(bankChange.After!=null||payload.SplitQuantity!=null)return false;
        }
        else
        {
            if(bankChange.After==null||bankChange.After.Quantity!=payload.SourceQuantity-payload.Quantity||
                payload.SplitQuantity!=payload.Quantity)return false;
        }
        if(playerChange.Before==null)
        {
            if(payload.TargetKind!="empty"||payload.TargetMaterialId!=null||
                payload.TargetBeforeQuantity!=null||playerChange.After==null||
                playerChange.After.Address!=playerChange.Address||
                playerChange.After.Quantity!=payload.Quantity)return false;
            if(whole)
                return payload.OutputMaterialId==null&&playerChange.After.MaterialId==payload.RecordId;
            return payload.OutputMaterialId!=null&&payload.OutputMaterialId!=payload.RecordId&&
                playerChange.After.MaterialId==payload.OutputMaterialId;
        }
        if(payload.TargetKind!="merge"||!Text(payload.TargetMaterialId)||
            payload.TargetBeforeQuantity is not int targetQuantity||targetQuantity<=0||
            payload.TargetMaterialId==payload.RecordId||playerChange.Before.Address!=playerChange.Address||
            playerChange.Before.MaterialId!=payload.TargetMaterialId||
            playerChange.Before.Quantity!=targetQuantity)return false;
        if(playerChange.After==null||playerChange.After.Address!=playerChange.Address||
            !Text(payload.OutputMaterialId)||playerChange.After.MaterialId!=payload.OutputMaterialId||
            payload.OutputMaterialId==payload.RecordId||payload.OutputMaterialId==payload.TargetMaterialId||
            playerChange.After.Quantity!=targetQuantity+payload.Quantity||
            payload.MaximumStack<playerChange.After.Quantity)return false;
        return true;
    }

    private static bool ValidateSplitWithdraw(HostGeneBankEventPayload payload,GeneticInventoryPlan plan)
    {
        if(plan.Changes==null||plan.Changes.Count<3||!Text(payload.SourceMaterialId)||
            payload.SourceQuantity<=0||payload.Quantity<=0||payload.SourceQuantity<payload.Quantity||
            payload.RecordId!=payload.MaterialId||payload.RecordId!=payload.SourceMaterialId||
            payload.TargetRecordId!=null||payload.MaximumStack<=0||!Text(payload.OutputMaterialId)||
            !Text(payload.TargetMaterialId)||payload.TargetBeforeQuantity is not int targetBefore||
            targetBefore<=0||payload.TargetMaterialId==payload.RecordId||
            payload.OutputMaterialId==payload.TargetMaterialId||payload.MixedFamilyId!=null)return false;
        if(payload.SplitQuantity!=null&&
            (payload.SplitQuantity!=payload.Quantity||payload.Quantity>=payload.SourceQuantity))return false;
        if(payload.SplitQuantity==null&&payload.Quantity!=payload.SourceQuantity)return false;
        var bank=plan.Changes.Where(change=>HostGeneBankAddress.IsCanonical(change?.Address)).ToArray();
        var player=plan.Changes.Where(change=>PlayerAddress(change?.Address)).ToArray();
        if(bank.Length!=1||player.Length<2||player.Length>64||
            bank.Length+player.Length!=plan.Changes.Count)return false;
        var bankChange=bank[0];
        if(bankChange.Address.SlotId!=payload.RecordId||
            !BankChange(bankChange,payload.RecordId,allowRemoved:true,allowPartial:true,allowAdded:false,out _)||
            bankChange.Before==null||bankChange.Before.Quantity!=payload.SourceQuantity)return false;
        bool whole=payload.Quantity==payload.SourceQuantity;
        if(whole)
        {
            if(bankChange.After!=null||payload.SplitQuantity!=null)return false;
        }
        else if(bankChange.After==null||bankChange.After.Quantity!=payload.SourceQuantity-payload.Quantity||
            payload.SplitQuantity!=payload.Quantity)return false;
        var addresses=new HashSet<InventoryAddress>();
        long transferred=0;
        int mergeCount=0,emptyCount=0;
        bool firstTargetFound=false,outputFound=false;
        foreach(var change in player)
        {
            if(change==null||change.Address==null||!PlayerAddress(change.Address)||
                !addresses.Add(change.Address)||change.OutputQuality!=null||change.OutputFlowerColor!=null)
                return false;
            if(change.Before==null)
            {
                if(change.After==null||change.After.Address!=change.Address||
                    !Text(change.After.MaterialId)||change.After.Quantity<=0||
                    change.After.Quantity>payload.MaximumStack)return false;
                transferred+=change.After.Quantity;
                emptyCount++;
                if(emptyCount>1)return false;
                if(change.After.MaterialId==payload.OutputMaterialId)outputFound=true;
                continue;
            }
            if(change.After==null||change.Before.Address!=change.Address||
                change.After.Address!=change.Address||!Text(change.Before.MaterialId)||
                !Text(change.After.MaterialId)||change.Before.MaterialId==change.After.MaterialId||
                change.Before.Quantity<=0||change.After.Quantity<=change.Before.Quantity||
                change.After.Quantity>payload.MaximumStack)return false;
            if(change.Before.MaterialId==payload.TargetMaterialId&&
                change.Before.Quantity==targetBefore)firstTargetFound=true;
            if(change.After.MaterialId==payload.OutputMaterialId)outputFound=true;
            transferred+=change.After.Quantity-change.Before.Quantity;
            mergeCount++;
        }
        return mergeCount>=1&&firstTargetFound&&outputFound&&transferred==payload.Quantity;
    }

    private static bool ValidateMerge(HostGeneBankEventPayload payload,GeneticInventoryPlan plan)
    {
        if(plan.Changes.Count!=3||!Text(payload.SourceMaterialId)||!Text(payload.TargetRecordId)||
            !Text(payload.TargetMaterialId)||payload.SourceQuantity<=0||
            payload.TargetBeforeQuantity is not int targetQuantity||targetQuantity<=0||
            payload.Quantity!=payload.SourceQuantity+targetQuantity||
            payload.SplitQuantity!=null||payload.MaximumStack<payload.Quantity||
            payload.TargetKind!="bank"||payload.RecordId!=payload.MaterialId||
            payload.OutputMaterialId!=payload.RecordId||payload.TargetRecordId!=payload.TargetMaterialId||
            payload.SourceMaterialId==payload.TargetMaterialId||payload.RecordId==payload.SourceMaterialId||
            payload.RecordId==payload.TargetMaterialId)return false;
        var sourceChange=plan.Changes[0];var targetChange=plan.Changes[1];var outputChange=plan.Changes[2];
        if(sourceChange?.Address==null||targetChange?.Address==null||outputChange?.Address==null)return false;
        if(!HostGeneBankAddress.TryParse(sourceChange.Address,out var sourceId)||sourceId!=payload.SourceMaterialId||
            !HostGeneBankAddress.TryParse(targetChange.Address,out var targetId)||targetId!=payload.TargetMaterialId||
            !HostGeneBankAddress.TryParse(outputChange.Address,out var outputId)||outputId!=payload.RecordId)
            return false;
        if(sourceChange.Before==null||sourceChange.Before.Address!=sourceChange.Address||
            sourceChange.Before.MaterialId!=payload.SourceMaterialId||
            sourceChange.Before.Quantity!=payload.SourceQuantity||sourceChange.After!=null||
            sourceChange.OutputQuality!=null||sourceChange.OutputFlowerColor!=null)return false;
        if(targetChange.Before==null||targetChange.Before.Address!=targetChange.Address||
            targetChange.Before.MaterialId!=payload.TargetMaterialId||
            targetChange.Before.Quantity!=targetQuantity||targetChange.After!=null||
            targetChange.OutputQuality!=null||targetChange.OutputFlowerColor!=null)return false;
        if(outputChange.Before!=null||outputChange.After==null||
            outputChange.After.Address!=outputChange.Address||
            outputChange.After.MaterialId!=payload.RecordId||
            outputChange.After.Quantity!=payload.Quantity||
            outputChange.OutputQuality!=null||outputChange.OutputFlowerColor!=null)return false;
        return true;
    }

    private const string ProtectionPrefix="core.gene_bank.protection:";
    private const string ProtectionEventType="core.gene_bank.protection";

    private static bool ProtectionPayload(string payload,out string? recordId)
    {
        recordId=null;
        try
        {
            using var document=JsonDocument.Parse(payload);
            var root=document.RootElement;
            if(root.ValueKind!=JsonValueKind.Object)return false;
            var values=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
            foreach(var property in root.EnumerateObject())
                if(!values.TryAdd(property.Name,property.Value))return false;
            if(values.Count!=6||!values.ContainsKey("kind")||!values.ContainsKey("rulesRevision")||
                !values.ContainsKey("recordId")||!values.ContainsKey("previous")||
                !values.ContainsKey("next")||!values.ContainsKey("bankRevision"))return false;
            var kind=values["kind"];
            var rulesRevision=values["rulesRevision"];
            var record=values["recordId"];
            var previous=values["previous"];
            var next=values["next"];
            var bankRevision=values["bankRevision"];
            if(kind.ValueKind!=JsonValueKind.String||kind.GetString()!="protection"||
                rulesRevision.ValueKind!=JsonValueKind.String||
                string.IsNullOrWhiteSpace(rulesRevision.GetString())||
                record.ValueKind!=JsonValueKind.String||
                record.GetString() is not { } recordValue||!HostGeneBank.ValidIdentifier(recordValue)||
                previous.ValueKind is not (JsonValueKind.True or JsonValueKind.False)||
                next.ValueKind is not (JsonValueKind.True or JsonValueKind.False)||
                previous.GetBoolean()==next.GetBoolean()||
                bankRevision.ValueKind!=JsonValueKind.Number||
                !bankRevision.TryGetInt64(out long bankRevisionValue)||bankRevisionValue<=0||
                bankRevision.GetRawText()!=bankRevisionValue.ToString(CultureInfo.InvariantCulture))
                return false;
            recordId=recordValue;
            return true;
        }
        catch(JsonException){return false;}
        catch(InvalidOperationException){return false;}
    }

    /// <summary>校验仅修改种质库保护状态的核心事务回执，包括载荷、事件契约与指纹。</summary>
    internal static bool IsProtectionReceipt(TransactionReceipt? receipt,out string? error)
    {
        error=null;
        if(receipt==null||receipt.Events==null||receipt.Events.Count!=1||receipt.Id==null||
            !receipt.Id.StartsWith(ProtectionPrefix,StringComparison.Ordinal))
            return false;
        const string invalid="host.bank.invalid_protection_event";
        if(string.IsNullOrWhiteSpace(receipt.Id[ProtectionPrefix.Length..])||
            string.IsNullOrWhiteSpace(receipt.Fingerprint)||receipt.Revision<=0)
        {
            error=invalid;
            return false;
        }
        var evt=receipt.Events[0];
        if(evt==null||evt.Type!=ProtectionEventType||string.IsNullOrWhiteSpace(evt.SubjectId)||
            string.IsNullOrWhiteSpace(evt.Payload))
        {
            error=invalid;
            return false;
        }
        if(evt.TransactionId!=receipt.Id||evt.Index!=0||evt.Revision!=receipt.Revision||
            !ProtectionPayload(evt.Payload,out var recordId)||recordId==null||evt.SubjectId!=recordId)
        {
            error=invalid;
            return false;
        }
        string expectedFingerprint=Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(receipt.Id+"|"+evt.Payload)));
        if(!string.Equals(receipt.Fingerprint,expectedFingerprint,StringComparison.Ordinal))
        {
            error=invalid;
            return false;
        }
        return true;
    }
}
