using GhNvda.App.Shell;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Composition;
using GhNvda.App.Controls;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Auth;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;

namespace GhNvda.App.Screens.SignIn;

/// <summary>
/// The sign-in screen. It drives the sign-in coordinator and nothing else: no HTTP, no token handling,
/// no storage. Every step of the device flow arrives as a reported state, so the screen shows and
/// announces exactly what the service said, and a failure is shown, spoken and logged.
/// </summary>
public partial class SignInView : UserControl, IScreen, ILayoutRegions
{
    private readonly AppServices _services;
    private CancellationTokenSource? _flow;

    /// <summary>Creates the screen over the composed services.</summary>
    public SignInView(AppServices services)
    {
        _services = services;

        InitializeComponent();

        LayoutRegions = new[]
        {
            new LayoutRegion("SignInRegion", SignInRegion),
            new LayoutRegion("StatusRegion", StatusPane),
        };

        Localize();
        Wire();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <summary>Raised once, with the account, when a sign-in succeeds.</summary>
    public event Action<AccountInfo>? SignedIn;

    /// <inheritdoc />
    public string ScreenId => "auth.signIn";

    /// <inheritdoc />
    public string AccessibleName => Ar.Auth.SignIn.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>();

    /// <summary>
    /// The two regions this screen shows, so the layout report describes the sign-in window as it is
    /// rather than finding nothing: the form, and the status pane under it.
    /// </summary>
    public IReadOnlyList<LayoutRegion> LayoutRegions { get; }

    /// <summary>Puts focus on the primary action.</summary>
    public void FocusFirstElement() => ConnectButton.Focus();

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct) => Task.CompletedTask;

