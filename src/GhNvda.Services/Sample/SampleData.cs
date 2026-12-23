using GhNvda.Contracts.Models;
using GhNvda.Services.Actions;
using GhNvda.Services.Code;
using GhNvda.Services.Issues;
using GhNvda.Services.Notifications;
using GhNvda.Services.Organizations;
using GhNvda.Services.Security;
using GhNvda.Services.Profiles;
using GhNvda.Services.PullRequests;
using GhNvda.Services.Releases;
using GhNvda.Services.Search;
using GhNvda.Services.Social;

namespace GhNvda.Services.Sample;

/// <summary>
/// The rows the sample session shows, in one place, so a screen that renders nothing is a missing row
/// here rather than a screen that was never opened.
///
/// Everything in this file is invented. It is not a GitHub account, it is not fetched, and nothing here
/// is written back: the sample session exists so the screens can be photographed and read with NVDA
/// without a token, and so a screenshot can prove a list renders rows. The status bar says so on every
/// screen of that session, in Arabic, from <c>App.Sample.Banner</c>.
///
/// The names are plausible rather than placeholder: Arabic descriptions on Latin repository names, the
/// shape a real Arabic-speaking developer's account has. A screen photographed with these rows shows the
/// layout the user will actually see, including long Arabic sentences that wrap.
/// </summary>
public static class SampleData
{
    /// <summary>The login the sample session reports as its viewer.</summary>
    public const string Viewer = "firas";

    /// <summary>The repository the shell opens on, so the sections that need one have one.</summary>
    public const string RepositoryOwner = "firas";

    /// <summary>The repository's own name.</summary>
    public const string RepositoryName = "qalam";

    /// <summary>One fixed moment, so two runs of a screenshot produce the same words.</summary>
    public static DateTimeOffset Now { get; } = new(2026, 12, 22, 21, 40, 0, TimeSpan.FromHours(3));

    /// <summary>The repositories the list shows, most recently updated first.</summary>
    public static IReadOnlyList<RepositorySummary> Repositories { get; } = new[]
    {
        new RepositorySummary(
            101,
            RepositoryOwner,
            RepositoryName,
            "محرر نصوص عربي خفيف، يعمل مع NVDA ويقرأ كل سطر بصوته.",
            false,
            "main",
            "C#",
            128,
            Now.AddMinutes(-18)),
        new RepositorySummary(
            102,
            RepositoryOwner,
            "nvda-addons",
            "إضافات NVDA التي أستخدمها كل يوم، ومعهد الترجمة العربية.",
            false,
            "main",
            "Python",
            42,
            Now.AddDays(-2)),
        new RepositorySummary(
            103,
            RepositoryOwner,
            "hijri-clock",
            "ساعة تقويم هجري لسطح المكتب، بلا اتصال.",
            true,
            "main",
            "C#",
            17,
            Now.AddDays(-6)),
        new RepositorySummary(
            104,
            "sham-collective",
            "sham-radio",
            "قائمة محطات راديو سورية تعمل بلا إنترنت، مع تصنيف بالمحافظة.",
            false,
            "main",
            "JavaScript",
            9,
            Now.AddDays(-11)),
    };

    /// <summary>The issues of the sample repository: two open, one closed.</summary>
    public static IReadOnlyList<IssueSummary> Issues { get; } = new[]
    {
        new IssueSummary(33, "السطر الطويل ينكسر في منتصف الكلمة عند تكبير الخط", IssueState.Open, Viewer, Now.AddHours(-3), new[] { "خلل", "إتاحة" }, 4),
        new IssueSummary(28, "إضافة اختصار لفتح الملف الأخير", IssueState.Open, "salma", Now.AddDays(-1), new[] { "تحسين" }, 2),
        new IssueSummary(21, "ترجمة رسائل الخطأ إلى العربية", IssueState.Closed, Viewer, Now.AddDays(-4), new[] { "توثيق" }, 6),
        new IssueSummary(15, "الحفظ التلقائي يكتب ملفًا مؤقتًا في مجلد المستودع", IssueState.Open, "omar", Now.AddDays(-9), new[] { "خلل" }, 1),
    };

