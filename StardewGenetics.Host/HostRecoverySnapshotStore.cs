using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using StardewGenetics.Core.Diagnostics;

namespace StardewGenetics.Host;

/// <summary>联合日志不可变快照的内容寻址存储；差分只引用一份完整基准，不形成递归依赖。</summary>
internal sealed class HostRecoverySnapshotStore
{
    private const int InlineLimit=4096;
    private const int MatchBlock=256;
    private const string FullPrefix="sg.snapshot.v1:";
    private const string DeltaPrefix="sg.snapshot.delta.v1:";
    private const string FilePrefix=".snapshot-";
    private readonly string path;
    private readonly IHostRecoveryFileSystem files;

    private sealed record Reference(string Hash,int Bytes,string? BaseHash=null,int BaseBytes=0)
    {
        internal Reference? Anchor=>BaseHash==null?null:new(BaseHash,BaseBytes);
        internal string Encode()=>BaseHash==null
            ?FullPrefix+Hash+":"+Bytes.ToString(CultureInfo.InvariantCulture)
            :DeltaPrefix+Hash+":"+Bytes.ToString(CultureInfo.InvariantCulture)+":"+
                BaseHash+":"+BaseBytes.ToString(CultureInfo.InvariantCulture);
    }

    internal HostRecoverySnapshotStore(string path,IHostRecoveryFileSystem files)
    {this.path=path;this.files=files;}

    private string FilePath(string hash)=>path+FilePrefix+hash;
    private static bool IsHash(string value)=>value.Length==64&&
        value.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F');
    private static bool IsReference(string value)=>value.StartsWith(FullPrefix,StringComparison.Ordinal)||
        value.StartsWith(DeltaPrefix,StringComparison.Ordinal);

