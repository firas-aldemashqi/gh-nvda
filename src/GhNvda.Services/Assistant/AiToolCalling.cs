using System.Text.Json;
using System.Text.Json.Nodes;

namespace GhNvda.Services.Assistant;

/// <summary>
/// One function the model is told about: the name it must use, one sentence saying what the function
/// does, and the JSON schema of its arguments. The declarations are the app's, not the model's: nothing
/// outside this list can be asked for, and every call is still judged by <see cref="AgentGate"/>.
/// </summary>
public sealed record AiToolDeclaration(string Name, string Description, string ParametersJson);

/// <summary>
/// One step a provider produced: text, a call it wants run, or both. <see cref="CallId"/> is the
/// provider's own id for the call, which is what the result is sent back against.
/// </summary>
public sealed record AiStep(string? Text = null, string? CallId = null, AgentToolCall? Call = null, string? ArgumentsJson = null);

/// <summary>One call and what came of it, kept so the next round can show the model the answer.</summary>
public sealed record AiToolExchange(string CallId, AgentToolCall Call, AgentToolResult Result, string? ArgumentsJson = null);

/// <summary>One request with the declarations and the exchanges already answered this turn.</summary>
public sealed record AiToolRequest(
    AiRequest Request,
    IReadOnlyList<AiToolDeclaration> Tools,
    IReadOnlyList<AiToolExchange> Exchanges);

/// <summary>
/// A provider that can ask for a tool. A provider without it answers in text only, which is what
/// Copilot does: its own first-party tools stay refused, so it never reaches this surface.
/// </summary>
public interface IAiToolProvider
{
    /// <summary>Streams one round: the text it produced and the calls it wants run.</summary>
    IAsyncEnumerable<AiStep> StreamStepsAsync(AiToolRequest request, string? secret, CancellationToken ct);
}

/// <summary>
/// The eight GitHub actions the model may ask for, and the one place their arguments are read.
///
/// Five of them the app can carry out today; the other three - creating a branch, opening a pull request
/// and triggering a workflow - are declared as well, because the user asked for them by name and the
/// honest answer to a request the app cannot carry is a sentence saying so, not silence. The runner
/// gives that sentence, and nothing here pretends the action happened.
/// </summary>
public static class AiTools
{
    /// <summary>How many tool rounds one message may take before the loop stops.</summary>
    public const int MaxRounds = 4;

    /// <summary>The declarations, in the order the model reads them.</summary>
    public static IReadOnlyList<AiToolDeclaration> Declarations { get; } = new[]
    {
        Declare("read_file", "Reads one file of a repository at a branch.", new Dictionary<string, string>
        {
            ["repository"] = "owner/name",
            ["branch"] = "branch name, for example main",
            ["path"] = "path of the file inside the repository",
        }, "repository", "path"),
        Declare("write_file", "Replaces the whole text of one existing file and commits it to a branch.", new Dictionary<string, string>
        {
            ["repository"] = "owner/name",
            ["branch"] = "branch to commit to",
            ["path"] = "path of the existing file",
            ["content"] = "the file's complete new text",
            ["message"] = "commit message",
        }, "repository", "branch", "path", "content"),
        Declare("create_branch", "Creates a branch from another branch's current commit.", new Dictionary<string, string>
        {
            ["repository"] = "owner/name",
            ["branch"] = "the new branch's name",
            ["source"] = "the branch it starts from",
        }, "repository", "branch", "source"),
        Declare("open_pull_request", "Opens a pull request from one branch into another, as a draft unless method is ready.", new Dictionary<string, string>
        {
            ["repository"] = "owner/name",
            ["source"] = "the branch with the changes",
            ["branch"] = "the branch to merge into",
            ["title"] = "the pull request's title",
            ["body"] = "the pull request's description",
            ["method"] = "draft, or ready to notify reviewers",
        }, "repository", "source", "branch", "title"),
        Declare("comment", "Adds a comment to an issue or a pull request.", new Dictionary<string, string>
        {
            ["repository"] = "owner/name",
            ["number"] = "issue or pull request number",
            ["content"] = "the comment's text",
        }, "repository", "number", "content"),
        Declare("read_run", "Reads one workflow run with its status and conclusion.", new Dictionary<string, string>
        {
            ["repository"] = "owner/name",
            ["run_id"] = "the run's number",
        }, "repository", "run_id"),
        Declare("trigger_workflow", "Starts a workflow run on a branch; the workflow must declare workflow_dispatch.", new Dictionary<string, string>
        {
            ["repository"] = "owner/name",
            ["workflow"] = "the workflow's file name",
            ["branch"] = "the branch to run on",
        }, "repository", "workflow", "branch"),
        Declare("merge_pull_request", "Merges a pull request into its target branch.", new Dictionary<string, string>
        {
            ["repository"] = "owner/name",
            ["number"] = "pull request number",
            ["source"] = "the branch being merged",
            ["branch"] = "the branch it merges into",
            ["method"] = "merge, squash or rebase",
        }, "repository", "number"),
    };

