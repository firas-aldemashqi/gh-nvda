using GhNvda.App.Shell;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Navigation;

namespace GhNvda.App.Screens.Placeholder;

/// <summary>
/// The honest stand-in for a section this wave does not build: it says so in Arabic, names the section,
/// and announces the same sentence, so nobody mistakes an empty screen for an empty account.
/// </summary>
public partial class NotBuiltView : UserControl, IScreen
{
    private readonly string _body;

    /// <summary>Creates the screen for one section title.</summary>
    public NotBuiltView(string title)
    {
        InitializeComponent();

        AccessibleName = title;
        _body = Strings.Format(Ar.Empty.NotBuilt.Body, title);

        TitleText.Text = title;
        BodyPane.SetReadableText(_body);
        AutomationProperties.SetName(BodyPane, title);
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => "notBuilt";

    /// <inheritdoc />
    public string AccessibleName { get; }

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>();

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(_body, AnnouncementPriority.Polite));
        return Task.CompletedTask;
    }
}
