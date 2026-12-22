using System.IO;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The app is Arabic only. Every word a person reads or hears comes from the catalog, and the English
/// text a developer needs (an exception message, an HTTP reason phrase, a status code) belongs in the
/// error log and nowhere else.
///
/// These tests hold that line two ways: the sentence builder is driven with a real developer string for
/// every failure kind and must not let any of it through, and every source file the app ships is scanned
/// for a developer string being handed to something a person sees or hears.
/// </summary>
public class DeveloperTextTests
{
    /// <summary>A sentence no Arabic catalog holds, standing in for what an exception or GitHub returns.</summary>
    private const string DeveloperDetail = "Nobody is signed in on this machine.";

    /// <summary>The files allowed to read developer text: the log, and the screen that shows the log.</summary>
    private static readonly string[] LogFiles = { "ErrorLogView.xaml.cs", "FileLogStore.cs" };

    /// <summary>The calls that put text in front of a person, or in NVDA's mouth.</summary>
    private static readonly string[] Sinks =
    {
        "SetReadableText(",
        "ShowStatus(",
        "Announce(",
        "new AnnouncementRequest(",
        "ErrorDialog.Show(",
        ".Text =",
        "Title =",
        "SetHelpText(",
        "SetName(",
    };

    /// <summary>
    /// The developer strings that must never reach a sink: a failure's detail, an exception's message or
    /// stack, an HTTP reason phrase. They are matched as member accesses on a value, not as bare words, so
    /// a catalog constant such as <c>Ar.Issue.Detail.Hint.Read</c> is not mistaken for one.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex DeveloperText = new(
        @"\b(error|failure|exception|ex|inner|reason)\.(Detail|Message|StackTrace|ReasonPhrase)\b|\bReasonPhrase\b",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    [Fact]
    public void NoFailureKindLetsTheDeveloperDetailIntoTheSentence()
    {
        var offenders = new List<string>();

        foreach (var kind in Enum.GetValues<GitHubErrorKind>())
        {
            var error = new GitHubError(kind, "api.graphql", 500, "req-1", DeveloperDetail);

            var title = ErrorText.Title(kind);
            var body = ErrorText.Body(error);

            if (title.Contains("Nobody", StringComparison.Ordinal) || body.Contains("Nobody", StringComparison.Ordinal))
            {
                offenders.Add(kind + " printed the developer detail");
            }

            if (body.Contains("machine", StringComparison.Ordinal))
            {
                offenders.Add(kind + " printed part of the developer detail");
            }

            Assert.False(string.IsNullOrWhiteSpace(title), kind + " has no Arabic title");
            Assert.False(string.IsNullOrWhiteSpace(body), kind + " has no Arabic sentence");
        }

        Assert.True(offenders.Count == 0, string.Join(" | ", offenders));
    }

    [Fact]
    public void TheSentenceBuilderNeverReadsTheDeveloperDetail()
    {
        var source = Source("ContractsSource", "Localization", "ErrorText.cs");

        Assert.DoesNotContain("error.Detail", source, StringComparison.Ordinal);
        Assert.DoesNotContain("error.Message", source, StringComparison.Ordinal);
    }

    [Fact]
    public void TheErrorDialogShowsACatalogSentenceInsteadOfTheDeveloperDetail()
    {
        var source = Source("AppSourceFull", "Controls", "ErrorDialog.cs");

        Assert.DoesNotContain("error.Detail", source, StringComparison.Ordinal);
        Assert.Contains("Ar.Error.Detail.InLog", source, StringComparison.Ordinal);
    }

    [Fact]
    public void NoUserVisibleSinkReceivesADeveloperString()
    {
        var offenders = new List<string>();

        foreach (var file in Sources("AppSourceFull").Concat(Sources("ServicesSource")))
        {
            var name = Path.GetFileName(file);

            if (LogFiles.Contains(name, StringComparer.Ordinal))
            {
                continue;
            }

            var lines = File.ReadAllLines(file);

            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index];

                if (!Sinks.Any(sink => line.Contains(sink, StringComparison.Ordinal)))
                {
                    continue;
                }

                if (DeveloperText.IsMatch(line))
                {
                    offenders.Add(name + ":" + (index + 1) + " " + line.Trim());
                }
            }
        }

        Assert.True(offenders.Count == 0, "developer text reaches a user-visible sink: " + string.Join(" | ", offenders));
    }

    [Fact]
    public void EverySentenceTheUserCanSeeComesFromTheCatalog()
    {
        // A sentence built by ErrorText is catalog text: strip the numbers and the sentence must still be
        // one the catalog holds, or a template that holds it.
        var catalog = Catalog();

        foreach (var kind in Enum.GetValues<GitHubErrorKind>())
        {
            var body = ErrorText.Body(new GitHubError(kind, "op", null, null, DeveloperDetail));

            Assert.True(
                catalog.Contains(body) || catalog.Any(value => Holds(value, body)),
                kind + " produced a sentence no catalog key holds: " + body);
        }
    }

    private static bool Holds(string template, string text)
    {
        var head = template.Split('{')[0];

        return head.Length > 0 && text.StartsWith(head, StringComparison.Ordinal);
    }

    private static string Source(params string[] parts) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, Path.Combine(parts)));

    private static IEnumerable<string> Sources(string folder)
    {
        var directory = Path.Combine(AppContext.BaseDirectory, folder);

        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
            : Enumerable.Empty<string>();
    }

    private static HashSet<string> Catalog()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Resources", "strings.ar.json");
        var catalog = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;

        return new HashSet<string>(catalog.Values, StringComparer.Ordinal);
    }
}
