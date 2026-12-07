using System.Security.Cryptography;
using System.Text;
using Orvik.Core.Abstractions;
using Orvik.Core.Models;

namespace Orvik.Core.Services;

/// <summary>
/// Единая точка входа в ядро. Её используют и WPF-интерфейс, и локальный API (Godot/Android).
/// Личность, память и цели живут в хранилище и не зависят от того, какая модель подключена.
/// </summary>
public sealed class OrvikEngine
{
    private readonly IConversationRepository _conversations;
    private readonly IMemoryRepository _memory;
    private readonly IGoalRepository _goals;
    private readonly IActivityRepository _activity;
    private readonly IPersonaRepository _persona;
    private readonly ISettingsRepository _settingsRepo;
    private readonly ILanguageModel _llm;
    private readonly SemaphoreSlim _gate = new(1, 1); // одна генерация за раз — важно для слабого железа
    private AppSettings _settings = new();

    public event Action? SettingsChanged;

    public OrvikEngine(
        IConversationRepository conversations,
        IMemoryRepository memory,
        IGoalRepository goals,
        IActivityRepository activity,
        IPersonaRepository persona,
        ISettingsRepository settings,
        ILanguageModel llm)
    {
        _conversations = conversations;
        _memory = memory;
        _goals = goals;
        _activity = activity;
        _persona = persona;
        _settingsRepo = settings;
        _llm = llm;
    }

    public string ModelProviderName => _llm.Name;
    public bool IsGenerating => _gate.CurrentCount == 0;

    // ---------- Запуск и настройки ----------

    public void Initialize()
    {
        Reload();
        Log(ActivityCategory.System, $"Orvik {OrvikInfo.Version} запущен");
    }

    /// <summary>Перечитать настройки из хранилища (например, после восстановления из копии).</summary>
    public void Reload()
    {
        var s = _settingsRepo.Get();
        Sanitize(s);
        if (string.IsNullOrWhiteSpace(s.LocalApiToken))
        {
            s.LocalApiToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            _settingsRepo.Save(s);
        }
        _settings = s;
        try { _llm.Configure(s.OllamaUrl); }
        catch (Exception ex) { Log(ActivityCategory.Error, $"Адрес модели: {ex.Message}"); }
        SettingsChanged?.Invoke();
    }

    public AppSettings GetSettings() => _settings.Clone();

    /// <summary>Сохраняет настройки. Бросает ArgumentException, если адрес модели недопустим.</summary>
    public void SaveSettings(AppSettings newSettings)
    {
        var s = newSettings.Clone();
        Sanitize(s);
        if (string.IsNullOrWhiteSpace(s.LocalApiToken)) s.LocalApiToken = _settings.LocalApiToken;
        _llm.Configure(s.OllamaUrl); // бросит исключение до сохранения, если адрес плохой

        var old = _settings;
        _settingsRepo.Save(s);
        _settings = s;

        if (old.ModelName != s.ModelName)
            Log(ActivityCategory.Model, $"Модель: «{Show(old.ModelName)}» → «{Show(s.ModelName)}»");
        else
            Log(ActivityCategory.Settings, "Настройки сохранены");
        SettingsChanged?.Invoke();
    }

    private static string Show(string name) => string.IsNullOrWhiteSpace(name) ? "не выбрана" : name;

    private static void Sanitize(AppSettings s)
    {
        s.OllamaUrl = string.IsNullOrWhiteSpace(s.OllamaUrl) ? "http://localhost:11434" : s.OllamaUrl.Trim();
        s.ModelName ??= "";
        s.ModelName = s.ModelName.Trim();
        s.Temperature = Math.Clamp(s.Temperature, 0.0, 2.0);
        s.ContextSize = Math.Clamp(s.ContextSize, 1024, 32768);
        s.MaxHistoryMessages = Math.Clamp(s.MaxHistoryMessages, 2, 100);
        s.KeepAliveMinutes = Math.Clamp(s.KeepAliveMinutes, 0, 120);
        s.MaxOutputTokens = Math.Clamp(s.MaxOutputTokens, 128, 2048);
        s.FontSize = Math.Clamp(s.FontSize, 10, 24);
        s.BackupsToKeep = Math.Clamp(s.BackupsToKeep, 1, 50);
        s.LocalApiPort = Math.Clamp(s.LocalApiPort, 1024, 65535);
        s.LocalApiToken ??= "";
    }

    public void RegenerateApiToken()
    {
        var s = _settings.Clone();
        s.LocalApiToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        _settingsRepo.Save(s);
        _settings = s;
        Log(ActivityCategory.Settings, "Токен локального API перевыпущен");
        SettingsChanged?.Invoke();
    }

