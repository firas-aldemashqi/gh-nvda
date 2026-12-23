# Accessibility tree: the code screens

What NVDA should see on `code.tree`, `code.file`, `code.commit`, `code.commits` and `code.blame`.
Notation as in `uia-tree-shell.md`: `Type "Name"` — control type, then what the reader says.

## `code.tree` — one folder of one repository (list region, region 3)

```
Group "المنطقة الرئيسية"                                  region 3, name A11y.Landmark.Main
  Text "الكود"                                            heading level 1, Ar.Code.Tree.Title
  Text "مستودع octocat/hello-world"                        Ar.Code.Tree.Repository, user data kept as is
  Text "المسار src/lib"                                    Ar.Code.Tree.Path, the path isolated
  Button "إلى المجلد الأعلى"                               Ar.Code.Tree.Up, disabled at the root
  Button "تحديث"
  Button "عرض الإيداعات"                                    Ar.Code.Tree.Commits, Ctrl+H
  Text "الفرع أو الوسم"                                    Ar.Code.Ref.Label
  ComboBox "الفرع أو الوسم"                                the branches then the tags
    ListItem "فرع main"  ListItem "وسم v1.2.0"
  Edit "الحالة" (read-only, live polite)
  List "الكود"
    ListItem "مجلد components"
    ListItem "ملف app.cs"
    ListItem "مستودع فرعي vendor"
```

- Tab order: up (0), refresh (1), commits (2), the branch switch (3), the list (4), the status line (5).
- `HelpText` on the list: «اضغط Enter لفتح العنصر».
- `HelpText` on the switch: «اختر فرعًا أو وسمًا، فيُعرض المسار نفسه عنده».
- The switch is read once with the folder and refreshed with `Ctrl+R`; a repository that has more than
  three hundred branches or tags says so in the status line instead of showing a short list as the whole.
  A repository that could not be read says «تعذر تحميل الفروع والوسوم.» and the tree stays usable.
- Choosing another ref reopens the same path at that ref. A path that does not exist there answers
  `Code.Tree.Error.NotFound`, and the up button is the way out.
- `Ctrl+H` or the commits button opens `code.commits` for the branch, in the detail region, so the tree
  stays where the reader left it.
- Folders come first, then files, then submodules, each alphabetically by name. That is the order
  GitHub's own file browser uses, so a reader who knows the web interface finds the same thing in the
  same place.
- The row name is the kind and then the entry's own name (`Ar.Code.Tree.Item.Directory`,
  `Ar.Code.Tree.Item.File`, `Ar.Code.Tree.Item.Submodule`). The name is GitHub's data: it is isolated
  and never translated, reversed or shortened.
- The path line above the list says where the reader is, so a row does not have to repeat it. It reads
  «جذر المستودع» at the root.
- Enter on a folder loads that folder in the same region and puts focus on its first row. Enter on a
  file opens `code.file` in the detail region. Enter on a submodule says
  «لا يفتح التطبيق المستودعات الفرعية.» and does nothing else.

## States the same screen shows

| State | What appears |
| --- | --- |
| No repository chosen | status `Code.Tree.NoRepository`; up and refresh disabled; announced politely |
| Loading | status `Code.Tree.Loading` |
| Loaded | status `Code.Tree.Loaded` with the count; announced politely |
| Empty folder | status two lines: `Empty.Code.Title` then `Empty.Code.Body`; announced politely |
| Repository with no default branch | status `Code.Tree.NoBranch`, politely announced |
| Path gone (a folder deleted since) | status `Code.Tree.Error.NotFound`, asserted, no dialog |
| Service not implemented | status `Error.NotImplemented.Body`, politely announced, no dialog |
| Any other failure | status `ErrorText.Body`, assertive announcement, `ErrorDialog` |
| Demo session | status `App.Demo.SignedOut`; nothing is requested |
| Cancelled | status `Device.Cancelled` |

## `code.file` — one file, read-only (detail region, region 4)

```
Group "تفاصيل العنصر"                                     region 4, name A11y.Landmark.Details
  Text "app.cs"                                           heading level 1, the file's own name
  Edit "بيانات الملف" (read-only)
      المسار: src/lib/app.cs
      الفرع: main
      الحجم: 12 كيلوبايت
      عدد الأسطر: 340
      آخر إيداع 4f2a91c…، كتبه octocat في 22 كانون الأول 2026، 19:40
  Text "محتوى الملف"                                      heading level 2
  Edit "محتوى الملف" (read-only)                          the whole file, one read command
  Button "عرض تغييرات آخر إيداع"                           only when the file has a commit
  Button "عرض تاريخ الملف"                                  Ar.Code.History.Open, Ctrl+H
  Button "عرض مسؤولية الأسطر"                               Ar.Code.Blame.Open, Ctrl+B, only for a text file
  Edit "الحالة" (read-only, live polite)
```

- Tab order: metadata (0), content (1), the commit button (2), the edit button (3), the history button
  (4), the blame button (5), status (6).
- The history is about the path, so it is offered for every file the screen could read, binary ones
  included. The blame is about lines, so it is offered only for a file whose text the app has.
- Both blocks are real read-only fields, so one read command reads the block whole and the arrows move
  by line inside it.
