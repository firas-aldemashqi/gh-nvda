using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GhNvda.App.Accessibility;
using GhNvda.Contracts.Localization;
using GhNvda.Services.Assistant;

namespace GhNvda.App.Controls;

/// <summary>
/// The dialog that gives the assistant its permissions: six rows, most powerful first, all off until the
/// user turns one on. Each row reads its own name and the sentence that says what it allows, the focus
/// lands on the first row, and the tab order is the visual order.
///
/// OK and Cancel apply to the whole dialog once, not per row: OK returns the new grants, Cancel returns
/// null and nothing has changed. This dialog is the only place consent is given; the gate enforces
/// exactly what it returns.
/// </summary>
public static class AgentPermissionsDialog
{
    /// <summary>Asks for the permissions. Returns null when the user cancelled.</summary>
    public static AgentPermissions? Ask(Window? owner, AgentPermissions current)
    {
        ArgumentNullException.ThrowIfNull(current);

        var window = new Window
        {
            Title = Ar.Agent.Title,
            Width = 620,
            Height = 520,
            MinWidth = 420,
            MinHeight = 320,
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
            Text = Ar.Agent.Title,
            FontSize = 18,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        grid.Children.Add(heading);

        var list = new StackPanel { Margin = new Thickness(4) };
        var boxes = new List<(AgentPermission Permission, CheckBox Box)>();

        foreach (var permission in AgentPermissions.All)
        {
            var name = AgentPermissions.NameOf(permission);
            var sentence = AgentPermissions.SentenceOf(permission);

            var box = new CheckBox
            {
                Content = name,
                IsChecked = current.Grants(permission),
                Margin = new Thickness(0, 6, 0, 6),
            };

            // The row reads as one line: its name and what it allows.
            AutomationProperties.SetName(box, name + ". " + sentence);
            AutomationProperties.SetHelpText(box, sentence);

            boxes.Add((permission, box));
            list.Children.Add(box);
        }

        var scroll = new ScrollViewer
        {
            Content = list,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        Grid.SetRow(scroll, 1);
        grid.Children.Add(scroll);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };

        var okText = Ar.Agent.Button.Ok;
        var ok = new Button { Content = okText, MinWidth = 96, Padding = new Thickness(12, 6, 12, 6), IsDefault = true };
        AutomationProperties.SetName(ok, okText);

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

        AgentPermissions? answer = null;

        ok.Click += (_, _) =>
        {
            var result = AgentPermissions.None;

            foreach (var (permission, box) in boxes)
            {
                result = result.With(permission, box.IsChecked == true);
            }

            answer = result;
            window.Close();
        };

        cancel.Click += (_, _) => window.Close();

        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        Grid.SetRow(buttons, 2);
        grid.Children.Add(buttons);

        window.Content = grid;
        window.Loaded += (_, _) =>
        {
            if (boxes.Count > 0)
            {
                boxes[0].Box.Focus();
            }
        };

        window.ShowDialog();

        return answer;
    }
}
