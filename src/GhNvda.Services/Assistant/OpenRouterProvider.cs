using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace GhNvda.Services.Assistant;

/// <summary>
/// OpenRouter through its OpenAI-compatible endpoint, read from
/// https://openrouter.ai/docs/api-reference/chat-completion and
/// https://openrouter.ai/docs/api-reference/list-available-models:
/// <list type="bullet">
/// <item><c>GET  /api/v1/models</c> returns <c>data[]</c>, text-generation models by default, each with
/// an <c>id</c> and a <c>name</c>.</item>
/// <item><c>POST /api/v1/chat/completions</c> takes <c>model</c> and <c>messages</c>, authenticated
/// with a bearer key, and streams server-sent events whose <c>choices[0].delta.content</c> is the text.</item>
/// </list>
/// The conversation is sent as one rendered user message, the same block Gemini receives, so one
/// transcript behaves the same way on both providers.
/// </summary>
public sealed partial class OpenRouterProvider : IAiProvider, IAiToolProvider
{
    /// <summary>The API root.</summary>
    public const string ApiRoot = "https://openrouter.ai/api/v1/";

    /// <summary>How many tokens one answer may use.</summary>
    private const int MaxTokens = 2048;

    private readonly HttpClient _http;

    /// <summary>Creates the provider over one HTTP client.</summary>
    public OpenRouterProvider(HttpClient http)
    {
        _http = http;
    }

    /// <inheritdoc />
    public AiProviderId Id => AiProviderId.OpenRouter;

    /// <inheritdoc />
    public bool Available => true;

    /// <inheritdoc />
    public bool RequiresKey => true;

    /// <inheritdoc />
    public async Task<AiModelCatalogue> ListModelsAsync(string? secret, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ApiRoot + "models");
        AddKey(request, secret);

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new AiProviderException(AiFailureClassifier.FromResponse(Id, (int)response.StatusCode, body));
        }

        return ParseCatalogue(body);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<string> StreamAsync(
        AiRequest request,
        string? secret,
        [EnumeratorCancellation] CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var message = new HttpRequestMessage(HttpMethod.Post, ApiRoot + "chat/completions")
        {
            Content = new StringContent(BuildBody(request), Encoding.UTF8, "application/json"),
        };
        AddKey(message, secret);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var response = await _http
            .SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new AiProviderException(AiFailureClassifier.FromResponse(Id, (int)response.StatusCode, body));
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);

        await foreach (var item in AiSse.ReadAsync(stream, ct).ConfigureAwait(false))
        {
            if (string.Equals(item.Data, "[DONE]", StringComparison.Ordinal))
            {
                yield break;
            }

            var text = ReadDelta(item.Data);
            if (text is not null)
            {
                yield return text;
            }
        }
    }

    /// <summary>One chunk: a delta's text, or an error the provider sent with a 200.</summary>
    private string? ReadDelta(string data)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(data);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            var root = document.RootElement;

            if (root.TryGetProperty("error", out var error))
            {
                var message = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var text)
                    ? text.GetString()
                    : null;

                var code = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var codeValue)
                    ? (int?)codeValue.GetInt32()
                    : null;

                throw new AiProviderException(
                    code is null
                        ? new AiFailure(AiFailureKind.Unknown, null, message)
                        : AiFailureClassifier.FromResponse(Id, code.Value, message));
            }

            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
            {
                return null;
            }

            var first = choices[0];

            if (!first.TryGetProperty("delta", out var delta) || !delta.TryGetProperty("content", out var content))
            {
                return null;
            }

            return content.ValueKind == JsonValueKind.String ? content.GetString() : null;
        }
    }

    /// <summary>The request body, in the field names the chat-completions endpoint documents.</summary>
    private static string BuildBody(AiRequest request)
    {
        var payload = new
        {
            model = request.Model,
            messages = new object[]
            {
                new { role = "system", content = request.SystemInstruction },
                new { role = "user", content = request.Input },
            },
            stream = true,
            max_tokens = MaxTokens,
        };

        return JsonSerializer.Serialize(payload);
    }

    /// <summary>Reads the catalogue: every model the endpoint offers, in its own order.</summary>
    private static AiModelCatalogue ParseCatalogue(string body)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return AiModelCatalogue.Empty;
        }

        using (document)
        {
            if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            {
                return AiModelCatalogue.Empty;
            }

            var models = new List<AiModel>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (var model in data.EnumerateArray())
            {
                if (!model.TryGetProperty("id", out var idValue))
                {
                    continue;
                }

                var id = idValue.GetString();
                if (string.IsNullOrWhiteSpace(id) || !seen.Add(id))
                {
                    continue;
                }

                var name = model.TryGetProperty("name", out var nameValue) ? nameValue.GetString() : null;
                models.Add(new AiModel(id, string.IsNullOrWhiteSpace(name) ? id : name!));
            }

            return new AiModelCatalogue(models);
        }
    }

    private static void AddKey(HttpRequestMessage request, string? secret)
    {
        if (!string.IsNullOrEmpty(secret))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        }
    }
}
