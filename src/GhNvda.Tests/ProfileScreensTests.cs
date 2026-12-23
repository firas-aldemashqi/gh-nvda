using System.IO;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Profiles;
using GhNvda.Services.Repositories;
using GhNvda.Services.Shell;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The checks behind the profile screen. Everything the screen says is built in the services layer, so
/// it is testable here without a window: one row per fact, a missing name or bio that says so, the
/// heading that names whose profile is open, and the two repository lists. The last three tests read the
/// sources the app ships, because the two rules that matter most on this screen are structural: the
/// profile must be reachable from the places the app links to a user, and no profile file may touch the
/// token.
/// </summary>
public class ProfileScreensTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 23, 0, 30, 0, TimeSpan.FromHours(3));

    private static UserProfile Profile(string? name = "The Octocat", string? bio = "Building things.") =>
        new("octocat", name, bio, "https://github.com/octocat", 8, 1345, 9, 42, true);

    [Fact]
    public void EveryFactIsItsOwnRowAndNamesItself()
    {
        var lines = ProfileText.FactLines(Profile());

        var labels = new[]
        {
            Ar.Profile.Fact.Name,
            Ar.Profile.Fact.Login,
            Ar.Profile.Fact.Bio,
            Ar.Profile.Fact.Repos,
            Ar.Profile.Fact.Followers,
            Ar.Profile.Fact.Following,
            Ar.Profile.Fact.Starred,
        };

        Assert.Equal(labels.Length, lines.Count);

        for (var index = 0; index < labels.Length; index++)
        {
            Assert.StartsWith(labels[index] + ":", lines[index], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheRowsCarryTheValuesGitHubReported()
    {
        var lines = ProfileText.FactLines(Profile());

        Assert.Contains("The Octocat", lines[0], StringComparison.Ordinal);
        Assert.Contains("octocat", lines[1], StringComparison.Ordinal);
        Assert.Contains("Building things.", lines[2], StringComparison.Ordinal);
        Assert.Contains("8", lines[3], StringComparison.Ordinal);
        Assert.Contains("1345", lines[4], StringComparison.Ordinal);
        Assert.Contains("9", lines[5], StringComparison.Ordinal);
        Assert.Contains("42", lines[6], StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingNameAndBioSaySoInsteadOfLeavingAGap()
    {
        var lines = ProfileText.FactLines(Profile(name: null, bio: "   "));

        Assert.Contains(Ar.Profile.Fact.NameEmpty, lines[0], StringComparison.Ordinal);
        Assert.Contains(Ar.Profile.Fact.BioEmpty, lines[2], StringComparison.Ordinal);
    }

    [Fact]
    public void NoRowCarriesAnArabicIndicDigit()
    {
        var profile = Profile() with { RepositoryCount = 1234, FollowerCount = 5678, FollowingCount = 90, StarredCount = 12 };

        foreach (var line in ProfileText.FactLines(profile))
        {
            foreach (var character in line)
            {
                Assert.False(character is >= '\u0660' and <= '\u0669', "Arabic-Indic digit in: " + line);
                Assert.False(character is >= '\u06F0' and <= '\u06F9', "Arabic-Indic digit in: " + line);
            }
        }
    }

    [Fact]
    public void TheHeadingNamesTheAccountAndFallsBackToTheScreensOwnName()
    {
        Assert.Equal(Ar.Profile.View.Title, ProfileText.Heading(null));
        Assert.Equal(Ar.Profile.View.Title, ProfileText.Heading("  "));

        var named = ProfileText.Heading("octocat");

        Assert.NotEqual(Ar.Profile.View.Title, named);
        Assert.Contains("octocat", named, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTwoRepositoryListsAreNamedFromTheCatalog()
    {
        Assert.Equal(Ar.Profile.View.Scope.Owned, ProfileText.ScopeName(ProfileScope.Owned));
        Assert.Equal(Ar.Profile.View.Scope.Starred, ProfileText.ScopeName(ProfileScope.Starred));
        Assert.NotEqual(ProfileText.ScopeName(ProfileScope.Owned), ProfileText.ScopeName(ProfileScope.Starred));
    }

    [Fact]
    public void AProfileRepositoryRowKeepsTheFocusIdTheRepositoryListUses()
    {
        var repository = new RepositorySummary(99, "octocat", "hello-world", null, false, "main", "C#", 3, When);

        Assert.Equal(RepositoryText.FocusId(repository), ProfileText.RepositoryFocusId(repository));
        Assert.Equal("repo:99", ProfileText.RepositoryFocusId(repository));
        Assert.Equal("facts", ProfileText.FactsFocusId);
    }

    [Fact]
    public void TheProfileIsReachableFromTheSidebarTheFactoryAndBothPlacesThatShowAUser()
    {
        // The sidebar is built from the section table, so the question is whether that table still holds
        // the profile section, not whether a literal line survives in the shell's source.
        Assert.True(ShellSections.Knows("profile.view"), "the sidebar no longer lists the profile section");

        var factory = Source("AppSourceFull", "Shell", "ScreenFactory.cs");
        Assert.Contains("case ScreenIds.Profile:", factory, StringComparison.Ordinal);
        Assert.Contains("new ProfileView(", factory, StringComparison.Ordinal);

        Assert.Contains(
            "public const string Profile = \"profile.view\";",
            Source("AppSourceFull", "Shell", "ScreenIds.cs"),
            StringComparison.Ordinal);

        // The owner of a repository row and the author of an issue are the two users the app shows, so
        // they are the two places that link to a profile.
        Assert.Contains(
            "new ProfileParameter(login)",
            Source("AppSourceFull", "Screens", "Repositories", "RepositoriesView.xaml.cs"),
            StringComparison.Ordinal);

        Assert.Contains(
            "new ProfileParameter(login)",
            Source("AppSourceFull", "Screens", "Issues", "IssueDetailView.xaml.cs"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedProfileLoadCannotReadAsAnEmptyRepositoryList()
    {
        var screen = Source("AppSourceFull", "Screens", "Profiles", "ProfileView.xaml.cs");

        // The screen says its own sentences: the profile's loading line, its not-found line, and the
        // empty sentence for a repository list that really is empty.
        Assert.Contains("Ar.Profile.View.Loading", screen, StringComparison.Ordinal);
        Assert.Contains("Ar.Profile.View.Error.NotFound", screen, StringComparison.Ordinal);
        Assert.Contains("Ar.Empty.Profile.Repos", screen, StringComparison.Ordinal);

        // It never borrows the repository list's own empty sentence, which would read as "you have no
        // repositories" while the truth is that nothing loaded at all.
        Assert.DoesNotContain("Ar.Empty.Repos", screen, StringComparison.Ordinal);

        // A failure is announced assertively and opens the dialog, so it is never silent.
        Assert.Contains("ErrorText.Body(failure.Error)", screen, StringComparison.Ordinal);
        Assert.Contains("ErrorDialog.Show(", screen, StringComparison.Ordinal);
    }

    [Fact]
    public void NoProfileFileTouchesTheToken()
    {
        var files = new[]
        {
            Source("ServicesSource", "Profiles", "GitHubProfileService.cs"),
            Source("ServicesSource", "Profiles", "IProfileService.cs"),
            Source("ServicesSource", "Profiles", "ProfileText.cs"),
            Source("ServicesSource", "Profiles", "ProfileModels.cs"),
            Source("ServicesSource", "Profiles", "ProfileOperations.cs"),
            Source("AppSourceFull", "Screens", "Profiles", "ProfileView.xaml.cs"),
        };

        foreach (var file in files)
        {
            // The token stays on the one auth path: the profile reads through the API client, which
            // attaches it, so nothing here may name the store, the provider or the header.
            Assert.DoesNotContain("ITokenStore", file, StringComparison.Ordinal);
            Assert.DoesNotContain("IAccessTokenProvider", file, StringComparison.Ordinal);
            Assert.DoesNotContain("Authorization", file, StringComparison.Ordinal);
        }
    }

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, Path.Combine(parts)));
}
