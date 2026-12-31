using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Accessibility;
using GhNvda.Contracts.Localization;

namespace GhNvda.App.Controls;

/// <summary>
/// Displays the keyboard shortcuts available right now: global shell shortcuts followed by the active
/// screen's own shortcuts. Opened with F1 so NVDA users can discover every key without guessing.
/// </summary>
public static class ShortcutsDialog
{
    /// <summary>Shows the modal shortcuts dialog.</summary>
    public static void Show(
        Window? owner,
        string? screenName,
        IReadOnlyDictionary<KeyGesture, string>? screenShortcuts)
    {
        var window = new Window
        {
            Title = Ar.Shortcuts.Title,
            Width = 580,
            Height = 460,
            MinWidth = 400,
            MinHeight = 300,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
        };

        Rtl.Apply(window);

        if (owner is not null)
        {
            window.Owner = owner;
        }

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var heading = new TextBlock
        {
            Text = Ar.Shortcuts.Title,
            FontSize = 18,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
        };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        grid.Children.Add(heading);

        var lines = new List<string>
        {
            Ar.Shortcuts.Global.Heading,
            Ar.Shortcuts.Item.Regions,
            Ar.Shortcuts.Item.Search,
            Ar.Shortcuts.Item.Log,
            Ar.Shortcuts.Item.Back,
            Ar.Shortcuts.Item.Forward,
            Ar.Shortcuts.Item.Updates,
            Ar.Shortcuts.Item.Help,
            string.Empty,
            string.IsNullOrWhiteSpace(screenName)
                ? Ar.Shortcuts.Screen.Heading
                : Ar.Shortcuts.Screen.Heading + " (" + screenName + ")",
        };

        if (screenShortcuts is { Count: > 0 })
        {
            foreach (var pair in screenShortcuts)
            {
                lines.Add(Bidi.Isolate(FormatGesture(pair.Key)) + ": " + pair.Value);
            }
        }
        else
        {
            lines.Add(Ar.Shortcuts.None);
        }

        var body = string.Join(Environment.NewLine, lines);

        var pane = new ReadOnlyTextPane { MinHeight = 180 };
        AutomationProperties.SetName(pane, Ar.Shortcuts.Title);
        pane.SetReadableText(body);
        Grid.SetRow(pane, 1);
        grid.Children.Add(pane);

        var close = new Button
        {
            Content = Ar.Common.Close,
            IsCancel = true,
            MinWidth = 96,
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 12, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        AutomationProperties.SetName(close, Ar.Common.Close);
        close.Click += (_, _) => window.Close();
        Grid.SetRow(close, 2);
        grid.Children.Add(close);

        window.Content = grid;
        window.Loaded += (_, _) => pane.Focus();
        window.ShowDialog();
    }

    private static string FormatGesture(KeyGesture gesture)
    {
        var parts = new List<string>();

        if ((gesture.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            parts.Add("Ctrl");
        }

        if ((gesture.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt)
        {
            parts.Add("Alt");
        }

        if ((gesture.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
        {
            parts.Add("Shift");
        }

        parts.Add(gesture.Key.ToString());
        return string.Join('+', parts);
    }
}
