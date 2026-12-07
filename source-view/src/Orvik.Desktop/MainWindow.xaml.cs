using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Orvik.Core.Models;
using Orvik.Desktop.Pages;

namespace Orvik.Desktop;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, UserControl> _pages = new();
    private string _currentKey = "chat";

    public MainWindow()
    {
        InitializeComponent();
        VersionText.Text = $"версия {OrvikInfo.Version}";
        ApplySettings();
        App.Engine.SettingsChanged += () => Dispatcher.BeginInvoke(new Action(() =>
        {
            ApplySettings();
            _ = RefreshStatusAsync();
        }));
        NavChat.IsChecked = true;
        _ = RefreshStatusAsync();
    }

    private void ApplySettings() => FontSize = App.Engine.GetSettings().FontSize;

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string key }) Show(key);
    }

    private void Show(string key)
    {
        _currentKey = key;
        if (!_pages.TryGetValue(key, out var page))
        {
            page = key switch
            {
                "chat" => new ChatPage(),
                "memory" => new MemoryPage(),
                "goals" => new GoalsPage(),
                "persona" => new PersonaPage(),
                "activity" => new ActivityPage(),
                "model" => new ModelPage(),
                _ => new SettingsPage(),
            };
            _pages[key] = page;
        }
        PageHost.Content = page;
        (page as IPage)?.OnShown();
    }

    /// <summary>Пересоздаёт страницы, например после восстановления данных из резервной копии.</summary>
    public void RebuildPages()
    {
        _pages.Clear();
        Show(_currentKey);
        _ = RefreshStatusAsync();
    }

    public async Task RefreshStatusAsync()
    {
        try
        {
            var model = App.Engine.GetSettings().ModelName;
            var st = await App.Engine.CheckModelAsync();
            if (st.Available)
            {
                StatusText.Foreground = (Brush)FindResource("OkBrush");
                StatusText.Text = $"Ollama {st.Version} подключена · модель: " +
                                  (string.IsNullOrWhiteSpace(model) ? "не выбрана" : model);
            }
            else
            {
                StatusText.Foreground = (Brush)FindResource("DangerBrush");
                StatusText.Text = $"Ollama недоступна: {st.Error}";
            }
        }
        catch (Exception ex)
        {
            StatusText.Foreground = (Brush)FindResource("DangerBrush");
            StatusText.Text = ex.Message;
        }
    }
}