    /// <summary>The comments of issue 33, one of them the viewer's own so the edit action has a target.</summary>
    public static IReadOnlyList<IssueComment> Comments { get; } = new[]
    {
        new IssueComment(Viewer, Now.AddHours(-3), "أفتح الملف وأكبّر الخط إلى 200 بالمئة، فينكسر السطر في منتصف الكلمة.", 9001, true),
        new IssueComment("salma", Now.AddHours(-2), "أراه أيضًا مع الاتجاه من اليمين إلى اليسار، وليس مع نص لاتيني.", 9002, false),
        new IssueComment("omar", Now.AddHours(-1), "المشكلة في التفاف النص عند علامات الترقيم العربية.", 9003, false),
    };

    /// <summary>The notification inbox: unread first.</summary>
    public static IReadOnlyList<NotificationSummary> Notifications { get; } = new[]
    {
        new NotificationSummary("ntf-1", "mention", "السطر الطويل ينكسر في منتصف الكلمة عند تكبير الخط", "firas/qalam", Now.AddMinutes(-25), true, "Issue", "https://github.com/firas/qalam/issues/33"),
        new NotificationSummary("ntf-2", "review_requested", "إضافة اختصار لفتح الملف الأخير", "firas/qalam", Now.AddHours(-5), true, "PullRequest", "https://github.com/firas/qalam/pull/34"),
        new NotificationSummary("ntf-3", "subscribed", "ترجمة رسائل الخطأ إلى العربية", "firas/qalam", Now.AddDays(-2), false, "Issue", "https://github.com/firas/qalam/issues/21"),
        new NotificationSummary("ntf-4", "state_change", "إصدار 0.2.4", "firas/qalam", Now.AddDays(-3), false, "Release", "https://github.com/firas/qalam/releases/tag/v0.2.4"),
    };

    /// <summary>Two releases, the newer one with two files, so the detail has rows and sizes.</summary>
    public static IReadOnlyList<ReleaseInfo> Releases { get; } = new[]
    {
        new ReleaseInfo(
            "v0.2.4",
            "الإصدار 0.2.4",
            false,
            false,
            true,
            Now.AddDays(-3),
            Now.AddDays(-3),
            Viewer,
            "إصلاح التفاف النص، وإضافة محرر الملفات مع مراجعة الفرق قبل الإيداع.",
            new[]
            {
                new ReleaseAsset("GhNvda-0.2.4-setup.exe", 74_303_488, 212, "https://api.github.com/repos/firas/qalam/releases/assets/1"),
                new ReleaseAsset("GhNvda-0.2.4-portable.zip", 58_720_256, 96, "https://api.github.com/repos/firas/qalam/releases/assets/2"),
            },
            2)
        {
            Id = 5001,
        },
        new ReleaseInfo(
            "v0.2.3",
            "الإصدار 0.2.3",
            false,
            true,
            false,
            Now.AddDays(-19),
            Now.AddDays(-19),
            Viewer,
            "إصدار تجريبي: شاشة الإصدارات وتنزيل الملفات.",
            new[]
            {
                new ReleaseAsset("GhNvda-0.2.3-setup.exe", 73_400_320, 41, "https://api.github.com/repos/firas/qalam/releases/assets/3"),
            },
            1)
        {
            Id = 5002,
        },
    };

    /// <summary>The tags of the sample repository.</summary>
    public static IReadOnlyList<TagInfo> Tags { get; } = new[]
    {
        new TagInfo("v0.2.4", "9f1c2ab", Now.AddDays(-3)),
        new TagInfo("v0.2.3", "41d7e60", Now.AddDays(-19)),
        new TagInfo("v0.2.2", "b0c93f1", Now.AddDays(-31)),
    };

    /// <summary>The root of the sample repository's tree: two folders and two files.</summary>
    public static IReadOnlyList<TreeEntry> Tree { get; } = new[]
    {
        new TreeEntry("src", "src", TreeEntryKind.Directory),
        new TreeEntry("docs", "docs", TreeEntryKind.Directory),
        new TreeEntry("BUILD.md", "BUILD.md", TreeEntryKind.File),
        new TreeEntry("README.md", "README.md", TreeEntryKind.File),
    };

