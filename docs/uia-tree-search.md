# Accessibility tree: search

What NVDA should see on `search.results`, hosted in the list region (region 3), and how the one search
field in the top bar feeds it. Notation as in `uia-tree-shell.md`.

## The field that starts a search

The top bar already carried an Edit named `A11y.Field.Search`; it is now the app's one search field.

```
Group "الشريط العلوي"                                      region 1
  Edit "حقل البحث"                                         the only place a search starts
  Button "الإشعارات"
  Button "المستودعات"
```

- Typing in the field spends nothing: no key starts a request.
- `Enter` in the field runs the search and moves to the results screen. The kind is the one the results
  screen shows when it is open, and the last one used otherwise, so the list in front of the reader and
  the search the field starts never disagree.
- `Ctrl+F` anywhere in the shell puts focus in the field and selects what is there.
- `Enter` on an empty field announces `Search.Status.EmptyQuery` and leaves focus in the field.
- `HelpText` on the field: "اكتب عبارة ثم اضغط Enter لتبدأ البحث".

## The results screen

```
Group "المنطقة الرئيسية"                                   region 3
  Text "البحث"                                            heading level 1, Ar.Search.Title
  Text "عبارة البحث"                                      Ar.Search.Field.Label
  Edit "عبارة البحث"                                      the words, editable here
  ComboBox "نوع البحث"                                    HelpText: Ctrl مع 1 إلى 7
    ListItem "المستودعات"  ListItem "البلاغات"  ListItem "طلبات الدمج"  ListItem "الشيفرة"
    ListItem "الإيداعات"   ListItem "المستخدمون"  ListItem "المنظمات"
  Button "ابدأ البحث"                                     disabled while a search is running
  Button "أوقف البحث"                                     disabled while nothing is running
  Text "مؤهلات البحث"                                     heading level 2
  Button "إزالة المؤهلات"
  Text "المستودع"          Edit "المستودع"
  Text "المستخدم"          Edit "المستخدم"
  Text "المنظمة"           Edit "المنظمة"
  Text "اللغة"             Edit "اللغة"
  Text "الحالة"            Edit "الحالة"
  Text "الكاتب"            Edit "الكاتب"
  Text "التسمية"           Edit "التسمية"
  Edit "الحالة" (read-only, live polite)
  List "نتائج البحث"
    ListItem "بلاغ رقم 12 في المستودع octocat/hello-world: تعذر تحميل القائمة"
  Button "المزيد"                                         visible only while a next page exists
```

- Tab order: the words (0), the kind (1), run (2), cancel (3), the seven qualifier fields (4 to 10),
  clear (11), the list (12), more (13), status (14).
- `HelpText` on every qualifier field: «املأ ما تحتاجه فقط، ويُضاف إلى عبارة البحث».
- Enter in any qualifier field runs the search, the same as Enter in the words.
- `HelpText` on the list: "اضغط Enter لفتح النتيجة المحددة".
- A row is one automation name that says what it is and where it lives:
  - issue: `Search.Row.Issue` — "بلاغ رقم 12 في المستودع octocat/hello-world: <title>";
  - pull request: `Search.Row.PullRequest` — "طلب دمج رقم 34 في المستودع octocat/hello-world: <title>";
  - code: `Search.Row.Code` — "ملف src/app.cs في المستودع octocat/hello-world";
  - commit: `Search.Row.Commit` — "إيداع 4f2a91c في المستودع octocat/hello-world: <first line>";
  - user: `Search.Row.User` — "حساب octocat";
  - organization: `Search.Row.Organization` — "منظمة sham-collective";
  - repository: `Repo.List.Item.A11y`, the same sentence the repository list uses.
  The title, the path and the repository name are GitHub's data: never translated, never truncated, and
  each Latin value is wrapped in `U+2066 … U+2069` so the Arabic sentence around it cannot reorder it.
- A result whose reply named no repository says so with `Search.Where.Unknown` instead of inventing one.

## Keyboard

| Key | What it does |
| --- | --- |
| `Enter` in the words | runs the search from the first page |
| `Enter` on a row | opens the result in the screen that already shows it |
| `Escape` | stops the search that is running, or says there is none |
| `Ctrl` with `1` | repositories |
| `Ctrl` with `2` | issues |
| `Ctrl` with `3` | pull requests |
| `Ctrl` with `4` | code |
| `Ctrl` with `5` | commits |
| `Ctrl` with `6` | users |
| `Ctrl` with `7` | organizations |
| `Ctrl+F` (shell) | puts focus in the one search field |

## Where a row opens

| Kind | Screen | Region |
| --- | --- | --- |
| repository | `issues.list` for that repository | list |
| issue | `issues.detail` for that number | detail |
| pull request | `issues.detail` for that number, which is the issue GitHub reports for a pull request | detail |
| code | `code.file` at the branch the search result named | detail |
| commit | `code.commit` for that hash | detail |
| user | `profile.view` for that login | detail |
| organization | the same screen, a repository search narrowed to `org:<login>` | list |

