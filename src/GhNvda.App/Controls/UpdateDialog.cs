using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GhNvda.App.Accessibility;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Services.Updates;

namespace GhNvda.App.Controls;

/// <summary>
/// Accessible update dialog: presents the new version, matching edition (Light or Full), release notes,
/// accessible download progress with NVDA milestone announcements, and SHA-256 verified silent upgrade.
/// </summary>
public static class UpdateDialog
{
    /// <summary>
    /// Shows the update dialog. Returns true if the installer upgrade was launched and the caller
    /// should shut down the application so the installer can replace files cleanly.
    /// </summary>
    public static bool Show(Window? owner, GitHubUpdateService updater, UpdateCheckResult update)
    {
        var window = new Window
        {
            Title = Ar.Update.Dialog.Title,
            Width = 600,
            Height = 480,
            MinWidth = 440,
            MinHeight = 340,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
        };

        Rtl.Apply(window);

        if (owner is not null)
        {
            window.Owner = owner;
        }

        var announcer = new UiAutomationAnnouncer(() => window);
        var cts = new CancellationTokenSource();
        var launchedUpgrade = false;

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var heading = new TextBlock
        {
            Text = Ar.Update.Dialog.Title,
            FontSize = 18,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
        };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        grid.Children.Add(heading);

        var latestText = update.LatestVersion is { } latest
            ? GitHubUpdateService.FormatVersion(latest)
            : update.LatestTag;
        var currentText = GitHubUpdateService.FormatVersion(update.CurrentVersion);
        var editionText = GitHubUpdateService.EditionLabel(update.Edition);
        var sizeText = update.AssetSizeBytes > 0 ? SizeText.Format(update.AssetSizeBytes) : Ar.Common.Unknown;

        var summary = Strings.Format(
            Ar.Update.Dialog.Summary,
            Bidi.Isolate(latestText),
            Bidi.Isolate(currentText),
            editionText,
            Bidi.Isolate(sizeText));

        var summaryPane = new ReadOnlyTextPane { MinHeight = 84, MaxHeight = 120 };
        AutomationProperties.SetName(summaryPane, Ar.Update.Dialog.Title);
        summaryPane.SetReadableText(summary);
        Grid.SetRow(summaryPane, 1);
        grid.Children.Add(summaryPane);

        var notesHeading = new TextBlock
        {
            Text = Ar.Update.Dialog.Notes,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 10, 0, 4),
        };
        AutomationProperties.SetHeadingLevel(notesHeading, AutomationHeadingLevel.Level2);
        Grid.SetRow(notesHeading, 2);
        grid.Children.Add(notesHeading);

        var notesPane = new ReadOnlyTextPane { MinHeight = 100 };
        AutomationProperties.SetName(notesPane, Ar.Update.Dialog.Notes);
        notesPane.SetReadableText(string.IsNullOrWhiteSpace(update.ReleaseNotes) ? Ar.Update.Dialog.NoNotes : update.ReleaseNotes);
        Grid.SetRow(notesPane, 3);
        grid.Children.Add(notesPane);

        var progressPane = new ProgressPane();
        progressPane.AnnouncementRequested += (_, req) =>
        {
            if (req.Priority == AnnouncementPriority.Assertive)
            {
                announcer.AnnounceError(req.ArabicText);
            }
            else
            {
                announcer.Announce(req.ArabicText);
            }
        };
        Grid.SetRow(progressPane, 4);
        grid.Children.Add(progressPane);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };

        var installButton = new Button
        {
            Content = Ar.Update.Dialog.Install,
            Padding = new Thickness(14, 6, 14, 6),
            IsEnabled = !string.IsNullOrWhiteSpace(update.AssetDownloadUrl),
        };
        AutomationProperties.SetName(installButton, Ar.Update.Dialog.Install);

        var openPageButton = new Button
        {
            Content = Ar.Update.Dialog.OpenPage,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(12, 6, 12, 6),
            IsEnabled = !string.IsNullOrWhiteSpace(update.ReleasePageUrl),
        };
        AutomationProperties.SetName(openPageButton, Ar.Update.Dialog.OpenPage);

        var laterButton = new Button
        {
            Content = Ar.Update.Dialog.Later,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(12, 6, 12, 6),
            IsCancel = true,
        };
        AutomationProperties.SetName(laterButton, Ar.Update.Dialog.Later);

        installButton.Click += async (_, _) =>
        {
            installButton.IsEnabled = false;
            openPageButton.IsEnabled = false;

            var downloadingLabel = Strings.Format(Ar.Update.Status.Downloading, Bidi.Isolate(latestText));
            progressPane.Begin(downloadingLabel);
            announcer.Announce(downloadingLabel);

            var reporter = new Progress<UpdateDownloadProgress>(p => progressPane.Report(p.Percent, downloadingLabel));

            try
            {
                var result = await updater.DownloadAndVerifyAsync(update, reporter, cts.Token).ConfigureAwait(true);

                if (!result.Succeeded || string.IsNullOrWhiteSpace(result.FilePath))
                {
                    progressPane.Fail(Strings.Get(result.StatusKey));
                    installButton.IsEnabled = true;
                    openPageButton.IsEnabled = !string.IsNullOrWhiteSpace(update.ReleasePageUrl);
                    return;
                }

                progressPane.Complete(Ar.Update.Status.Launching);

                if (GitHubUpdateService.LaunchSilentUpgrade(result.FilePath))
                {
                    launchedUpgrade = true;
                    window.Close();
                }
                else
                {
                    progressPane.Fail(Ar.Update.Status.LaunchFailed);
                    installButton.IsEnabled = true;
                    openPageButton.IsEnabled = !string.IsNullOrWhiteSpace(update.ReleasePageUrl);
                }
            }
            catch (OperationCanceledException)
            {
                progressPane.Fail(Ar.Device.Cancelled);
            }
        };

        openPageButton.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(update.ReleasePageUrl) { UseShellExecute = true });
            }
            catch
            {
            }
        };

        laterButton.Click += (_, _) =>
        {
            cts.Cancel();
            window.Close();
        };

        window.Closing += (_, _) => cts.Cancel();

        buttons.Children.Add(installButton);
        buttons.Children.Add(openPageButton);
        buttons.Children.Add(laterButton);
        Grid.SetRow(buttons, 5);
        grid.Children.Add(buttons);

        window.Content = grid;
        window.Loaded += (_, _) =>
        {
            summaryPane.Focus();
            announcer.Announce(Strings.Format(Ar.Update.Status.Available, latestText, currentText));
        };
        window.ShowDialog();
        cts.Dispose();

        return launchedUpgrade;
    }
}