    /// <summary>The text of the one file the sample session opens.</summary>
    public const string ReadmeText =
        "# qalam\n\n" +
        "محرر نصوص عربي خفيف لسطح المكتب، يعمل مع NVDA.\n\n" +
        "## ما فيه\n\n" +
        "- يقرأ كل سطر بصوته، ويقول رقم السطر والعمود.\n" +
        "- يحفظ الملف بترميز UTF-8 دائمًا.\n" +
        "- يراجع الفرق قبل الإيداع، ويقول ما أضفته وما حذفته.\n\n" +
        "## البناء\n\n" +
        "شغّل build.cmd ثم run.cmd، ويحتاج .NET 10 فقط.\n";

    /// <summary>The last commit that touched the sample file.</summary>
    public static CommitSummary LastCommit { get; } = new(
        "9f1c2ab",
        "إصلاح التفاف النص في المحرر",
        Viewer,
        Now.AddDays(-3));

    /// <summary>The workflow runs of the sample repository.</summary>
    public static IReadOnlyList<WorkflowRunSummary> Runs { get; } = new[]
    {
        new WorkflowRunSummary(5001, "build", 87, "main", "push", "completed", "success", Now.AddHours(-6), "9f1c2ab"),
        new WorkflowRunSummary(4998, "build", 86, "main", "pull_request", "completed", "failure", Now.AddDays(-1), "41d7e60"),
        new WorkflowRunSummary(4990, "build", 85, "main", "push", "completed", "success", Now.AddDays(-3), "b0c93f1"),
    };

    /// <summary>The jobs of the newest run, with steps, so the run screen has something to read.</summary>
    public static WorkflowRunDetail RunDetail { get; } = new(
        5001,
        "firas/qalam",
        "build",
        87,
        "main",
        "push",
        "completed",
        "success",
        "9f1c2ab",
        1,
        Now.AddHours(-6),
        Now.AddHours(-6).AddMinutes(4),
        new[]
        {
            new WorkflowJob(
                7001,
                "build (windows-latest)",
                "completed",
                "success",
                Now.AddHours(-6),
                Now.AddHours(-6).AddMinutes(3),
                new[]
                {
                    new WorkflowStep(1, "Set up job", "completed", "success"),
                    new WorkflowStep(2, "Restore", "completed", "success"),
                    new WorkflowStep(3, "Build with warnings as errors", "completed", "success"),
                    new WorkflowStep(4, "Test", "completed", "success"),
                }),
            new WorkflowJob(
                7002,
                "screenshots",
                "completed",
                "success",
                Now.AddHours(-6).AddMinutes(3),
                Now.AddHours(-6).AddMinutes(4),
                new[]
                {
                    new WorkflowStep(1, "Set up job", "completed", "success"),
                    new WorkflowStep(2, "Capture the windows", "completed", "success"),
                }),
        });

    /// <summary>
    /// The artifacts the newest sample run left behind: two still alive and one whose life has ended, so
    /// the run screen shows both the row a reader can download and the row that says it cannot be.
    /// </summary>
    public static IReadOnlyList<WorkflowArtifact> Artifacts { get; } = new[]
    {
        new WorkflowArtifact(
            8001,
            "screenshots",
            3145728,
            false,
            Now.AddHours(-6),
            Now.AddDays(24),
            "https://api.github.com/repos/firas/qalam/actions/artifacts/8001/zip"),
        new WorkflowArtifact(
            8002,
            "build-output",
            12582912,
            false,
            Now.AddHours(-6),
            Now.AddDays(24),
            "https://api.github.com/repos/firas/qalam/actions/artifacts/8002/zip"),
        new WorkflowArtifact(
            7990,
            "logs-archive",
            655360,
            true,
            Now.AddDays(-40),
            Now.AddDays(-10),
            "https://api.github.com/repos/firas/qalam/actions/artifacts/7990/zip"),
    };

    /// <summary>The signed-in account's own profile, with counts.</summary>
    public static UserProfile Profile { get; } = new(
        Viewer,
        "فراس",
        "أكتب أدوات عربية لسطح المكتب، وأقرأ الشاشة بـ NVDA.",
        "https://github.com/firas",
        4,
        23,
        11,
        7,
        true);