    // ---------- Журнал ----------

    public void Log(string category, string message)
    {
        try { _activity.Add(category, message); } catch { /* журнал не должен ронять приложение */ }
    }

    public IReadOnlyList<ActivityEntry> RecentActivity(int limit = 500) => _activity.Recent(limit);

    public void ClearActivity()
    {
        _activity.Clear();
        Log(ActivityCategory.System, "Журнал очищен");
    }

    // ---------- Личность ----------

    public Persona GetPersona() => _persona.Get();

    public void SavePersona(Persona p)
    {
        if (string.IsNullOrWhiteSpace(p.Name)) throw new ArgumentException("Имя не может быть пустым.");
        p.Name = p.Name.Trim();
        _persona.Save(p);
        Log(ActivityCategory.Persona, "Личность обновлена");
    }

    public void ResetPersona()
    {
        _persona.Save(Persona.CreateDefault());
        Log(ActivityCategory.Persona, "Личность сброшена к стандартной");
    }

    /// <summary>Системный промпт в том виде, в каком он уйдёт модели (без учёта конкретного вопроса).</summary>
    public string BuildSystemPromptPreview()
    {
        int ctx = _settings.ContextSize;
        var mem = MemorySelector.Select(_memory.List(true), null, (int)(ctx * 0.35));
        var goals = SelectGoals(ctx);
        return PromptBuilder.BuildSystemPrompt(_persona.Get(), mem, goals, DateTime.Now);
    }

    // ---------- Беседы ----------

    public IReadOnlyList<Conversation> ListConversations() => _conversations.List();
    public IReadOnlyList<ChatMessage> GetMessages(long conversationId) => _conversations.GetMessages(conversationId);
    public Conversation? GetConversation(long id) => _conversations.Get(id);

    public Conversation NewConversation()
    {
        var c = _conversations.Create(Conversation.DefaultTitle);
        Log(ActivityCategory.Chat, "Создана новая беседа");
        return c;
    }

    public void RenameConversation(long id, string title)
    {
        title = title.Trim();
        if (title.Length == 0) return;
        _conversations.Rename(id, Truncate(title, 80));
    }

    public void DeleteConversation(long id)
    {
        var c = _conversations.Get(id);
        _conversations.Delete(id);
        Log(ActivityCategory.Chat, $"Беседа удалена: «{c?.Title}»");
    }

    // ---------- Память ----------

    public IReadOnlyList<MemoryItem> ListMemory() => _memory.List(false);

    public MemoryItem AddMemory(string content, string category, int importance)
    {
        content = NormalizeMemory(content);
        var item = _memory.Add(content, category, Math.Clamp(importance, 1, 3));
        Log(ActivityCategory.Memory, $"Добавлено: {Truncate(content, 60)}");
        return item;
    }

    public void UpdateMemory(MemoryItem item)
    {
        item.Content = NormalizeMemory(item.Content);
        item.Importance = Math.Clamp(item.Importance, 1, 3);
        _memory.Update(item);
        Log(ActivityCategory.Memory, $"Изменено: {Truncate(item.Content, 60)}");
    }

    public void DeleteMemory(long id)
    {
        _memory.Delete(id);
        Log(ActivityCategory.Memory, "Запись памяти удалена");
    }

    private static string NormalizeMemory(string content)
    {
        content = (content ?? "").Trim();
        if (content.Length == 0) throw new ArgumentException("Запись памяти не может быть пустой.");
        return Truncate(content, 1000);
    }

    // ---------- Цели ----------

    public IReadOnlyList<Goal> ListGoals(bool includeClosed) => _goals.List(includeClosed);

    public Goal AddGoal(string title, string notes)
    {
        title = (title ?? "").Trim();
        if (title.Length == 0) throw new ArgumentException("Название цели не может быть пустым.");
        var g = _goals.Add(Truncate(title, 200), (notes ?? "").Trim());
        Log(ActivityCategory.Goals, $"Новая цель: {Truncate(title, 60)}");
        return g;
    }

    public void UpdateGoal(Goal goal)
    {
        if (string.IsNullOrWhiteSpace(goal.Title)) throw new ArgumentException("Название цели не может быть пустым.");
        _goals.Update(goal);
        Log(ActivityCategory.Goals, $"Цель изменена: {Truncate(goal.Title, 60)}");
    }

    public void SetGoalStatus(Goal goal, GoalStatus status)
    {
        _goals.SetStatus(goal.Id, status);
        var verb = status switch { GoalStatus.Done => "выполнена", GoalStatus.Archived => "в архиве", _ => "снова активна" };
        Log(ActivityCategory.Goals, $"Цель {verb}: {Truncate(goal.Title, 60)}");
    }

