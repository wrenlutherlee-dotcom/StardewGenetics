using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>完整配子工程稳定错误代码；区分材料类型、位点、副本、染色体、倍性、物种权限和后代存活失败。</summary>
public static class HostGameteErrors
{
    public const string MaterialType="host.gamete.material_type";
    public const string UnknownLocus="host.gamete.unknown_locus";
    public const string MissingCopy="host.gamete.missing_copy";
    public const string IncompatibleChromosome="host.gamete.incompatible_chromosome";
    public const string IncompatibleSchema="host.gamete.incompatible_schema";
    public const string IncompatibleSpecies="host.gamete.incompatible_species";
    public const string DonorPermission="host.gamete.donor_permission";
    public const string IncompatiblePloidy="host.gamete.incompatible_ploidy";
    public const string OffspringNotViable="host.gamete.offspring_not_viable";
    public const string OffspringPloidy="host.gamete.offspring_ploidy";
    public const string OffspringStructure="host.gamete.offspring_structure";
    public const string CopyAlreadyPresent="host.gamete.copy_already_present";
    public const string SourceNotViable="host.gamete.source_not_viable";
    public const string NoChange="host.gamete.no_change";
    public const string SourceChanged="host.gamete.source_changed";
    public const string NoOutputSpace="host.gamete.no_output_space";
    public const string GoldInsufficient="host.gamete.gold_insufficient";
    public const string UnsupportedTemplate="host.gamete.unsupported_template";
    public const string InvalidState="host.engineering.invalid_state";
    public const string InvalidInventory="host.engineering.inventory_invalid";
    public const string InvalidRequest="host.engineering.invalid_request";
    public const string PlanChanged="host.engineering.plan_changed";
    public const string RequestConflict="host.request.conflict";
    public const string StaleRevision="host.engineering.stale_revision";
    public const string TransactionRejected="host.engineering.transaction_rejected";
    public const string Internal="host.engineering.internal";
    public const string LegacyClosed="host.engineering.legacy_entry_closed";
    public const string UnsupportedContainer="host.engineering.container_unsupported";
    public const string ContainerUnavailable="host.engineering.container_unavailable";
}

/// <summary>完整配子工程联合事务事件类型；与旧单等位基因载体事件明确隔离。</summary>
internal static class HostGameteEvents
{
    internal const string Engineering="core.engineering.gamete";
    internal const string PlanPrefix="sg-gamete-plan-v1:";
}

/// <summary>物种到唯一显式 gamete 角色物品的正式映射；不按名称或物品类型猜测。</summary>
internal static class HostGameteItems
{
    internal static string? Find(SpeciesBindings bindings,string speciesId)
    {
        var matches=bindings.Export().Where(item=>item!=null&&item.AdapterId=="stardew"&&
            item.CarrierDefinitionId==null&&item.Role==MaterialRoles.Gamete&&
            string.Equals(item.SpeciesId,speciesId,StringComparison.Ordinal))
            .Select(item=>item.ObjectId).Distinct(StringComparer.Ordinal).ToArray();
        return matches.Length==1?matches[0]:null;
    }
}

internal sealed record HostGameteConsumption(string MaterialId,int Quantity);

/// <summary>持久回执中的单个完整配子/后代产物摘要；不含可反推隐藏基因型的字段。</summary>
internal sealed record HostGameteOutputPayload(
    string MaterialId,
    string Kind,
    string SpeciesId,
    string QualifiedItemId,
    int Ploidy,
    string? LineageNodeId);

/// <summary>
/// 完整配子工程事务载荷：同时作为 Core 回执、库存审计与恢复验证的唯一证据。
/// 仅描述计划下实际消耗的输入批次、新建产物和联合库存计划，不保存可变游戏实体。
/// </summary>
internal sealed record HostGameteEventPayload(
    string Kind,
    string RulesRevision,
    string RequestId,
    string RequestFingerprint,
    int Operation,
    string SourceId,
    string TraceId,
    IReadOnlyList<HostGameteConsumption> Consumptions,
    IReadOnlyList<HostGameteOutputPayload> Outputs,
    IReadOnlyList<HostEngineeringPlainChange> PlainChanges,
    int GoldCost,
    int MoneyBefore,
    int MoneyAfter,
    GeneticInventoryPlan Plan,
    GeneticTime Time,
    string PlanToken);

/// <summary>单个产物的完整执行规划；Draft 为尚未登记家系/身份的权威 Core 候选。</summary>
internal sealed record HostGameteOutputPlan(
    HostGameteOutputPayload Payload,
    HostEngineeringResultPreview Preview,
    HostGeneBankTemplate Template,
    GeneticRecord Draft,
    string? LineageNodeId,
    string? NewFamilyId,
    string TrackEventId,
    bool InheritLineage,
    bool Fusion,
    IReadOnlyList<string> LineageParentMaterialIds);

internal sealed record HostGametePlanDetails(
    IReadOnlyList<HostGameteConsumption> Consumptions,
    IReadOnlyList<HostGameteOutputPlan> Outputs,
    HostGameteViabilityPrediction Viability,
    IReadOnlyList<string>? FailureReasons);

/// <summary>
/// 完整配子工程纯规划器：只读权威候选与库存视图，调用既有 Core 操作、发育与家系规则，
/// 生成精确消耗/产出/槽位/费用/计划凭证和单一联合事务候选；不接触游戏实体或存储。
/// </summary>
internal sealed class HostGameteEngineeringPlanner
{
    private readonly GeneticsCore core;
    private readonly string saveId;
    private readonly string playerContainer;
    private readonly HostGameplayPolicyEngine? policies;
    private readonly byte[] secret;
    private readonly HostBreedingBindingIndex bindings;

