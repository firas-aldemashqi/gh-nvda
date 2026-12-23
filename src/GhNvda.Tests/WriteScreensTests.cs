using System.IO;
using System.Text.RegularExpressions;
using GhNvda.Contracts.Localization;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The screens that write releases and repositories cannot be opened on this machine: WPF needs a Windows
/// desktop. What can be held here is the wiring and the contract around them, read from the sources the
/// app ships: the factory that builds them, the tab order of the forms, the name of every control a reader
/// lands on, the sentences coming from one builder, and the log operations having Arabic names.
/// </summary>
public class WriteScreensTests
{
    /// <summary>The four screens this pass adds, as paths under the app project.</summary>
    private static readonly string[] Screens =
    {
        Path.Combine("Screens", "Releases", "ReleaseComposeView"),
        Path.Combine("Screens", "Repositories", "RepositoryComposeView"),
        Path.Combine("Screens", "Repositories", "RepositorySettingsView"),
        Path.Combine("Screens", "Repositories", "CollaboratorsView"),
    };

    /// <summary>The controls a reader lands on, which are the ones that must be named and numbered.</summary>
    private static readonly Regex FocusableElement = new(
        @"<(TextBox|ComboBox|ListBox|Button|CheckBox|controls:ReadOnlyTextPane)\b[^>]*?x:Name=""([A-Za-z0-9_]+)""",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex TabIndexAttribute = new(@"TabIndex=""(\d+)""", RegexOptions.Compiled);

    [Fact]
    public void TheFactoryBuildsAllFourWriteScreens()
    {
        var factory = Source("AppSourceFull", "Shell", "ScreenFactory.cs");

        Assert.Contains("case ScreenIds.ReleaseCompose:", factory, StringComparison.Ordinal);
        Assert.Contains("new ReleaseComposeView(", factory, StringComparison.Ordinal);
        Assert.Contains("case ScreenIds.RepositoryCompose:", factory, StringComparison.Ordinal);
        Assert.Contains("new RepositoryComposeView(", factory, StringComparison.Ordinal);
        Assert.Contains("case ScreenIds.RepositorySettings:", factory, StringComparison.Ordinal);
        Assert.Contains("new RepositorySettingsView(", factory, StringComparison.Ordinal);
        Assert.Contains("case ScreenIds.RepositoryCollaborators:", factory, StringComparison.Ordinal);
        Assert.Contains("new CollaboratorsView(", factory, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryWriteScreenHasAnIdTheShellKnows()
    {
        var ids = Source("AppSourceFull", "Shell", "ScreenIds.cs");

        Assert.Contains("ReleaseCompose = \"releases.compose\"", ids, StringComparison.Ordinal);
        Assert.Contains("RepositoryCompose = \"repositories.compose\"", ids, StringComparison.Ordinal);
        Assert.Contains("RepositorySettings = \"repositories.settings\"", ids, StringComparison.Ordinal);
        Assert.Contains("RepositoryCollaborators = \"repositories.collaborators\"", ids, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFormsNumberTheirFieldsInReadingOrder()
    {
        foreach (var screen in Screens)
        {
            var xaml = Read("AppXaml", screen + ".xaml");
            var numbers = TabIndexAttribute.Matches(xaml).Select(match => int.Parse(match.Groups[1].Value)).ToList();

            Assert.True(numbers.Count >= 5, screen + " declares too few tab stops to be a form");
            Assert.Equal(Enumerable.Range(0, numbers.Count), numbers);
        }
    }

    [Fact]
    public void EveryFieldOnTheWriteScreensHasOneAccessibleName()
    {
        var offenders = new List<string>();

        foreach (var screen in Screens)
        {
            var xaml = Read("AppXaml", screen + ".xaml");
            var code = Read("AppSourceFull", screen + ".xaml.cs");

            foreach (Match match in FocusableElement.Matches(xaml))
            {
                var name = match.Groups[2].Value;

                if (!code.Contains("SetName(" + name + ",", StringComparison.Ordinal))
                {
                    offenders.Add(screen + ": " + name + " has no accessible name");
                }
            }
        }

        Assert.True(offenders.Count == 0, string.Join(" | ", offenders));
    }

    [Fact]
    public void NoWriteScreenDrawsTextByHand()
    {
        var offenders = new List<string>();

        foreach (var screen in Screens)
        {
            var xaml = Read("AppXaml", screen + ".xaml");

            foreach (var line in xaml.Split('\n'))
            {
                var trimmed = line.Trim();

                if (trimmed.StartsWith("<!--", StringComparison.Ordinal))
                {
                    continue;
                }

                if (trimmed.Contains("Text=\"", StringComparison.Ordinal) && !trimmed.Contains("TextWrapping", StringComparison.Ordinal))
                {
                    offenders.Add(screen + ": " + trimmed);
                }

                if (trimmed.Contains("Content=\"", StringComparison.Ordinal))
                {
                    offenders.Add(screen + ": " + trimmed);
                }
            }
        }

        Assert.True(offenders.Count == 0, "text drawn by hand: " + string.Join(" | ", offenders));
    }

    [Fact]
    public void EverySentenceTheWriteScreensShowComesFromTheOneBuilder()
    {
        var compose = Read("AppSourceFull", "Screens", "Releases", "ReleaseComposeView.xaml.cs");
        var detail = Read("AppSourceFull", "Screens", "Releases", "ReleaseDetailView.xaml.cs");
        var repository = Read("AppSourceFull", "Screens", "Repositories", "RepositoryComposeView.xaml.cs");
        var settings = Read("AppSourceFull", "Screens", "Repositories", "RepositorySettingsView.xaml.cs");
        var collaborators = Read("AppSourceFull", "Screens", "Repositories", "CollaboratorsView.xaml.cs");

        Assert.Contains("ReleaseWriteText.ConfirmCreate(", compose, StringComparison.Ordinal);
        Assert.Contains("ReleaseWriteText.Created(", compose, StringComparison.Ordinal);
        Assert.Contains("ReleaseWriteText.ConfirmUpdate(", compose, StringComparison.Ordinal);
        Assert.Contains("ReleaseWriteText.ConfirmDelete(", detail, StringComparison.Ordinal);
        Assert.Contains("ReleaseWriteText.ConfirmUpload(", detail, StringComparison.Ordinal);
        Assert.Contains("ReleaseWriteText.UploadFinished(", detail, StringComparison.Ordinal);
        Assert.Contains("RepositoryWriteText.ConfirmCreate(", repository, StringComparison.Ordinal);
        Assert.Contains("RepositoryWriteText.ConfirmSettings(", settings, StringComparison.Ordinal);
        Assert.Contains("RepositoryWriteText.DescribeCollaborator(", collaborators, StringComparison.Ordinal);
        Assert.Contains("RepositoryWriteText.ConfirmCollaborator(", collaborators, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryWriteGoesThroughTheRunnerAndNeverPrintsTheDeveloperDetail()
    {
        foreach (var screen in Screens)
        {
            var code = Read("AppSourceFull", screen + ".xaml.cs");

            Assert.Contains("_context.Runner", code, StringComparison.Ordinal);
            Assert.Contains("ErrorText.Body(failure.Error)", code, StringComparison.Ordinal);
            Assert.DoesNotContain("failure.Error.Detail", code, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ADemoSessionTurnsEveryWriteOff()
    {
        foreach (var screen in Screens)
        {
            var code = Read("AppSourceFull", screen + ".xaml.cs");

            // A demo shell has no token, so a write it offered could only fail. Each screen says so in
            // Arabic instead of leaving a button that cannot work.
            Assert.Contains("IsDemoSession", code, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryOperationThisPassWritesHasAnArabicName()
    {
        foreach (var operation in new[]
        {
            LogOperations.ReleaseCreate,
            LogOperations.ReleaseUpdate,
            LogOperations.ReleaseDelete,
            LogOperations.ReleaseAssetUpload,
            LogOperations.RepositoryCreate,
            LogOperations.RepositoryFork,
            LogOperations.RepositorySettings,
            LogOperations.RepositoryCollaborators,
        })
        {
            var name = LogOperationNames.NameOf(operation);

            Assert.False(string.IsNullOrWhiteSpace(name), operation + " has no Arabic name");
            Assert.NotEqual(operation, name);
        }
    }

    [Fact]
    public void TheUploadGoesToTheUploadsHostAndTheWriteServicesAreTheOnlyWriters()
    {
        var context = Source("AppSourceFull", "Screens", "ScreenContext.cs");
        var services = Source("ServicesSource", "Api", "GitHubEndpoints.cs");
        var uploader = Source("ServicesSource", "Releases", "GitHubAssetUploader.cs");

        Assert.Contains("IReleaseWriteService ReleaseWrites", context, StringComparison.Ordinal);
        Assert.Contains("IRepositoryWriteService RepositoryWrites", context, StringComparison.Ordinal);
        Assert.Contains("IAssetUploader Uploads", context, StringComparison.Ordinal);

        // The upload host is a constant with the page it was read from, like every other address.
        Assert.Contains("https://uploads.github.com/", services, StringComparison.Ordinal);
        Assert.Contains("UploadsBaseUrl", uploader, StringComparison.Ordinal);
    }

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, Path.Combine(parts)));

    private static string Read(params string[] parts) => Source(parts);
}
