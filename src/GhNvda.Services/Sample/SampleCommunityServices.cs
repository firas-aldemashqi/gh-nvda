using GhNvda.Contracts.Models;
using GhNvda.Services.Discussions;
using GhNvda.Services.Gists;
using GhNvda.Services.Projects;
using GhNvda.Services.Wiki;

namespace GhNvda.Services.Sample;

/// <summary>
/// The sample session's rows and services for the four community screens: discussions, projects, the wiki and
/// gists. It sits beside <see cref="SampleData"/> and <see cref="SampleServices"/> for the same reason they
/// exist: a screen can be photographed and read with NVDA without a token.
///
/// Everything here is invented. It is not a GitHub account, it is not fetched, and a write answers with the
/// shape the screen expects without persisting anything. The status bar says the session is sample data on
/// every screen of it.
/// </summary>
public static class SampleCommunityData
{
    /// <summary>The categories the sample repository's discussions belong to.</summary>
    public static IReadOnlyList<DiscussionCategory> Categories { get; } = new[]
    {
        new DiscussionCategory("D_kwDOAbc1", "إعلانات", "", "ما ينشره القائمون على المستودع", false),
        new DiscussionCategory("D_kwDOAbc2", "أسئلة وأجوبة", "", "سؤال وجواب عن الاستخدام", true),
        new DiscussionCategory("D_kwDOAbc3", "أفكار", "", "اقتراحات لما يأتي بعد", false),
    };

    /// <summary>The discussions the list shows, most recently updated first.</summary>
    public static IReadOnlyList<DiscussionSummary> Discussions { get; } = new[]
    {
        new DiscussionSummary(
            7,
            "خطة الإصدار القادم وما فيه",
            "إعلانات",
            SampleData.Viewer,
            SampleData.Now.AddDays(-3),
            SampleData.Now.AddHours(-5),
            4,
            false,
            false),
        new DiscussionSummary(
            6,
            "كيف أضبط الاتجاه من اليمين إلى اليسار في نموذج؟",
            "أسئلة وأجوبة",
            "layla",
            SampleData.Now.AddDays(-6),
            SampleData.Now.AddDays(-1),
            6,
            true,
            false),
        new DiscussionSummary(
            5,
            "اقتراح: مفتاح سريع لفتح آخر ملف",
            "أفكار",
            "omar",
            SampleData.Now.AddDays(-9),
            SampleData.Now.AddDays(-2),
            2,
            false,
            false),
    };

    /// <summary>The one discussion the detail screen shows, with its thread flattened in reading order.</summary>
    public static DiscussionDetail Discussion { get; } = new(
        SampleData.RepositoryOwner + "/" + SampleData.RepositoryName,
        "D_kwDOAbc1discussion7",
        7,
        "خطة الإصدار القادم وما فيه",
        "إعلانات",
        SampleData.Viewer,
        SampleData.Now.AddDays(-3),
        SampleData.Now.AddHours(-5),
        "نجمع في هذا النقاش ما سيدخل الإصدار القادم.\n\nالأولوية للوصول: كل شاشة جديدة تُقرأ بـ NVDA قبل أن تُدمج.",
        false,
        false,
        true,
        "https://github.com/firas/qalam/discussions/7",
        new List<DiscussionCommentItem>
        {
            new(
                "DC_kwDOAbc1c1",
                "layla",
                SampleData.Now.AddDays(-2),
                "أضيفوا تصدير السجل إلى ملف، فهو أول ما يطلبه من يبلّغ عن خطأ.",
                false,
                null,
                null),
            new(
                "DC_kwDOAbc1c2",
                SampleData.Viewer,
                SampleData.Now.AddDays(-2).AddHours(3),
                "التصدير في الخطة، وسيكون ملف نصي عادي بلا تنسيق.",
                false,
                "DC_kwDOAbc1c1",
                "layla"),
            new(
                "DC_kwDOAbc1c3",
                "omar",
                SampleData.Now.AddHours(-5),
                "هل يشمل الإصدار شاشة النقاشات نفسها؟",
                false,
                null,
                null),
        },
        3);

    /// <summary>The projects linked to the sample repository.</summary>
    public static IReadOnlyList<ProjectSummary> Projects { get; } = new[]
    {
        new ProjectSummary(
            "PVT_kwDOAbc1project1",
            3,
            "خطة الإصدار 0.4",
            ProjectState.Open,
            false,
            6,
            SampleData.Now.AddDays(-1),
            "https://github.com/users/firas/projects/3"),
        new ProjectSummary(
            "PVT_kwDOAbc1project2",
            2,
            "إصلاحات القارئ الشاشي",
            ProjectState.Closed,
            false,
            11,
            SampleData.Now.AddDays(-20),
            "https://github.com/users/firas/projects/2"),
    };

