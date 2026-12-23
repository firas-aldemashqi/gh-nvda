using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using System.Xml.Linq;

namespace GhNvda.Services.Notifications;

/// <summary>
/// The content of the Windows notification one GitHub notification becomes, and the identity it is shown
/// under. The XML is built here, in a plain .NET project, so its shape is tested on any machine; showing
/// it is the app project's job, because that is the only part that needs Windows.
///
/// Three text lines, in the order a reader hears them: what arrived and from which repository, then the
/// subject's own title, then its type and the time. Every line starts in Arabic except the subject title,
/// which is GitHub's data and stays exactly as GitHub wrote it.
/// </summary>
public static class NotificationToast
{
    /// <summary>
    /// The identity the app's notifications are shown under. The installer registers this id, and the
    /// Start menu shortcut has to carry it as its System.AppUserModel.ID for Windows to accept a toast
    /// from this app; the app only ever reads that registration, never writes it.
    /// </summary>
    public const string AppUserModelId = "GhNvda.GitHub.Client";

    /// <summary>The argument a toast carries, so activating it opens the app on this notification.</summary>
    public const string IdArgument = "notify";

    /// <summary>The toast XML for one notification.</summary>
    public static string BuildXml(NotificationSummary notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var title = string.IsNullOrWhiteSpace(notification.SubjectTitle)
            ? Ar.Common.Unknown
            : notification.SubjectTitle;

        var document = new XDocument(
            new XElement(
                "toast",
                new XAttribute("launch", LaunchArgument(notification.Id)),
                new XAttribute("activationType", "foreground"),
                new XElement(
                    "visual",
                    new XElement(
                        "binding",
                        new XAttribute("template", "ToastGeneric"),
                        new XElement("text", Strings.Format(Ar.Notify.Toast.From, Bidi.Isolate(notification.RepositoryFullName))),
                        new XElement("text", title),
                        new XElement(
                            "text",
                            Strings.Format(
                                Ar.Notify.Toast.Meta,
                                NotificationText.TypeName(notification.SubjectType),
                                Bidi.Isolate(DateText.Format(notification.UpdatedAt))))))));

        return document.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>The launch argument that names one notification.</summary>
    public static string LaunchArgument(string id) => IdArgument + "=" + id;

    /// <summary>
    /// Reads the notification id back out of a toast's argument string, which Windows hands back as the
    /// key=value pairs that were put in. Returns null when this toast was not one of ours.
    /// </summary>
    public static string? ReadId(string? argument)
    {
        if (string.IsNullOrWhiteSpace(argument))
        {
            return null;
        }

        foreach (var pair in argument!.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);

            if (parts.Length == 2 && string.Equals(parts[0], IdArgument, StringComparison.Ordinal) && parts[1].Length > 0)
            {
                return parts[1];
            }
        }

        return null;
    }
}