    /// <summary>The declaration for one name, or null when the model made the name up.</summary>
    public static AiToolDeclaration? Find(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : Declarations.FirstOrDefault(tool => string.Equals(tool.Name, name, StringComparison.Ordinal));

    /// <summary>
    /// Reads one call's arguments into the value the gate and the runner use. A name this build does not
    /// declare comes back as null, which the loop answers with a refusal instead of a guess.
    /// </summary>
    public static AgentToolCall? Read(string? name, JsonElement arguments)
    {
        var declaration = Find(name);

        if (declaration is null)
        {
            return null;
        }

        var tool = name switch
        {
            "read_file" => AgentToolKind.ReadFile,
            "write_file" => AgentToolKind.WriteFile,
            "create_branch" => AgentToolKind.CreateBranch,
            "open_pull_request" => AgentToolKind.OpenPullRequest,
            "comment" => AgentToolKind.Comment,
            "read_run" => AgentToolKind.ReadRun,
            "trigger_workflow" => AgentToolKind.TriggerWorkflow,
            _ => AgentToolKind.MergePullRequest,
        };

        var method = Text(arguments, "method");

        return new AgentToolCall(
            tool,
            Text(arguments, "repository") ?? string.Empty,
            Branch: Text(arguments, "branch"),
            Source: Text(arguments, "source"),
            Path: Text(arguments, "path"),
            Method: method,
            Workflow: Text(arguments, "workflow"),
            TargetIsDefaultBranch: tool is AgentToolKind.WriteFile or AgentToolKind.TriggerWorkflow,
            Number: Number(arguments, "number"),
            Content: Text(arguments, "content"),
            RunId: Number(arguments, "run_id"),
            Message: Text(arguments, "message"),
            Title: Text(arguments, "title"));
    }

    /// <summary>The declaration's name for one action, which is what a provider sends back with a result.</summary>
    public static string NameOf(AgentToolKind tool) => tool switch
    {
        AgentToolKind.ReadFile => "read_file",
        AgentToolKind.WriteFile => "write_file",
        AgentToolKind.CreateBranch => "create_branch",
        AgentToolKind.OpenPullRequest => "open_pull_request",
        AgentToolKind.Comment => "comment",
        AgentToolKind.ReadRun => "read_run",
        AgentToolKind.TriggerWorkflow => "trigger_workflow",
        _ => "merge_pull_request",
    };

    /// <summary>What one result says back to the model: the sentence, then any text the call returned.</summary>
    public static string ResultText(AgentToolResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return string.IsNullOrWhiteSpace(result.Text) ? result.Sentence : result.Sentence + "\n" + result.Text;
    }

    private static AiToolDeclaration Declare(string name, string description, Dictionary<string, string> properties, params string[] required)
    {
        var fields = new JsonObject();

        foreach (var (key, value) in properties)
        {
            fields[key] = new JsonObject
            {
                ["type"] = key is "number" or "run_id" ? "integer" : "string",
                ["description"] = value,
            };
        }

        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = fields,
            ["required"] = new JsonArray(required.Select(field => (JsonNode)JsonValue.Create(field)!).ToArray()),
        };

        return new AiToolDeclaration(name, description, schema.ToJsonString());
    }

    private static string? Text(JsonElement arguments, string name)
    {
        if (arguments.ValueKind != JsonValueKind.Object || !arguments.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.ToString(),
            _ => null,
        };
    }

    private static int? Number(JsonElement arguments, string name)
    {
        if (arguments.ValueKind != JsonValueKind.Object || !arguments.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt32(out var number) ? number : null,
            JsonValueKind.String => int.TryParse(value.GetString(), System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? parsed : null,
            _ => null,
        };
    }
}
