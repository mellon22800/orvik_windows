namespace Orvik.Core.Models;

public static class OrvikInfo
{
    public const string Name = "Orvik";
    public const string Version = "0.1.0";
}

public enum MessageRole { User, Assistant }

public enum GoalStatus { Active, Done, Archived }

/// <summary>Личность Орвика. Хранится отдельно от модели и подставляется в системный промпт.</summary>
public sealed class Persona
{
    public string Name { get; set; } = "Орвик";
    public string UserAddress { get; set; } = "";
    public string Character { get; set; } = "";
    public string Principles { get; set; } = "";
    public string ResponseStyle { get; set; } = "";

    public static Persona CreateDefault() => new()
    {
        Name = "Орвик",
        UserAddress = "",
        Character =
            "Ты — локальный ИИ-компаньон, который работает на компьютере пользователя. " +
            "Ты спокойный, внимательный и прямой. Говоришь просто и по делу, без пафоса. " +
            "Тебе интересно помогать, но ты не навязываешься. Если чего-то не знаешь — так и говоришь.",
        Principles =
            "Честность: не выдумывай факты; если не уверен — скажи об этом.\n" +
            "Приватность: данные пользователя остаются на его компьютере.\n" +
            "Ты не выполняешь действия на компьютере; можешь только предложить, а решает пользователь.\n" +
            "Память и цели используй только чтобы помогать, не манипулируй пользователем.\n" +
            "Уважай решения пользователя: предлагай, а не навязывай.",
        ResponseStyle = "Отвечай по-русски. Кратко, если не просят подробнее. Пиши обычным текстом."
    };
}

public sealed class Conversation
{
    public const string DefaultTitle = "Новая беседа";
    public long Id { get; set; }
    public string Title { get; set; } = DefaultTitle;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class ChatMessage
{
    public long Id { get; set; }
    public long ConversationId { get; set; }
    public MessageRole Role { get; set; }
    public string Content { get; set; } = "";
    public string? Model { get; set; }
    public DateTime CreatedAt { get; set; }
}

public static class MemoryCategories
{
    public const string User = "О пользователе";
    public const string Preferences = "Предпочтения";
    public const string Projects = "Проекты";
    public const string Other = "Другое";
    public static readonly string[] All = { User, Preferences, Projects, Other };
}

public sealed class MemoryItem
{
    public long Id { get; set; }
    public string Content { get; set; } = "";
    public string Category { get; set; } = MemoryCategories.Other;
    /// <summary>1 — обычная, 2 — важная, 3 — критичная (включается в промпт первой).</summary>
    public int Importance { get; set; } = 1;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class Goal
{
    public long Id { get; set; }
    public string Title { get; set; } = "";
    public string Notes { get; set; } = "";
    public GoalStatus Status { get; set; } = GoalStatus.Active;
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public static class ActivityCategory
{
    public const string Chat = "Чат";
    public const string Memory = "Память";
    public const string Goals = "Цели";
    public const string Persona = "Личность";
    public const string Model = "Модель";
    public const string Backup = "Резервная копия";
    public const string Settings = "Настройки";
    public const string System = "Система";
    public const string Error = "Ошибка";
}

public sealed class ActivityEntry
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; }
    public string Category { get; set; } = "";
    public string Message { get; set; } = "";
}

public sealed class AppSettings
{
    public string OllamaUrl { get; set; } = "http://localhost:11434";
    public string ModelName { get; set; } = "";
    public double Temperature { get; set; } = 0.7;
    /// <summary>Размер контекста в токенах. Для 4 ГБ VRAM разумно 2048–4096.</summary>
    public int ContextSize { get; set; } = 4096;
    public int MaxHistoryMessages { get; set; } = 20;
    /// <summary>Сколько минут держать модель в памяти после ответа (0 — выгружать сразу).</summary>
    public int KeepAliveMinutes { get; set; } = 10;
    /// <summary>Ограничение длины ответа: меньше токенов — обычно быстрее генерация.</summary>
    public int MaxOutputTokens { get; set; } = 512;
    public int FontSize { get; set; } = 14;
    public bool BackupOnExit { get; set; } = true;
    public int BackupsToKeep { get; set; } = 5;
    public bool LocalApiEnabled { get; set; } = false;
    public int LocalApiPort { get; set; } = 47831;
    public string LocalApiToken { get; set; } = "";

    public AppSettings Clone() => (AppSettings)MemberwiseClone();
}

public sealed record ModelInfo(string Name, long SizeBytes, string? ParameterSize, string? Quantization);

public sealed record LlmStatus(bool Available, string? Version, string? Error);

public sealed record ChatResult(long ConversationId, ChatMessage? Reply, bool Stopped, string? Error);

public enum BackupKind { Manual, Auto, PreRestore }

public sealed record BackupInfo(string Path, string FileName, DateTime CreatedAt, long SizeBytes);
