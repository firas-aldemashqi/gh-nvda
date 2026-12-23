using GhNvda.Contracts.Models;

namespace GhNvda.Contracts.Localization;

/// <summary>
/// What the connection field of the status bar says.
///
/// It is derived from what the last exchange with GitHub did, never from a constant. A status bar that says
/// there is no connection while it shows a rate-limit figure that could only have come from a successful
/// call is worse than no field at all: the reader has to decide which of the two to believe, and one of them
/// is the app's own lie.
///
/// Pure, so the three sentences are tested without a window.
/// </summary>
public static class ConnectionText
{
    /// <summary>The sentence for the last exchange, or for the demo session, which never calls GitHub.</summary>
    public static string Describe(ConnectionState state, bool demoSession = false)
    {
        if (demoSession)
        {
            return Ar.App.Status.Offline;
        }

        return state switch
        {
            ConnectionState.Online => Ar.Status.Online,
            ConnectionState.Offline => Ar.App.Status.Offline,
            _ => Ar.Status.ConnectionUnknown,
        };
    }

    /// <summary>The whole field as the status bar shows it: "الاتصال: متصل".</summary>
    public static string Field(ConnectionState state, bool demoSession = false) =>
        Strings.Format(Ar.Status.Connection, Describe(state, demoSession));
}
