using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>B4 传统育种与实验植株的权威持久化命名空间、地址与稳定常量；不依赖游戏类型。</summary>
internal static class HostBreeding
{
    internal const string OwnerId="StardewGenetics.Host";
    internal const string ExtensionKey="breeding-v1";
    internal const int ExtensionVersion=1;
    internal const string AdapterId="stardew.inventory";
    internal const string ContainerId="breeding";
    internal const string SeedlingRole="seedling";
    internal const string NurseryRuleId="host.breeding.nursery";
    internal const int MaximumPayloadLength=4_000_000;
    internal const int MaximumBatches=64;
    internal const int MaximumHistoryBatches=8;
    internal const int MaximumAttemptsPerBatch=100;
    internal const int MaximumAgeDays=36500;
    internal const int MaximumFee=1_000_000;
    internal const int MaximumDurationDays=30;
    internal const int MaximumTransplantReductionDays=7;
    internal const int DefaultOutputStackLimit=999;
    internal const string TransplantDaysKey="StardewGenetics.Host/transplant-days";
    internal const string TransplantUsedKey="StardewGenetics.Host/transplant-used";

    internal static bool ValidIdentifier(string? value)=>HostGeneBank.ValidIdentifier(value);
    internal static bool ValidDay(long day)=>day>=0&&day<=long.MaxValue/10000L;
    internal static bool ValidAttemptCount(int attempts)=>attempts>=1&&attempts<=MaximumAttemptsPerBatch;
}

internal static class HostBreedingAddress
{
    internal static InventoryAddress Create(string materialId)
    {
        if(!HostBreeding.ValidIdentifier(materialId))
            throw new ArgumentException("Invalid breeding slot identifier.",nameof(materialId));
        return new(HostBreeding.AdapterId,HostBreeding.ContainerId,materialId);
    }

    internal static bool TryParse(InventoryAddress? address,out string materialId)
    {
        materialId=string.Empty;
        if(address==null||address.AdapterId!=HostBreeding.AdapterId||
            address.ContainerId!=HostBreeding.ContainerId||
            !HostBreeding.ValidIdentifier(address.SlotId))return false;
        materialId=address.SlotId;
        return true;
    }

    internal static bool IsCanonical(InventoryAddress? address)=>TryParse(address,out _);
}

/// <summary>已注册游戏映射的只读索引；用于确定实验植株、原版种子与物种映射，不创建游戏实体。</summary>
internal sealed class HostBreedingBindingIndex
{
    private readonly IReadOnlyList<SpeciesBinding> all;
    private readonly HashSet<string> sexualSpecies;
    private readonly Dictionary<string,string> seedlingItems=new(StringComparer.Ordinal);
    private readonly Dictionary<string,string> seedlingPlants=new(StringComparer.Ordinal);
    private readonly Dictionary<string,string> canonicalSeeds=new(StringComparer.Ordinal);
    private readonly HashSet<string> seedlingObjectIds=new(StringComparer.Ordinal);

    internal HostBreedingBindingIndex(SpeciesBindings bindings,IEnumerable<SpeciesBinding> bindingsList,
        IEnumerable<ReproductionDefinition> rules)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        all=(bindingsList??Array.Empty<SpeciesBinding>()).Where(item=>item!=null).ToArray();
        sexualSpecies=new HashSet<string>(
            (rules??Array.Empty<ReproductionDefinition>())
                .Where(rule=>rule!=null&&rule.Mode is ReproductionMode.SelfFertilization or ReproductionMode.CrossFertilization)
                .Select(rule=>rule.SpeciesId),StringComparer.Ordinal);
        foreach(var binding in all.Where(item=>item.AdapterId=="stardew"&&item.CarrierDefinitionId==null))
        {
            if(binding.Role==HostBreeding.SeedlingRole&&
                !string.IsNullOrWhiteSpace(binding.SpeciesId)&&HostBreeding.ValidIdentifier(binding.ObjectId))
                seedlingObjectIds.Add(binding.ObjectId);
        }
        foreach(var group in all.Where(item=>item.AdapterId=="stardew"&&item.CarrierDefinitionId==null&&
            item.Role==HostBreeding.SeedlingRole&&!string.IsNullOrWhiteSpace(item.SpeciesId)&&
            HostBreeding.ValidIdentifier(item.ObjectId))
            .GroupBy(item=>item.SpeciesId,StringComparer.Ordinal))
        {
            var objects=group.Select(item=>item.ObjectId).Distinct(StringComparer.Ordinal).ToArray();
            if(objects.Length!=1)continue;
            string itemId=objects[0];
            if(!itemId.StartsWith("(O)",StringComparison.Ordinal))continue;
            string unqualified=itemId["(O)".Length..];
            var plant=all.Where(item=>item.AdapterId=="stardew"&&item.CarrierDefinitionId==null&&
                item.SpeciesId==group.Key&&item.Role==MaterialRoles.Plant&&item.ObjectId==unqualified)
                .Select(item=>item.ObjectId).Distinct(StringComparer.Ordinal).ToArray();
            if(plant.Length!=1)continue;
            seedlingItems[group.Key]=itemId;
            seedlingPlants[group.Key]=plant[0];
        }
        foreach(var group in all.Where(item=>item.AdapterId=="stardew"&&item.CarrierDefinitionId==null&&
            item.Role==MaterialRoles.Seed&&!string.IsNullOrWhiteSpace(item.SpeciesId))
            .GroupBy(item=>item.SpeciesId,StringComparer.Ordinal))
        {
            var seeds=group.Select(item=>item.ObjectId).Distinct(StringComparer.Ordinal)
                .Where(id=>!seedlingObjectIds.Contains(id)).ToArray();
            if(seeds.Length==1)canonicalSeeds[group.Key]=seeds[0];
        }
    }

    internal string? SeedlingItemId(string species)=>seedlingItems.GetValueOrDefault(species);
    internal string? SeedlingPlantObjectId(string species)=>seedlingPlants.GetValueOrDefault(species);
    internal string? CanonicalSeedItemId(string species)=>canonicalSeeds.GetValueOrDefault(species);
    internal bool IsSeedlingItem(string? qualifiedItemId)=>qualifiedItemId!=null&&seedlingObjectIds.Contains(qualifiedItemId);

    internal bool SupportsExperimentalPlant(string species)=>
        !string.IsNullOrWhiteSpace(species)&&sexualSpecies.Contains(species)&&
        seedlingItems.ContainsKey(species)&&seedlingPlants.ContainsKey(species)&&
        canonicalSeeds.ContainsKey(species);

    internal bool HasSexualRule(string species)=>sexualSpecies.Contains(species);

    internal string? UniqueSpeciesForItem(string? qualifiedItemId)
    {
        if(string.IsNullOrWhiteSpace(qualifiedItemId))return null;
        var species=all.Where(item=>item.AdapterId=="stardew"&&item.ObjectId==qualifiedItemId&&
                item.CarrierDefinitionId==null&&
                item.Role is MaterialRoles.Seed or MaterialRoles.Harvest or MaterialRoles.Item or HostBreeding.SeedlingRole)
            .Select(item=>item.SpeciesId).Distinct(StringComparer.Ordinal).ToArray();
        return species.Length==1?species[0]:null;
    }

    internal string? PlantSpecies(string? plantObjectId)
    {
        if(string.IsNullOrWhiteSpace(plantObjectId))return null;
        var species=all.Where(item=>item.AdapterId=="stardew"&&item.ObjectId==plantObjectId&&
                item.Role==MaterialRoles.Plant&&item.CarrierDefinitionId==null)
            .Select(item=>item.SpeciesId).Distinct(StringComparer.Ordinal).ToArray();
        return species.Length==1?species[0]:null;
    }

    internal bool HasHarvestRole(string qualifiedItemId,string species)=>
        all.Any(item=>item.AdapterId=="stardew"&&item.ObjectId==qualifiedItemId&&
            item.Role==MaterialRoles.Harvest&&item.CarrierDefinitionId==null&&item.SpeciesId==species);

    internal bool HasSeedRole(string qualifiedItemId,string? species=null)=>
        all.Any(item=>item.AdapterId=="stardew"&&item.ObjectId==qualifiedItemId&&
            item.Role==MaterialRoles.Seed&&item.CarrierDefinitionId==null&&
            (species==null||item.SpeciesId==species));
}

