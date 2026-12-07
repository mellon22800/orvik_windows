using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Orvik.Core.Models;

namespace Orvik.Desktop.Pages;

public partial class GoalsPage : UserControl, IPage
{
    public GoalsPage() => InitializeComponent();

    public void OnShown() => Reload();

    private Goal? Selected => (GoalList.SelectedItem as GoalRow)?.Goal;

    private void Reload()
    {
        var selectedId = Selected?.Id;
        var rows = App.Engine.ListGoals(ShowClosed.IsChecked == true).Select(g => new GoalRow(g)).ToList();
        GoalList.ItemsSource = rows;
        GoalList.SelectedItem = rows.FirstOrDefault(r => r.Goal.Id == selectedId);
    }

    private void SetStatus(string text, bool error = false)
    {
        StatusText.Text = text;
        StatusText.Foreground = (Brush)FindResource(error ? "DangerBrush" : "MutedBrush");
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (GoalList is null) return;
        Reload();
    }

    private void Goal_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Selected is not { } g) return;
        TitleBox.Text = g.Title;
        NotesBox.Text = g.Notes;
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            App.Engine.AddGoal(TitleBox.Text, NotesBox.Text);
            TitleBox.Clear();
            NotesBox.Clear();
            GoalList.SelectedItem = null;
            Reload();
            SetStatus("Цель добавлена.");
        }
        catch (ArgumentException ex) { SetStatus(ex.Message, true); }
    }

    private void SaveEdit_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } g) { SetStatus("Выберите цель в списке.", true); return; }
        try
        {
            g.Title = TitleBox.Text.Trim();
            g.Notes = NotesBox.Text.Trim();
            App.Engine.UpdateGoal(g);
            Reload();
            SetStatus("Изменения сохранены.");
        }
        catch (ArgumentException ex) { SetStatus(ex.Message, true); }
    }

    private void ChangeStatus(GoalStatus status)
    {
        if (Selected is not { } g) { SetStatus("Выберите цель в списке.", true); return; }
        App.Engine.SetGoalStatus(g, status);
        Reload();
        SetStatus("");
    }

    private void Done_Click(object sender, RoutedEventArgs e) => ChangeStatus(GoalStatus.Done);
    private void Reopen_Click(object sender, RoutedEventArgs e) => ChangeStatus(GoalStatus.Active);
    private void Archive_Click(object sender, RoutedEventArgs e) => ChangeStatus(GoalStatus.Archived);

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } g) { SetStatus("Выберите цель в списке.", true); return; }
        var ok = MessageBox.Show($"Удалить цель «{g.Title}»?", "Orvik", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (ok != MessageBoxResult.Yes) return;
        App.Engine.DeleteGoal(g);
        TitleBox.Clear();
        NotesBox.Clear();
        Reload();
    }
}
