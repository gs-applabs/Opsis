; Unified review candidate only: original 112 plus 49 explicit Weather preview scenes.
; Not a production upgrade; original 1.3.0 uninstall identity is unverified.
; Supply /DPayloadRoot=<validated stage>/payload, /DOutputFolder=<absolute directory>.
#ifndef PayloadRoot
  #error Define PayloadRoot with validated stage-recovered-pack.py payload
#endif
#ifndef PreviewPayload
  #error Define PreviewPayload with hash-verified R27 review scenes
#endif
#ifndef OutputFolder
  #define OutputFolder "."
#endif
[Setup]
AppId={{E69D49DB-DA75-4F7C-BF1C-5D0A7CE6B216}
AppName=OPSIS Wallpapers - Unified REVIEW Candidate
AppVersion=1.4.1
AppPublisher=GS App Labs
DefaultDirName={autopf}\Opsis - Desktop Customization
UsePreviousAppDir=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputFolder}
OutputBaseFilename=OpsisWallpapers-Compact-1.4.1-REVIEW
Compression=lzma2/max
SolidCompression=yes
UninstallFilesDir={app}\wallpapers\packs\opsis-unified-review-installer
UninstallDisplayName=OPSIS Wallpapers - Unified REVIEW Candidate
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
[Files]
Source: "{#PayloadRoot}\*"; DestDir: "{app}\wallpapers\packs\opsis-100"; Flags: recursesubdirs createallsubdirs
Source: "{#PreviewPayload}\*"; DestDir: "{app}\widgets\wallpaper\scenes\europe-preview"; Flags: recursesubdirs createallsubdirs
[Code]
function CheckTargetDir(Target: String): String;
begin
  Result := '';
  if not FileExists(AddBackslash(Target) + 'Opsis.exe') then
    Result := 'Select an existing OPSIS installation containing Opsis.exe.'
  else if not FileExists(AddBackslash(Target) + 'widgets\wallpaper\compact-addon-v1.capability') then
    Result := 'Update OPSIS to a build supporting compact WebP Weather posters first.'
  else if DirExists(AddBackslash(Target) + 'wallpapers\packs\opsis-100') then
    Result := 'Existing wallpaper pack detected. This recovery candidate will not overwrite it.'
  else if DirExists(AddBackslash(Target) + 'wallpapers\packs\opsis-110-installer') then
    Result := 'Legacy add-on installer detected. Migration must be verified before replacing it.'
  else if DirExists(AddBackslash(Target) + 'wallpapers\packs\opsis-recovery-candidate-installer') then
    Result := 'Uninstall the earlier recovery candidate first.'
  else if DirExists(AddBackslash(Target) + 'wallpapers\packs\opsis-unified-review-installer') then
    Result := 'Uninstall the earlier unified review candidate first.'
  else if DirExists(AddBackslash(Target) + 'widgets\wallpaper\scenes\europe-preview') then
    Result := 'Existing Europe preview detected; remove it first to protect its files.'
  else if DirExists(AddBackslash(Target) + 'widgets\wallpaper\scenes\europe') then
    Result := 'Approved Europe pack already exists. This review candidate cannot replace it.';
end;

function CheckTarget: String;
begin
  Result := CheckTargetDir(ExpandConstant('{app}'));
end;

function InitializeSetup: Boolean;
var
  I: Integer;
  Arg, Target, Problem: String;
  SilentMode: Boolean;
begin
  Result := True;
  SilentMode := False;
  Target := '';
  for I := 1 to ParamCount do
  begin
    Arg := ParamStr(I);
    if (CompareText(Arg, '/SILENT') = 0) or (CompareText(Arg, '/VERYSILENT') = 0) then
      SilentMode := True;
    if CompareText(Copy(Arg, 1, 5), '/DIR=') = 0 then
      Target := Copy(Arg, 6, Length(Arg));
  end;
  if SilentMode then
  begin
    if Target = '' then
      Target := ExpandConstant('{autopf}\Opsis - Desktop Customization');
    Problem := CheckTargetDir(Target);
    if Problem <> '' then
    begin
      Log('Silent recovery candidate refusal: ' + Problem);
      Result := False;
    end;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Problem: String;
begin
  Result := True;
  if CurPageID = wpSelectDir then
  begin
    Problem := CheckTarget;
    if Problem <> '' then
    begin
      MsgBox(Problem, mbError, MB_OK);
      Result := False;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := CheckTarget;
end;