internal enum HostBreedingBatchKind { Self, Cross, Nursery }

internal enum HostBreedingPersistedStatus { InProgress, Claimed, Failed }

internal sealed record HostBreedingParentState(int Index,string MaterialId,HostGeneBankTemplate Template);
internal sealed record HostBreedingAttemptState(int Index,string Status,string? FusionStatus,bool? Viable,bool? Fertile,
    int? Ploidy,string? OutputMaterialId);
internal sealed record HostBreedingOutputState(int Index,int AttemptIndex,string MaterialId,HostGeneBankTemplate Template,
    bool Claimed=false);

internal sealed record HostBreedingBatchState(string BatchId,HostBreedingBatchKind Kind,string SpeciesId,string RuleId,
    HostBreedingPersistedStatus Status,long SubmittedDay,long ReadyDay,int Attempts,
    IReadOnlyList<HostBreedingParentState> Parents,IReadOnlyList<HostBreedingAttemptState> AttemptsList,
    IReadOnlyList<HostBreedingOutputState> Outputs,bool ParentsConsumed=false);

internal sealed class HostBreedingState
{
    internal static readonly HostBreedingState Empty=new(Array.Empty<HostBreedingBatchState>());
    private readonly HostBreedingBatchState[] batches;
    private readonly Dictionary<string,HostBreedingBatchState> byId;

    internal HostBreedingState(IEnumerable<HostBreedingBatchState> source)
    {
        batches=(source??Array.Empty<HostBreedingBatchState>()).Where(item=>item!=null)
            .OrderBy(item=>item.BatchId,StringComparer.Ordinal).ToArray();
        byId=new(StringComparer.Ordinal);
        foreach(var batch in batches)byId.TryAdd(batch.BatchId,batch);
    }

    internal IReadOnlyList<HostBreedingBatchState> Batches=>batches;
    internal HostBreedingBatchState? Find(string? batchId)=>
        batchId!=null&&byId.TryGetValue(batchId,out var batch)?batch:null;
    internal HostBreedingState With(IEnumerable<HostBreedingBatchState> source)=>new(source);
    internal IEnumerable<HostBreedingBatchState> Active=>batches.Where(item=>item.Status==HostBreedingPersistedStatus.InProgress);
}

internal static class HostBreedingStateCodec
{
    private static readonly JsonSerializerOptions Options=new()
    {
        WriteIndented=false,
        PropertyNameCaseInsensitive=false,
        Converters={new JsonStringEnumConverter()}
    };

    private sealed class TemplateDto
    {
        public string QualifiedItemId {get;set;}="";
        public int Quality {get;set;}
        public HostGeneBankColor? Color {get;set;}
        public List<KeyValuePair<string,string>>? ModData {get;set;}
    }

    private sealed class ParentDto
    {
        public int Index {get;set;}
        public string MaterialId {get;set;}="";
        public TemplateDto? Template {get;set;}
    }

    private sealed class AttemptDto
    {
        public int Index {get;set;}
        public string Status {get;set;}="";
        public string? FusionStatus {get;set;}
        public bool? Viable {get;set;}
        public bool? Fertile {get;set;}
        public int? Ploidy {get;set;}
        public string? OutputMaterialId {get;set;}
    }

    private sealed class OutputDto
    {
        public int Index {get;set;}
        public int AttemptIndex {get;set;}
        public string MaterialId {get;set;}="";
        public TemplateDto? Template {get;set;}
        public bool Claimed {get;set;}
    }

    private sealed class BatchDto
    {
        public string BatchId {get;set;}="";
        public HostBreedingBatchKind Kind {get;set;}
        public string SpeciesId {get;set;}="";
        public string RuleId {get;set;}="";
        public HostBreedingPersistedStatus Status {get;set;}
        public long SubmittedDay {get;set;}
        public long ReadyDay {get;set;}
        public int Attempts {get;set;}
        public List<ParentDto>? Parents {get;set;}
        public List<AttemptDto>? AttemptResults {get;set;}
        public List<OutputDto>? Outputs {get;set;}
        public bool ParentsConsumed {get;set;}
    }

    private sealed class PayloadDto
    {
        public int Version {get;set;}
        public List<BatchDto>? Batches {get;set;}
    }

    private static TemplateDto ToDto(HostGeneBankTemplate template)=>new()
    {
        QualifiedItemId=template.QualifiedItemId,
        Quality=template.Quality,
        Color=template.Color,
        ModData=template.ModData.Select(pair=>new KeyValuePair<string,string>(pair.Key,pair.Value)).ToList()
    };

