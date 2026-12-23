# Accessibility tree: the issue edit form

What NVDA should see on `issues.edit`, hosted in the detail region (region 4). Notation as in
`uia-tree-shell.md`.

## With a loaded issue

```
Group "تفاصيل العنصر"                                     region 4, name A11y.Landmark.Details
  Text "تعديل البلاغ"                                      heading level 1
  Text "المستودع: firas/qalam"                              Ar.Issue.List.Repository
  Text "عنوان البلاغ"                                       heading level 2
  Edit "عنوان البلاغ"                                       the issue's current title
  Text "وصف البلاغ"                                        heading level 2
  Edit "وصف البلاغ"                                        the current description, Enter adds a line
  Button "معاينة الوصف"
  Text "معاينة النص"                                        heading level 2
  Edit "معاينة النص" (read-only, live polite)                the description as it will be read
  Text "التصنيفات"                                         heading level 2
  List "التصنيفات"                                         multiple selection, the issue's own labels selected
  Text "المسؤولون"                                         heading level 2
  List "المسؤولون"                                         multiple selection, the issue's own assignees selected
  Text "المرفقات"                                          heading level 2
  Text "أضف ملفًا من هذا الجهاز فيتحقق التطبيق من حجمه..."     Ar.Issue.Attach.Hint
  List "المرفقات المضافة"
    ListItem "المرفق shot.png، حجمه 12 كيلوبايت، وله رابط جاهز"
  Button "إضافة مرفق"   Button "إزالة المرفق"
  Text "لا ترفع واجهة GitHub البرمجية ملفات إلى البلاغات..."   Ar.Issue.Attach.NoUpload
  Button "حفظ التعديل"   Button "إلغاء التعديل"
  Text "لا يُرسل شيء قبل أن تختار حفظ التعديل..."             hint
  Edit "الحالة" (read-only, live polite)
```

Tab order: title (0), description (1), preview action (2), preview (3), labels (4), assignees (5),
attachments (6), add (7), remove (8), save (9), cancel (10), status (11).

## What the form does

- It opens on the issue's own values: the title, the description, the labels and the assignees GitHub
  reported are already in the fields and already selected in the two lists. A label or an assignee the
  account may no longer choose stays selected, because it is still on the issue.
- Nothing is sent while a field is typed: Enter adds a line and only the save button sends. Saving asks
  the confirmation question first, which names the number, the repository, the title, the labels and the
  assignees.
- After a save the issue detail opens again, so the reader hears what GitHub actually holds. Labels and
  assignees GitHub silently drops (it does that without push access and still answers 200) are each said
  in their own sentence after the success sentence.
- A failure keeps every character that was typed and says what did not happen; a failure that never
  reached GitHub says the outcome is unconfirmed instead, because the change may have been applied.

## The preview

`معاينة الوصف` renders the description as one Arabic sentence per construct: a heading, a bullet, a
numbered point, a quote, a link, an image, a table row, the start and the end of a code block. The
formatting marks are taken out of the words, and a code block keeps its characters exactly as typed,
because that text is what the reader is checking before posting. Nothing in the preview reaches GitHub,
and nothing in it changes what is sent.

## The attachments step

- `إضافة مرفق` asks for a path on this machine, then for the address GitHub gave the file after it was
  uploaded there. The file is checked for existence and for the size GitHub documents for its kind:
  10 MB for an image, 100 MB for a video, 25 MB for anything else.
- The app does not upload the file, and says so: GitHub's REST API has no endpoint that attaches a file
  to an issue, and the two requests that would add one are still open on GitHub's tracker. The note under
  the list says that, and the description gets a Markdown section built from the addresses.
- A file with no address is still listed, by name, with the sentence that says it has no link yet.

## States the same screen shows

| State | What appears |
| --- | --- |
| Loading | status `Issue.Edit.Loading` |
| Ready | status `Issue.Edit.Ready`, announced politely |
| No title | `Issue.Write.NoTitle`, focus moves to the title field, nothing is sent |
| Nothing to preview | preview pane and status `Issue.Preview.Empty` |
| No labels in the repository | status `Issue.Compose.NoLabels` |
| No permission to edit | the form is disabled and the status says `Issue.Edit.NoPermission` |
| Issue not found | the form is disabled and the status says `Issue.View.Error.NotFound` |
| Saved | `Issue.Edit.Saved`, announced assertively, then the issue detail opens |
| Failed | `Issue.Edit.SaveFailed`, assertive announcement, `ErrorDialog`, the typed text kept |
| Demo session | `Issue.Compose.Demo`, every field disabled |

## What to check on Windows with Accessibility Insights

1. Every field exposes ControlType Edit with the name of its section, and the two lists expose
   ControlType List with multi-select.
2. The preview is a read-only Edit whose Name is `Issue.Preview.Title`, and it is announced politely when
   it changes.
3. The save button is the only control that writes, and Escape or cancel returns to the issue without a
   change.
4. An attachment row's Name is its file name, its size and whether it has an address.
