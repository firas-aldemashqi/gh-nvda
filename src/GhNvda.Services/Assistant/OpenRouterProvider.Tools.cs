using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GhNvda.Services.Assistant;

/// <summary>
/// OpenRouter's function calling, on the same chat-completions endpoint as the text path. The shape is
/// the OpenAI one OpenRouter documents at https://openrouter.ai/docs/features/tool-calling:
/// <list type="bullet">
/// <item>Declarations travel as <c>tools[]</c> of <c>{"type":"function","function":{"name","description","parameters"}}</c>.</item>
/// <item>The answer carries <c>choices[0].message.tool_calls[]</c>, each with an <c>id</c> and a
/// <c>function</c> whose <c>arguments</c> is a JSON string.</item>
/// <item>The result goes back as a <c>{"role":"tool","tool_call_id":...,"content":...}</c> message, after
/// the assistant message that asked for it.</item>
/// </list>
///
/// One round is not streamed, for the same reason as Gemini's: a call and an answer arrive together here,
/// and the screen announces an answer once rather than per token.
/// </summary>
public sealed partial class OpenRouterProvider
{
    /// <inheritdoc />
    public async IAsyncEnumerable<AiStep> StreamStepsAsync(
        AiToolRequest request,
        string? secret,
        [EnumeratorCancellation] CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var message = new HttpRequestMessage(HttpMethod.Post, ApiRoot + "chat/completions")
        {
            Content = new StringContent(BuildToolBody(request), Encoding.UTF8, "application/json"),
        };
        AddKey(message, secret);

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

    /// <summary>The request body for one tool round.</summary>
    private static string BuildToolBody(AiToolRequest request)
    {
        var messages = new JsonArray
        {
            new JsonObject { ["role"] = "system", ["content"] = request.Request.SystemInstruction },
            new JsonObject { ["role"] = "user", ["content"] = request.Request.Input },
        };

        foreach (var exchange in request.Exchanges)
        {
            messages.Add(new JsonObject
            {
                ["role"] = "assistant",
                ["content"] = null,
                ["tool_calls"] = new JsonArray(new JsonObject
                {
                    ["id"] = exchange.CallId,
                    ["type"] = "function",
                    ["function"] = new JsonObject
                    {
                        ["name"] = AiTools.NameOf(exchange.Call.Tool),
                        ["arguments"] = string.IsNullOrWhiteSpace(exchange.ArgumentsJson) ? "{}" : exchange.ArgumentsJson,
                    },
                }),
            });

            messages.Add(new JsonObject
            {
                ["role"] = "tool",
                ["tool_call_id"] = exchange.CallId,
                ["content"] = AiTools.ResultText(exchange.Result),
            });
        }

        var tools = new JsonArray();

        foreach (var tool in request.Tools)
        {
            tools.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = tool.Name,
                    ["description"] = tool.Description,
                    ["parameters"] = ParseArguments(tool.ParametersJson),
                },
            });
        }

        var payload = new JsonObject
        {
            ["model"] = request.Request.Model,
            ["messages"] = messages,
            ["tools"] = tools,
            ["stream"] = false,
            ["max_tokens"] = 2048,
        };

        return payload.ToJsonString();
    }

    /// <summary>Reads one answer: its text, and every call it asked for.</summary>
    private static List<AiStep> ParseSteps(string body)
    {
        var steps = new List<AiStep>();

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

            if (root.TryGetProperty("error", out var error))
            {
                var detail = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var text)
                    ? text.GetString()
                    : null;
                var code = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var codeValue) && codeValue.TryGetInt32(out var parsed)
                    ? (int?)parsed
                    : null;

                throw new AiProviderException(
                    code is null
                        ? new AiFailure(AiFailureKind.Unknown, null, detail)
                        : AiFailureClassifier.FromResponse(AiProviderId.OpenRouter, code.Value, detail));
            }

            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
            {
                return steps;
            }

            var choice = choices[0];

            if (choice.TryGetProperty("message", out var answer))
            {
                if (answer.TryGetProperty("content", out var textValue) && textValue.ValueKind == JsonValueKind.String)
                {
                    var text = textValue.GetString();

                    if (!string.IsNullOrEmpty(text))
                    {
                        steps.Add(new AiStep(Text: text));
                    }
                }

                if (answer.TryGetProperty("tool_calls", out var toolCalls) && toolCalls.ValueKind == JsonValueKind.Array)
                {
                    foreach (var call in toolCalls.EnumerateArray())
                    {
                        if (!call.TryGetProperty("function", out var function))
                        {
                            continue;
                        }

                        var name = function.TryGetProperty("name", out var nameValue) ? nameValue.GetString() : null;
                        var id = call.TryGetProperty("id", out var idValue) ? idValue.GetString() : null;
                        var arguments = function.TryGetProperty("arguments", out var argumentsValue)
                            ? (argumentsValue.ValueKind == JsonValueKind.String ? argumentsValue.GetString() : argumentsValue.GetRawText())
                            : "{}";

                        using var parsed = JsonDocument.Parse(string.IsNullOrWhiteSpace(arguments) ? "{}" : arguments!);
                        var value = AiTools.Read(name, parsed.RootElement.Clone());

                        if (value is not null)
                        {
                            steps.Add(new AiStep(CallId: id, Call: value, ArgumentsJson: arguments));
                        }
                    }
                }
            }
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