    private static HostGeneBankTemplate? FromDto(TemplateDto? dto)
    {
        if(dto==null)return null;
        return new HostGeneBankTemplate(dto.QualifiedItemId,dto.Quality,dto.Color,dto.ModData);
    }

    internal static string Encode(HostBreedingState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if(!TryValidate(state,out var error))throw new InvalidOperationException(error);
        var payload=new PayloadDto
        {
            Version=HostBreeding.ExtensionVersion,
            Batches=state.Batches.Select(batch=>new BatchDto
            {
                BatchId=batch.BatchId,
                Kind=batch.Kind,
                SpeciesId=batch.SpeciesId,
                RuleId=batch.RuleId,
                Status=batch.Status,
                SubmittedDay=batch.SubmittedDay,
                ReadyDay=batch.ReadyDay,
                Attempts=batch.Attempts,
                Parents=batch.Parents.Select(parent=>new ParentDto
                {
                    Index=parent.Index,
                    MaterialId=parent.MaterialId,
                    Template=ToDto(parent.Template)
                }).ToList(),
                AttemptResults=batch.AttemptsList.Select(attempt=>new AttemptDto
                {
                    Index=attempt.Index,
                    Status=attempt.Status,
                    FusionStatus=attempt.FusionStatus,
                    Viable=attempt.Viable,
                    Fertile=attempt.Fertile,
                    Ploidy=attempt.Ploidy,
                    OutputMaterialId=attempt.OutputMaterialId
                }).ToList(),
                Outputs=batch.Outputs.Select(output=>new OutputDto
                {
                    Index=output.Index,
                    AttemptIndex=output.AttemptIndex,
                    MaterialId=output.MaterialId,
                    Template=ToDto(output.Template),
                    Claimed=output.Claimed
                }).ToList(),
                ParentsConsumed=batch.ParentsConsumed
            }).ToList()
        };
        return JsonSerializer.Serialize(payload,Options);
    }

    internal static bool TryDecode(string? payload,out HostBreedingState? state,out string? error)
    {
        state=null;
        error=null;
        if(string.IsNullOrWhiteSpace(payload)||payload.Length>HostBreeding.MaximumPayloadLength)
        {
            error="host.breeding.payload_invalid";
            return false;
        }
        PayloadDto? dto;
        try{dto=JsonSerializer.Deserialize<PayloadDto>(payload,Options);}
        catch(JsonException){error="host.breeding.payload_invalid";return false;}
        catch(NotSupportedException){error="host.breeding.payload_invalid";return false;}
        catch(ArgumentException){error="host.breeding.payload_invalid";return false;}
        if(dto==null||dto.Version!=HostBreeding.ExtensionVersion||dto.Batches==null)
        {
            error="host.breeding.payload_invalid";
            return false;
        }
        if(dto.Batches.Count>HostBreeding.MaximumBatches)
        {
            error="host.breeding.too_many_batches";
            return false;
        }
        var batches=new List<HostBreedingBatchState>(dto.Batches.Count);
        foreach(var batch in dto.Batches)
        {
            if(batch==null||batch.Parents==null||batch.AttemptResults==null||batch.Outputs==null||
                batch.Parents.Any(item=>item==null)||batch.AttemptResults.Any(item=>item==null)||
                batch.Outputs.Any(item=>item==null))
            {
                error="host.breeding.payload_invalid";
                return false;
            }
            var parents=new List<HostBreedingParentState>();
            foreach(var parent in batch.Parents)
            {
                var template=FromDto(parent.Template);
                if(template==null){error="host.breeding.payload_invalid";return false;}
                parents.Add(new HostBreedingParentState(parent.Index,parent.MaterialId,template));
            }
            var attempts=new List<HostBreedingAttemptState>();
            foreach(var attempt in batch.AttemptResults)
                attempts.Add(new HostBreedingAttemptState(attempt.Index,attempt.Status??string.Empty,
                    attempt.FusionStatus,attempt.Viable,attempt.Fertile,attempt.Ploidy,attempt.OutputMaterialId));
            var outputs=new List<HostBreedingOutputState>();
            foreach(var output in batch.Outputs)
            {
                var template=FromDto(output.Template);
                if(template==null){error="host.breeding.payload_invalid";return false;}
                outputs.Add(new HostBreedingOutputState(output.Index,output.AttemptIndex,output.MaterialId,template,
                    output.Claimed));
            }
            batches.Add(new HostBreedingBatchState(batch.BatchId,batch.Kind,batch.SpeciesId,batch.RuleId,
                batch.Status,batch.SubmittedDay,batch.ReadyDay,batch.Attempts,parents,attempts,outputs,
                batch.ParentsConsumed));
        }
        var candidate=new HostBreedingState(batches);
        if(!TryValidate(candidate,out error))return false;
        state=candidate;
        return true;
    }