- A file that has no text to show says so in the content pane instead of showing anything else:
  - `Code.File.State.Binary` — GitHub reports the file as binary.
  - `Code.File.State.TooLarge` with the size — the file is past the app's limit (512 KB), or GitHub
    truncated it. The app never shows part of a file as if it were the whole file.
  - `Code.File.State.Empty` — the file holds no text.
- `Code.File.NoCommit` replaces the last-commit line when GitHub reports no commit for the path.

## `code.commit` — one commit with its diff (detail region, region 4)

```
Group "تفاصيل العنصر"
  Text "Fix the parser"                                   heading level 1, the first line of the message
  Edit "بيانات الإيداع" (read-only)
      البصمة: 4f2a91c…
      الكاتب: octocat
      وقت الإيداع: 22 كانون الأول 2026، 19:40
      الأسطر المضافة: 42
      الأسطر المحذوفة: 7
      الملفات المتغيرة: 3 ملف
  Text "رسالة الإيداع"                                    heading level 2
  Edit "رسالة الإيداع" (read-only)                         the whole message
  Text "الملفات المتغيرة"                                  heading level 2
  List "الملفات المتغيرة"
    ListItem "ملف src/app.cs، معدّل، الأسطر المضافة 42، الأسطر المحذوفة 7"
  Text "الفرق"                                            heading level 2
  Edit "الفرق" (read-only)                                the selected file's unified diff
  Edit "الحالة" (read-only, live polite)
```

- Tab order: metadata (0), message (1), the file list (2), the diff (3), status (4).
- The diff is the tree's own `DiffPane`: every line is `00042 + added line`, so a reader hears the line
  number, the marker and then the code. There is no side-by-side table anywhere.
- A file GitHub sends no patch for (binary, or a diff it considers too large) shows
  `Code.Commit.Diff.Empty` in the diff pane rather than an empty box.
- `HelpText` on the list and on the diff: «أسطر الفرق مرقّمة، وكل سطر يبدأ بعلامة الإضافة أو الحذف».

## `code.commits` — the commits of a branch, or one file's history (detail region, region 4)

```
Group "تفاصيل العنصر"
  Text "الإيداعات"                                         heading level 1, or "تاريخ الملف" for a history
  Text "مستودع octocat/hello-world"
  Text "الفرع: main"                                        or "تاريخ الملف src/app.cs" for a history
  Edit "الحالة" (read-only, live polite)
  List "الإيداعات"
    ListItem "إيداع 4f2a91c، كتبه octocat، 22 كانون الأول 2026، 19:40: Fix the parser"
  Button "المزيد"                                           visible only while a full page came back
```

- Tab order: the list (0), more (1), the status line (2).
- `HelpText` on the list: «اضغط Enter لفتح الإيداع». Enter opens `code.commit` for that hash.
- A row shows the first seven characters of the hash, the author, the time and the first line of the
  message. The full hash is on the commit screen.
- The commits endpoint reports no total, so the status line says how many rows were loaded
  (`Code.Commits.Loaded`) and another page is offered only after a full page. No total is invented.
- Empty: `Code.Commits.Empty.Title` then `Code.Commits.Empty.Body`, or `Code.History.Empty.*` for a
  file nothing was ever committed to.

## `code.blame` — one file, line by line (detail region, region 4)

```
Group "تفاصيل العنصر"
  Text "app.cs"                                            heading level 1, the file's own name
  Edit "بيانات الملف" (read-only)
      المسار: src/lib/app.cs
      الفرع: main
      الحجم: 12 كيلوبايت
      عدد الأسطر: 340
      (and the state sentence when the file has no text)
  Text "أسطر الملف"                                        heading level 2
  List "أسطر الملف"
    ListItem "السطر 12، الإيداع 4f2a91c، كتبه octocat، 22 كانون الأول 2026، 19:40: let x = 1;"
  Edit "الحالة" (read-only, live polite)
```

- Tab order: metadata (0), the list (1), status (2).
- `HelpText` on the list: «اضغط Enter لفتح إيداع السطر». Enter opens `code.commit` for the commit that
  last changed that line, so the reader can see the whole change without losing the file.
- A line's own text comes last in the row, after where it is, so a reader hears the position before the
  code.
- A binary or oversized file shows its size and `Code.File.State.*` in the metadata block, the list stays
  empty, and the status line says `Code.Blame.NoText`.

## What to check on Windows with Accessibility Insights

1. The tree's List has ControlType List, Name "الكود", and each row's Name is "مجلد …" or "ملف …".
2. A path with mixed Arabic and Latin text reads in one direction: the path keeps its own order and
   the Arabic around it does not reverse it.
3. Enter on a folder puts focus on the first row of the new folder, not on the window.
4. `Alt+Left` from a file returns to the tree and lands on the file's own row.
5. A large file shows its size and the sentence, and the content pane is empty.
6. In a diff, a removed line whose text starts with `--` still appears, marked `-`.
7. The branch switch exposes ControlType ComboBox, Name "الفرع أو الوسم", and each item reads
   "فرع main" or "وسم v1.2.0"; choosing one reloads the same path at that ref.
8. `Ctrl+H` on the tree opens the commits of the branch in region 4 and leaves the tree in region 3.
9. On a blamed line, the row reads its number, its short hash, its author, its time and then the line's
   own text, and `Enter` lands on that commit.
