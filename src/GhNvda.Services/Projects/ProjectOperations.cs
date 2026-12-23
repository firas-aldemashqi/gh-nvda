using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Projects;

/// <summary>
/// The operation ids the project screens log under. The value is what the log file stores, so it never
/// changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// </summary>
public static class ProjectOperations
{
    /// <summary>Loading the projects linked to one repository.</summary>
    public const string List = LogOperations.ProjectList;

    /// <summary>Loading one project and the page of items it holds.</summary>
    public const string Detail = LogOperations.ProjectDetail;
}
