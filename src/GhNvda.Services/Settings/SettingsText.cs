using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Settings;

/// <summary>One setting the settings screen shows a row for. One member per value in <c>IAppSettings</c>.</summary>
public enum SettingsOption
{
    /// <summary>Which section the app opens on.</summary>
    StartSection,

    /// <summary>Whether a new event raises a Windows notification.</summary>
    WindowsNotifications,

    /// <summary>Whether a download's milestones are spoken.</summary>
    AnnounceProgress,

    /// <summary>How many days of log files are kept.</summary>
    LogRetentionDays,
}

/// <summary>
/// One choice in the section the app opens on: the screen id the shell navigates to, and the Arabic name
/// of that section as the sidebar shows it.
/// </summary>
public sealed record StartSectionChoice(string ScreenId, string Name);

/// <summary>
/// Every Arabic sentence the settings screen shows or speaks, in one place, so the wording is tested
/// without a window and the screen holds no text of its own.
///
/// The shape of a row is fixed: a name that says which setting it is, a state that says its current
/// value, and one automation name that carries both, so a reader who lands on a control hears the whole
/// fact without asking the status bar. Every announcement is one sentence with a verb, and the sentence
/// that reports a save names the setting and its new value, because a blind user has no other way to
/// learn that the change landed.
/// </summary>
public static class SettingsText
{
    /// <summary>The retention choices, in days. Every one of them is a value the log store accepts.</summary>
    public static IReadOnlyList<int> LogRetentionChoices { get; } = new[] { 7, 14, 30 };

    /// <summary>The name of the setting, as a label and as the first half of its automation name.</summary>
    public static string Name(SettingsOption option) => option switch
    {
        SettingsOption.StartSection => Ar.Settings.Option.StartSection,
        SettingsOption.WindowsNotifications => Ar.Settings.Option.Notifications,
        SettingsOption.AnnounceProgress => Ar.Settings.A11y.AnnounceProgress.Label,
        SettingsOption.LogRetentionDays => Ar.Settings.Option.LogRetention,
        _ => Ar.Settings.Option.StartSection,
    };

    /// <summary>One sentence that says what the setting does, used as the control's help text.</summary>
    public static string Help(SettingsOption option) => option switch
    {
        SettingsOption.StartSection => Ar.Settings.Help.StartSection,
        SettingsOption.WindowsNotifications => Ar.Settings.Help.Notifications,
        SettingsOption.AnnounceProgress => Ar.Settings.A11y.AnnounceProgress.Help,
        SettingsOption.LogRetentionDays => Ar.Settings.Help.LogRetention,
        _ => Ar.Settings.Help.StartSection,
    };

    /// <summary>The state word for a switch: on or off.</summary>
    public static string EnabledState(bool enabled) => enabled ? Ar.Settings.Value.On : Ar.Settings.Value.Off;

    /// <summary>The state of a retention choice, with the unit spelled out and Latin digits only.</summary>
    public static string RetentionState(int days) => Strings.Format(
        days <= 10 ? Ar.Settings.Value.DaysPlural : Ar.Settings.Value.DaysMany,
        Bidi.IsolateNumber(NumberText.Format(days)));

    /// <summary>
    /// The one automation name of a row: the setting and its current value in one phrase, so the control
    /// never reads as a bare label with the value hidden somewhere else.
    /// </summary>
    public static string Row(SettingsOption option, string state) =>
        Strings.Format(Ar.Common.Label.Line, Name(option), state);

    /// <summary>
    /// The sentence spoken after a save: what changed and what it is now. The retention is the one setting
    /// the log store reads at startup, so its sentence says when it takes effect instead of implying it
    /// already did.
    /// </summary>
    public static string Saved(SettingsOption option, string state) => Strings.Format(
        option == SettingsOption.LogRetentionDays
            ? Ar.Settings.Announce.SavedNextStart
            : Ar.Settings.Announce.Saved,
        Name(option),
        state);

    /// <summary>The sentence spoken when the file could not be written and the value stayed as it was.</summary>
    public static string SaveFailed(SettingsOption option) =>
        Strings.Format(Ar.Settings.Announce.SaveFailed, Name(option));

    /// <summary>The sentence spoken after every setting went back to its default.</summary>
    public static string ResetDone() => Ar.Settings.Announce.Reset;

    /// <summary>The sentence spoken when the defaults could not be written, so nothing changed.</summary>
    public static string ResetFailed() => Ar.Settings.Announce.ResetFailed;

    /// <summary>
    /// The choice a stored screen id names, or the first choice when the id is empty or unknown. An id the
    /// screen no longer offers must never leave the picker blank: the user would hear a setting with no
    /// value at all.
    /// </summary>
    public static StartSectionChoice ResolveStartSection(string? screenId, IReadOnlyList<StartSectionChoice> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);

        if (choices.Count == 0)
        {
            throw new ArgumentException("The settings screen needs at least one section to open on.", nameof(choices));
        }

        foreach (var choice in choices)
        {
            if (string.Equals(choice.ScreenId, screenId, StringComparison.Ordinal))
            {
                return choice;
            }
        }

        return choices[0];
    }
}
