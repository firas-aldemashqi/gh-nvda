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
| 2 | `PullRequestList` | list | طلبات الدمج | help text: اضغط Enter لفتح طلب الدمج. |
| 3 | `MoreButton` | button | تحميل المزيد | hidden until a next page exists |
| 4 | `StatusPane` | read-only field | الحالة | polite live region |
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
| 5 | `CommitList` | list | الإيداعات |
| 6 | `FileList` | list | الملفات المتغيرة |
| 7 | `DiffView` | read-only field | الفرق |
| 8 | `ReviewBodyBox` | edit field | نص المراجعة |
| 9 | `ApproveButton` | button | إرسال موافقة |
| 10 | `RequestChangesButton` | button | إرسال طلب تغييرات |
| 11 | `CommentButton` | button | إرسال تعليق |
| 12 | `MergeStatePane` | read-only field | دمج طلب الدمج |
| 13 | `MergeButton` | button | دمج طلب الدمج |
| 14 | `StatusPane` | read-only field | الحالة |

Headings, in order: the pull-request heading (level 1), then الوصف، المحادثة، الإيداعات، الملفات المتغيرة،
الفرق، إرسال مراجعة، and دمج طلب الدمج (level 2 each). They are not in the tab order; NVDA reaches them
with heading navigation.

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

- when a merge is possible, `MergeStatePane` carries what would happen, and the button asks a question
  that repeats it before anything is sent:

```
الدمج من feature/diff إلى main
الطريقة: دمج بسحق الإيداعات في إيداع واحد
الفحوص: نجحت كل الفحوص.

لا يمكن التراجع عن الدمج من هذا التطبيق.
```

Only the confirm button in that dialog sends the request. A merge GitHub refuses produces
«لم يتم الدمج» plus the error dialog, and never the sentence that says it merged.

## What is not built here

- No filter or sort on the list: it opens on the open pull requests in GitHub's own order, newest
  activity first.
- No line comments, no suggestion blocks, no review dismissal, no draft reviews.
- No branch update from the app: a branch that is behind is reported, and updating it stays a job for
  GitHub's own page.
