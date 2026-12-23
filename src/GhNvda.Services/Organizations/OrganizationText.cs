using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Organizations;

/// <summary>
/// Every Arabic sentence the organization screens show, built in one place so it can be tested without a
/// window and so the list, the organization's own screen and its repository list never word the same fact
/// differently. A Latin login or address inside an Arabic sentence is isolated, so its own order holds.
/// </summary>
public static class OrganizationText
{
    /// <summary>The accessible name of one organization row: its login and what it says about itself.</summary>
    public static string DescribeRow(OrganizationSummary organization)
    {
        ArgumentNullException.ThrowIfNull(organization);

        return Strings.Format(
            Ar.Org.List.Item.A11y,
            Bidi.Isolate(organization.Login),
            string.IsNullOrWhiteSpace(organization.Description)
                ? Ar.Org.NoDescription
                : Bidi.Isolate(organization.Description!));
    }

    /// <summary>The element id a screen restores focus to for this organization.</summary>
    public static string FocusId(OrganizationSummary organization)
    {
        ArgumentNullException.ThrowIfNull(organization);

        return "org:" + NumberText.Format(organization.Id);
    }

    /// <summary>The heading of one organization's screen.</summary>
    public static string Heading(string login) => Strings.Format(Ar.Org.Detail.Heading, Bidi.Isolate(login));

    /// <summary>
    /// The facts of one organization, one labelled line each, so a reader can step through them. A field
    /// GitHub did not send says so instead of leaving a blank that looks like an empty value.
    /// </summary>
    public static IReadOnlyList<string> DetailLines(OrganizationDetail organization)
    {
        ArgumentNullException.ThrowIfNull(organization);

        return new[]
        {
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Org.Detail.Name,
                string.IsNullOrWhiteSpace(organization.Name) ? Ar.Org.Unknown : Bidi.Isolate(organization.Name!)),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Org.Detail.Description,
                string.IsNullOrWhiteSpace(organization.Description) ? Ar.Org.NoDescription : Bidi.Isolate(organization.Description!)),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Org.Detail.Blog,
                string.IsNullOrWhiteSpace(organization.Blog) ? Ar.Org.Unknown : Bidi.Isolate(organization.Blog!)),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Org.Detail.Location,
                string.IsNullOrWhiteSpace(organization.Location) ? Ar.Org.Unknown : Bidi.Isolate(organization.Location!)),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Org.Detail.RepositoryCount,
                NumberText.Format(organization.PublicRepositoryCount)),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Org.Detail.MemberCount,
                NumberText.Format(organization.PublicMemberCount)),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Org.Detail.Created,
                Bidi.Isolate(DateText.FormatDate(organization.CreatedAt))),
            organization.IsVerified ? Ar.Org.Detail.Verified : Ar.Org.Detail.NotVerified,
        };
    }

    /// <summary>The line that names how many organizations were loaded.</summary>
    public static string Loaded(int count) => Strings.Format(Ar.Org.List.Loaded, NumberText.Format(count));

    /// <summary>The line that names how many repositories of an organization were loaded.</summary>
    public static string RepositoriesLoaded(int count) => Strings.Format(Ar.Org.Detail.RepositoriesLoaded, NumberText.Format(count));
}
