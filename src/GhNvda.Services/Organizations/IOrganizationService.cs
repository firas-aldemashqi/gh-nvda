using GhNvda.Contracts.Models;

namespace GhNvda.Services.Organizations;

/// <summary>
/// One organization the signed-in account belongs to, as the list reads it. Every field is one GitHub
/// reports on <c>GET /user/orgs</c>: the login, the description it wrote for itself, and its id.
/// https://docs.github.com/en/rest/orgs/orgs#list-organizations-for-the-authenticated-user
/// </summary>
public sealed record OrganizationSummary(
    long Id,
    string Login,
    string? Description);

/// <summary>
/// One organization as its own screen reads it: the fields <c>GET /orgs/{org}</c> documents, and nothing
/// else. The counts are the ones that endpoint reports; the app does not add a request to a second
/// endpoint to invent a member count GitHub did not send.
/// https://docs.github.com/en/rest/orgs/orgs#get-an-organization
/// </summary>
public sealed record OrganizationDetail(
    string Login,
    string? Name,
    string? Description,
    string? Blog,
    string? Location,
    int PublicRepositoryCount,
    int PublicMemberCount,
    DateTimeOffset CreatedAt,
    bool IsVerified);

/// <summary>
/// The organization surface the two organization screens read. It lives in the services layer, not in the
/// frozen contracts, for the same reason the issue and notification services do: this work package owns
/// the domain, and nothing in <c>GhNvda.Contracts</c> had to change shape to carry it.
///
/// The scope the app asks for already covers these reads: <c>read:org</c> is in
/// <see cref="GhNvda.Contracts.Auth.AuthScopes.PersonalAccount"/>, and <c>GET /user/orgs</c> answers 403
/// without it. A token that predates that scope fails with a permission error, which the screen reports
/// in Arabic instead of showing an empty list.
/// </summary>
public interface IOrganizationService
{
    /// <summary>One page of the organizations the account belongs to.</summary>
    Task<PagedResult<OrganizationSummary>> GetOrganizationsAsync(PagedRequest request, CancellationToken ct);

    /// <summary>One organization, or null when it does not exist or this account cannot see it.</summary>
    Task<OrganizationDetail?> GetOrganizationAsync(string login, CancellationToken ct);

    /// <summary>
    /// One page of an organization's repositories. GitHub reports the public ones for an account without
    /// push access to them, which is why the page also says whether the list it returned is the whole
    /// organization: the screen repeats that instead of implying it saw everything.
    /// </summary>
    Task<PagedResult<RepositorySummary>> GetRepositoriesAsync(string login, PagedRequest request, CancellationToken ct);
}