A code result is found at the default branch, which is the only branch GitHub indexes for code search. A
reply that named no branch opens `code.tree` at the repository root instead and says so with
`Search.Status.NoBranch`. A result with no repository, or an issue without a number, cannot be opened:
the screen says `Search.Status.NoRepositoryToOpen` and stays where it is.

An organization has no screen of its own in this app, and the profile screen asks GitHub for a user, which
an organization is not. So an organization row opens the repository search with the organization qualifier
filled in and no words: that is the page GitHub itself shows for an organization, and it costs one request.

## The qualifiers, and which kinds they apply to

| Qualifier | Field | Applies to |
| --- | --- | --- |
| `repo:owner/name` | المستودع | issues, pull requests, code, commits |
| `user:login` | المستخدم | every kind |
| `org:login` | المنظمة | every kind |
| `language:name` | اللغة | repositories, issues, pull requests, code, users, organizations |
| `state:open` / `state:closed` | الحالة | issues, pull requests |
| `author:login` | الكاتب | issues, pull requests, commits |
| `label:name` | التسمية | issues, pull requests |

- A qualifier that does not apply to the chosen kind is **never sent**: the status line names it with
  `Search.Status.QualifiersIgnored` after the count, so a search that ignored something never reads as a
  search that used it. The field stays enabled, because a field that disappeared when the kind changed
  would move the reader's place in the form.
- A value with a space is quoted (`label:"help wanted"`), and a quote inside a value is removed, because
  GitHub's search syntax has no escape for one.
- The table is GitHub's own, read from five pages: searching for repositories, searching issues and pull
  requests, searching code, searching commits, and searching users, which is the page that documents both
  account kinds and the `type:user` / `type:org` qualifiers that tell them apart. A kind does not appear
  beside a qualifier where GitHub documents no such filter.
- `state:merged` is written `is:merged` for pull requests: that is how GitHub spells a merged pull
  request, and `state:merged` matches nothing.
- The words may be empty when a qualifier carries the search, except in code search, where GitHub requires
  a search term: `Search.Status.NeedsWords` says so and no request is spent.

## States the same screen shows

| State | What appears |
| --- | --- |
| Demo session, no account | status `Search.Status.SignedOut`; the field, the kind, run and cancel are disabled; nothing is requested |
| No words yet | status `Search.Status.EmptyQuery`, focus in the field, no request |
| Running | status `Search.Status.Loading`; run disabled, cancel enabled |
| Found | status `Search.Status.Found` with the total and how many are loaded, or `Search.Status.FoundAll` when everything is loaded, in one sentence; announced politely with `Search.Announce.Found` |
| Found, GitHub timed out | the count sentence, then `Search.Status.Incomplete` on a second line |
| Nothing found | status `Search.Status.None` ("لم أجد أي نتيجة لهذا البحث."); announced politely |
| More loaded | status `A11y.Announce.LoadedMore`; rows appended, selection kept |
| Stopped by the user | `Search.Status.Cancelled`, or `Search.Status.CancelledEmpty` when no rows had arrived; the previous rows stay |
| Failed | `Search.Status.Failed`, or `Search.Status.FailedEmpty` when no rows had arrived; assertive announcement and `ErrorDialog`; **the rows already on screen stay** |
| Kind changed | `Search.Status.KindChanged`: changing the kind spends no request |
| Words edited, then "more" | `Search.Status.QueryChanged`: a page of the old search is never appended under new words |
| Qualifiers edited, then "more" | the same sentence: the qualifiers are part of what a search is |
| Words empty, code search | `Search.Status.NeedsWords`, focus in the field, no request |
| Words empty, no qualifier that applies | `Search.Status.EmptyQuery`, focus in the field, no request |
| Qualifiers cleared | `Search.Status.QualifiersCleared`, focus in the words |

## What to check on Windows with Accessibility Insights

1. The top-bar field exposes ControlType Edit and the Name "حقل البحث", and its HelpText mentions Enter.
2. Typing ten characters sends no request: the log screen shows no `search.run` entry until Enter.
3. `Ctrl` with `2` changes the kind and shows the "غيّرت نوع البحث" line, with no request in the log.
4. `Escape` during a slow search leaves the rows that were on screen and says the search was stopped.
5. A failure (a token without `repo` scope is the easy one to produce) leaves the previous rows visible
   with the failure sentence in the status line, and no row is lost.
6. Every row reads as one sentence naming its kind, its repository and its number or path.
7. `Ctrl` with `5` switches to commits and `Ctrl` with `7` to organizations, with no request in the log.
8. A commit row reads its short hash, its repository and its first line, and `Enter` opens that commit.
9. An organization row opens the repository list of that organization with the qualifier visible in the
   organization field and the words empty.
10. `Enter` on an issue row lands on the issue detail with focus in it, and `Alt+Left` comes back to the
   search with the same row focused, announced with `A11y.Announce.FocusRestored`. The search list stays
   alive behind a detail screen, so that return costs no request. A repository row opens the issue list in
   region 3, which replaces the search screen: coming back from there re-runs the search and restores the
   row when it is on the first page, which is one request and worth knowing about.
