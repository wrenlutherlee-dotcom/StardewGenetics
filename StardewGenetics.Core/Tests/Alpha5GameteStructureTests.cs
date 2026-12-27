using System.Collections.ObjectModel;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class Alpha5GameteStructureTests
{
    private sealed record Environment(DefinitionRegistry Definitions,GenomeSchema Schema,
        SchemaReference SchemaId,OperationRegistry Operations,GametePermissions Permissions,
        SpeciesDefinition Species);

    private static Environment Create()
    {
        var definitions=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Alpha5.Schema",1);
        var schema=new GenomeSchema(id,new[]{new ChromosomeSpec(1,100),new ChromosomeSpec(2,100)},
            new[]{
                new LocusSpec("L1",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                new LocusSpec("L2",1,50,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)}),
                new LocusSpec("L3",2,20,new[]{new AlleleSpec("C",1),new AlleleSpec("c",0)})
            });
        Assert.Empty(definitions.RegisterSchema(schema));
        var genes=new Dictionary<string,IReadOnlyList<string>>{["L1"]=new[]{"A","a"}};
        Assert.Empty(definitions.RegisterSpecies(new SpeciesDefinition("Pack.Alpha5.Plant",id,2,genes)));
        Assert.True(definitions.TryGetSpecies("Pack.Alpha5.Plant",out var species));
        var permissions=new GametePermissions();
        var operations=new OperationRegistry(definitions);
        new ChromosomeEditing(definitions,permissions).Register(operations);
        new SparseLocusEditing(definitions,permissions).Register(operations);
        var mutations=new StardewGenetics.Core.Expression.MutationService(definitions);
        new LocusEditing(definitions,mutations,permissions).Register(operations,new Random(1));
        return new(definitions,schema,id,operations,permissions,species!);
    }

    private static GeneticRecord Gamete(Environment env,int ploidy,int c1,int c2,
        IReadOnlyDictionary<string,IReadOnlyList<string>> genes,
        IReadOnlyDictionary<string,IReadOnlyList<int>>? positions=null,bool unrestricted=false)=>
        new(1,new GeneticMaterial(new GeneticIdentity(env.Species.Id,env.SchemaId),
            GeneticMaterialKind.Gamete,ploidy,
            new ReadOnlyDictionary<int,int>(new Dictionary<int,int>{[1]=c1,[2]=c2}),genes)
        {
            CopyIndices=positions??new ReadOnlyDictionary<string,IReadOnlyList<int>>(
                new Dictionary<string,IReadOnlyList<int>>())
        },null)
        {
            Annotations=new GeneticAnnotations
            {
                Permissions=unrestricted?new[]{GametePermissions.IgnoreSpeciesRestriction}:Array.Empty<string>()
            }
        };

    [Fact]
    public void ChromosomeEditingUsesActualContentAndPreservesCompactedCopyPositions()
    {
        var env=Create();
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["L1"]=new[]{"A"},["L3"]=new[]{"C"}
        };
        var positions=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal)
        {
            ["L1"]=new[]{1}
        };
        var source=Gamete(env,2,2,1,genes,positions);
        Assert.True(env.Operations.Execute(new(ChromosomeEditing.Delete,new[]{source},
            new Dictionary<string,string>{["chromosome"]="1",["index"]="0"})).Success);
        var deleted=Assert.Single(env.Operations.Execute(new(ChromosomeEditing.Delete,new[]{source},
            new Dictionary<string,string>{["chromosome"]="1",["index"]="0"})).Products);
        Assert.Equal(1,deleted.Material.Chromosomes[1]);
        Assert.Equal(new[]{"A"},deleted.Material.Genes["L1"]);
        Assert.False(deleted.Material.CopyIndices.ContainsKey("L1"));
        Assert.Equal(new[]{"C"},deleted.Material.Genes["L3"]);
        var droppingPresent=Assert.Single(env.Operations.Execute(new(ChromosomeEditing.Delete,new[]{source},
            new Dictionary<string,string>{["chromosome"]="1",["index"]="1"})).Products);
        Assert.False(droppingPresent.Material.Genes.ContainsKey("L1"));
        Assert.Equal(new[]{"C"},droppingPresent.Material.Genes["L3"]);
        var cut=Assert.Single(env.Operations.Execute(new(ChromosomeEditing.Cut,new[]{source},
            new Dictionary<string,string>{["chromosome"]="1",["index"]="1"})).Products);
        Assert.Equal(new[]{"A"},cut.Material.Genes["L1"]);
        Assert.False(cut.Material.Genes.ContainsKey("L3"));
        Assert.Equal(new Dictionary<int,int>{[1]=1,[2]=0},cut.Material.Chromosomes);
        Assert.Equal(1,cut.Material.Ploidy);
    }

    [Fact]
    public void SelectedChromosomeTransferPreservesSparsePhaseAndOptionalLoci()
    {
        var env=Create();
        var targetGenes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["L1"]=new[]{"A"},["L3"]=new[]{"C"}
        };
        var targetPositions=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal)
        {
            ["L1"]=new[]{1}
        };
        var target=Gamete(env,2,2,1,targetGenes,targetPositions);
        var donor=Gamete(env,1,1,1,new Dictionary<string,IReadOnlyList<string>>
        {
            ["L2"]=new[]{"b"},["L3"]=new[]{"c"}
        },unrestricted:true);
        var fragment=Assert.Single(env.Operations.Execute(new(ChromosomeEditing.Cut,new[]{donor},
            new Dictionary<string,string>{["chromosome"]="2",["index"]="0"})).Products);
        var result=Assert.Single(env.Operations.Execute(new(ChromosomeEditing.Insert,
            new[]{target,fragment})).Products);
        Assert.Equal(new Dictionary<int,int>{[1]=2,[2]=2},result.Material.Chromosomes);
        Assert.Equal(2,result.Material.Ploidy);
        Assert.Equal(new[]{"A"},result.Material.Genes["L1"]);
        Assert.Equal(new[]{1},result.Material.CopyIndices["L1"]);
        Assert.False(result.Material.Genes.ContainsKey("L2"));
        Assert.Equal(new[]{"C","c"},result.Material.Genes["L3"]);
        Assert.False(result.Material.CopyIndices.ContainsKey("L3"));
        var originalDonor=Gamete(env,1,1,1,new Dictionary<string,IReadOnlyList<string>>
        {
            ["L2"]=new[]{"b"}
        });
        var unauthorizedFragment=Assert.Single(env.Operations.Execute(new(ChromosomeEditing.Cut,
            new[]{originalDonor},new Dictionary<string,string>{["chromosome"]="2",["index"]="0"})).Products);
        Assert.False(env.Operations.Execute(new(ChromosomeEditing.Insert,
            new[]{target,unauthorizedFragment})).Success);
    }

    [Fact]
    public void SparseLocusEditingCanIntroduceAnAbsentSchemaLocusAndReplaceAtRealCopyPosition()
    {
        var env=Create();
        var targetGenes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["L1"]=new[]{"A"},["L3"]=new[]{"C"}
        };
        var targetPositions=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal)
        {
            ["L1"]=new[]{1}
        };
        var target=Gamete(env,2,2,1,targetGenes,targetPositions);
        var donor=Gamete(env,1,1,1,new Dictionary<string,IReadOnlyList<string>>
        {
            ["L2"]=new[]{"b"}
        });
        var parameters=new Dictionary<string,string>{["locus"]="L2",["index"]="0",["donorIndex"]="0"};
        Assert.False(env.Operations.Execute(new(SparseLocusEditing.Insert,new[]{target,donor},parameters)).Success);
        donor=env.Permissions.Set(donor,GametePermissions.IgnoreSpeciesRestriction,true,"authorize");
        var filled=Assert.Single(env.Operations.Execute(new(SparseLocusEditing.Insert,new[]{target,donor},parameters)).Products);
        Assert.Equal(new[]{"b"},filled.Material.Genes["L2"]);
        Assert.Equal(new[]{0},filled.Material.CopyIndices["L2"]);
        Assert.Equal(new[]{1},filled.Material.CopyIndices["L1"]);
        Assert.Equal(new[]{"A"},filled.Material.Genes["L1"]);
        var replacementDonor=env.Permissions.Set(Gamete(env,1,1,1,new Dictionary<string,IReadOnlyList<string>>
        {
            ["L1"]=new[]{"a"}
        }),GametePermissions.IgnoreSpeciesRestriction,true,"authorize");
        var replaced=Assert.Single(env.Operations.Execute(new(LocusEditing.Replace,new[]{filled,replacementDonor},
            new Dictionary<string,string>{["locus"]="L1",["index"]="1",["donorIndex"]="0"})).Products);
        Assert.Equal(new[]{"a"},replaced.Material.Genes["L1"]);
        Assert.Equal(new[]{1},replaced.Material.CopyIndices["L1"]);
        Assert.Equal(new[]{"b"},replaced.Material.Genes["L2"]);
        Assert.Equal(new[]{0},replaced.Material.CopyIndices["L2"]);
    }
}
