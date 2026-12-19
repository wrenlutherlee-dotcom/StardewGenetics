using System.Collections.ObjectModel;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

internal static class B72TestSupport
{
    internal const string Sweetness="StardewGenetics.Base.effect.sweetness";
    internal const string Acidity="StardewGenetics.Base.effect.acidity";
    internal const string Aroma="StardewGenetics.Base.effect.aroma";
    internal const string Spiciness="StardewGenetics.Base.effect.spiciness";
    internal const string Nutrition="StardewGenetics.Base.effect.nutrition_multiplier";
    internal const string Healing="StardewGenetics.Base.effect.healing_multiplier";
    internal const string Market="StardewGenetics.Base.effect.market_value_multiplier";
    internal const string Yield="StardewGenetics.Base.effect.yield_bonus";
    internal const string Growth="StardewGenetics.Host.effect.growth_speed";

    internal static (GeneticsCore Core,GeneticsCatalog Catalog) LoadOfficial()=>B2TestSupport.LoadOfficial();

    internal static EvaluationRuleSet OfficialRuleSet()
    {
        var asset=BaseEvaluationContent.LoadAsset(B2TestSupport.BaseDirectory());
        var result=EvaluationContentValidator.Validate(asset,BaseEvaluationContent.OfficialKnownEffectIds());
        if(result.Diagnostics.Count!=0)
            throw new InvalidOperationException("Official evaluation content invalid: "+string.Join("; ",result.Diagnostics));
        return result.RuleSet;
    }

    internal static EvaluationService OfficialService()=>new(OfficialRuleSet);

    internal static GeneticRecord SpeciesRecord(GeneticsCore core,string slug="parsnip")=>
        core.InitialMaterials.Create(BaseOfficialContent.SpeciesIdFor(slug));

    internal static GenomeSchema SchemaFor(GeneticsCatalog catalog,GeneticRecord record)=>
        catalog.Schemas.Single(schema=>
            string.Equals(schema.Identity.Id,record.Material.Identity.Schema.Id,StringComparison.Ordinal)&&
            schema.Identity.Version==record.Material.Identity.Schema.Version);

    internal static GeneticRecord WithMaterialId(GeneticRecord record,string id)=>
        record with {MaterialId=id};

