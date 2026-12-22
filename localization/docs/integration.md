# التوصيل بالكود

## البنية

```
Resources/strings.ar.json        الملف الوحيد الذي يُحرَّر: 356 مفتاحًا، مفتاح مسطّح لكل نص
Resources/glossary.ar.json       المصطلحات وبدائلها المرفوضة؛ يقرأه المدقق
build/Strings.targets            أهداف MSBuild: تحقق ثم توليد
src/Strings.cs                   Strings.Get / Strings.Format / ArabicFormat
src/generated/Ar.g.cs            مُولَّد: صنف ثابت متداخل، const لكل مفتاح
src/generated/ArKeys.g.cs        مُولَّد: ArKeys.All وArKeys.Map
src/generated/strings.ar.resx    مُولَّد: نفس النصوص بصيغة resx للأدوات
tools/StringCatalog.Tool/        أداة التوليد والتحقق
tests/StringCatalog.Tests/       اختبارات الكتالوج والتنسيق
samples/                         نافذة WPF ومعلن NVDA كأمثلة توصيل
```

المفتاح شكله: `Area.Element.Variant` بحروف كبيرة في كل مقطع، من مقطعين إلى أربعة. الأمثلة: `Nav.Issues`، `Repo.List.Title`، `Error.RateLimit.Body`، `A11y.Announce.DownloadSaved`.

## كيف يُستهلك

في C#:

```csharp
using GhClient.Localization;

var title = Ar.Repo.List.Title;                       // نص ثابت، بلا بحث
var row = Strings.Format(Ar.Repo.List.Item.A11y, repo.FullName, stars, updated);
```

في XAML:

```xml
xmlns:ar="clr-namespace:GhClient.Localization"
<Button Content="{x:Static ar:Ar.Common.Retry}" />
<TextBlock AutomationProperties.Name="{x:Static ar:Ar.A11y.Landmark.Status}" />
```

قاعدتان لا تُخالفان:

1. لا تُجمع جملة من مفتاحين في موقع النداء. إن احتجت جملة مركّبة، فهي مفتاح جديد بمواضع `{0}` و`{1}`.
2. لا يُبنى المفتاح من متغير (`"Repo." + kind + ".Title"`). المفتاح يجب أن يظهر حرفيًا في الكود، وإلا لم يره المدقق ولم يضمنه المترجم.

الاستثناء الوحيد هو البحث الحقيقي بمعرّف يأتي من بيانات، مثل أسماء حالات البلاغ: اكتبه `switch` صريحًا يعيد أعضاء `Ar`، لا قاموسًا نصيًا.

## لماذا لا يصل مفتاح ناقص إلى المستخدم

أربع حلقات، كل واحدة تكفي وحدها:

| الحلقة | ماذا تفعل | ماذا يحدث عند النقص |
| --- | --- | --- |
| مدقق البناء | يقرأ الكتالوج ويفحص 20 قاعدة، ويقارن مفاتيح الكود بالكتالوج | يفشل البناء بالرمز `GHSTR010` قبل الترجمة |
| المولّد | يبني `Ar.g.cs` من الكتالوج | لا يُنشأ العضو، فيفشل الكود بـ`CS0117` عند موقع النداء |
| المحلل/المراجع | `Ar` أعضاء `const` لا نصوص | لا يوجد مسار آخر لإحضار نص |
| زمن التشغيل | `Strings.Get` يرمي `MissingStringException` | لا رجوع إلى الإنجليزية ولا إلى اسم المفتاح، أبدًا |

السبب في التصميم: الرجوع الصامت إلى الإنجليزية أو إلى `Repo.List.Title` يجعل العطل يظهر للمستخدم في أسوأ لحظة. الفشل عند البناء أرخص بكثير.

## أكواد الأخطاء

