# Accessibility tree: the releases

What NVDA should see on `releases.list` (the list region, region 3) and `releases.detail` (the detail
region, region 4) for one repository. Notation as in `uia-tree-shell.md`. WP9 confirms it with
Accessibility Insights on the real machine; this file is what the code was written against.

## The list

```
Group "المنطقة الرئيسية"                                   region 3
  Text "الإصدارات"                                          heading level 1, Ar.Release.List.Title
  Text "مستودع octocat/hello-world"                         Ar.Release.List.Repository, user data kept as is
  ComboBox "طريقة عرض الإصدارات"                             Ar.Release.List.View.Control
    ListItem "الإصدارات"   ListItem "الوسوم"
  Button "تحديث"
  Edit "الحالة" (read-only, live polite)
  List "الإصدارات"                                          Ar.Release.List.Title
    ListItem "الإصدار 1.2.0، الوسم v1.2.0 ↵ نُشر في 20 كانون الأول 2026، عدد الملفات 2، الأحدث"
    ListItem "الإصدار 1.1.0، الوسم v1.1.0 ↵ نُشر في 2 تشرين الثاني 2026، عدد الملفات 0، إصدار منشور"
  Button "عرض المزيد من الإصدارات"                           visible only while a next page exists
```

- Tab order: view choice (0), refresh (1), list (2), load more (3), status (4).
- `HelpText` on the list: «اضغط Enter لفتح الإصدار».
- Every row is **one** automation name and **two** visible lines: the title line names the release and
  its tag, the metadata line carries the date, the file count and the state in words. The reader hears
  the two lines as one item, in that order, because that is the order they are built in.
- The state is words, never a flag: `مسودة` for a draft, `إصدار غير نهائي` for a pre-release, `الأحدث`
  for the one GitHub calls latest, and `إصدار منشور` for a published release with none of those flags. A
  release that is both a draft and a pre-release says both words.
- A draft has no publication date, so the line says `لم يُنشر بعد` instead of an empty date.
- Latin values (the name, the tag, the date, the numbers) are isolated with U+2066 … U+2069, so each one
  keeps its own order inside the Arabic sentence. NVDA does not read the two characters.

## The tags

The same screen with «الوسوم» chosen:

```
  List "الوسوم"                                             Ar.Release.List.Tags.Title
    ListItem "الوسم v0.9.0، 20 كانون الأول 2026 ↵ بلا إصدار منشور"
    ListItem "الوسم v0.8.0، تاريخ غير معروف ↵ بلا إصدار منشور"
```

- Tags are ordered by their commit date, newest first, which is what GitHub's `TAG_COMMIT_DATE` order
  means. A tag that points at something other than a commit carries no date and says `تاريخ غير معروف`.
- Enter on a tag opens `releases.detail` for that tag. A tag with nothing published lands on a screen
  that says so in one sentence rather than on a row that does nothing.

## One release

```
Group "تفاصيل العنصر"                                       region 4
  Text "الإصدار 1.2.0"                                      heading level 1, Ar.Release.Detail.Title
  Edit "بيانات الإصدار" (read-only, live polite)
      حالة الإصدار: الأحدث
      الوسم v1.2.0
      نُشر في 20 كانون الأول 2026
      نشره octocat
      الملفات: 2
  Text "ملاحظات الإصدار"                                    heading level 2
  Edit "ملاحظات الإصدار" (read-only)                        the release body, or «بلا ملاحظات»
  Text "الملفات"                                            heading level 2
  List "ملفات الإصدار"
    ListItem "تنزيل GhNvda-Setup-1.2.0-win-x64.exe، الحجم 101 ميجابايت ↵ عدد مرات التنزيل 12"
  ProgressBar "شريط التقدّم" (out of the tab order)
  Edit "حالة التقدّم" (read-only)                           the bytes so far, then the outcome
  Button "تنزيل الملف"
  Button "إلغاء التنزيل"                                    visible only while a download runs
  Button "فتح مجلد التنزيل"                                  visible only after a download finished
  Text "اضغط Enter لتنزيل الملف المحدد"
```

