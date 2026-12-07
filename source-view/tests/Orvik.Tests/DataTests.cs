using Microsoft.Data.Sqlite;
using Orvik.Core.Models;
using Orvik.Data;
using Xunit;

namespace Orvik.Tests;

public sealed class TempDb : IDisposable
{
    public string Dir { get; } = Path.Combine(Path.GetTempPath(), "orvik-test-" + Guid.NewGuid().ToString("N"));
    public OrvikDatabase Db { get; }

    public TempDb()
    {
        Db = new OrvikDatabase(Dir);
        Db.Migrate();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(Dir, true); } catch { }
    }
}

public class RepositoryTests
{
    [Fact]
    public void Conversations_StoreAndTrimMessages()
    {
        using var t = new TempDb();
        var repo = new SqliteConversationRepository(t.Db);
        var c = repo.Create("Тест");
        for (int i = 0; i < 10; i++)
            repo.AddMessage(c.Id, i % 2 == 0 ? MessageRole.User : MessageRole.Assistant, "m" + i, null);

        var recent = repo.GetRecentMessages(c.Id, 3);
        Assert.Equal(new[] { "m7", "m8", "m9" }, recent.Select(m => m.Content).ToArray());
        Assert.Equal(10, repo.GetMessages(c.Id).Count);

        repo.Delete(c.Id);
        Assert.Null(repo.Get(c.Id));
        Assert.Empty(repo.GetMessages(c.Id)); // каскадное удаление
    }

    [Fact]
    public void Memory_And_Goals_Roundtrip()
    {
        using var t = new TempDb();
        var mem = new SqliteMemoryRepository(t.Db);
        var item = mem.Add("факт", MemoryCategories.User, 2);
        item.IsActive = false;
        mem.Update(item);
        Assert.Empty(mem.List(true));
        Assert.Single(mem.List(false));

        var goals = new SqliteGoalRepository(t.Db);
        var g = goals.Add("Цель", "заметка");
        Assert.Single(goals.List(false));
        goals.SetStatus(g.Id, GoalStatus.Done);
        Assert.Empty(goals.List(false));
        var all = goals.List(true);
        Assert.Equal(GoalStatus.Done, all[0].Status);
        Assert.NotNull(all[0].CompletedAt);
    }

    [Fact]
    public void Persona_And_Settings_Persist()
    {
        using var t = new TempDb();
        var personas = new SqlitePersonaRepository(t.Db);
        Assert.Equal("Орвик", personas.Get().Name);
        var p = personas.Get();
        p.Name = "Тестовый";
        personas.Save(p);
        Assert.Equal("Тестовый", personas.Get().Name);

        var settings = new SqliteSettingsRepository(t.Db);
        var s = settings.Get();
        s.ModelName = "qwen2.5:3b";
        settings.Save(s);
        Assert.Equal("qwen2.5:3b", settings.Get().ModelName);
    }
}

public class BackupTests
{
    [Fact]
    public void Backup_Then_Restore_ReturnsToSavedState()
    {
        using var t = new TempDb();
        var mem = new SqliteMemoryRepository(t.Db);
        var backup = new SqliteBackupService(t.Db, Path.Combine(t.Dir, "backups"));

        mem.Add("до копии", MemoryCategories.Other, 1);
        var info = backup.Create(BackupKind.Manual);
        Assert.True(File.Exists(info.Path));

        mem.Add("после копии", MemoryCategories.Other, 1);
        Assert.Equal(2, mem.List(false).Count);

        backup.Restore(info.Path);

        var after = mem.List(false);
        Assert.Single(after);
        Assert.Equal("до копии", after[0].Content);
        Assert.Contains(backup.List(), b => b.FileName.StartsWith("orvik-prerestore-"));
    }

    [Fact]
    public void Restore_RejectsNonBackupZip()
    {
        using var t = new TempDb();
        var backup = new SqliteBackupService(t.Db, Path.Combine(t.Dir, "backups"));
        var bad = Path.Combine(t.Dir, "bad.zip");
        using (var fs = File.Create(bad))
        using (var z = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
            z.CreateEntry("hello.txt");

        Assert.Throws<InvalidDataException>(() => backup.Restore(bad));
    }
}
