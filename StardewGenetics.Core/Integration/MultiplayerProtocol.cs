using StardewGenetics.Core.Transactions;
using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Integration;

public sealed record GeneticHandshake(int ProtocolVersion,string SaveId,string RuntimeRevision);
public sealed record GeneticClientRequest(string RequestId,string SaveId,string RuntimeRevision,long ExpectedRevision,string OperationId,string Payload);
public enum GeneticRequestStatus { Accepted, Incompatible, Invalid, Unauthorized, Conflict, Reused, RecoveryRequired }
public sealed record GeneticRequestResult(GeneticRequestStatus Status,long Revision,TransactionReceipt? Receipt=null);

/// <summary>宿主串行调用；玩家身份必须来自可信传输层，而非客户端载荷。</summary>
public sealed class GeneticHostProtocol
{
    private readonly GeneticHandshake handshake;
    private readonly ICoreTransactionStore store;
    private readonly Func<string,GeneticClientRequest,bool> authorize;
    private readonly Func<string,string,GeneticClientRequest,TransactionResult> execute;
    private readonly Func<bool> recoveryPending;
    public GeneticHostProtocol(GeneticHandshake handshake,ICoreTransactionStore store,
        Func<string,GeneticClientRequest,bool> authorize,
        Func<string,string,GeneticClientRequest,TransactionResult> execute,Func<bool> recoveryPending)
    {
        if(handshake.ProtocolVersion!=1||string.IsNullOrWhiteSpace(handshake.RuntimeRevision)||
            handshake.SaveId!=store.Read().SaveId)throw new ArgumentException("Invalid host handshake.");
        this.handshake=handshake;this.store=store;this.authorize=authorize;
        this.execute=execute;this.recoveryPending=recoveryPending;
    }
    /// <summary>比较已声明的协议、存档及有效运行时修订；不执行事务。</summary>
    public static bool HandshakesMatch(GeneticHandshake expected,GeneticHandshake peer)
        =>expected!=null&&expected.ProtocolVersion==1&&!string.IsNullOrWhiteSpace(expected.SaveId)&&
            !string.IsNullOrWhiteSpace(expected.RuntimeRevision)&&peer==expected;
    public bool Compatible(GeneticHandshake peer)=>HandshakesMatch(handshake,peer);
    public GeneticRequestResult Handle(string authenticatedPeer,GeneticHandshake peer,GeneticClientRequest request)
    {
        GeneticRequestResult Reply(GeneticRequestStatus status,TransactionReceipt? receipt=null)=>new(status,store.Read().Revision,receipt);
        if(!Compatible(peer))return Reply(GeneticRequestStatus.Incompatible);
        if(request==null||string.IsNullOrWhiteSpace(authenticatedPeer)||string.IsNullOrWhiteSpace(request.RequestId)||
            request.RequestId.Length>128||string.IsNullOrWhiteSpace(request.OperationId)||request.OperationId.Length>256||
            request.Payload==null||request.Payload.Length>65536||request.ExpectedRevision<0)
            return Reply(GeneticRequestStatus.Invalid);
        if(request.SaveId!=handshake.SaveId||request.RuntimeRevision!=handshake.RuntimeRevision)
            return Reply(GeneticRequestStatus.Incompatible);
        if(!authorize(authenticatedPeer,request))return Reply(GeneticRequestStatus.Unauthorized);
        if(recoveryPending())return Reply(GeneticRequestStatus.RecoveryRequired);
        var id="peer:"+authenticatedPeer.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+authenticatedPeer+":"+request.RequestId;
        var fingerprint=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new[]{request.SaveId,request.RuntimeRevision,request.OperationId,request.Payload})));
        var prior=store.Find(id);
        if(prior!=null)return prior.Fingerprint==fingerprint?Reply(GeneticRequestStatus.Reused,prior):Reply(GeneticRequestStatus.Conflict);
        if(store.Read().Revision!=request.ExpectedRevision)return Reply(GeneticRequestStatus.Conflict);
        var result=execute(id,fingerprint,request);
        var receipt=store.Find(id);
        if(receipt!=null&&receipt.Fingerprint==fingerprint)
            return Reply(result.Status==TransactionStatus.Reused?GeneticRequestStatus.Reused:GeneticRequestStatus.Accepted,receipt);
        if(recoveryPending())return Reply(GeneticRequestStatus.RecoveryRequired);
        return Reply(result.Status==TransactionStatus.Conflict?GeneticRequestStatus.Conflict:GeneticRequestStatus.Invalid);
    }
}
