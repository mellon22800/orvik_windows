using System.Windows;
using System.Windows.Controls;

namespace Orvik.Desktop.Pages;

public partial class ActivityPage : UserControl, IPage
{
    public ActivityPage() => InitializeComponent();

    public void OnShown() => Reload();

    private void Reload()
    {
        var rows = App.Engine.RecentActivity(500)
            .Select(a => new ActivityRow(a.Timestamp.ToLocalTime().ToString("dd.MM.yyyy HH:mm"), a.Category, a.Message))
            .ToList();
        Log.ItemsSource = rows;
        CountText.Text = $"Показаны последние {rows.Count} записей";
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => Reload();

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        var ok = MessageBox.Show("Очистить весь журнал активности?", "Orvik", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (ok != MessageBoxResult.Yes) return;
        App.Engine.ClearActivity();
        Reload();
    }
}