    internal HostGameteEngineeringPlanner(GeneticsCore core,string saveId,string playerContainer,
        HostGameplayPolicyEngine? policies,byte[] secret)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        if(string.IsNullOrWhiteSpace(saveId))throw new ArgumentException("Save ID required.",nameof(saveId));
        if(string.IsNullOrWhiteSpace(playerContainer))throw new ArgumentException("Player container required.",nameof(playerContainer));
        if(secret==null||secret.Length<32)throw new ArgumentException("Host secret required.",nameof(secret));
        this.saveId=saveId;this.playerContainer=playerContainer;
        this.policies=policies;this.secret=secret;
        bindings=new HostBreedingBindingIndex(core.Bindings,core.Bindings.Export(),core.ReproductionRules.Export());
    }

    private static bool ValidRequestId(string? id)=>
        !string.IsNullOrWhiteSpace(id)&&id.Length<=200&&id.Trim()==id&&!id.Any(char.IsControl);

    private HostEngineeringPlan Reject(HostEngineeringRequest? request,string code,long revision,
        string? coreError=null,HostEngineeringFeeQuote? fee=null,bool unlocked=true,
        IReadOnlyList<string>? failedUnlocks=null,HostGametePlanDetails? gamete=null)
        =>new()
        {
            Prepared=false,Blocked=true,Unlocked=unlocked,FailedUnlocks=failedUnlocks??Array.Empty<string>(),
            ErrorCode=code,CoreErrorCode=coreError,Request=request,Operation=request?.Operation,
            CoreRevision=revision,Fee=fee,RequestFingerprint=request==null?string.Empty:HostEngineeringRequestFingerprint.Compute(request),
            Gamete=gamete
        };

    internal HostEngineeringPlan Plan(CoreSaveSnapshot raw,CoreSaveState current,HostEngineeringRequest? request,
        HostEngineeringInventoryView view,int moneyBefore,HostEngineeringEnvironment env)
    {
        if(request==null||!ValidRequestId(request.RequestId)||
            !Enum.IsDefined(typeof(HostEngineeringOperation),request.Operation)||
            !HostEngineeringOperationTaxonomy.IsGameteEngineering(request.Operation)||
            !Enum.IsDefined(typeof(HostEngineeringInfoVisibility),request.Visibility)||
            request.Source==null||view==null||current==null||raw==null)
            return Reject(request,HostEngineeringErrors.InvalidRequest,raw?.Revision??0);
        if(moneyBefore<0||env==null||env.GameDay<0||env.TimeOfDay<0)
            return Reject(request,HostEngineeringErrors.InvalidRequest,raw.Revision);
        string? shape=ValidateShape(request);
        if(shape!=null)return Reject(request,shape,raw.Revision);
        if(request.ExpectedCoreRevision!=raw.Revision)
            return Reject(request,HostGameteErrors.StaleRevision,raw.Revision);
        if(view.Revision!=0||view.Slots.Any(slot=>slot?.Invalid==true))
            return Reject(request,HostGameteErrors.InvalidInventory,raw.Revision);
        var baseline=view.Snapshot();
        if(!GeneticInventoryValidation.Valid(baseline)||
            !GeneticInventoryValidation.MatchesLifecycle(baseline,current.Lifecycle))
            return Reject(request,HostGameteErrors.InvalidInventory,raw.Revision);

        bool extraction=request.Operation==HostEngineeringOperation.GameteExtraction;
        if(!TryResolveInput(view,current,request.Source,gameteInput:!extraction,
            extractionRole:extraction?request.Role:null,out var source,out string? sourceError))
            return Reject(request,sourceError??HostGameteErrors.SourceChanged,raw.Revision);
        HostEngineeringInput? secondary=null;
        if(request.Operation==HostEngineeringOperation.GameteFusion)
        {
            if(!TryResolveInput(view,current,request.Partner,gameteInput:true,extractionRole:null,
                out secondary,out string? partnerError))
                return Reject(request,partnerError??HostGameteErrors.SourceChanged,raw.Revision);
        }
        else if(request.Operation is HostEngineeringOperation.ChromosomeInsertion or
            HostEngineeringOperation.LocusInsertion or HostEngineeringOperation.AlleleReplacement)
        {
            if(!TryResolveInput(view,current,request.Donor,gameteInput:true,extractionRole:null,
                out secondary,out string? donorError))
                return Reject(request,donorError??HostGameteErrors.SourceChanged,raw.Revision);
        }
        if(secondary!=null&&source.Address!=secondary.Address)
        {
            if(source.MaterialId==secondary.MaterialId)
                return Reject(request,HostGameteErrors.InvalidState,raw.Revision);
        }
        var inputByMaterial=new Dictionary<string,HostEngineeringInput>(StringComparer.Ordinal);
        void AddInput(HostEngineeringInput input)
        {
            if(!inputByMaterial.TryAdd(input.MaterialId,input))
                throw new InvalidOperationException("Duplicate material input.");
        }
        AddInput(source);
        if(secondary!=null)
        {
            if(!inputByMaterial.ContainsKey(secondary.MaterialId))AddInput(secondary);
        }
        if(policies==null)
            return Reject(request,HostEngineeringErrors.FeePolicyUnavailable,raw.Revision);
        string speciesIdForPolicy=source.Record.Material.Identity.SpeciesId;
        var unlockContext=new HostEngineeringUnlockContext(env.PlayerId,saveId,request.Operation,
            speciesIdForPolicy,source.MaterialId,source.Slot.ItemId,request.CarrierDefinitionId,env.EquipmentId,
            env.GameDay,env.TimeOfDay,env.Season);
        bool unlocked=policies.EvaluateEngineeringUnlocks(unlockContext,out var failed,out string? unlockError);
        if(unlockError!=null)
            return Reject(request,unlockError,raw.Revision,unlocked:false);
        HostEngineeringFeeQuote fee;
        if(request.Operation is HostEngineeringOperation.GameteExtraction or HostEngineeringOperation.LocusExtraction
            or HostEngineeringOperation.LocusDeletion or HostEngineeringOperation.LocusInsertion
            or HostEngineeringOperation.AlleleReplacement)
        {
            bool advanced=HostEngineeringOperationTaxonomy.IsAdvancedGamete(request.Operation);
            var policyContext=new HostGameplayPolicyContext(env.PlayerId,saveId,
                advanced?HostGameplayOperationKind.GeneEditing:HostGameplayOperationKind.Extraction,
                1,speciesIdForPolicy,source.MaterialId,source.Slot.ItemId,env.EquipmentId,
                env.GameDay,env.TimeOfDay,env.Season,request.Operation.ToString(),1,advanced?1:0,null)
            {
                EffectiveModificationCount=advanced?1:0
            };
            var evaluated=policies.EvaluateEngineeringFee(policyContext);
            if(!evaluated.Success||evaluated.Quote==null)
                return Reject(request,evaluated.ErrorCode??HostEngineeringErrors.InvalidState,raw.Revision);
            fee=evaluated.Quote;
        }
        else
        {
            fee=new HostEngineeringFeeQuote(0,0,0,0,0,1m,Array.Empty<HostGameplayPolicyLine>());
        }
        if(!unlocked)
            return Reject(request,HostEngineeringErrors.Locked,raw.Revision,fee:fee,unlocked:false,
                failedUnlocks:failed);
        if(moneyBefore<fee.FinalCost)
            return Reject(request,HostGameteErrors.GoldInsufficient,raw.Revision,fee:fee);

        var originalSource=source.Record;
        var originalSecondary=secondary?.Record;
        var drafts=new List<(GeneticRecord Record,bool InheritLineage,bool Fusion,string? NodeId,string OperationId,IReadOnlyList<string> Parents)>();
        HostGameteViabilityPrediction viability=new(HostGameteViabilityStatus.NotApplicable);
        IReadOnlyList<string>? failureReasons=null;

        GeneticRecord? Product(OperationResult result,int index=0)=>
            result.Success&&index<result.Products.Count?result.Products[index]:null;

        switch(request.Operation)
        {
            case HostEngineeringOperation.GameteExtraction:
            {
                if(source.Record.Material.Kind!=GeneticMaterialKind.Individual)
                    return Reject(request,HostGameteErrors.MaterialType,raw.Revision);
                string speciesId=source.Record.Material.Identity.SpeciesId;
                if(!core.InheritanceDefinitions.TryGetCapability(speciesId,out var capability)||capability==null||
                    !capability.ExtractionSourceRoles.Contains(request.Role,StringComparer.Ordinal))
                    return Reject(request,HostGameteErrors.MaterialType,raw.Revision);
                var mapping=core.Bindings.Find("stardew",source.Slot.ItemId ?? "",request.Role);
                if(mapping==null||mapping.CarrierDefinitionId!=null||mapping.SpeciesId!=speciesId)
                    return Reject(request,HostEngineeringErrors.RoleInvalid,raw.Revision);
                if(!core.Development.Evaluate(source.Record).Viable)
                    return Reject(request,HostGameteErrors.SourceNotViable,raw.Revision);
                var options=core.GetSegregationOptions(speciesId);
                if(options==null)return Reject(request,HostGameteErrors.InvalidState,raw.Revision);
                SegregationOutcome split;
                try
                {
                    split=core.Segregation.Split(source.Record,options with {Mode=SegregationMode.SingleGamete},
                        new Random(RandomSeed("gamete-extraction",request,source.MaterialId,
                            secondary?.MaterialId,raw.Revision)));
                }
                catch(Exception){return Reject(request,HostGameteErrors.InvalidState,raw.Revision);}
                var gamete=split.Products.FirstOrDefault();
                if(gamete==null||gamete.Material.Kind!=GeneticMaterialKind.Gamete)
                    return Reject(request,HostGameteErrors.InvalidState,raw.Revision);
                var annotated=gamete with
                {
                    MaterialId=null,
                    Annotations=gamete.Annotations with
                    {
                        Origin=new GeneticOrigin("core.engineering.gamete_extract",new[]{source.MaterialId}),
                        Modifications=Array.AsReadOnly(gamete.Annotations.Modifications
                            .Append(new GeneticModification("core.engineering.gamete_extract",source.MaterialId)).ToArray())
                    }
                };
                drafts.Add((annotated,true,false,null,"core.engineering.gamete_extract",new[]{source.MaterialId}));
                break;
            }
            case HostEngineeringOperation.GameteUnrestriction:
            {
                if(source.Record.Material.Kind!=GeneticMaterialKind.Gamete)
                    return Reject(request,HostGameteErrors.MaterialType,raw.Revision);
                var result=core.Engineering.Execute(new(BasicOperations.Unrestrict,new[]{source.Record}));
                var product=Product(result);
                if(product==null)return Reject(request,HostGameteErrors.MaterialType,raw.Revision,result.Error);
                product=product with {MaterialId=null,Lineage=null,Annotations=product.Annotations with {
                    Origin=new GeneticOrigin(BasicOperations.Unrestrict,new[]{source.MaterialId})}};
                drafts.Add((product,false,false,"core.engineering.gamete_unrestrict.primary",
                    BasicOperations.Unrestrict,new[]{source.MaterialId}));
                break;
            }
            case HostEngineeringOperation.ChromosomeDeletion:
            case HostEngineeringOperation.ChromosomeExtraction:
            {
                if(source.Record.Material.Kind!=GeneticMaterialKind.Gamete)
                    return Reject(request,HostGameteErrors.MaterialType,raw.Revision);
                if(!core.Definitions.TryGetSchema(source.Record.Material.Identity.Schema,out var schema)||
                    schema==null||!schema.Chromosomes.Any(c=>c.Number==request.ChromosomeNumber))
                    return Reject(request,HostGameteErrors.IncompatibleChromosome,raw.Revision);
                int copies=source.Record.Material.Chromosomes.GetValueOrDefault(request.ChromosomeNumber,
                    source.Record.Material.Ploidy);
                if(request.CopyPosition<0||request.CopyPosition>=copies)
                    return Reject(request,HostGameteErrors.MissingCopy,raw.Revision);
                string operation=request.Operation==HostEngineeringOperation.ChromosomeDeletion
                    ?ChromosomeEditing.Delete:ChromosomeEditing.Cut;
                var result=core.Engineering.Execute(new(operation,new[]{source.Record},
                    new Dictionary<string,string>(StringComparer.Ordinal)
                    {
                        ["chromosome"]=request.ChromosomeNumber.ToString(CultureInfo.InvariantCulture),
                        ["index"]=request.CopyPosition.ToString(CultureInfo.InvariantCulture)
                    }));
                var product=Product(result);
                if(product==null)return Reject(request,HostGameteErrors.InvalidState,raw.Revision,result.Error);
                product=product with {MaterialId=null,Lineage=null,Annotations=product.Annotations with {
                    Origin=new GeneticOrigin(operation,new[]{source.MaterialId})}};
                drafts.Add((product,false,false,"core.engineering.gamete_chromosome.primary",operation,
                    new[]{source.MaterialId}));
                break;
            }
            case HostEngineeringOperation.ChromosomeInsertion:
            {
                if(source.Record.Material.Kind!=GeneticMaterialKind.Gamete||
                    secondary!.Record.Material.Kind!=GeneticMaterialKind.Gamete)
                    return Reject(request,HostGameteErrors.MaterialType,raw.Revision);
                if(source.Record.Material.Identity.Schema!=secondary.Record.Material.Identity.Schema)
                    return Reject(request,HostGameteErrors.IncompatibleSchema,raw.Revision);
                if(!core.Permissions.Has(secondary.Record,GametePermissions.IgnoreSpeciesRestriction))
                    return Reject(request,HostGameteErrors.DonorPermission,raw.Revision);
                if(!core.Definitions.TryGetSchema(secondary.Record.Material.Identity.Schema,out var schema)||
                    schema==null||!schema.Chromosomes.Any(c=>c.Number==request.ChromosomeNumber))
                    return Reject(request,HostGameteErrors.IncompatibleChromosome,raw.Revision);
                int donorCopies=secondary.Record.Material.Chromosomes.GetValueOrDefault(request.ChromosomeNumber,
                    secondary.Record.Material.Ploidy);
                if(request.DonorCopyPosition<0||request.DonorCopyPosition>=donorCopies)
                    return Reject(request,HostGameteErrors.MissingCopy,raw.Revision);
                var cutParameters=new Dictionary<string,string>(StringComparer.Ordinal)
                    {
                        ["chromosome"]=request.ChromosomeNumber.ToString(CultureInfo.InvariantCulture),
                        ["index"]=request.DonorCopyPosition.ToString(CultureInfo.InvariantCulture)
                    };
                var cut=core.Engineering.Execute(new(ChromosomeEditing.Cut,new[]{secondary.Record},cutParameters));
                if(!cut.Success||cut.Products.Count!=1)
                    return Reject(request,HostGameteErrors.InvalidState,raw.Revision,cut.Error);
                var result=core.Engineering.Execute(new(ChromosomeEditing.Insert,
                    new[]{source.Record,cut.Products[0]}));
                var product=Product(result);
                if(product==null)return Reject(request,HostGameteErrors.InvalidState,raw.Revision,result.Error);
                product=product with {MaterialId=null,Lineage=null,Annotations=product.Annotations with {
                    Origin=new GeneticOrigin(ChromosomeEditing.Insert,
                        new[]{source.MaterialId,secondary.MaterialId})}};
                drafts.Add((product,false,false,"core.engineering.gamete_chromosome.primary",
                    ChromosomeEditing.Insert,new[]{source.MaterialId,secondary.MaterialId}));
                break;
            }
            case HostEngineeringOperation.LocusExtraction:
            case HostEngineeringOperation.LocusDeletion:
            case HostEngineeringOperation.LocusInsertion:
            case HostEngineeringOperation.AlleleReplacement:
            {
                if(source.Record.Material.Kind!=GeneticMaterialKind.Gamete)
                    return Reject(request,HostGameteErrors.MaterialType,raw.Revision);
                if(secondary!=null&&secondary.Record.Material.Kind!=GeneticMaterialKind.Gamete)
                    return Reject(request,HostGameteErrors.MaterialType,raw.Revision);
                if(!core.Definitions.TryGetSchema(source.Record.Material.Identity.Schema,out var schema)||schema==null)
                    return Reject(request,HostGameteErrors.IncompatibleSchema,raw.Revision);
                var locus=schema.Loci.FirstOrDefault(l=>l.Id==request.LocusId);
                if(locus==null)return Reject(request,HostGameteErrors.UnknownLocus,raw.Revision);
                int chromosomeCopies=source.Record.Material.Chromosomes.GetValueOrDefault(locus.Chromosome,
                    source.Record.Material.Ploidy);
                if(request.CopyPosition<0||request.CopyPosition>=chromosomeCopies)
                    return Reject(request,HostGameteErrors.MissingCopy,raw.Revision);
                bool targetHasCopy=false;
                if(source.Record.Material.Genes.TryGetValue(locus.Id,out var targetAlleles)&&
                    CopyPositions.TryGet(source.Record.Material,locus.Id,locus.Chromosome,out var targetPositions))
                    targetHasCopy=targetAlleles!=null&&targetAlleles.Count>0&&targetPositions.Contains(request.CopyPosition);
                if(request.Operation is HostEngineeringOperation.LocusExtraction or
                    HostEngineeringOperation.LocusDeletion or HostEngineeringOperation.AlleleReplacement)
                {
                    if(!targetHasCopy)return Reject(request,HostGameteErrors.MissingCopy,raw.Revision);
                }
                else if(targetHasCopy)return Reject(request,HostGameteErrors.CopyAlreadyPresent,raw.Revision);
                if(request.Operation is HostEngineeringOperation.LocusInsertion or HostEngineeringOperation.AlleleReplacement)
                {
                    if(secondary!.Record.Material.Identity.Schema!=source.Record.Material.Identity.Schema)
                        return Reject(request,HostGameteErrors.IncompatibleSchema,raw.Revision);
                    if(!core.Permissions.Has(secondary.Record,GametePermissions.IgnoreSpeciesRestriction))
                        return Reject(request,HostGameteErrors.DonorPermission,raw.Revision);
                    if(!secondary.Record.Material.Genes.TryGetValue(locus.Id,out var donorAlleles)||
                        !CopyPositions.TryGet(secondary.Record.Material,locus.Id,locus.Chromosome,out var donorPositions))
                        return Reject(request,HostGameteErrors.MissingCopy,raw.Revision);
                    if(donorAlleles==null||donorAlleles.Count==0||!donorPositions.Contains(request.DonorCopyPosition))
                        return Reject(request,HostGameteErrors.MissingCopy,raw.Revision);
                }
                if(request.Operation==HostEngineeringOperation.AlleleReplacement&&secondary!=null&&
                    source.Record.Material.Genes.TryGetValue(locus.Id,out var currentAlleles)&&
                    CopyPositions.TryGet(source.Record.Material,locus.Id,locus.Chromosome,out var currentPositions)&&
                    secondary.Record.Material.Genes.TryGetValue(locus.Id,out var incomingAlleles)&&
                    CopyPositions.TryGet(secondary.Record.Material,locus.Id,locus.Chromosome,out var incomingPositions))
                {
                    int currentIndex=currentPositions.ToList().IndexOf(request.CopyPosition);
                    int incomingIndex=incomingPositions.ToList().IndexOf(request.DonorCopyPosition);
                    if(currentIndex>=0&&incomingIndex>=0&&currentIndex<currentAlleles.Count&&incomingIndex<incomingAlleles.Count&&
                        currentAlleles[currentIndex]==incomingAlleles[incomingIndex])
                        return Reject(request,HostGameteErrors.NoChange,raw.Revision);
                }
                string operation=request.Operation switch
                {
                    HostEngineeringOperation.LocusExtraction=>SparseLocusEditing.Cut,
                    HostEngineeringOperation.LocusDeletion=>SparseLocusEditing.Delete,
                    HostEngineeringOperation.LocusInsertion=>SparseLocusEditing.Insert,
                    _=>LocusEditing.Replace
                };
                var parameters=new Dictionary<string,string>(StringComparer.Ordinal)
                {
                    ["locus"]=request.LocusId!,
                    ["index"]=request.CopyPosition.ToString(CultureInfo.InvariantCulture)
                };
                if(request.Operation is HostEngineeringOperation.LocusInsertion or HostEngineeringOperation.AlleleReplacement)
                    parameters["donorIndex"]=request.DonorCopyPosition.ToString(CultureInfo.InvariantCulture);
                IReadOnlyList<GeneticRecord> inputs=secondary==null
                    ?new[]{source.Record}:new[]{source.Record,secondary.Record};
                var result=core.Engineering.Execute(new(operation,inputs,parameters));
                if(!result.Success)return Reject(request,HostGameteErrors.InvalidState,raw.Revision,result.Error);
                var parents=secondary==null?new[]{source.MaterialId}:new[]{source.MaterialId,secondary.MaterialId};
                for(int i=0;i<result.Products.Count;i++)
                {
                    var product=result.Products[i] with {MaterialId=null,Lineage=null,Annotations=result.Products[i].Annotations with {
                        Origin=new GeneticOrigin(operation,parents)}};
                    drafts.Add((product,false,false,"core.engineering.gamete_locus."+i,operation,parents));
                }
                break;
            }
            case HostEngineeringOperation.GameteFusion:
            {
                if(source.Record.Material.Kind!=GeneticMaterialKind.Gamete||
                    secondary!.Record.Material.Kind!=GeneticMaterialKind.Gamete)
                    return Reject(request,HostGameteErrors.MaterialType,raw.Revision);
                var combined=core.Fusion.Combine(source.Record,secondary.Record);
                if(combined.Status!=FusionStatus.Formed||combined.Offspring==null)
                {
                    string code=combined.Status switch
                    {
                        FusionStatus.IncompatibleSchema=>HostGameteErrors.IncompatibleSchema,
                        FusionStatus.IncompatibleSpecies or FusionStatus.UnresolvedOffspring=>HostGameteErrors.IncompatibleSpecies,
                        FusionStatus.IncompatibleCopies=>HostGameteErrors.MissingCopy,
                        FusionStatus.EmptyOffspring or FusionStatus.PolicyRejected or FusionStatus.CapacityExceeded=>
                            HostGameteErrors.IncompatiblePloidy,
                        _=>HostGameteErrors.IncompatibleChromosome
                    };
                    return Reject(request,code,raw.Revision,combined.Status.ToString());
                }
                GeneticRecord child=combined.Offspring;
                try{child=core.Development.RecordBirthOutcome(child,
                    new Random(RandomSeed("gamete-fusion-birth",request,source.MaterialId,
                        secondary.MaterialId,raw.Revision)));}
                catch(Exception){return Reject(request,HostGameteErrors.InvalidState,raw.Revision);}
                var assessment=core.Development.Evaluate(child);
                var structure=new StructureAssessment(core.Definitions).Evaluate(child);
                bool viable=assessment.Valid&&assessment.Viable&&structure.Valid&&structure.Complete;
                var reasons=(assessment.Reasons??Array.Empty<string>())
                    .Concat(structure.Issues.Select(issue=>"structure."+issue.Type))
                    .Distinct(StringComparer.Ordinal).ToArray();
                bool canPredict=request.Visibility is HostEngineeringInfoVisibility.Full or
                    HostEngineeringInfoVisibility.NoChromosomeStructure;
                bool detailed=request.Visibility==HostEngineeringInfoVisibility.Full;
                IReadOnlyList<string> visibleReasons=!canPredict?new[]{"visibility_restricted"}:
                    detailed||viable?reasons:new[]{"offspring_not_viable"};
                viability=new HostGameteViabilityPrediction(
                    !canPredict?HostGameteViabilityStatus.Unknown:viable?HostGameteViabilityStatus.Viable:HostGameteViabilityStatus.Nonviable,
                    canPredict?child.Material.Ploidy:null,canPredict?assessment.Fertile:null,visibleReasons);
                failureReasons=canPredict&&detailed?reasons:null;
                if(!viable)
                {
                    string code=reasons.Any(r=>r is "core.viability.ploidy" or "core.viability.parent_ploidy")
                        ?HostGameteErrors.OffspringPloidy:
                        reasons.Any(r=>r is "core.viability.chromosomes" or "core.viability.abnormality" ||
                            r.StartsWith("structure.chromosome",StringComparison.Ordinal))
                            ?HostGameteErrors.IncompatibleChromosome:
                        !structure.Complete?HostGameteErrors.OffspringStructure:HostGameteErrors.OffspringNotViable;
                    var details=new HostGametePlanDetails(Array.Empty<HostGameteConsumption>(),
                        Array.Empty<HostGameteOutputPlan>(),viability,failureReasons);
                    return Reject(request,code,raw.Revision,reasons.Length==0?null:string.Join(",",reasons),gamete:details);
                }
                child=child with
                {
                    MaterialId=null,Lineage=null,
                    Annotations=child.Annotations with
                    {
                        Origin=new GeneticOrigin("core.engineering.gamete_fusion",
                            new[]{source.MaterialId,secondary.MaterialId}),
                        Modifications=Array.AsReadOnly(child.Annotations.Modifications
                            .Append(new GeneticModification("core.engineering.gamete_fusion",
                                source.MaterialId)).ToArray())
                    }
                };
                drafts.Add((child,false,true,"core.engineering.gamete_fusion.primary",
                    "core.engineering.gamete_fusion",new[]{source.MaterialId,secondary.MaterialId}));
                break;
            }
            default:
                return Reject(request,HostEngineeringErrors.InvalidRequest,raw.Revision);
        }
        if(drafts.Count==0)return Reject(request,HostGameteErrors.InvalidState,raw.Revision);

        var outputTemplates=new List<HostGeneBankTemplate>(drafts.Count);
        foreach(var draft in drafts)
        {
            string? itemId=draft.Record.Material.Kind==GeneticMaterialKind.Gamete
                ?FindGameteItem(draft.Record.Material.Identity.SpeciesId)
                :bindings.CanonicalSeedItemId(draft.Record.Material.Identity.SpeciesId);
            if(string.IsNullOrWhiteSpace(itemId))
                return Reject(request,HostGameteErrors.UnsupportedTemplate,raw.Revision,fee:fee);
            var template=new HostGeneBankTemplate(itemId!,0,null,Array.Empty<KeyValuePair<string,string>>());
            if(!template.Valid()||
                HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(core.Bindings,template.QualifiedItemId)!=
                draft.Record.Material.Identity.SpeciesId)
                return Reject(request,HostGameteErrors.UnsupportedTemplate,raw.Revision,fee:fee);
            if(core.Validation.Validate(draft.Record).Count!=0)
                return Reject(request,HostGameteErrors.InvalidState,raw.Revision,fee:fee);
            outputTemplates.Add(template);
        }

        string transactionId=HostStableIdentity.Derive(secret,"gamete-engineering-transaction",saveId,request.RequestId);
        var outputIds=new string[drafts.Count];
        var consumptionByMaterial=new Dictionary<string,int>(StringComparer.Ordinal);
        // 按角色计数，确保同一槽位同时作为两个输入时真实消耗两份。
        void Count(HostEngineeringInput input)
            =>consumptionByMaterial[input.MaterialId]=consumptionByMaterial.GetValueOrDefault(input.MaterialId)+1;
        Count(source);
        if(secondary!=null)Count(secondary);
        foreach(var pair in consumptionByMaterial)
        {
            var tracked=current.Lifecycle.Find(pair.Key);
            if(tracked==null||tracked.Quantity<pair.Value||tracked.State is not ("core.active" or "core.stored")||
                tracked.Record.MaterialId!=pair.Key)
                return Reject(request,HostGameteErrors.SourceChanged,raw.Revision,fee:fee);
        }
        var consumptions=consumptionByMaterial.OrderBy(p=>p.Key,StringComparer.Ordinal)
            .Select(p=>new HostGameteConsumption(p.Key,p.Value)).ToArray();

        for(int i=0;i<drafts.Count;i++)
        {
            string materialId=HostStableIdentity.Derive(secret,"gamete-engineering-output",saveId,request.RequestId,
                i.ToString(CultureInfo.InvariantCulture));
            if(current.Lifecycle.Find(materialId)!=null||current.Lifecycle.FindCarrier(materialId)!=null)
                return Reject(request,HostGameteErrors.PlanChanged,raw.Revision,fee:fee);
            outputIds[i]=materialId;
        }

        var consumedByAddress=new Dictionary<InventoryAddress,int>();
        void AddConsumed(HostEngineeringInput input)
            =>consumedByAddress[input.Address]=consumedByAddress.GetValueOrDefault(input.Address)+1;
        AddConsumed(source);
        if(secondary!=null)AddConsumed(secondary);

        var playerMeta=view.FindContainer(HostEngineeringAddress.PlayerPublic);
        if(playerMeta==null)
            return Reject(request,HostGameteErrors.ContainerUnavailable,raw.Revision,fee:fee);
        var baselineByAddress=baseline.Slots.ToDictionary(slot=>slot.Address);
        var freeSlots=new List<InventoryAddress>();
        var priority=new List<InventoryAddress>{source.Address};
        if(secondary!=null&&!priority.Contains(secondary.Address))priority.Add(secondary.Address);
        foreach(var address in priority.Concat(consumedByAddress.Keys.OrderBy(a=>a.ContainerId,StringComparer.Ordinal)
            .ThenBy(a=>a.SlotId,StringComparer.Ordinal)).Distinct())
        {
            if(!consumedByAddress.TryGetValue(address,out int used)||
                !baselineByAddress.TryGetValue(address,out var before))continue;
            if(used==before.Quantity)freeSlots.Add(address);
        }
        foreach(var slot in view.ContainerSlots(HostEngineeringAddress.PlayerPublic)
            .OrderBy(slot=>ParseSlotIndex(slot.Address.SlotId)).ThenBy(slot=>slot.Address.SlotId,StringComparer.Ordinal))
        {
            if(slot.Empty&&slot.Address.AdapterId==HostEngineeringAddress.AdapterId)
                freeSlots.Add(slot.Address);
        }
        if(freeSlots.Count<outputIds.Length)
            return Reject(request,HostGameteErrors.NoOutputSpace,raw.Revision,fee:fee);
        var outputAddresses=freeSlots.Take(outputIds.Length).ToArray();
        var outputAddressByMaterial=outputAddresses.Select((address,i)=>(address,material:outputIds[i]))
            .ToDictionary(p=>p.material,p=>p.address,StringComparer.Ordinal);

        var changes=new Dictionary<InventoryAddress,InventorySlotChange>();
        foreach(var address in consumedByAddress.Keys.Concat(outputAddresses).Distinct())
        {
            GeneticInventorySlot? before=baselineByAddress.TryGetValue(address,out var beforeSlot)?beforeSlot:null;
            int consumed=consumedByAddress.GetValueOrDefault(address);
            if(consumed>0&&(before==null||consumed>before.Quantity))
                return Reject(request,HostGameteErrors.SourceChanged,raw.Revision,fee:fee);
            int outputIndex=-1;
            for(int i=0;i<outputIds.Length;i++)
                if(outputAddresses[i]==address){outputIndex=i;break;}
            GeneticInventorySlot? after;
            if(outputIndex>=0)
            {
                if(consumed>0&&before!=null&&before.Quantity-consumed>0)
                    return Reject(request,HostGameteErrors.InvalidState,raw.Revision,fee:fee);
                after=new GeneticInventorySlot(address,outputIds[outputIndex],1);
            }
            else
            {
                int remaining=(before?.Quantity??0)-consumed;
                after=remaining>0?new GeneticInventorySlot(address,before!.MaterialId,remaining):null;
            }
            if(before==after)continue;
            var change=new InventorySlotChange(address,before,after);
            changes[address]=change;
        }
        var inventoryPlan=new GeneticInventoryPlan(transactionId,HostEngineeringAddress.AdapterId,baseline.Revision,
            changes.Values.OrderBy(c=>c.Address.ContainerId,StringComparer.Ordinal)
                .ThenBy(c=>c.Address.SlotId,StringComparer.Ordinal).ToArray());
        if(!GeneticInventoryValidation.TryProject(baseline,inventoryPlan,out var projected)||projected==null)
            return Reject(request,HostGameteErrors.InvalidState,raw.Revision,fee:fee);

        var outputPlans=new List<HostGameteOutputPlan>(drafts.Count);
        var outputPayloads=new List<HostGameteOutputPayload>(drafts.Count);
        for(int i=0;i<drafts.Count;i++)
        {
            var draft=drafts[i];
            string? nodeId=draft.InheritLineage?null:HostStableIdentity.Derive(secret,"gamete-engineering-node",
                saveId,request.RequestId,i.ToString(CultureInfo.InvariantCulture));
            if(nodeId!=null&&current.Lineage.TryGet(nodeId,out _))
                return Reject(request,HostGameteErrors.PlanChanged,raw.Revision,fee:fee);
            string? familyId=draft.InheritLineage?null:HostStableIdentity.Derive(secret,
                "gamete-engineering-family",saveId,request.RequestId,i.ToString(CultureInfo.InvariantCulture));
            string kind=draft.Record.Material.Kind.ToString();
            string templateItemId=outputTemplates[i].QualifiedItemId;
            var outputPayload=new HostGameteOutputPayload(outputIds[i],kind,
                draft.Record.Material.Identity.SpeciesId,templateItemId,draft.Record.Material.Ploidy,nodeId);
            var details=BuildResultDetails(kind,draft.Record,templateItemId);
            var preview=HostEngineeringPreviewProjection.FilterResult(details,request.Visibility)!;
            outputPlans.Add(new HostGameteOutputPlan(outputPayload,preview,outputTemplates[i],draft.Record,nodeId,
                familyId,transactionId+":out:"+i.ToString(CultureInfo.InvariantCulture),draft.InheritLineage,
                draft.Fusion,draft.Parents));
            outputPayloads.Add(outputPayload);
        }

        var physicalWrites=new List<HostEngineeringPhysicalWrite>();
        foreach(var change in changes.Values.OrderBy(c=>c.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(c=>c.Address.SlotId,StringComparer.Ordinal))
        {
            if(change.Address.AdapterId!=HostEngineeringAddress.AdapterId||
                !HostEngineeringAddress.TryParseSlotIndex(change.Address.SlotId,out int slotIndex))
                return Reject(request,HostGameteErrors.ContainerUnavailable,raw.Revision,fee:fee);
            var initial=view.FindSlot(change.Address);
            bool initialEmpty=initial==null||initial.Empty;
            string? expectedItem=initialEmpty?null:initial!.ItemId;
            int expectedQuantity=initialEmpty?0:initial!.Quantity;
            string? expectedFingerprint=initialEmpty?null:initial!.Fingerprint;
            string? expectedBinding=initialEmpty?null:initial!.BindingRaw;
            string? expectedCarrierBinding=initialEmpty?null:initial!.CarrierBindingRaw;
            int outputIndex=-1;
            for(int i=0;i<outputIds.Length;i++)if(outputAddresses[i]==change.Address){outputIndex=i;break;}
            if(outputIndex>=0)
            {
                physicalWrites.Add(new HostEngineeringPhysicalWrite(change.Address,HostEngineeringAddress.PlayerPublic,
                    slotIndex,HostEngineeringPhysicalWriteKind.CreateResult,expectedItem,expectedQuantity,
                    expectedFingerprint,expectedBinding,expectedCarrierBinding,1,outputTemplates[outputIndex].QualifiedItemId,
                    outputTemplates[outputIndex],false,outputIds[outputIndex],null)
                {
                    AfterKind=drafts[outputIndex].Record.Material.Kind
                });
            }
            else if(change.After==null)
            {
                physicalWrites.Add(new HostEngineeringPhysicalWrite(change.Address,HostEngineeringAddress.PlayerPublic,
                    slotIndex,HostEngineeringPhysicalWriteKind.Remove,expectedItem,expectedQuantity,
                    expectedFingerprint,expectedBinding,expectedCarrierBinding,0,null,null,false,null,null));
            }
            else
            {
                physicalWrites.Add(new HostEngineeringPhysicalWrite(change.Address,HostEngineeringAddress.PlayerPublic,
                    slotIndex,HostEngineeringPhysicalWriteKind.ReduceQuantity,expectedItem,expectedQuantity,
                    expectedFingerprint,expectedBinding,expectedCarrierBinding,change.After.Quantity,null,null,false,null,null));
            }
        }

        // 兼容 a740 事件载荷的非空关联字段（不是 EngineeringTraceStore 的引用）；
        // 新事务使用真实事务 ID，且不再作为公共结果 TraceId 返回。
        string correlationId=transactionId;
        var time=new GeneticTime("stardew:"+saveId,checked(env.GameDay*10000L+env.TimeOfDay));
        int moneyAfter=moneyBefore-fee.FinalCost;
        var newViability=new HostGametePlanDetails(Array.AsReadOnly(consumptions),outputPlans.AsReadOnly(),viability,failureReasons);
        string planToken=ComputePlanToken(raw.Revision,core.EffectiveRuleFingerprint??"",
            HostEngineeringRequestFingerprint.ComputePlanContent(request),view.ComputeHash(),inventoryPlan,
            fee,moneyBefore,request.Operation,outputPayloads);
        var payload=new HostGameteEventPayload("gamete",core.EffectiveRuleFingerprint??"",request.RequestId,
            HostEngineeringRequestFingerprint.Compute(request),(int)request.Operation,source.MaterialId,correlationId,
            Array.AsReadOnly(consumptions),outputPayloads.AsReadOnly(),Array.Empty<HostEngineeringPlainChange>(),
            fee.FinalCost,moneyBefore,moneyAfter,inventoryPlan,time,planToken);
        string payloadJson=JsonSerializer.Serialize(payload);
        string txFingerprint=HostStableIdentity.Fingerprint("sg-gamete-engineering-tx-v1",transactionId,payloadJson);

        Func<CoreSaveState,bool> apply=s=>
        {
            foreach(var input in inputByMaterial.Values)
            {
                var actual=s.Lifecycle.Find(input.MaterialId);
                if(actual==null||actual.Record.MaterialId!=input.MaterialId||actual.Quantity<input.Quantity)
                    return false;
            }
            var parentRecordsForApply=inputByMaterial.ToDictionary(p=>p.Key,p=>p.Value.Record,StringComparer.Ordinal);
            int consumeIndex=0;
            foreach(var consumption in consumptions)
            {
                if(!s.Lifecycle.ConsumeBatch(consumption.MaterialId,consumption.Quantity,time,
                    transactionId+":consume:"+consumeIndex.ToString(CultureInfo.InvariantCulture)))return false;
                consumeIndex++;
            }
            foreach(var output in outputPlans)
            {
                try
                {
                    GeneticRecord registered;
                    if(output.InheritLineage)
                    {
                        registered=output.Draft;
                    }
                    else if(output.Fusion)
                    {
                        if(output.LineageParentMaterialIds.Count!=2||
                            !parentRecordsForApply.TryGetValue(output.LineageParentMaterialIds[0],out var first)||
                            !parentRecordsForApply.TryGetValue(output.LineageParentMaterialIds[1],out var second))
                            return false;
                        registered=new OffspringRegistration(s.Lineage).RegisterFusion(
                            new FusionResult(FusionStatus.Formed,output.Draft),output.LineageNodeId!,
                            "core.engineering.gamete_fusion",first,second,output.NewFamilyId);
                    }
                    else
                    {
                        if(output.LineageParentMaterialIds.Count<1||
                            !parentRecordsForApply.TryGetValue(output.LineageParentMaterialIds[0],out var parent)||
                            output.LineageNodeId==null)
                            return false;
                        registered=s.Lineage.Descend(output.Draft,output.LineageNodeId,
                            output.Draft.Annotations.Origin?.OperationId??"core.engineering.gamete",
                            LineageOperation.Engineering,new[]{parent},output.NewFamilyId,
                            HybridFamilyPolicy.NewFamily);
                    }
                    s.Lifecycle.Track(registered,output.Payload.MaterialId,1,time,output.TrackEventId);
                }
                catch(Exception){return false;}
            }
            return true;
        };

        if(!core.TryRestoreSave(saveId,raw,out var candidate)||candidate==null)
            return Reject(request,HostGameteErrors.InvalidState,raw.Revision,fee:fee,gamete:newViability);
        bool applied;
        try{applied=apply(candidate);}
        catch(Exception){applied=false;}
        if(!applied||!GeneticInventoryValidation.MatchesLifecycle(projected,candidate.Lifecycle))
            return Reject(request,HostGameteErrors.PlanChanged,raw.Revision,fee:fee,gamete:newViability);
        CoreSaveSnapshot next;
        try{next=candidate.Export(raw.Revision+1);}
        catch(Exception){return Reject(request,HostGameteErrors.InvalidState,raw.Revision,fee:fee,gamete:newViability);}
        if(!core.TryRestoreSave(saveId,next,out _))
            return Reject(request,HostGameteErrors.InvalidState,raw.Revision,fee:fee,gamete:newViability);
        string planTokenFinal=JsonSerializer.Deserialize<HostGameteEventPayload>(payloadJson)?.PlanToken??planToken;
        var primary=outputPlans[0];
        var primaryDetails=BuildResultDetails(primary.Payload.Kind,primary.Draft,primary.Payload.QualifiedItemId);
        var phenotype=request.Operation==HostEngineeringOperation.GameteFusion
            ?HostEngineeringPhenotypeProjection.Build(core,HostEngineeringOperation.GameteFusion,null,
                primary.Draft,request.Visibility)
            :new HostEngineeringPhenotypePrediction(HostEngineeringPhenotypePredictionStatus.Unknown,
                HostEngineeringPhenotypeProjection.ExtractionRequiresRecipient);
        return new HostEngineeringPlan
        {
            Prepared=true,Blocked=false,Unlocked=true,Operation=request.Operation,CoreRevision=raw.Revision,
            Baseline=baseline,Projected=projected,Inventory=inventoryPlan,
            Core=new PreparedTransaction(transactionId,txFingerprint,raw.Revision,CoreSaveCodec.Encode(next))
            {
                Events=Array.AsReadOnly(new[]{new GeneticEventDraft(HostGameteEvents.Engineering,
                    primary.Payload.MaterialId,payloadJson)})
            },
            ApplyCore=apply,Events=Array.AsReadOnly(new[]{new GeneticEventDraft(HostGameteEvents.Engineering,
                primary.Payload.MaterialId,payloadJson)}),TransactionId=transactionId,
            TransactionFingerprint=txFingerprint,RequestFingerprint=HostEngineeringRequestFingerprint.Compute(request),
            PlanToken=planTokenFinal,ResultId=primary.Payload.MaterialId,ResultKind=primary.Payload.Kind,
            ResultItemId=primary.Payload.QualifiedItemId,ResultSpeciesId=primary.Payload.SpeciesId,TraceId=null,
            EventPayloadJson=payloadJson,ResultDetails=primaryDetails,
            Target=new HostEngineeringSlotRef(HostEngineeringAddress.PlayerPublic,ParseSlotIndex(outputAddresses[0].SlotId)
                .ToString(CultureInfo.InvariantCulture)),
            Fee=fee,SourceMaterialCost=consumptions.Sum(c=>c.Quantity),BlankCarrierCost=0,LoadedCarrierCost=0,
            MoneyBefore=moneyBefore,MoneyAfter=moneyAfter,Time=time,PlainChanges=Array.Empty<HostEngineeringPlainChange>(),
            PhysicalWrites=physicalWrites.AsReadOnly(),CarrierConsumptions=Array.Empty<HostEngineeringCarrierConsumptionPayload>(),
            BeforeBank=HostGeneBankState.Empty,AfterBank=HostGeneBankState.Empty,BankChanged=false,
            BeforeView=view,AfterView=view,Request=request,Gamete=newViability,PhenotypePrediction=phenotype
        };
    }

    private string? FindGameteItem(string speciesId)=>HostGameteItems.Find(core.Bindings,speciesId);

    private static HostEngineeringResultDetails BuildResultDetails(string kind,GeneticRecord record,string itemId)
    {
        var material=record.Material;
        return new HostEngineeringResultDetails(kind,material.Identity.SpeciesId,material.Ploidy,null,itemId,
            null,null,Array.Empty<HostEngineeringChangePreview>())
        {
            Chromosomes=new ReadOnlyDictionary<int,int>(
                new Dictionary<int,int>(material.Chromosomes)),
            Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(material.Genes.ToDictionary(pair=>pair.Key,
                pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal)),
            CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(material.CopyIndices.ToDictionary(pair=>pair.Key,
                pair=>(IReadOnlyList<int>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal))
        };
    }

    private static int ParseSlotIndex(string slot)=>int.TryParse(slot,NumberStyles.None,CultureInfo.InvariantCulture,out int index)?index:int.MaxValue;

    private static string? ValidateShape(HostEngineeringRequest request)
    {
        if(request.CarrierDefinitionId!=null||request.BlankCarrier!=null||
            request.Replacements is {Count:>0}||request.Output!=null)
            return HostEngineeringErrors.InvalidRequest;
        static bool IsUnsetPosition(HostEngineeringRequest r)=>r.CopyPosition==-1&&r.DonorCopyPosition==-1&&r.ChromosomeNumber==-1;
        switch(request.Operation)
        {
            case HostEngineeringOperation.GameteExtraction:
                if(string.IsNullOrWhiteSpace(request.Role)||request.Donor!=null||request.Partner!=null||
                    request.LocusId!=null||!IsUnsetPosition(request))return HostEngineeringErrors.InvalidRequest;
                break;
            case HostEngineeringOperation.ChromosomeDeletion:
            case HostEngineeringOperation.ChromosomeExtraction:
                if(request.Source==null||request.Donor!=null||request.Partner!=null||request.LocusId!=null||
                    request.ChromosomeNumber<0||request.CopyPosition<0||request.DonorCopyPosition!=-1)
                    return HostEngineeringErrors.InvalidRequest;
                break;
            case HostEngineeringOperation.ChromosomeInsertion:
                if(request.Donor==null||request.Partner!=null||request.LocusId!=null||
                    request.ChromosomeNumber<0||request.CopyPosition!=-1||request.DonorCopyPosition<0)
                    return HostEngineeringErrors.InvalidRequest;
                break;
            case HostEngineeringOperation.GameteUnrestriction:
                if(request.Donor!=null||request.Partner!=null||request.LocusId!=null||!IsUnsetPosition(request))
                    return HostEngineeringErrors.InvalidRequest;
                break;
            case HostEngineeringOperation.GameteFusion:
                if(request.Partner==null||request.Donor!=null||request.LocusId!=null||!IsUnsetPosition(request))
                    return HostEngineeringErrors.InvalidRequest;
                break;
            case HostEngineeringOperation.LocusExtraction:
            case HostEngineeringOperation.LocusDeletion:
                if(request.Donor!=null||request.Partner!=null||string.IsNullOrWhiteSpace(request.LocusId)||
                    request.CopyPosition<0||request.DonorCopyPosition!=-1||request.ChromosomeNumber!=-1)
                    return HostEngineeringErrors.InvalidRequest;
                break;
            case HostEngineeringOperation.LocusInsertion:
            case HostEngineeringOperation.AlleleReplacement:
                if(request.Donor==null||request.Partner!=null||string.IsNullOrWhiteSpace(request.LocusId)||
                    request.CopyPosition<0||request.DonorCopyPosition<0||request.ChromosomeNumber!=-1)
                    return HostEngineeringErrors.InvalidRequest;
                break;
            default:return HostEngineeringErrors.InvalidRequest;
        }
        return null;
    }

    private bool TryResolveInput(HostEngineeringInventoryView view,CoreSaveState current,
        HostEngineeringSlotRef? reference,bool gameteInput,string? extractionRole,
        out HostEngineeringInput input,out string? error)
    {
        input=null!;error=null;
        if(reference==null||string.IsNullOrWhiteSpace(reference.Container)||
            !HostEngineeringAddress.TryNormalizeRequestContainer(reference.Container,playerContainer,out string publicId)||
            publicId!=HostEngineeringAddress.PlayerPublic)
        {
            error=HostGameteErrors.UnsupportedContainer;
            return false;
        }
        if(!HostEngineeringAddress.TryParseSlotIndex(reference.Slot,out _))
        {
            error=HostEngineeringErrors.InvalidRequest;
            return false;
        }
        var slot=view.FindSlot(publicId,reference.Slot);
        if(slot==null||slot.Empty||slot.Invalid||slot.TrackedKind!=HostEngineeringTrackedKind.Material||
            string.IsNullOrWhiteSpace(slot.TrackedId)||string.IsNullOrWhiteSpace(slot.BindingRaw)||
            string.IsNullOrWhiteSpace(slot.ItemId))
        {
            error=HostGameteErrors.SourceChanged;
            return false;
        }
        var tracked=current.Lifecycle.Find(slot.TrackedId);
        if(tracked==null||tracked.Record.MaterialId!=slot.TrackedId||tracked.Quantity!=slot.Quantity||
            tracked.State is not ("core.active" or "core.stored")||tracked.BiologicalStatus!=BiologicalStatus.Unknown)
        {
            error=HostGameteErrors.SourceChanged;
            return false;
        }
        var speciesId=tracked.Record.Material.Identity.SpeciesId;
        var kind=tracked.Record.Material.Kind;
        if(string.IsNullOrWhiteSpace(speciesId)||tracked.Record.MaterialId!=slot.TrackedId||
            slot.MaterialKind!=kind||!string.Equals(slot.SpeciesId,speciesId,StringComparison.Ordinal)||
            string.IsNullOrWhiteSpace(slot.BindingRaw))
        {
            error=HostGameteErrors.SourceChanged;
            return false;
        }
        if(gameteInput)
        {
            if(kind!=GeneticMaterialKind.Gamete)
            {
                error=HostGameteErrors.MaterialType;
                return false;
            }
            if(!string.Equals(HostGameteItems.Find(core.Bindings,speciesId),slot.ItemId,StringComparison.Ordinal))
            {
                error=HostGameteErrors.SourceChanged;
                return false;
            }
        }
        else
        {
            if(kind!=GeneticMaterialKind.Individual)
            {
                error=HostGameteErrors.MaterialType;
                return false;
            }
            var roleMapping=string.IsNullOrWhiteSpace(extractionRole)?null:
                core.Bindings.Find("stardew",slot.ItemId!,extractionRole!);
            if(roleMapping==null||roleMapping.CarrierDefinitionId!=null||
                !string.Equals(roleMapping.SpeciesId,speciesId,StringComparison.Ordinal)||
                string.Equals(extractionRole,MaterialRoles.Gamete,StringComparison.Ordinal))
            {
                error=HostEngineeringErrors.RoleInvalid;
                return false;
            }
        }
        var resolved=MaterialBindingCodec.Resolve(slot.BindingRaw,saveId,slot.Quantity,current.Lifecycle.Find,
            speciesId,kind);
        if(resolved.Status!=MaterialBindingStatus.Resolved||resolved.Material==null||
            resolved.Material.Record.MaterialId!=tracked.Record.MaterialId)
        {
            error=HostGameteErrors.SourceChanged;
            return false;
        }
        if(core.Validation.Validate(tracked.Record).Count!=0)
        {
            error=HostGameteErrors.InvalidState;
            return false;
        }
        var registered=core.Permissions.Export();
        if(tracked.Record.Annotations.Permissions.Any(permission=>
            !registered.Contains(permission,StringComparer.Ordinal)))
        {
            error=HostGameteErrors.InvalidState;
            return false;
        }
        input=new HostEngineeringInput(slot,slot.Address,slot.TrackedId!,slot.Quantity,slot.ItemId!,tracked.Record);
        return true;
    }

    private int RandomSeed(string domain,HostEngineeringRequest request,string primaryMaterialId,
        string? secondaryMaterialId,long coreRevision)
    {
        var payload=Encoding.UTF8.GetBytes(string.Join("\u001f",new[]{
            "sg-gamete-random-v1",domain,saveId,coreRevision.ToString(CultureInfo.InvariantCulture),
            request.Operation.ToString(),primaryMaterialId,secondaryMaterialId??string.Empty,
            request.Role??string.Empty,request.LocusId??string.Empty,
            request.CopyPosition.ToString(CultureInfo.InvariantCulture),
            request.ChromosomeNumber.ToString(CultureInfo.InvariantCulture),
            request.DonorCopyPosition.ToString(CultureInfo.InvariantCulture)
        }));
        var combined=new byte[secret.Length+payload.Length];
        Buffer.BlockCopy(secret,0,combined,0,secret.Length);
        Buffer.BlockCopy(payload,0,combined,secret.Length,payload.Length);
        return BitConverter.ToInt32(SHA256.HashData(combined),0);
    }

    private static string ComputePlanToken(long coreRevision,string rules,string requestContent,string viewHash,
        GeneticInventoryPlan inventoryPlan,HostEngineeringFeeQuote fee,int moneyBefore,
        HostEngineeringOperation operation,IReadOnlyList<HostGameteOutputPayload> outputs)
    {
        var payload=new
        {
            Format="sg-gamete-plan-v1",CoreRevision=coreRevision,Rules=rules,
            RequestFingerprint=requestContent,ViewHash=viewHash,Inventory=inventoryPlan,
            Fee=fee.FinalCost,Base=fee.BaseCost,Surcharge=fee.ModificationSurchargeTotal,
            Multiplier=fee.Multiplier,Modifications=fee.ModificationCount,
            Policies=fee.Policies.Select(p=>new{p.PolicyId,p.Version,p.Multiplier,p.Active,p.Effective}).ToArray(),
            MoneyBefore=moneyBefore,Operation=(int)operation,
            Outputs=outputs.Select(output=>new{output.MaterialId,output.Kind,output.SpeciesId,output.QualifiedItemId,
                output.Ploidy}).ToArray()
        };
        return HostGameteEvents.PlanPrefix+Convert.ToHexString(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(payload))).ToLowerInvariant();
    }

    private sealed record HostEngineeringInput(HostEngineeringSlotData Slot,InventoryAddress Address,
        string MaterialId,int Quantity,string ItemId,GeneticRecord Record);
}

