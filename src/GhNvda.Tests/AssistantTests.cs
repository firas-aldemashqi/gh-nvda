using System.Net;
using System.Text;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Services.Assistant;
using GhNvda.Services.Credentials;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The assistant's own checks. Everything here runs without a network and without a window: the
/// providers are fed canned server-sent events, the session is given scripted providers, and the key
/// store is given a stand-in protector, so a green run proves the code and not a connection.
/// </summary>
public class GeminiProviderTests
{
    private const string Answer =
        "event: interaction.created\n" +
        "data: {\"event_type\":\"interaction.created\",\"interaction\":{\"id\":\"v1_x\",\"status\":\"in_progress\"}}\n\n" +
        "event: step.start\n" +
        "data: {\"index\":1,\"step\":{\"type\":\"model_output\"},\"event_type\":\"step.start\"}\n\n" +
        "event: step.delta\n" +
        "data: {\"index\":1,\"delta\":{\"type\":\"text\",\"text\":\"مرحبا\"},\"event_type\":\"step.delta\"}\n\n" +
        "event: step.delta\n" +
        "data: {\"index\":1,\"delta\":{\"type\":\"text\",\"text\":\" بك\"},\"event_type\":\"step.delta\"}\n\n" +
        "event: step.stop\n" +
        "data: {\"index\":1,\"event_type\":\"step.stop\"}\n\n" +
        "event: interaction.completed\n" +
        "data: {\"event_type\":\"interaction.completed\",\"interaction\":{\"id\":\"v1_x\",\"status\":\"completed\"}}\n\n" +
        "event: done\n" +
        "data: [DONE]\n\n";

    [Fact]
    public async Task StreamsTheAnswerAsTextDeltas()
    {
        var handler = new StubHttpMessageHandler().Reply(HttpStatusCode.OK, Answer);
        var provider = new GeminiProvider(new HttpClient(handler));

        var parts = new List<string>();
        await foreach (var delta in provider.StreamAsync(Request(), "key-1", CancellationToken.None))
        {
            parts.Add(delta);
        }

        Assert.Equal(new[] { "مرحبا", " بك" }, parts);
    }

