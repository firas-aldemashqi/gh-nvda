; ملف إعداد المثبّت الرسمي لعميل GitHub لسطح المكتب (GhNvda) عبر Inno Setup 6
; يدعم نسختين فقط:
;   - النسخة الكاملة (GhNvda-Setup.exe): تتضمن بيئة .NET 10 Desktop Runtime
;   - النسخة الخفيفة (GhNvda-Light-Setup.exe): تتطلب .NET 10 Desktop Runtime مثبتاً مسبقاً
; واجهة عربية أصلية (RTL) متوافقة مع قارئ الشاشة NVDA، مع دعم الترقية الصامتة للتحديث التلقائي.

#ifndef MyAppVersion
  #define MyAppVersion "0.5.0"
#endif

#ifndef PublishDir
  #define PublishDir "..\publish\full"
#endif

#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

#ifndef OutputBaseName
  #define OutputBaseName "GhNvda-Setup"
#endif

#ifndef EditionSuffixAr
  #define EditionSuffixAr ""
#endif

#ifndef ArabicIslFile
  #define ArabicIslFile "Arabic.isl"
#endif

[Setup]
AppId={{6D2F9A41-9E15-4D8E-B5F0-34B891C27A54}
AppName=عميل GitHub{#EditionSuffixAr}
AppVersion={#MyAppVersion}
AppVerName=عميل GitHub{#EditionSuffixAr} {#MyAppVersion}
AppPublisher=Firas Aldemashqi
AppPublisherURL=https://github.com/firas-aldemashqi/gh-nvda
AppSupportURL=https://github.com/firas-aldemashqi/gh-nvda/issues
AppUpdatesURL=https://github.com/firas-aldemashqi/gh-nvda/releases
DefaultDirName={autopf}\GhNvda
DefaultGroupName=عميل GitHub
AllowNoIcons=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename={#OutputBaseName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
CloseApplications=yes
CloseApplicationsFilter=GhNvda.App.exe
RestartApplications=no
UninstallDisplayName=عميل GitHub (GhNvda)
UninstallDisplayIcon={app}\GhNvda.App.exe
VersionInfoVersion={#MyAppVersion}.0
VersionInfoCompany=Firas Aldemashqi
VersionInfoProductName=GhNvda
VersionInfoDescription=عميل GitHub العربي المتوافق مع NVDA لنظام ويندوز

[Languages]
Name: "arabic"; MessagesFile: "{#ArabicIslFile}"

[Tasks]
Name: "desktopicon"; Description: "إنشاء اختصار على سطح المكتب"; GroupDescription: "خيارات إضافية:"

[InstallDelete]
#ifdef IsLightInstaller
Type: files; Name: "{app}\coreclr.dll"
Type: files; Name: "{app}\hostfxr.dll"
Type: files; Name: "{app}\hostpolicy.dll"
#endif

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Registry]
; تسجيل هوية التطبيق لإشعارات ويندوز الأصلية (AppUserModelID)
Root: HKCU; Subkey: "Software\Classes\AppUserModelId\GhNvda.GitHub.Client"; ValueType: string; ValueName: "DisplayName"; ValueData: "عميل GitHub"; Flags: uninsdeletekey

[Icons]
Name: "{group}\عميل GitHub"; Filename: "{app}\GhNvda.App.exe"; AppUserModelID: "GhNvda.GitHub.Client"
Name: "{group}\إلغاء تثبيت عميل GitHub"; Filename: "{uninstallexe}"
Name: "{autodesktop}\عميل GitHub"; Filename: "{app}\GhNvda.App.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\GhNvda.App.exe"; Description: "تشغيل عميل GitHub الآن"; Flags: nowait postinstall skipifsilent
Filename: "{app}\GhNvda.App.exe"; Flags: nowait skipifnotsilent; Check: ShouldLaunchAfterSilentUpgrade

[Code]
function HasDotNet10DesktopRuntimeInRoot(const RootDir: string): Boolean;
var
  FindRec: TFindRec;
  SearchPath: string;
begin
  Result := False;
  if RootDir = '' then Exit;
  SearchPath := AddBackslash(RootDir) + 'shared\Microsoft.WindowsDesktop.App\10.*';
  if FindFirst(SearchPath, FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
        begin
          Result := True;
          Exit;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

function IsDotNet10DesktopRuntimeInstalled: Boolean;
begin
  Result :=
    HasDotNet10DesktopRuntimeInRoot(GetEnv('DOTNET_ROOT')) or
    HasDotNet10DesktopRuntimeInRoot(ExpandConstant('{commonpf64}\dotnet')) or
    HasDotNet10DesktopRuntimeInRoot(ExpandConstant('{localappdata}\Microsoft\dotnet'));
end;

#ifdef IsLightInstaller
function InitializeSetup(): Boolean;
var
  Choice: Integer;
begin
  Result := True;
  if not WizardSilent() and not IsDotNet10DesktopRuntimeInstalled() then
  begin
    Choice := MsgBox(
      'تتطلب النسخة الخفيفة وجود .NET 10 Desktop Runtime (x64) على جهازك، ولم يتم العثور عليه حاليًا.' + #13#10 + #13#10 +
      'يمكنك تحميل النسخة الكاملة (GhNvda-Setup.exe) التي تتضمن المكوّن تلقائيًا، أو تثبيت .NET 10 Desktop Runtime ثم المتابعة.' + #13#10 + #13#10 +
      'هل تريد متابعة التثبيت على أي حال؟',
      mbConfirmation,
      MB_YESNO);
    if Choice <> IDYES then
    begin
      Result := False;
    end;
  end;
end;
#endif

function ShouldLaunchAfterSilentUpgrade: Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
  begin
    if CompareText(ParamStr(I), '/LAUNCHAFTER') = 0 then
    begin
      Result := True;
      Exit;
    end;
  end;
end;
