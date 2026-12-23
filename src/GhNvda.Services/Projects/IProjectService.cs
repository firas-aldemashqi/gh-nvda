using GhNvda.Contracts.Models;

namespace GhNvda.Services.Projects;

/// <summary>
/// Projects (the tables and boards GitHub calls Projects V2) of one repository, and the items they hold.
///
/// This surface is read-only in this build: reading needs <c>read:project</c>, which the app already
/// requests, while every write needs the wider <c>project</c> scope. Nothing here writes, so a screen
/// cannot offer a control that would fail for a permission the app never asked for.
///
/// It is GraphQL only: GitHub documents Projects V2 nowhere else. The classic projects REST endpoints are a
/// different, older feature and are not what a repository's Projects tab shows today.
/// https://docs.github.com/en/issues/planning-and-tracking-with-projects/automating-your-project/using-the-api-to-manage-projects
/// </summary>
public interface IProjectService
{
    /// <summary>
    /// One page of the projects linked to one repository. A repository with none answers with an empty page
    /// rather than a failure, which is the difference between "no projects" and "could not ask".
    /// </summary>
    Task<PagedResult<ProjectSummary>> GetProjectsAsync(string owner, string name, PagedRequest request, CancellationToken ct);

    /// <summary>One project by its node id, or null when it is not visible to this account.</summary>
    Task<ProjectDetail?> GetProjectAsync(string projectId, CancellationToken ct);

    /// <summary>One page of the items of one project, in the order the project's own view returns them.</summary>
    Task<PagedResult<ProjectItem>> GetItemsAsync(string projectId, PagedRequest request, CancellationToken ct);
}
