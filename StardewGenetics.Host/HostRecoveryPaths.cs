using System.Security.Cryptography;
using System.Text;

namespace StardewGenetics.Host;

/// <summary>恢复日志路径与旧版 Mods 目录迁移；日志不再随模组目录更新而被覆盖。</summary>
internal static class HostRecoveryPaths
{
    internal const string SaveSiblingDirectory="StardewGenetics.Recovery";
    internal const string LegacyModDirectory="joint-recovery";

    /// <summary>优先使用当前存档目录旁的同级恢复目录；旧日志首次发现时复制到新目录。</summary>
    internal static string PrepareJournal(string modDirectory,string? currentSavePath,string saveId)
    {
        if(string.IsNullOrWhiteSpace(modDirectory)||string.IsNullOrWhiteSpace(saveId))
            throw new ArgumentException("Missing recovery path context.");
        string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(saveId)));
        string legacy=Path.Combine(modDirectory,LegacyModDirectory);
        string? savesRoot=string.IsNullOrWhiteSpace(currentSavePath)?null:Path.GetDirectoryName(currentSavePath);
        string target=string.IsNullOrWhiteSpace(savesRoot)
            ?legacy
            :Path.Combine(savesRoot,SaveSiblingDirectory);
        Directory.CreateDirectory(target);
        if(!string.Equals(Path.GetFullPath(legacy),Path.GetFullPath(target),StringComparison.OrdinalIgnoreCase))
            Migrate(legacy,target,key);
        return Path.Combine(target,key+".json");
    }

    /// <summary>只复制同一存档的文件；不覆盖新目录已有证据，不删除旧目录。</summary>
    internal static void Migrate(string legacyDirectory,string targetDirectory,string journalKey)
    {
        if(string.IsNullOrWhiteSpace(legacyDirectory)||string.IsNullOrWhiteSpace(targetDirectory)||
            string.IsNullOrWhiteSpace(journalKey)||!Directory.Exists(legacyDirectory))return;
        if(string.Equals(Path.GetFullPath(legacyDirectory),Path.GetFullPath(targetDirectory),
            StringComparison.OrdinalIgnoreCase))return;
        foreach(string source in Directory.EnumerateFiles(legacyDirectory,journalKey+"*"))
        {
            string destination=Path.Combine(targetDirectory,Path.GetFileName(source));
            if(!File.Exists(destination))File.Copy(source,destination,false);
        }
    }
}
