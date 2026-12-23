using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace GhNvda.Services.Assistant;

/// <summary>
/// Google Gemini through the Interactions API, which the Gemini documentation calls the default
/// interface since June 2026 and the recommended one for new work; <c>generateContent</c> is legacy.
///
/// Endpoints, read from https://ai.google.dev/gemini-api/docs and its reference pages:
/// <list type="bullet">
/// <item><c>GET  /v1beta/models</c> lists the models, with <c>displayName</c> and
/// <c>supportedGenerationMethods</c>.</item>
/// <item><c>POST /v1beta/interactions</c> creates one interaction, authenticated with an
/// <c>x-goog-api-key</c> header.</item>
/// </list>
///
/// Two choices here, both deliberate:
/// <list type="bullet">
/// <item>The request always streams (<c>"stream": true</c>), because the screen wants to know when an
/// answer started and when it ended, and one shape is less to get wrong than two.</item>
/// <item><c>"store": false</c> keeps the interaction out of the project's stored logs, and the whole
/// conversation is sent every turn instead of chaining <c>previous_interaction_id</c>. The transcript
/// belongs to this app and to the user's machine, not to a server-side conversation this app cannot
/// see; it also means switching model or provider mid-conversation keeps the history.</item>
/// </list>
/// </summary>
public sealed partial class GeminiProvider : IAiProvider, IAiToolProvider
{
    /// <summary>The API root, including its version.</summary>
    public const string ApiRoot = "https://generativelanguage.googleapis.com/v1beta/";

    /// <summary>How many tokens one answer may use. Enough for a summary, small enough to stay cheap.</summary>
    private const int MaxOutputTokens = 2048;

    private readonly HttpClient _http;

    /// <summary>Creates the provider over one HTTP client.</summary>
    public GeminiProvider(HttpClient http)
    {
        _http = http;
    }

    /// <inheritdoc />
    public AiProviderId Id => AiProviderId.Google;

    /// <inheritdoc />
    public bool Available => true;

    /// <inheritdoc />
    public bool RequiresKey => true;

    /// <inheritdoc />
    public async Task<AiModelCatalogue> ListModelsAsync(string? secret, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ApiRoot + "models?pageSize=1000");
        request.Headers.TryAddWithoutValidation("x-goog-api-key", secret ?? string.Empty);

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

        using var message = new HttpRequestMessage(HttpMethod.Post, ApiRoot + "interactions")
        {
            Content = new StringContent(BuildBody(request), Encoding.UTF8, "application/json"),
        };
        message.Headers.TryAddWithoutValidation("x-goog-api-key", secret ?? string.Empty);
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

            var text = ReadDelta(item);
            if (text is not null)
            {
                yield return text;
            }

            if (IsTerminal(item))
            {
                yield break;
            }
        }
    }

    /// <summary>
    /// Reads one event. A <c>step.delta</c> carrying text is the answer; an <c>error</c> event is a
    /// failure; everything else in the stream is lifecycle noise the screen does not show.
    /// </summary>
    private string? ReadDelta(AiSseEvent item)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(item.Data);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            var root = document.RootElement;

            if (string.Equals(EventName(item, root), "error", StringComparison.Ordinal))
            {
                throw new AiProviderException(ReadStreamError(root));
            }

            if (!root.TryGetProperty("delta", out var delta)
                || !delta.TryGetProperty("type", out var type)
                || !string.Equals(type.GetString(), "text", StringComparison.Ordinal))
            {
                return null;
            }

            return delta.TryGetProperty("text", out var text) ? text.GetString() : null;
        }
    }

    /// <summary>True for the event that ends the interaction.</summary>
    private static bool IsTerminal(AiSseEvent item)
    {
        try
        {
            using var document = JsonDocument.Parse(item.Data);
            return string.Equals(EventName(item, document.RootElement), "interaction.completed", StringComparison.Ordinal);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>The event's own name, from its <c>event_type</c> field or the SSE event line.</summary>
    private static string? EventName(AiSseEvent item, JsonElement root)
    {
        if (root.TryGetProperty("event_type", out var type))
        {
            return type.GetString();
        }

        return item.Name;
    }

    /// <summary>A failure that arrived inside the stream rather than as a status code.</summary>
    private static AiFailure ReadStreamError(JsonElement root)
    {
        if (!root.TryGetProperty("error", out var error))
        {
            return new AiFailure(AiFailureKind.Unknown);
        }

        var code = error.TryGetProperty("code", out var codeValue) ? codeValue.ToString() : null;
        var message = error.TryGetProperty("message", out var messageValue) ? messageValue.GetString() : null;

        if (string.Equals(code, "gateway_timeout", StringComparison.OrdinalIgnoreCase)
            || string.Equals(code, "unavailable", StringComparison.OrdinalIgnoreCase))
        {
            return new AiFailure(AiFailureKind.Server, null, message);
        }

        if (code is not null && code.Contains("quota", StringComparison.OrdinalIgnoreCase))
        {
            return new AiFailure(AiFailureKind.Quota, null, message);
        }

        return new AiFailure(AiFailureKind.Unknown, null, message);
    }

    /// <summary>The request body, in the field names the Interactions API documents.</summary>
    private static string BuildBody(AiRequest request)
    {
        var payload = new
        {
            model = request.Model,
            input = new[] { new { type = "text", text = request.Input } },
            system_instruction = request.SystemInstruction,
            stream = true,
            store = false,
            generation_config = new { max_output_tokens = MaxOutputTokens },
        };

        return JsonSerializer.Serialize(payload);
    }

    /// <summary>
    /// Reads the catalogue. Every model the endpoint returns is offered, because the list is the
    /// provider's answer and not this app's opinion; the ones that advertise text generation are put
    /// first, and a model with no advertised methods is treated as usable rather than dropped.
    /// </summary>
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
            if (!document.RootElement.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array)
            {
                return AiModelCatalogue.Empty;
            }

            var all = new List<AiModel>();
            var textCapable = new List<AiModel>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (var model in models.EnumerateArray())
            {
                if (!model.TryGetProperty("name", out var nameValue))
                {
                    continue;
                }

                var name = nameValue.GetString();
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                var id = name.StartsWith("models/", StringComparison.Ordinal) ? name["models/".Length..] : name;
                if (!seen.Add(id))
                {
                    continue;
                }

                var display = model.TryGetProperty("displayName", out var displayValue)
                    ? displayValue.GetString()
                    : null;

                var entry = new AiModel(id, string.IsNullOrWhiteSpace(display) ? id : display!);
                all.Add(entry);

                if (AdvertisesText(model))
                {
                    textCapable.Add(entry);
                }
            }

            // If the endpoint advertises no generation method at all, the unfiltered list is the honest
            // answer; an empty model list would read as "this provider offers nothing".
            return new AiModelCatalogue(textCapable.Count > 0 ? textCapable : all);
        }
    }

    /// <summary>True when the model says it generates text, or says nothing about its methods.</summary>
    private static bool AdvertisesText(JsonElement model)
    {
        if (!model.TryGetProperty("supportedGenerationMethods", out var methods) || methods.ValueKind != JsonValueKind.Array)
        {
            return true;
        }

        var any = false;

        foreach (var method in methods.EnumerateArray())
        {
            any = true;
            var value = method.GetString();

            if (string.Equals(value, "generateContent", StringComparison.Ordinal)
                || string.Equals(value, "interactions", StringComparison.Ordinal)
                || string.Equals(value, "createInteraction", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return !any;
    }
}
