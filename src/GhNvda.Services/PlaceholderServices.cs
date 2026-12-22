using GhNvda.Services.Auth;

namespace GhNvda.Services;

/// <summary>
/// What is left of the placeholder era: the demo session.
///
/// WP1, WP2 and WP3 landed, so sign-in, the API client, the repository service and the issue service
/// are real, the four placeholder switches are gone, and the placeholder client, repository service,
/// issue service and in-memory token store were deleted with them.
///
/// The demo session stays because it is how the screens are inspected without a GitHub account; the CI
/// screenshot job drives it with <c>--demo</c>. It is not a GitHub sign-in and never pretends to be one:
/// it returns no data, and the shell announces it as a demo session.
/// </summary>
public static class PlaceholderServices
{
    /// <summary>
    /// The demo session, or null when it should not be offered. Returning null removes the demo button
    /// from the sign-in screen and the <c>--demo</c> hook with it.
    /// </summary>
    public static PlaceholderAuthService? CreateDemoSession() => new PlaceholderAuthService();
}