    internal static bool TryValidate(HostBreedingState? state,out string? error)
    {
        error=null;
        if(state==null||state.Batches==null){error="host.breeding.payload_invalid";return false;}
        if(state.Batches.Count>HostBreeding.MaximumBatches){error="host.breeding.too_many_batches";return false;}
        var ids=new HashSet<string>(StringComparer.Ordinal);
        var activeSlotIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var batch in state.Batches)
        {
            if(batch==null||!HostBreeding.ValidIdentifier(batch.BatchId)||!ids.Add(batch.BatchId)||
                !Enum.IsDefined(typeof(HostBreedingBatchKind),batch.Kind)||
                !Enum.IsDefined(typeof(HostBreedingPersistedStatus),batch.Status)||
                !HostBreeding.ValidIdentifier(batch.SpeciesId)||!HostBreeding.ValidIdentifier(batch.RuleId)||
                !HostBreeding.ValidDay(batch.SubmittedDay)||!HostBreeding.ValidDay(batch.ReadyDay)||
                batch.ReadyDay<batch.SubmittedDay||batch.ReadyDay-batch.SubmittedDay>HostBreeding.MaximumDurationDays||
                !HostBreeding.ValidAttemptCount(batch.Attempts)||batch.Parents==null||
                batch.AttemptsList==null||batch.Outputs==null||
                batch.AttemptsList.Count!=batch.Attempts||batch.Parents.Count!=(batch.Kind==HostBreedingBatchKind.Nursery?0:
                    batch.Kind==HostBreedingBatchKind.Self?1:2)||
                (batch.Kind==HostBreedingBatchKind.Nursery&&(!batch.ParentsConsumed||
                    batch.RuleId!=HostBreeding.NurseryRuleId||batch.ReadyDay<=batch.SubmittedDay||
                    batch.Outputs.Count!=batch.Attempts)))
            {
                error="host.breeding.payload_invalid";
                return false;
            }
            for(int i=0;i<batch.Parents.Count;i++)
            {
                var parent=batch.Parents[i];
                if(parent.Index!=i||!HostBreeding.ValidIdentifier(parent.MaterialId)||parent.Template==null||
                    !parent.Template.Valid())
                {
                    error="host.breeding.payload_invalid";
                    return false;
                }
                if(batch.Status==HostBreedingPersistedStatus.InProgress&&!batch.ParentsConsumed&&
                    !activeSlotIds.Add(parent.MaterialId))
                {
                    error="host.breeding.payload_invalid";
                    return false;
                }
            }
            if(batch.Kind==HostBreedingBatchKind.Cross&&batch.Parents[0].MaterialId==batch.Parents[1].MaterialId)
            {
                error="host.breeding.payload_invalid";
                return false;
            }
            var attemptIndexes=new HashSet<int>();
            foreach(var attempt in batch.AttemptsList)
            {
                if(attempt==null||attempt.Index<0||attempt.Index>=batch.Attempts||!attemptIndexes.Add(attempt.Index)||
                    string.IsNullOrWhiteSpace(attempt.Status)||
                    (attempt.OutputMaterialId!=null&&!HostBreeding.ValidIdentifier(attempt.OutputMaterialId))||
                    (attempt.Ploidy!=null&&attempt.Ploidy<=0))
                {
                    error="host.breeding.payload_invalid";
                    return false;
                }
            }
            var outputAttempts=new HashSet<int>();
            var outputIds=new HashSet<string>(StringComparer.Ordinal);
            for(int i=0;i<batch.Outputs.Count;i++)
            {
                var output=batch.Outputs[i];
                if(output.Index!=i||!HostBreeding.ValidIdentifier(output.MaterialId)||
                    output.AttemptIndex<0||output.AttemptIndex>=batch.Attempts||
                    !outputAttempts.Add(output.AttemptIndex)||!outputIds.Add(output.MaterialId)||
                    output.Template==null||!output.Template.Valid())
                {
                    error="host.breeding.payload_invalid";
                    return false;
                }
                var attempt=batch.AttemptsList.SingleOrDefault(item=>item.Index==output.AttemptIndex);
                if(attempt==null||attempt.OutputMaterialId!=output.MaterialId)
                {
                    error="host.breeding.payload_invalid";
                    return false;
                }
                if(batch.Status==HostBreedingPersistedStatus.InProgress&&!output.Claimed&&
                    !activeSlotIds.Add(output.MaterialId))
                {
                    error="host.breeding.payload_invalid";
                    return false;
                }
            }
            foreach(var attempt in batch.AttemptsList)
            {
                if(attempt.OutputMaterialId!=null&&!outputIds.Contains(attempt.OutputMaterialId))
                {
                    error="host.breeding.payload_invalid";
                    return false;
                }
            }
        }
        return true;
    }

    internal static bool TryReadExtension(CoreSaveState? core,out HostBreedingState? state,out int revision,
        out string? error)
    {
        state=null;
        revision=0;
        error=null;
        if(core==null){error="host.breeding.unavailable";return false;}
        var entry=core.Extensions.Read(HostBreeding.OwnerId,HostBreeding.ExtensionKey);
        if(entry==null){state=HostBreedingState.Empty;return true;}
        if(entry.Version!=HostBreeding.ExtensionVersion||entry.Revision<=0)
        {
            error="host.breeding.extension_version";
            return false;
        }
        if(!TryDecode(entry.Payload,out var decoded,out error)||decoded==null)return false;
        state=decoded;
        revision=(int)Math.Min(entry.Revision,int.MaxValue);
        return true;
    }

    internal static bool TryWriteExtension(CoreSaveState? candidate,HostBreedingState state,int expectedRevision)
    {
        if(candidate==null||!TryValidate(state,out _)||expectedRevision<0)return false;
        try
        {
            return candidate.Extensions.TryWrite(HostBreeding.OwnerId,HostBreeding.ExtensionKey,
                HostBreeding.ExtensionVersion,Encode(state),expectedRevision);
        }
        catch(InvalidOperationException)
        {
            return false;
        }
    }
}

/// <summary>实验植株、亲本占用与育种产出同 Core 生命周期的联合不变量。</summary>
internal static class HostBreedingInvariant
{
    internal static bool Validate(HostBreedingState? state,CoreSaveState? core,
        HostBreedingBindingIndex? mappings,out string? error)
    {
        error=null;
        if(!HostBreedingStateCodec.TryValidate(state,out error)||state==null)return false;
        if(core==null||mappings==null)
        {
            error="host.breeding.unavailable";
            return false;
        }
        foreach(var batch in state.Active)
        {
            foreach(var parent in batch.Parents)
            {
                bool valid=batch.ParentsConsumed
                    ?ValidateConsumedParent(core,batch,parent.MaterialId,parent.Template,mappings,out error)
                    :ValidateMaterial(core,batch,parent.MaterialId,parent.Template,mappings,out error);
                if(!valid)return false;
            }
            foreach(var output in batch.Outputs.Where(output=>!output.Claimed))
                if(!ValidateOutput(core,batch,output.MaterialId,output.Template,mappings,out error))return false;
        }
        return true;
    }

    /// <summary>成功育种已消耗的亲本：保留遗传历史与家系记录，但必须处于已将投入个体消耗的终结生命周期状态。</summary>
    private static bool ValidateConsumedParent(CoreSaveState core,HostBreedingBatchState batch,string materialId,
        HostGeneBankTemplate template,HostBreedingBindingIndex mappings,out string? error)
    {
        error=null;
        var material=core.Lifecycle.Find(materialId);
        if(material==null||material.Record.MaterialId!=materialId||material.State!="core.consumed"||
            material.Quantity!=1||material.Record.Material.Kind!=GeneticMaterialKind.Individual)
        {
            error="host.breeding.parent_not_consumed";
            return false;
        }
        string? species=mappings.UniqueSpeciesForItem(template.QualifiedItemId);
        if(species!=batch.SpeciesId||material.Record.Material.Identity.SpeciesId!=batch.SpeciesId)
        {
            error="host.breeding.template_mapping";
            return false;
        }
        return true;
    }

