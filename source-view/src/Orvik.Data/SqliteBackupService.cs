using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Orvik.Core.Abstractions;
using Orvik.Core.Models;

namespace Orvik.Data;

/// <summary>
/// Резервная копия — ZIP с консистентным снимком orvik.db (через SQLite Backup API) и manifest.json.
/// Восстановление проверяет копию, делает страховочную копию текущих данных и только потом заменяет базу.
/// </summary>
public sealed class SqliteBackupService : IBackupService
{
    private const string DbEntry = "orvik.db";
    private const string ManifestEntry = "manifest.json";
    private const string FormatId = "orvik-backup";

    private readonly OrvikDatabase _db;
    public string BackupDirectory { get; }

    public SqliteBackupService(OrvikDatabase db, string backupDirectory)
    {
        _db = db;
        BackupDirectory = backupDirectory;
    }

    public BackupInfo Create(BackupKind kind, string? targetPath = null)
    {
        Directory.CreateDirectory(BackupDirectory);
        var prefix = kind switch
        {
            BackupKind.Auto => "orvik-auto",
            BackupKind.PreRestore => "orvik-prerestore",
            _ => "orvik-backup",
        };
        var target = targetPath ?? Path.Combine(BackupDirectory, $"{prefix}-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        var tmpDb = Path.Combine(Path.GetTempPath(), $"orvik-{Guid.NewGuid():N}.db");
        var tmpZip = target + ".tmp";

        try
        {
            using (var src = _db.Open())
            using (var dst = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = tmpDb, Pooling = false }.ToString()))
            {
                dst.Open();
                src.BackupDatabase(dst);
            }

            using (var fs = new FileStream(tmpZip, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(tmpDb, DbEntry, CompressionLevel.Optimal);
                var manifest = zip.CreateEntry(ManifestEntry);
                using var w = new StreamWriter(manifest.Open(), new UTF8Encoding(false));
                w.Write(JsonSerializer.Serialize(new
                {
                    format = FormatId,
                    schemaVersion = OrvikDatabase.CurrentSchemaVersion,
                    appVersion = OrvikInfo.Version,
                    createdAt = DateTime.UtcNow.ToString("o"),
                    kind = kind.ToString(),
                }));
            }
            File.Move(tmpZip, target, overwrite: true);
        }
        finally
        {
            SafeDelete(tmpDb);
            SafeDelete(tmpDb + "-wal");
            SafeDelete(tmpDb + "-shm");
            SafeDelete(tmpZip);
        }

        var fi = new FileInfo(target);
        return new BackupInfo(fi.FullName, fi.Name, fi.LastWriteTime, fi.Length);
    }

    public void Restore(string zipPath)
    {
        var tmpDb = Path.Combine(Path.GetTempPath(), $"orvik-restore-{Guid.NewGuid():N}.db");
        try
        {
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                var manifestEntry = zip.GetEntry(ManifestEntry)
                    ?? throw new InvalidDataException("Это не резервная копия Orvik: нет manifest.json.");
                var dbEntry = zip.GetEntry(DbEntry)
                    ?? throw new InvalidDataException("В копии нет файла базы данных.");

                using (var ms = manifestEntry.Open())
                using (var doc = JsonDocument.Parse(ms))
                {
                    var root = doc.RootElement;
                    if (!root.TryGetProperty("format", out var f) || f.GetString() != FormatId)
                        throw new InvalidDataException("Неизвестный формат резервной копии.");
                    if (root.TryGetProperty("schemaVersion", out var v) && v.GetInt32() > OrvikDatabase.CurrentSchemaVersion)
                        throw new InvalidDataException("Копия создана более новой версией Orvik. Обновите приложение.");
                }

                dbEntry.ExtractToFile(tmpDb, overwrite: true);
            }

            ValidateDatabase(tmpDb);

            Create(BackupKind.PreRestore); // страховка: текущие данные не пропадут

            SqliteConnection.ClearAllPools();
            SafeDelete(_db.DbPath + "-wal");
            SafeDelete(_db.DbPath + "-shm");
            File.Copy(tmpDb, _db.DbPath, overwrite: true);
            _db.Migrate();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            SafeDelete(tmpDb);
            SafeDelete(tmpDb + "-wal");
            SafeDelete(tmpDb + "-shm");
        }
    }

    private static void ValidateDatabase(string path)
    {
        var cs = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
        using var c = new SqliteConnection(cs);
        c.Open();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "PRAGMA integrity_check";
            var result = cmd.ExecuteScalar()?.ToString();
            if (result != "ok") throw new InvalidDataException("Файл базы данных в копии повреждён.");
        }
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT COALESCE(MAX(version), 0) FROM schema_info";
            long version;
            try { version = Convert.ToInt64(cmd.ExecuteScalar()); }
            catch (SqliteException) { throw new InvalidDataException("В копии нет данных Orvik."); }
            if (version < 1 || version > OrvikDatabase.CurrentSchemaVersion)
                throw new InvalidDataException("Копия имеет неподдерживаемую версию схемы.");
        }
    }

    public IReadOnlyList<BackupInfo> List()
    {
        if (!Directory.Exists(BackupDirectory)) return Array.Empty<BackupInfo>();
        return new DirectoryInfo(BackupDirectory)
            .GetFiles("orvik-*.zip")
            .OrderByDescending(f => f.LastWriteTime)
            .Select(f => new BackupInfo(f.FullName, f.Name, f.LastWriteTime, f.Length))
            .ToList();
    }

    public void PruneAutomatic(int keep)
    {
        if (!Directory.Exists(BackupDirectory)) return;
        var old = new DirectoryInfo(BackupDirectory)
            .GetFiles("orvik-auto-*.zip")
            .OrderByDescending(f => f.LastWriteTime)
            .Skip(Math.Max(keep, 1));
        foreach (var f in old) SafeDelete(f.FullName);
    }

    private static void SafeDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* best effort */ }
    }
}
