using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Repositories;

/// <summary>
/// Every Arabic sentence the repository-writing screens show, built in one place so it can be tested
/// without a window. The permission names live here too: GitHub answers a role such as <c>write</c>, and a
/// Latin word on an Arabic screen is the one thing this app never shows, so the five the app offers have
/// one Arabic name each and anything else is said to be a permission the app does not recognise.
/// </summary>
public static class RepositoryWriteText
{
    /// <summary>The longest repository name GitHub accepts.</summary>
    public const int MaxNameLength = 100;

    /// <summary>The longest topic GitHub accepts.</summary>
    public const int MaxTopicLength = 50;

    /// <summary>
    /// True when the name can be sent. GitHub accepts Latin letters, digits, the hyphen, the underscore
    /// and the full stop, and refuses a name that is only dots. The rule is stated in Arabic on the form
    /// before the button is pressed, because GitHub's own refusal arrives after a confirmation.
    /// </summary>
    public static bool IsUsableName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var trimmed = name.Trim();

        if (trimmed.Length > MaxNameLength || trimmed.Trim('.').Length == 0)
        {
            return false;
        }

        foreach (var character in trimmed)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// True when the topic can be sent. GitHub accepts letters, digits and the hyphen, up to fifty
    /// characters, and a topic is one word: a space is what turns one topic into a list of words.
    /// </summary>
    public static bool IsUsableTopic(string? topic)
    {
        if (string.IsNullOrWhiteSpace(topic))
        {
            return false;
        }

        var trimmed = topic.Trim();

        if (trimmed.Length > MaxTopicLength)
        {
            return false;
        }

        foreach (var character in trimmed)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '-')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The Arabic name of one permission GitHub reports or the app offers.</summary>
    public static string PermissionLabel(string? permission) => permission switch
    {
        RepositoryPermissions.Pull => Ar.Repo.Write.Permission.Pull,
        RepositoryPermissions.Triage => Ar.Repo.Write.Permission.Triage,
        RepositoryPermissions.Push => Ar.Repo.Write.Permission.Push,
        RepositoryPermissions.Maintain => Ar.Repo.Write.Permission.Maintain,
        RepositoryPermissions.Admin => Ar.Repo.Write.Permission.Admin,
        _ => Ar.Repo.Write.Permission.Unknown,
    };

    /// <summary>The five permissions the app offers, weakest first, each with the Arabic name it reads as.</summary>
    public static IReadOnlyList<PermissionChoice> PermissionChoices { get; } = RepositoryPermissions.All
        .Select(permission => new PermissionChoice(permission, PermissionLabel(permission)))
        .ToList();

    /// <summary>The Arabic name for one permission value, or the value itself when it is not one of the five.</summary>
    public static string ChoiceLabel(string permission) => PermissionLabel(permission);

    /// <summary>
    /// One collaborator row as a reader hears it: the account, then the permission in words. A permission
    /// the app does not recognise is said to be unrecognised rather than printed in Latin.
    /// </summary>
    public static string DescribeCollaborator(CollaboratorInfo collaborator)
    {
        ArgumentNullException.ThrowIfNull(collaborator);

        return Strings.Format(
            Ar.Repo.Write.Collab.Item,
            Bidi.Isolate(collaborator.Login),
            PermissionLabel(collaborator.Permission));
    }

    /// <summary>The question asked before a repository is created.</summary>
    public static string ConfirmCreate(NewRepositoryDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var lines = new List<string>
        {
            Strings.Format(Ar.Repo.Write.NewConfirmBody, Bidi.Isolate(draft.Name.Trim())),
        };

        if (draft.IsPrivate)
        {
            lines.Add(Ar.Repo.Write.NewConfirmPrivate);
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>What a reader hears after a repository is created.</summary>
    public static string Created(RepositorySummary repository)
    {
        ArgumentNullException.ThrowIfNull(repository);

        return Strings.Format(Ar.Repo.Write.New.Created, Bidi.Isolate(repository.FullName));
    }

    /// <summary>The question asked before a repository is forked, naming the fork when the reader chose a name.</summary>
    public static string ConfirmFork(string fullName, string? forkName)
    {
        var sentence = Strings.Format(Ar.Repo.Write.Fork.Confirm, Bidi.Isolate(fullName));

        return string.IsNullOrWhiteSpace(forkName)
            ? sentence
            : sentence + Environment.NewLine + Strings.Format(Ar.Repo.Write.NewConfirmBody, Bidi.Isolate(forkName!.Trim()));
    }

    /// <summary>What a reader hears after a fork is created, including the part that takes a while.</summary>
    public static string Forked(RepositorySummary repository)
    {
        ArgumentNullException.ThrowIfNull(repository);

        return Strings.Format(Ar.Repo.Write.Fork.Created, Bidi.Isolate(repository.FullName))
            + Environment.NewLine
            + Ar.Repo.Write.Fork.Pending;
    }

    /// <summary>
    /// The question asked before the settings are saved. The visibility line is only there when the
    /// visibility changes, because making a repository public is the one change here other people notice.
    /// </summary>
    public static string ConfirmSettings(RepositorySettingsChange change, bool visibilityChanged)
    {
        ArgumentNullException.ThrowIfNull(change);

        var lines = new List<string> { Ar.Repo.Write.Settings.ConfirmBody };

        if (visibilityChanged)
        {
            lines.Add(change.IsPrivate ? Ar.Repo.Write.Settings.ConfirmPrivate : Ar.Repo.Write.Settings.ConfirmPublic);
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>The question asked before a collaborator is added or their permission is changed.</summary>
    public static string ConfirmCollaborator(string login, string permission) =>
        Strings.Format(
            Ar.Repo.Write.Collab.AddConfirm,
            Bidi.Isolate(login),
            PermissionLabel(permission));

    /// <summary>The question asked before a collaborator is removed.</summary>
    public static string ConfirmRemoveCollaborator(string login, string fullName) =>
        Strings.Format(
            Ar.Repo.Write.Collab.RemoveConfirm,
            Bidi.Isolate(login),
            Bidi.Isolate(fullName));

    /// <summary>What a reader hears after a collaborator is added or their permission is changed.</summary>
    public static string CollaboratorSaved(string login, string permission) =>
        Strings.Format(
            Ar.Repo.Write.Collab.Added,
            Bidi.Isolate(login),
            PermissionLabel(permission));

    /// <summary>What a reader hears after a collaborator's permission is changed.</summary>
    public static string CollaboratorChanged(string login, string permission) =>
        Strings.Format(
            Ar.Repo.Write.Collab.Changed,
            Bidi.Isolate(login),
            PermissionLabel(permission));

    /// <summary>What a reader hears after a collaborator is removed.</summary>
    public static string CollaboratorRemoved(string login) =>
        Strings.Format(Ar.Repo.Write.Collab.Removed, Bidi.Isolate(login));

    /// <summary>The count line after the collaborator list loads.</summary>
    public static string CollaboratorCount(int count) =>
        Strings.Format(Ar.Repo.Write.Collab.Loaded, NumberText.Format(count));

    /// <summary>The topic count line after the settings load.</summary>
    public static string TopicCount(int count) =>
        Strings.Format(Ar.Repo.Write.Settings.Loaded, NumberText.Format(count));
}

/// <summary>One permission the form offers: the value GitHub takes, and the Arabic name it reads as.</summary>
public sealed record PermissionChoice(string Value, string Label)
{
    /// <summary>What a combo box shows for this choice.</summary>
    public override string ToString() => Label;
}
