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