    private static bool ValidateMaterial(CoreSaveState core,HostBreedingBatchState batch,string materialId,
        HostGeneBankTemplate template,HostBreedingBindingIndex mappings,out string? error)
    {
        error=null;
        var material=core.Lifecycle.Find(materialId);
        if(material==null||material.Record.MaterialId!=materialId||material.State!="core.active"||
            material.Quantity!=1||material.Record.Material.Kind!=GeneticMaterialKind.Individual)
        {
            error="host.breeding.material_invalid";
            return false;
        }
        string? species=mappings.UniqueSpeciesForItem(template.QualifiedItemId);
        if(species!=batch.SpeciesId||material.Record.Material.Identity.SpeciesId!=batch.SpeciesId)
        {
            error="host.breeding.template_mapping";
            return false;
        }
        return true;
    }

    private static bool ValidateOutput(CoreSaveState core,HostBreedingBatchState batch,string materialId,
        HostGeneBankTemplate template,HostBreedingBindingIndex mappings,out string? error)
    {
        error=null;
        var material=core.Lifecycle.Find(materialId);
        if(material==null||material.Record.MaterialId!=materialId||material.State!="core.active"||
            material.Quantity!=1||material.Record.Material.Kind!=GeneticMaterialKind.Individual||
            (batch.Kind!=HostBreedingBatchKind.Nursery&&material.Record.Lineage==null))
        {
            error="host.breeding.output_invalid";
            return false;
        }
        string? outputItem=batch.Kind==HostBreedingBatchKind.Nursery
            ?mappings.SeedlingItemId(batch.SpeciesId):mappings.CanonicalSeedItemId(batch.SpeciesId);
        if(outputItem!=template.QualifiedItemId||
            material.Record.Material.Identity.SpeciesId!=batch.SpeciesId)
        {
            error="host.breeding.template_mapping";
            return false;
        }
        return true;
    }
}

internal static class HostBreedingObservation
{
    internal static IReadOnlyList<ObservedInventorySlot> Build(string saveId,HostBreedingState? state,
        HostBreedingBindingIndex? mappings,SpeciesBindings? bindings)
    {
        if(state==null||mappings==null||bindings==null||string.IsNullOrWhiteSpace(saveId))
            return Array.Empty<ObservedInventorySlot>();
        var result=new List<ObservedInventorySlot>();
        foreach(var batch in state.Active)
        {
            if(!batch.ParentsConsumed)
                foreach(var parent in batch.Parents)
                    Add(result,saveId,parent.MaterialId,parent.Template,batch.SpeciesId);
            foreach(var output in batch.Outputs.Where(output=>!output.Claimed))
                Add(result,saveId,output.MaterialId,output.Template,batch.SpeciesId);
        }
        return result.AsReadOnly();
    }

    private static void Add(List<ObservedInventorySlot> result,string saveId,string materialId,
        HostGeneBankTemplate template,string speciesId)
    {
        string binding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,materialId));
        result.Add(new ObservedInventorySlot(HostBreedingAddress.Create(materialId),binding,1,
            SpeciesId:speciesId,Kind:GeneticMaterialKind.Individual,
            PhysicalFingerprint:template.Fingerprint(),RequireSpeciesMapping:true));
    }
}

/// <summary>供恢复日志只读验证的育种意图拒绝式检查；不授权提交或补偿。</summary>
internal static class HostBreedingIntentValidation
{
    private static bool Text(string? value)=>!string.IsNullOrWhiteSpace(value);

    internal static bool PlayerAddress(InventoryAddress? address)
    {
        if(address==null||address.AdapterId!=HostBreeding.AdapterId||address.ContainerId==null||
            !address.ContainerId.StartsWith("player:",StringComparison.Ordinal))return false;
        var id=address.ContainerId["player:".Length..];
        return long.TryParse(id,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out long parsed)&&
            parsed.ToString(CultureInfo.InvariantCulture)==id&&
            int.TryParse(address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int slot)&&slot>=0&&
            slot.ToString(CultureInfo.InvariantCulture)==address.SlotId;
    }