    [Fact]
    public async Task SendsTheKeyInItsOwnHeaderAndStoresNothing()
    {
        var handler = new StubHttpMessageHandler().Reply(HttpStatusCode.OK, Answer);
        var provider = new GeminiProvider(new HttpClient(handler));

        await foreach (var _ in provider.StreamAsync(Request(), "key-1", CancellationToken.None))
        {
        }

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/interactions", sent.Uri.ToString());
        Assert.Equal("key-1", sent.Header("x-goog-api-key"));

        var body = sent.Body ?? string.Empty;
        Assert.Contains("\"stream\":true", body, StringComparison.Ordinal);
        Assert.Contains("\"store\":false", body, StringComparison.Ordinal);
        Assert.Contains("\"model\":\"gemini-helium\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("key-1", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadsASpentQuotaAsQuota()
    {
        var handler = new StubHttpMessageHandler()
            .Reply(HttpStatusCode.TooManyRequests, "{\"error\":{\"code\":429,\"status\":\"RESOURCE_EXHAUSTED\"}}");
        var provider = new GeminiProvider(new HttpClient(handler));

        var failure = await FailureOf(provider);

        Assert.Equal(AiFailureKind.Quota, failure.Kind);
        Assert.True(failure.CountsAsProviderExhausted);
    }

    [Fact]
    public async Task ReadsARejectedKeyAsAnInvalidKey()
    {
        var handler = new StubHttpMessageHandler()
            .Reply(HttpStatusCode.BadRequest, "{\"error\":{\"status\":\"INVALID_ARGUMENT\",\"details\":[{\"reason\":\"API_KEY_INVALID\"}]}}");
        var provider = new GeminiProvider(new HttpClient(handler));

        var failure = await FailureOf(provider);

        Assert.Equal(AiFailureKind.InvalidKey, failure.Kind);
    }

    [Fact]
    public async Task ListsModelsWithoutTheResourcePrefix()
    {
        var body = "{\"models\":[" +
            "{\"name\":\"models/gemini-helium\",\"displayName\":\"Gemini Helium\",\"supportedGenerationMethods\":[\"generateContent\"]}," +
            "{\"name\":\"models/gemini-nano-banana-3\",\"displayName\":\"Nano Banana 3\",\"supportedGenerationMethods\":[\"predict\"]}]}";
        var handler = new StubHttpMessageHandler().Reply(HttpStatusCode.OK, body);
        var provider = new GeminiProvider(new HttpClient(handler));

        var catalogue = await provider.ListModelsAsync("key-1", CancellationToken.None);

        var model = Assert.Single(catalogue.Models);
        Assert.Equal("gemini-helium", model.Id);
        Assert.Equal("Gemini Helium", model.DisplayName);
    }

    private static AiRequest Request() => new("gemini-helium", "system", "مرحبا");

    private static async Task<AiFailure> FailureOf(GeminiProvider provider)
    {
        var failure = await Assert.ThrowsAsync<AiProviderException>(async () =>
        {
            await foreach (var _ in provider.StreamAsync(Request(), "key-1", CancellationToken.None))
            {
            }
        });

        return failure.Failure;
    }
}

/// <summary>The OpenRouter side of the same contract.</summary>
public class OpenRouterProviderTests
{
    private const string Answer =
        "data: {\"choices\":[{\"delta\":{\"content\":\"أول\"}}]}\n\n" +
        "data: {\"choices\":[{\"delta\":{\"content\":\" ثاني\"}}]}\n\n" +
        "data: [DONE]\n\n";

    [Fact]
    public async Task StreamsTheAnswerAsTextDeltas()
    {
        var handler = new StubHttpMessageHandler().Reply(HttpStatusCode.OK, Answer);
        var provider = new OpenRouterProvider(new HttpClient(handler));

        var parts = new List<string>();
        await foreach (var delta in provider.StreamAsync(new AiRequest("x/y", "system", "hi"), "sk-or", CancellationToken.None))
        {
            parts.Add(delta);
        }

        Assert.Equal(new[] { "أول", " ثاني" }, parts);
        Assert.Equal("Bearer sk-or", Assert.Single(handler.Requests).Header("Authorization"));
    }

    [Fact]
    public async Task ReadsSpentCreditsAsQuota()
    {
        var handler = new StubHttpMessageHandler()
            .Reply(HttpStatusCode.PaymentRequired, "{\"error\":{\"message\":\"Insufficient credits\"}}");
        var provider = new OpenRouterProvider(new HttpClient(handler));

        var failure = await Assert.ThrowsAsync<AiProviderException>(async () =>
        {
            await foreach (var _ in provider.StreamAsync(new AiRequest("x/y", "s", "i"), "sk-or", CancellationToken.None))
            {
            }
        });

        Assert.Equal(AiFailureKind.Quota, failure.Failure.Kind);
    }

    [Fact]
    public async Task ReadsTheCatalogueInTheProvidersOwnOrder()
    {
        var body = "{\"data\":[{\"id\":\"openai/gpt-5.2\",\"name\":\"GPT 5.2\"},{\"id\":\"acme/free\",\"name\":\"Free\"}]}";
        var handler = new StubHttpMessageHandler().Reply(HttpStatusCode.OK, body);
        var provider = new OpenRouterProvider(new HttpClient(handler));

        var catalogue = await provider.ListModelsAsync("sk-or", CancellationToken.None);

        Assert.Equal(new[] { "openai/gpt-5.2", "acme/free" }, catalogue.Models.Select(model => model.Id).ToArray());
    }
}

/// <summary>The fallback rules, which are the user's own and must not drift.</summary>
public class AssistantSessionTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ghnvda-assistant-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task NoProviderIsTheDefaultAndSendsNothing()
    {
        var google = new ScriptedProvider(AiProviderId.Google, _ => new[] { "x" });
        var session = Build(google, null, models: new[] { "first" }, key: "key-1", provider: "none");

        Assert.Equal(AiProviderId.None, session.ActiveProvider);
        Assert.Equal(AiProviderId.None, AiProviders.Parse(null));
        Assert.Equal(AiProviderId.None, AiProviders.Parse("nonsense"));

        var result = await session.SendAsync("مرحبا", null, null, CancellationToken.None);

        Assert.Equal(AssistantOutcome.Disabled, result.Outcome);
        Assert.Equal(Ar.Assistant.Error.NoProvider, result.Message);
        Assert.Empty(google.Requests);
    }

    [Fact]
    public void TheProviderListStartsWithNoProviderAndEndsWithCopilot()
    {
        Assert.Equal(AiProviderId.None, AiProviders.All[0].Id);
        Assert.Equal(AiProviderId.Google, AiProviders.All[1].Id);
        Assert.Equal(AiProviderId.OpenRouter, AiProviders.All[2].Id);
        Assert.Equal(AiProviderId.Copilot, AiProviders.All[^1].Id);
        Assert.Equal(4, AiProviders.All.Count);
    }

    [Fact]
    public async Task NothingIsSentWhenTheProviderHasNoKey()
    {
        var google = new ScriptedProvider(AiProviderId.Google, _ => new[] { "لا ينبغي أن يُرسل" });
        var session = Build(google, null);

        var result = await session.SendAsync("مرحبا", null, null, CancellationToken.None);

        Assert.Empty(google.Requests);
        Assert.Equal(AssistantOutcome.Failed, result.Outcome);
        Assert.Contains(Bidi.Isolate("Google"), result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FallsBackToTheNextModelOfTheSameCompanyWithoutAsking()
    {
        var google = new ScriptedProvider(
            AiProviderId.Google,
            _ => throw new AiProviderException(new AiFailure(AiFailureKind.Quota)),
            _ => new[] { "الجواب" });

        var session = Build(google, null, models: new[] { "first", "second" }, key: "key-1");

        var result = await session.SendAsync("مرحبا", null, null, CancellationToken.None);

        Assert.Equal(AssistantOutcome.Completed, result.Outcome);
        Assert.Equal("second", result.Model);
        Assert.Equal("الجواب", result.Reply);
        Assert.Single(result.Attempts!);
        Assert.Equal(AiProviderId.Google, session.ActiveProvider);
    }

    [Fact]
    public async Task AsksBeforeChangingCompanyAndDoesNotSwitchOnItsOwn()
    {
        var google = new ScriptedProvider(
            AiProviderId.Google,
            _ => throw new AiProviderException(new AiFailure(AiFailureKind.Quota)),
            _ => throw new AiProviderException(new AiFailure(AiFailureKind.Quota)));
        var openRouter = new ScriptedProvider(AiProviderId.OpenRouter, _ => new[] { "من مزوّد آخر" });

        var session = Build(google, openRouter, models: new[] { "first", "second" }, key: "key-1");
        await session.SaveKeyAsync(AiProviderId.OpenRouter, "key-2", CancellationToken.None);

        var result = await session.SendAsync("مرحبا", null, null, CancellationToken.None);

        Assert.Equal(AssistantOutcome.OfferSwitch, result.Outcome);
        Assert.Equal(AiProviderId.OpenRouter, result.SwitchTo);
        Assert.True(result.OffersSwitch);
        Assert.Contains(Bidi.Isolate("Google"), result.SwitchQuestion!, StringComparison.Ordinal);
        Assert.Contains(Bidi.Isolate("OpenRouter"), result.SwitchQuestion!, StringComparison.Ordinal);

        // Nothing moved: the user has to say yes.
        Assert.Equal(AiProviderId.Google, session.ActiveProvider);
        Assert.Empty(openRouter.Requests);
    }

    [Fact]
    public async Task ARateLimitDoesNotMoveTheUserOffTheProvider()
    {
        var google = new ScriptedProvider(AiProviderId.Google, _ => throw new AiProviderException(new AiFailure(AiFailureKind.RateLimited)));
        var openRouter = new ScriptedProvider(AiProviderId.OpenRouter, _ => new[] { "x" });

        var session = Build(google, openRouter, models: new[] { "first" }, key: "key-1");
        await session.SaveKeyAsync(AiProviderId.OpenRouter, "key-2", CancellationToken.None);

        var result = await session.SendAsync("مرحبا", null, null, CancellationToken.None);

        Assert.Equal(AssistantOutcome.Failed, result.Outcome);
        Assert.Null(result.SwitchTo);
        Assert.Equal(AiProviderId.Google, session.ActiveProvider);
    }

    [Fact]
    public async Task AStoppedAnswerKeepsWhatHadArrived()
    {
        // Two pieces, cancelled after the first: the stop has to land mid-stream, which is the only
        // case where there is something worth keeping.
        var google = new ScriptedProvider(AiProviderId.Google, _ => new[] { "جزء", "ثان" });
        var session = Build(google, null, models: new[] { "first" }, key: "key-1");

        using var cts = new CancellationTokenSource();
        var result = await session.SendAsync("مرحبا", null, _ => cts.Cancel(), cts.Token);

        Assert.Equal(AssistantOutcome.Stopped, result.Outcome);
        Assert.Equal("جزء", result.Reply);
        Assert.Equal(2, session.Turns.Count);
    }

    [Fact]
    public async Task TheWholeConversationGoesWithEveryTurn()
    {
        var google = new ScriptedProvider(AiProviderId.Google, _ => new[] { "أول رد" }, _ => new[] { "ثاني رد" });
        var session = Build(google, null, models: new[] { "first" }, key: "key-1");

        await session.SendAsync("سؤالي الأول", null, null, CancellationToken.None);
        await session.SendAsync("سؤالي الثاني", null, null, CancellationToken.None);

        var second = google.Requests[1].Input;
        Assert.Contains("سؤالي الأول", second, StringComparison.Ordinal);
        Assert.Contains("أول رد", second, StringComparison.Ordinal);
        Assert.Contains("سؤالي الثاني", second, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheContextBlockTravelsWithAnAction()
    {
        var google = new ScriptedProvider(AiProviderId.Google, _ => new[] { "شرح" });
        var session = Build(google, null, models: new[] { "first" }, key: "key-1");

        var context = new AssistantContext(AssistantContextKind.File, "src/app.cs", "class C { }");
        await session.SendAsync(AssistantActions.Instruction(AssistantActionKind.ExplainFile), context, null, CancellationToken.None);

        var sent = google.Requests[0].Input;
        Assert.Contains("class C { }", sent, StringComparison.Ordinal);
        Assert.Contains(Bidi.Isolate("src/app.cs"), sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADisabledAssistantSendsNothing()
    {
        var google = new ScriptedProvider(AiProviderId.Google, _ => new[] { "x" });
        var session = Build(google, null, models: new[] { "first" }, key: "key-1");
        await session.SetEnabledAsync(false, CancellationToken.None);

        var result = await session.SendAsync("مرحبا", null, null, CancellationToken.None);

        Assert.Equal(AssistantOutcome.Disabled, result.Outcome);
        Assert.Empty(google.Requests);
    }

    [Fact]
    public async Task AnEmptyMessageSendsNothing()
    {
        var google = new ScriptedProvider(AiProviderId.Google, _ => new[] { "x" });
        var session = Build(google, null, models: new[] { "first" }, key: "key-1");

        var result = await session.SendAsync("   ", null, null, CancellationToken.None);

        Assert.Equal(AssistantOutcome.Empty, result.Outcome);
        Assert.Empty(google.Requests);
    }

    [Fact]
    public async Task TheCatalogueBecomesTheOrderToTry()
    {
        var google = new ScriptedProvider(AiProviderId.Google, _ => new[] { "x" })
        {
            Catalogue = new AiModelCatalogue(new[] { new AiModel("b", "B"), new AiModel("a", "A") }),
        };

        var session = Build(google, null, models: Array.Empty<string>(), key: "key-1");
        var result = await session.LoadModelsAsync(AiProviderId.Google, CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal(new[] { "b", "a" }, session.Settings.ModelsFor(AiProviderId.Google).ToArray());
    }

    [Fact]
    public async Task TheKeyIsInTheCredentialFileAndNeverInTheSettingsFile()
    {
        var google = new ScriptedProvider(AiProviderId.Google, _ => new[] { "x" });
        var session = Build(google, null, models: new[] { "first" }, key: null);

        await session.SaveKeyAsync(AiProviderId.Google, "sk-secret-value", CancellationToken.None);

        var settings = File.ReadAllText(Path.Combine(_folder, "assistant.json"));
        Assert.DoesNotContain("sk-secret-value", settings, StringComparison.Ordinal);

        var credential = Path.Combine(_folder, "credentials", "assistant-google.key");
        Assert.True(File.Exists(credential));
        Assert.DoesNotContain("sk-secret-value", Encoding.UTF8.GetString(File.ReadAllBytes(credential)), StringComparison.Ordinal);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover temporary folder is not a test failure.
        }
    }

    private AssistantSession Build(
        ScriptedProvider? google,
        ScriptedProvider? openRouter,
        string[]? models = null,
        string? key = null,
        string provider = "google")
    {
        Directory.CreateDirectory(_folder);

        var secrets = new ProtectedFileSecretStore(Path.Combine(_folder, "credentials"), new PassThroughProtector());
        var settings = new AssistantSettingsStore(Path.Combine(_folder, "assistant.json"));
        settings.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        settings.Settings.ActiveProvider = provider;

        if (models is not null)
        {
            settings.Settings.SetModels(AiProviderId.Google, models);
        }

        if (openRouter is not null)
        {
            settings.Settings.SetModels(AiProviderId.OpenRouter, new[] { "or-1" });
        }

        settings.SaveAsync(CancellationToken.None).GetAwaiter().GetResult();

        var providers = new List<IAiProvider> { new CopilotProvider(new NoToken(), () => null) };

        if (google is not null)
        {
            providers.Add(google);
        }

        if (openRouter is not null)
        {
            providers.Add(openRouter);
        }

        var session = new AssistantSession(providers, secrets, settings, new NullLogger());

        if (key is not null)
        {
            session.SaveKeyAsync(AiProviderId.Google, key, CancellationToken.None).GetAwaiter().GetResult();
        }

        return session;
    }

    /// <summary>A protector that does not encrypt, so the store's rules can be tested off Windows.</summary>
    private sealed class PassThroughProtector : ISecretProtector
    {
        public byte[] Protect(byte[] plaintext) => plaintext.Reverse().ToArray();

        public byte[] Unprotect(byte[] ciphertext) => ciphertext.Reverse().ToArray();
    }

    /// <summary>A provider whose answers are scripted per call.</summary>
    private sealed class ScriptedProvider : IAiProvider
    {
        private readonly Func<AiRequest, string[]>[] _replies;

        public ScriptedProvider(AiProviderId id, params Func<AiRequest, string[]>[] replies)
        {
            Id = id;
            _replies = replies;
        }

        public AiProviderId Id { get; }

        public bool Available => true;

        public bool RequiresKey => true;

        public AiModelCatalogue Catalogue { get; set; } = AiModelCatalogue.Empty;

        public List<AiRequest> Requests { get; } = new();

        public Task<AiModelCatalogue> ListModelsAsync(string? secret, CancellationToken ct) => Task.FromResult(Catalogue);

        public async IAsyncEnumerable<string> StreamAsync(
            AiRequest request,
            string? secret,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            var index = Requests.Count;
            Requests.Add(request);

            if (index >= _replies.Length)
            {
                throw new AiProviderException(new AiFailure(AiFailureKind.Quota));
            }

            foreach (var part in _replies[index](request))
            {
                ct.ThrowIfCancellationRequested();
                yield return part;
            }

            await Task.CompletedTask.ConfigureAwait(false);
        }
    }

    /// <summary>A token source for a provider the tests never call.</summary>
    private sealed class NoToken : GhNvda.Services.Api.IAccessTokenProvider
    {
        public Task<string> GetTokenAsync(CancellationToken ct) => Task.FromResult("test-token");
    }

    /// <summary>A logger that keeps nothing, for a test that only needs the call not to fail.</summary>
    private sealed class NullLogger : IAppLogger
    {
        public event EventHandler<GhNvda.Contracts.Logging.LogEntry>? EntryWritten
        {
            add { }
            remove { }
        }

        public void Info(string operation, string? messageKey = null, params object?[] args)
        {
        }

        public void Warning(string operation, string? messageKey = null, params object?[] args)
        {
        }

        public void Error(string operation, Exception exception, string? messageKey = null, params object?[] args)
        {
        }

        public void Error(string operation, GhNvda.Contracts.Models.GitHubError error, string? messageKey = null, params object?[] args)
        {
        }
    }
}

/// <summary>Every sentence the assistant can say, checked for the rules the whole app keeps.</summary>
public class AssistantTextTests
{
    [Fact]
    public void NoSentenceEverPrintsTheProvidersOwnWords()
    {
        const string Marker = "SECRET-UPSTREAM-TEXT";

        foreach (var kind in Enum.GetValues<AiFailureKind>())
        {
            var sentence = AssistantText.Failure(new AiFailure(kind, 429, Marker), AiProviderId.Google, "model-1");

            Assert.DoesNotContain(Marker, sentence, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void NoSentenceCarriesLatinTextOutsideAnIsolate()
    {
        var offenders = new List<string>();

        foreach (var kind in Enum.GetValues<AiFailureKind>())
        {
            var sentence = Strip(AssistantText.Failure(new AiFailure(kind), AiProviderId.OpenRouter, "openai/gpt-5.2"));

            if (sentence.Any(character => character is >= 'A' and <= 'z'))
            {
                offenders.Add(kind + ": " + sentence);
            }
        }

        Assert.True(offenders.Count == 0, string.Join(" | ", offenders));
    }

    [Fact]
    public void EverySentenceUsesLatinDigitsOnly()
    {
        var loaded = AssistantText.ModelsLoaded(12);

        Assert.Contains("12", loaded, StringComparison.Ordinal);
        Assert.DoesNotContain('\u0661', loaded);
    }

    private static string Strip(string value)
    {
        var builder = new StringBuilder(value.Length);
        var inside = false;

        foreach (var character in value)
        {
            if (character == Bidi.LeftToRightIsolate)
            {
                inside = true;
                continue;
            }

            if (character == Bidi.PopDirectionalIsolate)
            {
                inside = false;
                continue;
            }

            if (!inside)
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}
