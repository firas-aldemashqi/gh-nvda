# Accessibility tree: the repository list

What NVDA should see on `repositories.list`, the screen hosted in the list region (region 3).
Notation as in `uia-tree-shell.md`: `Type "Name"` — control type, then what the reader says.

## With rows

```
Group "المنطقة الرئيسية"                                  region 3, name A11y.Landmark.Main
  Text "المستودعات"                                       heading level 1, Ar.Repo.List.Title
  Edit "الحالة" (read-only, live polite)                  the status line, one tab stop
  List "المستودعات"                                       Ar.Repo.List.Title
    ListItem "مستودع octocat/hello-world، عام، آخر تحديث 22 كانون الأول 2026، 19:40"
    ListItem "مستودع octocat/secret، خاص، آخر تحديث 21 كانون الأول 2026، 08:05"
  Button "عرض المزيد من المستودعات"                        visible only while a next page exists
```

- The list is virtualised by item (`VirtualizingPanel.ScrollUnit=Item`, recycling on). Rows are
  appended when the next page arrives; the list is never rebuilt, so the row a reader is sitting on
  stays selected and stays in view.
- The row name is `Ar.Repo.List.Item.A11y` — full name, visibility, last update. Nothing else is in the
  name, so the row reads in one breath.
- `HelpText` on the list: "اضغط Enter لفتح بلاغات المستودع". Enter opens the issue list for that
  repository and moves focus into region 3 with the new screen.
- Tab order inside the screen: list (0), load-more (1), status (2).

## States the same screen shows

| State | What appears |
| --- | --- |
| Loading | status `Ar.Repo.List.Loading`; list empty |
| Loaded | status `Ar.Repo.List.Loaded` with the count; announced politely with `A11y.Announce.Loaded` |
| More loaded | status `Ar.Repo.List.LoadedMore`; announced with `A11y.Announce.LoadedMore`; selection and scroll unchanged |
| Empty account | status two lines: `Empty.Repos.Title` then `Empty.Repos.Body`; announced politely with the title |
| Service not implemented | status `Error.NotImplemented.Body`, politely announced; no dialog, no fake rows |
| Any other failure | status `ErrorText.Body` of the classified error; announced assertively; `ErrorDialog` opens with the sentence and the technical detail |
| Cancelled | status `Device.Cancelled` |

## Focus behaviour

- Entering the screen from the sidebar leaves focus in the sidebar. The list is reached with `F6` or
  `Tab`.
- Coming back from the issue list (`Alt+Left`) restores the row: the entry carries `repo:<id>`, the
  screen selects that row, scrolls it into view and focuses its container, then the shell announces
  `A11y.Announce.FocusRestored`.
- Selecting a row records `repo:<id>` on the current entry, so a later back step returns to it.
- The list is not rebuilt when the user comes back from the issue list: the loaded pages, the selection
  and the scroll position are the same ones, and only focus moves.

## What to check on Windows with Accessibility Insights

1. The List's Name is "المستودعات" and its ControlType is List; each row is a ListItem whose Name is the
   full sentence above.
2. Arrowing through 200+ rows announces row N each time and never re-reads the whole list.
3. After "عرض المزيد", the focused row is unchanged and the new rows are announced once, not per row.
4. The load-more button disappears on the last page.
5. `Alt+Left` from the issue list puts focus back on the same repository row, not on the first row.
