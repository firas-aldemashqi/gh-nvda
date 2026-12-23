using System.IO;
using System.Text.RegularExpressions;
using GhNvda.Contracts.Localization;
using GhNvda.Services.Shell;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The section table, and the rule that decides which section opens.
///
/// This file exists because of a defect a screenshot found and no test did: the capture step asked for
/// thirteen sections in turn and photographed the repository list thirteen times, because the shell's own
/// load step opened the configured start section over the request. The rule that fixes it is in
/// <see cref="ShellSections.Start"/>, which is what the shell calls, and the shell's own source is checked
/// here so the call cannot be quietly removed again.
/// </summary>
public class ShellSectionsTests
{
    [Fact]
    public void ThereAreFourteenSectionsWithUniqueIds()
    {
        Assert.Equal(14, ShellSections.All.Count);
        Assert.Equal(14, ShellSections.All.Select(section => section.ScreenId).Distinct(StringComparer.Ordinal).Count());
        Assert.All(ShellSections.All, section => Assert.False(string.IsNullOrWhiteSpace(section.ScreenId)));
    }

    [Fact]
    public void ARequestedSectionWinsOverTheConfiguredStartSection()
    {
        // The defect, exactly: the setting said the repository list, the request said something else, and
        // the window showed the repository list.
        foreach (var section in ShellSections.All)
        {
            var opened = ShellSections.Start(section.ScreenId, "repositories.list");
            Assert.Equal(section.ScreenId, opened.ScreenId);
        }
    }

    [Fact]
    public void WithoutARequestTheConfiguredSectionOpensAndThenTheFirst()
    {
        Assert.Equal("issues.list", ShellSections.Start(null, "issues.list").ScreenId);
        Assert.Equal("repositories.list", ShellSections.Start(null, null).ScreenId);
        Assert.Equal("repositories.list", ShellSections.Start("not.a.section", "also.not").ScreenId);
    }

    [Fact]
    public void ASectionThatBelongsToARepositoryCannotOpenWithoutOne()
    {
        foreach (var section in ShellSections.All)
        {
            Assert.True(ShellSections.CanOpen(section.ScreenId, hasRepository: true), section.ScreenId);
            Assert.Equal(!section.NeedsRepository, ShellSections.CanOpen(section.ScreenId, hasRepository: false));
        }

        Assert.False(ShellSections.CanOpen("not.a.section", hasRepository: true));
    }

    [Fact]
    public void EverySectionTitleIsInTheCatalog()
    {
        foreach (var section in ShellSections.All)
        {
            Assert.True(ArKeys.Map.ContainsKey(section.TitleKey), section.TitleKey + " is not in the catalog");
        }
    }

    [Fact]
    public void TheCaptureStepPhotographsTheSectionsThisShellHas()
    {
        // The step and the shell must name the same fourteen ids: a renamed section would otherwise
        // photograph whatever happened to be on screen and report success, which is what went wrong.
        var script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PackagingSource", "capture-screenshots.ps1"));
        var named = Regex.Matches(script, @"@\('([a-z]+\.[a-z.]+)',")
            .Select(match => match.Groups[1].Value)
            .ToList();

        Assert.NotEmpty(named);
        Assert.Equal(
            ShellSections.All.Select(section => section.ScreenId).OrderBy(id => id, StringComparer.Ordinal),
            named.OrderBy(id => id, StringComparer.Ordinal));
    }

    [Fact]
    public void TheShellOpensTheRequestedSectionThroughTheRule()
    {
        var shell = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSourceFull", "Shell", "ShellView.xaml.cs"));

        // The sidebar comes from the table, and the start section is decided by the rule, with the request
        // first. If either line goes away, this test goes red rather than a screenshot coming out blank.
        Assert.Contains("ShellSections.All", shell, StringComparison.Ordinal);
        Assert.Contains("ShellSections.Start(_requestedSection, _services.Settings.StartSection)", shell, StringComparison.Ordinal);
        Assert.Contains("ShellSections.CanOpen(screenId, _currentRepository is not null)", shell, StringComparison.Ordinal);
    }
}
