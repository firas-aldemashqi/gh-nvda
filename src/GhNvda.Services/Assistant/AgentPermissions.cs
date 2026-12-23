using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Assistant;

/// <summary>
/// What the assistant is allowed to do. Six grants, all off by default, ordered from the most powerful
/// to the least: the order is the user's, and it is the order the permissions dialog lists them in.
/// </summary>
public enum AgentPermission
{
    /// <summary>Merge a pull request into the default branch.</summary>
    MergeDefaultBranch,

    /// <summary>Write a file straight onto the default branch.</summary>
    WriteDefaultBranch,

    /// <summary>Create a branch, commit to it, open a pull request from it.</summary>
    BranchAndCommit,

    /// <summary>Trigger a workflow run on GitHub.</summary>
    TriggerWorkflow,

    /// <summary>Comment on an issue or a pull request.</summary>
    Comment,

    /// <summary>Read repository files and workflow logs.</summary>
    ReadFiles,
}

/// <summary>
/// The six grants as one value. Everything starts off: an assistant that has been given nothing can
/// explain and answer, and nothing else. The two that always confirm are separate from the grant, so a
/// permission makes the assistant capable, never silent.
/// </summary>
public sealed record AgentPermissions(
    bool MergeDefaultBranch = false,
    bool WriteDefaultBranch = false,
    bool BranchAndCommit = false,
    bool TriggerWorkflow = false,
    bool Comment = false,
    bool ReadFiles = false)
{
    /// <summary>Nothing granted, which is where every install starts.</summary>
    public static AgentPermissions None { get; } = new();

    /// <summary>True when this permission is granted.</summary>
    public bool Grants(AgentPermission permission) => permission switch
    {
        AgentPermission.MergeDefaultBranch => MergeDefaultBranch,
        AgentPermission.WriteDefaultBranch => WriteDefaultBranch,
        AgentPermission.BranchAndCommit => BranchAndCommit,
        AgentPermission.TriggerWorkflow => TriggerWorkflow,
        AgentPermission.Comment => Comment,
        _ => ReadFiles,
    };

    /// <summary>The same permissions with one grant changed.</summary>
    public AgentPermissions With(AgentPermission permission, bool granted) => permission switch
    {
        AgentPermission.MergeDefaultBranch => this with { MergeDefaultBranch = granted },
        AgentPermission.WriteDefaultBranch => this with { WriteDefaultBranch = granted },
        AgentPermission.BranchAndCommit => this with { BranchAndCommit = granted },
        AgentPermission.TriggerWorkflow => this with { TriggerWorkflow = granted },
        AgentPermission.Comment => this with { Comment = granted },
        _ => this with { ReadFiles = granted },
    };

    /// <summary>How many permissions are granted.</summary>
    public int GrantedCount => All.Count(Grants);

    /// <summary>The six permissions, most powerful first, which is the dialog's order.</summary>
    public static IReadOnlyList<AgentPermission> All { get; } = new[]
    {
        AgentPermission.MergeDefaultBranch,
        AgentPermission.WriteDefaultBranch,
        AgentPermission.BranchAndCommit,
        AgentPermission.TriggerWorkflow,
        AgentPermission.Comment,
        AgentPermission.ReadFiles,
    };

    /// <summary>The permission's name, as the dialog's row reads it.</summary>
    public static string NameOf(AgentPermission permission) => permission switch
    {
        AgentPermission.MergeDefaultBranch => Ar.Agent.Permission.Merge.Name,
        AgentPermission.WriteDefaultBranch => Ar.Agent.Permission.WriteMain.Name,
        AgentPermission.BranchAndCommit => Ar.Agent.Permission.Branch.Name,
        AgentPermission.TriggerWorkflow => Ar.Agent.Permission.Workflow.Name,
        AgentPermission.Comment => Ar.Agent.Permission.Comment.Name,
        _ => Ar.Agent.Permission.Read.Name,
    };

    /// <summary>The one sentence that says what the permission lets the assistant do.</summary>
    public static string SentenceOf(AgentPermission permission) => permission switch
    {
        AgentPermission.MergeDefaultBranch => Ar.Agent.Permission.Merge.Sentence,
        AgentPermission.WriteDefaultBranch => Ar.Agent.Permission.WriteMain.Sentence,
        AgentPermission.BranchAndCommit => Ar.Agent.Permission.Branch.Sentence,
        AgentPermission.TriggerWorkflow => Ar.Agent.Permission.Workflow.Sentence,
        AgentPermission.Comment => Ar.Agent.Permission.Comment.Sentence,
        _ => Ar.Agent.Permission.Read.Sentence,
    };
}

