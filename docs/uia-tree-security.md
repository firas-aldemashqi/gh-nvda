# Accessibility tree: the security alerts

What NVDA should see on `security.list`, hosted in the list region (region 3). Notation as in
`uia-tree-shell.md`.

## With rows

```
Group "المنطقة الرئيسية"                                    region 3
  Text "الأمان"                                            heading level 1, Ar.Security.Title
  Text "المستودع: firas/qalam"
  ComboBox "نوع التنبيهات"                                   Ar.Security.Kind.Control
    ListItem "تنبيهات الاعتماديات"   ListItem "فحص الشيفرة"   ListItem "فحص الأسرار"
  ComboBox "تصفية حالة التنبيهات"                             Ar.Security.List.Filter.State
    ListItem "المفتوحة"   ListItem "كل الحالات"
  Button "تحديث"
  Edit "الحالة" (read-only, live polite)
  List "الأمان"
    ListItem "تنبيهات الاعتماديات: التنبيه 4، ثغرة في قراءة الملفات المضغوطة، شدته عالية، وحالته مفتوح"
  Button "عرض المزيد من التنبيهات"                            visible only while a next page exists
```

- Tab order: the kind (0), the state filter (1), refresh (2), the list (3), load more (4), status (5).
- The row's Name is `Security.Item.A11y`: the kind, the number, what the alert is about, its severity in
  words and its state in words. The Latin values are isolated so their own order holds.
- `Enter` on a row opens that alert on github.com, which is where its full detail and its dismissal live.

## The selected alert

Selecting a row puts one labelled line per fact in the status pane, so a reader can step through them
instead of hearing one long block:

```
النوع: تنبيهات الاعتماديات
الرقم: 4
ما يخصّه: ثغرة في قراءة الملفات المضغوطة تسمح بالكتابة خارج المجلد
أين: sharpzip، nuget، src/GhNvda.Services/GhNvda.Services.csproj
الشدة: عالية
الحالة: مفتوح
وقت الظهور: 20 كانون الأول 2026، 19:40
```

## The three lists

| List | Address | What a row says |
| --- | --- | --- |
| تنبيهات الاعتماديات | `GET /repos/{owner}/{repo}/dependabot/alerts` | the advisory's summary, the package, the ecosystem and the manifest file, the advisory's severity |
| فحص الشيفرة | `GET /repos/{owner}/{repo}/code-scanning/alerts` | the rule's description, the rule id, the file and the line, the tool, the security severity level when the rule carries one |
| فحص الأسرار | `GET /repos/{owner}/{repo}/secret-scanning/alerts` | the secret type's display name and its id; no severity, because GitHub reports none for this list |

- Every list takes `state=open` for the open filter and no `state` at all for every state.
- A secret scanning alert never shows the secret itself: the service declares no member for it, so the
  value cannot reach a screen, a log line or a spoken sentence.
- Severities and states arrive as English words; `SecurityText` is the one place they become Arabic, and
  a word GitHub does not document is reported as `Common.Unknown` or as "GitHub reported no severity"
  instead of being shown as it arrived.

## States the same screen shows

| State | What appears |
| --- | --- |
| Loading | status `Security.List.Loading` |
| Loaded | status `Security.List.Loaded` with the kind and the count; announced politely |
| More loaded | status `A11y.Announce.LoadedMore` |
| No open alerts | status two lines: `Security.List.Empty.Title` then `Security.List.Empty.Body` |
| The feature is off, or no permission | status `Security.List.Unavailable`, announced politely |
| No repository chosen | status `Security.List.NoRepository`, both filters disabled |
| An alert with no address | status `Security.OpenNoLink` |
| An alert opened | status `Security.OpenBrowser` |
| The browser did not open | status `Security.OpenFailed`, announced assertively |
| Any other failure | status `ErrorText.Body`, assertive announcement, `ErrorDialog` |
| Demo session | status `Security.Demo`, both filters and refresh disabled |

## What to check on Windows with Accessibility Insights

1. Both combos expose ControlType ComboBox with a Name that says which choice it is.
2. A row's Name carries the kind, the number, what it is, the severity and the state, all in Arabic.
3. Changing either combo starts again from the first page and announces the new count once.
4. `Enter` opens the alert in the browser; nothing is dismissed or changed from this screen.
