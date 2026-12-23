# Accessibility tree: the notification inbox

What NVDA should see on `notifications.list`, hosted in the list region (region 3).
Notation as in `uia-tree-shell.md`.

## With rows

```
Group "المنطقة الرئيسية"                                    region 3
  Text "الإشعارات"                                          heading level 1, Ar.Notify.Title
  ComboBox "تصفية الإشعارات"                                 Ar.Notify.List.Filter.Control
    ListItem "غير المقروء"   ListItem "الكل"                  the selected one is what the list shows
  Button "تعليم الإشعار كمقروء"                               Ar.Notify.MarkOne, enabled only for an unread selection
  Button "تعليم الكل كمقروء"                                  Ar.Notify.MarkRead, enabled while anything is unread
  Button "تحديث"
  Edit "الحالة" (read-only, live polite)
  List "الإشعارات"                                          Ar.Notify.Title
    ListItem "إشعار عن Greetings، من نوع بلاغ، في مستودع octocat/Hello-World، وصل 22 كانون الأول 2026، 19:40، غير مقروء"
  Button "عرض المزيد من الإشعارات"                           visible only while a next page exists
  CheckBox "إظهار الإشعارات في ويندوز"                        checked, and the only control on this screen that is not about the list
```

- Tab order: filter (0), mark one (1), mark all (2), refresh (3), list (4), load more (5), status (6),
  the Windows-notification switch (7).
- `HelpText` on the list: "اضغط Enter لفتح الإشعار".
- The row name is `Ar.Notify.List.Item.A11y` and carries all five facts in one sentence: what it is
  about, its type, its repository, when it arrived, and its state in words. The subject title and the
  repository are user data: never translated, never truncated, and isolated so their own order holds
  inside the Arabic sentence.

## The selected notification

Selecting a row puts four labelled lines in the status pane, one fact per line, so a reader can step
through them instead of hearing one long block:

```
إشعار عن Greetings
المستودع: octocat/Hello-World، النوع: بلاغ، وقت الوصول: 22 كانون الأول 2026، 19:40
لم تقرأ هذا الإشعار بعد
أشار إليك أحدهم في الموضوع
```

The third line is the state in words (`Notify.Detail.Unread` / `Notify.Detail.Read`), and the fourth is
why it arrived (`Notify.Reason.*`, one sentence per reason GitHub documents).

## States the same screen shows

| State | What appears |
| --- | --- |
| Demo session | status `App.Demo.SignedOut`; the filter, both commands and refresh are disabled; announced politely |
| Loading | status `Notify.List.Loading` |
| Loaded | status two lines: `Notify.List.Loaded` with the count, then `Notify.Unread` with how many of them are unread |
| More loaded | status `Notify.List.LoadedMore`; announced with `A11y.Announce.LoadedMore`; selection kept |
| Nothing unread | status two lines: `Empty.Notifications.Title` then `Empty.Notifications.Body`; announced politely |
| Nothing at all under the whole filter | status two lines: `Notify.Empty.All.Title` then `Notify.Empty.All.Body` |
| One notification marked read | status `Notify.Read.Kept` under the unread filter, `Notify.Read.Done` under the whole inbox; announced politely |
| Everything marked read | status `Notify.Read.AllDone` with the count; announced politely |
| Nothing unread to mark | status `Notify.Read.None`; announced politely |
| A notification with no address | status `Notify.Open.NoLink`; announced politely |
| A row opened on GitHub | status `Notify.Open.Browser`; announced politely |
| The browser did not open | status `Notify.Open.Failed`; announced assertively |
| Any failure from GitHub | status `ErrorText.Body`, assertive announcement, `ErrorDialog` |
| Cancelled | status `Notify.List.Cancelled` |
| No registered app identity | the switch is off, disabled, and `Notify.Settings.Unavailable` sits under it |

## Behaviour

- Changing the filter reloads from the first page and announces the new count once. `Ctrl+R` refreshes
  without moving focus. `Ctrl+M` marks the selected notification read; `Ctrl+Shift+M` marks them all.
- Enter on a row opens the thing it is about: an issue opens `issues.detail` in the detail region
  (region 4) and moves focus into it; anything else opens on github.com in the browser.
- Opening a notification also marks it read, which is what clicking one in GitHub's own inbox does. If
  that write fails, the open still happens, the row keeps saying it is unread, and the failure is in the
  log instead of in a dialog over the screen the user asked for.
- Marking one read never removes the row: under the unread filter it stays until the next load, because
  a row that disappears under the reader is worse than a row that says it was read.
- The entry remembers `notify:<id>`, so `Alt+Left` returns to that row, announced with
  `A11y.Announce.FocusRestored`. Coming back does not reload the screen; the shell keeps the live list.
- Activating a Windows notification opens the app on that notification: the sidebar moves to this
  section and focus lands on that row, by the same `notify:<id>` id.

## What to check on Windows with Accessibility Insights

1. The list exposes ControlType List with one Name, and each row one Name built from the five facts.
2. The state word changes from "غير مقروء" to "مقروء" after marking a row, without the list rebuilding.
3. Enter on an issue notification lands on the issue detail screen; Enter on a pull request notification
   opens the browser.
4. `Alt+Left` returns focus to the same notification row.
5. The switch reads its state as checked or unchecked, and is disabled with its reason when the app
   identity is not registered on the machine.
6. With the demo session the screen shows the signed-out sentence and no invented rows.
