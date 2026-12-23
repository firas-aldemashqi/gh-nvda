# Accessibility tree: the gist screens

What NVDA and TalkBack should see on `gists.list`, `gists.detail` and `gists.compose`. Notation as in
`uia-tree-shell.md`.

A gist belongs to the account, not to a repository, so these three screens need no repository and never say
there is none. The section is the third in the sidebar for that reason: it sits with the account's own things,
not with the repository tabs.

## `gists.list` — the signed-in account's gists (list region, region 3)

```
Group "المنطقة الرئيسية"                                  region 3, name A11y.Landmark.Main
  Text "Gists"                                            heading level 1, Gist.List.Title
  Text "يعرض هذا القسم مقتطفاتك على GitHub، …"              Gist.List.Scope
  Button "تحديث"
  Button "مقتطف جديد"                                      Gist.List.New
  Edit "الحالة" (read-only, live polite)
  List "Gists"
    ListItem "مقتطف aa5a315d61ae9438b18d، مقتطفات من ضبط الاتجاه في WPF، 2 ملف، عام، آخر تحديث …"
  Button "عرض المزيد من المقتطفات"
  Text "اضغط Enter لفتح المقتطف"
```

- Tab order: refresh (0), the new-gist action (1), the list (2), load more (3), the status line (5).
- The list endpoint reports each file's name, size and address but not its text, so a row counts its files and
  never claims to hold text it did not read.
- GitHub reports no total for this endpoint, so the next page is offered only while a page came back full, and
  the count in the status line is the count of rows loaded, not a number GitHub never sent.
- Enter on a row opens `gists.detail` in the detail region; the row's element id is restored on the way back.

## `gists.detail` — one gist, its files, and the edit panel (detail region, region 4)

```
Group "تفاصيل العنصر"                                     region 4, name A11y.Landmark.Details
  Text "مقتطفات من ضبط الاتجاه في WPF"                     heading level 1, the description
  Edit "المقتطف" (read-only)
      الظهور: عام
      المالك: firas
      تاريخ الإنشاء: …
      آخر تحديث: …
      التعليقات: 1 تعليق
      عنوان المقتطف: https://gist.github.com/…
  Text "الملفات"                                          heading level 2
  List "الملفات"
    ListItem "ملف 1، rtl.cs، 56 بايت، C#"
    ListItem "ملف 2، notes.md، 64 بايت، Markdown"
  Edit "نص الملف" (read-only, the selected file's text)
  Button "تعديل المقتطف"
  Button "تحديث"
  Border (edit panel, collapsed until the edit action is chosen)
    Text "تعديل المقتطف"                                  heading level 2
    Text "عدّل الوصف أو نص الملف ثم اختر حفظ التعديل. …"
    Text "الوصف"                                          heading level 3
    Edit "الوصف" (single line, the gist's current description)
    Text "اسم الملف"                                      heading level 3
    Edit "اسم الملف" (read-only: which file this save writes)
    Text "نص الملف"                                       heading level 3
    Edit "نص الملف" (multi-line, the selected file's current text)
    Button "حفظ التعديل"
    Button "إلغاء التعديل"
  Text "لا يُحفظ أي تعديل حتى تختار زر الحفظ."
  Edit "الحالة" (read-only, live polite)
```

- Tab order: the metadata (0), the files (1), the selected file's text (2), edit (3), refresh (4), then the
  edit panel's own fields (5..9), then the status line (10).
- The edit panel opens with the gist's current text in its fields and sends only what changed: saving a
  description cannot rewrite a file, and saving one file leaves the description alone. That is the whole
  reason the panel compares before it sends.
- The file the panel edits is the one that was selected when it opened, named in a read-only field, so arrowing
  through the list cannot change which file a save writes.
- A file GitHub reports as truncated is shown with the sentence that says so and its raw address, and it
  cannot be edited: the app did not read the whole file, so writing back the part it read would delete the
  rest of it.
- A save asks first (`Gist.Write.ConfirmUpdate`), naming the gist and what will change, one item per line.
  A save with nothing changed sends nothing (`Gist.Write.NothingChanged`).
- A success is one Arabic sentence, then the gist is re-read. A failure says nothing changed and keeps every
  typed character; when GitHub never answered, the sentence says the outcome is unconfirmed.

## `gists.compose` — a new gist (detail region)

```
Text "مقتطف جديد"                                         heading level 1
Text "يعرض هذا القسم مقتطفاتك على GitHub، …"              the same scope line as the list
Text "الوصف"                                              heading level 2
Edit "الوصف" (single line, may be empty)
Text "اسم الملف"                                          heading level 2
Edit "اسم الملف" (single line, help: notes.md)
Text "نص الملف"                                           heading level 2
Edit "نص الملف" (multi-line)
CheckBox "مقتطف عام" (unchecked)
Button "إنشاء المقتطف"
Text "لا يُنشأ المقتطف حتى تختار زر الإنشاء وتجيب عن سؤال التأكيد."
Edit "الحالة" (read-only, live polite)
```

- Tab order: the description (0), the file name (1), the file's text (2), the public switch (3), the create
  action (4), the status line (5).
- The public switch starts unchecked, which is GitHub's own default for a new gist: publishing is the choice
  that cannot be taken back quietly, so the form starts where the reader is safe and the hint says what each
  choice means.
- Missing file name and missing content each have their own sentence and their own focus target.
- The confirmation question names whether the gist is public and the file it starts with.

## States the three screens show

| State | What appears |
| --- | --- |
| Loading | status `Gist.List.Loading`, `Gist.View.Loading` |
| Loaded | status with the count, or `Gist.View.Loaded`; announced politely |
| No gists | status two lines: `Empty.Gists.Title` then `Empty.Gists.Body` |
| No files in a gist | the file pane says `Gist.View.Files.Empty` |
| Gist gone or not visible | status `Gist.View.Error.NotFound`, asserted, no dialog |
| Service not implemented | status `Error.NotImplemented.Body`, politely announced, no dialog |
| Any other failure | status `ErrorText.Body`, assertive announcement, `ErrorDialog` |
| Demo session | `Gist.List.Demo`, `Gist.View.Demo` or `Gist.Compose.Demo`; nothing is requested |
| Cancelled | status `Device.Cancelled` |

## What is not verified here

No window was shown and no key was pressed: there is no WPF on the machine this was written on. The REST
endpoints, their bodies and their replies are GitHub's documented shapes, driven in the tests through a stub
transport; nothing here was tried against the live API. In particular: no gist was created or edited on a real
account, so the PATCH body this app builds has never been accepted by GitHub itself, and no file's truncation
has been seen at the one-megabyte ceiling.
