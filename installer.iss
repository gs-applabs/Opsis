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

#if !FileExists(PublishDir + "\assets\intro\intro.webm")
  #error Required OPSIS intro asset missing: intro.webm
#endif
#if !FileExists(PublishDir + "\assets\intro\index.html")
  #error Required OPSIS intro asset missing: index.html
#endif
#if !FileExists(PublishDir + "\assets\intro\intro.css")
  #error Required OPSIS intro asset missing: intro.css
#endif
#if !FileExists(PublishDir + "\assets\intro\intro.js")
  #error Required OPSIS intro asset missing: intro.js
#endif
#if !FileExists(PublishDir + "\assets\intro\poster-clean.png")
  #error Required OPSIS intro asset missing: poster-clean.png
#endif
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
#ifdef LegacyVmCandidate
; A deliberately separate disposable-VM test build. Never release or package.
OutputDir=Output\legacy-vm-only
OutputBaseFilename=OpsisLegacyVmOnly-{#MyAppVersion}
#else
OutputDir=Output
OutputBaseFilename=OpsisSetup-{#MyAppVersion}
#endif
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
greek.PlayOpsisIntro=Αναπαραγωγή εισαγωγικού βίντεο OPSIS
english.PlayOpsisIntro=Play the OPSIS introduction
german.PlayOpsisIntro=OPSIS-Einführung abspielen
french.PlayOpsisIntro=Lire la vidéo de présentation OPSIS
spanish.PlayOpsisIntro=Reproducir la introducción de OPSIS
korean.PlayOpsisIntro=OPSIS 소개 영상 재생
chinese.PlayOpsisIntro=播放 OPSIS 介绍视频
italian.PlayOpsisIntro=Riproduci il video introduttivo OPSIS
russian.PlayOpsisIntro=Воспроизвести вступительное видео OPSIS
japanese.PlayOpsisIntro=OPSIS 紹介動画を再生
portuguese.PlayOpsisIntro=Reproduzir o vídeo de introdução do OPSIS
turkish.PlayOpsisIntro=OPSIS tanıtım videosunu oynat
arabic.PlayOpsisIntro=تشغيل الفيديو التعريفي لـ OPSIS
hindi.PlayOpsisIntro=OPSIS परिचय वीडियो चलाएँ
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
english.LegacyFolder=An unregistered Opsis installation was found. Setup cannot establish ownership. No second installation or automatic deletion is permitted.
greek.LegacyFolder=Βρέθηκε μη καταχωρισμένη εγκατάσταση Opsis. Δεν μπορεί να επαληθευτεί η προέλευσή της. Δεν επιτρέπεται δεύτερη εγκατάσταση ή αυτόματη διαγραφή.
english.UnsupportedUpgrade=Automatic upgrade requires a verified Opsis version 2.4.6 or newer. The existing installation has not been changed.
greek.UnsupportedUpgrade=Η αυτόματη αναβάθμιση απαιτεί επαληθευμένη έκδοση Opsis 2.4.6 ή νεότερη. Η υπάρχουσα εγκατάσταση δεν τροποποιήθηκε.
english.DowngradeBlocked=A newer version of Opsis is installed. Automatic downgrade is not supported.
greek.DowngradeBlocked=Είναι εγκατεστημένη νεότερη έκδοση του Opsis. Δεν υποστηρίζεται αυτόματη υποβάθμιση.
english.InstallLocationConflict=An Opsis installation is registered at a different or unknown location. A second installation with the same product identity is blocked to protect its uninstall record.
greek.InstallLocationConflict=Υπάρχει καταχωρισμένη εγκατάσταση Opsis σε διαφορετικό ή άγνωστο φάκελο. Δεν επιτρέπεται δεύτερη εγκατάσταση με την ίδια ταυτότητα προϊόντος.
english.LegacyEngineConflict=The new Opsis uses Native Containers only. This legacy installation is not eligible for in-place replacement. Verify an original-user recovery archive, uninstall the old release with user data retained, then install into a clean folder. Do not delete the old folder manually.
greek.LegacyEngineConflict=Το νέο Opsis χρησιμοποιεί αποκλειστικά Native Containers. Δεν επιτρέπεται επιτόπια αντικατάσταση αυτής της παλιάς εγκατάστασης. Επαληθεύστε αντίγραφο ασφαλείας του αρχικού χρήστη, απεγκαταστήστε την παλιά έκδοση με διατήρηση δεδομένων και εγκαταστήστε σε καθαρό φάκελο. Μη διαγράψετε χειροκίνητα τον παλιό φάκελο.
english.SnapshotFailed=Setup could not create a verified recovery copy of the installed Opsis files (%1). Nothing has been changed. Close Opsis and try again.
greek.SnapshotFailed=Το πρόγραμμα εγκατάστασης δεν μπόρεσε να δημιουργήσει επαληθευμένο αντίγραφο ανάκτησης των αρχείων του Opsis (%1). Δεν έγινε καμία αλλαγή. Κλείστε το Opsis και δοκιμάστε ξανά.
english.RollbackIncomplete=The update failed and %1 previous Opsis file(s) could not be restored. Run the setup of your previous version again before starting Opsis.
greek.RollbackIncomplete=Η ενημέρωση απέτυχε και %1 αρχεία της προηγούμενης έκδοσης του Opsis δεν αποκαταστάθηκαν. Εκτελέστε ξανά την εγκατάσταση της προηγούμενης έκδοσης πριν ανοίξετε το Opsis.
greek.CrawlerTask=Λήψη και εγκατάσταση του News Crawler 0.31.0 ως πρόσθετου του Opsis
english.CrawlerTask=Download and install News Crawler 0.31.0 as an Opsis plugin
greek.CrawlerInstallFailed=Το Opsis εγκαταστάθηκε, αλλά το πρόσθετο News Crawler απέτυχε (κωδικός %1). Δοκιμάστε ξανά αφού ελέγξετε τις προϋποθέσεις.
english.CrawlerInstallFailed=Opsis was installed, but the optional News Crawler installer failed (code %1). Check the prerequisites before retrying.

[Tasks]
Name: "desktopmenu"; Description: "{cm:DesktopMenuTask}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: checkedonce
Name: "installcrawler"; Description: "{cm:CrawlerTask}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "autostart"; Description: "{cm:AutostartTask}"; GroupDescription: "{cm:StartupGroup}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\Opsis.exe"; DestDir: "{app}"; Flags: ignoreversion restartreplace; BeforeInstall: NoteInstallTarget
Source: "{#PublishDir}\Opsis.exe"; DestDir: "{app}"; DestName: "Opsis.scr"; Flags: ignoreversion restartreplace; BeforeInstall: NoteInstallTarget
Source: "{#PublishDir}\Opsis.dll"; DestDir: "{app}"; Flags: ignoreversion restartreplace; BeforeInstall: NoteInstallTarget
Source: "{#PublishDir}\OpsisExplorer.dll"; DestDir: "{app}"; Flags: ignoreversion restartreplace skipifsourcedoesntexist; BeforeInstall: NoteInstallTarget
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "\Opsis.exe,\Opsis.dll,\OpsisExplorer.dll,OpsisContainers.exe,OpsisContainers.dll,OpsisContainers.deps.json,OpsisContainers.runtimeconfig.json"; Flags: ignoreversion recursesubdirs createallsubdirs; BeforeInstall: NoteInstallTarget
#ifdef CrawlerSetup
Source: "{#CrawlerSetup}"; DestDir: "{tmp}"; DestName: "OpsisNewsCrawler-Setup.exe"; Tasks: installcrawler; Hash: "4718cb73af484d9728e9dfe63a2d240fa1745858cad998c85fdcf660d3cf71e3"; Flags: deleteafterinstall
#else
Source: "https://github.com/gs-applabs/OpsisNewsCrawler/releases/download/v0.31.0/OpsisNewsCrawler-Setup.exe"; DestDir: "{tmp}"; DestName: "OpsisNewsCrawler-Setup.exe"; Tasks: installcrawler; ExternalSize: 13527888; Hash: "4718cb73af484d9728e9dfe63a2d240fa1745858cad998c85fdcf660d3cf71e3"; Flags: external download ignoreversion deleteafterinstall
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
Filename: "{app}\{#MyAppExeName}"; Parameters: "--installer-intro {language}"; Description: "{cm:PlayOpsisIntro}"; Flags: waituntilterminated postinstall skipifsilent runasoriginaluser; Check: DotNetDesktop11Present
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent runasoriginaluser; Check: DotNetDesktop11Present

[Code]
var
  CrawlerInstallFailed: Boolean;
  { In-place upgrade transaction. Inno's own rollback removes newly added files
    but does not bring back files it already overwritten, so a failed update
    would otherwise leave a mix of two releases. }
  UpgradeRoot, UpgradeCopy: String;
  SnapshotFiles, TouchedTargets: TStringList;
  SnapshotReady, InstallStarted, InstallSucceeded: Boolean;

procedure NoteInstallTarget();
var
  Target: String;
begin
  if not SnapshotReady then Exit;
  Target := ExpandConstant(CurrentFileName);
  if Pos('\\?\', Target) = 1 then Delete(Target, 1, 4);
  TouchedTargets.Add(Target);
end;

function SnapshotTree(Relative: String; var Failed: String): Boolean;
var
  Entry: TFindRec;
  Name, Source, Backup: String;
begin
  Result := True;
  if not FindFirst(UpgradeRoot + Relative + '*', Entry) then Exit;
  try
    repeat
      if (Entry.Name = '.') or (Entry.Name = '..') then Continue;
      Name := Relative + Entry.Name;
      { Links are never followed: setup does not own what they point to. }
      if (Entry.Attributes and $400) <> 0 then Continue;
      if (Entry.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
        Result := SnapshotTree(Name + '\', Failed)
      else
      begin
        Source := UpgradeRoot + Name;
        Backup := UpgradeCopy + Name;
        Result := False;
        Failed := Name;
        if (SnapshotFiles.Count < 30000) and ForceDirectories(ExtractFileDir(Backup)) and
           FileCopy(Source, Backup, False) then
        try
          Result := CompareText(GetSHA256OfFile(Source), GetSHA256OfFile(Backup)) = 0;
        except
          Log(GetExceptionMessage);
        end;
        if Result then SnapshotFiles.Add(Name);
      end;
    until not Result or not FindNext(Entry);
  finally
    FindClose(Entry);
  end;
end;

function SnapshotInstalledFiles(Target: String; var Failed: String): Boolean;
begin
  SnapshotReady := False;
  UpgradeRoot := AddBackslash(Target);
  UpgradeCopy := ExpandConstant('{tmp}\opsis-upgrade-copy\');
  if SnapshotFiles = nil then SnapshotFiles := TStringList.Create;
  if TouchedTargets = nil then TouchedTargets := TStringList.Create;
  SnapshotFiles.Clear;
  TouchedTargets.Clear;
  Result := SnapshotTree('', Failed);
  SnapshotReady := Result;
  if Result then Log(Format('OPSIS upgrade recovery copy verified: %d files.', [SnapshotFiles.Count]));
end;

function SameFileBytes(Left, Right: String): Boolean;
begin
  Result := False;
  if not FileExists(Left) then Exit;
  try
    Result := CompareText(GetSHA256OfFile(Left), GetSHA256OfFile(Right)) = 0;
  except
    Log(GetExceptionMessage);
  end;
end;

procedure RestoreInstalledFiles();
var
  I, Restored, Failed: Integer;
  Name, Target, Backup: String;
begin
  Restored := 0;
  Failed := 0;
  for I := 0 to SnapshotFiles.Count - 1 do
  begin
    Name := SnapshotFiles[I];
    Target := UpgradeRoot + Name;
    Backup := UpgradeCopy + Name;
    { Only paths this run tried to write, plus Inno's own uninstall records.
      Anything else in the folder belongs to the user or a plugin. }
    if (TouchedTargets.IndexOf(Target) < 0) and (Pos('unins', Lowercase(Name)) <> 1) then Continue;
    if SameFileBytes(Target, Backup) then Continue;
    if ForceDirectories(ExtractFileDir(Target)) and FileCopy(Backup, Target, False) and
       SameFileBytes(Target, Backup) then
      Restored := Restored + 1
    else
    begin
      Failed := Failed + 1;
      Log('OPSIS rollback could not restore: ' + Name);
    end;
  end;
  Log(Format('OPSIS rollback restored %d previous files; %d failures.', [Restored, Failed]));
  if Failed > 0 then
    SuppressibleMsgBox(FmtMessage(CustomMessage('RollbackIncomplete'), [IntToStr(Failed)]), mbCriticalError, MB_OK, IDOK);
end;

procedure DeinitializeSetup();
begin
  if SnapshotReady and InstallStarted and not InstallSucceeded then
    RestoreInstalledFiles();
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
  Params, MessageText: String;
begin
  if CurStep = ssInstall then InstallStarted := True;
  if CurStep = ssPostInstall then InstallSucceeded := True;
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

{ Compare numeric 3/4-component Windows file versions; reject malformed
  registry data instead of treating it as an older installation. }
function ParseUpgradeVersion(Value: String; var A, B, C, D: Integer): Boolean;
var
  I, J, Part, N, Count: Integer;
  Token: String;
begin
  Result := False;
  A := 0; B := 0; C := 0; D := 0;
  if (Length(Value) = 0) or (Length(Value) > 23) then Exit;
  Count := 0;
  J := 1;
  for I := 1 to Length(Value) + 1 do
  begin
    if I <= Length(Value) then
      if Value[I] <> '.' then Continue;
    Token := Copy(Value, J, I - J);
    if (Length(Token) = 0) or (Length(Token) > 5) then Exit;
    for N := 1 to Length(Token) do
      if (Token[N] < '0') or (Token[N] > '9') then Exit;
    Part := StrToIntDef(Token, -1);
    if (Part < 0) or (Part > 65535) then Exit;
    Count := Count + 1;
    case Count of
      1: A := Part;
      2: B := Part;
      3: C := Part;
      4: D := Part;
      else Exit;
    end;
    J := I + 1;
  end;
  Result := (Count = 3) or (Count = 4);
end;

function CompareUpgradeVersion(Left, Right: String; var Order: Integer): Boolean;
var
  A, B, C, D, E, F, G, H: Integer;
begin
  Result := False;
  Order := 0;
  if not ParseUpgradeVersion(Left, A, B, C, D) then Exit;
  if not ParseUpgradeVersion(Right, E, F, G, H) then Exit;
  if A <> E then Order := A - E
  else if B <> F then Order := B - F
  else if C <> G then Order := C - G
  else Order := D - H;
  Result := True;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  PreviousVersion, RegisteredDir, TargetDir, UninstallKey, SnapshotFailure: String;
  Registered: Boolean;
  VersionOrder: Integer;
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
    if not CompareUpgradeVersion(PreviousVersion, '2.4.6', VersionOrder) then
    begin
      Log('OPSIS upgrade blocked: malformed registered version.');
      Result := CustomMessage('UnsupportedUpgrade');
      Exit;
    end;
    if VersionOrder < 0 then
    begin
      Log('OPSIS upgrade blocked: version predates supported migration floor.');
      Result := CustomMessage('UnsupportedUpgrade');
      Exit;
    end;
    if not CompareUpgradeVersion(PreviousVersion, '{#MyAppVersion}', VersionOrder) then
    begin
      Result := CustomMessage('UnsupportedUpgrade');
      Exit;
    end;
    if VersionOrder > 0 then
    begin
      Log('OPSIS upgrade blocked: installed version is newer.');
      Result := CustomMessage('DowngradeBlocked');
      Exit;
    end;
    if CompareText(AddBackslash(ExpandFileName(RegisteredDir)), AddBackslash(ExpandFileName(TargetDir))) <> 0 then
    begin
      Log('OPSIS upgrade blocked: registered location differs from destination.');
      Result := CustomMessage('InstallLocationConflict');
      Exit;
    end;
  end;
  { No name-only removal, taskkill, elevated execution, or folder deletion. }
#ifdef LegacyVmCandidate
  { Only this separately named, non-release build may exercise the actual
    install phase AFTER the VM harness has independently staged old files.
    The normal setup has no such path and remains fail-closed. }
  if (GetEnv('GITHUB_ACTIONS') <> 'true') or
     (GetEnv('RUNNER_TEMP') = '') or
     (CompareText(AddBackslash(ExpandFileName(TargetDir)),
       AddBackslash(ExpandFileName(GetEnv('RUNNER_TEMP') + '\Opsis-protected-2461'))) <> 0) or
     (not Registered) or (CompareText(PreviousVersion, '2.4.6.1') <> 0) or
     (not FileExists(AddBackslash(TargetDir) + 'Opsis.exe')) then
  begin
    Result := CustomMessage('LegacyEngineConflict');
    Exit;
  end;
  if CompareText(GetSHA256OfFile(AddBackslash(TargetDir) + 'Opsis.exe'),
     '282a3c7b71af5b73fb1b00611353c2ab09f726c600f3c9c395765adc51508e13') <> 0 then
  begin
    Result := CustomMessage('LegacyEngineConflict');
    Exit;
  end;
  Log('VM-ONLY legacy installation phase after verified external retirement.');
  if
#else
  if (Registered and (CompareText(PreviousVersion, '2.4.6.1') = 0)) or
#endif
     FileExists(AddBackslash(TargetDir) + 'containers\OpsisContainers.exe') or
     FileExists(AddBackslash(TargetDir) + 'OpsisContainers.exe') or
     FileExists(AddBackslash(TargetDir) + 'containers\OpsisContainers.dll') or
     FileExists(AddBackslash(TargetDir) + 'OpsisContainers.dll') then
  begin
    Log('OPSIS upgrade blocked: protected legacy branch or obsolete Containers executable.');
    Result := CustomMessage('LegacyEngineConflict');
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
  { Last step before files are written: no verified recovery copy, no update. }
  SnapshotReady := False;
  InstallStarted := False;
  if Registered and FileExists(AddBackslash(TargetDir) + 'Opsis.exe') then
    if not SnapshotInstalledFiles(TargetDir, SnapshotFailure) then
    begin
      Log('OPSIS upgrade blocked: recovery copy failed at ' + SnapshotFailure);
      Result := FmtMessage(CustomMessage('SnapshotFailed'), [SnapshotFailure]);
    end;
end;
