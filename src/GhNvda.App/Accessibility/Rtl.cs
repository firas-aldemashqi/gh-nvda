using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using GhNvda.Contracts.Localization;

namespace GhNvda.App.Accessibility;

/// <summary>
/// Applies the app's direction once, at startup, to the things WPF keeps outside the visual tree:
/// the text engine's language, the thread culture, and every window the app opens.
///
/// WPF reads the paragraph base direction of a text run from <c>FlowDirection</c>, and the shaping,
/// the typography and the number substitution from <c>FrameworkElement.Language</c>. Leaving
/// <c>Language</c> at its default <c>en-US</c> leaves the text engine formatting Arabic as if it were
/// English, and leaving the culture at the machine's default makes any number or date formatted by a
/// framework path come out in that machine's convention instead of the app's. Both are set here, in
/// one place, before the first window exists.
///
/// The direction itself is also set explicitly on every window and every screen root in XAML, so no
/// surface depends on inheriting it from one window. This class covers what XAML cannot: the
/// metadata default for elements built in C#, and the windows the code creates.
/// </summary>
public static class Rtl
{
    private static bool _applied;

    /// <summary>
    /// Sets the UI language, the culture and the WPF metadata default. Safe to call more than once;
    /// only the first call does the work. Call it before any window or element is created.
    /// </summary>
    public static void Apply()
    {
        if (_applied)
        {
            return;
        }

        _applied = true;

        // Every FrameworkElement created in code inherits this language, so a pane or a dialog built
        // in C# shapes and orders its text exactly like one that came from XAML. The metadata can only
        // be set once per process, and a host that has already created an element seals it: the language
        // then stays at its default, which changes shaping and not direction, so the app still starts.
        try
        {
            FrameworkElement.LanguageProperty.OverrideMetadata(
                typeof(FrameworkElement),
                new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(Bidi.UiLanguage)));
        }
        catch (InvalidOperationException)
        {
        }

        // Direction is not overridden here on purpose: WPF seals that metadata in some hosting paths
        // and a startup failure is worse than a missing default. Instead every window and every screen
        // root sets FlowDirection="RightToLeft" in XAML, and Rtl.Apply(Window) sets it on the windows
        // the code creates, so a code-built element still inherits the direction from its root.

        var culture = ArabicFormat.Culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    /// <summary>
    /// Makes a window right-to-left and Arabic before it is shown: direction, language and the
    /// right-to-left reading order of its non-client content. Call it on every window the code creates.
    /// </summary>
    public static void Apply(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        Apply();

        window.FlowDirection = FlowDirection.RightToLeft;
        window.Language = XmlLanguage.GetLanguage(Bidi.UiLanguage);
    }
}
