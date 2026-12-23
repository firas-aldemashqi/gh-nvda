using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GhNvda.App.Accessibility;
using GhNvda.Contracts.Localization;

namespace GhNvda.App.Controls;

/// <summary>
/// One short piece of text, several lines long, asked for and answered: a suggestion's replacement lines
/// are the reason it exists, and the single-line <see cref="InputDialog"/> cannot carry them.
///
/// It is built the way this app needs it, like the other two dialogs: the question is a read-only field
/// that takes focus and is read in full, the editor follows it in the tab order with its own name, Enter
/// inside the editor adds a line, and a cancelled answer is null rather than an empty string that would
/// look like a real answer.
/// </summary>
public static class TextEditorDialog
{
    /// <summary>Asks for several lines, starting from <paramref name="initial"/>. Null when cancelled.</summary>
    public static string? Ask(Window? owner, string title, string prompt, string initial = "")
    {
        var window = new Window
        {
            Title = title,
            Width = 640,
            Height = 420,
            MinWidth = 420,
            MinHeight = 300,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
        };

        // Direction and language come from the one place that owns them, not from a literal here.
        Rtl.Apply(window);

        if (owner is not null)
        {
            window.Owner = owner;
        }

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var heading = new TextBlock
        {
            Text = title,
            FontSize = 18,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
        };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        grid.Children.Add(heading);

        var promptPane = new ReadOnlyTextPane { MinHeight = 44, MaxHeight = 110, TabIndex = 0 };
        AutomationProperties.SetName(promptPane, title);
        promptPane.SetReadableText(prompt);
        Grid.SetRow(promptPane, 1);
        grid.Children.Add(promptPane);

        var editor = new TextBox
        {
            Text = initial ?? string.Empty,
            MinHeight = 140,
            Padding = new Thickness(6),
            AcceptsReturn = true,
            AcceptsTab = false,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalContentAlignment = VerticalAlignment.Top,
            TabIndex = 1,
        };
        AutomationProperties.SetName(editor, title);
        AutomationProperties.SetHelpText(editor, prompt);
        Grid.SetRow(editor, 2);
        grid.Children.Add(editor);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };

        var okText = Ar.Common.Ok;
        var ok = new Button
        {
            Content = okText,
            MinWidth = 96,
            Padding = new Thickness(12, 6, 12, 6),
            TabIndex = 2,
        };
        AutomationProperties.SetName(ok, okText);

        var cancelText = Ar.Common.Cancel;
        var cancel = new Button
        {
            Content = cancelText,
            MinWidth = 96,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(12, 6, 12, 6),
            IsCancel = true,
            TabIndex = 3,
        };
        AutomationProperties.SetName(cancel, cancelText);

        string? answer = null;
        ok.Click += (_, _) =>
        {
            answer = editor.Text;
            window.Close();
        };
        cancel.Click += (_, _) => window.Close();

        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        Grid.SetRow(buttons, 3);
        grid.Children.Add(buttons);

        window.Content = grid;
        window.Loaded += (_, _) =>
        {
            editor.Focus();
            editor.CaretIndex = editor.Text.Length;
        };
        window.ShowDialog();

        return answer;
    }
}
