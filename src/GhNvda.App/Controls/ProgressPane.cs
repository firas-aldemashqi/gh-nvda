using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.App.Controls;

/// <summary>
/// A progress bar that a screen reader can follow. The bar itself is a plain WPF control and stays out
/// of the tab order: its value is read from the status sentence next to it, which is what actually gets
/// focus and what gets spoken at 25, 50, 75 and 100 per cent, once each, through
/// <see cref="ProgressAnnouncementPolicy"/>.
/// Announcing every percent would turn a download into noise, and a reader who tabs to a bar learns
/// nothing from it. The sentence carries the number, the operation name and the state.
/// </summary>
public class ProgressPane : StackPanel
{
    private readonly ProgressBar _bar;
    private readonly TextBox _status;
    private readonly ProgressAnnouncementPolicy _policy = new();

    /// <summary>
    /// True when the per cent milestones are spoken. The composition root sets it from the user's setting
    /// at startup and the settings screen changes it the moment the switch is flipped, so the choice
    /// reaches every pane the app opens afterwards.
    ///
    /// Off silences the milestones only. The start, the completion and the failure are still announced:
    /// a reader who asked for quiet still needs to know that a download ended or stopped.
    /// </summary>
    public static bool AnnounceMilestones { get; set; } = true;

    /// <summary>Creates the pane. Nothing is visible until <see cref="Begin"/>.</summary>
    public ProgressPane()
    {
        Orientation = Orientation.Vertical;
        Margin = new Thickness(0, 8, 0, 8);

        _bar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Height = 12,
            IsTabStop = false,
            Focusable = false,
            Margin = new Thickness(0, 0, 0, 6),
        };
        AutomationProperties.SetIsOffscreenBehavior(_bar, IsOffscreenBehavior.Onscreen);
        AutomationProperties.SetName(_bar, Ar.A11y.Progress.BarName);

        _status = new TextBox
        {
            IsReadOnly = true,
            IsReadOnlyCaretVisible = false,
            TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0),
            Background = System.Windows.Media.Brushes.Transparent,
            Padding = new Thickness(0),
            Margin = new Thickness(0),
        };
        AutomationProperties.SetName(_status, Ar.A11y.Progress.Status);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);

        Children.Add(_bar);
        Children.Add(_status);
        Visibility = Visibility.Collapsed;
    }

    /// <summary>Raised when a milestone should be spoken without moving focus.</summary>
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <summary>Starts a new operation and shows the pane at zero.</summary>
    public void Begin(string operationName)
    {
        _policy.Reset();
        _bar.Value = 0;
        _status.Text = operationName;
        AutomationProperties.SetHelpText(_bar, operationName);
        Visibility = Visibility.Visible;
    }

    /// <summary>Moves the bar and speaks the milestones the policy allows.</summary>
    public void Report(int percent, string operationName)
    {
        var bounded = Math.Clamp(percent, 0, 100);
        _bar.Value = bounded;

        var sentence = Strings.Format(Ar.A11y.Progress.Percent, bounded);
        _status.Text = sentence;
        AutomationProperties.SetHelpText(_bar, sentence);

        if (AnnounceMilestones && _policy.ShouldAnnounce(bounded))
        {
            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(sentence, AnnouncementPriority.Polite));
        }
    }

    /// <summary>Shows the finished sentence and hides the bar. The pane stays, so the result stays readable.</summary>
    public void Complete(string doneText)
    {
        _bar.Value = 100;
        _status.Text = doneText;
        AutomationProperties.SetHelpText(_bar, doneText);
        _bar.Visibility = Visibility.Collapsed;

        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(doneText, AnnouncementPriority.Polite));
    }

    /// <summary>Shows a failure sentence in the same place, so the pane never lies about a stopped operation.</summary>
    public void Fail(string failureText)
    {
        _status.Text = failureText;
        AutomationProperties.SetHelpText(_bar, failureText);
        _bar.Visibility = Visibility.Collapsed;

        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(failureText, AnnouncementPriority.Assertive));
    }

    /// <summary>Puts the pane back out of the way between operations.</summary>
    public void Reset()
    {
        _policy.Reset();
        _bar.Value = 0;
        _bar.Visibility = Visibility.Visible;
        _status.Text = string.Empty;
        Visibility = Visibility.Collapsed;
    }
}
