using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Organizations;

/// <summary>
/// The operation ids the organization screens log under. The value is what the log file stores, so it
/// never changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// </summary>
public static class OrganizationOperations
{
    /// <summary>Loading the organizations the account belongs to.</summary>
    public const string List = LogOperations.OrganizationList;

    /// <summary>Loading one organization.</summary>
    public const string Detail = LogOperations.OrganizationDetail;
}
