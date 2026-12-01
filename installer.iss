#if Ver < EncodeVer(7,0,0)
  #error This installer requires Inno Setup 7 or newer.
#endif
#define MyAppName "Opsis - Desktop Customization"
#define MyAppExeName "Opsis.exe"
#define MyAppPublisher "gs-applabs"
#define MyAppURL "https://github.com/gs-applabs/Opsis"
#define OpsisAppId "A9E8F765-1234-4567-89AB-CDEF01234567"
#ifndef PublishDir
  #define PublishDir "publish"
#endif
; Release version is derived from the built EXE, not entered a second time.
; A source-only Inno compilation without `dotnet publish` must fail explicitly.
#define MyAppVersion GetFileVersion(PublishDir + "\" + MyAppExeName)
#include "installer\dependencies.iss"

[Setup]
AppId={{{#OpsisAppId}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
VersionInfoCompany={#MyAppPublisher}
VersionInfoVersion={#MyAppVersion}
VersionInfoProductVersion={#MyAppVersion}
VersionInfoDescription=Opsis - Desktop Customization Setup
VersionInfoProductName={#MyAppName}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
OutputDir=Output
OutputBaseFilename=OpsisSetup-{#MyAppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
AppMutex=Opsis.SingleInstance
CloseApplications=yes
CloseApplicationsFilterExcludes=OpsisExplorer.dll
RestartApplications=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
SetupIconFile=assets\Opsis.ico
WizardImageFile=installer\wizard\large-100.bmp,installer\wizard\large-125.bmp,installer\wizard\large-150.bmp,installer\wizard\large-200.bmp
WizardSmallImageFile=installer\wizard\small-100.bmp,installer\wizard\small-125.bmp,installer\wizard\small-150.bmp,installer\wizard\small-200.bmp
UninstallDisplayIcon={app}\{#MyAppExeName}
LicenseFile=LICENSE
DisableWelcomePage=no

[Languages]
Name: "greek"; MessagesFile: "installer\Greek.isl"; InfoBeforeFile: "installer\Info-el.txt"
Name: "english"; MessagesFile: "compiler:Default.isl"; InfoBeforeFile: "installer\Info-en.txt"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"; InfoBeforeFile: "installer\Info-en.txt"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"; InfoBeforeFile: "installer\Info-en.txt"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"; InfoBeforeFile: "installer\Info-en.txt"
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"; InfoBeforeFile: "installer\Info-en.txt"
Name: "chinese"; MessagesFile: "installer\Chinese.isl"; InfoBeforeFile: "installer\Info-en.txt"
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"; InfoBeforeFile: "installer\Info-en.txt"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"; InfoBeforeFile: "installer\Info-en.txt"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"; InfoBeforeFile: "installer\Info-en.txt"
Name: "portuguese"; MessagesFile: "compiler:Languages\Portuguese.isl"; InfoBeforeFile: "installer\Info-en.txt"
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"; InfoBeforeFile: "installer\Info-en.txt"
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"; InfoBeforeFile: "installer\Info-en.txt"
Name: "hindi"; MessagesFile: "installer\Hindi.isl"; InfoBeforeFile: "installer\Info-en.txt"

[CustomMessages]
greek.UpdateDetected=Εντοπίστηκε ήδη εγκατεστημένη έκδοση %1 του {#MyAppName}.%n%nΘα ενημερωθεί στην έκδοση {#MyAppVersion}.
english.UpdateDetected=An existing installation of {#MyAppName} version %1 was detected.%n%nIt will be updated to version {#MyAppVersion}.
german.UpdateDetected=Eine vorhandene Installation von {#MyAppName} in Version %1 wurde erkannt.%n%nSie wird auf Version {#MyAppVersion} aktualisiert.
french.UpdateDetected=Une installation existante de {#MyAppName} version %1 a été détectée.%n%nElle sera mise à jour vers la version {#MyAppVersion}.
spanish.UpdateDetected=Se detectó una instalación existente de {#MyAppName} versión %1.%n%nSe actualizará a la versión {#MyAppVersion}.
korean.UpdateDetected={#MyAppName} 버전 %1이(가) 이미 설치되어 있습니다.%n%n버전 {#MyAppVersion}(으)로 업데이트됩니다.
chinese.UpdateDetected=检测到已安装 {#MyAppName} 版本 %1。%n%n将更新到版本 {#MyAppVersion}。
italian.UpdateDetected=È stata rilevata un'installazione esistente di {#MyAppName} versione %1.%n%nVerrà aggiornata alla versione {#MyAppVersion}.
russian.UpdateDetected=Обнаружена существующая установка {#MyAppName} версии %1.%n%nОна будет обновлена до версии {#MyAppVersion}.
japanese.UpdateDetected={#MyAppName} バージョン %1 の既存のインストールが検出されました。%n%nバージョン {#MyAppVersion} に更新されます。
portuguese.UpdateDetected=Foi detetada uma instalação existente do {#MyAppName} versão %1.%n%nSerá atualizada para a versão {#MyAppVersion}.
turkish.UpdateDetected={#MyAppName} uygulamasının %1 sürümü zaten yüklü.%n%nSürüm {#MyAppVersion} olarak güncellenecek.
arabic.UpdateDetected=تم اكتشاف تثبيت موجود من {#MyAppName} الإصدار %1.%n%nسيتم تحديثه إلى الإصدار {#MyAppVersion}.
hindi.UpdateDetected={#MyAppName} संस्करण %1 का मौजूदा इंस्टॉलेशन मिला।%n%nइसे संस्करण {#MyAppVersion} में अपडेट किया जाएगा।
greek.AutostartTask=Αυτόματη εκκίνηση με την είσοδο στα Windows (System Tray)
english.AutostartTask=Start automatically when signing in to Windows (System Tray)
german.AutostartTask=Automatisch beim Anmelden bei Windows starten (Infobereich)
french.AutostartTask=Démarrer automatiquement à l'ouverture de session Windows (zone de notification)
spanish.AutostartTask=Iniciar automáticamente al iniciar sesión en Windows (bandeja del sistema)
korean.AutostartTask=Windows 로그인 시 자동으로 시작(시스템 트레이)
chinese.AutostartTask=登录 Windows 时自动启动（系统托盘）
italian.AutostartTask=Avvia automaticamente all'accesso a Windows (area di notifica)
russian.AutostartTask=Запускать автоматически при входе в Windows (область уведомлений)
japanese.AutostartTask=Windows へのサインイン時に自動的に起動する (システム トレイ)
portuguese.AutostartTask=Iniciar automaticamente ao iniciar sessão no Windows (área de notificação)
turkish.AutostartTask=Windows'ta oturum açılırken otomatik başlat (Sistem Tepsisi)
arabic.AutostartTask=البدء تلقائيًا عند تسجيل الدخول إلى Windows (علبة النظام)
hindi.AutostartTask=Windows में साइन इन करते समय अपने आप शुरू करें (सिस्टम ट्रे)
greek.StartupGroup=Ρυθμίσεις Εκκίνησης:
english.StartupGroup=Startup settings:
german.StartupGroup=Starteinstellungen:
french.StartupGroup=Paramètres de démarrage :
spanish.StartupGroup=Configuración de inicio:
korean.StartupGroup=시작 설정:
chinese.StartupGroup=启动设置：
italian.StartupGroup=Impostazioni di avvio:
russian.StartupGroup=Параметры запуска:
japanese.StartupGroup=起動設定:
portuguese.StartupGroup=Definições de arranque:
turkish.StartupGroup=Başlangıç ayarları:
arabic.StartupGroup=إعدادات بدء التشغيل:
hindi.StartupGroup=स्टार्टअप सेटिंग्स:

greek.DesktopMenuTask=Εμφάνιση του Opsis στο δεξί κλικ της επιφάνειας εργασίας
english.DesktopMenuTask=Show Opsis in the desktop right-click menu
english.LegacyFolder=This folder contains the earlier Opsis branch (Opsis.exe). Select a separate folder for this installation.
greek.LegacyFolder=Αυτός ο φάκελος περιέχει το παλιό branch του Opsis (Opsis.exe). Επιλέξτε ξεχωριστό φάκελο για αυτή την εγκατάσταση.
english.InstallLocationConflict=An Opsis installation is registered at a different or unknown location. A second installation with the same product identity is blocked to protect its uninstall record.
greek.InstallLocationConflict=Υπάρχει καταχωρισμένη εγκατάσταση Opsis σε διαφορετικό ή άγνωστο φάκελο. Δεν επιτρέπεται δεύτερη εγκατάσταση με την ίδια ταυτότητα προϊόντος.
english.LegacyEngineConflict=The obsolete Containers executable could not be safely retired. Close the old Opsis and Containers processes, check the installation folder, and retry. Existing data is preserved.
greek.LegacyEngineConflict=Δεν ήταν δυνατή η ασφαλής απόσυρση του παλαιού μηχανισμού Containers. Κλείστε τις παλιές διεργασίες Opsis και Containers, ελέγξτε τον φάκελο και δοκιμάστε ξανά. Τα δεδομένα διατηρούνται.
english.UnsupportedUpgrade=Direct upgrade is supported from version 2.4.6 through the version of this setup. An older, newer or unrecognized version was detected.
greek.UnsupportedUpgrade=Η απευθείας αναβάθμιση υποστηρίζεται από την 2.4.6 έως την έκδοση αυτού του installer. Εντοπίστηκε παλαιότερη, νεότερη ή μη αναγνωρίσιμη έκδοση.
greek.CrawlerTask=Λήψη και εγκατάσταση του News Crawler 0.30.1 ως πρόσθετου του Opsis
english.CrawlerTask=Download and install News Crawler 0.30.1 as an Opsis plugin
greek.CrawlerInstallFailed=Το Opsis εγκαταστάθηκε, αλλά το πρόσθετο News Crawler απέτυχε (κωδικός %1). Δοκιμάστε ξανά αφού ελέγξετε τις προϋποθέσεις.
english.CrawlerInstallFailed=Opsis was installed, but the optional News Crawler installer failed (code %1). Check the prerequisites before retrying.

[Tasks]
Name: "desktopmenu"; Description: "{cm:DesktopMenuTask}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: checkedonce
Name: "installcrawler"; Description: "{cm:CrawlerTask}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "autostart"; Description: "{cm:AutostartTask}"; GroupDescription: "{cm:StartupGroup}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\Opsis.exe"; DestDir: "{app}"; Flags: ignoreversion restartreplace
Source: "{#PublishDir}\Opsis.exe"; DestDir: "{app}"; DestName: "Opsis.scr"; Flags: ignoreversion restartreplace
Source: "{#PublishDir}\Opsis.dll"; DestDir: "{app}"; Flags: ignoreversion restartreplace
Source: "{#PublishDir}\OpsisExplorer.dll"; DestDir: "{app}"; Flags: ignoreversion restartreplace skipifsourcedoesntexist
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "\Opsis.exe,\Opsis.dll,\OpsisExplorer.dll"; Flags: ignoreversion recursesubdirs createallsubdirs
#ifdef CrawlerSetup
Source: "{#CrawlerSetup}"; DestDir: "{tmp}"; DestName: "OpsisNewsCrawler-Setup.exe"; Tasks: installcrawler; Hash: "ead8bffa467aeb3545c9a4f7c758f5173e842eb12b9480dea8321cce16c55aa0"; Flags: deleteafterinstall
#else
Source: "https://github.com/gs-applabs/OpsisNewsCrawler/releases/download/v0.30.1/OpsisNewsCrawler-Setup.exe"; DestDir: "{tmp}"; DestName: "OpsisNewsCrawler-Setup.exe"; Tasks: installcrawler; ExternalSize: 7857223; Hash: "ead8bffa467aeb3545c9a4f7c758f5173e842eb12b9480dea8321cce16c55aa0"; Flags: external download ignoreversion deleteafterinstall
#endif

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Classes\DesktopBackground\shellex\ContextMenuHandlers\Opsis"; Flags: dontcreatekey uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\CLSID\{{7F45B246-0BA9-4C86-AB71-09F969610F62}"; Flags: dontcreatekey uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\DesktopBackground\Shell\Opsis"; Flags: dontcreatekey uninsdeletekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Opsis"; ValueData: """{app}\{#MyAppExeName}"" --background"; Tasks: autostart; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExeName}"; Parameters: "--setup-desktop-menu on {language}"; Tasks: desktopmenu; Flags: runhidden waituntilterminated runasoriginaluser; Check: DotNetDesktop11Present
Filename: "{app}\{#MyAppExeName}"; Parameters: "--setup-desktop-menu off {language}"; Tasks: not desktopmenu; Flags: runhidden waituntilterminated runasoriginaluser; Check: DotNetDesktop11Present
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent runasoriginaluser; Check: DotNetDesktop11Present

[Code]
var
  CrawlerInstallFailed: Boolean;
  LegacyRetiredHere, InstallCommitted, LegacyCleanupFailed: Boolean;
  LegacyOriginal, LegacyRetired, LegacyMarker, LegacyDigest: String;

function IsExistingUnlinkedPath(Path: String): Boolean; forward;

procedure FinishLegacyRetirement();
var
  ResultCode: Integer;
begin
  if not LegacyRetiredHere then Exit;
  LegacyCleanupFailed := True;
  if not IsExistingUnlinkedPath(LegacyRetired) or not IsExistingUnlinkedPath(LegacyMarker) then Exit;
  if CompareText(GetSHA256OfFile(LegacyRetired), LegacyDigest) <> 0 then Exit;
  ResultCode := -1;
  if not ExecAsOriginalUser(ExpandConstant('{app}\Opsis.exe'), '--prepare-legacy-upgrade', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) or (ResultCode <> 0) then
  begin
    Log('OPSIS upgrade: native preparation failed; retired executable and journal retained.');
    Exit;
  end;
  if not IsExistingUnlinkedPath(LegacyRetired) or
     (CompareText(GetSHA256OfFile(LegacyRetired), LegacyDigest) <> 0) then Exit;
  if not DeleteFile(LegacyRetired) then Exit;
  if not DeleteFile(LegacyMarker) then Log('OPSIS upgrade: retired bytes removed; marker cleanup remains.');
  LegacyCleanupFailed := False;
  Log('OPSIS upgrade: verified obsolete entrypoint removed after native preparation.');
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
  Params, MessageText: String;
begin
  if CurStep = ssPostInstall then
  begin
    InstallCommitted := True;
    FinishLegacyRetirement();
  end;
  if (CurStep <> ssPostInstall) or not WizardIsTaskSelected('installcrawler') then Exit;
  Params := '/MODE=integrated /PLUGINROOT="' + ExpandConstant('{app}\plugins') +
    '" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DEPS=none';
  ResultCode := -1;
  if Exec(ExpandConstant('{tmp}\OpsisNewsCrawler-Setup.exe'), Params, '',
      SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0) then
  begin
    Log('Optional Crawler installer exited with code 0.');
    Exit;
  end;
  CrawlerInstallFailed := True;
  MessageText := FmtMessage(CustomMessage('CrawlerInstallFailed'), [IntToStr(ResultCode)]);
  Log(MessageText);
  SuppressibleMsgBox(MessageText, mbError, MB_OK, IDOK);
end;

function GetCustomSetupExitCode(): Integer;
begin
  Result := 0;
  if CrawlerInstallFailed then Result := 10;
  if LegacyCleanupFailed then Result := 11;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Current, Marker, Original, OwnSaver: String;
  Present: Cardinal;
  Restored: Boolean;
begin
  if CurUninstallStep <> usUninstall then exit;
  OwnSaver := ExpandConstant('{app}\Opsis.scr');
  if not RegQueryStringValue(HKCU, 'Control Panel\Desktop', 'SCRNSAVE.EXE', Current) then exit;
  if CompareText(Current, OwnSaver) <> 0 then exit;
  Restored := False;
  if RegQueryStringValue(HKCU, 'Software\Opsis\ScreensaverBackup', 'SelectedPath', Marker) and
     (CompareText(Marker, OwnSaver) = 0) and
     RegQueryDWordValue(HKCU, 'Software\Opsis\ScreensaverBackup', 'OriginalPresent', Present) then
  begin
    if Present = 0 then
      Restored := RegDeleteValue(HKCU, 'Control Panel\Desktop', 'SCRNSAVE.EXE')
    else if (Present = 1) and RegQueryStringValue(HKCU, 'Software\Opsis\ScreensaverBackup', 'OriginalValue', Original) then
      Restored := RegWriteStringValue(HKCU, 'Control Panel\Desktop', 'SCRNSAVE.EXE', Original);
  end
  else
    Restored := RegDeleteValue(HKCU, 'Control Panel\Desktop', 'SCRNSAVE.EXE');
  if Restored then
  begin
    RegDeleteValue(HKCU, 'Software\Opsis\ScreensaverBackup', 'SelectedPath');
    RegDeleteValue(HKCU, 'Software\Opsis\ScreensaverBackup', 'OriginalPresent');
    RegDeleteValue(HKCU, 'Software\Opsis\ScreensaverBackup', 'OriginalValue');
  end
  else Log('Opsis screensaver selection could not be restored for the current uninstall account.');
end;

procedure InitializeWizard();
var
  Previous: String;
begin
  if RegQueryStringValue(HKLM64, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{' + '{#OpsisAppId}' + '}_is1', 'DisplayVersion', Previous) then
    WizardForm.WelcomeLabel2.Caption := FmtMessage(CustomMessage('UpdateDetected'), [Previous]);
  DepsInit(wpSelectTasks);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpReady) and not WizardSilent then
    Result := DepsDownloadSelected();
end;

function GetPathAttributes(const Path: String): Cardinal;
  external 'GetFileAttributesW@kernel32.dll stdcall';

function IsExistingUnlinkedPath(Path: String): Boolean;
var
  Attr: Cardinal;
  Parent: String;
begin
  Result := False;
  Path := ExpandFileName(Path);
  while Path <> '' do
  begin
    Attr := GetPathAttributes(Path);
    if (Attr = $FFFFFFFF) or ((Attr and $400) <> 0) then Exit;
    Parent := ExtractFileDir(Path);
    if (Parent = '') or (CompareText(Parent, Path) = 0) then
    begin
      Result := True;
      Exit;
    end;
    Path := Parent;
  end;
end;

function SupportedUpgrade(const Version: String): Boolean;
var
  Previous, Minimum, Target: Int64;
begin
  Result := StrToVersion(Version, Previous) and
    StrToVersion('2.4.6', Minimum) and StrToVersion('{#MyAppVersion}', Target);
  if Result then Result := (ComparePackedVersion(Previous, Minimum) >= 0) and
    (ComparePackedVersion(Previous, Target) <= 0);
end;

function RetireLegacyEngine(const TargetDir: String; Registered: Boolean): Boolean;
var
  ExistingDigest: AnsiString;
begin
  Result := False;
  LegacyOriginal := AddBackslash(TargetDir) + 'containers\OpsisContainers.exe';
  LegacyRetired := LegacyOriginal + '.opsis-retired';
  LegacyMarker := LegacyRetired + '.sha256';
  if FileExists(AddBackslash(TargetDir) + 'OpsisContainers.exe') then Exit;
  if CheckForMutexes('Global\OpsisContainers_Mutex_UniqueId_v2') then Exit;
  { Persist intent before rename. Retry recognizes only the exact hash
    in the registered, unlinked install location. }
  if FileExists(LegacyRetired) then
  begin
    if not Registered or FileExists(LegacyOriginal) or
       not IsExistingUnlinkedPath(LegacyRetired) or not IsExistingUnlinkedPath(LegacyMarker) then Exit;
    if not LoadStringFromFile(LegacyMarker, ExistingDigest) then Exit;
    LegacyDigest := String(ExistingDigest);
    if (Length(LegacyDigest) <> 64) or
       (CompareText(GetSHA256OfFile(LegacyRetired), LegacyDigest) <> 0) then Exit;
    LegacyRetiredHere := True;
    Log('OPSIS upgrade: recovered interrupted legacy retirement.');
    Result := True;
    Exit;
  end;
  if not FileExists(LegacyOriginal) then
  begin
    if FileExists(LegacyMarker) and Registered and IsExistingUnlinkedPath(LegacyMarker) then
      DeleteFile(LegacyMarker);
    Result := True;
    Exit;
  end;
  if not Registered or not IsExistingUnlinkedPath(LegacyOriginal) then Exit;
  if DirExists(LegacyRetired) or DirExists(LegacyMarker) then Exit;
  LegacyDigest := GetSHA256OfFile(LegacyOriginal);
  if FileExists(LegacyMarker) then
  begin
    if not IsExistingUnlinkedPath(LegacyMarker) or not LoadStringFromFile(LegacyMarker, ExistingDigest) or
       (CompareText(String(ExistingDigest), LegacyDigest) <> 0) then Exit;
  end
  else if not SaveStringToFile(LegacyMarker, AnsiString(LegacyDigest), False) then Exit;
  if not RenameFile(LegacyOriginal, LegacyRetired) then Exit;
  LegacyRetiredHere := True;
  Log('OPSIS upgrade: obsolete Containers entrypoint retired; legacy data retained.');
  Result := True;
end;

procedure DeinitializeSetup();
begin
  if LegacyRetiredHere and not InstallCommitted then
  begin
    if not FileExists(LegacyOriginal) and IsExistingUnlinkedPath(LegacyRetired) and
       (CompareText(GetSHA256OfFile(LegacyRetired), LegacyDigest) = 0) then
    begin
      if RenameFile(LegacyRetired, LegacyOriginal) then
      begin
        DeleteFile(LegacyMarker);
        Log('OPSIS upgrade: legacy entrypoint restored after cancelled setup.');
      end
      else Log('OPSIS upgrade: retirement rollback failed; retained bytes at ' + LegacyRetired);
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  PreviousVersion, RegisteredDir, TargetDir, UninstallKey: String;
  Registered: Boolean;
begin
  Result := '';
  TargetDir := ExpandConstant('{app}');
  UninstallKey := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{' + '{#OpsisAppId}' + '}_is1';
  Registered := RegKeyExists(HKLM64, UninstallKey);
  { A matching AppId somewhere in the registry is not ownership of this directory. }
  if Registered then
  begin
    if not RegQueryStringValue(HKLM64, UninstallKey, 'InstallLocation', RegisteredDir) or
       (Trim(RegisteredDir) = '') or
       not RegQueryStringValue(HKLM64, UninstallKey, 'DisplayVersion', PreviousVersion) or
       (Trim(PreviousVersion) = '') then
    begin
      Log('OPSIS upgrade blocked: registered location/version unavailable.');
      Result := CustomMessage('InstallLocationConflict');
      Exit;
    end;
    if CompareText(AddBackslash(ExpandFileName(RegisteredDir)), AddBackslash(ExpandFileName(TargetDir))) <> 0 then
    begin
      Log('OPSIS upgrade blocked: registered location differs from destination.');
      Result := CustomMessage('InstallLocationConflict');
      Exit;
    end;
  end;
  if Registered and not SupportedUpgrade(PreviousVersion) then
  begin
    Log('OPSIS upgrade blocked: unsupported installed version.');
    Result := CustomMessage('UnsupportedUpgrade');
    Exit;
  end;
  if FileExists(AddBackslash(TargetDir) + 'Opsis.exe') and not Registered then
  begin
    Log('OPSIS upgrade blocked: destination contains an unregistered executable.');
    Result := CustomMessage('LegacyFolder');
    Exit;
  end;
  if WizardSilent then
    if not DepsDownloadSelected() then
    begin
      Result := FmtMessage(CustomMessage('DepsFailed'), ['.NET / WebView2', 'download']);
      Exit;
    end;
  DepsInstallSelected();
  if not RetireLegacyEngine(TargetDir, Registered) then
  begin
    Log('OPSIS upgrade blocked: obsolete Containers entrypoint could not be retired safely.');
    Result := CustomMessage('LegacyEngineConflict');
  end;
end;