    /// <summary>The pull requests of the sample repository.</summary>
    public static IReadOnlyList<PullRequestSummary> PullRequests { get; } = new[]
    {
        new PullRequestSummary(34, "إضافة اختصار لفتح الملف الأخير", PullRequestState.Open, false, "salma", Now.AddHours(-5), 3, "shortcut-last-file", "main", ReviewDecision.Required),
        new PullRequestSummary(35, "سطر في التوثيق يشرح الاختصار", PullRequestState.Open, false, "omar", Now.AddHours(-9), 1, "shortcut-docs", "main", ReviewDecision.None),
        new PullRequestSummary(32, "دعم القراءة بصوت أعلى عند فتح ملف", PullRequestState.Open, true, Viewer, Now.AddDays(-2), 2, "louder-open", "main", ReviewDecision.None),
        new PullRequestSummary(31, "ترجمة رسائل الخطأ إلى العربية", PullRequestState.Merged, false, Viewer, Now.AddDays(-4), 5, "arabic-errors", "main", ReviewDecision.Approved),
        new PullRequestSummary(30, "تجربة تفاف النص", PullRequestState.Closed, true, "omar", Now.AddDays(-8), 1, "wrap-experiment", "main", ReviewDecision.None),
    };

    /// <summary>The branches the new-pull-request form offers in the sample session.</summary>
    public static IReadOnlyList<PullRequestBranch> Branches { get; } = new[]
    {
        new PullRequestBranch("main", "9f2c1ab", true),
        new PullRequestBranch("shortcut-docs", "5b3d7c1", false),
        new PullRequestBranch("shortcut-last-file", "41d7e60", false),
    };

    /// <summary>The review conversations of the sample pull request: one open, one resolved.</summary>
    public static IReadOnlyList<PullRequestReviewThread> ReviewThreads { get; } = new[]
    {
        new PullRequestReviewThread(
            "thread-1",
            false,
            false,
            "src/GhNvda.App/Screens/Code/CodeFileView.xaml.cs",
            73,
            new[]
            {
                new PullRequestThreadComment(
                    "omar",
                    Now.AddHours(-3),
                    "الاختصار يعمل، لكن اذكر وجوده في التوثيق أيضًا.",
                    "src/GhNvda.App/Screens/Code/CodeFileView.xaml.cs",
                    73),
            }),
        new PullRequestReviewThread(
            "thread-2",
            true,
            false,
            "docs/uia-tree-code.md",
            41,
            new[]
            {
                new PullRequestThreadComment(
                    Viewer,
                    Now.AddHours(-2),
                    "أضفت السطر إلى ملف شجرة إمكانية الوصول.",
                    "docs/uia-tree-code.md",
                    41),
            }),
    };

    /// <summary>Who the sample pull request asks for a review.</summary>
    public static IReadOnlyList<PullRequestReviewer> RequestedReviewers { get; } = new[]
    {
        PullRequestReviewer.User("omar"),
    };

    /// <summary>Who could be asked for a review in the sample repository.</summary>
    public static PullRequestReviewerCandidates ReviewerCandidates { get; } = new(
        new[] { "salma", "omar" },
        new[] { "core" });

