import json, io
path = 'Resources/strings.ar.json'
catalog = json.load(io.open(path, encoding='utf-8'))
added = {
 "Install.Title": "تثبيت عميل GitHub",
 "Install.Body": "بينثبّت التطبيق بمجلد لاتيني تحت Program Files، وبيحتاج صلاحية مدير.",
 "Install.PathLabel": "مجلد التثبيت",
 "Install.Install": "تثبيت",
 "Install.Uninstall": "إلغاء التثبيت",
 "Install.Close": "إغلاق",
 "Install.Working": "جارٍ العمل",
 "Install.Done": "تم التثبيت. صار عندك اختصار على سطح المكتب وفي قائمة ابدأ.",
 "Install.UninstallDone": "تم إلغاء التثبيت. إعداداتك الشخصية ما انحذفت.",
 "Install.Failed": "تعذّر إكمال التثبيت.",
 "Install.AlreadyInstalled": "التطبيق مثبّت بهذا المجلد.",
 "Install.NotInstalled": "التطبيق غير مثبّت.",
 "Install.PathNotLatin": "مسار التثبيت لازم يكون لاتيني بالكامل.",
 "Install.ShortcutDesktop": "اختصار سطح المكتب",
 "Install.ShortcutStartMenu": "اختصار قائمة ابدأ",
 "Install.RegistryEntry": "سجل إلغاء التثبيت في إعدادات ويندوز",
 "Install.SettingsNote": "إعداداتك بتضل بمجلد AppData تبع حسابك.",
 "Install.ConfirmUninstall": "رح ينحذف التطبيق واختصاراته. إعداداتك بتضل.",
 "Install.NeedsElevation": "لازم تشغّل المثبّت كمسؤول.",
 "Install.PayloadMissing": "ملفات التطبيق ما لقيتها جنب المثبّت.",
 "Install.Progress": "{0} بالمئة",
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
