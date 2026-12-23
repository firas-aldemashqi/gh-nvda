using System.Net;
using System.Text.Json;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The connection field of the status bar.
///
/// The defect this pins: a working shell, signed in, with a fresh rate-limit figure that could only have
/// come from a successful call, reported "no connection" at the same time. The field was a constant. It is
/// now the state of the last exchange, and these tests hold it to that.
/// </summary>
public class ConnectionStatusTests
{
    [Fact]
    public void NothingAskedYetIsUnknownRatherThanOffline()
    {
        var (client, _, _, _) = Create();

        Assert.Equal(ConnectionState.Unknown, client.Connection.State);
        Assert.Null(client.Connection.LastAnswerAt);
        Assert.Null(client.Connection.LastFailure);
    }

    [Fact]
    public async Task AnAnswerMakesItOnlineEvenWhenTheAnswerIsAnError()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(HttpStatusCode.NotFound, """{"message":"Not Found"}""");

        await Assert.ThrowsAsync<GitHubException>(() => client.GetAsync<JsonElement>("user", null, CancellationToken.None));

        // A 404 is GitHub talking to us. It is not a connection problem.
        Assert.Equal(ConnectionState.Online, client.Connection.State);
        Assert.NotNull(client.Connection.LastAnswerAt);
        Assert.Null(client.Connection.LastFailure);
    }

    [Fact]
    public async Task ATransportFailureMakesItOfflineAndKeepsTheLastAnswerTime()
    {
        var (client, handler, _, _) = Create();

        handler.Reply(HttpStatusCode.OK, """{"login":"octocat"}""");
        await client.GetAsync<JsonElement>("user", null, CancellationToken.None);

        var answeredAt = client.Connection.LastAnswerAt;

        handler.FailWith(new HttpRequestException("no route to host"))
            .FailWith(new HttpRequestException("no route to host"))
            .FailWith(new HttpRequestException("no route to host"));

        var failure = await Assert.ThrowsAsync<GitHubException>(() => client.GetAsync<JsonElement>("user", null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Network, failure.Error.Kind);
        Assert.Equal(ConnectionState.Offline, client.Connection.State);
        Assert.Equal(GitHubErrorKind.Network, client.Connection.LastFailure);
        Assert.Equal(answeredAt, client.Connection.LastAnswerAt);
    }

    [Fact]
    public async Task ASuccessAfterAFailureMakesItOnlineAgain()
    {
        var (client, handler, _, _) = Create();

        handler.FailWith(new HttpRequestException("no route to host"))
            .FailWith(new HttpRequestException("no route to host"))
            .FailWith(new HttpRequestException("no route to host"));

        await Assert.ThrowsAsync<GitHubException>(() => client.GetAsync<JsonElement>("user", null, CancellationToken.None));

        Assert.Equal(ConnectionState.Offline, client.Connection.State);

        handler.Reply(HttpStatusCode.OK, """{"login":"octocat"}""");
        await client.GetAsync<JsonElement>("user", null, CancellationToken.None);

        Assert.Equal(ConnectionState.Online, client.Connection.State);
        Assert.Null(client.Connection.LastFailure);
    }

    [Fact]
    public async Task ACancelledCallChangesNothing()
    {
        var (client, handler, _, _) = Create();

        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        handler.Reply(HttpStatusCode.OK, """{"login":"octocat"}""");

        await Assert.ThrowsAsync<GitHubException>(() => client.GetAsync<JsonElement>("user", null, cancellation.Token));

        // The user stopping a call says nothing about the connection.
        Assert.Equal(ConnectionState.Unknown, client.Connection.State);
    }

    [Fact]
    public async Task TheRateLimitFigureAndTheConnectionFieldCannotContradictEachOther()
    {
        // The screenshot: a fresh rate-limit reading and "no connection" in the same status bar. If a real
        // header has arrived, an exchange succeeded, so the field cannot say offline.
        var (client, handler, _, _) = Create();

        handler.Reply(
            HttpStatusCode.OK,
            """{"login":"octocat"}""",
            ("x-ratelimit-limit", "5000"),
            ("x-ratelimit-remaining", "4986"),
            ("x-ratelimit-resource", "core"));

        await client.GetAsync<JsonElement>("user", null, CancellationToken.None);

        Assert.False(client.RateLimit.IsUnknown);
        Assert.Equal(4986, client.RateLimit.Remaining);
        Assert.NotEqual(ConnectionState.Offline, client.Connection.State);

        var field = ConnectionText.Field(client.Connection.State);

        Assert.Equal(Strings.Format(Ar.Status.Connection, Ar.Status.Online), field);
        Assert.DoesNotContain(Ar.App.Status.Offline, field, StringComparison.Ordinal);
    }

    [Fact]
    public void EachStateHasItsOwnSentence()
    {
        var online = ConnectionText.Field(ConnectionState.Online);
        var offline = ConnectionText.Field(ConnectionState.Offline);
        var unknown = ConnectionText.Field(ConnectionState.Unknown);

        Assert.Equal(Strings.Format(Ar.Status.Connection, Ar.Status.Online), online);
        Assert.Equal(Strings.Format(Ar.Status.Connection, Ar.App.Status.Offline), offline);
        Assert.Equal(Strings.Format(Ar.Status.Connection, Ar.Status.ConnectionUnknown), unknown);

        // Three different answers, and none of them leaves a placeholder in the text.
        Assert.Equal(3, new[] { online, offline, unknown }.Distinct(StringComparer.Ordinal).Count());

        foreach (var sentence in new[] { online, offline, unknown })
        {
            Assert.DoesNotContain("{", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("}", sentence, StringComparison.Ordinal);
            Assert.StartsWith(Ar.Status.Connection.Split('{')[0], sentence, StringComparison.Ordinal);
        }

        // The demo session never calls GitHub, so it says so whatever the state is.
        Assert.Equal(offline, ConnectionText.Field(ConnectionState.Online, demoSession: true));
    }

    [Fact]
    public void TheShellAsksTheClientInsteadOfAssuming()
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSourceFull", "Shell", "ShellView.xaml.cs"));

        Assert.Contains("ConnectionText.Field(_services.Client.Connection.State", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Ar.Status.Connection, Ar.App.Status.Offline", source, StringComparison.Ordinal);
    }

    private static (GitHubApiClient Client, StubHttpMessageHandler Handler, RecordingDelay Delay, FakeLogger Logger) Create()
    {
        var handler = new StubHttpMessageHandler();
        var logger = new FakeLogger();
        var clock = new MutableClock();
        var delay = new RecordingDelay(clock);

        var client = new GitHubApiClient(
            new StubTokenProvider(),
            new FakeRunner(logger),
            logger,
            new GitHubApiOptions { ApiBaseUrl = "https://api.example.test/" },
            handler,
            delay.Delay,
            clock.Read);

        return (client, handler, delay, logger);
    }
}