- Tab order: metadata (0), notes (1), file list (2), download (3), cancel (4), open folder (5),
  progress sentence (6).
- Every file row is one automation name and two lines: the action with the file name and its size, then
  how often it has been downloaded.
- The progress bar is never a tab stop. Its value is read from the sentence below it, which is what
  actually gets focus.
- The sentence under the bar is **not** a live region: it changes with every chunk, and a live region
  there would speak over itself for the length of the download.

## What the reader hears during a download

| Moment | What is spoken | Priority |
| --- | --- | --- |
| Started | «بدأ تنزيل GhNvda-Setup-1.2.0-win-x64.exe» | polite |
| 25, 50, 75 and 100 per cent, once each | «التقدّم، 50 بالمئة» | polite |
| Finished | «اكتمل تنزيل GhNvda-Setup-1.2.0-win-x64.exe، وحُفظ في C:\Users\firas\Downloads\GhNvda\octocat-hello-world\…» | polite |
| Cancelled | «أُلغي التنزيل» | polite |
| Failed | the Arabic sentence for the failure kind, assertively, with the dialog under it | assertive |

- The bar moves once every five per cent, not once per chunk: its own text is a live region, and a value
  that changes a hundred times a second is a reader that cannot finish a sentence.
- The line under the bar keeps the exact figure while it runs: «50 ميجابايت من 101 ميجابايت، 49 بالمئة».
- The finished line stays on the screen as two lines, the second one the full path, so the path can be
  read again and copied. The same path is what `فتح مجلد التنزيل` selects in Explorer.
- A failure leaves two lines: «فشل تنزيل <file>» and the Arabic sentence that says what to do. The
  technical detail (status code, GitHub's message) is in the error log and nowhere on this screen.

## States the screens show

| State | List screen | Detail screen |
| --- | --- | --- |
| No repository chosen | status `Release.List.NoRepository`; the view choice and refresh disabled; announced politely | not reachable |
| Loading | status `Release.List.Loading` / `LoadingTags` | metadata `Release.List.Loading` |
| Loaded | status `Release.List.Loaded` / `LoadedTags` with the count; announced politely | announced with the file count |
| More loaded | status `Release.List.LoadedMore`; announced politely; selection kept | — |
| Empty | `Empty.Releases.Title` then `Empty.Releases.Body`; or `Empty.Tags.Title` / `Body` | `Release.Detail.NotFound` when the tag carries no release, announced assertively |
| No files | — | `Release.List.Asset.Missing` in the status sentence; the download button stays disabled |
| Failure | status `ErrorText.Body`; assertive announcement; `ErrorDialog` | same, in the metadata block |

## Behaviour

- Changing the view reloads from the first page, renames the list and the load-more button, and
  announces the new count once.
- Enter on a release row opens `releases.detail` in the detail region and moves focus into it.
- The list entry remembers `release:<tag>` or `tag:<name>`, and the detail entry remembers
  `asset:<index>`, so `Alt+Left` returns to the row the reader left, announced with
  `A11y.Announce.FocusRestored`.
- Coming back does not reload the list: the shell keeps the live screen, so the pages already loaded, the
  selection and the scroll position survive and only focus is restored.
- Paging appends; the list is never rebuilt.
- `Ctrl+R` reloads the screen the reader is on without moving focus.

## What to check on Windows with Accessibility Insights

1. Each release row exposes one name that reads as two lines, title first, with no separate children.
2. The state words are spoken for a draft, a pre-release, the latest release and a plain published one.
3. Enter on a release row puts focus on the detail screen's first control, not back on the list.
4. During a download, exactly four percentage announcements arrive, then one completion sentence that
   carries the full path.
5. Cancelling a download says «أُلغي التنزيل» once and opens no dialog.
6. A failed download opens the dialog with the Arabic sentence and leaves the technical detail out of it.
7. `Alt+Left` returns focus to the same release row.
8. With no repository chosen the screen says so and asks for nothing from GitHub.