    /// <summary>The project the detail screen shows.</summary>
    public static ProjectDetail Project { get; } = new(
        "PVT_kwDOAbc1project1",
        3,
        "خطة الإصدار 0.4",
        ProjectState.Open,
        false,
        "كل ما يجب أن يصل قبل الإصدار القادم، مرتبًا بحسب الحالة.",
        "https://github.com/users/firas/projects/3",
        6,
        false,
        new List<string> { "الحالة", "الأولوية", "تاريخ الاستحقاق" });

    /// <summary>The items of the sample project.</summary>
    public static IReadOnlyList<ProjectItem> Items { get; } = new[]
    {
        new ProjectItem(
            "PVTI_kwDOAbc1item1",
            ProjectItemKind.Issue,
            41,
            "تصدير سجل الأخطاء إلى ملف",
            "OPEN",
            false,
            SampleData.Now.AddDays(-1),
            new List<ProjectFieldValue>
            {
                new("الحالة", "قيد التنفيذ"),
                new("الأولوية", "عالية"),
            }),
        new ProjectItem(
            "PVTI_kwDOAbc1item2",
            ProjectItemKind.PullRequest,
            58,
            "إضافة شاشة النقاشات",
            "OPEN",
            false,
            SampleData.Now.AddHours(-8),
            new List<ProjectFieldValue>
            {
                new("الحالة", "قيد المراجعة"),
            }),
        new ProjectItem(
            "PVTI_kwDOAbc1item3",
            ProjectItemKind.DraftIssue,
            null,
            "مراجعة كل الشاشات الجديدة مع NVDA",
            null,
            false,
            SampleData.Now.AddDays(-4),
            new List<ProjectFieldValue>
            {
                new("الحالة", "لم تبدأ"),
            }),
    };

    /// <summary>The wiki pages the sample session lists, with the one the screen opens on.</summary>
    public static WikiSnapshot Wiki { get; } = new(
        SampleData.RepositoryOwner + "/" + SampleData.RepositoryName,
        new[]
        {
            new WikiPageEntry("Home", "Home.md", true),
            new WikiPageEntry("Build", "Build.md", false),
            new WikiPageEntry("Release notes", "Release-notes.md", false),
        },
        new WikiPage(
            SampleData.RepositoryOwner + "/" + SampleData.RepositoryName,
            "Home",
            "# دليل المستودع\n\nهذه صفحة ويكي تجريبية.\n\n## البناء\n\nشغّل build.cmd ثم run.cmd.\n\n## الاختبارات\n\nشغّل dotnet test قبل كل دفع.",
            "https://github.com/firas/qalam/wiki/Home",
            168,
            false));

    /// <summary>The gists the list shows.</summary>
    public static IReadOnlyList<GistSummary> Gists { get; } = new[]
    {
        new GistSummary(
            "aa5a315d61ae9438b18d",
            "مقتطفات من ضبط الاتجاه في WPF",
            true,
            2,
            SampleData.Viewer,
            SampleData.Now.AddDays(-12),
            SampleData.Now.AddDays(-2),
            "https://gist.github.com/firas/aa5a315d61ae9438b18d"),
        new GistSummary(
            "bb5a315d61ae9438b18e",
            "أمر تنظيف السجل",
            false,
            1,
            SampleData.Viewer,
            SampleData.Now.AddDays(-30),
            SampleData.Now.AddDays(-30),
            "https://gist.github.com/firas/bb5a315d61ae9438b18e"),
    };

    /// <summary>The one gist the detail screen shows, with its files.</summary>
    public static GistDetail Gist { get; } = new(
        "aa5a315d61ae9438b18d",
        "مقتطفات من ضبط الاتجاه في WPF",
        true,
        SampleData.Viewer,
        SampleData.Now.AddDays(-12),
        SampleData.Now.AddDays(-2),
        1,
        "https://gist.github.com/firas/aa5a315d61ae9438b18d",
        new List<GistFile>
        {
            new(
                "rtl.cs",
                "// يضبط اتجاه النافذة واللغة قبل أول نص\nRtl.Apply(window);\n",
                false,
                56,
                "C#",
                "https://gist.githubusercontent.com/firas/aa5a315d61ae9438b18d/raw/rtl.cs"),
            new(
                "notes.md",
                "الاتجاه لا يُضبط في XAML وحده: النص المختلط يحتاج أساسًا عربيًا.",
                false,
                64,
                "Markdown",
                "https://gist.githubusercontent.com/firas/aa5a315d61ae9438b18d/raw/notes.md"),
        });
}

/// <summary>The discussion surface of the sample session: categories, the list, one discussion, and the writes.</summary>
public sealed class SampleDiscussions : IDiscussionService
{
    /// <inheritdoc />
    public Task<IReadOnlyList<DiscussionCategory>> GetCategoriesAsync(string owner, string name, CancellationToken ct) =>
        Task.FromResult(SampleCommunityData.Categories);

