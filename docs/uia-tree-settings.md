# Accessibility tree: the settings screen

What NVDA should see on `settings.app`, the screen hosted in the list region (region 3).
Notation as in `uia-tree-shell.md`: `Type "Name"` — control type, then what the reader says.

## The whole screen

```
Group "المنطقة الرئيسية"                                  region 3, name A11y.Landmark.Main
  Text "الإعدادات"                                       heading level 1
  Text "يُحفظ كل تغيير فور إجرائه."
  Text "عام"                                             heading level 2
  Text "القسم الذي يبدأ به التطبيق"
  ComboBox "القسم الذي يبدأ به التطبيق: المستودعات"        collapsed, 2 items
    ListItem "المستودعات"
    ListItem "سجل الأخطاء"
  Text "يفتح التطبيق هذا القسم عند كل تشغيل."
  Text "مدة حفظ السجل"
  ComboBox "مدة حفظ السجل: 7 أيام"                        collapsed, 3 items
    ListItem "7 أيام"
    ListItem "14 يومًا"
    ListItem "30 يومًا"
  Text "يحذف التطبيق ملفات السجل الأقدم من هذه المدة عند التشغيل."
  Text "إمكانية الوصول"                                   heading level 2
  CheckBox "إشعارات ويندوز: مفعّلة"                        checked
  Text "يعرض التطبيق إشعارات ويندوز عند وصول حدث جديد."
  CheckBox "الإعلان عن تقدم التنزيل: مفعّلة"                checked
  Text "يعلن NVDA عند بلوغ 25 و50 و75 و100 بالمئة."
  Text "الواجهة عربية فقط. أسماء المستودعات والملفات والفروع لا تُترجم."
  Button "استعادة الافتراضي"
```

- Tab order inside the screen: the two choices, then the two switches, then the reset button. The
  headings, the labels and the help lines are read in browse mode and are not tab stops.
- The name of every control is one phrase that carries the setting and its value, built by
  `SettingsText.Row`. The value is repeated in the name on purpose: NVDA already says whether a check
  box is checked, but a reader who lands on a combo box has no other way to learn which section or how
  many days is stored.
- `HelpText` on each control is the one sentence that says what the setting does. The same sentence is
  visible under the control, so a sighted reader sees what a reader hears.
- There is no save button. A change is written the moment the control changes, and the screen says so.

## What the screen says

| Action | Announcement | Priority |
| --- | --- | --- |
| Choose a section | `حُفظ إعداد القسم الذي يبدأ به التطبيق، والقيمة الآن المستودعات.` | polite |
| Choose a retention | `حُفظ إعداد مدة حفظ السجل، والقيمة الآن 14 يومًا، ويُطبق عند التشغيل القادم.` | polite |
| Turn a switch on | `حُفظ إعداد إشعارات ويندوز، والقيمة الآن مفعّلة.` | polite |
| Turn a switch off | `حُفظ إعداد إشعارات ويندوز، والقيمة الآن معطّلة.` | polite |
| Reset, confirmed | `أُعيدت كل الإعدادات إلى قيمها الافتراضية.` | polite |
| Any write that fails | `تعذر حفظ إعداد إشعارات ويندوز، ولم يتغير شيء.` | assertive |
| Reset that fails | `تعذر حفظ الإعدادات الافتراضية، ولم يتغير شيء.` | assertive |

- A failed write puts every control back on the value that is actually stored, and writes one warning
  to the log (`settings.save`, `Log.Message.SettingsNotSaved`). The screen never shows a change that did
  not land.
- The retention is the one setting applied at startup: the log store reads the number when it is
  constructed. Its sentence says so instead of implying the files were already dropped.

## What this screen deliberately does not have

| Not here | Why |
| --- | --- |
| The account, the token, sign-out | They belong to the accounts section. A second control that drops a token would be a second way to do one thing. |
| The download folder | The releases tree owns it (`DownloadPaths`, one folder per repository). A folder setting stored here would be a second source of truth, and this tree has no download code to read it. |
| A polling interval | Nothing in this tree polls. The only interval is the device-flow one GitHub itself sends, which is not a user choice. |
| A default repository | Nothing stores one: the shell remembers the repository opened last, in memory only. A stored value nothing reads would be a switch that changes nothing. |
| A language choice | The interface is Arabic only, by the project's own rule. The note says so instead of offering a list of one. |

## What to check on Windows with Accessibility Insights

- The name of each control reads the setting and its value in one breath, and changes when the value
  changes.
- The two combo boxes open with `Alt+Down`, move with the arrow keys, and announce the new sentence
  once, not twice.
- `Space` on a check box flips it, the sentence is heard, and focus stays on the check box.
- The reset button asks first; `Escape` cancels without changing anything.
- With the settings file made read-only, every change is announced as a failure and the control returns
  to its stored value.