    /// <summary>One pull request in full: conversation, reviews, commits and a diff to read.</summary>
    public static PullRequestDetail PullRequestDetail { get; } = new(
        "firas/qalam",
        34,
        "إضافة اختصار لفتح الملف الأخير",
        "يفتح Ctrl+Shift+E الملف الأخير، ويقول اسمه عند الفتح.",
        PullRequestState.Open,
        false,
        "salma",
        Now.AddHours(-5),
        Now.AddHours(-1),
        "shortcut-last-file",
        "main",
        "41d7e60",
        24,
        3,
        2,
        ReviewDecision.Required,
        PullRequestMergeable.Mergeable,
        PullRequestMergeState.Clean,
        PullRequestChecks.Success,
        PullRequestMergeMethod.Squash,
        new[]
        {
            new PullRequestComment("salma", Now.AddHours(-5), "الاختصار يعمل، ويقول اسم الملف بعد الفتح."),
            new PullRequestComment(Viewer, Now.AddHours(-2), "أضفت الاختصار إلى قائمة الاختصارات في الشاشة."),
        },
        new[]
        {
            new PullRequestReview("omar", PullRequestReviewState.Commented, Now.AddHours(-3), "يحتاج سطرًا في التوثيق."),
        },
        new[]
        {
            new PullRequestCommit("41d7e60", "إضافة الاختصار", "salma", Now.AddHours(-5)),
            new PullRequestCommit("8ac21d3", "سطر في التوثيق", "salma", Now.AddHours(-2)),
        },
        new[]
        {
            new ChangedFile(
                "src/GhNvda.App/Screens/Code/CodeFileView.xaml.cs",
                CommitFileStatus.Modified,
                18,
                2,
                "@@ -70,6 +70,22 @@\n     public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>\n     {\n         [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,\n+        [new KeyGesture(Key.E, ModifierKeys.Control | ModifierKeys.Shift)] = Ar.Code.File.Last,\n     };\n"),
            new ChangedFile(
                "docs/uia-tree-code.md",
                CommitFileStatus.Modified,
                6,
                1,
                "@@ -12,3 +12,8 @@\n  Tab order: metadata, content, buttons.\n+\n+`Ctrl+Shift+E` opens the last file that was read, and its name is announced.\n"),
        })
    {
        Threads = ReviewThreads,
        RequestedReviewers = RequestedReviewers,
    };

    /// <summary>The starred repositories the starred list shows.</summary>
    public static IReadOnlyList<StarredRepository> Starred { get; } = new[]
    {
        new StarredRepository(201, "nvaccess", "nvda", "قارئ الشاشة مفتوح المصدر لويندوز.", false, 12_400, Now.AddDays(-2)),
        new StarredRepository(202, "microsoft", "dotnet", "منصة .NET، ومنها WPF على ويندوز.", false, 15_100, Now.AddDays(-5)),
        new StarredRepository(203, "arabic-tools", "arabic-reshaper", "إعادة تشكيل الحروف العربية قبل الرسم.", false, 340, Now.AddDays(-9)),
        new StarredRepository(204, Viewer, RepositoryName, "محرر النصوص الذي أبنيه.", false, 128, Now.AddDays(-12)),
    };

    /// <summary>The star and watch state of the sample repository.</summary>
    public static RepositoryEngagement Engagement { get; } = new(
        RepositoryOwner,
        RepositoryName,
        Viewer,
        true,
        128,
        WatchReason.Participating,
        AccountKind.User,
        Viewer);

    /// <summary>The follow state of the account the repository screen shows.</summary>
    public static UserEngagement Follow { get; } = new("salma", false, 41, 12);

    /// <summary>The sub-issues of the sample issue, one open and one closed.</summary>
    public static IReadOnlyList<SubIssueSummary> SubIssues { get; } = new[]
    {
        new SubIssueSummary(36, "التفاف النص عند علامات الترقيم العربية", IssueState.Open, "https://github.com/firas/qalam/issues/36"),
        new SubIssueSummary(37, "اختبار التفاف السطر مع الخط المكبّر", IssueState.Closed, "https://github.com/firas/qalam/issues/37"),
    };

    /// <summary>The organizations the sample account belongs to.</summary>
    public static IReadOnlyList<OrganizationSummary> Organizations { get; } = new[]
    {
        new OrganizationSummary(301, "sham-collective", "مجموعة تبني أدوات عربية مفتوحة المصدر."),
        new OrganizationSummary(302, "arabic-tools", "أدوات صغيرة لمعالجة النص العربي."),
        new OrganizationSummary(303, "nvda-addons", "إضافات قارئ الشاشة NVDA."),
    };

    /// <summary>One organization in full, with the counts GitHub reports for it.</summary>
    public static OrganizationDetail OrganizationDetail { get; } = new(
        "sham-collective",
        "المجموعة الشامية",
        "مجموعة تبني أدوات عربية مفتوحة المصدر، وتترجم توثيقها إلى العربية.",
        "https://sham-collective.example",
        "دمشق",
        12,
        7,
        Now.AddDays(-900),
        true);

