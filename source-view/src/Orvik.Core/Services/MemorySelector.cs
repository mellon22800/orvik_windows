using Orvik.Core.Models;

namespace Orvik.Core.Services;

/// <summary>
/// Простой отбор записей памяти для промпта: важность + совпадение слов с запросом, в пределах бюджета символов.
/// Без эмбеддингов — намеренно, чтобы не нагружать слабое железо.
/// </summary>
public static class MemorySelector
{
    public static IReadOnlyList<MemoryItem> Select(IEnumerable<MemoryItem> all, string? query, int maxChars)
    {
        var keys = Tokenize(query);
        var ranked = all
            .Where(m => m.IsActive && !string.IsNullOrWhiteSpace(m.Content))
            .Select(m => (Item: m, Score: m.Importance * 10 + Hits(m.Content, keys) * 5))
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Item.UpdatedAt)
            .ToList();

        var result = new List<MemoryItem>();
        int used = 0;
        foreach (var (item, _) in ranked)
        {
            int len = item.Content.Length + item.Category.Length + 6;
            if (used + len > maxChars) continue;
            result.Add(item);
            used += len;
        }
        return result;
    }

    private static HashSet<string> Tokenize(string? text)
    {
        var set = new HashSet<string>();
        if (string.IsNullOrWhiteSpace(text)) return set;
        var word = new System.Text.StringBuilder();
        void Flush()
        {
            if (word.Length >= 4)
            {
                var w = word.ToString().ToLowerInvariant();
                set.Add(w.Length > 5 ? w[..5] : w); // грубая «основа» для русских окончаний
            }
            word.Clear();
        }
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch)) word.Append(ch); else Flush();
        }
        Flush();
        return set;
    }

    private static int Hits(string content, HashSet<string> keys)
    {
        if (keys.Count == 0) return 0;
        var lower = content.ToLowerInvariant();
        return keys.Count(k => lower.Contains(k, StringComparison.Ordinal));
    }
}
