using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Orvik.Core.Models;

namespace Orvik.Desktop.Pages;

public partial class SettingsPage : UserControl, IPage
{
    public SettingsPage() => InitializeComponent();

    public void OnShown()
    {
        var s = App.Engine.GetSettings();
        UiHelpers.FillInts(FontBox, new[] { 12, 13, 14, 15, 16, 18, 20 }, s.FontSize);
        UiHelpers.FillInts(KeepBox, new[] { 1, 3, 5, 10, 20 }, s.BackupsToKeep);
        BackupExitBox.IsChecked = s.BackupOnExit;
        ApiBox.IsChecked = s.LocalApiEnabled;
        PortBox.Text = s.LocalApiPort.ToString();
        TokenBox.Text = s.LocalApiToken;
        DataDirBox.Text = App.DataDir;
        ReloadBackups();
    }

    private void SetStatus(TextBlock target, string text, bool error = false)
    {
        target.Text = text;
        target.Foreground = (Brush)FindResource(error ? "DangerBrush" : "MutedBrush");
    }

    private void ReloadBackups()
    {
        BackupList.ItemsSource = App.Backup.List()
            .Select(b => new BackupRow(b.Path, $"{b.FileName}   ·   {b.SizeBytes / 1024.0:0} КБ   ·   {b.CreatedAt:dd.MM.yyyy HH:mm}"))
            .ToList();
    }

    private void CopyPath_Click(object sender, RoutedEventArgs e) => Clipboard.SetText(App.DataDir);
    private void CopyToken_Click(object sender, RoutedEventArgs e) => Clipboard.SetText(TokenBox.Text);

    private void NewToken_Click(object sender, RoutedEventArgs e)
    {
        App.Engine.RegenerateApiToken();
        TokenBox.Text = App.Engine.GetSettings().LocalApiToken;
        var err = App.ApplyApiSettings();
        SetStatus(StatusText, err ?? "Токен перевыпущен. Старый токен больше не действует.", err is not null);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(PortBox.Text.Trim(), out int port) || port < 1024 || port > 65535)
        {
            SetStatus(StatusText, "Порт должен быть числом от 1024 до 65535.", true);
            return;
        }

        var s = App.Engine.GetSettings();
        if (FontBox.SelectedItem is int font) s.FontSize = font;
        if (KeepBox.SelectedItem is int keep) s.BackupsToKeep = keep;
        s.BackupOnExit = BackupExitBox.IsChecked == true;
        s.LocalApiEnabled = ApiBox.IsChecked == true;
        s.LocalApiPort = port;
        App.Engine.SaveSettings(s);

        var err = App.ApplyApiSettings();
        if (err is not null) SetStatus(StatusText, err, true);
        else SetStatus(StatusText, s.LocalApiEnabled ? "Сохранено. Локальный API запущен." : "Сохранено.");
    }

    // ---------- Резервные копии ----------

    private async void BackupNow_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var info = await Task.Run(() => App.Backup.Create(BackupKind.Manual));
            App.Engine.Log(ActivityCategory.Backup, $"Создана копия: {info.FileName}");
            ReloadBackups();
            SetStatus(BackupStatus, $"Копия создана: {info.Path}");
        }
        catch (Exception ex) { Fail(ex, "Не удалось создать копию"); }
    }

    private async void BackupAs_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Сохранить резервную копию",
            Filter = "Резервная копия Orvik (*.zip)|*.zip",
            FileName = $"orvik-backup-{DateTime.Now:yyyyMMdd-HHmmss}.zip",
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var path = dlg.FileName;
            var info = await Task.Run(() => App.Backup.Create(BackupKind.Manual, path));
            App.Engine.Log(ActivityCategory.Backup, $"Копия сохранена: {info.FileName}");
            SetStatus(BackupStatus, $"Копия сохранена: {info.Path}");
        }
        catch (Exception ex) { Fail(ex, "Не удалось сохранить копию"); }
    }

    private void RestoreSelected_Click(object sender, RoutedEventArgs e)
    {
        if (BackupList.SelectedItem is not BackupRow row)
        {
            SetStatus(BackupStatus, "Выберите копию в списке.", true);
            return;
        }
        _ = RestoreAsync(row.Path);
    }

    private void RestoreFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Выберите резервную копию Orvik",
            Filter = "Резервная копия Orvik (*.zip)|*.zip",
        };
        if (dlg.ShowDialog() == true) _ = RestoreAsync(dlg.FileName);
    }

    private async Task RestoreAsync(string path)
    {
        if (App.Engine.IsGenerating)
        {
            SetStatus(BackupStatus, "Сейчас идёт генерация ответа. Дождитесь её окончания.", true);
            return;
        }
        var ok = MessageBox.Show(
            "Текущие данные (беседы, память, цели, личность, настройки) будут заменены данными из копии.\n\n" +
            "Перед этим Orvik автоматически сохранит страховочную копию текущих данных.\n\nПродолжить?",
            "Восстановление", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (ok != MessageBoxResult.Yes) return;

        try
        {
            App.Api.Stop();
            await Task.Run(() => App.Backup.Restore(path));
            App.Engine.Reload();
            App.Engine.Log(ActivityCategory.Backup, $"Данные восстановлены из: {Path.GetFileName(path)}");
            var apiError = App.ApplyApiSettings();
            (Application.Current.MainWindow as MainWindow)?.RebuildPages();
            SetStatus(BackupStatus, "Данные восстановлены." + (apiError is null ? "" : " " + apiError));
        }
        catch (Exception ex)
        {
            App.ApplyApiSettings();
            Fail(ex, "Не удалось восстановить данные");
        }
    }

    private void Fail(Exception ex, string title)
    {
        App.Engine.Log(ActivityCategory.Error, $"{title}: {ex.Message}");
        SetStatus(BackupStatus, $"{title}: {ex.Message}", true);
    }
}
