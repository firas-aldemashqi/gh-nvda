using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Repositories;

/// <summary>
/// The one Arabic sentence a repository row is read as. It is built here, not in the screen, so the
/// wording can be tested without a window and every place that lists a repository reads the same.
/// </summary>
public static class RepositoryText
{
    /// <summary>The accessible name of one repository row.</summary>
    public static string Describe(RepositorySummary repository)
    {
        ArgumentNullException.ThrowIfNull(repository);

        var visibility = repository.IsPrivate
            ? Ar.Repo.List.Visibility.Private
            : Ar.Repo.List.Visibility.Public;

        // The full name, the branch-like words and the date are Latin runs inside an Arabic sentence:
        // isolating them keeps their own order and stops the sentence around them from moving them.
        return Strings.Format(
            Ar.Repo.List.Item.A11y,
            Bidi.Isolate(repository.FullName),
            visibility,
            Bidi.Isolate(DateText.Format(repository.UpdatedAt)));
    }

    /// <summary>The element id a screen restores focus to for this repository.</summary>
    public static string FocusId(RepositorySummary repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return "repo:" + NumberText.Format(repository.Id);
    }
}