    internal static bool IsBreedingInventoryOnly(JointInventoryIntent? intent)
    {
        if(intent?.Core?.Events is not {Count:1} events||events[0] is not { } evt||
            intent.Inventory is not { } plan||plan.Changes==null||plan.Changes.Count==0)return false;
        if(evt.Type is not ("core.breeding.nursery" or "core.breeding.start" or "core.breeding.claim" or "core.breeding.uproot"))
            return false;
        if(plan.AdapterId!=HostBreeding.AdapterId||plan.TransactionId!=intent.Core.Id||
            !Text(evt.Payload)||!Text(evt.SubjectId))return false;
        try
        {
            using var doc=JsonDocument.Parse(evt.Payload);
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty("Plan",out _))return false;
            var payloadPlan=root.GetProperty("Plan").Deserialize<GeneticInventoryPlan>();
            if(payloadPlan==null||payloadPlan.TransactionId!=plan.TransactionId||
                payloadPlan.AdapterId!=plan.AdapterId||payloadPlan.ExpectedRevision!=plan.ExpectedRevision||
                payloadPlan.Changes==null||!payloadPlan.Changes.SequenceEqual(plan.Changes))return false;
            if(!Text(GetString(root,"RulesRevision"))||!Text(GetString(root,"SpeciesId")))return false;
            return evt.Type switch
            {
                "core.breeding.nursery"=>ValidateNursery(evt,root,plan),
                "core.breeding.start"=>ValidateStart(evt,root,plan),
                "core.breeding.claim"=>ValidateClaim(evt,root,plan),
                "core.breeding.uproot"=>ValidateUproot(evt,root,plan),
                _=>false
            };
        }
        catch(JsonException){return false;}
        catch(InvalidOperationException){return false;}
        catch(NotSupportedException){return false;}
    }

    private static bool ValidateNursery(GeneticEventDraft evt,JsonElement root,GeneticInventoryPlan plan)
    {
        if(evt.SubjectId!=GetString(root,"SourceMaterialId"))return false;
        int quantity=GetInt(root,"Quantity");
        int sourceQuantity=GetInt(root,"SourceQuantity");
        if(quantity<1||sourceQuantity<1)return false;
        int consumed;
        if(HasPolicyFields(root))
        {
            int? gold=GetOptionalInt(root,"GoldCost");
            int? baseGold=GetOptionalInt(root,"BaseGoldCost");
            int? material=GetOptionalInt(root,"MaterialConsumption");
            int? baseMaterial=GetOptionalInt(root,"BaseMaterialConsumption");
            int? output=GetOptionalInt(root,"OutputQuantity");
            int? baseOutput=GetOptionalInt(root,"BaseOutputQuantity");
            int moneyBefore=GetInt(root,"MoneyBefore");
            int moneyAfter=GetInt(root,"MoneyAfter");
            int feePerItem=GetInt(root,"FeePerItem");
            if(gold==null||baseGold==null||material==null||baseMaterial==null||output==null||baseOutput==null||
                gold<0||baseGold<0||material<0||baseMaterial<1||output<1||baseOutput<1||
                feePerItem<0||moneyBefore<0||moneyAfter<0||moneyAfter>moneyBefore||
                moneyBefore-moneyAfter!=gold.Value||output.Value!=quantity||
                material.Value>sourceQuantity)return false;
            consumed=material.Value;
        }
        else
        {
            // 旧日志兼容：无策略字段时保持育苗 1:1 消耗与产出语义。
            consumed=quantity;
            if(sourceQuantity<quantity)return false;
        }
        // Old journals delivered directly to player slots; new nursery jobs stage one unit per virtual slot.
        string? batchId=GetString(root,"BatchId");
        if(!string.IsNullOrEmpty(batchId))
        {
            if(!HostBreeding.ValidIdentifier(batchId)||GetString(root,"RuleId")!=HostBreeding.NurseryRuleId||
                GetInt(root,"Attempts")!=quantity||!HostBreeding.ValidAttemptCount(quantity)||
                plan.Changes.Count!=quantity+(consumed>0?1:0))return false;
            var outputs=new HashSet<string>(StringComparer.Ordinal);
            int sourceChangesCount=0;
            foreach(var change in plan.Changes)
            {
                if(change==null||change.OutputQuality!=null||change.OutputFlowerColor!=null)return false;
                if(HostBreedingAddress.TryParse(change.Address,out string outputId))
                {
                    if(change.Before!=null||change.After==null||change.After.Address!=change.Address||
                        change.After.MaterialId!=outputId||change.After.Quantity!=1||outputId==evt.SubjectId||
                        !outputs.Add(outputId))return false;
                    continue;
                }
                if(!PlayerAddress(change.Address)||consumed<=0||++sourceChangesCount!=1||
                    change.Before==null||change.Before.Address!=change.Address||
                    change.Before.MaterialId!=evt.SubjectId||change.Before.Quantity!=sourceQuantity)return false;
                if(consumed==sourceQuantity)
                {
                    if(change.After!=null)return false;
                }
                else if(change.After==null||change.After.Address!=change.Address||
                    change.After.MaterialId!=evt.SubjectId||change.After.Quantity!=sourceQuantity-consumed)return false;
            }
            return outputs.Count==quantity&&sourceChangesCount==(consumed>0?1:0);
        }
        var playerChanges=plan.Changes.Where(change=>PlayerAddress(change?.Address)).ToArray();
        if(playerChanges.Length!=plan.Changes.Count)return false;
        var sourceChanges=playerChanges.Where(change=>change.Before!=null&&
            change.Before.MaterialId==evt.SubjectId).ToArray();
        if(consumed==0)
        {
            if(sourceChanges.Length!=0)return false;
        }
        else
        {
            if(sourceChanges.Length!=1)return false;
            var source=sourceChanges[0];
            if(source.Before==null||source.Before.Address!=source.Address||
                source.Before.MaterialId!=evt.SubjectId||
                source.Before.Quantity!=sourceQuantity)return false;
            if(consumed>sourceQuantity)return false;
            if(source.After!=null)
            {
                if(consumed<sourceQuantity)
                {
                    if(source.After.Address!=source.Address||
                        source.After.MaterialId!=source.Before.MaterialId||
                        source.After.Quantity!=sourceQuantity-consumed)return false;
                }
                else
                {
                    // 完全消耗释放的来源槽可在同一事务内改写为育苗产物，产物合法性由下方统一校验。
                    if(source.After.Address!=source.Address||!Text(source.After.MaterialId)||
                        source.After.MaterialId==evt.SubjectId||
                        source.OutputQuality!=null||source.OutputFlowerColor!=null)return false;
                }
            }
            else if(sourceQuantity!=consumed)return false;
        }
        var ids=new HashSet<string>(StringComparer.Ordinal);
        int outputUnits=0;
        foreach(var change in playerChanges)
        {
            if(consumed>0&&change.Before!=null&&change.Before.MaterialId==evt.SubjectId)
            {
                if(change.After!=null&&change.After.MaterialId!=evt.SubjectId)
                {
                    if(consumed!=sourceQuantity||sourceChanges[0].After==null||
                        change.After.Address!=change.Address||change.After.Quantity<=0||
                        change.OutputQuality!=null||change.OutputFlowerColor!=null||
                        !ids.Add(change.After.MaterialId))return false;
                    outputUnits+=change.After.Quantity;
                }
                continue;
            }
            if(change==null||change.After==null||change.OutputQuality!=null||change.OutputFlowerColor!=null||
                change.After.Address!=change.Address||!Text(change.After.MaterialId)||
                change.After.MaterialId==evt.SubjectId)return false;
            if(change.Before==null)
            {
                if(change.After.Quantity<1||!ids.Add(change.After.MaterialId))return false;
                outputUnits+=change.After.Quantity;
                continue;
            }
            if(change.Before.Address!=change.Address||!Text(change.Before.MaterialId)||
                change.Before.MaterialId==change.After.MaterialId||change.Before.Quantity<=0||
                change.After.Quantity<=change.Before.Quantity||
                !ids.Add(change.After.MaterialId))return false;
            outputUnits+=change.After.Quantity-change.Before.Quantity;
        }
        return outputUnits==quantity;
    }

    private static bool ValidateStart(GeneticEventDraft evt,JsonElement root,GeneticInventoryPlan plan)
    {
        if(evt.SubjectId!=GetString(root,"BatchId")||!Text(GetString(root,"RuleId")))return false;
        int attempts=GetInt(root,"Attempts");
        if(attempts<1||attempts>HostBreeding.MaximumAttemptsPerBatch||plan.Changes.Count<1)return false;
        if(HasPolicyFields(root))
        {
            int? gold=GetOptionalInt(root,"GoldCost");
            int? baseGold=GetOptionalInt(root,"BaseGoldCost");
            int moneyBefore=GetInt(root,"MoneyBefore");
            int moneyAfter=GetInt(root,"MoneyAfter");
            if(gold==null||baseGold==null||gold<0||baseGold<0||moneyBefore<0||moneyAfter<0||
                moneyAfter>moneyBefore||moneyBefore-moneyAfter!=gold.Value)return false;
        }
        var player=plan.Changes.Where(change=>PlayerAddress(change.Address)).ToArray();
        var virtualSlots=plan.Changes.Where(change=>HostBreedingAddress.IsCanonical(change.Address)).ToArray();
        // 新契约仅产出子代种子虚拟槽（可为 0 个存活产出）；旧版日志可能仍包含亲本虚拟槽，兼容保留上限。
        if(player.Length<1||player.Length>2||virtualSlots.Length>2+attempts||
            player.Length+virtualSlots.Length!=plan.Changes.Count)return false;
        var virtualIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var slot in virtualSlots)
        {
            if(slot.Before!=null||slot.After==null||slot.After.Quantity!=1||
                slot.After.Address!=slot.Address||
                slot.After.MaterialId!=slot.Address.SlotId||!Text(slot.After.MaterialId)||
                !virtualIds.Add(slot.After.MaterialId))return false;
        }
        foreach(var change in player)
        {
            if(change.Before==null||change.Before.Address!=change.Address||!Text(change.Before.MaterialId))return false;
            if(change.After!=null&&(change.After.Address!=change.Address||
                change.After.MaterialId!=change.Before.MaterialId||change.After.Quantity<=0||
                change.After.Quantity>=change.Before.Quantity))return false;
        }
        return true;
    }

    private static bool ValidateClaim(GeneticEventDraft evt,JsonElement root,GeneticInventoryPlan plan)
    {
        if(evt.SubjectId!=GetString(root,"BatchId"))return false;
        var virtualSlots=plan.Changes.Where(change=>HostBreedingAddress.IsCanonical(change.Address)).ToArray();
        var player=plan.Changes.Where(change=>PlayerAddress(change.Address)).ToArray();
        // 领取仅向玩家交付批次产物（子代种子或实验植株）；旧版遗留亲本虚拟槽可直接消耗而不产生玩家交付。
        if(virtualSlots.Length==0||player.Length>virtualSlots.Length||
            virtualSlots.Length+player.Length!=plan.Changes.Count)return false;
        var materials=new HashSet<string>(StringComparer.Ordinal);
        foreach(var change in virtualSlots)
        {
            if(change.Before==null||change.After!=null||change.Before.Address!=change.Address||
                change.Before.Quantity!=1||change.Before.MaterialId!=change.Address.SlotId||
                !Text(change.Before.MaterialId)||!materials.Add(change.Before.MaterialId))return false;
        }
        var outputs=new HashSet<string>(StringComparer.Ordinal);
        int claimedUnits=0;
        foreach(var change in player)
        {
            if(change.After==null||change.After.Address!=change.Address||
                !Text(change.After.MaterialId))return false;
            if(change.Before==null)
            {
                if(change.After.Quantity!=1||!materials.Contains(change.After.MaterialId)||
                    !outputs.Add(change.After.MaterialId))return false;
                claimedUnits++;
                continue;
            }
            if(change.Before.Address!=change.Address||!Text(change.Before.MaterialId)||
                change.Before.MaterialId==change.After.MaterialId||change.Before.Quantity<=0||
                change.After.Quantity<=change.Before.Quantity||materials.Contains(change.After.MaterialId)||
                !outputs.Add(change.After.MaterialId))return false;
            claimedUnits+=change.After.Quantity-change.Before.Quantity;
        }
        return claimedUnits>=0&&claimedUnits<=virtualSlots.Length;
    }

    private static bool ValidateUproot(GeneticEventDraft evt,JsonElement root,GeneticInventoryPlan plan)
    {
        if(evt.SubjectId!=GetString(root,"SourceMaterialId")||!Text(GetString(root,"PlantObjectId"))||
            plan.Changes.Count!=2)return false;
        var crop=plan.Changes.Where(change=>HostPlantSlotAddress.TryParse(change.Address,out _,out _,out _)).ToArray();
        var player=plan.Changes.Where(change=>PlayerAddress(change.Address)).ToArray();
        if(crop.Length!=1||player.Length!=1)return false;
        var cropChange=crop[0];var playerChange=player[0];
        if(cropChange.Before==null||cropChange.After!=null||cropChange.Before.Address!=cropChange.Address||
            cropChange.Before.Quantity!=1||cropChange.Before.MaterialId!=evt.SubjectId||
            playerChange.After==null||playerChange.After.Address!=playerChange.Address||
            !Text(playerChange.After.MaterialId))return false;
        if(playerChange.Before==null)
            return playerChange.After.Quantity==1&&playerChange.After.MaterialId==evt.SubjectId;
        return Text(playerChange.Before.MaterialId)&&playerChange.Before.Address==playerChange.Address&&
            playerChange.Before.Quantity>0&&playerChange.Before.MaterialId!=playerChange.After.MaterialId&&
            playerChange.After.MaterialId!=evt.SubjectId&&
            playerChange.After.Quantity==playerChange.Before.Quantity+1;
    }

    private static string? GetString(JsonElement root,string name)
    {
        if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty(name,out var value)||
            value.ValueKind!=JsonValueKind.String)return null;
        return value.GetString();
    }

    private static int GetInt(JsonElement root,string name)
    {
        if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty(name,out var value)||
            value.ValueKind!=JsonValueKind.Number||!value.TryGetInt32(out int result)||
            value.GetRawText()!=result.ToString(CultureInfo.InvariantCulture))return -1;
        return result;
    }

    private static int? GetOptionalInt(JsonElement root,string name)
    {
        if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty(name,out var value)||
            value.ValueKind==JsonValueKind.Null)return null;
        if(value.ValueKind!=JsonValueKind.Number||!value.TryGetInt32(out int result)||
            value.GetRawText()!=result.ToString(CultureInfo.InvariantCulture))return null;
        return result;
    }

    private static bool HasPolicyFields(JsonElement root)
    {
        if(root.ValueKind!=JsonValueKind.Object)return false;
        foreach(string name in new[]{"GoldCost","BaseGoldCost","MaterialConsumption",
            "BaseMaterialConsumption","OutputQuantity","BaseOutputQuantity"})
        {
            if(root.TryGetProperty(name,out var value)&&value.ValueKind!=JsonValueKind.Null)return true;
        }
        return false;
    }
}

