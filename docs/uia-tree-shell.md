# Accessibility tree: the shell and the sign-in screen

What NVDA should see. WP9 confirms it with Accessibility Insights on the real machine; this file is the
specification the code was written against.

Notation: `Type "Name"` — type is the UI Automation control type, name is what the reader says.

## The window

`Window "عميل GitHub"` (`Ar.App.WindowTitle`). Direction is right-to-left on the window, so the sidebar
sits on the right.

## Sign-in screen (one window, no regions)

```
Window
  Text "تسجيل الدخول إلى GitHub"                 heading level 1
  Edit "تسجيل الدخول إلى GitHub" (read-only)     the body paragraph, focusable so it reads in full
  Edit "الصلاحيات المطلوبة" (read-only)          what the app will ask for
  Button "تسجيل الدخول"                          primary action, focus lands here first
  Group (hidden until a code arrives)
    Text "افتح صفحة GitHub وأدخل الرمز الظاهر."
    Edit "رمز التحقق" (read-only)                the code, focusable and selectable
    Text "يبقى للرمز n دقيقة"
    Button "نسخ الرمز"
    Button "فتح صفحة GitHub"
    Button "إلغاء الدخول"
  Separator
  Text "استخدام رمز وصول شخصي"                   heading level 2
  Text "رمز وصول شخصي من GitHub..."              help text
  Edit (password) "الصق رمز الوصول"
  Button "دخول"
  Button "دخول تجريبي بلا GitHub"                placeholder builds only
  Edit "الحالة" (read-only, live polite)         the result line
```

Announcements here: the code, assertively, as `A11y.Announce.DeviceCode`; a failure, assertively, with
the dialog; a success, politely, before the shell replaces the view.

## The shell: five regions, F6 order

```
Window
  Group "الشريط العلوي"                          region 1
    Button "مسجّل الدخول باسم demo"               the account button
    Button "الإشعارات"
    Button "المستودعات"                          the repository switcher
    Edit "حقل البحث"                             runs the search on Enter
  Group "التنقل الرئيسي"                         region 2
    List "التنقل الرئيسي"
      ListItem "المستودعات، 1 من 14"
      ListItem "النجوم، 2 من 14"
      ListItem "المستودع، 3 من 14"
      ListItem "البلاغات، 4 من 14"
      ListItem "طلبات الدمج، 5 من 14"
      ListItem "الشيفرة، 6 من 14"
      ListItem "الإجراءات، 7 من 14"
      ListItem "الإصدارات، 8 من 16"
      ListItem "الأمان، 9 من 16"
      ListItem "المساعد، 10 من 16"
      ListItem "الإشعارات، 11 من 16"
      ListItem "المنظمات، 12 من 16"
      ListItem "الملف الشخصي، 13 من 16"
      ListItem "سجل الأخطاء، 14 من 16"
      ListItem "الحسابات، 15 من 16"
      ListItem "الإعدادات، 16 من 16"
  Group "المنطقة الرئيسية"                       region 3
    List "المستودعات"                            the hosted screen
      ListItem "مستودع owner/name، خاص، آخر تحديث 22 كانون الأول 2026، 19:40"
  Group "تفاصيل العنصر"                          region 4
    Edit "تفاصيل العنصر" (read-only)             detail of the selection, or the empty state
  Group "الحالة"                                 region 5
    Edit "الحالة" (read-only, multi-line)
      وضع تجريبي: بلا اتصال بـ GitHub
      المستودع: لا يوجد مستودع محدد
      الاتصال: بلا اتصال
      رصيد الطلبات: 0 من 0
      آخر إعلان: ...
      اضغط F6 للانتقال إلى منطقة أخرى
```

## Behaviour the tree depends on

- `Ctrl+F` puts focus in the one search field of the top bar, with what is there selected, and `Enter`
  in that field runs the search. Typing in it spends nothing: the search runs when the reader runs it.
- Every sidebar entry is found by its screen id, never by its position, so a section added later cannot
  move a shortcut or the account button onto another screen.
- `F6` moves focus to the first focusable element of the next region and announces
  `A11y.Announce.Region` politely, so the region name queues behind the element's own name.
- Every region carries an `AutomationProperties.Name` from `A11y.Landmark.*`, and the region
  announcement uses the same string, so the spoken word and the tree never disagree.
- Screens are hosted in region 3 and region 4 only. A screen declares its Arabic `AccessibleName`; the
  shell never invents one.
- No text is drawn by hand. Long text is a read-only `Edit`, which is what makes the whole-issue read and
  line-by-line navigation work.
- The status bar is one multi-line read-only `Edit`, not a row of labels: one tab stop, one read command.
- A failed operation opens `ErrorDialog`: a heading, the Arabic sentence as a read-only `Edit` with focus
  on it, the technical detail underneath, and one close button that is also the cancel button.

## The log screen

```
Group "المنطقة الرئيسية"
  Text "سجل الأخطاء"                              heading level 1
  Button "تحديث"  Button "نسخ"  Button "احذف السجل"
  List "البلاغات المسجّلة"
    ListItem "22 كانون الأول 2026، 19:44، خطأ، تحميل قائمة المستودعات: غير موصول بعد"
  Edit "تفاصيل البلاغ" (read-only)
```

## The screens WP3 added

`repositories.list`, `issues.list`, `issues.detail` and `issues.compose` are specified in their own
files: `uia-tree-repositories.md`, `uia-tree-issues-list.md`, `uia-tree-issue-detail.md` and
`uia-tree-issue-write.md`. The new-issue form is hosted in the detail region, so the list behind it keeps
its pages, its filter and its selection while the form is open.

`code.edit` is in `uia-tree-code.md` with the rest of the code screens: the editor, its review step and
its commit live in the detail region, and the read-only file screen holds no write path.

`assistant.chat` is in `uia-tree-assistant.md`.

`starred.list` and `repository.detail` are in `uia-tree-social.md`; `pr.list` and `pr.detail` are in
`uia-tree-pull-requests.md`; `search.results` is in `uia-tree-search.md`. All four are hosted in the
list or the detail region, so the sidebar stays one flat level.

The code and Actions sections are specified in their own files too: `uia-tree-code.md` for
`code.tree`, `code.file` and `code.commit`, and `uia-tree-actions.md` for `actions.runs` and
`actions.run`. The sidebar's «الكود» and «الإجراءات» sections host them, they belong to the repository
last opened like the issue section does, and the status bar carries one more line, `Status.Branch`,
while a code screen is open.

Two things about them change what the shell shows:

- The sidebar's «البلاغات» section now hosts `issues.list` in region 3 instead of the stand-in. The
  section belongs to the repository last opened from the list; with none opened, the screen says
  «لا مستودع محدد» rather than showing an empty list.
- The status bar carries one more line when an issue is open: `Status.Issue` with the issue number.
  The repository line shows the repository last opened instead of «لا يوجد مستودع محدد».
