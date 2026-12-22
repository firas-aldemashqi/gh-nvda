# Accessibility tree: the issue list

What NVDA should see on `issues.list`, hosted in the list region (region 3) for one repository.
Notation as in `uia-tree-shell.md`.

## With rows

```
Group "المنطقة الرئيسية"                                  region 3
  Text "البلاغات"                                         heading level 1, Ar.Issue.List.Title
  Text "مستودع octocat/hello-world"                        Ar.Issue.List.Repository, user data kept as is
  ComboBox "تصفية البلاغات"                                Ar.Issue.List.Filter.Control
    ListItem "مفتوح"   ListItem "مغلق"   ListItem "الكل"     the selected one is what the list shows
  ComboBox "ترتيب البلاغات"                                Ar.Issue.List.Sort.Control
    ListItem "آخر تحديث"  ListItem "الأحدث"  ListItem "الأقدم"  ListItem "الأكثر تعليقًا"
  Button "تحديث"
  Edit "الحالة" (read-only, live polite)
  List "البلاغات"                                          Ar.Issue.List.Title
    ListItem "بلاغ 412، تعذر تحميل القائمة، فتحه octocat، 3 تعليق، آخر تحديث 22 كانون الأول 2026، 19:40"
  Button "عرض المزيد من البلاغات"                          visible only while a next page exists
```

- Tab order: filter (0), sort (1), refresh (2), list (3), load-more (4), status (5).
- `HelpText` on the list: "اضغط Enter لفتح البلاغ".
- The row name is `Ar.Issue.List.Item.A11y`: number, title, author, comment count, last update. The
  title is user data and is never translated or truncated.
- The two combos announce their own name before the selected value, because the value alone ("مفتوح")
  does not say what it filters.

## States the same screen shows

| State | What appears |
| --- | --- |
| No repository chosen | status `Issue.List.NoRepository`; the combos, refresh and load-more are disabled; announced politely |
| Loading | status `Issue.List.Loading` |
| Loaded | status `Issue.List.Loaded` with the count; announced politely |
| More loaded | status `Issue.List.LoadedMore`; announced with `A11y.Announce.LoadedMore`; selection kept |
| No issues under this filter | status two lines: `Empty.Issues.Title` then `Empty.Issues.Body` (the body names the filter); announced politely |
| Service not implemented | status `Error.NotImplemented.Body`, politely announced, no dialog |
| Any other failure | status `ErrorText.Body`, assertive announcement, `ErrorDialog` |
| Cancelled | status `Device.Cancelled` |

## Behaviour

- Changing the filter or the order reloads from the first page and announces the new count once.
  `Ctrl+R` refreshes without moving focus.
- Enter on a row opens `issues.detail` in the detail region (region 4) and moves focus into it.
- The detail entry remembers `issue:<number>`, so `Alt+Left` returns to that row, announced with
  `A11y.Announce.FocusRestored`.
- Coming back does not reload the screen: the shell keeps the live list, so the pages already loaded,
  the selection and the scroll position survive and only focus is restored. A row that has gone since
  (a refresh, a filter change) leaves the reader at the top of the screen instead of nowhere.
- Paging appends; the list is never rebuilt, so a reader sitting on row 12 keeps row 12.

## What to check on Windows with Accessibility Insights

1. Both combos expose ControlType ComboBox and a Name that says what they filter or order.
2. Changing the filter with the keyboard announces the new count exactly once.
3. Enter on a row puts focus on the detail screen's first control, not back on the list.
4. `Alt+Left` returns focus to the same issue row.
5. With the demo session (placeholder services) the screen shows the not-implemented sentence and no
   invented rows.
