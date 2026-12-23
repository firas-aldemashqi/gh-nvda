using GhNvda.Contracts.Auth;
using GhNvda.Contracts.Localization;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The sign-in screen is the one place the user consents, so the permissions it shows are checked here:
/// every scope the app asks for has a sentence of its own, the block has one line per scope, and a scope
/// nobody described is shown by its name instead of vanishing from the screen.
/// </summary>
public class ScopeTextTests
{
    [Fact]
    public void EveryRequestedScopeHasItsOwnSentence()
    {
        var undescribed = AuthScopes.PersonalAccount
            .Where(scope => string.IsNullOrWhiteSpace(ScopeText.Describe(scope))
                || string.Equals(ScopeText.Describe(scope), scope, StringComparison.Ordinal))
            .ToList();

        Assert.True(
            undescribed.Count == 0,
            "Scopes with no Arabic sentence: " + string.Join(", ", undescribed));
    }

    [Fact]
    public void TheSectionHasTheHeadingAndOneLinePerScope()
    {
        var lines = ScopeText.Section(AuthScopes.PersonalAccount)
            .Split(Environment.NewLine, StringSplitOptions.None);

        Assert.Equal(Ar.Device.Scope.Body, lines[0]);
        Assert.Equal(AuthScopes.PersonalAccount.Count + 1, lines.Length);
        Assert.DoesNotContain(lines.Skip(1), line => string.IsNullOrWhiteSpace(line));
    }

    [Fact]
    public void EverySentenceInTheSectionIsArabic()
    {
        foreach (var line in ScopeText.DescribeAll(AuthScopes.PersonalAccount))
        {
            Assert.Contains(line, character => character >= '\u0600' && character <= '\u06FF');
        }
    }

    [Fact]
    public void AScopeNobodyDescribedIsShownByItsName()
    {
        Assert.Equal("admin:enterprise", ScopeText.Describe("admin:enterprise"));
    }

    [Fact]
    public void TheOrderIsTheRequestedOrderAndARepeatIsKeptOnce()
    {
        var lines = ScopeText.DescribeAll(new[] { "repo", "user", "repo" });

        Assert.Equal(2, lines.Count);
        Assert.Equal(ScopeText.Describe("repo"), lines[0]);
        Assert.Equal(ScopeText.Describe("user"), lines[1]);
    }

    [Fact]
    public void AnEmptyListStillShowsTheHeading()
    {
        Assert.Equal(Ar.Device.Scope.Body, ScopeText.Section(Array.Empty<string>()));
    }

    [Fact]
    public void TheDemoAccountIsLabelledInArabic()
    {
        Assert.Contains(Ar.Auth.Demo.AccountLabel, character => character >= '\u0600' && character <= '\u06FF');
        Assert.DoesNotContain(Ar.Auth.Demo.AccountLabel, character => character >= 'a' && character <= 'z');
    }
}