/// <summary>田间苗龄及移栽生长减免纯规则；只依赖实际生长阶段与阶段进度。</summary>
internal static class HostBreedingGrowthRules
{
    internal const int MinimumUprootGrowthDays=1;

    internal static int GrowthDays(IEnumerable<int> phases,int currentPhase,int elapsed,bool fullyGrown)
    {
        if(phases==null)return 0;
        var list=phases.ToArray();
        int completed=list.Take(Math.Clamp(currentPhase,0,list.Length)).Sum(day=>Math.Max(0,day));
        return completed+(fullyGrown?0:Math.Max(0,elapsed));
    }

    internal static int[] ReduceDays(IReadOnlyList<int> phases,int days)
    {
        var copy=phases.ToArray();
        int remaining=Math.Max(0,days);
        while(remaining>0)
        {
            int before=remaining;
            for(int i=0;i<copy.Length&&remaining>0;i++)
            {
                if(copy[i]<=(i==0?1:0))continue;
                copy[i]--;
                remaining--;
            }
            if(remaining==before)break;
        }
        return copy;
    }

    internal static bool CanUproot(int currentPhase,int phaseCount,bool fullyGrown,bool dead,bool forageCrop,
        bool wildSeedCrop,bool errorCrop,int actualGrowthDays)
        =>!dead&&!forageCrop&&!wildSeedCrop&&!errorCrop&&!fullyGrown&&phaseCount>0&&
            currentPhase<phaseCount-1&&actualGrowthDays>=MinimumUprootGrowthDays;
}

