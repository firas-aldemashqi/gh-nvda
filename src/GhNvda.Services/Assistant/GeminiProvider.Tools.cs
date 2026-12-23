using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GhNvda.Services.Assistant;

/// <summary>
/// Gemini's function calling, on the same Interactions endpoint as the text path. Read from
/// https://ai.google.dev/gemini-api/docs/function-calling:
/// <list type="bullet">
/// <item>Declarations travel as <c>tools[]</c> of <c>{"type":"function","name","description","parameters"}</c>,
/// and they must be sent on every request, including the ones that carry a result back.</item>
/// <item>The model answers with a step of <c>type:"function_call"</c>, carrying <c>id</c>, <c>name</c> and
/// <c>arguments</c>.</item>
/// <item>The result goes back as a step of <c>type:"function_result"</c> with <c>name</c>, <c>call_id</c>
/// and <c>result:[{"type":"text","text":...}]</c>.</item>
/// </list>
///
/// This round is not streamed: the function-call step's streaming shape is not the one the text path
/// reads, and one request that either answers or asks for a call is less to get wrong. The text the model
/// produces in the same round is still returned as one piece, so the screen's single announcement holds.
/// </summary>
public sealed partial class GeminiProvider
{
    /// <inheritdoc />
    public async IAsyncEnumerable<AiStep> StreamStepsAsync(
        AiToolRequest request,
        string? secret,
        [EnumeratorCancellation] CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var message = new HttpRequestMessage(HttpMethod.Post, ApiRoot + "interactions")
        {
            Content = new StringContent(BuildToolBody(request), Encoding.UTF8, "application/json"),
        };
        message.Headers.TryAddWithoutValidation("x-goog-api-key", secret ?? string.Empty);

        using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new AiProviderException(AiFailureClassifier.FromResponse(Id, (int)response.StatusCode, body));
        }

        foreach (var step in ParseSteps(body))
        {
            yield return step;
        }
    }

    /// <summary>The request body for one tool round: the conversation, the answered calls, and the declarations.</summary>
    private static string BuildToolBody(AiToolRequest request)
    {
        var input = new JsonArray
        {
            new JsonObject
            {
                ["type"] = "user_input",
                ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = request.Request.Input }),
            },
        };

        foreach (var exchange in request.Exchanges)
        {
            input.Add(new JsonObject
            {
                ["type"] = "function_call",
                ["id"] = exchange.CallId,
                ["name"] = AiTools.NameOf(exchange.Call.Tool),
                ["arguments"] = ParseArguments(exchange.ArgumentsJson),
            });

            input.Add(new JsonObject
            {
                ["type"] = "function_result",
                ["name"] = AiTools.NameOf(exchange.Call.Tool),
                ["call_id"] = exchange.CallId,
                ["result"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = AiTools.ResultText(exchange.Result) }),
            });
        }

        var tools = new JsonArray();

        foreach (var tool in request.Tools)
        {
            tools.Add(new JsonObject
            {
                ["type"] = "function",
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                ["parameters"] = ParseArguments(tool.ParametersJson),
            });
        }

        var payload = new JsonObject
        {
            ["model"] = request.Request.Model,
            ["input"] = input,
            ["system_instruction"] = request.Request.SystemInstruction,
            ["stream"] = false,
            ["store"] = false,
            ["generation_config"] = new JsonObject { ["max_output_tokens"] = 2048 },
            ["tools"] = tools,
        };

        return payload.ToJsonString();
    }

    /// <summary>Reads one answer: its text, and every call it asked for.</summary>
    private static List<AiStep> ParseSteps(string body)
    {
        var steps = new List<AiStep>();
        var text = new StringBuilder();

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return steps;
        }

        using (document)
        {
            var root = document.RootElement;

            if (root.TryGetProperty("output_text", out var outputText) && outputText.ValueKind == JsonValueKind.String)
            {
                text.Append(outputText.GetString());
            }

            if (root.TryGetProperty("steps", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var step in list.EnumerateArray())
                {
                    var type = step.TryGetProperty("type", out var typeValue) ? typeValue.GetString() : null;

                    if (string.Equals(type, "function_call", StringComparison.Ordinal))
                    {
                        var name = step.TryGetProperty("name", out var nameValue) ? nameValue.GetString() : null;
                        var id = step.TryGetProperty("id", out var idValue) ? idValue.GetString() : null;
                        var arguments = step.TryGetProperty("arguments", out var argumentsValue)
                            ? argumentsValue.GetRawText()
                            : "{}";

                        using var parsed = JsonDocument.Parse(arguments);
                        var call = AiTools.Read(name, parsed.RootElement.Clone());

                        if (call is not null)
                        {
                            steps.Add(new AiStep(CallId: id, Call: call, ArgumentsJson: arguments));
                        }

                        continue;
                    }

                    if (step.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var part in content.EnumerateArray())
                        {
                            if (part.TryGetProperty("type", out var partType)
                                && string.Equals(partType.GetString(), "text", StringComparison.Ordinal)
                                && part.TryGetProperty("text", out var partText))
                            {
                                text.Append(partText.GetString());
                            }
                        }
                    }
                }
            }
        }

        if (text.Length > 0)
        {
            steps.Insert(0, new AiStep(Text: text.ToString()));
        }

        return steps;
    }

    /// <summary>One JSON object as a node, or an empty object when it does not parse.</summary>
    private static JsonNode ParseArguments(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new JsonObject();
        }

        try
        {
            return JsonNode.Parse(json) ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject();
        }
    }
}
