using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Orvik.Core.Models;

namespace Orvik.Desktop.Pages;

public partial class MemoryPage : UserControl, IPage
{
    private List<MemoryItem> _all = new();
    private MemoryItem? _editing;

    public MemoryPage()
    {
        InitializeComponent();
        CategoryBox.ItemsSource = MemoryCategories.All;
        ImportanceBox.ItemsSource = new[] { "Обычная", "Важная", "Критичная" };
    }

    public void OnShown()
    {
        Reload();
        if (_editing is null) ClearEditor();
    }

    private void Reload()
    {
        _all = App.Engine.ListMemory().ToList();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var q = SearchBox.Text.Trim();
        var rows = _all
            .Where(m => q.Length == 0 || m.Content.Contains(q, StringComparison.CurrentCultureIgnoreCase))
            .Select(m => new MemoryRow(m))
            .ToList();
        MemList.ItemsSource = rows;
        if (_editing is not null)
            MemList.SelectedItem = rows.FirstOrDefault(r => r.Item.Id == _editing.Id);
    }

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        if (MemList is null) return;
        ApplyFilter();
    }

    private void Mem_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (MemList.SelectedItem is not MemoryRow row) return;
        _editing = row.Item;
        ContentBox.Text = row.Item.Content;
        CategoryBox.SelectedItem = row.Item.Category;
        ImportanceBox.SelectedIndex = Math.Clamp(row.Item.Importance, 1, 3) - 1;
        ActiveBox.IsChecked = row.Item.IsActive;
        DeleteBtn.IsEnabled = true;
        SetStatus("");
    }

    private void ClearEditor()
    {
        _editing = null;
        MemList.SelectedItem = null;
        ContentBox.Clear();
        CategoryBox.SelectedItem = MemoryCategories.Other;
        ImportanceBox.SelectedIndex = 0;
        ActiveBox.IsChecked = true;
        DeleteBtn.IsEnabled = false;
    }

    private void SetStatus(string text, bool error = false)
    {
        StatusText.Text = text;
        StatusText.Foreground = (Brush)FindResource(error ? "DangerBrush" : "MutedBrush");
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        ClearEditor();
        SetStatus("");
        ContentBox.Focus();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var category = CategoryBox.SelectedItem as string ?? MemoryCategories.Other;
            int importance = ImportanceBox.SelectedIndex + 1;
            if (_editing is null)
            {
                _editing = App.Engine.AddMemory(ContentBox.Text, category, importance);
                _editing.IsActive = ActiveBox.IsChecked == true;
                if (!_editing.IsActive) App.Engine.UpdateMemory(_editing);
            }
            else
            {
                _editing.Content = ContentBox.Text;
                _editing.Category = category;
                _editing.Importance = importance;
                _editing.IsActive = ActiveBox.IsChecked == true;
                App.Engine.UpdateMemory(_editing);
            }
            var id = _editing.Id;
            Reload();
            _editing = _all.FirstOrDefault(m => m.Id == id);
            ApplyFilter();
            DeleteBtn.IsEnabled = _editing is not null;
            SetStatus("Сохранено.");
        }
        catch (ArgumentException ex) { SetStatus(ex.Message, true); }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_editing is null) return;
        var ok = MessageBox.Show("Удалить эту запись памяти?", "Orvik", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (ok != MessageBoxResult.Yes) return;
        App.Engine.DeleteMemory(_editing.Id);
        ClearEditor();
        Reload();
        SetStatus("Удалено.");
    }
}
