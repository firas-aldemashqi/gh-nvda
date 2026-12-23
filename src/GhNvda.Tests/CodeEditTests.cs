using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Code;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The editing step: what GitHub's answers turn into, what is sent back, and the three properties a
/// screen-reader user cannot check for himself afterwards.
///
///   1. Nothing is written before the diff of what would be written was shown.
///   2. The commit lands on the branch and the version that were read, never on another one.
///   3. The token stays in the transport: it is not in the body, not in the URL, and not in the log.
///
/// The screen itself cannot be instantiated here (no WPF on this machine), so the two places where the
/// screens could break those properties are read as source text, the way the other screen-level tests
/// in this project do it.
/// </summary>
public class CodeEditTests
{
    private const string OpenReply = """
    {"data":{"repository":{"object":{
      "__typename":"Blob",
      "oid":"9f2a1b7c4d",
      "byteSize":21,
      "isBinary":false,
      "isTruncated":false,
      "text":"line one\nline two\nend"
    }}}}
    """;

    private const string CommitReply = """
    {
      "content":{"path":"src/app.cs"},
      "commit":{
        "sha":"7c1d2e3f4a",
        "message":"Fix the parser",
        "author":{"name":"Firas K","date":"2026-12-22T20:00:00Z"},
        "committer":{"name":"Firas K","date":"2026-12-22T20:00:05Z"}
      }
    }
    """;

