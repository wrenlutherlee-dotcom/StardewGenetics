using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class B3GeneBankHostApiTests
{
    private const string Owner="Demo.BankOwner";

    private static StartupApi CreateApi(Func<string,HostGeneBankSnapshot>? snapshot=null,
        Func<string,HostGeneBankRequest,HostGeneBankOperationResult>? operation=null,
        Func<string,bool>? installed=null,Func<bool>? initialized=null,Func<bool>? saveAvailable=null,
        Func<bool>? canWrite=null,Func<HostMultiplayerRole>? role=null,Func<long>? revision=null)
    {
        var api=new StartupApi(installed??(id=>id==Owner),
            isInitialized:initialized,saveSessionAvailable:saveAvailable??(()=>true),
            canWrite:canWrite??(()=>true),role:role??(()=>HostMultiplayerRole.SinglePlayer),
            geneBankSnapshot:snapshot,geneBankOperation:operation,inspectionRevision:revision);
        api.RegisterStartup(Owner,_=>{ });
        return api;
    }

    private static HostGeneBankRequest Request(string id="req-1",int quantity=1)=>
        new(id,HostGeneBankAction.WithdrawToInventory,1,2,RecordId:"mat-a",Quantity:quantity,ExpectedQuantity:5);

    [Fact]
    public void CapabilityAndReadPermissionBoundariesAreEnforced()
    {
        var initialized=false;
        var role=HostMultiplayerRole.SinglePlayer;
        var saveAvailable=true;
        var snapshot=new HostGeneBankSnapshot(HostGeneBankReadStatus.Available,CoreRevision:1,BankRevision:2,
            Records:Array.Empty<HostGeneBankRecord>());
        var api=new StartupApi(id=>id==Owner,isInitialized:()=>initialized,saveSessionAvailable:()=>saveAvailable,
            canWrite:()=>true,role:()=>role,geneBankSnapshot:_=>snapshot,inspectionRevision:()=>7);
        api.RegisterStartup(Owner,_=>{ });
        Assert.Equal(HostGeneBankReadStatus.Uninitialized,api.GetGeneBank(Owner).Status);
        Assert.Equal(HostGeneBankReadStatus.Unauthorized,api.GetGeneBank("Missing.Owner").Status);
        Assert.Equal(HostGeneBankReadStatus.Unauthorized,api.GetGeneBank("").Status);
        Assert.Equal(HostGeneBankReadStatus.Unauthorized,api.GetGeneBank(null!).Status);
        api.Complete(new GeneticsCore());
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.GeneBank));
        Assert.Equal(7,api.InspectionRevision);
        Assert.Equal(HostGeneBankReadStatus.Unauthorized,api.GetGeneBank("Missing.Owner").Status);
        saveAvailable=false;
        Assert.Equal(HostGeneBankReadStatus.Unavailable,api.GetGeneBank(Owner).Status);
        saveAvailable=true;
        role=HostMultiplayerRole.Guest;
        Assert.Equal(HostGeneBankReadStatus.Unauthorized,api.GetGeneBank(Owner).Status);
        role=HostMultiplayerRole.Unknown;
        Assert.Equal(HostGeneBankReadStatus.Unavailable,api.GetGeneBank(Owner).Status);
        role=HostMultiplayerRole.Host;
        var read=api.GetGeneBank(Owner);
        Assert.Equal(HostGeneBankReadStatus.Available,read.Status);
        Assert.Equal(1,read.CoreRevision);
        Assert.Equal(2,read.BankRevision);

        var noHandler=new StartupApi(id=>id==Owner,isInitialized:()=>true,saveSessionAvailable:()=>true,
            canWrite:()=>true,role:()=>HostMultiplayerRole.Host);
        noHandler.RegisterStartup(Owner,_=>{ });
        noHandler.Complete(new GeneticsCore());
        Assert.Equal(HostGeneBankReadStatus.Unavailable,noHandler.GetGeneBank(Owner).Status);
        var failing=new StartupApi(id=>id==Owner,isInitialized:()=>true,saveSessionAvailable:()=>true,
            canWrite:()=>true,role:()=>HostMultiplayerRole.Host,
            geneBankSnapshot:_=>throw new InvalidOperationException("boom"));
        failing.RegisterStartup(Owner,_=>{ });
        failing.Complete(new GeneticsCore());
        Assert.Equal(HostGeneBankReadStatus.Unavailable,failing.GetGeneBank(Owner).Status);
    }

    [Fact]
    public void InspectionRevisionDefaultsAndReadsCallbackSafely()
    {
        var api=new StartupApi(_=>true,inspectionRevision:()=>throw new InvalidOperationException("fail"));
        Assert.Equal(0,api.InspectionRevision);
        var fallback=new StubInspection();
        Assert.Equal(0,((IGeneticsHostEntityInspection)fallback).InspectionRevision);
    }

    private sealed class StubInspection : IGeneticsHostEntityInspection
    {
        public HostMaterialEntityLookup InspectEntity(string ownerId,object? entity)=>new(HostMaterialLookupStatus.Unavailable);
    }

    [Fact]
    public void OperationPermissionAndIdempotencySemanticsAreScopedAndCached()
    {
        var calls=0;
        HostGeneBankOperationResult Result(HostGeneBankRequest request)
        {
            calls++;
            return request.ConfirmationToken==null&&request.Quantity==9
                ?new(HostOperationStatus.ConfirmationRequired,"host.bank.confirmation_required",
                    new[]{"mat-a"},HostGeneBankConfirmationFlags.MixedLineage,"token-1",1)
                :new(HostOperationStatus.Completed,null,new[]{"mat-a"});
        }
        var api=CreateApi(operation:(_,request)=>Result(request));
        api.Complete(new GeneticsCore());
        Assert.Equal(HostOperationStatus.Unauthorized,
            api.SubmitGeneBankOperation("Missing.Owner",Request()).Status);
        Assert.Equal(HostOperationStatus.InvalidRequest,api.SubmitGeneBankOperation(Owner,null).Status);
        Assert.Equal(HostOperationStatus.InvalidRequest,
            api.SubmitGeneBankOperation(Owner,Request("")).Status);

        Assert.Equal(HostOperationStatus.Completed,api.SubmitGeneBankOperation(Owner,Request()).Status);
        Assert.Equal(HostOperationStatus.Reused,api.SubmitGeneBankOperation(Owner,Request()).Status);
        Assert.Equal(1,calls);
        Assert.Equal("host.request.conflict",
            api.SubmitGeneBankOperation(Owner,Request("req-1",2)).ErrorCode);
        Assert.Equal("host.request.conflict",
            api.SubmitGeneBankOperation(Owner,Request() with {ManualOperation=true}).ErrorCode);
        Assert.Equal(1,calls);

        var confirmation=api.SubmitGeneBankOperation(Owner,Request("req-confirm",9));
        Assert.Equal(HostOperationStatus.ConfirmationRequired,confirmation.Status);
        Assert.Equal("token-1",confirmation.ConfirmationToken);
        Assert.Equal(HostGeneBankConfirmationFlags.MixedLineage,confirmation.Confirmations);
        Assert.Equal(HostOperationStatus.Completed,
            api.SubmitGeneBankOperation(Owner,Request("req-confirm",9) with {ConfirmationToken="token-1"}).Status);
        Assert.Equal(HostOperationStatus.Reused,
            api.SubmitGeneBankOperation(Owner,Request("req-confirm",9) with {ConfirmationToken="token-1"}).Status);
        Assert.Equal(3,calls);

        var initialized=false;
        var role=HostMultiplayerRole.Guest;
        var saveAvailable=false;
        var canWrite=false;
        var gated=CreateApi(operation:(_,request)=>new(HostOperationStatus.Completed),
            initialized:()=>initialized,saveAvailable:()=>saveAvailable,canWrite:()=>canWrite,role:()=>role);
        Assert.Equal(HostOperationStatus.Uninitialized,gated.SubmitGeneBankOperation(Owner,Request("g1")).Status);
        gated.Complete(new GeneticsCore());
        Assert.Equal(HostOperationStatus.Unauthorized,gated.SubmitGeneBankOperation(Owner,Request("g2")).Status);
        role=HostMultiplayerRole.Unknown;
        Assert.Equal(HostOperationStatus.Unavailable,gated.SubmitGeneBankOperation(Owner,Request("g3")).Status);
        role=HostMultiplayerRole.Host;
        Assert.Equal(HostOperationStatus.Unavailable,gated.SubmitGeneBankOperation(Owner,Request("g4")).Status);
        saveAvailable=true;
        Assert.Equal(HostOperationStatus.Unavailable,gated.SubmitGeneBankOperation(Owner,Request("g5")).Status);
        canWrite=true;
        Assert.Equal(HostOperationStatus.Completed,gated.SubmitGeneBankOperation(Owner,Request("g6")).Status);
        Assert.False(gated.GetStatus().RemoteWritesEnabled);

        var unsupported=CreateApi();
        unsupported.Complete(new GeneticsCore());
        Assert.Equal(HostOperationStatus.Unsupported,
            unsupported.SubmitGeneBankOperation(Owner,Request("u1")).Status);
        var throwing=CreateApi(operation:(_,request)=>throw new InvalidOperationException("fail"));
        throwing.Complete(new GeneticsCore());
        Assert.Equal(HostOperationStatus.Rejected,
            throwing.SubmitGeneBankOperation(Owner,Request("e1")).Status);
    }

    [Fact]
    public void RecoveryRequiredResultIsCachedAndIdempotent()
    {
        int calls=0;
        var api=CreateApi(operation:(_,request)=>
        {
            calls++;
            return new(HostOperationStatus.RecoveryRequired,"host.transaction.recovery_required");
        });
        api.Complete(new GeneticsCore());
        Assert.Equal(HostOperationStatus.RecoveryRequired,api.SubmitGeneBankOperation(Owner,Request()).Status);
        Assert.Equal(HostOperationStatus.RecoveryRequired,api.SubmitGeneBankOperation(Owner,Request()).Status);
        Assert.Equal(1,calls);
    }
}