    public void DeleteGoal(Goal goal)
    {
        _goals.Delete(goal.Id);
        Log(ActivityCategory.Goals, $"Цель удалена: {Truncate(goal.Title, 60)}");
    }

    // ---------- Модель ----------

    public async Task<LlmStatus> CheckModelAsync(CancellationToken ct = default) =>
        await _llm.CheckAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken ct = default) =>
        await _llm.ListModelsAsync(ct).ConfigureAwait(false);

    // ---------- Чат ----------

    /// <summary>
    /// Отправляет сообщение и стримит ответ. Не бросает исключений для ожидаемых ошибок:
    /// результат содержит Error / Stopped. Частичный ответ при остановке сохраняется.
    /// </summary>
    public async Task<ChatResult> SendAsync(
        long conversationId, string userText, Action<string>? onToken, CancellationToken ct = default)
    {
        userText = (userText ?? "").Trim();
        if (userText.Length == 0)
            return new ChatResult(conversationId, null, false, "Пустое сообщение.");

        var settings = _settings;
        if (string.IsNullOrWhiteSpace(settings.ModelName))
            return new ChatResult(conversationId, null, false,
                "Модель не выбрана. Откройте раздел «Модель» и выберите установленную модель Ollama.");
        if (_conversations.Get(conversationId) is null)
            return new ChatResult(conversationId, null, false, "Беседа не найдена.");

        try { await _gate.WaitAsync(ct).ConfigureAwait(false); }
        catch (OperationCanceledException) { return new ChatResult(conversationId, null, true, null); }

        try
        {
            _conversations.AddMessage(conversationId, MessageRole.User, userText, null);
            AutoTitle(conversationId, userText);

            var request = BuildRequest(conversationId, userText, settings);
            var sb = new StringBuilder();
            Exception? failure = null;
            try
            {
                await foreach (var chunk in _llm.StreamChatAsync(request, ct).ConfigureAwait(false))
                {
                    sb.Append(chunk);
                    onToken?.Invoke(chunk);
                }
            }
            catch (Exception ex) { failure = ex; }

            var text = sb.ToString().Trim();
            ChatMessage? reply = text.Length > 0
                ? _conversations.AddMessage(conversationId, MessageRole.Assistant, text, settings.ModelName)
                : null;

            if (failure is OperationCanceledException)
            {
                Log(ActivityCategory.Chat, "Генерация остановлена пользователем");
                return new ChatResult(conversationId, reply, true, null);
            }
            if (failure is not null)
            {
                Log(ActivityCategory.Error, $"Ошибка модели: {failure.Message}");
                return new ChatResult(conversationId, reply, false, failure.Message);
            }
            if (reply is null)
            {
                Log(ActivityCategory.Error, "Модель вернула пустой ответ");
                return new ChatResult(conversationId, null, false, "Модель вернула пустой ответ.");
            }

            Log(ActivityCategory.Chat, $"Ответ получен ({settings.ModelName}, {text.Length} симв.)");
            return new ChatResult(conversationId, reply, false, null);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void AutoTitle(long conversationId, string userText)
    {
        var conv = _conversations.Get(conversationId);
        if (conv is null || conv.Title != Conversation.DefaultTitle) return;
        var firstLine = userText.Split('\n')[0].Trim();
        _conversations.Rename(conversationId, Truncate(firstLine, 40));
    }

    private LlmRequest BuildRequest(long conversationId, string query, AppSettings s)
    {
        int ctx = s.ContextSize;
        var memories = MemorySelector.Select(_memory.List(true), query, (int)(ctx * 0.35));
        var goals = SelectGoals(ctx);
        var system = PromptBuilder.BuildSystemPrompt(_persona.Get(), memories, goals, DateTime.Now);
        var history = _conversations.GetRecentMessages(conversationId, s.MaxHistoryMessages);
        var messages = PromptBuilder.BuildMessages(system, history, ctx);
        return new LlmRequest(s.ModelName, messages, s.Temperature, ctx, s.KeepAliveMinutes, s.MaxOutputTokens);
    }

    private IReadOnlyList<Goal> SelectGoals(int contextSize)
    {
        int budget = (int)(contextSize * 0.2);
        var result = new List<Goal>();
        int used = 0;
        foreach (var g in _goals.List(false))
        {
            int len = g.Title.Length + g.Notes.Length + 6;
            if (result.Count > 0 && used + len > budget) break;
            result.Add(g);
            used += len;
        }
        return result;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max].TrimEnd() + "…";
}
