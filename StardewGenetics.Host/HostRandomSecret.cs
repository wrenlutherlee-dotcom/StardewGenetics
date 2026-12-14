using System.Security.Cryptography;

namespace StardewGenetics.Host;

/// <summary>安装级随机密钥，损坏时拒绝启动而不是重新生成。</summary>
internal static class HostRandomSecret
{
    internal static byte[] LoadOrCreate(string path)
    {
        if(File.Exists(path))return Read(path);
        // 若已有检查点但密钥丢失，不能静默改变随机序列。
        var state=Path.Combine(Path.GetDirectoryName(path)!,"host-state");
        if(Directory.Exists(state)&&Directory.EnumerateFiles(state,"*.json").Any())
            throw new InvalidDataException("Host secret missing with existing checkpoints.");
        var key=RandomNumberGenerator.GetBytes(32);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {stream.Write(key);stream.Flush(true);}
            try{File.Move(temp,path,false);}
            catch(IOException) when(File.Exists(path)){return Read(path);}
            return key;
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    private static byte[] Read(string path)
    {
        var key=File.ReadAllBytes(path);
        if(key.Length!=32)throw new InvalidDataException("Invalid host secret.");
        return key;
    }
}
