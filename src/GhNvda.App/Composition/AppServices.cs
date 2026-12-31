using System.Net.Http;
using System.Windows;
using GhNvda.App.Accessibility;
using GhNvda.App.Controls;
using GhNvda.App.Screens;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services;
using GhNvda.Services.Actions;
using GhNvda.Services.Assistant;
using GhNvda.Services.Api;
using GhNvda.Services.Auth;
using GhNvda.Services.Code;
using GhNvda.Services.Credentials;
using GhNvda.Services.Discussions;
using GhNvda.Services.Gists;
using GhNvda.Services.Issues;
using GhNvda.Services.Logging;
using GhNvda.Services.Navigation;
using GhNvda.Services.Notifications;
using GhNvda.Services.Organizations;
using GhNvda.Services.Security;
using GhNvda.Services.Profiles;
using GhNvda.Services.Projects;
using GhNvda.Services.Releases;
using GhNvda.Services.Repositories;
using GhNvda.Services.Sample;
using GhNvda.Services.PullRequests;
using GhNvda.Services.Search;
using GhNvda.Services.Social;
using GhNvda.Services.Settings;
using GhNvda.Services.Updates;
using GhNvda.Services.Wiki;

namespace GhNvda.App.Composition;

/// <summary>
/// The composition root: the one place that decides which implementation stands behind each contract.
/// Screens take what they need from here, so replacing a placeholder with the real implementation is
/// one line. Strings are not here: they come from the generated Ar constants and Strings, which is the
/// localization convention every work package shares.
/// </summary>
public sealed class AppServices
{
    private AppServices(
        IAppLogger logger,
        IOperationRunner runner,
        IAppSettings settings,
        ITokenStore tokens,
        IAnnouncer announcer,
        IAuthService auth,
        IGitHubClient client,
        IRepositoryService repositories,
        IIssueService issues,
        IReleaseService releases,
        IAssetDownloader downloads,
        INotificationService notifications,
        INavigationService navigation,
        IScreenFactory screens,
        ISignInCoordinator signIn,
        WindowsToastPublisher toasts,
        NotificationWatcher watcher,
        GitHubUpdateService updates,
        ScreenContext screenContext)
    {
        Logger = logger;
        LogReader = (IErrorLogReader)logger;
        Runner = runner;
        Settings = settings;
        Tokens = tokens;
        Announcer = announcer;
        Auth = auth;
        Client = client;
        Repositories = repositories;
        Issues = issues;
        Releases = releases;
        Downloads = downloads;
        Notifications = notifications;
        Navigation = navigation;
        Screens = screens;
        SignIn = signIn;
        Toasts = toasts;
        Watcher = watcher;
        Updates = updates;
        ScreenContext = screenContext;
    }

    /// <summary>The log every operation writes to.</summary>
    public IAppLogger Logger { get; }

    /// <summary>The log the in-app reader shows.</summary>
    public IErrorLogReader LogReader { get; }

    /// <summary>Wraps an operation in log entries and records its failure.</summary>
    public IOperationRunner Runner { get; }

    /// <summary>Per-user settings.</summary>
    public IAppSettings Settings { get; }

    /// <summary>Where the token lives: one DPAPI-protected file per account, under the user's AppData.</summary>
    public ITokenStore Tokens { get; }

    /// <summary>Speaks results without moving focus.</summary>
    public IAnnouncer Announcer { get; }

    /// <summary>Sign-in: the OAuth device flow, with a pasted token as the fallback.</summary>
    public IAuthService Auth { get; }

    /// <summary>The GitHub transport: GraphQL for reads, REST for writes, one classified failure type.</summary>
    public IGitHubClient Client { get; }

    /// <summary>The repository list and one repository, read through the API client.</summary>
    public IRepositoryService Repositories { get; }

    /// <summary>The issues of one repository and one issue, read through the API client.</summary>
    public IIssueService Issues { get; }

    /// <summary>The releases and tags of one repository, and one release with its files.</summary>
    public IReleaseService Releases { get; }

    /// <summary>Brings one release file to this machine, reporting bytes as they arrive.</summary>
    public IAssetDownloader Downloads { get; }

    /// <summary>The notification inbox and the writes that mark it read.</summary>
    public INotificationService Notifications { get; }

    /// <summary>What every screen is handed: the services it reads, navigation and focus recording.</summary>
    public ScreenContext ScreenContext { get; }

    /// <summary>Where the app is and how it got there.</summary>
    public INavigationService Navigation { get; }

    /// <summary>Builds the screen for a navigation entry.</summary>
    public IScreenFactory Screens { get; }

    /// <summary>The sign-in flow the sign-in view drives.</summary>
    public ISignInCoordinator SignIn { get; }

