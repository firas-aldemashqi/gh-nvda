using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GhNvda.App.Accessibility;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;

namespace GhNvda.App.Controls;

/// <summary>
/// The one way the app reports a failure to the user: a dialog with the Arabic sentence as a read-only
/// text field, the technical detail underneath, and a single close button.
/// Focus lands on the sentence, so the reader hears the whole thing before the buttons, and Escape closes it.
/// </summary>
public static class ErrorDialog
{
    /// <summary>Shows the dialog for one classified error. Returns when the user closes it.</summary>
    public static void Show(Window? owner, GitHubError error)
    {
        var title = ErrorText.Title(error.Kind);
        var message = ErrorText.Body(error);
        // The technical field is a catalog sentence, not the developer detail: the app is Arabic only,
        // and the English detail, the status code and the exception text are in the error log.
        var detail = Ar.Error.Detail.InLog;

        var window = new Window
        {
            Title = title,
            Width = 680,
            Height = 460,
            MinWidth = 420,
            MinHeight = 280,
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
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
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

        var messagePane = new ReadOnlyTextPane { MinHeight = 72 };
        AutomationProperties.SetName(messagePane, title);
        messagePane.SetReadableText(message);
        Grid.SetRow(messagePane, 1);
        grid.Children.Add(messagePane);

        var detailPane = new ReadOnlyTextPane { MinHeight = 72, Margin = new Thickness(0, 8, 0, 0) };
        AutomationProperties.SetName(detailPane, Ar.Error.Details);
        detailPane.SetReadableText(detail);
        Grid.SetRow(detailPane, 2);
        grid.Children.Add(detailPane);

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
        Grid.SetRow(close, 3);
        grid.Children.Add(close);

        window.Content = grid;
        window.Loaded += (_, _) =>
        {
            messagePane.Focus();
            new UiAutomationAnnouncer(() => window).AnnounceError(message);
        };
        window.ShowDialog();
    }
}
