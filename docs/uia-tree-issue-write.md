# Accessibility tree: writing on an issue

What NVDA should see when the app writes to GitHub: the new-issue form (`issues.compose`, hosted in the
detail region) and the four actions on `issues.detail` — comment, edit your own comment, close, reopen.
Notation as in `uia-tree-shell.md`. Every string below is a catalog key from `Resources/strings.ar.json`.

The rule this pass was built around: **nothing that writes may fire by accident.** Opening the form is a
deliberate step of its own, Enter inside a field adds a line instead of sending, every send is a button the
reader chose, and closing or reopening asks its question first. After a send the app says in one Arabic
sentence what was created and where, with the issue number, and then re-reads the issue so the reader
hears what is actually on GitHub.

## The new-issue form, `issues.compose`

```
Group "تفاصيل العنصر"                                      region 4, name A11y.Landmark.Details
  Text "بلاغ جديد"                                         heading level 1, Ar.Issue.Compose.Title
  Text "مستودع octocat/hello-world"                        Ar.Issue.List.Repository, user data kept as is
  Text "عنوان البلاغ، مطلوب"                               heading level 2, Ar.Issue.Compose.TitleField
  Edit "عنوان البلاغ، مطلوب"                               TabIndex 0, HelpText Ar.Issue.Compose.Hint.Title
  Text "وصف البلاغ"                                        heading level 2, Ar.Issue.Compose.Body
  Edit "وصف البلاغ"                                        TabIndex 1, multiline, Enter adds a line
  Text "التسميات"                                          heading level 2, Ar.Issue.Compose.Labels
  List "التسميات"                                          TabIndex 2, multi-select, Space toggles a row
    ListItem "bug"   ListItem "a11y"                        one row per label the repository defines
  Text "المسؤول"                                           heading level 2, Ar.Issue.Compose.Assignee
  ComboBox "المسؤول"                                       TabIndex 3, first choice Ar.Issue.Compose.NoAssignee
  Button "إنشاء البلاغ"                                    TabIndex 4, Ar.Issue.Compose.Create
  Text                                                      Ar.Issue.Compose.Hint.Form, then Hint.EditOwn
  Edit "الحالة" (read-only, live polite)                    TabIndex 5, A11y.Landmark.Status
```

- Tab order is the reading order: title (0), description (1), the labels (2), the assignee (3), create (4),
  the status line (5). `IssueWriteScreensTests` fails if the numbering stops being 0..n-1 in document order.
- The title field's name says `مطلوب` because a reader who cannot see the form still has to know which field
  stops the send. The other fields say only what they are.
- There is no screen-level shortcut on this screen: nothing here can send a draft with a keystroke.
- Enter in the title does nothing (single line). Enter in the description adds a line. Only the button sends.
- The whole form sits in a scroll viewer, so a small window still reaches the create button; focus moving to
  a control brings it into view.

## States the form shows

| State | What appears |
| --- | --- |
| Loading the choices | status `Issue.Compose.Loading` |
| Ready | status `Issue.Compose.Ready`, announced politely |
| The repository defines no labels | status `Issue.Compose.NoLabels`; the assignee list still fills |
| The choices could not be read | status `Issue.Compose.OptionsFailed`, the error dialog, and the form still works: a title and a description need nothing from that request |
| No title typed, create chosen | status `Issue.Write.NoTitle`, announced assertively, focus moves to the title field, **no request is sent** |
| Waiting for the confirmation question | the question is `Issue.Write.ConfirmCreateBody`, one fact per line: repository, title, labels, assignee, then the question itself |
| The question is cancelled | nothing is sent; focus returns to the create button |
| Sending | status `Issue.Write.Sending`, every field and the button disabled, so a second Enter cannot send twice |
| Created | one Arabic sentence `Issue.Write.Created`, assertively, and the created issue opens in the detail region |
| Labels or assignee dropped | a second sentence per item GitHub did not apply, politely, right after the completion sentence |
| Any failure GitHub answered | status `Issue.Write.ErrorCreate`, announced assertively, the error dialog, and every field keeps exactly what was typed |
| No answer at all (transport failure) | status `Issue.Write.Unconfirmed`, which says the outcome is unconfirmed and points at the screen to check before trying again, instead of claiming nothing was created |
| Demo session | every field and the button disabled, `Issue.Compose.Demo` in the hint and the status line |

