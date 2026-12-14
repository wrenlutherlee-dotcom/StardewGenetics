using System.Text;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Core.Transactions;

/// <summary>单宿主文件事务存储。检查点与回执一起替换；不涉及游戏库存。</summary>
public sealed class FileCoreTransactionStore : ICoreTransactionStore,IDisposable
{
    private readonly object gate=new();
    private readonly string path;
    private readonly FileStream lease;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private InMemoryCoreTransactionStore current;
    private bool disposed;
    public FileCoreTransactionStore(string path,CoreSaveSnapshot initial,Func<CoreSaveSnapshot,CoreSaveState?> restore)
    {
        this.path=Path.GetFullPath(path);
        this.restore=restore??throw new ArgumentNullException(nameof(restore));
        Directory.CreateDirectory(Path.GetDirectoryName(this.path)!);
        lease=new FileStream(this.path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        try
        {
            if(File.Exists(this.path))
            {
                if(!TransactionCheckpointCodec.TryDecode(File.ReadAllText(this.path),out var checkpoint) ||
                    checkpoint!.State.SaveId!=initial.SaveId ||
                    !InMemoryCoreTransactionStore.TryRestore(checkpoint,restore,out var loaded))
                    throw new InvalidDataException("Invalid transaction checkpoint; original preserved.");
                current=loaded!;
            }
            else
            {
                if(restore(initial)==null)throw new InvalidDataException("Invalid initial state.");
                current=new(initial);
                Persist(current.Export());
            }
        }
        catch {lease.Dispose();throw;}
    }
    private void Check(){if(disposed)throw new ObjectDisposedException(nameof(FileCoreTransactionStore));}
    public CoreSaveSnapshot Read(){lock(gate){Check();return current.Read();}}
    public TransactionReceipt? Find(string id){lock(gate){Check();return current.Find(id);}}
    public bool TryCommit(long expectedRevision,CoreSaveSnapshot next,TransactionReceipt receipt)
    {
        lock(gate)
        {
            Check();
            if(!InMemoryCoreTransactionStore.TryRestore(current.Export(),restore,out var candidate) ||
                restore(next)==null || !candidate!.TryCommit(expectedRevision,next,receipt))return false;
            Persist(candidate.Export());
            current=candidate;
            return true;
        }
    }
    private void Persist(TransactionCheckpoint checkpoint)
    {
        var bytes=Encoding.UTF8.GetBytes(TransactionCheckpointCodec.Encode(checkpoint));
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {stream.Write(bytes,0,bytes.Length);stream.Flush(true);}
            File.Move(temp,path,true);
        }
        finally
        {
            // 清理失败不应覆盖原始写入异常。
            try {if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    public void Dispose(){lock(gate){if(disposed)return;disposed=true;lease.Dispose();}}
}
