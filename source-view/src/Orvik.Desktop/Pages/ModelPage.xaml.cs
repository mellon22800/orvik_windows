using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Orvik.Core.Models;

namespace Orvik.Desktop.Pages;

public partial class ModelPage : UserControl, IPage
{
    private bool _loading;

    public ModelPage() => InitializeComponent();

    public void OnShown()
    {
        var s = App.Engine.GetSettings();
        _loading = true;
        UrlBox.Text = s.OllamaUrl;
        TempSlider.Value = s.Temperature;
        UiHelpers.FillInts(CtxBox, new[] { 1024, 2048, 4096, 8192 }, s.ContextSize);
        UiHelpers.FillInts(HistoryBox, new[] { 6, 10, 20, 40 }, s.MaxHistoryMessages);
        UiHelpers.FillInts(KeepBox, new[] { 0, 1, 5, 10, 15, 30 }, s.KeepAliveMinutes);
        UiHelpers.FillInts(OutputBox, new[] { 256, 384, 512, 768, 1024 }, s.MaxOutputTokens);
        _loading = false;
        UpdateTempText();
        ShowCurrent();
        _ = RefreshAsync(false);
    }

    private void ShowCurrent()
    {
        var m = App.Engine.GetSettings().ModelName;
        CurrentText.Text = "Текущая модель: " + (string.IsNullOrWhiteSpace(m) ? "не выбрана" : m);
    }

    private void SetConn(string text, bool error)
    {
        ConnText.Text = text;
        ConnText.Foreground = (Brush)FindResource(error ? "DangerBrush" : "OkBrush");
    }

    private void UpdateTempText() => TempText.Text = $"Температура: {TempSlider.Value:0.00}";

    private void Temp_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TempText is null) return;
        UpdateTempText();
    }

    private async void Check_Click(object sender, RoutedEventArgs e) => await RefreshAsync(true);

    private async Task RefreshAsync(bool applyUrl)
    {
        try
        {
            if (applyUrl)
            {
                var s = App.Engine.GetSettings();
                s.OllamaUrl = UrlBox.Text.Trim();
                App.Engine.SaveSettings(s);
            }

            var st = await App.Engine.CheckModelAsync();
            if (!st.Available)
            {
                SetConn($"Ollama недоступна: {st.Error}", true);
                ModelList.ItemsSource = null;
                return;
            }

            var models = await App.Engine.ListModelsAsync();
            var rows = models.Select(m => new ModelRow(m.Name, Describe(m))).ToList();
            ModelList.ItemsSource = rows;
            var current = App.Engine.GetSettings().ModelName;
            ModelList.SelectedItem = rows.FirstOrDefault(r => r.Name == current);
            SetConn(rows.Count == 0
                ? $"Ollama {st.Version} подключена, но моделей нет. Установите: ollama pull qwen2.5:3b"
                : $"Ollama {st.Version} подключена. Моделей: {rows.Count}.", rows.Count == 0);
        }
        catch (ArgumentException ex) { SetConn(ex.Message, true); }
        catch (Exception ex) { SetConn(ex.Message, true); }
    }

    private static string Describe(ModelInfo m)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(m.ParameterSize)) parts.Add(m.ParameterSize);
        if (!string.IsNullOrEmpty(m.Quantization)) parts.Add(m.Quantization);
        if (m.SizeBytes > 0) parts.Add($"{m.SizeBytes / 1024.0 / 1024.0 / 1024.0:0.0} ГБ");
        return string.Join(" · ", parts);
    }

    private void Use_Click(object sender, RoutedEventArgs e)
    {
        if (ModelList.SelectedItem is not ModelRow row)
        {
            SetConn("Выберите модель в списке.", true);
            return;
        }
        var s = App.Engine.GetSettings();
        s.ModelName = row.Name;
        App.Engine.SaveSettings(s);
        ShowCurrent();
        SetConn($"Выбрана модель {row.Name}.", false);
    }

    private void FastProfile_Click(object sender, RoutedEventArgs e)
    {
        _loading = true;
        UiHelpers.FillInts(CtxBox, new[] { 1024, 2048, 4096, 8192 }, 2048);
        UiHelpers.FillInts(HistoryBox, new[] { 6, 10, 20, 40 }, 6);
        UiHelpers.FillInts(KeepBox, new[] { 0, 1, 5, 10, 15, 30 }, 10);
        UiHelpers.FillInts(OutputBox, new[] { 256, 384, 512, 768, 1024 }, 384);
        _loading = false;
        SaveParams_Click(sender, e);
        SetConn("Быстрый профиль включён: контекст 2048, история 6 сообщений, ответ до 384 токенов.", false);
    }

    private void SaveParams_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = App.Engine.GetSettings();
        s.Temperature = Math.Round(TempSlider.Value, 2);
        if (CtxBox.SelectedItem is int ctx) s.ContextSize = ctx;
        if (HistoryBox.SelectedItem is int h) s.MaxHistoryMessages = h;
        if (KeepBox.SelectedItem is int k) s.KeepAliveMinutes = k;
        if (OutputBox.SelectedItem is int output) s.MaxOutputTokens = output;
        App.Engine.SaveSettings(s);
        SetConn("Параметры сохранены.", false);
    }
}