/// <summary>The GitHub operations the assistant may ask for. Nothing outside this list exists.</summary>
public enum AgentToolKind
{
    /// <summary>Read one file at a branch.</summary>
    ReadFile,

    /// <summary>Write one file at a branch.</summary>
    WriteFile,

    /// <summary>Create a branch.</summary>
    CreateBranch,

    /// <summary>Commit to a branch.</summary>
    Commit,

    /// <summary>Open a pull request from a branch.</summary>
    OpenPullRequest,

    /// <summary>Comment on an issue or a pull request.</summary>
    Comment,

    /// <summary>Trigger a workflow run.</summary>
    TriggerWorkflow,

    /// <summary>Read a run's jobs and steps.</summary>
    ReadRun,

    /// <summary>Merge a pull request.</summary>
    MergePullRequest,
}

/// <summary>
/// One proposed tool call, with everything the sentence and the gate need. It is a plain value: the
/// model proposes it, the gate judges it, the user confirms it, and only then does the app act.
/// </summary>
public sealed record AgentToolCall(
    AgentToolKind Tool,
    string Repository,
    string? Branch = null,
    string? Source = null,
    string? Path = null,
    string? Method = null,
    string? Workflow = null,
    bool TargetIsDefaultBranch = false,
    int? Number = null,
    string? Content = null,
    long? RunId = null,
    string? Message = null,
    string? Title = null);

/// <summary>
/// What the gate answered. Two answers, not three: the dialog is where the user gives consent, so a
/// granted permission runs, and an ungranted one does not. There is no per-call prompt to add back.
/// </summary>
public enum AgentDecisionKind
{
    /// <summary>The permission is granted, so the call runs.</summary>
    Allowed,

    /// <summary>No grant covers this call, so it does not run.</summary>
    Refused,
}

/// <summary>One decision, with the Arabic sentence the user hears for it.</summary>
public sealed record AgentDecision(AgentDecisionKind Kind, AgentPermission Permission, string Sentence)
{
    /// <summary>True when the call may run.</summary>
    public bool Runs => Kind == AgentDecisionKind.Allowed;
}

/// <summary>
/// The one place a tool call is judged. Every provider goes through it: Copilot's hook and permission
/// handler, and the executor that carries out a call for Gemini or OpenRouter. A provider that has tools
/// of its own cannot reach past it, which is the point: the user granted permissions on a dialog that
/// names repository, branch and file actions, so no provider may reach his machine through a side door.
///
/// The rules are the user's: nothing is granted until he grants it in the dialog, and a granted
/// permission runs without a second prompt. The dialog is the consent; a prompt on top of it would be a
/// second gate the user did not ask for. What is never skipped is the record: every call that runs is
/// logged with what it did, and every call that is refused is answered with one sentence naming the
/// action it would have taken and the permission that would allow it.
/// </summary>
public static class AgentGate
{
    /// <summary>Judges one call against the current grants.</summary>
    public static AgentDecision Decide(AgentPermissions permissions, AgentToolCall call)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        ArgumentNullException.ThrowIfNull(call);

        var permission = PermissionFor(call);
        var change = AgentText.Change(call);