    /// <summary>The three security alert lists of the sample repository.</summary>
    public static IReadOnlyList<SecurityAlert> DependabotAlerts { get; } = new[]
    {
        new SecurityAlert(
            SecurityAlertKind.Dependabot,
            4,
            "ثغرة في قراءة الملفات المضغوطة تسمح بالكتابة خارج المجلد",
            "sharpzip، nuget، src/GhNvda.Services/GhNvda.Services.csproj",
            "high",
            SecurityAlertState.Open,
            Now.AddDays(-2),
            "https://github.com/firas/qalam/security/dependabot/4"),
        new SecurityAlert(
            SecurityAlertKind.Dependabot,
            2,
            "تسريب معلومات في مكتبة تحليل التاريخ",
            "datelib، npm، src/GhNvda.App/package.json",
            "medium",
            SecurityAlertState.Fixed,
            Now.AddDays(-30),
            "https://github.com/firas/qalam/security/dependabot/2"),
    };

    /// <summary>The code scanning alerts of the sample repository.</summary>
    public static IReadOnlyList<SecurityAlert> CodeScanningAlerts { get; } = new[]
    {
        new SecurityAlert(
            SecurityAlertKind.CodeScanning,
            7,
            "كتابة ملف اعتمادًا على مدخل من المستخدم",
            "cs/path-injection، src/GhNvda.Services/Releases/DownloadPaths.cs، 42، CodeQL",
            "high",
            SecurityAlertState.Open,
            Now.AddDays(-1),
            "https://github.com/firas/qalam/security/code-scanning/7"),
    };

    /// <summary>The secret scanning alerts of the sample repository.</summary>
    public static IReadOnlyList<SecurityAlert> SecretScanningAlerts { get; } = new[]
    {
        new SecurityAlert(
            SecurityAlertKind.SecretScanning,
            3,
            "مفتاح GitHub",
            "github_personal_access_token",
            string.Empty,
            SecurityAlertState.Open,
            Now.AddHours(-9),
            "https://github.com/firas/qalam/security/secret-scanning/3"),
    };

    /// <summary>The labels and assignees the new-issue form offers.</summary>
    public static IssueComposerOptions ComposerOptions { get; } = new(
        new[] { "خلل", "تحسين", "توثيق", "إتاحة", "سؤال" },
        new[] { Viewer, "salma", "omar" });

    /// <summary>The branches and tags the sample session's tree can be switched to.</summary>
    public static RefList Refs { get; } = new(
        RepositoryOwner + "/" + RepositoryName,
        new[]
        {
            new CodeRef("main", CodeRefKind.Branch),
            new CodeRef("arabic-errors", CodeRefKind.Branch),
            new CodeRef("wrap-experiment", CodeRefKind.Branch),
            new CodeRef("v0.2.4", CodeRefKind.Tag),
            new CodeRef("v0.2.3", CodeRefKind.Tag),
        },
        Truncated: false);

    /// <summary>The commits of the sample repository, newest first, so the list and a file's history have rows.</summary>
    public static IReadOnlyList<CommitSummary> Commits { get; } = new[]
    {
        new CommitSummary("9f1c2ab", "إصلاح التفاف النص في المحرر", Viewer, Now.AddDays(-3)),
        new CommitSummary("41d7e60", "ترجمة رسائل الخطأ إلى العربية\n\nغيّرت كل رسالة ظهرت في الشاشات، وأضفت اختبارًا لكل واحدة.", "salma", Now.AddDays(-4)),
        new CommitSummary("b0c93f1", "سطر في التوثيق يشرح اختصار فتح الملف الأخير", "omar", Now.AddDays(-5)),
        new CommitSummary("c7a41e2", "قراءة رقم السطر والعمود عند تحريك المؤشر", Viewer, Now.AddDays(-7)),
        new CommitSummary("2d9f0b4", "حفظ الملف بترميز UTF-8 دائمًا", Viewer, Now.AddDays(-9)),
    };

    /// <summary>
    /// The blame of the sample file: its own lines, each with the commit that last changed it, so the
    /// blame screen has rows that read like the real thing.
    /// </summary>
    public static IReadOnlyList<BlameLine> BlameLines { get; } = BuildBlame();