/// <summary>成熟收获物资格判定：依据映射、材料角色、来源与生命周期证据，不按物品 ID 猜测。</summary>
internal static class HostBreedingEligibility
{
    internal const int MaximumProvenanceNodes=64;

    internal static bool IsHarvestItem(string qualifiedItemId,string? speciesId,
        HostBreedingBindingIndex mappings,TrackedMaterial? material,IReadOnlyList<MaterialHistoryEntry>? history,
        Func<string,TransactionReceipt?>? findReceipt,out string? error,
        Func<string,IReadOnlyList<MaterialHistoryEntry>?>? historyOf=null,
        Func<string,BatchOrigin?>? findOrigin=null)
    {
        error=null;
        if(string.IsNullOrWhiteSpace(speciesId)||material?.Record?.MaterialId==null||findReceipt==null)
        {
            error="host.breeding.unsupported_item";
            return false;
        }
        if(mappings.IsSeedlingItem(qualifiedItemId)||!mappings.HasHarvestRole(qualifiedItemId,speciesId))
        {
            error="host.breeding.harvest_required";
            return false;
        }
        if(material.State!="core.active"||material.Record.Material.Kind!=GeneticMaterialKind.Individual||
            material.Record.Material.Identity.SpeciesId!=speciesId)
        {
            error="host.breeding.source_changed";
            return false;
        }
        if(mappings.HasSeedRole(qualifiedItemId,speciesId)&&
            !HasHarvestProvenance(material.Record.MaterialId,history,findReceipt,historyOf,findOrigin))
        {
            error="host.breeding.harvest_role_unproven";
            return false;
        }
        return true;
    }

    /// <summary>
    /// 判定材料是否具有已提交收获来源证明；拆分继承来源，合并要求所有贡献来源均已证明，
    /// 避免通过混入未证明材料洗白角色，且遍历节点有界、失败安全拒绝。
    /// </summary>
    internal static bool HasHarvestProvenance(string materialId,IReadOnlyList<MaterialHistoryEntry>? history,
        Func<string,TransactionReceipt?>? findReceipt,
        Func<string,IReadOnlyList<MaterialHistoryEntry>?>? historyOf=null,
        Func<string,BatchOrigin?>? findOrigin=null)
    {
        if(string.IsNullOrWhiteSpace(materialId)||findReceipt==null)return false;
        if(history==null&&historyOf==null)return false;
        var memo=new Dictionary<string,bool>(StringComparer.Ordinal);
        var visiting=new HashSet<string>(StringComparer.Ordinal);
        int visited=0;
        bool Resolve(string id,IReadOnlyList<MaterialHistoryEntry>? knownHistory)
        {
            if(string.IsNullOrWhiteSpace(id))return false;
            if(memo.TryGetValue(id,out bool cached))return cached;
            if(!visiting.Add(id))return false;
            if(++visited>MaximumProvenanceNodes)
            {
                visiting.Remove(id);
                return false;
            }
            bool result=false;
            var entries=knownHistory??historyOf?.Invoke(id);
            if(HasDirectHarvestProvenance(entries,findReceipt))result=true;
            else if(findOrigin!=null)
            {
                var origin=findOrigin(id);
                if(origin?.Sources!=null)
                {
                    if(origin.Kind==BatchOriginKind.Split&&origin.Sources.Count==1)
                        result=Resolve(origin.Sources[0].MaterialId,null);
                    else if(origin.Kind==BatchOriginKind.Merge&&origin.Sources.Count==2)
                        result=Resolve(origin.Sources[0].MaterialId,null)&&
                            Resolve(origin.Sources[1].MaterialId,null);
                }
            }
            visiting.Remove(id);
            memo[id]=result;
            return result;
        }
        return Resolve(materialId,history);
    }

    private static bool HasDirectHarvestProvenance(IReadOnlyList<MaterialHistoryEntry>? history,
        Func<string,TransactionReceipt?> findReceipt)
    {
        if(history==null)return false;
        foreach(var entry in history)
        {
            if(entry==null||string.IsNullOrWhiteSpace(entry.EventId))continue;
            string eventId=entry.EventId;
            int index=eventId.LastIndexOf(":output",StringComparison.Ordinal);
            if(index<=0)continue;
            string receiptId=eventId[..index];
            if(!receiptId.StartsWith("core.harvest",StringComparison.Ordinal))continue;
            var receipt=findReceipt(receiptId);
            if(receipt?.Events==null||!receipt.Events.Any(evt=>evt!=null&&evt.Type=="core.harvest"))continue;
            return true;
        }
        return false;
    }
}

