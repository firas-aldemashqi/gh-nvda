using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GhNvda.App.Accessibility;
using GhNvda.Contracts.Localization;

namespace GhNvda.App.Controls;

/// <summary>
/// One short line of text asked for and answered, built the way this app needs it: the question is a
/// read-only field that takes focus and is read in full, the field follows it in the tab order with its
/// own name, Enter confirms, Escape cancels, and a cancelled answer is null rather than an empty string
/// that would look like a real answer.
///
/// The Windows input box is not used for the same reason the message box is not: it puts the question
/// where a reader has to hunt for it and gives the field no accessible name.
/// </summary>
public static class InputDialog
{
    /// <summary>Asks for one line. Returns null when the reader cancelled.</summary>
    public static string? Ask(Window? owner, string title, string prompt, string initial = "")
    {
        var window = new Window
        {
            Title = title,
            Width = 520,
            Height = 260,
            MinWidth = 380,
            MinHeight = 200,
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
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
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

        var promptPane = new ReadOnlyTextPane { MinHeight = 44, MaxHeight = 90, TabIndex = 0 };
        AutomationProperties.SetName(promptPane, title);
        promptPane.SetReadableText(prompt);
        Grid.SetRow(promptPane, 1);
        grid.Children.Add(promptPane);

        var field = new TextBox
        {
            Text = initial ?? string.Empty,
            MinHeight = 28,
            Padding = new Thickness(6),
            TabIndex = 1,
        };
        AutomationProperties.SetName(field, title);
        AutomationProperties.SetHelpText(field, prompt);
        Grid.SetRow(field, 2);
        grid.Children.Add(field);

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
            IsDefault = true,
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
            answer = field.Text;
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
            field.Focus();
            field.SelectAll();
        };
        window.ShowDialog();

        return answer;
    }
}
