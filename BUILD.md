# البناء والتشغيل / Build and run

## بالعربي

### شو بتحتاج مرة وحدة

1. ويندوز 10 إصدار 1809 أو أحدث.
2. .NET 10 SDK. إذا ما كان مثبّت:
   ```
   winget install --id Microsoft.DotNet.SDK.10 -e
   ```
   بعدها سكّر نافذة الأوامر وافتح وحدة جديدة، وتأكد:
   ```
   dotnet --version
   ```
   لازم يطلع رقم بيبلّش بـ 10.

ما في شي تاني. المشروع ما بيستعمل أي حزمة NuGet غير تبع الاختبارات، وما بيحتاج مصمّم مرئي ولا Visual Studio.

### البناء

من مجلد المشروع:

```
build.cmd
```

السكربت بيتأكد من إصدار الـ SDK، وبعدها بيبني الحل كله بأمر:

```
dotnet build GhNvda.sln -c Debug -warnaserror
```

`-warnaserror` يعني أي تحذير بيوقف البناء. هاد مقصود: التحذير اللي بينمرّ اليوم بيصير خطأ بعد شهر.

بدك تبني بإيدك بلا السكربت؟ نفس الأمر بينفع. من داخل Visual Studio كمان بينفتح الحل عادي.

### التشغيل

```
run.cmd
```

أو شغّل الملف مباشرة:

```
src\GhNvda.App\bin\Debug\net10.0-windows\GhNvda.App.exe
```

التطبيق WinExe، يعني ما بيفتح نافذة سوداء ولا بيطلّع كونسول بأي لحظة.

### الاختبارات

```
dotnet test GhNvda.sln
```

مشروع الاختبار `GhNvda.Tests` هدفه `net10.0` عادي، بلا WPF، فبيشتغل وين ما كان في .NET 10، حتى على لينكس. هاد مقصود: المنطق اللي بينفع نختبره (التنقّل، تنسيق الفروقات، سياسة إعلان التقدّم، مسارات التثبيت) انفصل بمشاريع `net10.0`، والتطبيق والمنصّب ضلّوا `net10.0-windows`.

إذا كنت على غير ويندوز وبدك تبني الحل كله:

```
dotnet build GhNvda.sln -p:EnableWindowsTargeting=true
```

### أول تشغيل

بتطلع شاشة الدخول، وفيها تلات طرق:

- «تسجيل الدخول»: device flow حقيقي. بيحتاج معرّف تطبيق OAuth، والقسم «تهيئة تسجيل الدخول» تحت بيشرح كيف تجيبه. إذا المعرّف ناقص، الرسالة بتقول إنه التطبيق غير مهيّأ وما بتنبعت ولا طلب لـ GitHub.
- حقل التوكن تحت: بيمشي إذا ما بتحب تمرّ بالجهاز.
- «دخول تجريبي بلا GitHub»: بيفتح القشرة بلا أي اتصال، وضلّ كأداة فحص للشاشات.

بعد الدخول بتشوف النافذة بخمس مناطق:

- `F6` بينقل بين المناطق، و`Shift+F6` بالعكس.
- `Ctrl+L` بيفتح سجل الأخطاء.
- `Alt` مع السهم الأيسر رجوع، ومع الأيمن تقدّم.

قائمة المستودعات بتجيب مستودعات حسابك من GitHub. `Enter` على مستودع بيفتح بلاغاته، و`Enter` على بلاغ بيفتح تفاصيله مع تعليقاته، و`Ctrl+R` بيعيد تحميل الشاشة اللي إنت عليها.

### المنصّب

الإصدار ملف واحد: `GhNvda-Setup-<version>-win-x64.exe`، جوّاته التطبيق والـruntime اللي بيرجع له، فما في شي تفكّه بإيدك ولا مجلد تحطه جنبه.

```
powershell -File tools\make-release.ps1
```

