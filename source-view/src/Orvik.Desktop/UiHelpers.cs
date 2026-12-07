using System.Windows.Controls;

namespace Orvik.Desktop;

public static class UiHelpers
{
    public static void FillInts(ComboBox box, IEnumerable<int> options, int current)
    {
        var items = options.Concat(new[] { current }).Distinct().OrderBy(x => x).ToList();
        box.ItemsSource = items;
        box.SelectedItem = current;
    }
}
