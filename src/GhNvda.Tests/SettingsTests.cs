using System.IO;
using GhNvda.Contracts.Localization;
using GhNvda.Services.Logging;
using GhNvda.Services.Settings;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The settings screen is a store, a set of sentences and a switch that the rest of the app reads. The
/// store and the sentences are testable here; the controls are not, because this project has no WPF.
///
/// What is held still: every value has a default an older file still gets, a save that fails leaves the
/// value alone and says so, the retention reaches the log store, and every row name and announcement
/// carries the setting and its value with Latin digits and no dialect.
/// </summary>
public class SettingsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ghnvda-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp folder is not a test failure.
        }
    }

    [Fact]
    public async Task AFirstRunGetsTheDefaults()
    {
        var settings = await LoadedAsync();

        Assert.Null(settings.LastAccountLogin);
        Assert.Null(settings.StartSection);
        Assert.True(settings.WindowsNotifications);
        Assert.True(settings.AnnounceProgress);
        Assert.Equal(7, settings.LogRetentionDays);
        Assert.False(settings.LastSaveFailed);
    }

    [Fact]
    public async Task EveryValueIsWrittenAndComesBack()
    {
        var path = Path.Combine(_root, "settings.json");
        var settings = await LoadedAsync(path);

        await settings.SetStartSectionAsync("log.list", CancellationToken.None);
        await settings.SetWindowsNotificationsAsync(false, CancellationToken.None);
        await settings.SetAnnounceProgressAsync(false, CancellationToken.None);
        await settings.SetLogRetentionDaysAsync(30, CancellationToken.None);

        Assert.False(settings.LastSaveFailed);

        var reloaded = await LoadedAsync(path);

        Assert.Equal("log.list", reloaded.StartSection);
        Assert.False(reloaded.WindowsNotifications);
        Assert.False(reloaded.AnnounceProgress);
        Assert.Equal(30, reloaded.LogRetentionDays);
    }

    [Fact]
    public async Task ClearingTheStartSectionGoesBackToTheDefault()
    {
        var settings = await LoadedAsync();

        await settings.SetStartSectionAsync("log.list", CancellationToken.None);
        await settings.SetStartSectionAsync(null, CancellationToken.None);

        Assert.Null(settings.StartSection);
    }

    [Fact]
    public async Task AFileWrittenBeforeASettingExistedStillGetsTodaysDefault()
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, "settings.json");
        await File.WriteAllTextAsync(path, "{ \"LastAccountLogin\": \"octocat\" }");

        var settings = await LoadedAsync(path);

        Assert.Equal("octocat", settings.LastAccountLogin);
        Assert.True(settings.WindowsNotifications);
        Assert.True(settings.AnnounceProgress);
        Assert.Equal(7, settings.LogRetentionDays);
    }

    [Fact]
    public async Task AFailedWriteSaysSoAndLeavesTheValueAsItWas()
    {
        Directory.CreateDirectory(_root);

        // A file where the folder should be: the store can read nothing and write nothing, which is the
        // one failure the screen has to announce instead of showing a change that never landed.
        var blocker = Path.Combine(_root, "blocked");
        await File.WriteAllTextAsync(blocker, "not a folder");

        var settings = await LoadedAsync(Path.Combine(blocker, "settings.json"));

        await settings.SetWindowsNotificationsAsync(false, CancellationToken.None);

        Assert.True(settings.LastSaveFailed);
        Assert.True(settings.WindowsNotifications);

        await settings.SetLogRetentionDaysAsync(30, CancellationToken.None);

        Assert.True(settings.LastSaveFailed);
        Assert.Equal(7, settings.LogRetentionDays);
    }

    [Fact]
    public async Task ASuccessfulWriteClearsAnEarlierFailure()
    {
        var settings = await LoadedAsync();

        await settings.SetAnnounceProgressAsync(false, CancellationToken.None);

        Assert.False(settings.LastSaveFailed);
        Assert.False(settings.AnnounceProgress);
    }

    [Fact]
    public async Task RetentionOutsideTheRangeIsClampedInsteadOfStored()
    {
        var settings = await LoadedAsync();

        await settings.SetLogRetentionDaysAsync(0, CancellationToken.None);
        Assert.Equal(JsonAppSettings.MinimumLogRetentionDays, settings.LogRetentionDays);

        await settings.SetLogRetentionDaysAsync(5000, CancellationToken.None);
        Assert.Equal(JsonAppSettings.MaximumLogRetentionDays, settings.LogRetentionDays);
    }

    [Fact]
    public void TheLogStoreKeepsTheDaysTheUserChose()
    {
        var directory = Path.Combine(_root, "logs");
        Directory.CreateDirectory(directory);

        var older = WriteLogFile(directory, "app-20260101.jsonl", daysAgo: 20);
        var newest = WriteLogFile(directory, "app-20261223.jsonl", daysAgo: 2);

        _ = new FileLogStore(directory, 30);

        Assert.True(File.Exists(older));
        Assert.True(File.Exists(newest));
    }

    [Fact]
    public void TheLogStoreDropsFilesOlderThanTheChosenRetention()
    {
        var directory = Path.Combine(_root, "logs");
        Directory.CreateDirectory(directory);

        var older = WriteLogFile(directory, "app-20260101.jsonl", daysAgo: 20);
        var newest = WriteLogFile(directory, "app-20261223.jsonl", daysAgo: 2);

        _ = new FileLogStore(directory, 7);

        Assert.False(File.Exists(older));
        Assert.True(File.Exists(newest));
    }

    [Fact]
    public void TheDefaultRetentionIsStillSevenDays()
    {
        var directory = Path.Combine(_root, "logs");
        Directory.CreateDirectory(directory);

        var older = WriteLogFile(directory, "app-20260101.jsonl", daysAgo: 20);

        _ = new FileLogStore(directory);

        Assert.False(File.Exists(older));
    }

    [Fact]
    public void EveryRetentionChoiceReadsWithLatinDigitsAndTheRightUnit()
    {
        Assert.Equal("7 أيام", Bidi.Strip(SettingsText.RetentionState(7)));
        Assert.Equal("14 يومًا", Bidi.Strip(SettingsText.RetentionState(14)));
        Assert.Equal("30 يومًا", Bidi.Strip(SettingsText.RetentionState(30)));

        foreach (var days in SettingsText.LogRetentionChoices)
        {
            var state = SettingsText.RetentionState(days);

            Assert.True(Bidi.HasControls(state), "the number in " + days + " is not isolated");
            Assert.DoesNotContain(Ar.Settings.Value.On, state, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ARowNameCarriesTheSettingAndItsValue()
    {
        var row = SettingsText.Row(SettingsOption.WindowsNotifications, SettingsText.EnabledState(false));

        Assert.Contains(SettingsText.Name(SettingsOption.WindowsNotifications), row, StringComparison.Ordinal);
        Assert.Contains(Ar.Settings.Value.Off, row, StringComparison.Ordinal);
        Assert.EndsWith(Ar.Settings.Value.Off, row, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSaveSentenceNamesTheSettingAndItsNewValue()
    {
        var saved = SettingsText.Saved(SettingsOption.AnnounceProgress, Ar.Settings.Value.On);

        Assert.Contains(SettingsText.Name(SettingsOption.AnnounceProgress), saved, StringComparison.Ordinal);
        Assert.Contains(Ar.Settings.Value.On, saved, StringComparison.Ordinal);
        Assert.EndsWith(".", saved, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRetentionSentenceSaysWhenTheChangeTakesEffect()
    {
        var saved = SettingsText.Saved(SettingsOption.LogRetentionDays, SettingsText.RetentionState(14));

        Assert.Contains("القادم", saved, StringComparison.Ordinal);
        Assert.Contains(SettingsText.Name(SettingsOption.LogRetentionDays), saved, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFailureSentenceNamesTheSettingAndNeverClaimsTheChangeLanded()
    {
        var failed = SettingsText.SaveFailed(SettingsOption.LogRetentionDays);

        Assert.Contains(SettingsText.Name(SettingsOption.LogRetentionDays), failed, StringComparison.Ordinal);
        Assert.DoesNotContain("حُفظ", failed, StringComparison.Ordinal);
        Assert.EndsWith(".", failed, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryOptionHasItsOwnNameAndItsOwnHelpSentence()
    {
        var options = Enum.GetValues<SettingsOption>();

        var names = options.Select(SettingsText.Name).ToList();
        var helps = options.Select(SettingsText.Help).ToList();

        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(helps.Count, helps.Distinct(StringComparer.Ordinal).Count());

        foreach (var help in helps)
        {
            Assert.EndsWith(".", help, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnUnknownStartSectionFallsBackToTheFirstChoice()
    {
        var choices = new[]
        {
            new StartSectionChoice("repositories.list", Ar.Nav.Repositories),
            new StartSectionChoice("log.list", Ar.Log.Title),
        };

        Assert.Equal("log.list", SettingsText.ResolveStartSection("log.list", choices).ScreenId);
        Assert.Equal("repositories.list", SettingsText.ResolveStartSection(null, choices).ScreenId);
        Assert.Equal("repositories.list", SettingsText.ResolveStartSection("something.else", choices).ScreenId);
    }

    private async Task<JsonAppSettings> LoadedAsync(string? path = null)
    {
        var settings = new JsonAppSettings(path ?? Path.Combine(_root, "settings.json"));
        await settings.LoadAsync(CancellationToken.None);
        return settings;
    }

    private static string WriteLogFile(string directory, string name, int daysAgo)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, "{ \"seq\": 1 }" + Environment.NewLine);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-daysAgo));
        return path;
    }
}