| الرمز | المعنى |
| --- | --- |
| `GHSTR001` | مفتاح فارغ |
| `GHSTR002` | شكل المفتاح غير صحيح |
| `GHSTR003` | مفتاح مكرر |
| `GHSTR004` | مواضع `{n}` غير متسلسلة أو قوس غير مغلق |
| `GHSTR005` | مفتاح هو بادئة لمفتاح آخر، فلا يصلح عضوًا وصنفًا معًا |
| `GHSTR006` | مقطع محجوز في C# |
| `GHSTR007` | أرقام هندية-عربية |
| `GHSTR008` | علامة تعجّب |
| `GHSTR009` | قيمة فارغة أو بمسافات طرفية |
| `GHSTR010` | مفتاح مستخدم في الكود وغير موجود في الكتالوج |
| `GHSTR011` | مفتاح معرَّف وغير مستخدم (تحذير) |
| `GHSTR020` | بديل مصطلح مرفوض |
| `GHSTR100` | ملف الكتالوج غير موجود |

## التوصيل بالبناء

في مشروع التطبيق:

```xml
<ItemGroup>
  <Compile Include="..\src\Strings.cs" Link="Localization\Strings.cs" />
</ItemGroup>
<Import Project="..\build\GhClient.Localization.props" />
```

`GhClient.Localization.props` يضبط `NeutralLanguage` و`SatelliteResourceLanguages` إلى `ar`، ويستورد `Strings.targets`، الذي يشغّل `ValidateArabicStrings` قبل `PrepareForBuild` و`GenerateArabicStrings` قبل `CoreCompile`. لا يوجد ملف resx لأي ثقافة أخرى، فلا شيء يرجع إليه `ResourceManager`.

في التكامل المستمر، بعد التوليد:

```
git diff --exit-code src/generated
```

إن اختلف شيء، فالملفات المُولَّدة قديمة أو الكتالوج حُرِّر يدويًا.

## الأرقام والتنسيق

```csharp
Strings.Format(Ar.Progress.Download.Status, 3, 10, 30);   // "3 من 10، 30 بالمئة"
```

`ArabicFormat.Culture` ثقافة `ar-SY` مع `DigitSubstitution = None` وأرقام لاتينية. السبب: الثقافة العربية في .NET تُبدّل الأرقام إلى `٣` في الأسماء والتواريخ، وهذا يخالف قاعدة الأرقام ويجعل NVDA ينطق كل رقم على حدة. استخدم `ArabicFormat.Culture` في كل `string.Format`، و`CultureInfo.InvariantCulture` لأي رقم يُرسل إلى GitHub.

## الاتجاه وقارئ الشاشة

- على النافذة: `FlowDirection="RightToLeft"` و`Language="ar-SY"`. الأول يعكس التخطيط، والثاني يجعل التشكيل والنطق صحيحين.
- أربع مناطق يلفّها `F6`: التنقل، القائمة، التفاصيل، شريط الحالة. لكل منطقة `AutomationProperties.Name` من مفاتيح `A11y.Landmark.*`.
- القوائم: `AutomationProperties.Name` للقائمة، و`Item` كامل لكل صف من `*.Item.A11y`. لا تترك NVDA يجمع الاسم من أعمدة منفصلة.
- التقدم: `AutomationProperties.LiveSetting="Polite"` على شريط التقدم، والإعلانات عبر `Announcer` في `samples/Announcer.cs`، عند 25 و50 و75 و100 فقط.
- الاكتمال والفشل: `AutomationNotificationProcessing.ImportantMostRecent`، لأنها أحداث يجب أن تُسمع كاملة.
- زر أيقوني بلا نص: `AutomationProperties.Name` من `A11y.Button.*`، ولا تضع كلمة «زر» في الاسم؛ NVDA يضيف الدور.

## التشغيل والتحقق

```
dotnet run --project tools/StringCatalog.Tool -- validate --input Resources/strings.ar.json --glossary Resources/glossary.ar.json --sources src --root Ar
dotnet run --project tools/StringCatalog.Tool -- generate --input Resources/strings.ar.json --out src/generated --root Ar
dotnet run --project tools/StringCatalog.Tool -- glossary --input Resources/glossary.ar.json --out docs/glossary.md
dotnet test tests/StringCatalog.Tests
```
