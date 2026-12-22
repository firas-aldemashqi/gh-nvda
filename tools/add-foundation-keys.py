import json, io
path = 'Resources/strings.ar.json'
with io.open(path, encoding='utf-8') as handle:
    catalog = json.load(handle)

added = {
 "App.Demo.Banner": "وضع تجريبي: الخدمات غير موصولة بعد، وما في اتصال بـ GitHub.",
 "App.Shortcuts.Forward": "Alt مع السهم الأيمن للتقدم",
 "App.Shortcuts.ErrorLog": "Ctrl مع L لسجل الأخطاء",
 "Nav.Code": "الكود",
 "Nav.Actions": "الإجراءات",
 "A11y.Landmark.TopBar": "الشريط العلوي",
 "A11y.Announce.Region": "المنطقة: {0}",
 "Status.Repository": "المستودع: {0}",
 "Status.NoRepository": "لا يوجد مستودع محدد",
 "Status.Branch": "الفرع: {0}",
 "Status.Connection": "الاتصال: {0}",
 "Status.RateLimit": "رصيد الطلبات: {0} من {1}",
 "Status.LastAnnouncement": "آخر إعلان: {0}",
 "Status.NoAnnouncement": "لا إعلان بعد",
 "Date.Pattern.DateTime": "{0} {1} {2}، {3}",
 "Date.Pattern.Date": "{0} {1} {2}",
 "Date.Month.Jan": "كانون الثاني",
 "Date.Month.Feb": "شباط",
 "Date.Month.Mar": "آذار",
 "Date.Month.Apr": "نيسان",
 "Date.Month.May": "أيار",
 "Date.Month.Jun": "حزيران",
 "Date.Month.Jul": "تموز",
 "Date.Month.Aug": "آب",
 "Date.Month.Sep": "أيلول",
 "Date.Month.Oct": "تشرين الأول",
 "Date.Month.Nov": "تشرين الثاني",
 "Date.Month.Dec": "كانون الأول",
 "Empty.NotBuilt.Title": "غير مبني بعد",
 "Empty.NotBuilt.Body": "قسم {0} ما بينبنى بهذه الموجة. بيوصله الوكيل المسؤول عنه.",
 "Error.NotImplemented.Title": "غير موصول بعد",
 "Error.NotImplemented.Body": "هاد الجزء ما بينبنى بهذه النسخة بعد. بيوصله الوكيل المسؤول عنه.",
 "Error.WindowsUnsupported.Title": "نظام غير مدعوم",
 "Error.WindowsUnsupported.Body": "التطبيق بيحتاج ويندوز 10 إصدار 1809 أو أحدث.",
 "Auth.Demo.Button": "دخول تجريبي بلا GitHub",
 "Auth.Demo.Help": "بيفتح القشرة بلا اتصال. البيانات فاضية، وما في شي بينحفظ.",
 "Repo.NoDescription": "بلا وصف",
 "Log.Title": "سجل الأخطاء",
 "Log.List.Label": "البلاغات المسجّلة",
 "Log.List.Empty": "ما في بلاغات مسجّلة.",
 "Log.Detail.Label": "تفاصيل البلاغ",
 "Log.Detail.Empty": "اختر بلاغًا لعرض تفاصيله.",
 "Log.Entry": "{0}، {1}، {2}: {3}",
 "Log.Level.Info": "معلومة",
 "Log.Level.Warning": "تحذير",
 "Log.Level.Error": "خطأ",
 "Log.Refresh": "تحديث السجل",
 "Log.CopyDetails": "انسخ تفاصيل البلاغ",
 "Log.ClearAll": "احذف السجل",
 "Log.Confirm.Title": "حذف السجل",
 "Log.Confirm.Body": "رح ينحذف سجل هذا الجهاز كله. ما في رجعة.",
 "Log.Confirm.Yes": "احذف",
 "Log.Cleared": "تم حذف السجل",
 "Log.Loaded": "تم تحميل {0} بلاغًا",
 "Log.EmptyDetail": "بلا تفاصيل تقنية.",
 "Log.Folder": "المجلد: {0}",
 "Log.Operation.AppStartup": "بدء التطبيق",
 "Log.Operation.AuthDeviceFlow": "تسجيل الدخول بـ device flow",
 "Log.Operation.AuthToken": "تسجيل الدخول برمز وصول",
 "Log.Operation.AuthDemo": "دخول تجريبي",
 "Log.Operation.RepoList": "تحميل قائمة المستودعات",
 "Log.Operation.LogRead": "قراءة السجل",
 "Log.Operation.LogClear": "حذف السجل",
 "Log.Message.AppStarted": "بدأ التطبيق",
 "Log.Message.AppStopped": "أُغلق التطبيق",
 "Log.Message.SignedIn": "تم تسجيل الدخول باسم {0}",
 "Log.Message.SignedOut": "تم تسجيل الخروج",
 "Log.Message.Loaded": "تم تحميل {0} عنصرًا",
 "Log.Message.LogCleared": "تم حذف السجل",
 "Log.Message.NotConnected": "الخدمة غير موصولة في هذه النسخة",
 "Log.Message.Cancelled": "أُلغي الطلب",
 "Log.Message.DemoSession": "جلسة تجريبية بلا اتصال بـ GitHub باسم {0}",
}

count = 0
for key, value in added.items():
    if key not in catalog:
        catalog[key] = value
        count += 1

with io.open(path, 'w', encoding='utf-8', newline='\n') as handle:
    json.dump(catalog, handle, ensure_ascii=False, indent=2)
    handle.write('\n')
print('added', count, 'total', len(catalog))
