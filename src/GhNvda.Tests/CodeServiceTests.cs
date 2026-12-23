using System.Net;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Services.Api;
using GhNvda.Services.Code;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The code surface: what GitHub's answers turn into, what the screens say about them, and the one
/// thing a screen-reader user cannot afford to lose, a path or a diff line read in the wrong order or
/// dropped silently.
/// </summary>
public class CodeServiceTests
{
    private const string TreeReply = """
    {"data":{"repository":{"object":{"__typename":"Tree","entries":[
      {"name":"src","type":"tree"},
      {"name":"README.md","type":"blob"},
      {"name":"lib","type":"commit"},
      {"name":"app","type":"tree"}
    ]}}}}
    """;

    private const string FileReply = """
    {"data":{"repository":{
      "blob":{"__typename":"Blob","byteSize":42,"isBinary":false,"isTruncated":false,"text":"line one\nline two"},
      "head":{"history":{"nodes":[
        {"oid":"abc1234def","messageHeadline":"Fix the parser","committedDate":"2026-12-20T10:00:00Z","author":{"name":"Firas K","user":{"login":"firas"}}}
      ]}}
    }}}
    """;

    private const string CommitReply = """
    {
      "sha":"abc1234def",
      "commit":{
        "message":"Fix the parser\n\nLonger body of the message.",
        "author":{"name":"Firas K","date":"2026-12-20T10:00:00Z"},
        "committer":{"name":"Firas K","date":"2026-12-20T10:05:00Z"}
      },
      "author":{"login":"firas"},
      "stats":{"additions":5,"deletions":2},
      "files":[
        {"filename":"src/app.cs","status":"modified","additions":5,"deletions":2,"patch":"@@ -1,2 +1,2 @@\n--- a comment\n+++ b comment\n context"},
        {"filename":"docs/logo.png","status":"added","additions":0,"deletions":0}
      ]
    }
    """;

