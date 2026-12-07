using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Orvik.Core.Models;

namespace Orvik.Desktop.Pages;

public partial class PersonaPage : UserControl, IPage
{
    public PersonaPage() => InitializeComponent();

    public void OnShown()
    {
        Load(App.Engine.GetPersona());
        PreviewBox.Visibility = Visibility.Collapsed;
    }

    private void Load(Persona p)
    {
        NameBox.Text = p.Name;
        AddressBox.Text = p.UserAddress;
        CharacterBox.Text = p.Character;
        PrinciplesBox.Text = p.Principles;
        StyleBox.Text = p.ResponseStyle;
    }

    private void SetStatus(string text, bool error = false)
    {
        StatusText.Text = text;
        StatusText.Foreground = (Brush)FindResource(error ? "DangerBrush" : "MutedBrush");
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            App.Engine.SavePersona(new Persona
            {
                Name = NameBox.Text,
                UserAddress = AddressBox.Text.Trim(),
                Character = CharacterBox.Text.Trim(),
                Principles = PrinciplesBox.Text.Trim(),
                ResponseStyle = StyleBox.Text.Trim(),
            });
            SetStatus("Личность сохранена.");
        }
        catch (ArgumentException ex) { SetStatus(ex.Message, true); }
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        var ok = MessageBox.Show("Вернуть стандартную личность Орвика? Ваши правки будут потеряны.", "Orvik",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (ok != MessageBoxResult.Yes) return;
        App.Engine.ResetPersona();
        Load(App.Engine.GetPersona());
        SetStatus("Сброшено к стандартной.");
    }

    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        // Показывает сохранённую личность; несохранённые правки в промпт не попадают.
        PreviewBox.Text = App.Engine.BuildSystemPromptPreview();
        PreviewBox.Visibility = Visibility.Visible;
        SetStatus("Показан промпт по сохранённой личности, памяти и активным целям.");
    }
}
