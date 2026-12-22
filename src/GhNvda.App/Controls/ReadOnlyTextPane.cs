using System.Windows;
using System.Windows.Controls;

namespace GhNvda.App.Controls;

/// <summary>
/// The only way the app shows a long text: a real, read-only text field.
/// A screen reader can read the whole thing with one command, move line by line, select and copy.
/// Text drawn by hand, or text split into labels, loses all of that, which is why the app never does it.
/// </summary>
public class ReadOnlyTextPane : TextBox
{
    /// <summary>Creates the pane with the properties a reader depends on.</summary>
    public ReadOnlyTextPane()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = true;
        AcceptsReturn = true;
        TextWrapping = TextWrapping.Wrap;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        IsTabStop = true;
        Focusable = true;
        VerticalContentAlignment = VerticalAlignment.Top;
        Padding = new Thickness(6);
    }

    /// <summary>Replaces the text and puts the caret at the start, so a reader begins at the top.</summary>
    public void SetReadableText(string text)
    {
        Text = text ?? string.Empty;
        CaretIndex = 0;
        ScrollToHome();
    }
}
