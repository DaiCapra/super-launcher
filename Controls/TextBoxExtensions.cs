using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Super.Launcher;

internal static class TextBoxExtensions
{
    // Marks a box whose text isn't valid. A valid one gets its own border back, which the focus and hover styles colour.
    public static void MarkValid(this TextBox box, bool valid, IBrush error)
    {
        if (valid)
        {
            box.ClearValue(TemplatedControl.BorderBrushProperty);
        }
        else
        {
            box.BorderBrush = error;
        }
    }

    // Calls changed as soon as the box's text changes, typed or set. The TextChanged event comes later, after the
    // caller may have moved on (a form's Refresh would already be over), so the property itself is watched.
    public static void WhenTextChanges(this TextBox box, Action changed) =>
        box.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                changed();
            }
        };
}
