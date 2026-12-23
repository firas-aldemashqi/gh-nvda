using System.Net;
using System.Text;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Releases;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The sentences the release screens say, built and checked without a window: the two-line row, the
/// state in words, the tag row, the file row, the sizes, and the four things a download says when it
/// starts, moves, finishes or fails. Everything a reader hears on those screens is asserted here,
/// because a WPF window cannot be opened on this machine.
/// </summary>
public class ReleaseTextTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 20, 19, 40, 0, TimeSpan.FromHours(3));

    private static ReleaseAsset Asset(string name = "GhNvda-Setup-1.2.0-win-x64.exe", long size = 105906176, int downloads = 12) =>
        new(name, size, downloads, "https://api.github.com/repos/o/r/releases/assets/1");

    private static ReleaseInfo Release(
        string tag = "v1.2.0",
        string? name = "1.2.0",
        bool draft = false,
        bool prerelease = false,
        bool latest = true,
        DateTimeOffset? published = null,
        IReadOnlyList<ReleaseAsset>? assets = null,
        int assetCount = 1) =>
        new(
            tag,
            name,
            draft,
            prerelease,
            latest,
            published ?? When,
            When.AddDays(-1),
            "octocat",
            "Notes for this release.",
            assets ?? new[] { Asset() },
            assetCount);

    [Fact]
    public void AReleaseRowIsTwoLinesWithTheTitleFirst()
    {
        var lines = ReleaseText.DescribeRow(Release()).Split(Environment.NewLine);

        Assert.Equal(2, lines.Length);
        Assert.Contains("1.2.0", lines[0], StringComparison.Ordinal);
        Assert.Contains("v1.2.0", lines[0], StringComparison.Ordinal);
        Assert.DoesNotContain("2026", lines[0], StringComparison.Ordinal);
        Assert.Contains("2026", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void AReleaseRowCarriesTheDateTheFileCountAndTheState()
    {
        var text = ReleaseText.DescribeRow(Release());

        Assert.Contains(Ar.Release.List.Latest, text, StringComparison.Ordinal);
        Assert.Contains("1", text, StringComparison.Ordinal);
        Assert.Contains("2026", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AReleaseWithNoNameIsNamedByItsTag()
    {
        var text = ReleaseText.TitleLine(Release(name: null));

        Assert.Equal(Strings.Format(Ar.Release.List.Item.TitleNoName, Bidi.Isolate("v1.2.0")), text);
    }

    [Fact]
    public void ADraftSaysItIsADraftAndThatItIsNotPublished()
    {
        var draft = Release(draft: true, latest: false) with { PublishedAt = null };

        var text = ReleaseText.DescribeRow(draft);

        Assert.Contains(Ar.Release.List.Draft, text, StringComparison.Ordinal);
        Assert.Contains(Ar.Release.List.NotPublished, text, StringComparison.Ordinal);
        Assert.DoesNotContain(Ar.Release.List.Latest, text, StringComparison.Ordinal);
    }

    [Fact]
    public void APreReleaseSaysSoAndAPlainReleaseSaysItIsPublished()
    {
        Assert.Contains(
            Ar.Release.List.PreRelease,
            ReleaseText.DescribeRow(Release(prerelease: true, latest: false)),
            StringComparison.Ordinal);

        Assert.Contains(
            Ar.Release.List.State.Published,
            ReleaseText.DescribeRow(Release(latest: false)),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AReleaseThatIsBothADraftAndAPreReleaseSaysBothWords()
    {
        var words = ReleaseText.StateWords(Release(draft: true, prerelease: true, latest: false));

        Assert.Contains(Ar.Release.List.Draft, words);
        Assert.Contains(Ar.Release.List.PreRelease, words);
        Assert.DoesNotContain(Ar.Release.List.State.Published, words);
    }

    [Fact]
    public void ATagRowSaysTheTagItsDateAndThatItCarriesNoRelease()
    {
        var tag = new TagInfo("v0.9.0", "abc123", When);

        var lines = ReleaseText.DescribeTagRow(tag).Split(Environment.NewLine);

        Assert.Equal(2, lines.Length);
        Assert.Contains("v0.9.0", lines[0], StringComparison.Ordinal);
        Assert.Contains("2026", lines[0], StringComparison.Ordinal);
        Assert.Equal(Ar.Release.List.TagNoRelease, lines[1]);
    }

    [Fact]
    public void ATagWithNoCommitDateSaysTheDateIsUnknown()
    {
        var text = ReleaseText.TagTitleLine(new TagInfo("v0.9.0", null, null));

        Assert.Contains(Ar.Release.List.TagUnknownDate, text, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileRowCarriesItsNameItsSizeAndHowOftenItWasDownloaded()
    {
        var lines = ReleaseText.DescribeAsset(Asset()).Split(Environment.NewLine);

        Assert.Equal(2, lines.Length);
        Assert.Contains("GhNvda-Setup-1.2.0-win-x64.exe", lines[0], StringComparison.Ordinal);
        Assert.Contains("101", lines[0], StringComparison.Ordinal);
        Assert.Contains("12", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void EverySentenceTheReleaseScreensBuildCarriesNoArabicIndicDigit()
    {
        var sentences = new[]
        {
            ReleaseText.DescribeRow(Release()),
            ReleaseText.DescribeTagRow(new TagInfo("v0.9.0", "abc", When)),
            ReleaseText.DescribeAsset(Asset()),
            ReleaseText.DownloadProgress(52428800, 105906176, 49),
            ReleaseText.DownloadFinished("setup.exe", @"C:\Users\firas\Downloads\GhNvda\o-r\setup.exe"),
            ReleaseText.DownloadStarted("setup.exe"),
        };

        foreach (var sentence in sentences)
        {
            foreach (var character in sentence)
            {
                Assert.False(character is >= '\u0660' and <= '\u0669', "Arabic-Indic digit in: " + sentence);
                Assert.False(character is >= '\u06F0' and <= '\u06F9', "Arabic-Indic digit in: " + sentence);
            }
        }
    }

    [Fact]
    public void TheDetailBlockHasOneLinePerFact()
    {
        var lines = ReleaseText.DetailLines(Release());

        Assert.Contains(lines, line => line.Contains("v1.2.0", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("octocat", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(Ar.Release.List.Latest, StringComparison.Ordinal));
        Assert.All(lines, line => Assert.False(string.IsNullOrWhiteSpace(line)));
    }

    [Fact]
    public void AProgressLineCarriesTheBytesSoFarTheTotalAndThePercentage()
    {
        var line = ReleaseText.DownloadProgress(52428800, 105906176, 49);

        Assert.Contains("49", line, StringComparison.Ordinal);
        Assert.Contains("50", line, StringComparison.Ordinal);
        Assert.Contains("101", line, StringComparison.Ordinal);
    }

    [Fact]
    public void AFinishedDownloadSaysTheFileNameAndTheFullPathItWasSavedTo()
    {
        const string path = @"C:\Users\firas\Downloads\GhNvda\o-r\setup.exe";

        var line = ReleaseText.DownloadFinished("setup.exe", path);

        Assert.Contains("setup.exe", line, StringComparison.Ordinal);
        Assert.Contains(path, line, StringComparison.Ordinal);
        Assert.Contains(Environment.NewLine, line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(512, "512")]
    [InlineData(1024, "1")]
    [InlineData(1536, "1.5")]
    [InlineData(105906176, "101")]
    [InlineData(1610612736, "1.5")]
    public void ASizeIsWrittenInTheLargestUnitThatKeepsItAboveOne(long bytes, string expected)
    {
        Assert.Contains(expected, SizeText.Format(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void EverySizeCarriesItsUnitInFull()
    {
        Assert.Equal(Strings.Format(Ar.Progress.Unit.Byte, "512"), SizeText.Format(512));
        Assert.Equal(Strings.Format(Ar.Progress.Unit.Kilobyte, "1"), SizeText.Format(1024));
        Assert.Equal(Strings.Format(Ar.Progress.Unit.Megabyte, "101"), SizeText.Format(105906176));
        Assert.Equal(Strings.Format(Ar.Progress.Unit.Gigabyte, "1.5"), SizeText.Format(1610612736));
    }

    [Fact]
    public void ANegativeSizeIsReportedAsZeroRatherThanAsAMinusSign()
    {
        Assert.Equal(Strings.Format(Ar.Progress.Unit.Byte, "0"), SizeText.Format(-1));
    }

    [Fact]
    public void TheFailureSentenceADownloadShowsIsModernStandardArabic()
    {
        // The four kinds a download can really end in, driven with a developer detail that must not
        // reach the sentence. The dialect words below are the ones the app's own copy rules forbid; a
        // sentence that carries one of them is a defect on a screen that is read aloud.
        var dialect = new[] { "تانية", "هلق", "بدك", "كتير", "منيح", "شو ", "هيك", "هاد " };

        foreach (var kind in new[]
        {
            GitHubErrorKind.Auth,
            GitHubErrorKind.Permission,
            GitHubErrorKind.NotFound,
            GitHubErrorKind.Network,
            GitHubErrorKind.RateLimit,
            GitHubErrorKind.Validation,
            GitHubErrorKind.Unknown,
        })
        {
            var sentence = ErrorText.Body(new GitHubError(kind, ReleaseOperations.Download, 500, "req-1", "English detail."));

            Assert.False(string.IsNullOrWhiteSpace(sentence), kind + " has no sentence");

            foreach (var word in dialect)
            {
                Assert.DoesNotContain(word, sentence, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void AFailedDownloadNamesTheFileItCouldNotBring()
    {
        var sentence = ReleaseText.DownloadFailed("setup.exe");

        Assert.Contains("setup.exe", sentence, StringComparison.Ordinal);
        Assert.Equal(Strings.Format(Ar.A11y.Announce.DownloadFailed, Bidi.Isolate("setup.exe")), sentence);
    }

    [Fact]
    public void EveryFocusIdIsDistinctPerKindSoABackStepLandsOnTheRightRow()
    {
        Assert.NotEqual(ReleaseText.FocusId("v1.0.0"), ReleaseText.TagFocusId("v1.0.0"));
        Assert.NotEqual(ReleaseText.AssetFocusId(1), ReleaseText.AssetFocusId(2));
        Assert.StartsWith("release:", ReleaseText.FocusId("v1.0.0"), StringComparison.Ordinal);
        Assert.StartsWith("tag:", ReleaseText.TagFocusId("v1.0.0"), StringComparison.Ordinal);
        Assert.StartsWith("asset:", ReleaseText.AssetFocusId(0), StringComparison.Ordinal);
    }
}
