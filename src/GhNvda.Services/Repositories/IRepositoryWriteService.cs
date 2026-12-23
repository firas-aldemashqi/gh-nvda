using GhNvda.Contracts.Models;

namespace GhNvda.Services.Repositories;

/// <summary>
/// What the new-repository form sends: a name, a description a reader will see under it, and whether it
/// starts private. The visibility is a bool rather than a word because a new repository has exactly two
/// states, and the form says which one in Arabic.
/// </summary>
public sealed record NewRepositoryDraft(string Name, string Description, bool IsPrivate);

/// <summary>
/// The three facts the settings screen can change: the description, the visibility and the topics.
/// Everything else a repository carries is set on GitHub, and offering half of it here would be a form
/// that looks complete and is not.
/// </summary>
public sealed record RepositorySettingsChange(string Description, bool IsPrivate, IReadOnlyList<string> Topics);

/// <summary>
/// One collaborator of a repository: the account, and the permission it holds as GitHub names it.
/// The name is GitHub's own value and stays Latin, because it is data the account holds, not a word this
/// app invented; <see cref="RepositoryWriteText.PermissionLabel"/> turns the ones the app knows into
/// Arabic and says so when it meets one it does not.
/// </summary>
public sealed record CollaboratorInfo(string Login, string Permission);

/// <summary>
/// The write side of the repository surface: creating a repository, forking one, changing its settings,
/// and managing who collaborates on it. It lives beside <see cref="GhNvda.Contracts.Abstractions.IRepositoryService"/>
/// in the services layer, because that interface is frozen and a write is not a read: a screen that only
/// lists repositories must not be able to change one.
///
/// Every member answers with what GitHub reports back, not with what was asked for.
/// </summary>
public interface IRepositoryWriteService
{
    /// <summary>
    /// Creates one repository in the signed-in account. A name the account already uses is a
    /// <see cref="GitHubErrorKind.Validation"/> failure from GitHub, which the screen shows in Arabic
    /// rather than pre-empting with a rule of its own.
    /// </summary>
    Task<RepositorySummary> CreateAsync(NewRepositoryDraft draft, CancellationToken ct);

    /// <summary>
    /// Forks one repository into the signed-in account, with a new name when one is given. GitHub answers
    /// 202 and finishes the fork in the background, so the fork exists before its git objects are all
    /// there; the screen says so instead of letting a reader believe it is broken.
    /// </summary>
    Task<RepositorySummary> ForkAsync(string owner, string name, string? forkName, CancellationToken ct);

    /// <summary>
    /// Writes the description and the visibility, then replaces the topic list. Two calls, in this order:
    /// a description that did not save should stop the topics from being written, and the topics call
    /// replaces the whole list rather than adding to it.
    /// </summary>
    Task<RepositorySummary> UpdateSettingsAsync(string owner, string name, RepositorySettingsChange change, CancellationToken ct);

    /// <summary>The topics of one repository, as GitHub holds them now.</summary>
    Task<IReadOnlyList<string>> GetTopicsAsync(string owner, string name, CancellationToken ct);

    /// <summary>
    /// Everyone with access to one repository and the permission each holds. A repository the account
    /// cannot administer answers with a permission failure, which is a state the screen names.
    /// </summary>
    Task<IReadOnlyList<CollaboratorInfo>> GetCollaboratorsAsync(string owner, string name, CancellationToken ct);

    /// <summary>
    /// Adds one account as a collaborator, or changes the permission of one already there: GitHub uses
    /// the same call for both, and the invitee has to accept before the access is real.
    /// </summary>
    Task SetCollaboratorAsync(string owner, string name, string login, string permission, CancellationToken ct);

    /// <summary>Removes one collaborator from one repository.</summary>
    Task RemoveCollaboratorAsync(string owner, string name, string login, CancellationToken ct);
}

/// <summary>
/// The permission values GitHub accepts on a repository collaborator, and the one place that turns the
/// role GitHub reports back into one of them. The five are the documented set; an organization can also
/// define a custom role, which this app does not offer to set and reports as unknown rather than
/// guessing.
/// https://docs.github.com/en/rest/collaborators/collaborators#add-a-repository-collaborator
/// </summary>
public static class RepositoryPermissions
{
    /// <summary>Read only.</summary>
    public const string Pull = "pull";

    /// <summary>Read, plus managing issues and pull requests without writing code.</summary>
    public const string Triage = "triage";

    /// <summary>Read and write.</summary>
    public const string Push = "push";

    /// <summary>Write, plus managing the repository without access to sensitive settings.</summary>
    public const string Maintain = "maintain";

    /// <summary>Full access, including settings and collaborators.</summary>
    public const string Admin = "admin";

    /// <summary>The five the app offers, weakest first, in the order a form lists them.</summary>
    public static IReadOnlyList<string> All { get; } = new[] { Pull, Triage, Push, Maintain, Admin };

    /// <summary>True when the value is one of the five the app offers.</summary>
    public static bool IsKnown(string? permission) =>
        permission is not null && All.Contains(permission, StringComparer.Ordinal);

    /// <summary>
    /// One of the five, from the role GitHub reports for a collaborator. GitHub answers a role name such
    /// as <c>admin</c>, <c>write</c> or <c>read</c>; the last two are the same access the permission
    /// values call <c>push</c> and <c>pull</c>. An organization can also define a custom role, which is
    /// not one of the five and comes back as the empty string here: the caller then falls back to the
    /// permission flags GitHub sends beside the role, and only if those say nothing either does the
    /// screen call the permission unknown. A Latin role name never reaches the screen.
    /// </summary>
    public static string FromRole(string? roleName)
    {
        if (string.IsNullOrWhiteSpace(roleName))
        {
            return string.Empty;
        }

        return roleName.Trim().ToLowerInvariant() switch
        {
            "admin" => Admin,
            "maintain" => Maintain,
            "push" or "write" => Push,
            "triage" => Triage,
            "pull" or "read" => Pull,
            _ => string.Empty,
        };
    }
}