/// <summary>完整配子工程恢复日志只读白名单：精确核对事件载荷、消耗/产物、库存计划与地址，不授予写入权限。</summary>
internal static class HostGameteIntentValidation
{
    internal static bool IsGameteEngineeringInventoryOnly(JointInventoryIntent? intent)
    {
        if(intent?.Core?.Events is not {Count:1} events||events[0] is not { } evt||
            evt.Type!=HostGameteEvents.Engineering||intent.Inventory is not { } plan||
            plan.AdapterId!=HostEngineeringAddress.AdapterId||plan.TransactionId!=intent.Core.Id||
            string.IsNullOrWhiteSpace(evt.SubjectId)||string.IsNullOrWhiteSpace(evt.Payload))
            return false;
        try
        {
            var payload=JsonSerializer.Deserialize<HostGameteEventPayload>(evt.Payload);
            if(payload==null||payload.Kind!="gamete"||payload.Plan==null||
                payload.Plan.TransactionId!=plan.TransactionId||payload.Plan.AdapterId!=plan.AdapterId||
                payload.Plan.ExpectedRevision!=plan.ExpectedRevision||
                !payload.Plan.Changes.SequenceEqual(plan.Changes)||
                !Enum.IsDefined(typeof(HostEngineeringOperation),payload.Operation)||
                !HostEngineeringOperationTaxonomy.IsGameteEngineering((HostEngineeringOperation)payload.Operation)||
                string.IsNullOrWhiteSpace(payload.RequestId)||string.IsNullOrWhiteSpace(payload.RequestFingerprint)||
                string.IsNullOrWhiteSpace(payload.RulesRevision)||string.IsNullOrWhiteSpace(payload.SourceId)||
                string.IsNullOrWhiteSpace(payload.TraceId)||!payload.PlanToken.StartsWith(HostGameteEvents.PlanPrefix,StringComparison.Ordinal)||
                payload.Consumptions==null||payload.Outputs==null||payload.Outputs.Count==0||
                payload.PlainChanges==null||payload.PlainChanges.Count!=0||
                payload.GoldCost<0||payload.MoneyBefore<0||payload.MoneyAfter<0||
                payload.MoneyAfter>payload.MoneyBefore||payload.MoneyBefore-payload.MoneyAfter!=payload.GoldCost)
                return false;
            var consumptionByMaterial=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var consumption in payload.Consumptions)
            {
                if(consumption==null||string.IsNullOrWhiteSpace(consumption.MaterialId)||
                    consumption.Quantity<=0||
                    !consumptionByMaterial.TryAdd(consumption.MaterialId,consumption.Quantity))
                    return false;
            }
            if(consumptionByMaterial.Count==0||!consumptionByMaterial.ContainsKey(payload.SourceId))
                return false;
            var outputs=new HashSet<string>(StringComparer.Ordinal);
            foreach(var output in payload.Outputs)
            {
                if(output==null||string.IsNullOrWhiteSpace(output.MaterialId)||
                    string.IsNullOrWhiteSpace(output.SpeciesId)||
                    string.IsNullOrWhiteSpace(output.QualifiedItemId)||
                    output.Kind is not ("Gamete" or "Individual")||output.Ploidy<0||
                    !outputs.Add(output.MaterialId)||consumptionByMaterial.ContainsKey(output.MaterialId))
                    return false;
            }
            if(!outputs.Contains(evt.SubjectId)||payload.Outputs[0].MaterialId!=evt.SubjectId)
                return false;
            var seenAddresses=new HashSet<InventoryAddress>();
            var beforeById=new Dictionary<string,int>(StringComparer.Ordinal);
            var consumedSoFar=new Dictionary<string,int>(StringComparer.Ordinal);
            var outputSeen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var change in plan.Changes)
            {
                if(change==null||change.Address==null||!ValidPlayerSlot(change.Address)||
                    !seenAddresses.Add(change.Address)||
                    change.OutputQuality!=null||change.OutputFlowerColor!=null||change.Before==change.After)
                    return false;
                if(change.Before!=null)
                {
                    if(change.Before.Address!=change.Address||change.Before.Quantity<=0||
                        string.IsNullOrWhiteSpace(change.Before.MaterialId)||
                        !consumptionByMaterial.ContainsKey(change.Before.MaterialId)||
                        !beforeById.TryAdd(change.Before.MaterialId,change.Before.Quantity))
                        return false;
                }
                if(change.After!=null)
                {
                    if(change.After.Address!=change.Address||change.After.Quantity<=0||
                        string.IsNullOrWhiteSpace(change.After.MaterialId))
                        return false;
                    if(outputs.Contains(change.After.MaterialId))
                    {
                        if(change.After.Quantity!=1||!outputSeen.Add(change.After.MaterialId))
                            return false;
                    }
                    else if(!consumptionByMaterial.ContainsKey(change.After.MaterialId))
                        return false;
                }
                if(change.Before!=null)
                {
                    int consumed=consumedSoFar.GetValueOrDefault(change.Before.MaterialId);
                    int after=change.After!=null&&change.After.MaterialId==change.Before.MaterialId
                        ?change.After.Quantity:0;
                    int left=change.Before.Quantity-after;
                    if(left<=0||after!=0&&after>=change.Before.Quantity)return false;
                    consumedSoFar[change.Before.MaterialId]=consumed+left;
                }
            }
            foreach(var pair in consumptionByMaterial)
                if(consumedSoFar.GetValueOrDefault(pair.Key)!=pair.Value)return false;
            foreach(var output in outputs)
                if(!outputSeen.Contains(output))return false;
            return true;
        }
        catch(JsonException){return false;}
        catch(InvalidOperationException){return false;}
        catch(NotSupportedException){return false;}
    }

    private static bool ValidPlayerSlot(InventoryAddress address)
    {
        if(address.AdapterId!=HostEngineeringAddress.AdapterId||
            address.ContainerId==null||!address.ContainerId.StartsWith("player:",StringComparison.Ordinal)||
            !HostEngineeringAddress.TryParseSlotIndex(address.SlotId,out _))return false;
        string id=address.ContainerId["player:".Length..];
        return long.TryParse(id,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out long parsed)&&
            parsed.ToString(CultureInfo.InvariantCulture)==id;
    }

    internal static HostGameteEventPayload? ReadPayload(GeneticEvent? evt)
    {
        if(evt==null||evt.Type!=HostGameteEvents.Engineering||string.IsNullOrWhiteSpace(evt.Payload))
            return null;
        try{return JsonSerializer.Deserialize<HostGameteEventPayload>(evt.Payload);}
        catch(JsonException){return null;}
    }
}
