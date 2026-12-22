using System.Text.Json.Serialization;

namespace GhNvda.Services.Api;

/// <summary>
/// The GraphQL request body: a query or mutation string, and its variables as a JSON object.
/// https://docs.github.com/en/graphql/guides/forming-calls-with-graphql#communicating-with-graphql
/// </summary>
internal sealed class GraphQlRequest
{
    public GraphQlRequest(string query, object? variables)
    {
        Query = query;
        Variables = variables;
    }

    [JsonPropertyName("query")]
    public string Query { get; }

    /// <summary>Omitted when the operation takes none; GitHub treats an explicit null as no variables.</summary>
    [JsonPropertyName("variables")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public object? Variables { get; }
}

/// <summary>
/// The GraphQL response envelope. A failure can arrive beside partial data, so the errors array is
/// checked before the data is used.
/// https://docs.github.com/en/graphql/guides/forming-calls-with-graphql
/// </summary>
internal sealed class GraphQlEnvelope<T>
{
    [JsonPropertyName("data")]
    public T? Data { get; set; }

    [JsonPropertyName("errors")]
    public List<GraphQlError>? Errors { get; set; }
}

/// <summary>
/// One entry of the GraphQL errors array. Only the two fields the app reads: GitHub does not document
/// the set of <c>type</c> values, so it is a hint and the message is the fallback.
/// </summary>
internal sealed class GraphQlError
{
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }
}
