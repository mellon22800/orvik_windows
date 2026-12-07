using System.Text.Json;
using Microsoft.Data.Sqlite;
using Orvik.Core.Abstractions;
using Orvik.Core.Models;

namespace Orvik.Data;

public sealed class SqliteConversationRepository : IConversationRepository
{
    private readonly OrvikDatabase _db;
    public SqliteConversationRepository(OrvikDatabase db) => _db = db;

    private static Conversation Map(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(0),
        Title = r.GetString(1),
        CreatedAt = OrvikDatabase.FromDb(r.GetString(2)),
        UpdatedAt = OrvikDatabase.FromDb(r.GetString(3)),
    };

    private static ChatMessage MapMessage(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(0),
        ConversationId = r.GetInt64(1),
        Role = Enum.Parse<MessageRole>(r.GetString(2)),
        Content = r.GetString(3),
        Model = r.IsDBNull(4) ? null : r.GetString(4),
        CreatedAt = OrvikDatabase.FromDb(r.GetString(5)),
    };

    public Conversation Create(string title)
    {
        var now = DateTime.UtcNow;
        var id = _db.Insert(
            "INSERT INTO conversations(title, created_at, updated_at) VALUES ($t, $c, $c) RETURNING id",
            ("$t", title), ("$c", OrvikDatabase.ToDb(now)));
        return new Conversation { Id = id, Title = title, CreatedAt = now, UpdatedAt = now };
    }

    public IReadOnlyList<Conversation> List() =>
        _db.Query("SELECT id, title, created_at, updated_at FROM conversations ORDER BY updated_at DESC, id DESC", Map);

    public Conversation? Get(long id) =>
        _db.Query("SELECT id, title, created_at, updated_at FROM conversations WHERE id = $id", Map, ("$id", id))
           .FirstOrDefault();

    public void Rename(long id, string title) =>
        _db.Execute("UPDATE conversations SET title = $t WHERE id = $id", ("$t", title), ("$id", id));

    public void Delete(long id) =>
        _db.Execute("DELETE FROM conversations WHERE id = $id", ("$id", id));

    public ChatMessage AddMessage(long conversationId, MessageRole role, string content, string? model)
    {
        var now = DateTime.UtcNow;
        var id = _db.Insert(
            "INSERT INTO messages(conversation_id, role, content, model, created_at) VALUES ($c, $r, $t, $m, $d) RETURNING id",
            ("$c", conversationId), ("$r", role.ToString()), ("$t", content), ("$m", model), ("$d", OrvikDatabase.ToDb(now)));
        _db.Execute("UPDATE conversations SET updated_at = $d WHERE id = $c",
            ("$d", OrvikDatabase.ToDb(now)), ("$c", conversationId));
        return new ChatMessage
        {
            Id = id, ConversationId = conversationId, Role = role, Content = content, Model = model, CreatedAt = now
        };
    }

    public IReadOnlyList<ChatMessage> GetMessages(long conversationId) =>
        _db.Query(
            "SELECT id, conversation_id, role, content, model, created_at FROM messages WHERE conversation_id = $c ORDER BY id",
            MapMessage, ("$c", conversationId));

    public IReadOnlyList<ChatMessage> GetRecentMessages(long conversationId, int limit)
    {
        var list = _db.Query(
            "SELECT id, conversation_id, role, content, model, created_at FROM messages WHERE conversation_id = $c ORDER BY id DESC LIMIT $l",
            MapMessage, ("$c", conversationId), ("$l", limit));
        list.Reverse();
        return list;
    }
}

public sealed class SqliteMemoryRepository : IMemoryRepository
{
    private readonly OrvikDatabase _db;
    public SqliteMemoryRepository(OrvikDatabase db) => _db = db;

    private static MemoryItem Map(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(0),
        Content = r.GetString(1),
        Category = r.GetString(2),
        Importance = r.GetInt32(3),
        IsActive = r.GetInt32(4) != 0,
        CreatedAt = OrvikDatabase.FromDb(r.GetString(5)),
        UpdatedAt = OrvikDatabase.FromDb(r.GetString(6)),
    };

    public IReadOnlyList<MemoryItem> List(bool onlyActive) =>
        _db.Query(
            "SELECT id, content, category, importance, is_active, created_at, updated_at FROM memories " +
            (onlyActive ? "WHERE is_active = 1 " : "") +
            "ORDER BY importance DESC, updated_at DESC", Map);

    public MemoryItem Add(string content, string category, int importance)
    {
        var now = DateTime.UtcNow;
        var id = _db.Insert(
            "INSERT INTO memories(content, category, importance, is_active, created_at, updated_at) VALUES ($c, $g, $i, 1, $d, $d) RETURNING id",
            ("$c", content), ("$g", category), ("$i", importance), ("$d", OrvikDatabase.ToDb(now)));
        return new MemoryItem
        {
            Id = id, Content = content, Category = category, Importance = importance,
            IsActive = true, CreatedAt = now, UpdatedAt = now
        };
    }

