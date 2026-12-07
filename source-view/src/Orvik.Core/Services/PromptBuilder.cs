using System.Globalization;
using System.Text;
using Orvik.Core.Abstractions;
using Orvik.Core.Models;

namespace Orvik.Core.Services;

/// <summary>Собирает промпт из личности, памяти и целей. Не зависит от конкретной модели.</summary>
public static class PromptBuilder
{
    public const int ReservedForAnswerTokens = 512;
    /// <summary>Консервативная оценка для русского текста.</summary>
    public const double CharsPerToken = 2.0;

    private static readonly CultureInfo Ru = new("ru-RU");

    public static string BuildSystemPrompt(
        Persona persona,
        IReadOnlyList<MemoryItem> memories,
        IReadOnlyList<Goal> goals,
        DateTime now)
    {
        var sb = new StringBuilder();
        sb.Append("Тебя зовут ").Append(persona.Name.Trim()).AppendLine(".");
        if (!string.IsNullOrWhiteSpace(persona.Character))
            sb.AppendLine(persona.Character.Trim());
        if (!string.IsNullOrWhiteSpace(persona.UserAddress))
            sb.Append("К пользователю обращайся так: ").Append(persona.UserAddress.Trim()).AppendLine(".");

        var principles = SplitLines(persona.Principles);
        if (principles.Count > 0)
        {
            sb.AppendLine().AppendLine("Твои принципы:");
            foreach (var p in principles) sb.Append("- ").AppendLine(p);
        }

        if (!string.IsNullOrWhiteSpace(persona.ResponseStyle))
            sb.AppendLine().Append("Стиль ответа: ").AppendLine(persona.ResponseStyle.Trim());

        if (memories.Count > 0)
        {
            sb.AppendLine().AppendLine("Что ты помнишь о пользователе (сохранённая долговременная память; используй, когда уместно, не выдумывай новое):");
            foreach (var m in memories) sb.Append("- [").Append(m.Category).Append("] ").AppendLine(m.Content.Trim());
        }

        if (goals.Count > 0)
        {
            sb.AppendLine().AppendLine("Активные цели пользователя:");
            foreach (var g in goals)
            {
                sb.Append("- ").Append(g.Title.Trim());
                if (!string.IsNullOrWhiteSpace(g.Notes)) sb.Append(" (").Append(g.Notes.Trim()).Append(')');
                sb.AppendLine();
            }
        }

        sb.AppendLine().Append("Сегодня: ").Append(now.ToString("dddd, d MMMM yyyy", Ru)).Append('.');
        return sb.ToString().Trim();
    }

    /// <summary>Системное сообщение + последние сообщения беседы, уложенные в бюджет контекста.</summary>
    public static IReadOnlyList<LlmMessage> BuildMessages(
        string systemPrompt,
        IReadOnlyList<ChatMessage> history,
        int contextSize)
    {
        int budget = (int)((contextSize - ReservedForAnswerTokens) * CharsPerToken) - systemPrompt.Length;
        var kept = new List<ChatMessage>();
        int used = 0;
        for (int i = history.Count - 1; i >= 0; i--)
        {
            int len = history[i].Content.Length + 8;
            if (kept.Count > 0 && used + len > budget) break; // последнее сообщение остаётся всегда
            kept.Add(history[i]);
            used += len;
        }
        kept.Reverse();

        var result = new List<LlmMessage> { new("system", systemPrompt) };
        foreach (var m in kept)
            result.Add(new LlmMessage(m.Role == MessageRole.User ? "user" : "assistant", m.Content));
        return result;
    }

    private static List<string> SplitLines(string text) =>
        (text ?? "")
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.TrimStart('-', '•', '*', ' '))
            .Where(l => l.Length > 0)
            .ToList();
}
