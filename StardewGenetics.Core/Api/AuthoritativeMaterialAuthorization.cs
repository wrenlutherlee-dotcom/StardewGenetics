using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Core.Api;

/// <summary>根据已提交材料记录核验身份及完整内容；实际所有权由宿主判定。</summary>
public sealed class AuthoritativeMaterialAuthorization
{
    private readonly Func<CoreSaveState> read;
    private readonly Func<string,TrackedMaterial,bool> owns;
    public AuthoritativeMaterialAuthorization(Func<CoreSaveState> read,Func<string,TrackedMaterial,bool> owns)
    {
        this.read=read??throw new ArgumentNullException(nameof(read));
        this.owns=owns??throw new ArgumentNullException(nameof(owns));
    }
    public bool Authorize(string owner,GeneticRecord record)
    {
        if(string.IsNullOrWhiteSpace(owner)||record==null||string.IsNullOrWhiteSpace(record.MaterialId)||
            ContractValidation.Validate(record).Count!=0)return false;
        var actual=read().Lifecycle.Find(record.MaterialId);
        if(actual==null||actual.Quantity<=0||actual.State is not ("core.active" or "core.stored"))return false;
        string Fingerprint(GeneticRecord value)=>RequestFingerprint.Compute("core.material.authorize","1",new[]{value});
        try
        {
            if(!string.Equals(Fingerprint(actual.Record),Fingerprint(record),StringComparison.Ordinal))return false;
        }
        catch(ArgumentException){return false;}
        return owns(owner,actual);
    }
}
