using System.Windows;

namespace Orvik.Desktop.Dialogs;

public partial class InputDialog : Window
{
    private InputDialog() => InitializeComponent();

    public string Value => ValueBox.Text;

    public static string? Ask(Window? owner, string title, string prompt, string initial, bool multiline = false)
    {
        var dlg = new InputDialog { Title = title, Owner = owner ?? Application.Current.MainWindow };
        dlg.PromptText.Text = prompt;
        dlg.ValueBox.Text = initial;
        if (multiline)
        {
            dlg.ValueBox.AcceptsReturn = true;
            dlg.ValueBox.TextWrapping = TextWrapping.Wrap;
            dlg.ValueBox.Height = 130;
            dlg.ValueBox.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto;
        }
        dlg.Loaded += (_, _) => { dlg.ValueBox.Focus(); dlg.ValueBox.SelectAll(); };
        return dlg.ShowDialog() == true ? dlg.Value : null;
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
