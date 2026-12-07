using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Orvik.Core.Models;
using Orvik.Desktop.Dialogs;

namespace Orvik.Desktop.Pages;

public partial class ChatPage : UserControl, IPage
{
    private readonly ObservableCollection<MessageItem> _messages = new();
    private long? _currentId;
    private CancellationTokenSource? _cts;
    private bool _busy;
    private bool _suppress;

    public ChatPage()
    {
        InitializeComponent();
        MessageList.ItemsSource = _messages;
        Scroll.PreviewMouseWheel += (_, e) =>
        {
            Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset - e.Delta);
            e.Handled = true;
        };
    }

    public void OnShown()
    {
        if (_busy) return;
        ReloadConversations();
        UpdateHeader();
        Input.Focus();
    }

    private void UpdateHeader()
    {
        var s = App.Engine.GetSettings();
        ModelHint.Text = string.IsNullOrWhiteSpace(s.ModelName)
            ? "Модель не выбрана — откройте раздел «Модель»"
            : $"{App.Engine.GetPersona().Name} · модель {s.ModelName}";
    }

    private void ReloadConversations()
    {
        _suppress = true;
        var list = App.Engine.ListConversations()
            .Select(c => new ConversationItem(c.Id, c.Title, c.UpdatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm")))
            .ToList();
        ConvList.ItemsSource = list;
        var sel = list.FirstOrDefault(c => c.Id == _currentId) ?? list.FirstOrDefault();
        ConvList.SelectedItem = sel;
        _currentId = sel?.Id;
        ConvTitle.Text = sel?.Title ?? "Нет бесед";
        _suppress = false;
        LoadMessages();
    }

    private void LoadMessages()
    {
        _messages.Clear();
        if (_currentId is long id)
        {
            var name = App.Engine.GetPersona().Name;
            foreach (var m in App.Engine.GetMessages(id))
                _messages.Add(ToItem(m, name));
        }
        ScrollToEnd();
    }

    private static MessageItem ToItem(ChatMessage m, string botName) =>
        new(m.Role == MessageRole.User, m.Role == MessageRole.User ? "Вы" : botName,
            m.Content, m.CreatedAt.ToLocalTime().ToString("dd.MM HH:mm"));

    private void ScrollToEnd() =>
        Dispatcher.BeginInvoke(new Action(() => Scroll.ScrollToEnd()), DispatcherPriority.Background);

    private void SetBusy(bool busy)
    {
        _busy = busy;
        SendBtn.Content = busy ? "Стоп" : "Отправить";
        ConvList.IsEnabled = !busy;
        NewBtn.IsEnabled = !busy;
        RenameBtn.IsEnabled = !busy;
        DeleteBtn.IsEnabled = !busy;
    }

    private void SetStatus(string text, bool error = false)
    {
        StatusText.Text = text;
        StatusText.Foreground = (Brush)FindResource(error ? "DangerBrush" : "MutedBrush");
    }

    private void Conv_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || ConvList.SelectedItem is not ConversationItem item) return;
        _currentId = item.Id;
        ConvTitle.Text = item.Title;
        SetStatus("");
        LoadMessages();
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        if (_currentId is not null && _messages.Count == 0) { Input.Focus(); return; }
        var c = App.Engine.NewConversation();
        _currentId = c.Id;
        ReloadConversations();
        Input.Focus();
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (ConvList.SelectedItem is not ConversationItem item) return;
        var title = InputDialog.Ask(Window.GetWindow(this), "Переименовать беседу", "Новое название:", item.Title);
        if (string.IsNullOrWhiteSpace(title)) return;
        App.Engine.RenameConversation(item.Id, title);
        ReloadConversations();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (ConvList.SelectedItem is not ConversationItem item) return;
        var ok = MessageBox.Show($"Удалить беседу «{item.Title}» вместе со всеми сообщениями?", "Orvik",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (ok != MessageBoxResult.Yes) return;
        App.Engine.DeleteConversation(item.Id);
        _currentId = null;
        ReloadConversations();
    }

    private void Input_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            if (!_busy) Send_Click(sender, e);
        }
    }

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) { _cts?.Cancel(); return; }

        var text = Input.Text.Trim();
        if (text.Length == 0) return;
        if (string.IsNullOrWhiteSpace(App.Engine.GetSettings().ModelName))
        {
            SetStatus("Модель не выбрана. Откройте раздел «Модель» и выберите установленную модель.", true);
            return;
        }

        if (_currentId is null)
        {
            _currentId = App.Engine.NewConversation().Id;
            ReloadConversations();
        }
        long convId = _currentId.Value;

        var botName = App.Engine.GetPersona().Name;
        _messages.Add(new MessageItem(true, "Вы", text, DateTime.Now.ToString("dd.MM HH:mm")));
        var bot = new MessageItem(false, botName, "…", DateTime.Now.ToString("dd.MM HH:mm"));
        _messages.Add(bot);
        Input.Clear();
        SetStatus("Орвик думает…");
        SetBusy(true);
        ScrollToEnd();

        _cts = new CancellationTokenSource();

        // Batch tiny Ollama chunks to avoid flooding the WPF dispatcher.
        var pending = new System.Text.StringBuilder();
        var response = new System.Text.StringBuilder();
        var pendingLock = new object();
        bool first = true;
        var renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        renderTimer.Tick += (_, _) =>
        {
            string batch;
            lock (pendingLock)
            {
                if (pending.Length == 0) return;
                batch = pending.ToString();
                pending.Clear();
            }

            response.Append(batch);
            if (first)
            {
                bot.Text = "";
                first = false;
                SetStatus("Генерация…");
            }
            bot.Text = response.ToString();
            if (Scroll.VerticalOffset >= Scroll.ScrollableHeight - 60) ScrollToEnd();
        };
        renderTimer.Start();

        ChatResult result;
        try
        {
            result = await App.Engine.SendAsync(convId, text, chunk =>
            {
                lock (pendingLock) pending.Append(chunk);
            }, _cts.Token);
        }
        finally
        {
            renderTimer.Stop();
            string remaining;
            lock (pendingLock)
            {
                remaining = pending.ToString();
                pending.Clear();
            }
            if (remaining.Length > 0)
            {
                response.Append(remaining);
                if (first) { bot.Text = ""; first = false; SetStatus("Генерация…"); }
                bot.Text = response.ToString();
            }
            _cts.Dispose();
            _cts = null;
        }

        SetBusy(false);
        ReloadConversations();
        UpdateHeader();

        if (result.Error is not null) SetStatus(result.Error, true);
        else if (result.Stopped) SetStatus("Остановлено.");
        else SetStatus("");
        Input.Focus();
    }

    private void Remember_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not MessageItem item || item.Text == "…") return;
        var text = item.Text.Length > 600 ? item.Text[..600] : item.Text;
        var edited = InputDialog.Ask(Window.GetWindow(this), "Сохранить в память",
            "Что именно запомнить? Можно отредактировать текст:", text, multiline: true);
        if (string.IsNullOrWhiteSpace(edited)) return;
        try
        {
            App.Engine.AddMemory(edited, MemoryCategories.Other, 2);
            SetStatus("Сохранено в память (раздел «Память»).");
        }
        catch (Exception ex) { SetStatus(ex.Message, true); }
    }
}