    [Fact]
    public async Task TheTree_IsMappedFoldersFirstThenFilesThenSubmodules()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, TreeReply);

        var tree = await service.GetTreeAsync("octocat", "hello-world", "main", "", CancellationToken.None);

        Assert.NotNull(tree);
        Assert.True(tree!.IsRoot);
        Assert.Equal("octocat/hello-world", tree.RepositoryFullName);
        Assert.Equal("main", tree.Branch);
        Assert.Equal(new[] { "app", "src", "README.md", "lib" }, tree.Entries.Select(entry => entry.Name));
        Assert.Equal(TreeEntryKind.Directory, tree.Entries[0].Kind);
        Assert.Equal(TreeEntryKind.File, tree.Entries[2].Kind);
        Assert.Equal(TreeEntryKind.Submodule, tree.Entries[3].Kind);
    }

    [Fact]
    public async Task ATreeEntryCarriesTheFullPathAndNotOnlyItsName()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, TreeReply);

        var tree = await service.GetTreeAsync("octocat", "hello-world", "main", "src/lib/", CancellationToken.None);

        Assert.NotNull(tree);
        Assert.False(tree!.IsRoot);
        Assert.Equal("src/lib", tree.Path);
        Assert.Equal("src", tree.ParentPath);
        Assert.Equal("src/lib/app", tree.Entries[0].Path);
    }

    [Fact]
    public async Task APathThatIsAFileIsNotATree()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"object":{"__typename":"Blob","byteSize":10,"isBinary":false,"isTruncated":false,"text":"x"}}}}
        """);

        var tree = await service.GetTreeAsync("octocat", "hello-world", "main", "README.md", CancellationToken.None);

        Assert.Null(tree);
    }

    [Fact]
    public async Task AFileCarriesItsTextItsSizeItsLinesAndItsLastCommit()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, FileReply);

        var file = await service.GetFileAsync("octocat", "hello-world", "main", "src/app.cs", CancellationToken.None);

        Assert.NotNull(file);
        Assert.Equal(CodeFileState.Text, file!.State);
        Assert.Equal("line one\nline two", file.Text);
        Assert.Equal(2, file.LineCount);
        Assert.Equal(42, file.ByteSize);
        Assert.Equal("firas", file.LastCommit?.AuthorLogin);
        Assert.Equal("Fix the parser", file.LastCommit?.Title);
    }

    [Fact]
    public async Task ABinaryFileIsNamedAsSuchAndItsBytesAreNeverShown()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"blob":{"__typename":"Blob","byteSize":2048,"isBinary":true,"isTruncated":false,"text":null},"head":{"history":{"nodes":[]}}}}}
        """);

        var file = await service.GetFileAsync("octocat", "hello-world", "main", "logo.png", CancellationToken.None);

        Assert.NotNull(file);
        Assert.Equal(CodeFileState.Binary, file!.State);
        Assert.Equal(string.Empty, file.Text);
        Assert.Contains(Ar.Code.File.State.Binary, CodeText.FileStateSentence(file), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFilePastTheLimitIsReportedWithItsSizeInsteadOfHalfItsText()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"blob":{"__typename":"Blob","byteSize":900000,"isBinary":false,"isTruncated":true,"text":"the first kilobyte only"},"head":{"history":{"nodes":[]}}}}}
        """);

        var file = await service.GetFileAsync("octocat", "hello-world", "main", "big.sql", CancellationToken.None);

        Assert.NotNull(file);
        Assert.Equal(CodeFileState.TooLarge, file!.State);
        Assert.Equal(string.Empty, file.Text);
        Assert.Contains("879 كيلوبايت", CodeText.FileStateSentence(file), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFileTheAppWouldNotShowWholeIsRefusedBeforeItIsAsked()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"blob":{"__typename":"Blob","byteSize":700000,"isBinary":false,"isTruncated":false,"text":"x"},"head":{"history":{"nodes":[]}}}}}
        """);

        var file = await service.GetFileAsync("octocat", "hello-world", "main", "huge.log", CancellationToken.None);

        Assert.NotNull(file);
        Assert.Equal(CodeFileState.TooLarge, file!.State);
        Assert.True(file.ByteSize > GitHubCodeService.MaxDisplayedBytes);
    }

    [Fact]
    public async Task AnEmptyFileSaysSoRatherThanShowingAnEmptyBox()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"blob":{"__typename":"Blob","byteSize":0,"isBinary":false,"isTruncated":false,"text":""},"head":{"history":{"nodes":[]}}}}}
        """);

        var file = await service.GetFileAsync("octocat", "hello-world", "main", "empty.txt", CancellationToken.None);

        Assert.NotNull(file);
        Assert.Equal(CodeFileState.Empty, file!.State);
        Assert.Equal(Ar.Code.File.State.Empty, CodeText.FileStateSentence(file));
        Assert.Equal(Ar.Code.File.NoCommit, CodeText.FileMetadataLines(file)[^1]);
    }

    [Fact]
    public async Task ACommitIsMappedWithItsFilesItsStatusesAndItsPatch()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, CommitReply);

        var commit = await service.GetCommitAsync("octocat", "hello-world", "abc1234def", CancellationToken.None);

        Assert.NotNull(commit);
        Assert.Equal(2, commit!.Files.Count);
        Assert.Equal(5, commit.Additions);
        Assert.Equal(2, commit.Deletions);
        Assert.Equal("firas", commit.AuthorLogin);
        Assert.Equal(Bidi.Isolate("Fix the parser"), CodeText.CommitTitle(commit));

        Assert.Equal(CommitFileStatus.Modified, commit.Files[0].Status);
        Assert.Equal("src/app.cs", commit.Files[0].Path);
        Assert.Equal(CommitFileStatus.Added, commit.Files[1].Status);
        Assert.Null(commit.Files[1].Patch);
    }

    [Fact]
    public async Task AFileWithNoPatchSaysSoInsteadOfShowingAnEmptyDiff()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, CommitReply);

        var commit = await service.GetCommitAsync("octocat", "hello-world", "abc1234def", CancellationToken.None);

        Assert.NotNull(commit);
        Assert.Equal(string.Empty, CodeText.UnifiedDiff(commit!.Files[1]));
    }

    [Fact]
    public void OneFilesDiffIsAUnifiedDiffThePaneCanRead()
    {
        var file = new ChangedFile("src/app.cs", CommitFileStatus.Modified, 1, 1, "@@ -1,1 +1,1 @@\n-old\n+new");

        var text = CodeText.UnifiedDiff(file);

        Assert.StartsWith("--- a/src/app.cs\n+++ b/src/app.cs\n", text, StringComparison.Ordinal);

        var lines = DiffFormatter.Parse(text);
        Assert.Equal(3, lines.Count);
        Assert.Equal(DiffLineKind.HunkHeader, lines[0].Kind);
        Assert.Equal(DiffLineKind.Removed, lines[1].Kind);
        Assert.Equal(DiffLineKind.Added, lines[2].Kind);
    }

    [Fact]
    public void ARemovedLineThatStartsWithDashesSurvivesTheDiff()
    {
        // A removed SQL or Markdown comment becomes "--- a comment" inside a patch, which is exactly
        // what a file header looks like. Dropping it would quietly hide a line from the reader.
        var file = new ChangedFile(
            "db/schema.sql",
            CommitFileStatus.Modified,
            1,
            1,
            "@@ -1,2 +1,2 @@\n--- a comment\n+++ b comment\n context");

        var lines = DiffFormatter.Parse(CodeText.UnifiedDiff(file));

        Assert.Contains(lines, line => line.Kind == DiffLineKind.Removed && line.Text == "-- a comment");
        Assert.Contains(lines, line => line.Kind == DiffLineKind.Added && line.Text == "++ b comment");
    }

    [Fact]
    public void AFileRowSaysWhatItIsBeforeItsName()
    {
        Assert.Equal(
            Strings.Format(Ar.Code.Tree.Item.Directory, Bidi.Isolate("src")),
            CodeText.DescribeEntry(new TreeEntry("src", "src", TreeEntryKind.Directory)));
        Assert.Equal(
            Strings.Format(Ar.Code.Tree.Item.File, Bidi.Isolate("README.md")),
            CodeText.DescribeEntry(new TreeEntry("README.md", "README.md", TreeEntryKind.File)));
        Assert.Equal(
            Strings.Format(Ar.Code.Tree.Item.Submodule, Bidi.Isolate("lib")),
            CodeText.DescribeEntry(new TreeEntry("lib", "lib", TreeEntryKind.Submodule)));
    }

    [Fact]
    public void ThePathAndTheBranchKeepTheirOwnOrderInsideTheSentence()
    {
        var tree = new RepositoryTree("octocat/hello-world", "release/1.0", "src/lib", Array.Empty<TreeEntry>());

        var line = CodeText.PathLine(tree);

        Assert.Contains(Bidi.Isolate("src/lib"), line, StringComparison.Ordinal);
        Assert.Contains("src/lib", Bidi.Strip(line), StringComparison.Ordinal);
    }

    [Fact]
    public void TheMetadataBlockHasOneLinePerFactAndIsolatesEveryLatinValue()
    {
        var file = new CodeFile(
            "octocat/hello-world",
            "release/1.0",
            "src/app.cs",
            4096,
            CodeFileState.Text,
            12,
            "x",
            new CommitSummary("abc1234def", "Fix the parser", "firas", new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero)));

        var lines = CodeText.FileMetadataLines(file);

        Assert.Equal(5, lines.Count);
        Assert.Contains(lines, line => line.Contains("4 كيلوبايت", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("12", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("abc1234def", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(Bidi.LeftToRightIsolate.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public void ACommitRowNamesTheFileItsChangeAndItsLineCounts()
    {
        var text = CodeText.DescribeChangedFile(new ChangedFile("src/app.cs", CommitFileStatus.Removed, 0, 7, null));

        Assert.Contains("src/app.cs", text, StringComparison.Ordinal);
        Assert.Contains(Ar.Code.Commit.Status.Removed, text, StringComparison.Ordinal);
        Assert.Contains("7", text, StringComparison.Ordinal);
    }

    [Fact]
    public void EverySentenceTheCodeScreensShowUsesLatinDigitsOnly()
    {
        var commit = new CommitDetail(
            "octocat/hello-world",
            "abc1234def",
            "Fix the parser",
            "firas",
            new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero),
            1234,
            567,
            new[] { new ChangedFile("src/app.cs", CommitFileStatus.Modified, 1234, 567, null) });

        var texts = new List<string>(CodeText.CommitMetadataLines(commit))
        {
            CodeText.DescribeChangedFile(commit.Files[0]),
            CodeText.CommitTitle(commit),
            SizeText.Format(1234567),
        };

        foreach (var text in texts)
        {
            foreach (var character in text)
            {
                Assert.False(character is >= '\u0660' and <= '\u0669', "Arabic-Indic digit in: " + text);
                Assert.False(character is >= '\u06F0' and <= '\u06F9', "Arabic-Indic digit in: " + text);
            }
        }
    }

    [Fact]
    public void FocusIdsRoundTripThePathTheReaderWasOn()
    {
        Assert.Equal("path:src/lib", CodeText.FocusId("src/lib"));
        Assert.Equal("path:", CodeText.FocusId(string.Empty));
        Assert.Equal("file:src/lib/app.cs", CodeText.FileFocusId("src/lib/app.cs"));
        Assert.Equal("file:2", CodeText.CommitFocusId(2));
    }

    [Fact]
    public void ASizeIsWrittenInWholeUnitsWithLatinDigits()
    {
        Assert.Equal(Strings.Format(Ar.Progress.Unit.Byte, "512"), SizeText.Format(512));
        Assert.Equal(Strings.Format(Ar.Progress.Unit.Kilobyte, "2"), SizeText.Format(2048));
        Assert.Equal(Strings.Format(Ar.Progress.Unit.Megabyte, "1"), SizeText.Format(1024 * 1024));
        Assert.Equal(Strings.Format(Ar.Progress.Unit.Kilobyte, "1"), SizeText.Format(1025));
        Assert.Equal(Strings.Format(Ar.Progress.Unit.Kilobyte, "1"), SizeText.Format(1024));
    }

    private static (GitHubCodeService Service, StubHttpMessageHandler Handler) Create()
    {
        var handler = new StubHttpMessageHandler();
        var logger = new FakeLogger();
        var clock = new MutableClock();

        var client = new GitHubApiClient(
            new StubTokenProvider(),
            new FakeRunner(logger),
            logger,
            new GitHubApiOptions { ApiBaseUrl = "https://api.example.test/" },
            handler,
            new RecordingDelay(clock).Delay,
            clock.Read);

        return (new GitHubCodeService(client), handler);
    }
}
