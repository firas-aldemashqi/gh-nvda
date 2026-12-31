using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GhNvda.App.Accessibility;
using GhNvda.Contracts.Localization;

namespace GhNvda.App.Controls;

/// <summary>
/// A yes or no question, built the way the app needs it: the question is a read-only field that takes
/// focus and is read in full, the two buttons follow it in the tab order, Escape cancels, and the answer
/// is a bool. The Windows message box puts the text where a reader has to hunt for it.
/// </summary>
public static class ConfirmDialog
{
    /// <summary>Asks a question and returns true only when the user picks the confirm button.</summary>
    public static bool Ask(Window? owner, string title, string question, string confirmText)
    {
        var window = new Window
        {
            Title = title,
            Width = 520,
            Height = 280,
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

        var questionPane = new ReadOnlyTextPane { MinHeight = 72 };
        AutomationProperties.SetName(questionPane, title);
        questionPane.SetReadableText(question);
        Grid.SetRow(questionPane, 1);
        grid.Children.Add(questionPane);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };

        var confirm = new Button
        {
            Content = confirmText,
            MinWidth = 96,
            Padding = new Thickness(12, 6, 12, 6),
        };
        AutomationProperties.SetName(confirm, confirmText);

        // The catalog constant is the text itself, so it is used directly. Passing it to Strings.Get
        // asked for a key named after the Arabic word and threw MissingStringException.
        var cancelText = Ar.Common.Cancel;
        var cancel = new Button
        {
            Content = cancelText,
            MinWidth = 96,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(12, 6, 12, 6),
            IsCancel = true,
        };
        AutomationProperties.SetName(cancel, cancelText);

        var answer = false;
        confirm.Click += (_, _) =>
        {
            answer = true;
            window.Close();
        };
        cancel.Click += (_, _) => window.Close();

        buttons.Children.Add(confirm);
        buttons.Children.Add(cancel);
        Grid.SetRow(buttons, 2);
        grid.Children.Add(buttons);

        window.Content = grid;
        window.Loaded += (_, _) =>
        {
            questionPane.Focus();
            new UiAutomationAnnouncer(() => window).Announce(question);
        };
        window.ShowDialog();

        return answer;
    }
}