    private void Localize()
    {
        TitleText.Text = Ar.Auth.SignIn.Title;
        IntroPane.SetReadableText(Ar.Auth.SignIn.Body);
        // The heading, then one line per scope the app asks for. The list comes from AuthScopes, so the
        // screen and the request cannot disagree, and every line is a sentence in Arabic.
        ScopesPane.SetReadableText(ScopeText.Section(AuthScopes.PersonalAccount));

        ConnectButton.Content = Ar.Auth.SignIn.Button;
        AutomationProperties.SetName(ConnectButton, Ar.Auth.SignIn.Button);

        DeviceInstructionsText.Text = Ar.Device.Body;
        AutomationProperties.SetName(CodePane, Ar.Device.Code.Label);

        CopyCodeButton.Content = Ar.Device.Code.Copy;
        AutomationProperties.SetName(CopyCodeButton, Ar.Device.Code.Copy);

        OpenPageButton.Content = Ar.Device.OpenBrowser;
        AutomationProperties.SetName(OpenPageButton, Ar.Device.OpenBrowser);

        CancelButton.Content = Ar.Device.Cancel;
        AutomationProperties.SetName(CancelButton, Ar.Device.Cancel);

        ManualHeading.Text = Ar.Auth.SignIn.Manual;
        TokenHelpText.Text = Ar.Auth.SignIn.Token.Help;
        AutomationProperties.SetName(TokenBox, Ar.Auth.SignIn.Token.Label);
        AutomationProperties.SetHelpText(TokenBox, Ar.Auth.SignIn.Token.Help);

        TokenButton.Content = Ar.Auth.SignIn.Token.Submit;
        AutomationProperties.SetName(TokenButton, Ar.Auth.SignIn.Token.Submit);

        DemoButton.Content = Ar.Auth.Demo.Button;
        AutomationProperties.SetName(DemoButton, Ar.Auth.Demo.Button);
        AutomationProperties.SetHelpText(DemoButton, Ar.Auth.Demo.Help);
        DemoButton.Visibility = _services.SignIn.SupportsDemoSession ? Visibility.Visible : Visibility.Collapsed;

        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);
    }

    private void Wire()
    {
        ConnectButton.Click += (_, _) => _ = StartDeviceFlowAsync();
        CancelButton.Click += (_, _) => CancelFlow();
        CopyCodeButton.Click += (_, _) => CopyCode();
        OpenPageButton.Click += (_, _) => OpenVerificationPage();
        TokenButton.Click += (_, _) => _ = UseTokenAsync();
        DemoButton.Click += (_, _) => _ = EnterDemoAsync();
    }

    private async Task StartDeviceFlowAsync()
    {
        CancelFlow();
        _flow = new CancellationTokenSource();

        DevicePanel.Visibility = Visibility.Visible;
        ShowStatus(Ar.Auth.SignIn.Waiting);
        SetBusy(true);

        var progress = new Progress<DeviceFlowState>(OnDeviceState);

        try
        {
            var result = await _services.SignIn.ConnectAsync(progress, _flow.Token).ConfigureAwait(true);
            Finish(result);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task UseTokenAsync()
    {
        var token = TokenBox.Password;

        if (string.IsNullOrWhiteSpace(token))
        {
            ShowStatus(Ar.Auth.SignIn.Token.Required);
            TokenBox.Focus();
            return;
        }

        SetBusy(true);

        try
        {
            var result = await _services.SignIn.UseTokenAsync(token, CancellationToken.None).ConfigureAwait(true);
            Finish(result);
        }
        finally
        {
            SetBusy(false);
            TokenBox.Clear();
        }
    }

    private async Task EnterDemoAsync()
    {
        SetBusy(true);

        try
        {
            var result = await _services.SignIn.EnterDemoAsync(CancellationToken.None).ConfigureAwait(true);
            Finish(result);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void Finish(AuthResult result)
    {
        if (result.Succeeded && result.Account is { } account)
        {
            var text = Strings.Format(Ar.Auth.SignIn.Success, Bidi.Isolate(account.DisplayLabel));
            ShowStatus(text);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));
            SignedIn?.Invoke(account);
            return;
        }

        var error = result.Error ?? GitHubError.Create(GitHubErrorKind.Unknown, "auth", "No error was reported.");
        var message = ErrorText.Body(error);

        ShowStatus(message);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
        ErrorDialog.Show(Window.GetWindow(this), error);
    }

    private void OnDeviceState(DeviceFlowState state)
    {
        switch (state.Kind)
        {
            case DeviceFlowStateKind.Starting:
                ShowStatus(Ar.Auth.SignIn.Waiting);
                break;

            case DeviceFlowStateKind.CodeReady:
                DevicePanel.Visibility = Visibility.Visible;
                CodePane.SetReadableText(state.UserCode ?? string.Empty);
                ExpiresText.Text = Strings.Format(Ar.Device.Polling.Countdown, state.PollIntervalSeconds ?? 0);
                ShowStatus(Ar.Device.Polling.Status);
                AnnouncementRequested?.Invoke(
                    this,
                    new AnnouncementRequest(
                        Strings.Format(Ar.A11y.Announce.DeviceCode, state.UserCode ?? string.Empty),
                        AnnouncementPriority.Assertive));
                CopyCodeButton.Focus();
                break;

            case DeviceFlowStateKind.WaitingForUser:
                ShowStatus(Ar.Device.Polling.Status);
                break;

            case DeviceFlowStateKind.SlowDown:
                ShowStatus(Ar.Device.SlowDown);
                break;

            case DeviceFlowStateKind.Expired:
                ShowStatus(Ar.Device.Expired.Body);
                break;

            case DeviceFlowStateKind.Completed:
                break;

            case DeviceFlowStateKind.Failed:
                ShowStatus(state.Error is { } failure ? ErrorText.Body(failure) : Ar.Device.Error.Body);
                break;
        }
    }

    private void CancelFlow()
    {
        if (_flow is null)
        {
            return;
        }

        _flow.Cancel();
        _flow.Dispose();
        _flow = null;
    }

    private void CopyCode()
    {
        var code = CodePane.Text;

        if (string.IsNullOrWhiteSpace(code))
        {
            return;
        }

        try
        {
            Clipboard.SetText(code);
            ShowStatus(Ar.Device.Code.Copied);
            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(Ar.A11y.Announce.Copied, AnnouncementPriority.Polite));
        }
        catch (Exception exception)
        {
            _services.Logger.Error(LogOperations.AuthDeviceFlow, exception);
        }
    }

    private void OpenVerificationPage()
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://github.com/login/device") { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            _services.Logger.Error(LogOperations.AuthDeviceFlow, exception);
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void SetBusy(bool busy)
    {
        ConnectButton.IsEnabled = !busy;
        TokenButton.IsEnabled = !busy;
        DemoButton.IsEnabled = !busy;
    }
}
