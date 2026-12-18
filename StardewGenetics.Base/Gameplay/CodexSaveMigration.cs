namespace StardewGenetics.Base;

/// <summary>科研数据 v2 加载/迁移结果状态。</summary>
internal enum CodexLoadStatus
{
    Fresh,
    LoadedCurrent,
    Migrated,
    CurrentInvalid,
    LegacyInvalid,
    MigrationWriteFailed,
    MigrationVerificationFailed,
    StorageReadFailed
}

/// <summary>科研数据 v2 加载结果：区分可写当前状态、只读失败状态与可重试的迁移失败。</summary>
internal sealed record CodexLoadResult(CodexSaveState State,bool Writable,CodexLoadStatus Status,string Diagnostic);

/// <summary>
/// 科研数据 v1 到 v2 的安全加载与迁移：新键写入并读回校验后才启用可写状态，
/// 旧 v1 键始终保留且不覆盖；失败时安全只读并在后续加载重试，不声明跨存档键原子性。
/// </summary>
internal static class CodexSaveMigration
{
    internal const string CurrentSaveDataKey="genetics-codex-v2";
    internal const string LegacySaveDataKey="genetics-codex-v1";

    internal static CodexLoadResult Load(Func<string?> readCurrent,Func<string?> readLegacy,
        Action<string> writeCurrent,Func<string?> readCurrentBack)
    {
        ArgumentNullException.ThrowIfNull(readCurrent);
        ArgumentNullException.ThrowIfNull(readLegacy);
        ArgumentNullException.ThrowIfNull(writeCurrent);
        ArgumentNullException.ThrowIfNull(readCurrentBack);

        string? current;
        try
        {
            current=readCurrent();
        }
        catch(Exception ex)
        {
            return new(new CodexSaveState(),false,CodexLoadStatus.StorageReadFailed,
                $"Base codex v2 save data could not be read: {ex.GetType().Name}: {ex.Message}");
        }
        if(!string.IsNullOrWhiteSpace(current))
        {
            if(CodexSaveStateCodec.TryDecode(current,out var decoded)&&decoded!=null)
                return new(decoded,true,CodexLoadStatus.LoadedCurrent,"Base codex v2 save data loaded.");
            return new(new CodexSaveState(),false,CodexLoadStatus.CurrentInvalid,
                "Base codex v2 save data is invalid or unsupported; original data is preserved and codex writes are disabled for this save.");
        }

        string? legacy;
        try
        {
            legacy=readLegacy();
        }
        catch(Exception ex)
        {
            return new(new CodexSaveState(),false,CodexLoadStatus.StorageReadFailed,
                $"Base codex v1 save data could not be read: {ex.GetType().Name}: {ex.Message}");
        }
        if(string.IsNullOrWhiteSpace(legacy))
            return new(new CodexSaveState(),true,CodexLoadStatus.Fresh,
                "Base codex v2 save data not found; a new default research state is active.");

        if(!CodexSaveStateCodec.TryDecodeLegacyV1(legacy,out var legacyState)||legacyState==null)
            return new(new CodexSaveState(),false,CodexLoadStatus.LegacyInvalid,
                "Base codex v1 save data is invalid or unsupported; original data is preserved and codex writes are disabled for this save.");

        CodexSaveState migrated;
        string encoded;
        try
        {
            migrated=CodexSaveStateCodec.MigrateV1ToCurrent(legacyState);
            encoded=CodexSaveStateCodec.Encode(migrated);
            if(!CodexSaveStateCodec.TryDecode(encoded,out var verified)||verified==null||
                !string.Equals(CodexSaveStateCodec.Encode(verified),encoded,StringComparison.Ordinal))
            {
                return new(new CodexSaveState(),false,CodexLoadStatus.LegacyInvalid,
                    "Base codex v1 to v2 migration could not be verified; original data is preserved and codex writes are disabled for this save.");
            }
        }
        catch(Exception ex)
        {
            return new(new CodexSaveState(),false,CodexLoadStatus.LegacyInvalid,
                $"Base codex v1 to v2 migration failed; original data is preserved and codex writes are disabled for this save: {ex.GetType().Name}: {ex.Message}");
        }

        try
        {
            writeCurrent(encoded);
        }
        catch(Exception ex)
        {
            return new(migrated,false,CodexLoadStatus.MigrationWriteFailed,
                $"Base codex v2 migration could not be written; legacy v1 data is preserved, migrated knowledge is read-only, and migration will retry on reload: {ex.GetType().Name}: {ex.Message}");
        }

        string? readBack;
        try
        {
            readBack=readCurrentBack();
        }
        catch(Exception ex)
        {
            return new(migrated,false,CodexLoadStatus.MigrationVerificationFailed,
                $"Base codex v2 migration could not be read back for verification; legacy v1 data is preserved and codex writes are disabled: {ex.GetType().Name}: {ex.Message}");
        }
        if(!CodexSaveStateCodec.TryDecode(readBack,out var verifiedBack)||verifiedBack==null||
            !string.Equals(CodexSaveStateCodec.Encode(verifiedBack),encoded,StringComparison.Ordinal))
        {
            return new(migrated,false,CodexLoadStatus.MigrationVerificationFailed,
                "Base codex v2 migration verification mismatch; legacy v1 data is preserved and codex writes are disabled.");
        }
        return new(verifiedBack,true,CodexLoadStatus.Migrated,
            "Base codex v2 migrated from legacy v1; legacy v1 data remains preserved.");
    }
}
