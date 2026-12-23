# The accessibility tree of the pull-request screens

What NVDA should read on «طلبات الدمج» and on one pull request, control by control, in the order the
Tab key visits them. Written to be checked with Accessibility Insights on a real machine: nothing in
this file has been observed with a screen reader yet.

Both roots declare `FlowDirection="RightToLeft"` and `Language="ar-SY"`, like every other screen root, so
the navigation sits on the right and a mixed Arabic sentence keeps its parts in order.

## The list: `pr.list`

| Order | Control | Role | Name (Arabic) | Notes |
| --- | --- | --- | --- | --- |
| 1 | `RefreshButton` | button | تحديث | `Ctrl+R` does the same |
| 2 | `NewButton` | button | طلب دمج جديد | opens `pr.compose` in the detail region |
| 3 | `PullRequestList` | list | طلبات الدمج | help text: اضغط Enter لفتح طلب الدمج. |
| 4 | `MoreButton` | button | تحميل المزيد | hidden until a next page exists |
| 5 | `StatusPane` | read-only field | الحالة | polite live region |
| — | `TitleText` | heading, level 1 | طلبات الدمج | not in the tab order |
| — | `RepositoryLineText` | text | المستودع: owner/name | the Latin name is isolated |

One row is one sentence, and it is the row's own name, so there is no second name to disagree with it:

```
طلب الدمج 12، Add the diff pane، firas، تمت الموافقة، 22‏/12‏/2026
```

The four values that come from GitHub (number, title, login, date) are wrapped in U+2066 … U+2069, so
NVDA reads each in its own order inside the Arabic sentence.

Enter on a row opens the pull request in the detail region and moves focus into it.

## One pull request: `pr.detail`

The screen is one scrolling column, and the Tab order is the reading order.

| Order | Control | Role | Name (Arabic) |
| --- | --- | --- | --- |
| 1 | `MetadataPane` | read-only field | بيانات طلب الدمج |
| 2 | `DescriptionPane` | read-only field | الوصف |
| 3 | `ConversationList` | list | المحادثة |
| 4 | `MessagePane` | read-only field | نص الرسالة |
| 5 | `ThreadList` | list | محادثات المراجعة |
| 6 | `ThreadPane` | read-only field | نص المحادثة |
| 7 | `ResolveButton` | button | حل المحادثة / إلغاء حل المحادثة |
| 8 | `CommitList` | list | الإيداعات |
| 9 | `FileList` | list | الملفات المتغيرة |
| 10 | `DiffView` | read-only field | الفرق |
| 11 | `LineTargetPane` | read-only field | السطر المحدد |
| 12 | `LineBodyBox` | edit field | نص التعليق على السطر |
| 13 | `LineCommentButton` | button | إضافة تعليق على السطر |
| 14 | `SuggestButton` | button | اقتراح تغيير |
| 15 | `ReviewersPane` | read-only field | المطلوب منهم المراجعة |
| 16 | `LoadReviewersButton` | button | اختيار المراجعين |
| 17 | `ReviewerUserList` | list, multi-select | الحسابات |
| 18 | `ReviewerTeamList` | list, multi-select | الفرق |
| 19 | `RequestReviewButton` | button | طلب مراجعة |
| 20 | `ReviewBodyBox` | edit field | نص المراجعة |
| 21 | `ApproveButton` | button | إرسال موافقة |
| 22 | `RequestChangesButton` | button | إرسال طلب تغييرات |
| 23 | `CommentButton` | button | إرسال تعليق |
| 24 | `MergeStatePane` | read-only field | دمج طلب الدمج |
| 25 | `MethodCombo` | combo box | طريقة الدمج |
| 26 | `MergeButton` | button | دمج طلب الدمج |
| 27 | `StatusPane` | read-only field | الحالة |

Headings, in order: the pull-request heading (level 1), then الوصف، المحادثة، محادثات المراجعة، الإيداعات،
الملفات المتغيرة، الفرق، التعليق على سطر، طلب مراجعة، إرسال مراجعة، and دمج طلب الدمج (level 2 each). They
are not in the tab order; NVDA reaches them with heading navigation.

### The metadata block

One fact per line, label then value:

```
الحالة: مفتوح
الكاتب: firas
أُنشئ في: …
آخر تحديث: …
الفروع: من feature/diff إلى main
المراجعة: تمت الموافقة
الفحوص: نجحت كل الفحوص.
حالة الدمج: جاهز للدمج
الأسطر المضافة: 10
الأسطر المحذوفة: 2
الملفات المتغيرة: 1
```

### The conversation

A row is a comment or a review, and its name says which:

```
تعليق 1، octocat، 21‏/12‏/2026
مراجعة 1، reviewer، موافقة، 22‏/12‏/2026
```

The body of the row that holds focus is in `MessagePane`, read as one block, so a thread of two hundred
messages is still read one message at a time.

### The commits and the files

A commit row: `الإيداع abc1234def، Add the pane، firas، 20‏/12‏/2026`.
A file row is the same sentence the commit screen uses, because it is the same type and the same
`CodeText.DescribeChangedFile`: path, what happened to it, and the two line counts.

The diff of the selected file is `DiffPane`, the one diff view the app has: numbered lines with `+`, `-`,
`@` or a space, never a side-by-side table. A file GitHub sent no patch for says so in one Arabic
sentence instead of showing an empty box.