## The write actions on `issues.detail`

Added below the comments, in this reading order: the two issue actions, the edit fields (collapsed until an
edit starts), the new comment, its send button, the hint, the status line.

```
  Button "تعديل تعليقي"                                   TabIndex 4, visible only on your own comment
  Button "إغلاق البلاغ" or "إعادة فتح البلاغ"              TabIndex 5, disabled when GitHub says no update
  Group (collapsed)                                       the edit fields, only while an edit is open
    Text "تعديل التعليق"                                   heading level 2
    Text                                                   Ar.Issue.View.Comment.EditHint
    Edit "نص التعليق بعد التعديل"                          TabIndex 6, prefilled with the comment's text
    Button "حفظ التعديل"                                   TabIndex 7
    Button "إلغاء التعديل"                                 TabIndex 8
  Text "تعليق جديد"                                        heading level 2
  Edit "تعليق جديد"                                        TabIndex 9, HelpText Ar.Issue.View.Comment.Hint
  Button "إرسال التعليق"                                   TabIndex 10
  Text                                                     Ar.Issue.View.Hint.Write, then Hint.EditOwn
  Edit "الحالة" (read-only, live polite)                    TabIndex 11
```

- **The edit action appears only on your own comment**, and only when GitHub reported that comment's id.
  The app asks GitHub `viewerDidAuthor` rather than comparing logins, so a renamed account or a bot with a
  similar name cannot make somebody else's comment editable.
- **Close and reopen are one button** whose label follows the issue's state. It is disabled when GitHub
  reports `viewerCanUpdate: false`, and the hint then says `Issue.View.CannotUpdate`, so the reader is told
  before pressing instead of after a refusal.
- A refresh (`Ctrl+R`) reloads the issue and keeps the comment the reader was on; it never clears text that
  was typed into either comment field.

## What each write says

| Action | Success, spoken assertively | Failure |
| --- | --- | --- |
| New issue | `Issue.Write.Created` — number and repository | `Issue.Write.ErrorCreate` |
| Comment | `Issue.Write.CommentAdded` | `Issue.Write.ErrorComment` |
| Edit your comment | `Issue.Write.CommentUpdated` | `Issue.Write.ErrorCommentUpdate` |
| Close | `Issue.Write.Closed` | `Issue.Write.ErrorClose` |
| Reopen | `Issue.Write.Reopened` | `Issue.Write.ErrorReopen` |

Every failure sentence begins with a negation (`لم يُنشأ`, `لم يُضف`, `لم يُحفظ`, `لم يُغلق`, `لم يُعد فتح`),
so a failure can never be heard as a success. `IssueWriteTextTests` fails if a completion word appears in a
failure sentence, and if a completion sentence stops naming the issue number and the repository.

## What this pass did not verify

- The app has not been run: no window was shown, no key pressed, no announcement heard. The tree above is
  the design, held by tests over the XAML and the sentence builders, not an observation.
- Nothing was sent to GitHub. Every request shape is checked against a stub handler
  (`IssueWriteServiceTests`) and against GitHub's own documentation (`docs/api-endpoints.md`), but no live
  repository has received an issue, a comment, an edit or a state change from this code.
- NVDA behaviour with a multi-select list, with the collapsed edit group, and with the confirmation dialog
  has not been observed.

## What to check on Windows with Accessibility Insights

1. Opening the form announces it, and focus lands in the title field, not on the list behind it.
2. Tab goes title, description, labels, assignee, create, status — in that order, once each.
3. Space in the label list toggles a row and NVDA says whether it is selected; Tab leaves the list.
4. Enter in the description adds a line and sends nothing.
5. Choosing create with an empty title speaks the missing-title sentence and leaves focus in the title field.
6. The confirmation question reads as four lines and Escape cancels it without sending.
7. After a successful creation the app speaks one sentence with the number and the repository, and the new
   issue is what the detail region shows.
8. On the detail screen, the edit button is absent on somebody else's comment and present on your own.
9. Closing an issue asks its question; cancelling changes nothing and says nothing.
10. A failed write (turn off the network) says in Arabic that nothing was confirmed, keeps the typed text,
    and the comment list does not gain a row.
