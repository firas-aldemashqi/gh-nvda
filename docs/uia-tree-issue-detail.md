# Accessibility tree: the issue detail

What NVDA should see on `issues.detail`, hosted in the detail region (region 4). Notation as in
`uia-tree-shell.md`.

## With a loaded issue

```
Group "تفاصيل العنصر"                                     region 4, name A11y.Landmark.Details
  Text "تعذر تحميل القائمة"                                heading level 1, the issue title, user data
  Edit "الحالة والتسميات والمسؤولون والهدف" (read-only)      Ar.Issue.Detail.Metadata
      الحالة: مغلق كمكتمل
      فتحه octocat في 20 كانون الأول 2026، 19:40
      آخر تحديث 22 كانون الأول 2026، 19:40
      التسميات: bug، regression
      المسؤولون: بلا مسؤول
      الهدف: بلا هدف
      التعليقات: تعليقان
  Text "الوصف"                                             heading level 2, Ar.Issue.View.Body.Title
  Edit "الوصف" (read-only)                                 the whole description, readable in one command
  Text "التعليقات"                                         heading level 2
  List "التعليقات"
    ListItem "تعليق 1، hubot، 22 كانون الأول 2026، 20:10"
    ListItem "تعليق 2، octocat، 22 كانون الأول 2026، 20:22"
  Edit "نص التعليق" (read-only)                             the selected comment's body
  Text "استخدم Tab للتنقل بين أقسام البلاغ"
```

- Every block of text is a real read-only `Edit`, so one read command reads it whole, arrows move by
  line, and Ctrl+C copies it. Nothing is drawn by hand.
- The comment list holds headers only; the body of the selected comment sits in its own pane. That keeps
  a 200-comment thread readable one comment at a time without putting a wall of text in a list row.
- Tab order: metadata (0), description (1), comment list (2), comment body (3).

## States the same screen shows

| State | What appears |
| --- | --- |
| Loading | metadata pane: `Issue.View.Loading` |
| Loaded, no comments | comment list hidden, comment pane shows `Issue.View.Comments.Empty`; announced with `Issue.Detail.Loaded` |
| Loaded with comments | announced with `Issue.Detail.LoadedComments` (number and count) |
| Empty description | description pane: `Issue.View.Body.Empty` |
| Not found / not visible | metadata pane: `Issue.View.Error.NotFound`, announced assertively |
| Service not implemented | metadata pane: `Error.NotImplemented.Body`, announced politely |
| Any other failure | metadata pane: `ErrorText.Body`, assertive announcement, `ErrorDialog` |

## Behaviour

- `Ctrl+R` reloads the issue.
- Coming back to the detail screen with a recorded `comment:<index>` restores that comment row; `meta`
  and `body` are also accepted ids.
- The screen is read-only: this wave opens no write on GitHub, so there is no close, comment or
  subscribe control to reach.

## What to check on Windows with Accessibility Insights

1. The metadata pane, the description pane and the comment pane each expose ControlType Edit, IsReadOnly
   true, and a Name that says which section they are.
2. The heading order is title (level 1), description (level 2), comments (level 2).
3. A comment row's Name is its number, author and date; the body is read from the pane below.
4. With a long description, one read command reads the whole description, and the arrow keys move by
   line inside it.
5. `Alt+Left` back to the list announces the return and lands on the issue the user came from.
