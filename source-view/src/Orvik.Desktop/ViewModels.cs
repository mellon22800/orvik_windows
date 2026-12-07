using System.ComponentModel;
using Orvik.Core.Models;

namespace Orvik.Desktop;

public sealed record ConversationItem(long Id, string Title, string Updated);

public sealed class MessageItem : INotifyPropertyChanged
{
    private string _text;

    public MessageItem(bool isUser, string author, string text, string time)
    {
        IsUser = isUser;
        Author = author;
        _text = text;
        Time = time;
    }

    public bool IsUser { get; }
    public string Author { get; }
    public string Time { get; }

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed record MemoryRow(MemoryItem Item)
{
    public string Preview => Item.Content.Replace('\n', ' ');
    public string Meta => $"{Item.Category} · {ImportanceName(Item.Importance)}" + (Item.IsActive ? "" : " · отключена");
    public static string ImportanceName(int i) => i switch { 3 => "критичная", 2 => "важная", _ => "обычная" };
}

public sealed record GoalRow(Goal Goal)
{
    public string Title => Goal.Title;
    public string Notes => Goal.Notes;
    public bool HasNotes => !string.IsNullOrWhiteSpace(Goal.Notes);
    public string StatusText => Goal.Status switch
    {
        GoalStatus.Done => "Выполнена" + (Goal.CompletedAt is { } d ? $" · {d.ToLocalTime():dd.MM.yyyy}" : ""),
        GoalStatus.Archived => "В архиве",
        _ => $"Активна · с {Goal.CreatedAt.ToLocalTime():dd.MM.yyyy}",
    };
}

public sealed record ActivityRow(string Time, string Category, string Message);

public sealed record ModelRow(string Name, string Details);

public sealed record BackupRow(string Path, string Text);
