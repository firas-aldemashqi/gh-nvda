# Accessibility tree: the issue detail

What NVDA should see on `issues.detail`, hosted in the detail region (region 4). Notation as in
`uia-tree-shell.md`.

## With a loaded issue

```
Group "تفاصيل العنصر"                                     region 4, name A11y.Landmark.Details
  Text "السطر الطويل ينكسر في منتصف الكلمة"                heading level 1, the issue title, user data
  Edit "الحالة والتسميات والمسؤولون والهدف" (read-only)      Ar.Issue.Detail.Metadata
      الحالة: مفتوح
      فتحه firas في 20 كانون الأول 2026، 19:40
      آخر تحديث 22 كانون الأول 2026، 19:40
      التسميات: خلل، إتاحة
      المسؤولون: firas
      الهدف: بلا هدف
      التعليقات: 4
  Button "فتح ملف الكاتب"
  Button "تعديل البلاغ"                                    Ar.Issue.Edit.Open, enabled only when GitHub allows an edit
  Text "الوصف"                                             heading level 2, Ar.Issue.View.Body.Title
  Edit "الوصف" (read-only)                                 the whole description, readable in one command
  Text "التعليقات"                                         heading level 2
  List "التعليقات"
    ListItem "تعليق 1، firas، 22 كانون الأول 2026، 20:10"
    ListItem "تعليق 2، salma، 22 كانون الأول 2026، 20:22"
  Edit "نص التعليق" (read-only)                             the selected comment's body
  Button "تعديل تعليقي"                                    visible only on a comment GitHub says the account wrote
  Button "إغلاق البلاغ"                                     the label follows the state: close or reopen
  Group (hidden until an edit of a comment is open)
    Text "تعديل التعليق"
    Edit "نص التعليق المعدّل"
    Button "حفظ التعديل"   Button "إلغاء التعديل"
  Text "تعليق جديد"                                        heading level 2
  Edit "تعليق جديد"                                        Enter adds a line, only the button sends
  Button "إرسال التعليق"
  Text "استخدم Tab للتنقل بين أقسام البلاغ"                 hint
  Text "البلاغات الفرعية"                                  heading level 2, Ar.Issue.Sub.Title
  List "البلاغات الفرعية"
    ListItem "البلاغ الفرعي 36، التفاف النص عند علامات الترقيم العربية، مفتوح"
    ListItem "البلاغ الفرعي 37، اختبار التفاف السطر مع الخط المكبّر، مغلق"
  Button "إضافة بلاغ فرعي"
  Button "إزالة البلاغ الفرعي"                              enabled only with a selected row
  Button "عرض المزيد من البلاغات الفرعية"                    visible only while a next page exists
  Text "اختر بلاغًا فرعيًا لتقرأه، ثم اختر إزالة لقصّ العلاقة وحدها."
  Edit "الحالة" (read-only, live polite)
```

- Every block of text is a real read-only `Edit`, so one read command reads it whole, arrows move by
  line, and Ctrl+C copies it. Nothing is drawn by hand.
- The comment list holds headers only; the body of the selected comment sits in its own pane. That keeps
  a 200-comment thread readable one comment at a time without putting a wall of text in a list row.
- Tab order: metadata (0), author profile (1), edit issue (2), description (3), comment list (4),
  comment body (5), edit comment (6), close or reopen (7), the comment edit fields (8-10), the new
  comment (11) and its send (12), the sub-issue list (13), add (14), remove (15), more (16), the status
  line (17).

## The sub-issues section

- The section reads one page of the issue's sub-issues through `GET
  /repos/{owner}/{repo}/issues/{number}/sub_issues`. A repository without the feature, or an account
  without permission to see it, answers 404 or 403: the hint then says `Issue.Sub.Unavailable` and both
  actions are disabled, because an empty list would read as "no sub-issues", which is a different fact.
- Adding asks for the number of an existing issue, checks that it is a positive number and not the issue
  itself, then asks the confirmation question with both numbers and the repository in it. GitHub's
  endpoint takes the child's database id, so the number is resolved to that id by the service; nothing
  here builds an id from a pattern.
- Removing asks its own question, names both numbers, and says the two issues stay as they are: only the
  relation goes.
- Both writes end with the sentence, then a re-read of the list, so what is on screen is what GitHub
  holds.

## States the same screen shows

| State | What appears |
| --- | --- |
| Loading | metadata pane: `Issue.View.Loading` |
| Loaded, no comments | comment list hidden, comment pane shows `Issue.View.Comments.Empty`; announced with `Issue.Detail.Loaded` |
| Loaded with comments | announced with `Issue.Detail.LoadedComments` (number and count) |
| Empty description | description pane: `Issue.View.Body.Empty` |
| No sub-issues | sub-issue list empty, hint `Issue.Sub.Empty` |
| Sub-issues not available here | hint `Issue.Sub.Unavailable`, both actions disabled |
| Not found / not visible | metadata pane: `Issue.View.Error.NotFound`, announced assertively |
| Service not implemented | metadata pane: `Error.NotImplemented.Body`, announced politely |
| Any other failure | metadata pane: `ErrorText.Body`, assertive announcement, `ErrorDialog` |
| No write permission | hint `Issue.View.CannotUpdate`; the edit, close and sub-issue actions are disabled |
| Demo session | `Issue.Compose.Demo`, every write disabled |

## Behaviour

- `Ctrl+R` reloads the issue and its sub-issues.
- Coming back to the detail screen with a recorded `comment:<index>` restores that comment row; `meta`,
  `body`, `newComment` and `subIssues` are also accepted ids.
- Editing the issue opens `issues.edit` in the same region; the edit screen is where the title, the
  description, the labels and the assignees change, and it returns here once the change landed.

## What to check on Windows with Accessibility Insights

1. The metadata pane, the description pane and the comment pane each expose ControlType Edit, IsReadOnly
   true, and a Name that says which section they are.
2. The heading order is title (level 1), description (level 2), comments (level 2), sub-issues (level 2).
3. A comment row's Name is its number, author and date; the body is read from the pane below.
4. A sub-issue row's Name is its number, title and state.
5. The edit action is present only where the account may change the issue, and it opens the edit screen.