    internal static GeneticRecord WithGenes(GeneticRecord source,
        params (string Locus,string[] Alleles)[] overrides)
    {
        var genes=source.Material.Genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        foreach(var pair in overrides)
            genes[pair.Locus]=Array.AsReadOnly(pair.Alleles.ToArray());
        var readonlyGenes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes);
        return source with {Material=source.Material with {Genes=readonlyGenes}};
    }

    internal static (string Locus,string First,string Second)[] TwoHeterozygousLociOnSameChromosome(
        GenomeSchema schema)
    {
        foreach(var chromosome in schema.Chromosomes.OrderBy(item=>item.Number))
        {
            var loci=schema.Loci.Where(locus=>locus.Chromosome==chromosome.Number&&locus.Alleles.Count>=2)
                .OrderBy(locus=>locus.Id,StringComparer.Ordinal).ToArray();
            if(loci.Length>=2)
                return new[]
                {
                    (loci[0].Id,loci[0].Alleles[0].Id,loci[0].Alleles[1].Id),
                    (loci[1].Id,loci[1].Alleles[0].Id,loci[1].Alleles[1].Id)
                };
        }
        throw new InvalidOperationException("No chromosome with two heterozygous candidate loci was found.");
    }

    internal static (GeneticRecord Original,GeneticRecord EquivalentSwapped,GeneticRecord PhaseDifferent)
        PhaseVariants(GeneticsCore core,GeneticsCatalog catalog,string slug="parsnip")
    {
        var baseRecord=SpeciesRecord(core,slug);
        var schema=SchemaFor(catalog,baseRecord);
        var loci=TwoHeterozygousLociOnSameChromosome(schema);
        var first=loci[0];
        var second=loci[1];
        var original=WithGenes(baseRecord,
            (first.Locus,new[]{first.First,first.Second}),
            (second.Locus,new[]{second.First,second.Second}));
        var swappedBoth=WithGenes(original,
            (first.Locus,new[]{first.Second,first.First}),
            (second.Locus,new[]{second.Second,second.First}));
        var swappedOne=WithGenes(original,
            (first.Locus,new[]{first.Second,first.First}),
            (second.Locus,new[]{second.First,second.Second}));
        return (original,swappedBoth,swappedOne);
    }

    internal static TastingStackItemView ItemView(
        string qualifiedItemId="(O)24",
        string name="Parsnip",
        int quality=0,
        uint? color=null,
        string orderData="",
        int maximumStackSize=999,
        bool supported=true,
        string runtimeType="StardewValley.Object",
        params (string Key,string Value)[] modData)=>
        new(supported,runtimeType,qualifiedItemId,name,quality,color,orderData,maximumStackSize,
            modData.Select(pair=>new KeyValuePair<string,string>(pair.Key,pair.Value)).ToArray());

    internal static HostStackView ToHostView(TastingStackItemView item)=>new(
        item.Supported,item.RuntimeType,item.QualifiedItemId,item.Name,item.Quality,item.Color,
        item.OrderData,item.MaximumStackSize,item.ModData);

    internal static bool TryStackFingerprint(GeneticsCore core,GeneticsCatalog catalog,
        TastingStackItemView item,GeneticRecord record,out string? fingerprint,bool validated=true)
    {
        var schema=SchemaFor(catalog,record);
        bool ok=TastingStackFingerprint.TryCreate(new TastingStackInput(item,record,schema,validated),
            out var identity,out _);
        fingerprint=identity?.Fingerprint;
        return ok&&identity!=null;
    }

    internal static string Fingerprint(GeneticsCore core,GeneticsCatalog catalog,
        TastingStackItemView item,GeneticRecord record)
    {
        if(!TryStackFingerprint(core,catalog,item,record,out var fingerprint))
            throw new InvalidOperationException("Expected valid stack fingerprint.");
        return fingerprint!;
    }

    internal static TastingPreEatSnapshot Snapshot(GeneticsCore core,GeneticsCatalog catalog,
        GeneticRecord record,string playerId="1001",string saveId="save-a",int day=12,
        int stack=1,string? itemId=null,string displayName="Parsnip",
        TastingStackItemView? itemView=null,
        EvaluationPhenotypeInput? phenotype=null,
        params (string EffectId,decimal Value)[] effects)
    {
        itemView??=ItemView(modData:(TastingContract.MaterialBindingKey,"binding"));
        string stable=TastingStackFingerprint.TryComputeItemFingerprint(itemView)
            ??throw new InvalidOperationException("Invalid item view.");
        bool ok=TastingStackFingerprint.TryCreate(new TastingStackInput(itemView,record,
            SchemaFor(catalog,record),true),out var identity,out _);
        if(!ok||identity==null)throw new InvalidOperationException("Invalid stack fingerprint.");
        var input=phenotype??Phenotype(effects);
        return new TastingPreEatSnapshot(playerId,saveId,day,itemId??itemView.QualifiedItemId,displayName,
            itemView.RuntimeType,stack,stable,record.MaterialId??"material-a",record.Material.Identity.SpeciesId,
            null,identity,input);
    }

    internal static EvaluationPhenotypeInput Phenotype(params (string EffectId,decimal Value)[] effects)=>
        EvaluationPhenotypeInput.Trusted(effects.ToDictionary(item=>item.EffectId,
            item=>PhenotypeEntry.Numeric(item.Value),StringComparer.Ordinal));

    internal static TastingEatEvidence Evidence(TastingPreEatSnapshot snapshot,
        bool vanilla=true,bool payloadIdentity=true,bool payloadUnbound=true,int? slotAfter=null,
        bool? remainingVerified=true,string? playerId=null,string? saveId=null)=>
        new(playerId??snapshot.PlayerId,saveId??snapshot.SaveId,vanilla,payloadIdentity,payloadUnbound,
            slotAfter??(snapshot.StackAtCapture>1?snapshot.StackAtCapture-1:0),remainingVerified);

    internal static TastingKnowledge Knowledge(params (string EffectId,decimal Value)[] effects)
    {
        var ruleSet=OfficialRuleSet();
        var ranges=TastingEffectRanges.FromCatalog(LoadOfficial().Catalog);
        var service=new EvaluationService(()=>ruleSet);
        var projection=TastingSensoryProjector.Project(ruleSet,Phenotype(effects),
            EvaluationSubject.RawMaterial(BaseOfficialContent.ParsnipSpeciesId,"(O)24",null),
            new EvaluationContext(BaseEvaluationContent.FreshEatingUseId,EvaluationAuthority.HostAuthoritative,
                2,"save-a",false),ranges,service);
        if(!projection.Success||projection.Knowledge==null)
            throw new InvalidOperationException("Knowledge projection failed: "+projection.Error);
        return projection.Knowledge;
    }

    internal static TastingMutationResult Record(TastingPersistenceController controller,string playerId,
        int day,TastingStackIdentity identity,TastingKnowledge knowledge,int maxRecords=16384)=>
        controller.TryRecord(playerId,day,maxRecords,identity,knowledge);

    internal static TastingPersistenceController LoadedHostController(out List<string> writes,
        string? raw=null,int retryIntervalTicks=2)
    {
        var recorded=new List<string>();
        writes=recorded;
        var controller=new TastingPersistenceController(retryIntervalTicks);
        controller.LoadHost(()=>raw,encoded=>recorded.Add(encoded),out _);
        return controller;
    }
}
