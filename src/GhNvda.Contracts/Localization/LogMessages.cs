namespace GhNvda.Contracts.Localization;

/// <summary>
/// The catalog keys the log writes. An entry stores the key and its arguments, not the finished Arabic
/// sentence, so the reader renders it in today's wording and the file stays small.
///
/// These are keys, not text: the values live in Resources/strings.ar.json and are read with
/// <see cref="Strings.Get"/>. A key here that the catalog does not define fails StringCatalogTests.
/// </summary>
public static class LogMessages
{
    /// <summary>The app started.</summary>
    public const string AppStarted = "Log.Message.AppStarted";

    /// <summary>The app closed.</summary>
    public const string AppStopped = "Log.Message.AppStopped";

    /// <summary>A sign-in succeeded. One argument: the account label.</summary>
    public const string SignedIn = "Log.Message.SignedIn";

    /// <summary>The account signed out.</summary>
    public const string SignedOut = "Log.Message.SignedOut";

    /// <summary>A list finished loading. One argument: the number of rows.</summary>
    public const string Loaded = "Log.Message.Loaded";

    /// <summary>The log was cleared.</summary>
    public const string LogCleared = "Log.Message.LogCleared";

    /// <summary>A service is not implemented in this build.</summary>
    public const string NotConnected = "Log.Message.NotConnected";

    /// <summary>The user cancelled the operation.</summary>
    public const string Cancelled = "Log.Message.Cancelled";

    /// <summary>The demo session opened. One argument: the login.</summary>
    public const string DemoSession = "Log.Message.DemoSession";

    /// <summary>A request is about to be repeated. One argument: the wait in seconds.</summary>
    public const string RetryScheduled = "Log.Message.RetryScheduled";

    /// <summary>An expiring access token was renewed with its refresh token.</summary>
    public const string TokenRefreshed = "Log.Message.TokenRefreshed";

    /// <summary>Notifications were marked as read. One argument: how many.</summary>
    public const string MarkedRead = "Log.Message.MarkedRead";

    /// <summary>New notifications were announced in Windows. One argument: how many.</summary>
    public const string ToastsRaised = "Log.Message.ToastsRaised";

    /// <summary>The Windows-notification switch was turned on.</summary>
    public const string ToastsOn = "Log.Message.ToastsOn";

    /// <summary>The Windows-notification switch was turned off.</summary>
    public const string ToastsOff = "Log.Message.ToastsOff";

    /// <summary>A setting could not be written, so the value it had before is still the one in force.</summary>
    public const string SettingsNotSaved = "Log.Message.SettingsNotSaved";

    /// <summary>An assistant request failed. One argument: the classified failure kind.</summary>
    public const string AssistantFailed = "Log.Message.AssistantFailed";

    /// <summary>Notifications were marked done. One argument: how many.</summary>
    public const string MarkedDone = "Log.Message.MarkedDone";

    /// <summary>The account was unsubscribed from one thread. One argument: the subject title.</summary>
    public const string Unsubscribed = "Log.Message.Unsubscribed";

    /// <summary>An issue's title, body, labels or assignees were changed. One argument: the issue number.</summary>
    public const string IssueEdited = "Log.Message.IssueEdited";

    /// <summary>A sub-issue was added or removed. One argument: the sub-issue number.</summary>
    public const string SubIssueChanged = "Log.Message.SubIssueChanged";

    /// <summary>Security alerts finished loading. One argument: how many.</summary>
    public const string SecurityAlertsLoaded = "Log.Message.SecurityAlertsLoaded";

    /// <summary>Organizations finished loading. One argument: how many.</summary>
    public const string OrganizationsLoaded = "Log.Message.OrganizationsLoaded";

    /// <summary>A previously saved session was restored at startup. One argument: the login.</summary>
    public const string SessionRestored = "Log.Message.SessionRestored";

    /// <summary>A stored token file could not be decrypted or parsed.</summary>
    public const string TokenUnreadable = "Log.Message.TokenUnreadable";

    /// <summary>An update check completed.</summary>
    public const string UpdateChecked = "Log.Message.UpdateChecked";

    /// <summary>A newer release was found. One argument: the latest version.</summary>
    public const string UpdateAvailable = "Log.Message.UpdateAvailable";
}
