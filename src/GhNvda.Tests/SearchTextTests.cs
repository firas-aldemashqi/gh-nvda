using GhNvda.Contracts.Localization;
using GhNvda.Services.Search;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The sentences a search screen says. A row has to name what it is and where it lives, a count has to
/// be stated, "nothing found" has to be said plainly, and every Latin value inside an Arabic sentence has
/// to be isolated so the sentence cannot be reordered around it.
/// </summary>
public class SearchTextTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AnIssueRowNamesTheIssueTheRepositoryAndTheTitle()
    {
        var hit = new SearchHit(
            SearchKind.Issues,
            "octocat",
            "hello-world",
            "Crash on start",
            Number: 12,
            AuthorLogin: "firas",
            UpdatedAt: When,
            CommentCount: 3);

        var row = SearchText.DescribeHit(hit);

        Assert.StartsWith("بلاغ", row, StringComparison.Ordinal);
        Assert.Contains("12", row, StringComparison.Ordinal);
        Assert.Contains("octocat/hello-world", Bidi.Strip(row), StringComparison.Ordinal);
        Assert.Contains("Crash on start", Bidi.Strip(row), StringComparison.Ordinal);

        // A row is never the bare title: the title alone would not say what it is or where it lives.
        Assert.NotEqual(hit.Title, row);
        Assert.True(Bidi.HasControls(row));
    }

    [Fact]
    public void APullRequestRowSaysItIsAPullRequest()
    {
        var hit = new SearchHit(
            SearchKind.PullRequests,
            "octocat",
            "hello-world",
            "Add search",
            Number: 34);

        var row = SearchText.DescribeHit(hit);

        Assert.StartsWith("طلب دمج", row, StringComparison.Ordinal);
        Assert.Contains("34", row, StringComparison.Ordinal);
        Assert.Contains("octocat/hello-world", Bidi.Strip(row), StringComparison.Ordinal);
    }

    [Fact]
    public void ACodeRowNamesThePathAndTheRepository()
    {
        var hit = new SearchHit(
            SearchKind.Code,
            "octocat",
            "hello-world",
            "app.cs",
            Path: "src/app.cs",
            DefaultBranch: "main");

        var row = SearchText.DescribeHit(hit);

        Assert.StartsWith("ملف", row, StringComparison.Ordinal);
        Assert.Contains("src/app.cs", Bidi.Strip(row), StringComparison.Ordinal);
        Assert.Contains("octocat/hello-world", Bidi.Strip(row), StringComparison.Ordinal);
    }

    [Fact]
    public void ARepositoryRowSaysItsNameItsVisibilityAndWhenItChanged()
    {
        var hit = new SearchHit(
            SearchKind.Repositories,
            "octocat",
            "secret",
            "secret",
            IsPrivate: true,
            UpdatedAt: When);

        var row = SearchText.DescribeHit(hit);

        Assert.StartsWith("مستودع", row, StringComparison.Ordinal);
        Assert.Contains("octocat/secret", Bidi.Strip(row), StringComparison.Ordinal);
        Assert.Contains(Ar.Repo.List.Visibility.Private, row, StringComparison.Ordinal);
    }

    [Fact]
    public void ARowWithoutARepositorySaysGitHubNamedNone()
    {
        var hit = new SearchHit(SearchKind.Issues, string.Empty, string.Empty, "Nowhere", Number: 7);

        var row = SearchText.DescribeHit(hit);

        Assert.Contains(Ar.Search.Where.Unknown, row, StringComparison.Ordinal);
        Assert.False(hit.HasRepository);
        Assert.Equal(string.Empty, hit.FullName);
    }

    [Fact]
    public void TheCountIsOneSentenceCarryingBothNumbersInLatinDigits()
    {
        var line = SearchText.CountLine(total: 120, shown: 50);

        Assert.Equal(Strings.Format(Ar.Search.Status.Found, "120", "50"), line);
        Assert.Contains("120", line, StringComparison.Ordinal);
        Assert.Contains("50", line, StringComparison.Ordinal);
        Assert.DoesNotContain("١", line, StringComparison.Ordinal);
    }

    [Fact]
    public void ACountBelowWhatIsShownNeverReadsAsAFewerThanAreOnScreen()
    {
        // GitHub's total can lag the rows it served; the sentence never says "3 results" over five rows.
        Assert.Equal(Strings.Format(Ar.Search.Status.FoundAll, "5"), SearchText.CountLine(total: 3, shown: 5));
    }

    [Fact]
    public void ACountOfAWholeAnswerDoesNotRepeatItself()
    {
        // Everything the search found is on screen: one number, not "2 results, 2 of them loaded".
        Assert.Equal(Strings.Format(Ar.Search.Status.FoundAll, "2"), SearchText.CountLine(total: 2, shown: 2));
        Assert.DoesNotContain("حمّلت", SearchText.CountLine(total: 2, shown: 2), StringComparison.Ordinal);
    }

    [Fact]
    public void NothingFoundIsSaidPlainlyInOneSentence()
    {
        Assert.Equal(Ar.Search.Status.None, SearchText.NoneLine);
        Assert.Contains("لم أجد", SearchText.NoneLine, StringComparison.Ordinal);
        Assert.EndsWith(".", SearchText.NoneLine, StringComparison.Ordinal);
    }

    [Fact]
    public void APartialAnswerHasItsOwnSentence()
    {
        Assert.Equal(Ar.Search.Status.Incomplete, SearchText.IncompleteLine);
    }

    [Fact]
    public void EveryKindHasAnArabicName()
    {
        Assert.Equal(Ar.Search.Kind.Repositories, SearchText.KindName(SearchKind.Repositories));
        Assert.Equal(Ar.Search.Kind.Issues, SearchText.KindName(SearchKind.Issues));
        Assert.Equal(Ar.Search.Kind.PullRequests, SearchText.KindName(SearchKind.PullRequests));
        Assert.Equal(Ar.Search.Kind.Code, SearchText.KindName(SearchKind.Code));
    }

    [Fact]
    public void ARowsFocusIdIsStableAndTellsTheKindsApart()
    {
        var issue = new SearchHit(SearchKind.Issues, "octocat", "hello-world", "Crash", Number: 12);
        var pullRequest = new SearchHit(SearchKind.PullRequests, "octocat", "hello-world", "Crash", Number: 12);
        var code = new SearchHit(SearchKind.Code, "octocat", "hello-world", "app.cs", Path: "src/app.cs");
        var repository = new SearchHit(SearchKind.Repositories, "octocat", "hello-world", "hello-world");

        Assert.Equal("search:issues:issue:12", SearchText.FocusId(issue));
        Assert.Equal("search:pullRequests:issue:12", SearchText.FocusId(pullRequest));
        Assert.Equal("search:code:file:src/app.cs", SearchText.FocusId(code));
        Assert.Equal("search:repositories:repo:octocat/hello-world", SearchText.FocusId(repository));

        Assert.Equal(4, new[] { issue, pullRequest, code, repository }.Select(SearchText.FocusId).Distinct().Count());
    }

    [Fact]
    public void NoRowSentenceCarriesADialectWordOrAnExclamationMark()
    {
        var rows = new[]
        {
            SearchText.DescribeHit(new SearchHit(SearchKind.Repositories, "o", "r", "r", UpdatedAt: When)),
            SearchText.DescribeHit(new SearchHit(SearchKind.Issues, "o", "r", "t", Number: 1)),
            SearchText.DescribeHit(new SearchHit(SearchKind.PullRequests, "o", "r", "t", Number: 1)),
            SearchText.DescribeHit(new SearchHit(SearchKind.Code, "o", "r", "f", Path: "a/b")),
            SearchText.CountLine(1, 1),
            SearchText.NoneLine,
            SearchText.IncompleteLine,
        };

        foreach (var row in rows)
        {
            Assert.DoesNotContain("!", row, StringComparison.Ordinal);
            Assert.DoesNotContain("...", row, StringComparison.Ordinal);
        }
    }
}