    private static IReadOnlyList<BlameLine> BuildBlame()
    {
        var lines = new List<BlameLine>();
        var text = ReadmeText.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        for (var index = 0; index < text.Length; index++)
        {
            if (text[index].Length == 0)
            {
                continue;
            }

            var commit = Commits[index % Commits.Count];

            lines.Add(new BlameLine(
                index + 1,
                commit.Sha,
                commit.Title,
                commit.AuthorLogin,
                commit.CommittedAt,
                text[index]));
        }

        return lines;
    }

    /// <summary>One search result of each kind, filtered by the words the reader typed.</summary>
    public static IReadOnlyList<SearchHit> SearchHits { get; } = new[]
    {
        new SearchHit(SearchKind.Repositories, RepositoryOwner, RepositoryName, "qalam", IsPrivate: false, UpdatedAt: Now.AddMinutes(-18), Description: "محرر نصوص عربي خفيف، يعمل مع NVDA.", DefaultBranch: "main"),
        new SearchHit(SearchKind.Repositories, RepositoryOwner, "nvda-addons", "nvda-addons", IsPrivate: false, UpdatedAt: Now.AddDays(-2), Description: "إضافات NVDA التي أستخدمها كل يوم.", DefaultBranch: "main"),
        new SearchHit(SearchKind.Issues, RepositoryOwner, RepositoryName, "السطر الطويل ينكسر في منتصف الكلمة عند تكبير الخط", 33, AuthorLogin: Viewer, UpdatedAt: Now.AddHours(-3), CommentCount: 4),
        new SearchHit(SearchKind.Issues, RepositoryOwner, RepositoryName, "إضافة اختصار لفتح الملف الأخير", 28, AuthorLogin: "salma", UpdatedAt: Now.AddDays(-1), CommentCount: 2),
        new SearchHit(SearchKind.PullRequests, RepositoryOwner, RepositoryName, "إضافة اختصار لفتح الملف الأخير", 34, AuthorLogin: "salma", UpdatedAt: Now.AddHours(-5), CommentCount: 3),
        new SearchHit(SearchKind.PullRequests, RepositoryOwner, RepositoryName, "سطر في التوثيق يشرح الاختصار", 35, AuthorLogin: "omar", UpdatedAt: Now.AddHours(-9), CommentCount: 1),
        new SearchHit(SearchKind.PullRequests, RepositoryOwner, RepositoryName, "دعم القراءة بصوت أعلى عند فتح ملف", 32, AuthorLogin: Viewer, UpdatedAt: Now.AddDays(-2), CommentCount: 2),
        new SearchHit(SearchKind.Code, RepositoryOwner, RepositoryName, "README.md", Path: "README.md", UpdatedAt: Now.AddDays(-3), DefaultBranch: "main"),
        new SearchHit(SearchKind.Code, RepositoryOwner, RepositoryName, "CodeFileView.xaml.cs", Path: "src/GhNvda.App/Screens/Code/CodeFileView.xaml.cs", UpdatedAt: Now.AddHours(-5), DefaultBranch: "main"),
        new SearchHit(SearchKind.Commits, RepositoryOwner, RepositoryName, "إصلاح التفاف النص في المحرر", AuthorLogin: Viewer, UpdatedAt: Now.AddDays(-3), Sha: "9f1c2ab"),
        new SearchHit(SearchKind.Commits, RepositoryOwner, RepositoryName, "ترجمة رسائل الخطأ إلى العربية", AuthorLogin: "salma", UpdatedAt: Now.AddDays(-4), Sha: "41d7e60"),
        new SearchHit(SearchKind.Users, string.Empty, string.Empty, Viewer, AuthorLogin: Viewer),
        new SearchHit(SearchKind.Users, string.Empty, string.Empty, "salma", AuthorLogin: "salma"),
        new SearchHit(SearchKind.Organizations, string.Empty, string.Empty, "sham-collective", AuthorLogin: "sham-collective"),
        new SearchHit(SearchKind.Organizations, string.Empty, string.Empty, "arabic-nvda", AuthorLogin: "arabic-nvda"),
    };
}
