using StardewGenetics.Core.Materials;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B72TastingStackTests
{
    [Fact]
    public void StackFingerprintIsDeterministicVersionedAndIgnoresQuantitySlotAndIdentity()
    {
        var (core,catalog)=B72TestSupport.LoadOfficial();
        var record=B72TestSupport.WithMaterialId(B72TestSupport.SpeciesRecord(core),"material-a");
        var view=B72TestSupport.ItemView(
            modData:new (string,string)[]{
                ("Zeta","last"),("Alpha","first"),
                (TastingContract.MaterialBindingKey,"binding-a"),
                (TastingContract.CarrierBindingKey,"carrier-a")});
        string first=B72TestSupport.Fingerprint(core,catalog,view,record);
        string second=B72TestSupport.Fingerprint(core,catalog,view,record);
        Assert.Equal(first,second);
        Assert.Equal(64,first.Length);
        Assert.Equal(1,TastingContract.StackFingerprintVersion);
        Assert.Equal(TastingContract.StackFingerprintVersion,
            TastingStackFingerprint.TryCreate(new TastingStackInput(view,record,
                B72TestSupport.SchemaFor(catalog,record),true),out var identity,out _)?identity!.Version:0);

        var reorderedModData=B72TestSupport.ItemView(
            modData:new (string,string)[]{
                ("Alpha","first"),("Zeta","last"),
                (TastingContract.MaterialBindingKey,"binding-b"),
                (TastingContract.CarrierBindingKey,"carrier-b")});
        Assert.Equal(first,B72TestSupport.Fingerprint(core,catalog,reorderedModData,record));

        var differentMaterialId=record with {MaterialId="material-other"};
        var differentLineage=record with {
            Lineage=new StardewGenetics.Core.Contracts.LineageReference("family-other","node-9",3,
                StardewGenetics.Core.Contracts.LineageStatus.Mixed),
            Annotations=record.Annotations with {
                Origin=new StardewGenetics.Core.Contracts.GeneticOrigin("op-other",new[]{"parent-1"})
            }
        };
        Assert.Equal(first,B72TestSupport.Fingerprint(core,catalog,view,differentMaterialId));
        Assert.Equal(first,B72TestSupport.Fingerprint(core,catalog,view,differentLineage));
        Assert.Equal(first,B72TestSupport.Fingerprint(core,catalog,view,record with {DataVersion=record.DataVersion+1}));
    }

    [Fact]
    public void StackFingerprintReflectsVanillaAndHostItemStackingFields()
    {
        var (core,catalog)=B72TestSupport.LoadOfficial();
        var record=B72TestSupport.WithMaterialId(B72TestSupport.SpeciesRecord(core),"material-a");
        var baseView=B72TestSupport.ItemView(
            modData:new (string,string)[]{
                (TastingContract.MaterialBindingKey,"binding"),(TastingContract.CarrierBindingKey,"carrier")});
        string baseFingerprint=B72TestSupport.Fingerprint(core,catalog,baseView,record);
        Assert.Equal(baseFingerprint,B72TestSupport.Fingerprint(core,catalog,
            baseView with {MaximumStackSize=500},record));

        var variants=new[]
        {
            baseView with {QualifiedItemId="(O)25"},
            baseView with {Name="Other Name"},
            baseView with {Quality=1},
            baseView with {OrderData="QI_COOKING"},
            baseView with {RuntimeType="StardewValley.Objects.ColoredObject",Color=0xFF00FF00u},
            baseView with {ModData=baseView.ModData.Append(new KeyValuePair<string,string>("ThirdParty","1")).ToArray()}
        };
        foreach(var variant in variants)
        {
            Assert.NotEqual(baseFingerprint,B72TestSupport.Fingerprint(core,catalog,variant,record));
        }

        var coloredA=baseView with {RuntimeType="StardewValley.Objects.ColoredObject",Color=0xFFFF0000u};
        var coloredB=coloredA with {Color=0xFF00FF00u};
        Assert.NotEqual(B72TestSupport.Fingerprint(core,catalog,coloredA,record),
            B72TestSupport.Fingerprint(core,catalog,coloredB,record));
        Assert.Equal(B72TestSupport.Fingerprint(core,catalog,coloredA,record),
            B72TestSupport.Fingerprint(core,catalog,coloredA with {Quality=0},record));

        var unstackable=baseView with {MaximumStackSize=1};
        Assert.False(TastingStackFingerprint.TryCreate(new TastingStackInput(unstackable,record,
            B72TestSupport.SchemaFor(catalog,record),true),out _,out var error));
        Assert.Equal("stack.item_invalid",error);
        var unsupported=baseView with {Supported=false};
        Assert.False(TastingStackFingerprint.TryCreate(new TastingStackInput(unsupported,record,
            B72TestSupport.SchemaFor(catalog,record),true),out _,out _));
    }

    [Fact]
    public void StackFingerprintCanonicalizesGeneticEquivalenceLikeCoreAndMaterialMerge()
    {
        var (core,catalog)=B72TestSupport.LoadOfficial();
        var (original,equivalentSwapped,phaseDifferent)=B72TestSupport.PhaseVariants(core,catalog);
        var record=original with {MaterialId="material-a"};
        var schema=B72TestSupport.SchemaFor(catalog,record);
        var equivalentRecord=equivalentSwapped with {MaterialId="material-b"};
        var phaseRecord=phaseDifferent with {MaterialId="material-c"};
        Assert.True(core.Query.Equivalent(record,equivalentRecord));
        Assert.False(core.Query.Equivalent(record,phaseRecord));
        var view=B72TestSupport.ItemView();
        string baseFingerprint=B72TestSupport.Fingerprint(core,catalog,view,record);
        Assert.Equal(baseFingerprint,B72TestSupport.Fingerprint(core,catalog,view,equivalentRecord));
        Assert.NotEqual(baseFingerprint,B72TestSupport.Fingerprint(core,catalog,view,phaseRecord));

        var merged=core.Merge.Prepare(record,equivalentRecord,MergePolicy.SameGenotype,"mixed-family");
        Assert.True(merged.Allowed);
        var phaseMerge=core.Merge.Prepare(record,phaseRecord,MergePolicy.SameGenotype,"mixed-family");
        Assert.False(phaseMerge.Allowed);

        var differentAnnotations=equivalentRecord with {
            Annotations=equivalentRecord.Annotations with {
                Modifications=new[]{new StardewGenetics.Core.Contracts.GeneticModification("edit-1")}
            }
        };
        Assert.False(core.Merge.Prepare(record,differentAnnotations,MergePolicy.SameGenotype,"mixed").Allowed);
        Assert.NotEqual(baseFingerprint,B72TestSupport.Fingerprint(core,catalog,view,differentAnnotations));

        var differentRule=equivalentRecord with {
            Material=equivalentRecord.Material with {
                Identity=equivalentRecord.Material.Identity with {RuleFingerprint="rule-other"}
            }
        };
        Assert.NotEqual(baseFingerprint,B72TestSupport.Fingerprint(core,catalog,view,differentRule));
        Assert.False(core.Merge.Prepare(record,differentRule,MergePolicy.SameGenotype,"mixed").Allowed);

        var abnormalitiesA=equivalentRecord with {
            Annotations=equivalentRecord.Annotations with {
                Abnormalities=new[]{
                    new StardewGenetics.Core.Contracts.GeneticAbnormality("r1","type","origin"),
                    new StardewGenetics.Core.Contracts.GeneticAbnormality("r2","type","origin")
                }
            }
        };
        var abnormalitiesB=abnormalitiesA with {
            Annotations=abnormalitiesA.Annotations with {
                Abnormalities=abnormalitiesA.Annotations.Abnormalities.Reverse().ToArray()
            }
        };
        Assert.NotEqual(B72TestSupport.Fingerprint(core,catalog,view,abnormalitiesA),
            B72TestSupport.Fingerprint(core,catalog,view,abnormalitiesB));
        Assert.False(core.Merge.Prepare(abnormalitiesA,abnormalitiesB,MergePolicy.SameGenotype,"mixed").Allowed);
        Assert.NotNull(schema);
    }

    [Fact]
    public void StackFingerprintAndHostStackContractAgreeBidirectionally()
    {
        var (core,catalog)=B72TestSupport.LoadOfficial();
        var (original,equivalentSwapped,phaseDifferent)=B72TestSupport.PhaseVariants(core,catalog);
        var recordA=original with {MaterialId="material-a"};
        var recordEquivalent=equivalentSwapped with {MaterialId="material-b"};
        var recordDifferent=phaseDifferent with {MaterialId="material-c"};
        var baseItem=B72TestSupport.ItemView(
            modData:new (string,string)[]{
                (TastingContract.MaterialBindingKey,"binding-a"),(TastingContract.CarrierBindingKey,"carrier")});
        var itemVariants=new List<(string Name,TastingStackItemView Item,StardewGenetics.Core.Contracts.GeneticRecord Record)>
        {
            ("same",baseItem,recordA),
            ("equivalent-material",baseItem with {ModData=new[]{
                new KeyValuePair<string,string>(TastingContract.MaterialBindingKey,"binding-b"),
                new KeyValuePair<string,string>(TastingContract.CarrierBindingKey,"other")}},recordEquivalent),
            ("different-genetic",baseItem,recordDifferent),
            ("different-quality",baseItem with {Quality=1},recordA),
            ("different-name",baseItem with {Name="Gold Parsnip"},recordA),
            ("different-item",baseItem with {QualifiedItemId="(O)25"},recordA),
            ("different-order",baseItem with {OrderData="FRESH"},recordA),
            ("different-color-type",baseItem with {RuntimeType="StardewValley.Objects.ColoredObject",
                Color=0xFFFF0000u},recordA),
            ("same-color",baseItem with {RuntimeType="StardewValley.Objects.ColoredObject",
                Color=0xFFFF0000u,Supported=true},recordA),
            ("extra-moddata",baseItem with {ModData=baseItem.ModData.Append(
                new KeyValuePair<string,string>("ThirdParty","value")).ToArray()},recordA),
            ("unstackable",baseItem with {MaximumStackSize=1},recordA),
            ("unsupported",baseItem with {Supported=false},recordA)
        };
        var sameColorOther=baseItem with {RuntimeType="StardewValley.Objects.ColoredObject",
            Color=0xFF00FF00u};
        itemVariants.Add(("different-color",sameColorOther,recordA));
        var equivalentColorRecord=recordEquivalent;
        var sameColored=baseItem with {RuntimeType="StardewValley.Objects.ColoredObject",Color=0xFFFF0000u};
        var expectedSameColor=itemVariants.Single(entry=>entry.Name=="same-color");

        bool Oracle(TastingStackItemView left,StardewGenetics.Core.Contracts.GeneticRecord leftRecord,
            TastingStackItemView right,StardewGenetics.Core.Contracts.GeneticRecord rightRecord)
        {
            var leftView=B72TestSupport.ToHostView(left);
            var rightView=B72TestSupport.ToHostView(right);
            bool vanilla=HostStackContract.VanillaStackFieldsCompatible(leftView,rightView);
            bool host=HostStackContract.IsMergeCompatible(leftView,rightView,vanilla,sameReference:false);
            var leftDistinct=leftRecord with {MaterialId="oracle-left"};
            var rightDistinct=rightRecord with {MaterialId="oracle-right"};
            bool genetic=core.Merge.Prepare(leftDistinct,rightDistinct,MergePolicy.SameGenotype,"mixed").Allowed;
            return host&&genetic;
        }
        bool BaseEquivalent(TastingStackItemView left,StardewGenetics.Core.Contracts.GeneticRecord leftRecord,
            TastingStackItemView right,StardewGenetics.Core.Contracts.GeneticRecord rightRecord)
        {
            bool leftOk=B72TestSupport.TryStackFingerprint(core,catalog,left,leftRecord,out var leftHash);
            bool rightOk=B72TestSupport.TryStackFingerprint(core,catalog,right,rightRecord,out var rightHash);
            return leftOk&&rightOk&&leftHash==rightHash;
        }

        foreach(var left in itemVariants)
        {
            foreach(var right in itemVariants)
            {
                bool expected=Oracle(left.Item,left.Record,right.Item,right.Record);
                bool actual=BaseEquivalent(left.Item,left.Record,right.Item,right.Record);
                Assert.True(expected==actual,
                    $"Mismatch for '{left.Name}' vs '{right.Name}': expected={expected}, actual={actual}");
            }
        }
        Assert.True(BaseEquivalent(sameColored,recordA,expectedSameColor.Item,expectedSameColor.Record));
        Assert.True(BaseEquivalent(sameColored,recordA,
            baseItem with {RuntimeType="StardewValley.Objects.ColoredObject",Color=0xFFFF0000u},
            equivalentColorRecord));
        Assert.False(BaseEquivalent(sameColored,recordA,sameColorOther,recordA));
    }

    [Fact]
    public void InvalidOrUnconfirmedStackInputsAreRejectedSafely()
    {
        var (core,catalog)=B72TestSupport.LoadOfficial();
        var record=B72TestSupport.WithMaterialId(B72TestSupport.SpeciesRecord(core),"material-a");
        var schema=B72TestSupport.SchemaFor(catalog,record);
        var view=B72TestSupport.ItemView();
        Assert.False(TastingStackFingerprint.TryCreate(null,out _,out var nullError));
        Assert.Equal("stack.input_missing",nullError);
        Assert.False(TastingStackFingerprint.TryCreate(new TastingStackInput(view,record,schema,false),
            out _,out var unvalidatedError));
        Assert.Equal("genetic.input_untrusted",unvalidatedError);
        Assert.False(TastingStackFingerprint.TryCreate(new TastingStackInput(null!,record,schema,true),out _,out _));
        Assert.False(TastingStackFingerprint.TryCreate(new TastingStackInput(view,null!,schema,true),out _,out _));
        Assert.False(TastingStackFingerprint.TryCreate(new TastingStackInput(view,record,null!,true),out _,out _));

        var wrongSchema=core.InitialMaterials.Create(BaseOfficialContent.StrawberrySpeciesId);
        var wrongSchemaObj=core.InitialMaterials.Create(BaseOfficialContent.GrapeSpeciesId);
        Assert.NotEqual(wrongSchema.Material.Identity.Schema,record.Material.Identity.Schema);
        Assert.False(TastingStackFingerprint.TryCreate(new TastingStackInput(view,record,
            B72TestSupport.SchemaFor(catalog,wrongSchema),true),out _,out var schemaError));
        Assert.Equal("genetic.schema_mismatch",schemaError);
        Assert.NotNull(wrongSchemaObj);

        var duplicateModData=B72TestSupport.ItemView(modData:new (string,string)[]{
            ("Key","1"),("Key","2"),
            (TastingContract.MaterialBindingKey,"binding")});
        Assert.False(TastingStackFingerprint.TryCreate(new TastingStackInput(duplicateModData,record,
            schema,true),out _,out var modDataError));
        Assert.Equal("stack.item_invalid",modDataError);

        var invalidGenes=record with {
            Material=record.Material with {
                Genes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(
                    record.Material.Genes.ToDictionary(pair=>pair.Key,
                        pair=>(IReadOnlyList<string>)(pair.Key==schema.Loci[0].Id
                            ?new[]{"__UNKNOWN_ALLELE__","__UNKNOWN_ALLELE__"}
                            :pair.Value.ToArray()),StringComparer.Ordinal))
            }
        };
        Assert.NotEmpty(core.Query.Validate(invalidGenes));
        Assert.False(TastingStackFingerprint.TryCreate(new TastingStackInput(view,invalidGenes,schema,true),
            out _,out var geneError));
        Assert.Equal("genetic.invalid_copy_positions",geneError);
    }
}