### The review conversations

A row is one conversation on the diff, and its name says where it sits and whether it is resolved:

```
محادثة 1، src/app.cs، السطر 12، مفتوحة
محادثة 2، docs/uia-tree-code.md، السطر 41، محلولة
```

`ThreadPane` carries every comment of the conversation in hand, who wrote it and when, one block each.
`ResolveButton` is one button whose label follows the selection: it says حل المحادثة on an open one and
إلغاء حل المحادثة on a resolved one, so the label never promises the wrong direction. The row is redrawn
from GitHub's answer, so a conversation GitHub still reports as open reads as open.

### One line of the diff

`DiffView` is a read-only text field with a real caret. The reader moves the caret with the arrow keys,
and `LineTargetPane` says which line a comment would land on:

```
السطر 12، سطر مضاف
```

A hunk header carries no line of either file, so it is not a target: both buttons are disabled and the
pane says so. `SuggestButton` is disabled as well on a removed line, because GitHub refuses a suggestion
on the old side of the diff.

`LineBodyBox` is a real edit field. `LineCommentButton` asks a question that names the line and the file
before anything is sent:

```
سيُضاف تعليقك على السطر 12 في الملف src/app.cs، وسيراه من يفتح الطلب. هل تريد إضافته الآن؟
```

`SuggestButton` opens an editor that starts on the line as it stands, because a suggestion is an edit of
that line rather than a sentence about it. What it sends is one comment whose body carries GitHub's own
suggestion block, which is the only way GitHub renders a change the reader can apply.

### Asking for a review

`ReviewersPane` says who GitHub is asking right now, or that nobody is. `LoadReviewersButton` reads who
can review and fills the two lists; it is a button and not a load on open, so opening a pull request costs
no request it does not need. The two lists are multi-select, Space toggles a row, and `RequestReviewButton`
asks a question that names every reviewer before anything is sent. A repository owned by a person has no
teams, and the team list stays empty instead of failing the whole load.

### Review

`ReviewBodyBox` is a real edit field, so NVDA types into it normally. Each of the three buttons asks a
yes-or-no question first, and the question is a read-only field that takes focus:

```
هل تريد إرسال موافقة على طلب الدمج 12؟
```

Escape cancels. A request for changes and a comment are refused, in Arabic, when the body is empty.

### Merge

This is the only irreversible action in the app, and the tree is shaped around that:

- `MergeButton` is the last control in the tab order, has no keyboard shortcut, and is not a default
  button, so Enter on any other control cannot reach it;
- the button is absent, not disabled, when the merge would be refused. `MergeStatePane` says why, in
  Arabic, one sentence per reason:

```
لا يمكن دمج هذا الطلب الآن.
الفرع متأخر عن الفرع الأساسي، فيجب تحديثه قبل الدمج.
```

- `MethodCombo` lists the three methods GitHub documents, opens on the method GitHub would use for this
  account, and is disabled when the merge is refused. Changing it re-words `MergeStatePane` and the
  confirmation, and nothing else: a method cannot make a refused merge possible;
- when a merge is possible, `MergeStatePane` carries what would happen, and the button asks a question
  that repeats it before anything is sent:

```
الدمج من feature/diff إلى main
الطريقة: دمج بسحق الإيداعات في إيداع واحد
الفحوص: نجحت كل الفحوص.

لا يمكن التراجع عن الدمج من هذا التطبيق.
```

Only the confirm button in that dialog sends the request. A merge GitHub refuses produces
«لم يتم الدمج» plus one Arabic sentence that names the reason GitHub gave: a protection rule, a method the
repository does not allow, a missing approval, an expected check, an unresolved conversation, a branch that
moved, a conflict, or a pull request that was already merged. GitHub's own English message is classified
and dropped, and only the error log keeps it.

## Opening a pull request: `pr.compose`

| Order | Control | Role | Name (Arabic) |
| --- | --- | --- | --- |
| 1 | `HeadCombo` | combo box | الفرع المصدر |
| 2 | `BaseCombo` | combo box | الفرع الأساسي |
| 3 | `TitleBox` | edit field | عنوان طلب الدمج، مطلوب |
| 4 | `BodyBox` | edit field | وصف طلب الدمج |
| 5 | `DraftCheck` | check box | افتح الطلب مسودة |
| 6 | `CreateButton` | button | فتح طلب الدمج |
| 7 | `StatusPane` | read-only field | الحالة |

The form opens on the repository's default branch as its base and on the first other branch as its head,
because a pull request from a branch into itself is refused. The draft switch starts on: a draft asks
nobody for a review, and a request that reached a reviewer's inbox by accident cannot be recalled. The
question before anything is sent repeats the repository, both branches, the title and that state, one fact
per line. A title that is empty and two identical branches are refused in Arabic with focus moved to the
field that fixes them.

## What is not built here

- No filter or sort on the list: it opens on the open pull requests in GitHub's own order, newest
  activity first.
- No review dismissal, no draft reviews, no multi-line suggestions: a suggestion replaces the one line the
  caret is on, and the editor it opens can hold several lines, which GitHub applies as a replacement of
  that one line.
- No reviewer removal: a review can be asked for, and GitHub's own page is where one is taken back.
- No branch update from the app: a branch that is behind is reported, and updating it stays a job for
  GitHub's own page.
