using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Auth;

namespace GhNvda.App.Screens.Accounts;

/// <summary>
/// Who this app is signed in as, what the token it holds can do, and the three things that can be done
/// about it: sign out, replace the token, or remove the account.
///
/// The token itself is never shown and never announced. The panel describes it: its scopes, when it
/// expires, and the fact that it is stored encrypted on this machine. Everything on screen comes from the
/// catalog, and every row is one sentence for a screen reader.
/// </summary>
public partial class AccountsView : UserControl, IScreen
{
    private readonly ScreenContext _context;

    /// <summary>Creates the panel over the services the shell composed.</summary>
    public AccountsView(ScreenContext context)
    {
        _context = context;

        InitializeComponent();

        TitleText.Text = Ar.Accounts.Title;
        CurrentHeader.Text = Ar.Accounts.Section.Current;
        TokenHeader.Text = Ar.Accounts.Section.Token;
        ActionsHeader.Text = Ar.Accounts.Section.Actions;

        AutomationProperties.SetName(this, AccessibleName);
        AutomationProperties.SetName(AccountRows, Ar.Accounts.Section.Current);
        AutomationProperties.SetName(TokenRows, Ar.Accounts.A11y.Token);
        AutomationProperties.SetName(ActionsPanel, Ar.Accounts.A11y.Actions);

        SignOutButton.Content = Ar.Accounts.Action.SignOut;
        ReplaceButton.Content = Ar.Accounts.Action.ReplaceToken;
        RemoveButton.Content = Ar.Accounts.Action.Remove;

        AutomationProperties.SetName(SignOutButton, Ar.Accounts.Action.SignOut);
        AutomationProperties.SetName(ReplaceButton, Ar.Accounts.Action.ReplaceToken);
        AutomationProperties.SetName(RemoveButton, Ar.Accounts.Action.Remove);

        SignOutButton.Click += (_, _) => _ = LeaveAsync(Ar.Accounts.SignOut.Done);
        ReplaceButton.Click += (_, _) => _ = LeaveAsync(Ar.Accounts.Replace.Done);
        RemoveButton.Click += (_, _) => _ = RemoveAsync();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <summary>Raised when this machine no longer holds an account and the app has to sign in again.</summary>
    public event EventHandler? SignedOut;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.Accounts;

    /// <inheritdoc />
    public string AccessibleName => Ar.Accounts.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>();

    /// <inheritdoc />
    public async Task LoadAsync(CancellationToken ct)
    {
        AccountRows.Children.Clear();
        TokenRows.Children.Clear();

        var account = _context.Account;

        if (account is null)
        {
            NoteText.Text = Ar.Accounts.Empty;
            ActionsPanel.IsEnabled = false;
            Announce(Ar.Accounts.Empty);
            return;
        }

        NoteText.Text = Ar.Accounts.Multi.NotYet;
        AccountRows.Children.Add(DescribeAccount(account));
        TokenRows.Children.Add(await DescribeTokenAsync(account).ConfigureAwait(true));

        Announce(Ar.Accounts.Loaded);
    }

    private FrameworkElement DescribeAccount(AccountInfo account)
    {
        var lines = new List<string> { Strings.Format(Ar.Accounts.Login, Bidi.Isolate(account.Login)) };

        if (!string.IsNullOrWhiteSpace(account.DisplayName))
        {
            lines.Add(Strings.Format(Ar.Accounts.DisplayName, Bidi.Isolate(account.DisplayName)));
        }

        if (account.RepositoryCount is { } repositories)
        {
            lines.Add(Strings.Format(Ar.Accounts.Repositories, NumberText.Format(repositories)));
        }

        var spoken = Strings.Format(Ar.Accounts.SignedIn, Bidi.Isolate(account.DisplayLabel))
            + "، " + Ar.Accounts.Badge.SignedIn;

        return InfoRowView.Create(
            Bidi.Isolate(account.DisplayLabel),
            string.Join(Environment.NewLine, lines),
            new[] { Ar.Accounts.Badge.SignedIn },
            spoken);
    }

    /// <summary>
    /// The token, described. Scopes are Latin protocol names and stay as GitHub writes them; the sentence
    /// around them is Arabic and the secret itself never leaves the store.
    /// </summary>
    private async Task<FrameworkElement> DescribeTokenAsync(AccountInfo account)
    {
        StoredToken? token = null;

        try
        {
            token = await _context.Tokens.LoadAsync(GitHubAuthService.AccountIdFor(account.Login)).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _context.Logger.Error(LogOperations.AuthToken, exception);
        }

        if (token is null)
        {
            return InfoRowView.Create(
                Ar.Accounts.Token.NoScopes,
                Ar.Accounts.Token.Missing,
                Array.Empty<string>(),
                Ar.Accounts.Token.Missing);
        }

        var scopes = token.Scopes.Count == 0
            ? Ar.Accounts.Token.NoScopes
            : string.Join("، ", token.Scopes.Select(scope => Bidi.Isolate(scope)));

        var expiry = token.ExpiresAt is { } expiresAt
            ? Strings.Format(Ar.Accounts.Token.Expires, Bidi.Isolate(DateText.Format(expiresAt)))
            : Ar.Accounts.Token.NoExpiry;

        var lines = new List<string>
        {
            Strings.Format(Ar.Accounts.Token.Scopes, scopes),
            expiry,
            Ar.Accounts.Token.Hidden,
        };

        var spoken = Ar.Accounts.Section.Token + "، "
            + Strings.Format(Ar.Accounts.Token.Scopes, scopes) + "، "
            + expiry + "، " + Ar.Accounts.Token.Hidden;

        return InfoRowView.Create(
            Ar.Accounts.Section.Token,
            string.Join(Environment.NewLine, lines),
            token.Scopes.Count == 0 ? new[] { Ar.Accounts.Token.NoScopes } : token.Scopes.ToArray(),
            spoken);
    }

    /// <summary>Signing out and replacing the token are the same act with two sentences: the token goes, and
    /// the app asks who it is again.</summary>
    private async Task LeaveAsync(string done)
    {
        try
        {
            await _context.Auth.SignOutAsync().ConfigureAwait(true);
            Announce(done);
            SignedOut?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception)
        {
            _context.Logger.Error(LogOperations.AuthSignOut, exception);
            Announce(Ar.Error.Unknown.Plain);
        }
    }

    private async Task RemoveAsync()
    {
        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Accounts.Confirm.Remove.Title,
            Ar.Accounts.Confirm.Remove.Body,
            Ar.Accounts.Action.Remove);

        if (!confirmed)
        {
            return;
        }

        await LeaveAsync(Ar.Accounts.Remove.Done).ConfigureAwait(true);
    }

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));
}
