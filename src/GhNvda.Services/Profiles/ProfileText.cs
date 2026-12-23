using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Repositories;

namespace GhNvda.Services.Profiles;

/// <summary>
/// Every Arabic sentence the profile screen shows, built here rather than in the screen, so the wording
/// can be tested without a window and the heading, the fact rows and the announcements cannot drift
/// apart.
///
/// One fact per row is the shape this screen was asked for: a reader arrows down a list and hears one
/// fact at a time, instead of entering a block of labels and having to find the value inside each line.
/// Each row is the catalog's "{0}: {1}" line with the fact's own label, so the row reads as a fact and
/// not as decoration.
/// </summary>
public static class ProfileText
{
    /// <summary>The element id the facts list is restored to. The rows have no ids of their own.</summary>
    public const string FactsFocusId = "facts";

    /// <summary>
    /// The heading of the screen. Without a login it is the screen's own name, which is what the sidebar
    /// opens; with one it names the account, so a reader who arrived from an issue knows whose profile
    /// this is before reading a single fact.
    /// </summary>
    public static string Heading(string? login) =>
        string.IsNullOrWhiteSpace(login)
            ? Ar.Profile.View.Title
            : Strings.Format(Ar.Profile.View.TitleOf, Bidi.Isolate(login));

    /// <summary>
    /// The profile as one row per fact: the name, the login, the bio and the four counts, in that order.
    /// A missing name or bio is a row of its own that says so, so the list never has a silent gap.
    /// </summary>
    public static IReadOnlyList<string> FactLines(UserProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return new List<string>
        {
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Profile.Fact.Name,
                profile.HasName ? profile.Name! : Ar.Profile.Fact.NameEmpty),
            Strings.Format(Ar.Common.Label.Line, Ar.Profile.Fact.Login, Bidi.Isolate(profile.Login)),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Profile.Fact.Bio,
                profile.HasBio ? profile.Bio! : Ar.Profile.Fact.BioEmpty),
            CountLine(Ar.Profile.Fact.Repos, profile.RepositoryCount),
            CountLine(Ar.Profile.Fact.Followers, profile.FollowerCount),
            CountLine(Ar.Profile.Fact.Following, profile.FollowingCount),
            CountLine(Ar.Profile.Fact.Starred, profile.StarredCount),
        };
    }

    /// <summary>The Arabic name of one repository list, which is also the name of its radio button.</summary>
    public static string ScopeName(ProfileScope scope) => scope switch
    {
        ProfileScope.Starred => Ar.Profile.View.Scope.Starred,
        _ => Ar.Profile.View.Scope.Owned,
    };

    /// <summary>The element id a screen restores focus to for one repository row of a profile.</summary>
    public static string RepositoryFocusId(RepositorySummary repository) => RepositoryText.FocusId(repository);

    /// <summary>
    /// One count as its own row. The number is isolated because it is a Latin run inside an Arabic
    /// sentence, and it goes through <see cref="NumberText"/> so no Arabic-Indic digit can appear.
    /// </summary>
    private static string CountLine(string label, int count) =>
        Strings.Format(Ar.Common.Label.Line, label, Bidi.IsolateNumber(NumberText.Format(count)));
}
