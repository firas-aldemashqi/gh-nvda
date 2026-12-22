using System.Windows;
using GhNvda.App.Accessibility;
using GhNvda.App.Screens;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Navigation;
using GhNvda.Services;
using GhNvda.Services.Api;
using GhNvda.Services.Auth;
using GhNvda.Services.Credentials;
using GhNvda.Services.Issues;
using GhNvda.Services.Logging;
using GhNvda.Services.Navigation;
using GhNvda.Services.Repositories;
using GhNvda.Services.Settings;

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
        INavigationService navigation,
        IScreenFactory screens,
        ISignInCoordinator signIn,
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
        Navigation = navigation;
        Screens = screens;
        SignIn = signIn;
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

    /// <summary>What every screen is handed: the services it reads, navigation and focus recording.</summary>
    public ScreenContext ScreenContext { get; }

    /// <summary>Where the app is and how it got there.</summary>
    public INavigationService Navigation { get; }

    /// <summary>Builds the screen for a navigation entry.</summary>
    public IScreenFactory Screens { get; }

    /// <summary>The sign-in flow the sign-in view drives.</summary>
    public ISignInCoordinator SignIn { get; }

    /// <summary>Builds everything once. Call it on the UI thread, before the first window.</summary>
    public static AppServices Create()
    {
        var logger = new FileLogStore(AppPaths.LogDirectory);
        var runner = new OperationRunner(logger);
        var settings = new JsonAppSettings(AppPaths.SettingsFile);
        var announcer = new UiAutomationAnnouncer(() => Application.Current?.MainWindow);

        // The last signed-in account lives in the settings file and everything that reads the session
        // needs it before the first window exists. One small file, read here rather than raced.
        settings.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();

        // WP1: the token is DPAPI-encrypted, per user, one file per account under %LOCALAPPDATA%.
        var tokens = new ProtectedFileTokenStore(AppPaths.CredentialsDirectory, new DpapiSecretProtector());

        // The OAuth client id is configuration, never a literal in the source: BUILD.md explains how to
        // register the app. A missing id is reported in Arabic instead of failing somewhere deeper.
        var oauth = GitHubOAuthOptions.FromEnvironment();

        var auth = new GitHubAuthService(oauth, tokens, settings, logger);
        var session = new GitHubTokenSession(oauth, tokens, settings, logger);

        // WP2: one HTTP layer, one classifier, one retry policy, one rate-limit snapshot.
        var client = new GitHubApiClient(session, runner, logger);
        var repositories = new GitHubRepositoryService(client);
        var issues = new GitHubIssueService(client);

        var navigation = new NavigationService();

        // The screens read the real services, so a signed-in account opens its repositories and their
        // issues. The shell fills in Navigate and RecordFocus the moment it exists.
        var screenContext = new ScreenContext(runner, logger, logger, repositories, issues);
        var screens = new ScreenFactory(screenContext);

        // The demo session is an inspection hook for the shell, not a sign-in: it stays available so the
        // screens can be walked through without a GitHub account, and it never shows GitHub data.
        var signIn = new SignInCoordinator(auth, PlaceholderServices.CreateDemoSession(), logger, runner);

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
            navigation,
            screens,
            signIn,
            screenContext);
    }
}
