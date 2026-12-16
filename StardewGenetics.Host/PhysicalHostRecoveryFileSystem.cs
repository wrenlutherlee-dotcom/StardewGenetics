using System.Text;

namespace StardewGenetics.Host;

/// <summary>宿主恢复日志的本地文件系统实现；暂存文件与目标文件必须位于同一目录。</summary>
internal sealed class PhysicalHostRecoveryFileSystem : IHostRecoveryFileSystem
{
    public bool Exists(string path)=>File.Exists(path);

    public string ReadAllText(string path)=>File.ReadAllText(path,Encoding.UTF8);

    public void WriteTemporaryAndFlush(string path,string contents)
    {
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

    public IReadOnlyList<string> EnumerateSnapshotFiles(string journalPath)
    {
        string directory=Path.GetDirectoryName(journalPath)??".";
        if(!Directory.Exists(directory))return Array.Empty<string>();
        return Directory.EnumerateFiles(directory,Path.GetFileName(journalPath)+".snapshot-*")
            .ToArray();
    }
}
