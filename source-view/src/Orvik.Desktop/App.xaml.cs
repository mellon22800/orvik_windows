using System.IO;
using System.Windows;
using Orvik.Core.Abstractions;
using Orvik.Core.Models;
using Orvik.Core.Services;
using Orvik.Data;
using Orvik.Llm.Ollama;
using Orvik.LocalApi;

namespace Orvik.Desktop;

public partial class App : Application
{
    public static OrvikEngine Engine { get; private set; } = null!;
    public static IBackupService Backup { get; private set; } = null!;
    public static LocalApiServer Api { get; private set; } = null!;
    public static string DataDir { get; private set; } = "";

    private Mutex? _singleInstance;
    private OllamaClient? _ollama;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, "Orvik.Desktop.SingleInstance", out bool created);
        if (!created)
        {
            MessageBox.Show("Orvik уже запущен.", "Orvik", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            WriteCrashLog(args.Exception);
            MessageBox.Show($"Произошла ошибка:\n{args.Exception.Message}", "Orvik",
                MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        try
        {
            DataDir = Environment.GetEnvironmentVariable("ORVIK_DATA_DIR")
                      ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Orvik");

            var db = new OrvikDatabase(DataDir);
            db.Migrate();

            _ollama = new OllamaClient();
            Engine = new OrvikEngine(
                new SqliteConversationRepository(db),
                new SqliteMemoryRepository(db),
                new SqliteGoalRepository(db),
                new SqliteActivityRepository(db),
                new SqlitePersonaRepository(db),
                new SqliteSettingsRepository(db),
                _ollama);
            Backup = new SqliteBackupService(db, Path.Combine(DataDir, "backups"));
            Api = new LocalApiServer(Engine);

            Engine.Initialize();
            new MainWindow().Show();
            ApplyApiSettings();
        }
        catch (Exception ex)
        {
            WriteCrashLog(ex);
            MessageBox.Show($"Не удалось запустить Orvik:\n{ex.Message}", "Orvik",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <summary>Запускает или останавливает локальный API согласно настройкам. Возвращает текст ошибки или null.</summary>
    public static string? ApplyApiSettings()
    {
        var s = Engine.GetSettings();
        try
        {
            Api.Stop();
            if (s.LocalApiEnabled)
            {
                Api.Start(s.LocalApiPort, s.LocalApiToken);
                Engine.Log(ActivityCategory.System, $"Локальный API запущен на 127.0.0.1:{s.LocalApiPort}");
            }
            return null;
        }
        catch (Exception ex)
        {
            Engine.Log(ActivityCategory.Error, ex.Message);
            return ex.Message;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            Api?.Stop();
            if (Engine is not null)
            {
                var s = Engine.GetSettings();
                if (s.BackupOnExit)
                {
                    Backup.Create(BackupKind.Auto);
                    Backup.PruneAutomatic(s.BackupsToKeep);
                }
            }
        }
        catch { /* выход не должен падать из-за копии */ }
        _ollama?.Dispose();
        base.OnExit(e);
    }

    private static void WriteCrashLog(Exception ex)
    {
        try
        {
            var dir = Path.Combine(string.IsNullOrEmpty(DataDir)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Orvik")
                : DataDir, "logs");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"), $"[{DateTime.Now:O}]\n{ex}\n\n");
        }
        catch { }
    }
}
