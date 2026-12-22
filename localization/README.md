# نصوص واجهة GitHub العربية

حزمة النصوص الكاملة لتطبيق سطح مكتب عربي لـ GitHub، مع قاعدة تجعل المفتاح الناقص يُفشل البناء بدل أن يظهر إنجليزيًا أو باسم مفتاح.

## المحتوى

```
README.md
docs/glossary.md            قاموس المصطلحات، مُولَّد من glossary.ar.json
docs/microcopy.md           قواعد صياغة النصوص
docs/integration.md         التوصيل بـ C# وXAML وMSBuild وNVDA
Resources/strings.ar.json   356 مفتاحًا: المصدر الوحيد للنصوص
Resources/glossary.ar.json  49 مصطلحًا مع البدائل المرفوضة
build/                      أهداف MSBuild: تحقق ثم توليد
src/Strings.cs              Strings.Get / Format / ArabicFormat
src/generated/              Ar.g.cs وArKeys.g.cs وstrings.ar.resx (نسخة مراجعة)
tools/StringCatalog.Tool/   أداة التوليد والتحقق
tests/StringCatalog.Tests/  اختبارات
samples/                    MainWindow.xaml وAnnouncer.cs
```

## خريطة التغطية

| الشاشة أو الحالة | البادئات |
| --- | --- |
| التطبيق والقوائم والاختصارات | `App.*` |
| التنقل والمناطق الأربع | `Nav.*` |
| تسجيل الدخول والخروج والجلسة | `Auth.*` |
| الدخول برمز (device flow) | `Device.*` |
| أفعال عامة وصفحات وقوائم | `Common.*` |
| قائمة المستودعات وصفحة المستودع | `Repo.*` |
| قائمة البلاغات | `Issue.List.*` |
| عرض البلاغ وسجل أحداثه | `Issue.View.*` |
| قائمة الإصدارات وملفاتها | `Release.*` |
| الأخطاء والشبكة والحدود | `Error.*` |
| الحالات الفارغة | `Empty.*` |
| التقدم والتنزيل والوحدات | `Progress.*` |
| الإعدادات والإشعارات | `Settings.*`، `Notify.*` |
| أسماء وإعلانات قارئ الشاشة | `A11y.*` |

## الحالة

- 356 مفتاحًا، 49 مصطلحًا، صفر أخطاء من المدقق.
- 344 مفتاحًا لم يُستخدم بعد، لأن الواجهة نفسها لم تُكتب: المدقق يعطيها تحذير `GHSTR011` ولا يفشل البناء. التحذير يصير مفيدًا من أول شاشة تُبنى.
- لا أرقام هندية-عربية، ولا علامة تعجّب في أي نص.
- كل موضع `{n}` متسلسل من `{0}`.

## ما لم يُتحقق منه هنا

1. **لا واجهة GitHub عربية.** GitHub لا يصدر واجهة عربية أصلًا، فلم يكن هناك نص رسمي يُنقل عنه. التفصيل في `docs/glossary.md` وفي التقرير.
2. **الأداة لم تُشغَّل بـ dotnet.** لا يوجد .NET SDK في بيئة الإعداد، فالكود مكتوب للمراجعة ولم يُترجم. الملفات في `src/generated/` أنتجها سكربت يطبّق نفس خوارزمية `Generator.cs` حرفيًا، والاختبار `Every_key_reaches_the_generated_map` يحرس التطابق عند أول تشغيل.
3. **`strings.ar.resx` نسخة مراجعة**، وليست مصدرًا. المصدر `strings.ar.json`، والـ resx يُعاد توليده.

## المصادر التي بُني عليها القاموس

ما يخص GitHub:

- تعديل 2016 على إعلان اللغات: «GitHub no longer supports languages other than English»
  https://blog.github.com/news-insights/the-library/github-in-your-language/
- طلب دعم العربية واتجاه RTL، مغلق كتكرار
  https://github.com/github/app/issues/1563
- طلب دعم لغات واجهة غير الإنجليزية، مفتوح
  https://github.com/github/app/issues/4396
- لا توجد نسخة عربية للتوثيق: https://docs.github.com/ar غير موجود (404)

ما بُني عليه اختيار المصطلحات:

- MediaWiki العربية، دليل Gerrit: «مستودع»، «فرع»، «دمج»، «شيفرة»
  https://www.mediawiki.org/wiki/Gerrit/Tutorial/ar
- Gitualize، مسرد Git بالعربية: «مستودع»، «تفرّع»، «وسم»، «إصدار»
  https://gitualize.com/ar/glossary
- LevantGit، قاموس المصطلحات: مشروع عربي شامي يختار إبقاء المصطلحات الإنجليزية في الواجهة، ويرفض صراحة «الإيداع» و«طلب الدمج» و«المستودع». اختلاف مسجَّل، والحزمة تتبع طلبك: واجهة عربية.
  https://docs.levantgit.com/reference/glossary/