    public void Update(MemoryItem item)
    {
        item.UpdatedAt = DateTime.UtcNow;
        _db.Execute(
            "UPDATE memories SET content = $c, category = $g, importance = $i, is_active = $a, updated_at = $d WHERE id = $id",
            ("$c", item.Content), ("$g", item.Category), ("$i", item.Importance),
            ("$a", item.IsActive ? 1 : 0), ("$d", OrvikDatabase.ToDb(item.UpdatedAt)), ("$id", item.Id));
    }

    public void Delete(long id) => _db.Execute("DELETE FROM memories WHERE id = $id", ("$id", id));
}

public sealed class SqliteGoalRepository : IGoalRepository
{
    private readonly OrvikDatabase _db;
    public SqliteGoalRepository(OrvikDatabase db) => _db = db;

    private static Goal Map(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(0),
        Title = r.GetString(1),
        Notes = r.GetString(2),
        Status = Enum.Parse<GoalStatus>(r.GetString(3)),
        CreatedAt = OrvikDatabase.FromDb(r.GetString(4)),
        CompletedAt = r.IsDBNull(5) ? null : OrvikDatabase.FromDb(r.GetString(5)),
    };

    public IReadOnlyList<Goal> List(bool includeClosed) =>
        _db.Query(
            "SELECT id, title, notes, status, created_at, completed_at FROM goals " +
            (includeClosed ? "" : "WHERE status = 'Active' ") +
            "ORDER BY CASE status WHEN 'Active' THEN 0 WHEN 'Done' THEN 1 ELSE 2 END, id DESC", Map);

    public Goal Add(string title, string notes)
    {
        var now = DateTime.UtcNow;
        var id = _db.Insert(
            "INSERT INTO goals(title, notes, status, created_at) VALUES ($t, $n, 'Active', $d) RETURNING id",
            ("$t", title), ("$n", notes), ("$d", OrvikDatabase.ToDb(now)));
        return new Goal { Id = id, Title = title, Notes = notes, Status = GoalStatus.Active, CreatedAt = now };
    }

    public void Update(Goal goal) =>
        _db.Execute("UPDATE goals SET title = $t, notes = $n WHERE id = $id",
            ("$t", goal.Title), ("$n", goal.Notes), ("$id", goal.Id));

    public void SetStatus(long id, GoalStatus status) =>
        _db.Execute("UPDATE goals SET status = $s, completed_at = $c WHERE id = $id",
            ("$s", status.ToString()),
            ("$c", status == GoalStatus.Done ? OrvikDatabase.ToDb(DateTime.UtcNow) : null),
            ("$id", id));

    public void Delete(long id) => _db.Execute("DELETE FROM goals WHERE id = $id", ("$id", id));
}

public sealed class SqliteActivityRepository : IActivityRepository
{
    private const int MaxRows = 5000;
    private readonly OrvikDatabase _db;
    public SqliteActivityRepository(OrvikDatabase db) => _db = db;

    public void Add(string category, string message)
    {
        var id = _db.Insert(
            "INSERT INTO activity(timestamp, category, message) VALUES ($t, $c, $m) RETURNING id",
            ("$t", OrvikDatabase.ToDb(DateTime.UtcNow)), ("$c", category), ("$m", message));
        if (id % 100 == 0)
            _db.Execute("DELETE FROM activity WHERE id <= $limit", ("$limit", id - MaxRows));
    }

    public IReadOnlyList<ActivityEntry> Recent(int limit) =>
        _db.Query(
            "SELECT id, timestamp, category, message FROM activity ORDER BY id DESC LIMIT $l",
            r => new ActivityEntry
            {
                Id = r.GetInt64(0),
                Timestamp = OrvikDatabase.FromDb(r.GetString(1)),
                Category = r.GetString(2),
                Message = r.GetString(3),
            }, ("$l", limit));

    public void Clear() => _db.Execute("DELETE FROM activity");
}

public sealed class SqlitePersonaRepository : IPersonaRepository
{
    private const string Key = "persona";
    private readonly OrvikDatabase _db;
    public SqlitePersonaRepository(OrvikDatabase db) => _db = db;

    public Persona Get()
    {
        var json = _db.GetKv(Key);
        if (json is null) return Persona.CreateDefault();
        try { return JsonSerializer.Deserialize<Persona>(json) ?? Persona.CreateDefault(); }
        catch (JsonException) { return Persona.CreateDefault(); }
    }

    public void Save(Persona persona) => _db.SetKv(Key, JsonSerializer.Serialize(persona));
}

public sealed class SqliteSettingsRepository : ISettingsRepository
{
    private const string Key = "settings";
    private readonly OrvikDatabase _db;
    public SqliteSettingsRepository(OrvikDatabase db) => _db = db;

    public AppSettings Get()
    {
        var json = _db.GetKv(Key);
        if (json is null) return new AppSettings();
        try { return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings(); }
        catch (JsonException) { return new AppSettings(); }
    }

    public void Save(AppSettings settings) => _db.SetKv(Key, JsonSerializer.Serialize(settings));
}