        return permissions.Grants(permission)
            ? new AgentDecision(AgentDecisionKind.Allowed, permission, Strings.Format(Ar.Agent.Decision.Allowed, change))
            : new AgentDecision(
                AgentDecisionKind.Refused,
                permission,
                Strings.Format(Ar.Agent.Decision.Refused, Bidi.Isolate(AgentPermissions.NameOf(permission)), change));
    }

    /// <summary>Which grant a call needs.</summary>
    public static AgentPermission PermissionFor(AgentToolCall call)
    {
        ArgumentNullException.ThrowIfNull(call);

        return call.Tool switch
        {
            AgentToolKind.MergePullRequest => AgentPermission.MergeDefaultBranch,
            AgentToolKind.WriteFile => call.TargetIsDefaultBranch ? AgentPermission.WriteDefaultBranch : AgentPermission.BranchAndCommit,
            AgentToolKind.Commit => call.TargetIsDefaultBranch ? AgentPermission.WriteDefaultBranch : AgentPermission.BranchAndCommit,
            AgentToolKind.CreateBranch or AgentToolKind.OpenPullRequest => AgentPermission.BranchAndCommit,
            AgentToolKind.TriggerWorkflow => AgentPermission.TriggerWorkflow,
            AgentToolKind.Comment => AgentPermission.Comment,
            _ => AgentPermission.ReadFiles,
        };
    }
}

/// <summary>
/// The answer for a tool that is not one of the GitHub operations: a provider's own built-in tool, such
/// as a file read or a shell command. Those are refused in this build wherever they come from, because
/// the permissions the user granted name repository, branch and file actions - not his machine. A later
/// pass that wants a local tool adds it to <see cref="AgentToolKind"/> and to the permissions, and it
/// stops being refused here.
/// </summary>
public static class BuiltInToolGate
{
    /// <summary>Always false in this build: no provider's own tool reaches the machine.</summary>
    public static bool Allows(string? toolName) => false;

    /// <summary>The one sentence a refused built-in call is answered with, and the reason in the log.</summary>
    public static string RefusalReason(string? toolName) =>
        "أداة المزوّد «" + (toolName ?? "?") + "» غير مسموحة في هذه النسخة، فلا تعمل على جهازك.";
}

/// <summary>
/// The sentences the gate and the confirmation use. Built here so the wording is testable without a
/// window, and so the same change is described the same way wherever it is shown. Every Latin value -
/// repository, branch, path, workflow, method - is isolated so it keeps its own order inside the Arabic
/// sentence, and no sentence ever carries a token or a key.
/// </summary>
public static class AgentText
{
    /// <summary>What the call will change, in the user's terms: repository, branch, file, workflow.</summary>
    public static string Change(AgentToolCall call)
    {
        ArgumentNullException.ThrowIfNull(call);

        var repository = Bidi.Isolate(call.Repository);
        var branch = Bidi.Isolate(call.Branch ?? string.Empty);
        var source = Bidi.Isolate(call.Source ?? string.Empty);
        var path = Bidi.Isolate(call.Path ?? string.Empty);
        var workflow = Bidi.Isolate(call.Workflow ?? string.Empty);
        var method = Bidi.Isolate(call.Method ?? string.Empty);

        return call.Tool switch
        {
            AgentToolKind.ReadFile => Strings.Format(Ar.Agent.Change.Read, path, repository),
            AgentToolKind.ReadRun => Strings.Format(Ar.Agent.Change.ReadRun, workflow, repository),
            AgentToolKind.WriteFile => Strings.Format(Ar.Agent.Change.WriteFile, path, branch, repository),
            AgentToolKind.CreateBranch => Strings.Format(Ar.Agent.Change.CreateBranch, branch, repository),
            AgentToolKind.Commit => Strings.Format(Ar.Agent.Change.Commit, branch, repository),
            AgentToolKind.OpenPullRequest => Strings.Format(Ar.Agent.Change.OpenPullRequest, source, branch, repository),
            AgentToolKind.Comment => Strings.Format(Ar.Agent.Change.Comment, Bidi.Isolate((call.Number ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture)), repository),
            AgentToolKind.TriggerWorkflow => Strings.Format(Ar.Agent.Change.TriggerWorkflow, workflow, branch, repository),
            _ => Strings.Format(Ar.Agent.Change.Merge, source, branch, method, repository),
        };
    }
}
