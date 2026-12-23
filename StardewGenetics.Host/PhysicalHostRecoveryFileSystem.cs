using System.Text;
using StardewGenetics.Core.Diagnostics;

namespace StardewGenetics.Host;

/// <summary>宿主恢复日志的本地文件系统实现；暂存文件与目标文件必须位于同一目录。</summary>
internal sealed class PhysicalHostRecoveryFileSystem : IHostRecoveryFileSystem
{
    public bool Exists(string path)=>File.Exists(path);

    public string ReadAllText(string path)=>File.ReadAllText(path,Encoding.UTF8);

    public void WriteTemporaryAndFlush(string path,string contents)
    {
        PerformanceDiagnostics.Increment("host.recovery.flush");
        var temporary=path+".tmp";
        var bytes=Encoding.UTF8.GetBytes(contents);
        using var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        stream.Write(bytes,0,bytes.Length);
        stream.Flush(true);
    }

    public void ReplaceTemporary(string path)
        =>File.Move(path+".tmp",path,true);

    public void Delete(string path)
        =>File.Delete(path);

    public byte[] ReadHistoryPrefix(string path,long length)
    {
        if(length<0||length>int.MaxValue)throw new InvalidDataException("Invalid archive length.");
        if(length==0)return Array.Empty<byte>();
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length<length)throw new InvalidDataException("Truncated recovery archive.");
        var bytes=new byte[(int)length];
        int offset=0;
        while(offset<bytes.Length)
        {
            int count=stream.Read(bytes,offset,bytes.Length-offset);
            if(count==0)throw new EndOfStreamException("Truncated recovery archive.");
            offset+=count;
        }
        return bytes;
    }

    public void AppendHistoryAndFlush(string path,long prefixLength,byte[] suffix)
    {
        PerformanceDiagnostics.Increment("host.recovery.archive_append");
        PerformanceDiagnostics.Increment("host.recovery.flush");
        using var stream=new FileStream(path,FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
        if(prefixLength<0||stream.Length<prefixLength)
            throw new InvalidDataException("Missing recovery archive prefix.");
        // 仅可丢弃主日志未引用的尾部；旧游标覆盖的每一字节保持不变。
        if(stream.Length!=prefixLength)stream.SetLength(prefixLength);
        stream.Position=prefixLength;
        stream.Write(suffix,0,suffix.Length);
        stream.Flush(true);
    }

    public IReadOnlyList<string> EnumerateSnapshotFiles(string journalPath)
    {
        string directory=Path.GetDirectoryName(journalPath)??".";
        if(!Directory.Exists(directory))return Array.Empty<string>();
        return Directory.EnumerateFiles(directory,Path.GetFileName(journalPath)+".snapshot-*")
            .ToArray();
    }
}


/// <summary>
/// A single-player save session owns its unsaved journal writes. Publish them at the game
/// save boundary (or on uncertainty), not on every synchronous slot mutation.
/// The existing on-disk format and publication order are retained.
/// </summary>
internal sealed class HostSessionRecoveryFileSystem : IHostRecoveryFileSystem
{
    private readonly IHostRecoveryFileSystem durable;
    private readonly string journalPath;
    private readonly Dictionary<string,string?> pending=new(StringComparer.Ordinal);
    internal HostSessionRecoveryFileSystem(string journalPath,IHostRecoveryFileSystem durable)
    {this.journalPath=journalPath;this.durable=durable;}

    public bool Exists(string path)=>pending.TryGetValue(path,out var value)?value!=null:durable.Exists(path);
    public string ReadAllText(string path)=>pending.TryGetValue(path,out var value)
        ?value??throw new FileNotFoundException("Deleted session recovery file.",path)
        :durable.ReadAllText(path);

    public void WriteTemporaryAndFlush(string path,string contents)
    {
        if(Exists(path+".tmp"))throw new IOException("Interrupted session recovery replacement.");
        pending[path+".tmp"]=contents;
    }

    public void ReplaceTemporary(string path)
    {
        pending[path]=ReadAllText(path+".tmp");
        pending.Remove(path+".tmp");
    }

    public void Delete(string path)=>pending[path]=null;

    public IReadOnlyList<string> EnumerateSnapshotFiles(string path)
        =>durable.EnumerateSnapshotFiles(path).Concat(pending.Keys.Where(key=>
            key.StartsWith(path+".snapshot-",StringComparison.Ordinal)))
            .Distinct(StringComparer.Ordinal).Where(Exists).ToArray();

    // The archive is an UTF-8 JSONL stream. Preserve exact prefix bytes, including multibyte text.
    public byte[] ReadHistoryPrefix(string path,long length)
    {
        if(length<0||length>int.MaxValue)throw new InvalidDataException("Invalid archive length.");
        if(length==0)return Array.Empty<byte>();
        if(!pending.TryGetValue(path,out var data))return durable.ReadHistoryPrefix(path,length);
        if(data==null)throw new InvalidDataException("Missing session recovery archive.");
        var bytes=Encoding.UTF8.GetBytes(data);
        if(bytes.LongLength<length)throw new InvalidDataException("Truncated session recovery archive.");
        return bytes[..(int)length];
    }

    public void AppendHistoryAndFlush(string path,long prefixLength,byte[] suffix)
    {
        var prefix=ReadHistoryPrefix(path,prefixLength);
        pending[path]=new UTF8Encoding(false,true).GetString(prefix.Concat(suffix).ToArray());
    }

    // A previously published journal must continue to reference valid immutable snapshots
    // and the same historical prefix until the replacement main file becomes authoritative.
    internal void Publish()
    {
        if(pending.Count==0)return;
        if(pending.Any(pair=>pair.Value!=null&&pair.Key.EndsWith(".tmp",StringComparison.Ordinal)))
            throw new InvalidDataException("Interrupted session recovery replacement.");
        bool deleting=pending.TryGetValue(journalPath,out var main)&&main==null;
        if(deleting)durable.Delete(journalPath);
        foreach(var pair in pending.Where(p=>p.Value!=null&&p.Key!=journalPath))
        {
            if(durable.Exists(pair.Key))
            {
                string previous=durable.ReadAllText(pair.Key);
                if(previous==pair.Value)continue;
                if(pair.Key!=journalPath+".history"||
                    (durable.Exists(journalPath)&&!pair.Value!.StartsWith(previous,StringComparison.Ordinal)))
                    throw new InvalidDataException("Existing recovery dependency cannot be replaced.");
            }
            durable.WriteTemporaryAndFlush(pair.Key,pair.Value!);
            durable.ReplaceTemporary(pair.Key);
        }
        if(main!=null)
        {
            durable.WriteTemporaryAndFlush(journalPath,main);
            durable.ReplaceTemporary(journalPath);
        }
        foreach(var pair in pending.Where(p=>p.Value==null&&p.Key!=journalPath))
            durable.Delete(pair.Key);
        pending.Clear();
    }
}
