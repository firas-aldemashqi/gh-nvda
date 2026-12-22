using System.IO;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Services.Logging;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The log is part of the foundation, so it is tested like one: an entry is written and read back, a
/// failure carries its details, a token never reaches the file, and clearing really clears.
/// </summary>
public class LogStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ghnvda-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp folder is not a test failure.
        }
    }

    [Fact]
    public async Task AnInfoEntryIsReadBack()
    {
        var store = new FileLogStore(_directory);
        store.Info(LogOperations.AppStartup, LogMessages.AppStarted);

        var entries = await store.ReadAsync(new LogQuery(), CancellationToken.None);

        var entry = Assert.Single(entries);
        Assert.Equal(LogOperations.AppStartup, entry.Operation);
        Assert.Equal(LogLevel.Info, entry.Level);
        Assert.Equal(LogMessages.AppStarted, entry.MessageKey);
    }

    [Fact]
    public async Task AFailureKeepsItsDetailsAndItsKind()
    {
        var store = new FileLogStore(_directory);
        var error = GitHubError.Create(GitHubErrorKind.RateLimit, LogOperations.RepoList, "403 rate limit exceeded");
        store.Error(LogOperations.RepoList, error);

        var entries = await store.ReadAsync(new LogQuery(), CancellationToken.None);

        var entry = Assert.Single(entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("RateLimit", entry.Detail, StringComparison.Ordinal);
        Assert.Contains("403", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATokenNeverReachesTheFile()
    {
        var store = new FileLogStore(_directory);
        store.Error(LogOperations.AuthToken, new InvalidOperationException("failed with ghp_0123456789abcdefghijklmnopqrstuvwxyz"));

        var entries = await store.ReadAsync(new LogQuery(), CancellationToken.None);
        var entry = Assert.Single(entries);

        Assert.DoesNotContain("ghp_0123456789", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EntriesComeBackNewestFirst()
    {
        var store = new FileLogStore(_directory);
        store.Info(LogOperations.AppStartup);
        store.Warning(LogOperations.RepoList);
        store.Error(LogOperations.LogRead, new InvalidOperationException("boom"));

        var entries = await store.ReadAsync(new LogQuery(), CancellationToken.None);

        Assert.Equal(3, entries.Count);
        Assert.Equal(LogLevel.Error, entries[0].Level);
    }

    [Fact]
    public async Task ClearingRemovesEverything()
    {
        var store = new FileLogStore(_directory);
        store.Info(LogOperations.AppStartup);

        await store.ClearAsync(CancellationToken.None);
        var entries = await store.ReadAsync(new LogQuery(), CancellationToken.None);

        Assert.Empty(entries);
    }

    [Fact]
    public async Task TheMinimumLevelFilterWorks()
    {
        var store = new FileLogStore(_directory);
        store.Info(LogOperations.AppStartup);
        store.Error(LogOperations.RepoList, new InvalidOperationException("boom"));

        var entries = await store.ReadAsync(new LogQuery(LogLevel.Error), CancellationToken.None);

        var entry = Assert.Single(entries);
        Assert.Equal(LogLevel.Error, entry.Level);
    }
}
