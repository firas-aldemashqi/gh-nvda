# Accessibility tree: the profile

What NVDA should see on `profile.view`, hosted in the list region (region 3). Notation as in
`uia-tree-shell.md`.

The same screen serves three entries: the sidebar's «الملف الشخصي» section, which opens the signed-in
account's own profile; «فتح ملف المالك» on the repository list, which opens the owner of the selected
repository; and «فتح ملف الكاتب» on the issue detail, which opens the issue's author.

## With a loaded profile

```
Group "المنطقة الرئيسية"                                  region 3, name A11y.Landmark.Main
  Text "الملف الشخصي للمستخدم octocat"                     heading level 1, user data inside the sentence
  List "بيانات الملف الشخصي"                               Ar.Profile.View.Facts
    ListItem "الاسم: The Octocat"
    ListItem "اسم المستخدم: octocat"
    ListItem "النبذة: Building things."
    ListItem "المستودعات: 8"
    ListItem "المتابعون: 1345"
    ListItem "يتابع: 9"
    ListItem "المستودعات التي أضاف إليها نجمة: 42"
  RadioButton "المستودعات التي يملكها"  selected
  RadioButton "المستودعات التي أضاف إليها نجمة"
  List "المستودعات"
    ListItem "مستودع octocat/Hello-World، عام، آخر تحديث 20 كانون الأول 2026، 10:30"
  Button "عرض المزيد من المستودعات"                        visible only while a next page exists
  Edit "الحالة" (read-only, live polite)                   the state sentence, one tab stop
```

- **One fact per row.** The facts are a list, not a block of labels, so arrowing down reads one fact at a
  time and each row's Name is the whole fact. A missing name or bio is a row that says so
  (`Profile.Fact.NameEmpty`, `Profile.Fact.BioEmpty`); there is never a silent gap.
- **Tab order is the reading order**: facts (0), the owned list (1), the starred list (2), the
  repository rows (3), load more (4), status (5). The status pane is the last row of the screen, so
  tabbing forward never jumps back up the page.
- The two radio buttons are one group: arrow keys move between them, and choosing one reloads the
  repository list for that scope. Each row of that list is the sentence the repository list itself uses
  (`Repo.List.Item.A11y`), so a repository reads alike on both screens.
- `HelpText` on the repository list: «اضغط Enter لفتح بلاغات المستودع». Enter opens that repository's
  issues, exactly as it does on the repository list.

## States the same screen shows

| State | What appears |
| --- | --- |
| Loading | facts cleared, list cleared, status `Profile.View.Loading`, radio buttons disabled |
| Loaded | facts filled, heading names the account, status `Profile.View.Loaded`, announced politely |
| Repository list empty in this scope | status `Empty.Profile.Repos`, announced politely; the facts stay |
| Profile not found, or not visible to this token | facts cleared, list cleared, radios disabled, status `Profile.View.Error.NotFound`, announced assertively |
| Service not implemented | as above with `Error.NotImplemented.Body`, announced politely |
| Any other failure | as above with `ErrorText.Body`, announced assertively, `ErrorDialog` opens |
| Cancelled | status `Device.Cancelled` |
| Demo session | as the failure states, with `App.Demo.SignedOut`; nothing is requested |

**A failed load never looks like an empty profile.** An empty result is not one of the profile's states:
a profile that loaded always has its facts, and a repository list that is genuinely empty says
`Empty.Profile.Repos` while the facts stay on screen. A failure clears every fact row and every
repository row, disables the two scope buttons, announces its own sentence assertively and opens the
dialog, so nothing on the screen can be read as «this account has nothing».

## Focus behaviour

- Entering from the sidebar leaves focus in the sidebar, like every other list screen.
- Selecting a repository row records `repo:<id>` on the entry; `facts` is also an accepted id, so a back
  step can land on the fact list.
- Opening a profile from the repository list or the issue detail puts focus at the top of the new screen,
  because it is a deliberate step into a different screen.

## What to check on Windows with Accessibility Insights

1. The facts list's Name is «بيانات الملف الشخصي» and each row is a ListItem whose Name is one whole
   fact, with no empty row.
2. Arrowing through the facts announces each fact once, and the numbers are Latin digits.
3. Choosing «المستودعات التي أضاف إليها نجمة» reloads only the list; the facts and the heading stay.
4. The two radio buttons report as one group with the chosen one selected.
5. With the token revoked, the screen shows the failure sentence and no fact row at all, and the dialog
   opens once.
