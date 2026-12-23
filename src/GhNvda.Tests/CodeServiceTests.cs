using System.Net;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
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

    private const string BranchesReply = """
    {"data":{"repository":{"refs":{"totalCount":2,"pageInfo":{"hasNextPage":false,"endCursor":null},
      "nodes":[{"name":"refs/heads/main"},{"name":"refs/heads/arabic-errors"}]}}}}
    """;

    private const string TagsReply = """
    {"data":{"repository":{"refs":{"totalCount":1,"pageInfo":{"hasNextPage":false,"endCursor":null},
      "nodes":[{"name":"refs/tags/v1.0.0"}]}}}}
    """;

    private const string CommitsReply = """
    [
      {"sha":"9f1c2ab77aa1","commit":{"message":"Fix the parser\n\nBody","author":{"name":"Firas K","date":"2026-12-20T10:00:00Z"},"committer":{"name":"Firas K","date":"2026-12-20T10:05:00Z"}},"author":{"login":"firas"}},
      {"sha":"41d7e60bb212","commit":{"message":"Translate the errors","author":{"name":"Salma","date":"2026-12-19T09:00:00Z"},"committer":{"name":"Salma","date":"2026-12-19T09:00:00Z"}},"author":null}
    ]
    """;

    private const string BlameReply = """
    {"data":{"repository":{
      "head":{"__typename":"Commit","blame":{"ranges":[
        {"startingLine":1,"endingLine":2,"commit":{"oid":"9f1c2ab77aa1","messageHeadline":"Fix the parser","committedDate":"2026-12-20T10:00:00Z","author":{"name":"Firas K","user":{"login":"firas"}}}},
        {"startingLine":3,"endingLine":3,"commit":{"oid":"41d7e60bb212","messageHeadline":"Translate the errors","committedDate":"2026-12-19T09:00:00Z","author":{"name":"Salma","user":null}}}
      ]}},
      "blob":{"__typename":"Blob","byteSize":24,"isBinary":false,"isTruncated":false,"text":"line one\nline two\nline three\n"}
    }}}
    """;

    [Fact]
    public async Task TheRefsAreBothKindsAndTheirFullNamesAreStripped()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, BranchesReply);
        handler.Reply(HttpStatusCode.OK, TagsReply);

        var refs = await service.GetRefsAsync("octocat", "hello-world", CancellationToken.None);

        Assert.NotNull(refs);
        Assert.Equal(new[] { "main", "arabic-errors", "v1.0.0" }, refs!.Refs.Select(reference => reference.Name));
        Assert.Equal(CodeRefKind.Branch, refs.Refs[0].Kind);
        Assert.Equal(CodeRefKind.Tag, refs.Refs[2].Kind);
        Assert.Equal(2, refs.BranchCount);
        Assert.Equal(1, refs.TagCount);
        Assert.False(refs.Truncated);

        // One request per kind, each naming its own prefix.
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("refs/heads/", handler.Requests[0].Body, StringComparison.Ordinal);
        Assert.Contains("refs/tags/", handler.Requests[1].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARepositoryWithMoreRefsThanTheAppReadsSaysSo()
    {
        var (service, handler) = Create();

        // Three full pages for the branches, each pointing at the next: the app stops at its own limit
        // and reports the list as incomplete instead of presenting it as the whole one.
        for (var page = 0; page < 3; page++)
        {
            handler.Reply(HttpStatusCode.OK, """
            {"data":{"repository":{"refs":{"totalCount":400,"pageInfo":{"hasNextPage":true,"endCursor":"next"},
              "nodes":[{"name":"refs/heads/b1"},{"name":"refs/heads/b2"}]}}}}
            """);
        }

        handler.Reply(HttpStatusCode.OK, TagsReply);

        var refs = await service.GetRefsAsync("octocat", "hello-world", CancellationToken.None);

        Assert.NotNull(refs);
        Assert.True(refs!.Truncated);
        Assert.Equal(6, refs.BranchCount);
    }

    [Fact]
    public async Task ACommitListMapsItsRowsAndStopsAtAShortPage()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, CommitsReply);

        var page = await service.GetCommitsAsync("octocat", "hello-world", "main", null, new PagedRequest(50), CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal("9f1c2ab77aa1", page.Items[0].Sha);
        Assert.Equal("Fix the parser", page.Items[0].Title);
        Assert.Equal("firas", page.Items[0].AuthorLogin);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 5, 0, TimeSpan.Zero), page.Items[0].CommittedAt);

        // No account on the second commit: the git author name is what the row has, and it says that
        // rather than an empty author.
        Assert.Equal("Salma", page.Items[1].AuthorLogin);

        // A short page is the last page: no next page is offered for the reader to ask for.
        Assert.Null(page.NextCursor);
        Assert.Equal(2, page.TotalCount);

        var query = Uri.UnescapeDataString(handler.Requests[0].Uri.Query);
        Assert.Contains("sha=main", query, StringComparison.Ordinal);
        Assert.DoesNotContain("path=", query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFileHistoryAsksForThePathAndOffersTheNextPageAfterAFullOne()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, CommitsReply);

        var page = await service.GetCommitsAsync(
            "octocat",
            "hello-world",
            "main",
            "/src/app.cs",
            new PagedRequest(2),
            CancellationToken.None);

        var query = Uri.UnescapeDataString(handler.Requests[0].Uri.Query);

        // The path is what makes this list a history, and its leading slash is not part of it.
        Assert.Contains("path=src/app.cs", query, StringComparison.Ordinal);
        Assert.Contains("per_page=2", query, StringComparison.Ordinal);

        // Two rows for a page of two means there may be more, and the next page is page 2.
        Assert.Equal("2", page.NextCursor);
    }

    [Fact]
    public async Task TheBlamePairsEveryRangeWithItsOwnLineText()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, BlameReply);

        var blame = await service.GetBlameAsync("octocat", "hello-world", "main", "src/app.cs", CancellationToken.None);

        Assert.NotNull(blame);
        Assert.Equal(CodeFileState.Text, blame!.State);
        Assert.Equal(3, blame.LineCount);
        Assert.Equal(3, blame.Lines.Count);

        Assert.Equal(1, blame.Lines[0].Number);
        Assert.Equal("line one", blame.Lines[0].Text);
        Assert.Equal("firas", blame.Lines[0].AuthorLogin);
        Assert.Equal(2, blame.Lines[1].Number);
        Assert.Equal("line two", blame.Lines[1].Text);

        // The second range has no GitHub account behind it, so the git author name is what the row says.
        Assert.Equal("Salma", blame.Lines[2].AuthorLogin);
        Assert.Equal("line three", blame.Lines[2].Text);
    }

    [Fact]
    public async Task ABlamedBinaryFileHasNoLinesAndSaysWhy()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{
          "head":{"__typename":"Commit","blame":{"ranges":[]}},
          "blob":{"__typename":"Blob","byteSize":2048,"isBinary":true,"isTruncated":false,"text":null}
        }}}
        """);

        var blame = await service.GetBlameAsync("octocat", "hello-world", "main", "logo.png", CancellationToken.None);

        Assert.NotNull(blame);
        Assert.Equal(CodeFileState.Binary, blame!.State);
        Assert.Empty(blame.Lines);
        Assert.Equal(2048, blame.ByteSize);
    }

    [Fact]
    public async Task ABlamedPathThatIsNotThereIsNotAFile()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"head":null,"blob":null}}}
        """);

        var blame = await service.GetBlameAsync("octocat", "hello-world", "main", "gone.cs", CancellationToken.None);

        Assert.Null(blame);
    }

    [Fact]
    public void ACommitRowIsItsShortHashItsAuthorItsTimeAndItsFirstLine()
    {
        var commit = new CommitSummary(
            "9f1c2ab77aa1bb22",
            "Fix the parser\n\nBody",
            "firas",
            new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));

        var text = CodeText.DescribeCommit(commit);

        Assert.Contains("9f1c2ab", text, StringComparison.Ordinal);
        Assert.DoesNotContain("9f1c2ab77aa1bb22", text, StringComparison.Ordinal);
        Assert.Contains("Fix the parser", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Body", text, StringComparison.Ordinal);
        Assert.Equal("\u2066abc\u2069", CodeText.ShortSha("abc"));
    }

    [Fact]
    public void ARefRowSaysWhetherItIsABranchOrATag()
    {
        // The name is GitHub's data, so it arrives isolated: the test compares the sentence around it and
        // the name itself, which is what a reader hears.
        var branch = CodeText.DescribeRef(new CodeRef("main", CodeRefKind.Branch));
        var tag = CodeText.DescribeRef(new CodeRef("v1.0.0", CodeRefKind.Tag));

        Assert.Contains("main", branch, StringComparison.Ordinal);
        Assert.Contains("v1.0.0", tag, StringComparison.Ordinal);
        Assert.NotEqual(branch, tag);
        Assert.Equal(Strings.Format(Ar.Code.Ref.Branch, Bidi.Isolate("main")), branch);
        Assert.Equal(Strings.Format(Ar.Code.Ref.Tag, Bidi.Isolate("v1.0.0")), tag);
    }

    [Fact]
    public void TheNewCodeSentencesCarryLatinDigitsOnly()
    {
        var blame = new BlameFile(
            "octocat/hello-world",
            "main",
            "src/app.cs",
            CodeFileState.Text,
            2048,
            12,
            new[] { new BlameLine(12, "9f1c2ab77aa1", "Fix the parser", "firas", new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero), "let x = 1;") });

        var refs = new RefList(
            "octocat/hello-world",
            new[] { new CodeRef("main", CodeRefKind.Branch), new CodeRef("v1.0.0", CodeRefKind.Tag) },
            Truncated: true);

        var texts = new List<string>(CodeText.BlameMetadataLines(blame))
        {
            CodeText.DescribeBlameLine(blame.Lines[0]),
            CodeText.RefCountLine(refs),
            CodeText.HistoryLine("src/app.cs"),
            CodeText.StateSentence(CodeFileState.TooLarge, 1024 * 1024),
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
