using System.Net;
using System.Text.Json;
using GhNvda.Contracts.Models;
using GhNvda.Services.Repositories;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The write side of the repositories: creating one, forking one, changing its settings, and managing its
/// collaborators. The request each call builds is asserted from the stub, so a wrong path, a wrong field
/// or a wrong permission value fails here rather than against the live service.
/// </summary>
public class RepositoryWriteServiceTests
{
    private const string RepositoryReply = """
    {"id":404,"name":"qalam","full_name":"firas/qalam","description":"محرر نصوص","private":true,
     "default_branch":"main","language":"C#","stargazers_count":12,"updated_at":"2026-12-23T09:00:00Z",
     "owner":{"login":"firas"}}
    """;

    private const string TopicsReply = """{"names":["nvda","arabic"]}""";

    private const string CollaboratorsReply = """
    [{"login":"firas","role_name":"admin"},
     {"login":"salma","role_name":"write"},
     {"login":"omar","role_name":"triage"},
     {"login":"layla","role_name":"read"},
     {"login":"guest","role_name":"custom-role","permissions":{"pull":true,"push":false,"admin":false}}]
    """;

    [Fact]
    public async Task CreatingARepositoryPostsItToTheSignedInAccount()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Created, RepositoryReply);

        var created = await service.CreateAsync(new NewRepositoryDraft("qalam", "محرر نصوص", true), CancellationToken.None);

        var request = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.example.test/user/repos", request.Uri.ToString());

        var body = JsonDocument.Parse(request.Body!).RootElement;
        Assert.Equal("qalam", body.GetProperty("name").GetString());
        Assert.Equal("محرر نصوص", body.GetProperty("description").GetString());
        Assert.True(body.GetProperty("private").GetBoolean());

        Assert.Equal(404, created.Id);
        Assert.Equal("firas/qalam", created.FullName);
        Assert.True(created.IsPrivate);
        Assert.Equal("main", created.DefaultBranch);
    }

    [Fact]
    public async Task CreatingARepositoryWithoutADescriptionLeavesTheFieldOut()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Created, RepositoryReply);

        await service.CreateAsync(new NewRepositoryDraft("qalam", "   ", false), CancellationToken.None);

        var body = JsonDocument.Parse(handler.Requests[0].Body!).RootElement;
        Assert.False(body.TryGetProperty("description", out _));
        Assert.False(body.GetProperty("private").GetBoolean());
    }

    [Fact]
    public async Task AForkIsPostedToTheRepositorysForksAndCarriesTheNewNameOnlyWhenThereIsOne()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Accepted, RepositoryReply);

        await service.ForkAsync("octocat", "hello-world", null, CancellationToken.None);

        var plain = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, plain.Method);
        Assert.Equal("https://api.example.test/repos/octocat/hello-world/forks", plain.Uri.ToString());
        Assert.True(string.IsNullOrEmpty(plain.Body));

        handler.Reply(HttpStatusCode.Accepted, RepositoryReply);
        await service.ForkAsync("octocat", "hello-world", " my-fork ", CancellationToken.None);

        var body = JsonDocument.Parse(handler.Requests[1].Body!).RootElement;
        Assert.Equal("my-fork", body.GetProperty("name").GetString());
    }

    [Fact]
    public async Task SettingsAreWrittenAsADescriptionAndAVisibilityAndThenTheWholeTopicList()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, RepositoryReply);
        handler.Reply(HttpStatusCode.OK, TopicsReply);

        var change = new RepositorySettingsChange("محرر نصوص عربي", true, new[] { "nvda", "arabic" });
        await service.UpdateSettingsAsync("firas", "qalam", change, CancellationToken.None);

        var patch = handler.Requests[0];
        Assert.Equal(HttpMethod.Patch, patch.Method);
        Assert.Equal("https://api.example.test/repos/firas/qalam", patch.Uri.ToString());

        var patchBody = JsonDocument.Parse(patch.Body!).RootElement;
        Assert.Equal("محرر نصوص عربي", patchBody.GetProperty("description").GetString());
        Assert.True(patchBody.GetProperty("private").GetBoolean());

        // The topics call replaces the list rather than adding to it, so an empty list is how they are
        // all removed.
        var put = handler.Requests[1];
        Assert.Equal(HttpMethod.Put, put.Method);
        Assert.Equal("https://api.example.test/repos/firas/qalam/topics", put.Uri.ToString());

        var putBody = JsonDocument.Parse(put.Body!).RootElement;
        Assert.Equal(2, putBody.GetProperty("names").GetArrayLength());
        Assert.Equal("nvda", putBody.GetProperty("names")[0].GetString());
    }

    [Fact]
    public async Task TopicsAreReadFromTheTopicsEndpoint()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, TopicsReply);

        var topics = await service.GetTopicsAsync("firas", "qalam", CancellationToken.None);

        Assert.Equal(new[] { "nvda", "arabic" }, topics);
        Assert.Equal("https://api.example.test/repos/firas/qalam/topics", handler.Requests[0].Uri.ToString());
    }

    [Fact]
    public async Task CollaboratorsAreReadWithTheirPermissionInTheWordsTheAppOffers()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, CollaboratorsReply);

        var collaborators = await service.GetCollaboratorsAsync("firas", "qalam", CancellationToken.None);

        Assert.Equal(5, collaborators.Count);
        Assert.Equal(RepositoryPermissions.Admin, collaborators[0].Permission);
        Assert.Equal(RepositoryPermissions.Push, collaborators[1].Permission);
        Assert.Equal(RepositoryPermissions.Triage, collaborators[2].Permission);
        Assert.Equal(RepositoryPermissions.Pull, collaborators[3].Permission);

        // An organization's custom role is not one of the five, so the app falls back to the permission
        // flags GitHub reports beside it rather than printing the Latin role name on an Arabic screen.
        Assert.Equal(RepositoryPermissions.Pull, collaborators[4].Permission);
    }

    [Fact]
    public async Task AddingOrChangingACollaboratorPutsThePermissionInTheBody()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.NoContent);

        await service.SetCollaboratorAsync("firas", "qalam", "salma", RepositoryPermissions.Maintain, CancellationToken.None);

        var request = handler.Requests[0];
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal("https://api.example.test/repos/firas/qalam/collaborators/salma", request.Uri.ToString());

        var body = JsonDocument.Parse(request.Body!).RootElement;
        Assert.Equal("maintain", body.GetProperty("permission").GetString());
    }

    [Fact]
    public async Task AnUnknownPermissionIsNeverSentAsItIs()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.NoContent);

        await service.SetCollaboratorAsync("firas", "qalam", "salma", "custom-role", CancellationToken.None);

        var body = JsonDocument.Parse(handler.Requests[0].Body!).RootElement;
        Assert.Equal(RepositoryPermissions.Push, body.GetProperty("permission").GetString());
    }

    [Fact]
    public async Task RemovingACollaboratorSendsOneDelete()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.NoContent);

        await service.RemoveCollaboratorAsync("firas", "qalam", "omar", CancellationToken.None);

        var request = handler.Requests[0];
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.example.test/repos/firas/qalam/collaborators/omar", request.Uri.ToString());
    }

    [Fact]
    public void TheNameRuleMatchesWhatGitHubAccepts()
    {
        Assert.True(RepositoryWriteText.IsUsableName("qalam"));
        Assert.True(RepositoryWriteText.IsUsableName("gh-nvda_2.0"));
        Assert.False(RepositoryWriteText.IsUsableName("محرر"));
        Assert.False(RepositoryWriteText.IsUsableName("two words"));
        Assert.False(RepositoryWriteText.IsUsableName("..."));
        Assert.False(RepositoryWriteText.IsUsableName("   "));
    }

    [Fact]
    public void TheTopicRuleAcceptsOneWordAndRefusesASentence()
    {
        Assert.True(RepositoryWriteText.IsUsableTopic("nvda"));
        Assert.True(RepositoryWriteText.IsUsableTopic("accessibility-2"));
        Assert.False(RepositoryWriteText.IsUsableTopic("two words"));
        Assert.False(RepositoryWriteText.IsUsableTopic("كلمة"));
        Assert.False(RepositoryWriteText.IsUsableTopic(""));
    }

    [Fact]
    public void EveryPermissionTheAppOffersHasAnArabicName()
    {
        foreach (var choice in RepositoryWriteText.PermissionChoices)
        {
            Assert.False(string.IsNullOrWhiteSpace(choice.Label));
            Assert.NotEqual(choice.Value, choice.Label);
        }

        Assert.Equal(5, RepositoryWriteText.PermissionChoices.Count);

        // A permission the app does not know is named as unknown instead of shown in Latin.
        Assert.Equal(
            GhNvda.Contracts.Localization.Ar.Repo.Write.Permission.Unknown,
            RepositoryWriteText.PermissionLabel("custom-role"));
    }

    private static (GitHubRepositoryWriteService Service, StubHttpMessageHandler Handler) Create()
    {
        var handler = new StubHttpMessageHandler();
        var logger = new FakeLogger();
        var clock = new MutableClock();

        var client = new GhNvda.Services.Api.GitHubApiClient(
            new StubTokenProvider(),
            new FakeRunner(logger),
            logger,
            new GhNvda.Services.Api.GitHubApiOptions { ApiBaseUrl = "https://api.example.test/" },
            handler,
            new RecordingDelay(clock).Delay,
            clock.Read);

        return (new GitHubRepositoryWriteService(client), handler);
    }
}
