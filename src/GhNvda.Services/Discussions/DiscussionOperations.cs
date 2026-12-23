using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Discussions;

/// <summary>
/// The operation ids the discussion screens log under. The value is what the log file stores, so it never
/// changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
///
/// Each write has its own id: a failure while starting a discussion and a failure while commenting are two
/// different problems for the person reading the log.
/// </summary>
public static class DiscussionOperations
{
    /// <summary>Loading the discussions of one repository.</summary>
    public const string List = LogOperations.DiscussionList;

    /// <summary>Loading one discussion with its thread.</summary>
    public const string Detail = LogOperations.DiscussionDetail;

    /// <summary>Loading the categories the new-discussion form offers.</summary>
    public const string Compose = LogOperations.DiscussionCompose;

    /// <summary>Starting one discussion.</summary>
    public const string Create = LogOperations.DiscussionCreate;

    /// <summary>Adding one comment, or one reply, to a discussion.</summary>
    public const string Comment = LogOperations.DiscussionComment;
}
