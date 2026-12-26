using Avalonia.Controls;

namespace Super.Launcher;

// A combo box that picks one of the game's names, or none ("") with its first item, which shows as noneLabel.
internal sealed class NameChoice(ComboBox box, string noneLabel)
{
    private string[] _names = [];

    // The picked name. An unknown one shows as none. By the label, not the index: a search filters the list, which
    // moves the indices.
    public string Selected
    {
        get => NameOf(box.SelectedItem);
        set => box.SelectedItem = _names.Contains(value) ? value : noneLabel;
    }

    public void Load(IEnumerable<string> names)
    {
        _names = [.. names];
        box.ItemsSource = _names.Prepend(noneLabel).ToList();
    }

    // The name an item of the box stands for.
    public string NameOf(object? item) => item is string label && label != noneLabel ? label : "";
}