    /// <summary>The Windows notifications, and the event that fires when one is activated.</summary>
    public WindowsToastPublisher Toasts { get; }

    /// <summary>The background poll that turns a new GitHub notification into a Windows notification.</summary>
    public NotificationWatcher Watcher { get; }

    /// <summary>Auto-updater checking public GitHub Releases matching the installed edition.</summary>
    public GitHubUpdateService Updates { get; }

    /// <summary>
    /// Starts watching one account's notifications. A demo session is not a GitHub account, so it is not
    /// watched; a machine without the registered app identity is not watched either, because a toast it
    /// cannot show is not worth a request.
    /// </summary>
    public void StartWatching(AccountInfo account)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (string.Equals(account.Login, PlaceholderAuthService.DemoLogin, StringComparison.Ordinal))
        {
            return;
        }

        if (!Watcher.CanAnnounce)
        {
            return;
        }

        _ = Watcher.StartAsync(account.Login, CancellationToken.None);
    }

    /// <summary>Stops the background poll. Called when the app closes.</summary>
    public void StopWatching() => Watcher.Stop();

    /// <summary>
    /// Builds everything once. Call it on the UI thread, before the first window.
    /// <paramref name="sampleData"/> replaces every service that reads GitHub with the sample session's
    /// own, so a screenshot or an NVDA walk-through shows rows without a token. It is never set for a
    /// signed-in account: only the --sample-data switch asks for it, and the shell says so on screen.
    /// </summary>
    public static AppServices Create(bool sampleData = false)
    {
        // The settings file is read first, because three things depend on it before the first window
        // exists: the log store keeps the number of days the user chose, the token session needs the last
        // account, and the progress pane speaks its milestones only while that switch is on.
        var settings = new JsonAppSettings(AppPaths.SettingsFile);
        settings.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();

        var logger = new FileLogStore(AppPaths.LogDirectory, settings.LogRetentionDays);
        var runner = new OperationRunner(logger);
        var announcer = new UiAutomationAnnouncer(() => Application.Current?.MainWindow);

        ProgressPane.AnnounceMilestones = settings.AnnounceProgress;

        // WP1: the token is DPAPI-encrypted, per user, one file per account under %LOCALAPPDATA%.
        var tokens = new ProtectedFileTokenStore(AppPaths.CredentialsDirectory, new DpapiSecretProtector(), logger);

        // The OAuth client id is configuration, never a literal in the source: BUILD.md explains how to
        // register the app. A missing id is reported in Arabic instead of failing somewhere deeper.
        var oauth = GitHubOAuthOptions.FromEnvironment();

        var auth = new GitHubAuthService(oauth, tokens, settings, logger);
        var session = new GitHubTokenSession(oauth, tokens, settings, logger);

        // WP2: one HTTP layer, one classifier, one retry policy, one rate-limit snapshot.
        var client = new GitHubApiClient(session, runner, logger);

        // The sample session: the same interfaces, fixed rows, no network. See src/GhNvda.Services/Sample.
        IRepositoryService repositories = sampleData ? new SampleRepositories() : new GitHubRepositoryService(client);
        IIssueService issues = sampleData ? new SampleIssues() : new GitHubIssueService(client);
        ICodeService code = sampleData ? new SampleCode() : new GitHubCodeService(client);
        ICodeEditService edits = sampleData ? new SampleCodeEdits() : new GitHubCodeEditService(client);
        ISearchService search = sampleData ? new SampleSearch() : new GitHubSearchService(client);
        ISocialService social = sampleData ? new SampleSocial() : new GitHubSocialService(client);
        IPullRequestService pullRequests = sampleData ? new SamplePullRequests() : new GitHubPullRequestService(client);
        IActionService actions = sampleData ? new SampleActions() : new GitHubActionService(client);
        IReleaseService releases = sampleData ? new SampleReleases() : new GitHubReleaseService(client);

        // Downloads go to the user's own Downloads folder, under a GhNvda folder, one subfolder per
        // repository, so a release file is where a person looks for one afterwards.
        var downloads = new GitHubAssetDownloader(session, AppPaths.DownloadDirectory);

        // The two Actions reads that answer with a redirect: a job's log, a step's log, and a run's
        // artifacts. They land in the same per-repository folder a release file does.
        var actionDownloads = new GitHubActionDownloader(session, AppPaths.DownloadDirectory);

        // The write side of the two surfaces this pass owns. The uploader posts to uploads.github.com,
        // which is a different host from the API and the only one that takes a release file.
        IReleaseWriteService releaseWrites = sampleData ? new SampleReleaseWrites() : new GitHubReleaseWriteService(client);
        IRepositoryWriteService repositoryWrites = sampleData ? new SampleRepositoryWrites() : new GitHubRepositoryWriteService(client);
        var uploads = new GitHubAssetUploader(session);

        INotificationService notifications = sampleData ? new SampleNotifications() : new GitHubNotificationService(client);
        IProfileService profiles = sampleData ? new SampleProfiles() : new GitHubProfileService(client);
        IOrganizationService organizations = sampleData ? new SampleOrganizations() : new GitHubOrganizationService(client);
        ISecurityService security = sampleData ? new SampleSecurity() : new GitHubSecurityService(client);

        // The community surface: discussions, projects, the wiki and gists. Three of the four go through the
        // one API client like every other domain; the wiki does not, because a wiki is a git repository and
        // GitHub has no API for it at all. It gets the token provider for its git credential, and the API
        // client for the one question a refused clone cannot answer: is the repository's wiki switched on.
        IDiscussionService discussions = sampleData ? new SampleDiscussions() : new GitHubDiscussionService(client);
        IProjectService projects = sampleData ? new SampleProjects() : new GitHubProjectService(client);
        IGistService gists = sampleData ? new SampleGists() : new GitHubGistService(client);
        IWikiService wiki = sampleData ? new SampleWiki() : new GitWikiService(session, client);

        // The Windows notifications: the publisher reads the identity the installer registered and never
        // writes one, and the watcher announces each new notification once, remembering what it announced
        // in a small file per account.
        var toasts = new WindowsToastPublisher(logger);
        var seen = new FileNotificationSeenStore(AppPaths.NotificationsDirectory);
        var watcher = new NotificationWatcher(
            notifications,
            seen,
            toasts,
            logger,
            () => settings.WindowsNotifications);

        // The assistant: three providers behind one interface, the same credentials folder and the same
        // DPAPI protector the GitHub token uses, and a settings file that never holds a key. The HTTP
        // client is shared by the two providers this build carries; its timeout is generous because a
        // streamed answer is read for as long as the user lets it run, and Stop is the real control.
        var assistantHttp = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        var assistantSecrets = new ProtectedFileSecretStore(AppPaths.CredentialsDirectory, new DpapiSecretProtector());
        var assistantSettings = new AssistantSettingsStore(AppPaths.AssistantSettingsFile);
        assistantSettings.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();

        // The Copilot runtime is not in the build: it is installed on demand under the user's AppData,
        // and the provider points the SDK at that folder. The version comes from the package itself.
        var copilotRelease = CopilotRuntimeInfo.Release();
        var copilotInstaller = copilotRelease is null
            ? null
            : new CopilotRuntimeInstaller(assistantHttp, copilotRelease, AppPaths.CopilotDirectory);

        var assistant = new AssistantSession(
            new IAiProvider[]
            {
                new CopilotProvider(session, () => copilotInstaller?.RuntimePath),
                new GeminiProvider(assistantHttp),
                new OpenRouterProvider(assistantHttp),
            },
            assistantSecrets,
            assistantSettings,
            logger)
        {
            CopilotInstaller = copilotInstaller,
        };

        // The assistant's GitHub actions, behind the permission gate. Nothing reaches it until a provider
        // can ask for a tool and the user has granted what the call needs.
        var agentTools = new AgentToolRunner(code, edits, issues, pullRequests, actions, logger, () => assistant.Settings.Permissions);

        // The session runs a tool the model asks for through the runner, so a granted action happens and a
        // refused one is answered with the sentence naming the permission it needed.
        assistant.Tools = agentTools;

        var updates = new GitHubUpdateService(logger);
        var navigation = new NavigationService();

        // The screens read the real services, so a signed-in account opens its repositories and their
        // issues. The shell fills in Navigate and RecordFocus the moment it exists.
        var screenContext = new ScreenContext(runner, logger, logger, repositories, issues, auth, tokens, code, actions, releases, downloads, notifications, settings, toasts, profiles, edits, search, social, pullRequests, organizations, security, assistant, agentTools, actionDownloads, releaseWrites, repositoryWrites, uploads, discussions, projects, wiki, gists)
        {
            IsSampleSession = sampleData,
            Updates = updates,
        };
        var screens = new ScreenFactory(screenContext);

        // The demo session is an inspection hook for the shell, not a sign-in: it stays available so the
        // screens can be walked through without a GitHub account, and it never shows GitHub data.
        var signIn = new SignInCoordinator(auth, PlaceholderServices.CreateDemoSession(), logger, runner, session);

        return new AppServices(
            logger,
            runner,
            settings,
            tokens,
            announcer,
            auth,
            client,
            repositories,
            issues,
            releases,
            downloads,
            notifications,
            navigation,
            screens,
            signIn,
            toasts,
            watcher,
            updates,
            screenContext);
    }
}
