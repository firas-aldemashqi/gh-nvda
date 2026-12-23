using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Repositories;

/// <summary>
/// The operation ids the repository write screens log under. The value is what the log file stores, so it
/// never changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// The ids themselves are the contracts' constants, so a log entry written by a screen and one written by
/// the shell cannot name the same operation two different ways.
/// </summary>
public static class RepositoryOperations
{
    /// <summary>Creating one repository in the signed-in account.</summary>
    public const string Create = LogOperations.RepositoryCreate;

    /// <summary>Forking one repository into the signed-in account.</summary>
    public const string Fork = LogOperations.RepositoryFork;

    /// <summary>Writing a repository's description, visibility and topics.</summary>
    public const string Settings = LogOperations.RepositorySettings;

    /// <summary>Reading or changing who collaborates on a repository.</summary>
    public const string Collaborators = LogOperations.RepositoryCollaborators;
}
