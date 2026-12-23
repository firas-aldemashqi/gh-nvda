using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GhNvda.App.Accessibility;
using GhNvda.Contracts.Localization;
using GhNvda.Services.Assistant;

namespace GhNvda.App.Controls;

/// <summary>
/// The three-day reminder: what the assistant may do, one line per granted permission with its sentence,
/// then the question. One button opens the permissions dialog, the other dismisses and restarts the
/// period. Dismissing changes no grant, and nothing here is a trap: Escape is the same as dismissing.
/// </summary>
public static class PermissionReviewDialog
{
    /// <summary>Shows the review. Returns true when the user asked to change something.</summary>
    public static bool Ask(Window? owner, AgentPermissions permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);

        var window = new Window
        {
            Title = Ar.Agent.Review.Title,
            Width = 620,
            Height = 460,
            MinWidth = 420,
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
            Text = Ar.Agent.Review.Title,
            FontSize = 18,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        grid.Children.Add(heading);

        var body = string.Join(Environment.NewLine, PermissionReview.Lines(permissions))
            + Environment.NewLine
            + Environment.NewLine
            + PermissionReview.Question;

        var pane = new ReadOnlyTextPane { MinHeight = 160 };
        AutomationProperties.SetName(pane, Ar.Agent.Review.Title);
        pane.SetReadableText(body);
        Grid.SetRow(pane, 1);
        grid.Children.Add(pane);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };

        var change = new Button
        {
            Content = Ar.Agent.Review.Change,
            MinWidth = 140,
            Padding = new Thickness(12, 6, 12, 6),
            IsDefault = true,
        };
        AutomationProperties.SetName(change, Ar.Agent.Review.Change);

        var keep = new Button
        {
            Content = Ar.Agent.Review.Keep,
            MinWidth = 140,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(12, 6, 12, 6),
            IsCancel = true,
        };
        AutomationProperties.SetName(keep, Ar.Agent.Review.Keep);

        var wantsChange = false;
        change.Click += (_, _) =>
        {
            wantsChange = true;
            window.Close();
        };
        keep.Click += (_, _) => window.Close();

        buttons.Children.Add(change);
        buttons.Children.Add(keep);
        Grid.SetRow(buttons, 2);
        grid.Children.Add(buttons);

        window.Content = grid;
        window.Loaded += (_, _) => pane.Focus();
        window.ShowDialog();

        return wantsChange;
    }
}