السكربت بينشر التطبيق framework-dependent، وبينسخ الـruntime اللي معه، وبيزبّط التنين `payload.zip` بجذر الريبو، وبينشر المنصّب كملف واحد self-contained مع ضغط، فبيصير الـpayload والـruntime جوّا الـexe الواحد. وبيسيب `dist\GhNvda-Setup-<version>-win-x64.exe`، وبيفشل إذا الملف أقل من 40 ميغا — لأن هيك بيبيّن الـpayload الناقص أو البناء بلا نشر. وبتقدر تجرّب المنصّب بلا إصدار كامل إذا حطيت مجلد `payload` (فيه `app\` و`runtime\`) جنب الـexe.

المنصّب بيطلب صلاحيات المدير (بالمانيفست)، وبيبني التطبيق بـ `C:\Program Files\GhNvda`، وبيضيف اختصار بقائمة ابدأ واختصار على سطح المكتب، وبيكتب مدخل إزالة التثبيت تحت `HKLM`. ما بيلمس `%LOCALAPPDATA%\GhNvda` أبداً، يعني الإعدادات والسجل بيضلّوا بعد أي إعادة تثبيت.

للإزالة: الإعدادات ← التطبيقات ← «GhNvda»، أو شغّل `"C:\Program Files\GhNvda\GhNvda.Installer.exe" --uninstall`. نفس النافذة بتطلع بالحالتين، وبتقول شو رح تعمل، وبتسأل قبل ما تغيّر شي.

المنصّب مكتوب عندنا: بلا Inno Setup وبلا WiX. كل اللي بيعمله موجود بملف `src/GhNvda.Installer/InstallEngine.cs`.

**موضوع الـruntime.** حزمة وحدة، وبلا إنترنت. قبل ما ينسخ أي شي، المنصّب بيدوّر على .NET 10 Desktop Runtime موجود على الجهاز، وبيقول بالعربي شو لقى:

- **في نسخة متوافقة** (أي 10.x): بينزل ملفات التطبيق بس، والتطبيق بيشتغل على نسخة الجهاز من مجلده. ما بينسخ ولا ملف من الـruntime، وما بيسجّل شي.
- **ما في نسخة، أو النسخة من إصدار تاني**: بينسخ الـruntime اللي معه جوّا مجلد التطبيق، والتطبيق بيشتغل من هناك. ما بيغيّر شي على مستوى الويندوز، وما بيلمس النسخة الموجودة.
- **لازم بس الحزمة ما فيها نسخة**: التثبيت بيوقف وبيقول بالعربي، بدل ما ينزّل تطبيق ما بيشتغل.

إزالة التثبيت بتحذف اللي أضافه بالضبط: الملفات يلي كتبها (مسجّلة بـ`install-manifest.json`)، والمجلدات اللي بتفضى، والاختصارات، ومدخل الإزالة. النسخة المستعارة من الجهاز ما بتنسجّل بهالقائمة، ولهيك ما بتنشال.

### وين بينكتب السجل والإعدادات

```
%LOCALAPPDATA%\GhNvda\logs\app-YYYYMMDD.jsonl
%LOCALAPPDATA%\GhNvda\settings.json
```

السجل بينحفظ سبعة أيام، وكل سطر بينكتب بعد تنقية أي توكن. بتقدر تقرأه من داخل التطبيق: قسم «سجل الأخطاء».

### إذا فشل البناء

- `dotnet: command not found` معناها الـ SDK مو مثبّت أو النافذة قديمة. سكّرها وافتح وحدة جديدة.
- خطأ `NETSDK1045` معناها إصدار SDK أقدم من 10.
- خطأ بملف `.cs`: الرسالة بتقول الملف والسطر. ابنِ بـ `dotnet build GhNvda.sln` بلا `-warnaserror` إذا بدك تشوف كل التحذيرات مع بعض.

### مسارات لاتينية فقط

المشروع كله بمسارات لاتينية، وبيشتغل من أي مجلد. إذا حبيت تحطه تحت `D:\مشاريعي`، حطّه بمجلد فرعي لاتيني متل `D:\projects\gh-nvda`، لأن بعض أدوات البناء بتتلخبط مع المسارات العربية.

---

## In English

### Prerequisites (once)

1. Windows 10 build 1809 or newer.
2. The .NET 10 SDK: `winget install --id Microsoft.DotNet.SDK.10 -e`, then open a new terminal and check `dotnet --version` starts with `10`.

Nothing else. No NuGet packages outside the test project, no visual designer, no Visual Studio required.

### Build

```
build.cmd
```

The script checks the SDK version, then runs `dotnet build GhNvda.sln -c Debug -warnaserror`. Warnings are errors on purpose. You can run that command yourself, and the solution opens in Visual Studio unchanged.

### Run

```
run.cmd
```

or start `src\GhNvda.App\bin\Debug\net10.0-windows10.0.19041.0\GhNvda.App.exe`. The app is a WinExe, so it never opens a console window.

To look at the screens without a GitHub account, start it with `--sample-data`: the same screens, over
fixed sample rows, with a line in the status bar saying the data is sample data. `--sample-data --section
issues.list` opens one section directly, which is what the screenshot step uses.

### Test

```
dotnet test GhNvda.sln
```

`GhNvda.Tests` targets plain `net10.0` with no WPF, so it runs anywhere .NET 10 runs, Linux included. That is deliberate: the logic worth testing (navigation, diff formatting, the progress announcement policy, installer paths) sits in `net10.0` projects, while the app and the installer stay `net10.0-windows`.

On a non-Windows machine, build the whole solution with:

```
dotnet build GhNvda.sln -p:EnableWindowsTargeting=true
```

### Installer

A release is one file: `GhNvda-Setup-<version>-win-x64.exe`. It carries the app and the .NET runtime it
falls back to inside itself, so there is nothing to extract by hand and nothing to keep beside it.

```
powershell -File tools\make-release.ps1
```

The script publishes the framework-dependent app, copies the runtime it carries, zips both into
`payload.zip` at the repository root, and **publishes** the installer as a self-contained single file with
compression, so the payload and the runtime are inside the one executable. It leaves
`dist\GhNvda-Setup-<version>-win-x64.exe` and fails if that file is under 40 MB, which is what a missing
payload or a plain build looks like. To try the installer
without a release build, put a `payload` folder (`app\` and `runtime\`) beside the built exe and run it.

The installer asks for elevation (its manifest is `requireAdministrator`), copies the app to `C:\Program Files\GhNvda`, adds a Start menu shortcut and a desktop shortcut, and writes the uninstall entry under `HKLM\...\Uninstall\GhNvda`. It never touches `%LOCALAPPDATA%\GhNvda`, so settings and logs survive a reinstall.

To uninstall: Settings, Apps, "GhNvda", or run `"C:\Program Files\GhNvda\GhNvda.Installer.exe" --uninstall`. The window opens on the same screen either way, says which of the two it is doing, and asks before it changes anything.

It is our own installer on purpose: no Inno Setup, no WiX, no third-party runtime. Everything it does is in `src/GhNvda.Installer/InstallEngine.cs`, readable and testable.

**The runtime question.** One package, offline. Before it copies anything the installer looks for a .NET 10
Desktop Runtime already on the machine, and says in Arabic which case it found:

- **A compatible one is there** (any 10.x): only the app files are installed and the app runs on that
  runtime from its own folder. Nothing about the runtime is copied, and nothing is registered.
- **It is missing, or it is another major version**: the runtime the installer carries is copied into the
  app's own folder and the app runs from there. Nothing machine-wide is created or changed, and a runtime
  that was already there is left alone.
- **It is needed and the package carries none**: the install stops and says so in Arabic, instead of laying
  down an app that cannot start.

Uninstall removes exactly what the install added: the files it wrote (recorded in `install-manifest.json`),
the folders that become empty, the shortcuts and the uninstall entry. A runtime the app borrowed belongs to
the machine, is not in that list, and is never touched.

### First run

The sign-in screen appears with three ways in:

- **Sign in** runs the real device flow. It needs an OAuth app client id, and the "Signing in to GitHub" section below says how to register the app. Without the id the app says in Arabic that it is not configured and sends no request.
- **The token field** takes a personal access token, for anyone who would rather not go through the device.
- **Demo session, no GitHub** opens the shell with no connection at all. It is an inspection hook for the screens, not a sign-in.

The shell has five regions: `F6` cycles them, `Shift+F6` reverses, `Ctrl+L` opens the error log, `Alt+Left` and `Alt+Right` go back and forward.

The repository list loads the account's repositories from GitHub. `Enter` on a repository opens its issues, `Enter` on an issue opens it with its comments, and `Ctrl+R` reloads the screen you are on.

### Where state lives

`%LOCALAPPDATA%\GhNvda\logs\app-YYYYMMDD.jsonl` (seven days, tokens redacted, readable inside the app) and `%LOCALAPPDATA%\GhNvda\settings.json`.

### When the app will not start

Run it with the diagnostic switch:

```
"C:\Program Files\GhNvda\GhNvda.App.exe" --diagnose
```

It writes `%LOCALAPPDATA%\GhNvda\logs\diagnostics.txt` without opening a window: the application folder,
which files are present or missing, the runtimeconfig it runs on, the desktop runtimes found, and a verdict.
Every start also appends a line to `startup-marker.txt`, and a failure before the window appears is written
to `startup-failure.txt` in the same folder and shown as an Arabic dialog.

### When the build fails

- `dotnet` not found: the SDK is missing or the terminal predates the install. Open a new one.
- `NETSDK1045`: the SDK is older than 10.
- A `.cs` error names the file and line. Drop `-warnaserror` to see every warning at once.

Keep the checkout on a Latin path such as `D:\projects\gh-nvda`. A few build tools mishandle Arabic folder names.

---

## تسجيل الدخول / Signing in to GitHub

### بالعربي

ما في شي تجهّزه. التطبيق مبني بمعرّف تطبيق OAuth تبع GhNvda، وبيعمل تسجيل دخول مباشرة:

1. افتح التطبيق واضغط «تسجيل الدخول».
2. بيعطيك رمز من ثمانية محارف ورابط <https://github.com/login/device>.
3. افتح الرابط من أي جهاز، دخّل الرمز، ووافق على الصلاحيات.

المعرّف مش سر: هو بيعرّف التطبيق بس، وdevice flow ما بيحتاج client secret أصلاً. ولهيك هو مبني بالكود.

إذا بدك تبني نسخة بتطبيق OAuth تاني، حط معرّفك بمتغيّر بيئة، وهو بيغلب المدمج:

```
setx GHNVDA_OAUTH_CLIENT_ID "معرّفك-هون"
```

سكّر نافذة الأوامر وافتح وحدة جديدة، وبعدها شغّل `run.cmd`. وإذا المتغيّر فاضي أو مسافات بس، التطبيق بيرجع للمعرّف المدمج.

الرمز بينحفظ مشفّر بـ DPAPI لحساب ويندوز الحالي، بملف واحد لكل حساب تحت:

```
%LOCALAPPDATA%\GhNvda\credentials
```

يعني الملف المنسوخ لجهاز تاني أو لحساب تاني ما بينقرأ. وما في ولا سطر بالسجل بيحتوي الرمز.

### In English

Nothing to configure. The build carries the GhNvda OAuth app's client id, so a first run signs in:

1. Open the app and choose **Sign in**.
2. It shows an eight-character code and <https://github.com/login/device>.
3. Open that page anywhere, enter the code, and approve the scopes.

The client id is not a secret: it identifies the app, and the device flow needs no client secret, which
is why it ships in the build.

To build against a different OAuth app, set its id in the environment; it overrides the built-in one:

```
setx GHNVDA_OAUTH_CLIENT_ID "your-client-id"
```

Open a new terminal afterwards, then `run.cmd`. An empty or blank variable falls back to the built-in id
rather than to a sign-in that cannot start.

The token is stored DPAPI-encrypted for the current Windows account, one file per account under
`%LOCALAPPDATA%\GhNvda\credentials`, so a copied file is unreadable elsewhere. No log line ever
contains it.

### Tests on any machine

```
dotnet test src\GhNvda.Tests\GhNvda.Tests.csproj
```

The tests stub the HTTP handler, so they need no network and no Windows desktop: they run on Windows
and on Linux alike.

---

## حالة الشجرة / Where this tree stands

Everything is in one tree now: sign-in and the API client; the repository, issue-list and issue-detail
screens; the accounts panel; the code, commit and Actions screens; the release list and detail with the
release-file download; the notification inbox with its Windows notifications; the settings screen; and
the profile screen with its three entry points. The second merge added the file editor with its review
step and its commit to the branch; writing issues, commenting, editing your own comment, closing and
reopening; the top-bar search over repositories, issues, pull requests and code; starring, watching,
following and the starred list; and pull requests with their diffs, review and merge. The Arabic catalog
holds 2069 keys, generated into `Ar.g.cs` and `ArKeys.g.cs` by `tools/generate-ar.py`; its validator is
green, and `StringCatalogTests` proves the catalog and the generated constants agree key for key.

`dotnet build GhNvda.sln -c Debug -warnaserror -p:EnableWindowsTargeting=true` reports 0 warnings and
0 errors, and `dotnet test src/GhNvda.Tests/GhNvda.Tests.csproj` runs 888 tests, all passing.

What that does not prove: the app has never run on this machine (no Windows desktop), DPAPI has never
executed, and nothing has been tried against the live GitHub API. NOTES.md section 25 and section 27 list
the merge decisions and the rest of what is unverified.

### بالعربي

الشجرة كلها صارت شجرة وحدة: تسجيل الدخول وطبقة الـ API، وشاشات المستودعات وقائمة البلاغات وتفاصيل البلاغ،
ولوحة الحسابات، وشاشات الشيفرة والإيداع والتشغيلات، وقائمة الإصدارات وتفاصيلها مع تنزيل ملف الإصدار،
وصندوق الإشعارات مع إشعارات ويندوز، وشاشة الإعدادات، وشاشة الملف الشخصي بمداخلها الثلاثة. وبالدمج التاني
انضافت شاشة تحرير الملف مع خطوة المراجعة والإيداع على الفرع، وكتابة البلاغات والتعليق وتعديل تعليقك وإغلاق
البلاغ وإعادة فتحه، وحقل البحث بأعلى الشاشة على المستودعات والبلاغات وطلبات الدمج والشيفرة، والنجمة
والمراقبة والمتابعة وقائمة النجوم، وطلبات الدمج مع فروقاتها ومراجعتها ودمجها.
كتالوج النصوص فيه 2069 مفتاح، ومولّد من `Resources/strings.ar.json` عبر `tools/generate-ar.py`، وفاحصه
أخضر، واختبارات الكتالوج بتتأكد إنه كل مفتاح بالملف إله ثابت مولّد وبالعكس.

البناء بـ `-warnaserror` بيطلع صفر تحذيرات وصفر أخطاء، والاختبارات 691 كلها ناجحة. بس التطبيق ما اشتغل
هون (ما في ويندوز)، وDPAPI ما اشتغل، وما انبعت ولا طلب حقيقي على GitHub. القسم 25 والقسم 27 من NOTES.md
فيهن قرارات الدمج وكل اللي لسا بدو تحقق.

## The wiki's git client

`src/GhNvda.Services/Wiki/` talks to `https://github.com/{owner}/{repo}.wiki.git` through LibGit2Sharp, so
the app carries libgit2 itself: no git installation, no setup and no administrator rights on the reader's
machine. Two files arrive from the package, `LibGit2Sharp.dll` (503 KB) and the native library for the
platform being published (`git2-*.dll`, 2.0 MB on win-x64), which is what the framework-dependent publish and
the self-contained runtime each carry. A publish for another platform picks that platform's native library
from the same package; a build with no runtime identifier copies none, which is why the wiki works in a
`win-x64` publish and in a test run on the build machine, and is not exercised by a plain `dotnet build`.
