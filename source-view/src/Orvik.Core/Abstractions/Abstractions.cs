using Orvik.Core.Models;

namespace Orvik.Core.Abstractions;

public sealed record LlmMessage(string Role, string Content);

public sealed record LlmRequest(
    string Model,
    IReadOnlyList<LlmMessage> Messages,
    double Temperature,
    int ContextSize,
    int KeepAliveMinutes,
    int MaxOutputTokens);

/// <summary>Языковая модель. Ядро знает только этот интерфейс, а не конкретный бэкенд.</summary>
public interface ILanguageModel
{
    string Name { get; }
    void Configure(string endpoint);
    Task<LlmStatus> CheckAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken ct = default);
    IAsyncEnumerable<string> StreamChatAsync(LlmRequest request, CancellationToken ct = default);
}

public interface IConversationRepository
{
    Conversation Create(string title);
    IReadOnlyList<Conversation> List();
    Conversation? Get(long id);
    void Rename(long id, string title);
    void Delete(long id);
    ChatMessage AddMessage(long conversationId, MessageRole role, string content, string? model);
    IReadOnlyList<ChatMessage> GetMessages(long conversationId);
    IReadOnlyList<ChatMessage> GetRecentMessages(long conversationId, int limit);
}

public interface IMemoryRepository
{
    IReadOnlyList<MemoryItem> List(bool onlyActive);
    MemoryItem Add(string content, string category, int importance);
    void Update(MemoryItem item);
    void Delete(long id);
}

public interface IGoalRepository
{
    /// <summary>includeClosed = false возвращает только активные цели.</summary>
    IReadOnlyList<Goal> List(bool includeClosed);
    Goal Add(string title, string notes);
    void Update(Goal goal);
    void SetStatus(long id, GoalStatus status);
    void Delete(long id);
}

public interface IActivityRepository
{
    void Add(string category, string message);
    IReadOnlyList<ActivityEntry> Recent(int limit);
    void Clear();
}

public interface IPersonaRepository
{
    Persona Get();
    void Save(Persona persona);
}

public interface ISettingsRepository
{
    AppSettings Get();
    void Save(AppSettings settings);
}

public interface IBackupService
{
    string BackupDirectory { get; }
    BackupInfo Create(BackupKind kind, string? targetPath = null);
    void Restore(string zipPath);
    IReadOnlyList<BackupInfo> List();
    void PruneAutomatic(int keep);
}