    /// <inheritdoc />
    public Task<PagedResult<DiscussionSummary>> GetDiscussionsAsync(
        string owner,
        string name,
        DiscussionQuery query,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var rows = SampleCommunityData.Discussions.ToList();

        if (query.CategoryId is { Length: > 0 } categoryId)
        {
            var category = SampleCommunityData.Categories.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, categoryId, StringComparison.Ordinal));

            rows = category is null
                ? new List<DiscussionSummary>()
                : rows.Where(row => string.Equals(row.CategoryName, category.Name, StringComparison.Ordinal)).ToList();
        }

        if (query.Sort == DiscussionSort.Newest)
        {
            rows = rows.OrderByDescending(row => row.CreatedAt).ToList();
        }

        return Task.FromResult(SampleRepositories.Page(query.Request, rows));
    }

    /// <inheritdoc />
    public Task<DiscussionDetail?> GetDiscussionAsync(string owner, string name, int number, CancellationToken ct) =>
        Task.FromResult(number == SampleCommunityData.Discussion.Number ? SampleCommunityData.Discussion : null);

    /// <inheritdoc />
    public Task<CreatedDiscussion> CreateDiscussionAsync(
        string owner,
        string name,
        NewDiscussionDraft draft,
        CancellationToken ct) =>
        Task.FromResult(new CreatedDiscussion(8, "https://github.com/firas/qalam/discussions/8"));

    /// <inheritdoc />
    public Task<CreatedDiscussionComment> AddCommentAsync(
        string discussionId,
        string body,
        string? replyToId,
        CancellationToken ct) =>
        Task.FromResult(new CreatedDiscussionComment(
            "DC_kwDOAbc1sample",
            "https://github.com/firas/qalam/discussions/7#discussioncomment-sample"));
}

/// <summary>The project surface of the sample session: the list, one project and its items.</summary>
public sealed class SampleProjects : IProjectService
{
    /// <inheritdoc />
    public Task<PagedResult<ProjectSummary>> GetProjectsAsync(
        string owner,
        string name,
        PagedRequest request,
        CancellationToken ct) =>
        Task.FromResult(SampleRepositories.Page(request, SampleCommunityData.Projects));

    /// <inheritdoc />
    public Task<ProjectDetail?> GetProjectAsync(string projectId, CancellationToken ct) =>
        Task.FromResult(string.Equals(projectId, SampleCommunityData.Project.Id, StringComparison.Ordinal)
            ? SampleCommunityData.Project
            : null);

    /// <inheritdoc />
    public Task<PagedResult<ProjectItem>> GetItemsAsync(string projectId, PagedRequest request, CancellationToken ct) =>
        Task.FromResult(SampleRepositories.Page(request, SampleCommunityData.Items));
}

/// <summary>
/// The wiki of the sample session: three fixed pages, for every name asked for. A write returns the same
/// fixed wiki, because the sample session is for walking the screens without an account and never pushes
/// anything anywhere.
/// </summary>
public sealed class SampleWiki : IWikiService
{
    /// <inheritdoc />
    public Task<WikiSnapshot> GetSnapshotAsync(string owner, string name, string? pageName, CancellationToken ct) =>
        Task.FromResult(SampleCommunityData.Wiki);

    /// <inheritdoc />
    public Task<WikiSnapshot> CreatePageAsync(
        string owner,
        string name,
        WikiPageDraft draft,
        WikiAuthor author,
        CancellationToken ct) =>
        Task.FromResult(SampleCommunityData.Wiki);

    /// <inheritdoc />
    public Task<WikiSnapshot> UpdatePageAsync(
        string owner,
        string name,
        WikiPageEdit edit,
        WikiAuthor author,
        CancellationToken ct) =>
        Task.FromResult(SampleCommunityData.Wiki);

    /// <inheritdoc />
    public Task<WikiSnapshot> DeletePageAsync(
        string owner,
        string name,
        string pageName,
        WikiAuthor author,
        CancellationToken ct) =>
        Task.FromResult(SampleCommunityData.Wiki);
}

/// <summary>The gist surface of the sample session: the list, one gist, and the two writes.</summary>
public sealed class SampleGists : IGistService
{
    /// <inheritdoc />
    public Task<PagedResult<GistSummary>> GetGistsAsync(PagedRequest request, CancellationToken ct) =>
        Task.FromResult(SampleRepositories.Page(request, SampleCommunityData.Gists));

    /// <inheritdoc />
    public Task<GistDetail> GetGistAsync(string gistId, CancellationToken ct) =>
        Task.FromResult(SampleCommunityData.Gist);

    /// <inheritdoc />
    public Task<GistDetail> CreateGistAsync(GistDraft draft, CancellationToken ct) =>
        Task.FromResult(SampleCommunityData.Gist);

    /// <inheritdoc />
    public Task<GistDetail> UpdateGistAsync(GistEdit edit, CancellationToken ct) =>
        Task.FromResult(SampleCommunityData.Gist);
}