    private static bool TryLength(string text,out int length)
        =>int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out length)&&
            length>InlineLimit&&text==length.ToString(CultureInfo.InvariantCulture);

    private static bool TryParse(string text,out Reference reference)
    {
        reference=null!;
        bool delta=text.StartsWith(DeltaPrefix,StringComparison.Ordinal);
        if(!delta&&!text.StartsWith(FullPrefix,StringComparison.Ordinal))return false;
        var parts=text[(delta?DeltaPrefix.Length:FullPrefix.Length)..].Split(':');
        if(parts.Length!=(delta?4:2)||!IsHash(parts[0])||!TryLength(parts[1],out int length))return false;
        if(!delta){reference=new(parts[0],length);return true;}
        if(!IsHash(parts[2])||parts[0]==parts[2]||!TryLength(parts[3],out int baseLength))return false;
        reference=new(parts[0],length,parts[2],baseLength);
        return true;
    }

    internal bool ReferenceExists(string? value)=>value==null||!IsReference(value)||
        (TryParse(value,out var reference)&&files.Exists(FilePath(reference.Hash))&&
            (reference.BaseHash==null||files.Exists(FilePath(reference.BaseHash))));

    internal bool TryRead(string? stored,out string? raw)
    {
        raw=null;
        if(stored==null)return false;
        if(!IsReference(stored)){raw=stored;return true;}
        if(!TryParse(stored,out var reference))return false;
        try
        {
            raw=new UTF8Encoding(false,true).GetString(ReadBytes(reference));
            return true;
        }
        catch(InvalidDataException){return false;}
        catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
        catch(FormatException){return false;}
        catch(DecoderFallbackException){return false;}
    }

    /// <summary>
    /// 仅比较已给出候选原文与快照引用；内容寻址哈希保证与完整读回原文后再比较等价。
    /// 只供已核验的会话内检查点快路径使用，不替代恢复/确认路径的独立文件读取。
    /// </summary>
    internal bool MatchesEncoded(string? stored,string encoded)
    {
        if(stored==null||encoded==null)return false;
        if(!IsReference(stored))return string.Equals(stored,encoded,StringComparison.Ordinal);
        if(!TryParse(stored,out var reference))return false;
        var bytes=Encoding.UTF8.GetBytes(encoded);
        if(bytes.Length!=reference.Bytes)return false;
        return string.Equals(Convert.ToHexString(SHA256.HashData(bytes)),reference.Hash,
            StringComparison.Ordinal);
    }

    // 读取时不信任文件名、差分指令或缓存；先校验完整基准，再校验精确的目标原文。
    private byte[] ReadBytes(Reference reference,string? contents=null)
    {
        contents??=files.ReadAllText(FilePath(reference.Hash));
        byte[]? anchor=null;
        if(reference.Anchor is { } basis)
        {
            string header=reference.Encode()+"\n";
            if(!contents.StartsWith(header,StringComparison.Ordinal))
                throw new InvalidDataException("Recovery delta header mismatch.");
            contents=contents[header.Length..];
            // basis 从引用构造，永远是完整快照；差分文件不能作为第二层基准。
            anchor=ReadBytes(basis);
        }
        var compressed=Convert.FromBase64String(contents);
        using var input=new MemoryStream(compressed,writable:false);
        using var gzip=new GZipStream(input,CompressionMode.Decompress);
        using var output=new MemoryStream();
        var buffer=new byte[8192];
        if(anchor==null)
        {
            int count;
            while((count=gzip.Read(buffer,0,buffer.Length))>0)
            {
                if(count>reference.Bytes-output.Length)
                    throw new InvalidDataException("Oversized recovery snapshot.");
                output.Write(buffer,0,count);
            }
        }
        else
        {
            using var reader=new BinaryReader(gzip,Encoding.UTF8,leaveOpen:true);
            // 正长度复制基准区间，负长度写入字面量；每条指令至少产生一字节。
            while(output.Length<reference.Bytes)
            {
                int signed=reader.ReadInt32();
                if(signed==0||signed==int.MinValue)
                    throw new InvalidDataException("Invalid recovery delta length.");
                int count=Math.Abs(signed);
                if(count>reference.Bytes-output.Length)
                    throw new InvalidDataException("Oversized recovery delta.");
                if(signed>0)
                {
                    int offset=reader.ReadInt32();
                    if(offset<0||count>anchor.Length-offset)
                        throw new InvalidDataException("Invalid recovery delta copy.");
                    output.Write(anchor,offset,count);
                }
                else
                {
                    while(count>0)
                    {
                        int n=reader.Read(buffer,0,Math.Min(count,buffer.Length));
                        if(n==0)throw new EndOfStreamException("Incomplete recovery delta.");
                        output.Write(buffer,0,n);
                        count-=n;
                    }
                }
            }
            if(gzip.ReadByte()!=-1)throw new InvalidDataException("Trailing recovery delta instructions.");
        }
        if(output.Length!=reference.Bytes)
            throw new InvalidDataException("Recovery snapshot length mismatch.");
        var bytes=output.ToArray();
        if(Convert.ToHexString(SHA256.HashData(bytes))!=reference.Hash)
            throw new InvalidDataException("Recovery snapshot fingerprint mismatch.");
        return bytes;
    }

    private static byte[] Compress(byte[] bytes)
    {
        using var output=new MemoryStream();
        using(var gzip=new GZipStream(output,CompressionLevel.Fastest,leaveOpen:true))
            gzip.Write(bytes,0,bytes.Length);
        return output.ToArray();
    }

    // 以定长基准块建立稀疏索引，在目标中寻找位移后的相同字节区间；
    // 不依赖 JSON 字段顺序、物种结构或 Core 修订格式。未匹配内容按原字节写入。
    private static byte[] CompressDelta(byte[] basis,byte[] target)
    {
        var blocks=new Dictionary<ulong,int>();
        for(int offset=0;offset<=basis.Length-MatchBlock;offset+=MatchBlock)
            blocks.TryAdd(BinaryPrimitives.ReadUInt64LittleEndian(basis.AsSpan(offset)),offset);
        using var output=new MemoryStream();
        using(var gzip=new GZipStream(output,CompressionLevel.Fastest,leaveOpen:true))
        using(var writer=new BinaryWriter(gzip,Encoding.UTF8,leaveOpen:true))
        {
            int literal=0,index=0;
            while(index<=target.Length-MatchBlock)
            {
                ulong key=BinaryPrimitives.ReadUInt64LittleEndian(target.AsSpan(index));
                if(!blocks.TryGetValue(key,out int offset)||
                    !target.AsSpan(index,MatchBlock).SequenceEqual(basis.AsSpan(offset,MatchBlock)))
                {index++;continue;}
                if(index>literal)
                {
                    writer.Write(literal-index);
                    writer.Write(target,literal,index-literal);
                }
                int count=MatchBlock;
                while(index+count<target.Length&&offset+count<basis.Length&&
                    target[index+count]==basis[offset+count])count++;
                writer.Write(count);
                writer.Write(offset);
                index+=count;
                literal=index;
            }
            if(literal<target.Length)
            {
                writer.Write(literal-target.Length);
                writer.Write(target,literal,target.Length-literal);
            }
        }
        return output.ToArray();
    }

    /// <summary>仅新长载荷尝试差分；只有实际压缩体积显著减少才使用完整基准。</summary>
    internal string Pack(string value,string? previous=null)
    {
        if(IsReference(value))
        {
            if(!ReferenceExists(value))throw new InvalidDataException("Missing recovery snapshot.");
            return value;
        }
        long started=PerformanceDiagnostics.Start();
        try{return PackCore(value,previous);}
        finally
        {
            if(started!=0)
            {
                PerformanceDiagnostics.Increment("host.snapshot.pack");
                PerformanceDiagnostics.Stop("host.snapshot.pack.ms",started);
            }
        }
    }

    private string PackCore(string value,string? previous)
    {
        byte[] bytes=Encoding.UTF8.GetBytes(value);
        if(bytes.Length<=InlineLimit)return value;
        var reference=new Reference(Convert.ToHexString(SHA256.HashData(bytes)),bytes.Length);
        string file=FilePath(reference.Hash);
        if(files.Exists(file))
        {
            string existing=files.ReadAllText(file);
            if(existing.StartsWith(DeltaPrefix,StringComparison.Ordinal))
            {
                int end=existing.IndexOf('\n');
                if(end<0||!TryParse(existing[..end],out var stored)||stored.Anchor==null||
                    stored.Hash!=reference.Hash||stored.Bytes!=reference.Bytes)
                    throw new InvalidDataException("Invalid existing recovery delta.");
                reference=stored;
            }
            if(!ReadBytes(reference,existing).AsSpan().SequenceEqual(bytes))
                throw new InvalidDataException("Recovery snapshot identity mismatch.");
            return reference.Encode();
        }

        string contents=Convert.ToBase64String(Compress(bytes));
        if(contents.Length>512&&previous!=null&&TryParse(previous,out var prior))
        {
            var basis=prior.Anchor??prior;
            var anchor=ReadBytes(basis);
            var delta=reference with {BaseHash=basis.Hash,BaseBytes=basis.Bytes};
            string packed=delta.Encode()+"\n"+Convert.ToBase64String(CompressDelta(anchor,bytes));
            // 计入引用和文件头开销，避免为近似相同的磁盘占用引入额外依赖。
            if(packed.Length+128L<contents.Length&&packed.Length*100L<contents.Length*85L)
            {
                reference=delta;contents=packed;
                PerformanceDiagnostics.Increment("host.snapshot.delta");
            }
        }
        // 不可变载荷先落盘，之后主日志才能发布引用。
        files.WriteTemporaryAndFlush(file,contents);
        files.ReplaceTemporary(file);
        return reference.Encode();
    }

    /// <summary>仅在主日志已删除或不存在时调用，回收所有直接和基准引用及孤立快照。</summary>
    internal void Cleanup(IEnumerable<string?> references)
    {
        var referenced=new List<string>();
        foreach(var value in references)
        {
            if(value==null||!TryParse(value,out var reference))continue;
            referenced.Add(FilePath(reference.Hash));
            if(reference.BaseHash!=null)referenced.Add(FilePath(reference.BaseHash));
        }
        foreach(string file in referenced.Concat(files.EnumerateSnapshotFiles(path)).Distinct(StringComparer.Ordinal))
        {
            string prefix=path+FilePrefix;
            if(!file.StartsWith(prefix,StringComparison.Ordinal))continue;
            string suffix=file[prefix.Length..];
            string hash=suffix.EndsWith(".tmp",StringComparison.Ordinal)?suffix[..^4]:suffix;
            if(IsHash(hash))files.Delete(file);
        }
    }
}