    [Fact]
    public async Task OpeningAFileCarriesItsTextItsSizeAndItsBlobHash()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, OpenReply);

        var draft = await service.OpenAsync("octocat", "hello-world", "main", "src/app.cs", CancellationToken.None);

        Assert.NotNull(draft);
        Assert.Equal("octocat/hello-world", draft!.RepositoryFullName);
        Assert.Equal("main", draft.Branch);
        Assert.Equal("src/app.cs", draft.Path);
        Assert.Equal("9f2a1b7c4d", draft.BlobSha);
        Assert.Equal(21, draft.ByteSize);
        Assert.Equal(CodeFileState.Text, draft.State);
        Assert.Equal(3, draft.LineCount);
        Assert.Equal("line one\nline two\nend", draft.Text);
        Assert.True(draft.IsEditable);
    }

    [Fact]
    public async Task ABinaryFileIsOpenedAsBinaryAndCarriesNoText()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"object":{"__typename":"Blob","oid":"abc","byteSize":900,"isBinary":true,"isTruncated":false,"text":null}}}}
        """);

        var draft = await service.OpenAsync("octocat", "hello-world", "main", "logo.png", CancellationToken.None);

        Assert.NotNull(draft);
        Assert.Equal(CodeFileState.Binary, draft!.State);
        Assert.False(draft.IsEditable);
        Assert.Equal(string.Empty, draft.Text);
    }

    [Fact]
    public async Task AFileGitHubTruncatedIsRefusedRatherThanEditedInPart()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"object":{"__typename":"Blob","oid":"abc","byteSize":10,"isBinary":false,"isTruncated":true,"text":"part"}}}}
        """);

        var draft = await service.OpenAsync("octocat", "hello-world", "main", "big.txt", CancellationToken.None);

        Assert.NotNull(draft);
        Assert.Equal(CodeFileState.TooLarge, draft!.State);
        Assert.False(draft.IsEditable);
    }

    [Fact]
    public async Task AnEmptyFileIsEditableBecauseWritingItsFirstLineIsThePoint()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"object":{"__typename":"Blob","oid":"empty1","byteSize":0,"isBinary":false,"isTruncated":false,"text":""}}}}
        """);

        var draft = await service.OpenAsync("octocat", "hello-world", "main", "new.txt", CancellationToken.None);

        Assert.NotNull(draft);
        Assert.Equal(CodeFileState.Text, draft!.State);
        Assert.True(draft.IsEditable);
        Assert.Equal(0, draft.LineCount);
    }

    [Fact]
    public async Task AFolderIsNotAFileAndIsNotOpened()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"object":{"__typename":"Tree","entries":[{"name":"a","type":"blob"}]}}}}
        """);

        var draft = await service.OpenAsync("octocat", "hello-world", "main", "src", CancellationToken.None);

        Assert.Null(draft);
    }

    [Fact]
    public async Task ACommitPutsTheTextOnTheBranchWithTheMessageAndTheBlobHash()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, CommitReply);

        var request = new FileCommitRequest(
            "octocat", "hello-world", "src/app.cs", "main", "9f2a1b7c4d", "line one\nline two\nchanged", "Fix the parser");

        var result = await service.CommitAsync(request, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("7c1d2e3f4a", result!.Sha);
        Assert.Equal("main", result.Branch);
        Assert.Equal("src/app.cs", result.Path);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Put, sent.Method);
        Assert.EndsWith("/repos/octocat/hello-world/contents/src/app.cs", sent.Uri.AbsolutePath, StringComparison.Ordinal);

        var body = JsonNode.Parse(sent.Body!)!;
        Assert.Equal("Fix the parser", (string?)body["message"]);
        Assert.Equal("main", (string?)body["branch"]);
        Assert.Equal("9f2a1b7c4d", (string?)body["sha"]);
        var content = (string?)body["content"] ?? string.Empty;

        Assert.Equal("line one\nline two\nchanged", Encoding.UTF8.GetString(Convert.FromBase64String(content)));
    }

    [Fact]
    public async Task TheTokenStaysInTheTransportAndNeverEntersTheBodyOrTheUrl()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, CommitReply);

        await service.CommitAsync(
            new FileCommitRequest("octocat", "hello-world", "src/app.cs", "main", "9f2a1b7c4d", "x", "Fix the parser"),
            CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        var authorization = sent.Header("Authorization");

        Assert.NotNull(authorization);
        Assert.Contains("gho_stub_token", authorization!, StringComparison.Ordinal);
        Assert.DoesNotContain("gho_stub_token", sent.Body ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain("gho_stub_token", sent.Uri.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEmptyMessageIsRefusedBeforeAnythingIsSent()
    {
        var (service, handler) = Create();

        await Assert.ThrowsAsync<ArgumentException>(() => service.CommitAsync(
            new FileCommitRequest("octocat", "hello-world", "src/app.cs", "main", "9f2a1b7c4d", "x", "   "),
            CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ATextPastTheLimitIsRefusedBeforeAnythingIsSent()
    {
        var (service, handler) = Create();
        var tooLarge = new string('x', GitHubCodeEditService.MaxEditableBytes + 1);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CommitAsync(
            new FileCommitRequest("octocat", "hello-world", "big.txt", "main", "9f2a1b7c4d", tooLarge, "Grow the file"),
            CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AMessagePastTheLimitIsRefusedBeforeAnythingIsSent()
    {
        var (service, handler) = Create();
        var tooLong = new string('م', GitHubCodeEditService.MaxMessageLength + 1);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CommitAsync(
            new FileCommitRequest("octocat", "hello-world", "src/app.cs", "main", "9f2a1b7c4d", "x", tooLong),
            CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AFileChangedOnGitHubComesBackAsAConflictAndIsNeverOverwritten()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Conflict, """{"message":"src/app.cs does not match 9f2a1b7c4d"}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(() => service.CommitAsync(
            new FileCommitRequest("octocat", "hello-world", "src/app.cs", "main", "9f2a1b7c4d", "x", "Fix the parser"),
            CancellationToken.None));

        Assert.Equal(409, failure.Error.StatusCode);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task TheCommitMessageAndTheFileTextNeverReachTheLog()
    {
        var logger = new FakeLogger();
        var (service, handler) = Create(logger);
        handler.Reply(HttpStatusCode.OK, CommitReply);

        const string message = "Fix the parser in the loader";
        const string text = "secret-looking content that belongs to the user";

        await service.CommitAsync(
            new FileCommitRequest("octocat", "hello-world", "src/app.cs", "main", "9f2a1b7c4d", text, message),
            CancellationToken.None);

        Assert.DoesNotContain(message, logger.AllText, StringComparison.Ordinal);
        Assert.DoesNotContain(text, logger.AllText, StringComparison.Ordinal);
        Assert.DoesNotContain("gho_stub_token", logger.AllText, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDiffOfAnEditShowsWhatWasAddedAndWhatWasRemoved()
    {
        var lines = LineDiff.Between("one\ntwo\nthree", "one\nTWO\nthree");

        Assert.Equal(DiffLineKind.HunkHeader, lines[0].Kind);
        Assert.Equal("@@ -1,3 +1,3 @@", lines[0].Text);
        Assert.Equal(
            new[] { DiffLineKind.Context, DiffLineKind.Removed, DiffLineKind.Added, DiffLineKind.Context },
            lines.Skip(1).Select(line => line.Kind).ToArray());
        Assert.Equal("two", lines[2].Text);
        Assert.Equal("TWO", lines[3].Text);
        Assert.Equal((1, 1), DiffFormatter.Counts(lines));
    }

    [Fact]
    public void ADiffKeepsARemovedLineThatStartsWithDashes()
    {
        var lines = LineDiff.Between("keep\n-- a comment in SQL\nend", "keep\nend");

        Assert.Contains(lines, line => line.Kind == DiffLineKind.Removed && line.Text == "-- a comment in SQL");
    }

    [Fact]
    public void ADiffOfAnAppendedLineIsOneAddedLineAndNoRewrittenFile()
    {
        var lines = LineDiff.Between("one\ntwo", "one\ntwo\nthree");

        Assert.Equal((1, 0), DiffFormatter.Counts(lines));
        Assert.Contains(lines, line => line.Kind == DiffLineKind.Added && line.Text == "three");
    }

    [Fact]
    public void ADiffOfAnEmptyFileIsAllAdditions()
    {
        var lines = LineDiff.Between(string.Empty, "first\nsecond");

        Assert.Equal((2, 0), DiffFormatter.Counts(lines));
        Assert.Equal(1, lines[1].NewNumber);
    }

    [Fact]
    public void ADiffReadsWindowsLineEndingsAsTheSameLines()
    {
        var lines = LineDiff.Between("one\r\ntwo\r\n", "one\r\nTWO\r\n");

        Assert.Equal((1, 1), DiffFormatter.Counts(lines));
    }

    [Fact]
    public void ADiffOfTwoUnrelatedLargeFilesStillTerminatesAndReportsEveryLine()
    {
        var oldText = string.Join("\n", Enumerable.Range(0, 3000).Select(index => "old " + index));
        var newText = string.Join("\n", Enumerable.Range(0, 3000).Select(index => "new " + index));

        var lines = LineDiff.Between(oldText, newText);

        Assert.Equal((3000, 3000), DiffFormatter.Counts(lines));
    }

    [Fact]
    public void NothingCanBeCommittedBeforeTheDiffWasSeen()
    {
        var draft = new FileEditDraft(Draft());

        Assert.Equal(CommitReadiness.NoChange, draft.Readiness("a message"));

        draft.Text = "changed";

        Assert.Equal(CommitReadiness.DiffNotSeen, draft.Readiness("a message"));

        draft.MarkDiffSeen();

        Assert.Equal(CommitReadiness.MessageMissing, draft.Readiness("  "));
        Assert.Equal(CommitReadiness.Ready, draft.Readiness("a message"));
    }

    [Fact]
    public void AMessagePastTheLimitIsRefusedBeforeTheCommit()
    {
        var draft = new FileEditDraft(Draft()) { Text = "changed" };
        draft.MarkDiffSeen();

        Assert.Equal(
            CommitReadiness.MessageTooLong,
            draft.Readiness(new string('x', GitHubCodeEditService.MaxMessageLength + 1)));
    }

    [Fact]
    public void ATextPastTheLimitIsRefusedBeforeTheReaderIsAskedToReviewIt()
    {
        var draft = new FileEditDraft(Draft()) { Text = new string('x', GitHubCodeEditService.MaxEditableBytes + 1) };

        Assert.Equal(CommitReadiness.ContentTooLarge, draft.Readiness("a message"));
    }

    [Fact]
    public void RestoringTheOriginalTextAlsoForgetsTheReview()
    {
        var draft = new FileEditDraft(Draft()) { Text = "changed" };
        draft.MarkDiffSeen();

        draft.Restore();

        Assert.False(draft.IsModified);
        Assert.False(draft.DiffSeen);
        Assert.Equal(CommitReadiness.NoChange, draft.Readiness("a message"));
        Assert.Empty(draft.BuildDiff());
    }

    [Fact]
    public void ALineEndingChangeAloneIsNotAModification()
    {
        // A WPF text field hands back CRLF whatever it was given, so the comparison must not read that
        // as the reader having changed every line.
        var draft = new FileEditDraft(Draft()) { Text = "one\r\ntwo\r\nend" };

        Assert.False(draft.IsModified);
        Assert.Empty(draft.BuildDiff());
        Assert.Equal(CommitReadiness.NoChange, draft.Readiness("a message"));
    }

    [Fact]
    public void TheCommittedTextKeepsTheFilesOwnLineEndings()
    {
        var crlf = new FileDraft("octocat/hello-world", "main", "src/app.cs", "abc", 21, CodeFileState.Text, 3, "one\r\ntwo\r\nend");
        var draft = new FileEditDraft(crlf) { Text = "one\ntwo changed\nend" };

        var sent = draft.TextForCommit();

        Assert.Equal("one\r\ntwo changed\r\nend", sent);

        var lf = new FileEditDraft(Draft()) { Text = "one\r\ntwo changed\r\nend" };

        Assert.Equal("one\ntwo changed\nend", lf.TextForCommit());
    }

    [Fact]
    public void EditingAfterTheReviewCancelsTheReview()
    {
        var draft = new FileEditDraft(Draft()) { Text = "changed" };
        draft.MarkDiffSeen();

        Assert.Equal(CommitReadiness.Ready, draft.Readiness("a message"));

        draft.Text = "changed again";

        Assert.Equal(CommitReadiness.DiffNotSeen, draft.Readiness("a message"));
    }

    [Fact]
    public void TheDraftKeepsTheBranchAndTheHashItWasReadFrom()
    {
        var draft = new FileEditDraft(Draft()) { Text = "changed" };

        Assert.Equal("release/1.0", draft.Original.Branch);
        Assert.Equal("9f2a1b7c4d", draft.Original.BlobSha);
        Assert.Equal("src/app.cs", draft.Original.Path);
    }

    [Fact]
    public void EverySentenceTheEditingStepShowsIsArabicWithLatinDigits()
    {
        var draft = new FileEditDraft(Draft()) { Text = "one\nchanged" };
        draft.MarkDiffSeen();

        var texts = new List<string>(CodeEditText.DraftMetadataLines(draft.Original))
        {
            CodeEditText.PositionLine(12, 4),
            CodeEditText.PositionAnnouncement(12),
            CodeEditText.ModifiedLine(true),
            CodeEditText.ModifiedLine(false),
            CodeEditText.CountsLine(draft),
            CodeEditText.ReadinessSentence(CommitReadiness.MessageMissing),
            CodeEditText.ReadinessSentence(CommitReadiness.MessageTooLong),
            CodeEditText.ReadinessSentence(CommitReadiness.ContentTooLarge),
            CodeEditText.NotEditable(Draft() with { State = CodeFileState.Binary }),
            CodeEditText.Committed(new FileCommitResult("7c1d2e3f4a", "release/1.0", "src/app.cs", "Fix", DateTimeOffset.UnixEpoch)),
        };

        texts.AddRange(CodeEditText.ReviewSummaryLines(draft));

        foreach (var text in texts)
        {
            Assert.False(string.IsNullOrWhiteSpace(text), "an editing sentence came out empty");
            Assert.Contains(text, character => character is >= '\u0600' and <= '\u06FF');

            foreach (var character in text)
            {
                Assert.False(character is >= '\u0660' and <= '\u0669', "Arabic-Indic digit in: " + text);
                Assert.False(character is >= '\u06F0' and <= '\u06F9', "Arabic-Indic digit in: " + text);
            }
        }
    }

    [Fact]
    public void TheHeadingOfTheEditingStepIsTheFilesOwnNameInItsOwnOrder()
    {
        Assert.Equal(Bidi.Isolate("app.cs"), CodeEditText.Heading("src/lib/app.cs"));
        Assert.Equal("app.cs", CodeEditText.FileName("src/lib/app.cs"));
    }

    [Fact]
    public void TheReviewSummaryNamesTheBranchTheCommitLandsOn()
    {
        var draft = new FileEditDraft(Draft()) { Text = "changed" };

        var summary = string.Join("\n", CodeEditText.ReviewSummaryLines(draft));

        Assert.Contains(Bidi.Isolate("release/1.0"), summary, StringComparison.Ordinal);
        Assert.Contains("src/app.cs", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReadOnlyFileScreenHoldsNoWritePath()
    {
        var readOnly = Source("AppSourceFull", "Screens", "Code", "CodeFileView.xaml.cs");

        Assert.DoesNotContain("ICodeEditService", readOnly, StringComparison.Ordinal);
        Assert.DoesNotContain("CommitAsync", readOnly, StringComparison.Ordinal);
        Assert.DoesNotContain("SendAsync", readOnly, StringComparison.Ordinal);

        var editor = Source("AppSourceFull", "Screens", "Code", "CodeEditView.xaml.cs");

        Assert.Contains("Context.Edits.CommitAsync", editor, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOnlyScreenThatCanWriteIsTheEditor()
    {
        var writers = Directory
            .EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "AppSourceFull"), "*.cs", SearchOption.AllDirectories)
            .Where(file => File.ReadAllText(file).Contains("Context.Edits", StringComparison.Ordinal))
            .Select(file => Path.GetFileName(file)!)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(new[] { "CodeEditView.xaml.cs" }, writers);
    }

    [Fact]
    public void TheEditServiceNeverTouchesTheTokenStore()
    {
        var source = Source("ServicesSource", "Code", "GitHubCodeEditService.cs");

        Assert.DoesNotContain("ITokenStore", source, StringComparison.Ordinal);
        Assert.DoesNotContain("IAccessTokenProvider", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Authorization", source, StringComparison.Ordinal);
    }

    private static FileDraft Draft() => new(
        "octocat/hello-world",
        "release/1.0",
        "src/app.cs",
        "9f2a1b7c4d",
        21,
        CodeFileState.Text,
        3,
        "one\ntwo\nend");

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, Path.Combine(parts)));

    private static (GitHubCodeEditService Service, StubHttpMessageHandler Handler) Create() => Create(new FakeLogger());

    private static (GitHubCodeEditService Service, StubHttpMessageHandler Handler) Create(FakeLogger logger)
    {
        var handler = new StubHttpMessageHandler();
        var clock = new MutableClock();

        var client = new GitHubApiClient(
            new StubTokenProvider(),
            new FakeRunner(logger),
            logger,
            new GitHubApiOptions { ApiBaseUrl = "https://api.example.test/" },
            handler,
            new RecordingDelay(clock).Delay,
            clock.Read);

        return (new GitHubCodeEditService(client), handler);
    }
}
