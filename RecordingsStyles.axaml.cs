using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Super.Launcher;

// The styles of the Recordings tree (RecordingsStyles.axaml).
public sealed partial class RecordingsStyles : Styles
{
    public RecordingsStyles()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
