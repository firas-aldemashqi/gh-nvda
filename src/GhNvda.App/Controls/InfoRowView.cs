using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Accessibility;

namespace GhNvda.App.Controls;

/// <summary>
/// One block of information as the app shows it: a title line, a metadata line, and the state in words.
///
/// It exists so the same shape appears everywhere a fact is presented, and so the reader gets one clean
/// name for the whole row: the card itself is keyboard-focusable with a real UIA peer carrying the
/// complete Arabic sentence, while the inner visual lines are marked Raw so NVDA does not read them twice.
///
/// Nothing here is the only carrier of meaning: the badges are words, and the colours behind them say
/// nothing a reader needs.
/// </summary>
public static class InfoRowView
{
    /// <summary>Builds the row. <paramref name="spoken"/> is what a reader hears for it, as one sentence.</summary>
    public static FrameworkElement Create(string title, string metadata, IReadOnlyList<string> badges, string spoken)
    {
        var stack = new StackPanel();
        stack.Children.Add(Text(title, "Style.Body", FontWeights.SemiBold));
        stack.Children.Add(Text(metadata, "Style.Meta", FontWeights.Normal, new Thickness(0, 3, 0, 0)));
        stack.Children.Add(Badges(badges));

        var card = new LandmarkBorder
        {
            Style = Style("Style.Card"),
            Child = stack,
            Focusable = true,
            HideChildrenFromAutomation = true,
            ControlType = System.Windows.Automation.Peers.AutomationControlType.ListItem,
        };
        KeyboardNavigation.SetIsTabStop(card, true);
        AutomationProperties.SetName(card, spoken);
        return card;
    }

    /// <summary>A badge: the state, in words, in a quiet box.</summary>
    public static FrameworkElement Badge(string text)
    {
        var label = new TextBlock
        {
            Text = text,
            Style = Style("Style.BadgeText"),
        };


        return new Border
        {
            Style = Style("Style.Badge"),
            Child = label,
        };
    }

    private static FrameworkElement Badges(IReadOnlyList<string> badges)
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };

        foreach (var badge in badges)
        {
            if (!string.IsNullOrWhiteSpace(badge))
            {
                panel.Children.Add(Badge(badge));
            }
        }

        // The words are already in the row's sentence, so the chips are not read a second time.

        return panel;
    }

    private static TextBlock Text(string text, string styleKey, FontWeight weight, Thickness? margin = null)
    {
        var block = new TextBlock
        {
            Text = text,
            Style = Style(styleKey),
            FontWeight = weight,
            TextWrapping = TextWrapping.Wrap,
        };

        if (margin is { } value)
        {
            block.Margin = value;
        }

        return block;
    }

    private static Style? Style(string key) => Application.Current?.TryFindResource(key) as Style;
}
