# Accessibility tree: the discussion screens

What NVDA and TalkBack should see on `discussions.list`, `discussions.detail` and `discussions.compose`.
Notation as in `uia-tree-shell.md`: `Type "Name"` — control type, then what the reader says.

Every sentence below comes from `Resources/strings.ar.json`; the key is named where it matters. Nothing on
these screens is drawn by hand: each block of text is a real, read-only text field a reader can enter, arrow
through and copy.

## `discussions.list` — the discussions of one repository (list region, region 3)

```
Group "المنطقة الرئيسية"                                  region 3, name A11y.Landmark.Main
  Text "النقاشات"                                         heading level 1, Discussion.List.Title
  Text "مستودع octocat/hello-world"                       Discussion.List.Repository, user data kept as is
  ComboBox "تصفية النقاشات حسب الفئة"                     Discussion.List.Category.Control
      كل الفئات                                            Discussion.List.Category.All, the default
      <each category GitHub returned, by its own name>
  ComboBox "ترتيب النقاشات"                               Discussion.List.Sort.Control
  Button "تحديث"
  Button "نقاش جديد"                                      Discussion.List.New
  Edit "الحالة" (read-only, live polite)
  List "النقاشات"
    ListItem "نقاش 7، خطة الإصدار القادم، الفئة إعلانات، بدأه firas، 4 تعليق، آخر تحديث …"
  Button "عرض المزيد من النقاشات"                          Discussion.List.More, only while a next page exists
  Text "اضغط Enter لفتح النقاش"                            Discussion.List.Hint.Open
```

- Tab order: the category (0), the order (1), refresh (2), the new-discussion action (3), the list (4),
  load more (5), the status line (6).
- The categories are read from GitHub before the first page, so the filter offers the repository's own
  categories. A repository whose discussions are turned off answers with no category, and the screen says
  so once (`Discussion.List.NoCategories`) instead of leaving an empty filter.
- A failed category read does not stop the list: it opens on «كل الفئات» and says
  `Discussion.List.CategoriesFailed`. The failure is also in the log.
- Enter on a row opens `discussions.detail` in the detail region, and the row's element id is restored on the
  way back.
- The row's spoken name is the number, the title, the category, the author, the comment count and the last
  change, and its badges repeat the category and the state as words: open, open with a chosen answer,
  locked, locked with a chosen answer.

## `discussions.detail` — one discussion and its thread (detail region, region 4)

```
Group "تفاصيل العنصر"                                     region 4, name A11y.Landmark.Details
  Text "#7 خطة الإصدار القادم"                            heading level 1
  Edit "بيانات النقاش" (read-only)
      الفئة: إعلانات
      الحالة: مفتوح
      بدأه firas في …
      آخر تحديث …
      التعليقات: 4 تعليق
  Button "فتح ملف صاحب النقاش"
  Text "نص النقاش"                                        heading level 2
  Edit "نص النقاش" (read-only)
  Text "التعليقات"                                        heading level 2
  List "التعليقات"
    ListItem "تعليق 1، كتبه layla، …"
    ListItem "ردّ 2 على layla، كتبه firas، …"
  Edit "نص التعليق المحدد" (read-only)
  Button "ردّ على التعليق المحدد"
  Button "تحديث"
  Text "تعليق جديد"                                       heading level 2
  Edit "تعليق جديد" (writable, multi-line)
  Button "إرسال التعليق"
  Text "لا يُرسل أي تعليق حتى تختار زر الإرسال."
  Edit "الحالة" (read-only, live polite)
```

- The thread is flat, in reading order: each comment is followed by its replies, and a reply's spoken name
  says which comment it answers and who wrote that comment. A comment whose replies GitHub counted but did
  not return says how many are not shown (`Discussion.View.Comment.HiddenReplies`), so a thread never looks
  shorter than it is.
- The chosen answer is a word in the comment's own name (`Discussion.View.Comment.Answer`), not a colour.
- Sending is the button only: Enter inside the field adds a line. A reply asks first
  (`Discussion.Write.ConfirmReply`), naming the comment it answers and the discussion.
- A blank field is refused before anything is sent (`Discussion.Write.NoComment`) and focus returns to it.
- A locked discussion disables both write controls and the hint says why: GitHub refuses a comment on one.
- A success is one Arabic sentence, then the discussion is re-read so the reader hears what is on GitHub.
  A failure says nothing changed and keeps every typed character; when GitHub never answered, the sentence
  says the outcome is unconfirmed (`Discussion.Write.Unconfirmed`) instead of claiming nothing happened.

## `discussions.compose` — a new discussion (detail region)

```
Text "نقاش جديد"                                          heading level 1
Text "مستودع octocat/hello-world"
Text "الفئة"                                              heading level 2
ComboBox "الفئة"                                          the repository's categories, the first one selected
Text "عنوان النقاش"                                       heading level 2
Edit "عنوان النقاش" (single line)
Text "نص النقاش"                                          heading level 2
Edit "نص النقاش" (multi-line)
Button "إنشاء النقاش"
Text "لا يُنشأ النقاش حتى تختار زر الإنشاء وتجيب عن سؤال التأكيد."
Edit "الحالة" (read-only, live polite)
```

- Tab order: the category (0), the title (1), the body (2), the create action (3), the status line (4).
- A repository with no category cannot host a discussion: the form says so (`Discussion.Compose.NoCategories`)
  and stays disabled rather than offering a button GitHub would refuse.
- Missing category, title or body each have their own sentence and their own focus target.
- The confirmation question names the repository, the category and the title, one per line.

## States the three screens show

| State | What appears |
| --- | --- |
| No repository chosen (list) | status `Discussion.List.NoRepository`, announced politely, controls disabled |
| Loading | status `Discussion.List.Loading`, `Discussion.View.Loading` or `Discussion.Compose.Loading` |
| Loaded | status with the count; announced politely |
| No discussions | status two lines: `Empty.Discussions.Title` then `Empty.Discussions.Body` |
| Discussion gone or not visible | status `Discussion.View.Error.NotFound`, asserted, no dialog |
| Service not implemented | status `Error.NotImplemented.Body`, politely announced, no dialog |
| Any other failure | status `ErrorText.Body`, assertive announcement, `ErrorDialog` |
| Demo session | `Discussion.View.Demo` or `Discussion.Compose.Demo`; nothing is requested |
| Cancelled | status `Device.Cancelled` |

## What is not verified here

No window was shown: there is no WPF on the machine this was written on, so no key was pressed and no
announcement was heard. The GraphQL documents and their replies are GitHub's documented shapes, driven in
the tests through a stub transport; nothing here was tried against the live API. Whether a particular
repository's thread falls on the side of GitHub's comment ceiling is something only the live service answers.
