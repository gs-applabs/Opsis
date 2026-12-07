; U93 source candidate; preserve all 1.4.5 entries and add approved recovered media only.
; Verified legacy identity; compact variant requires WebP-capable OPSIS.
#define CompactMigration
#define CompatibleMigration
#define ChristmasMigration
#define NextMigration
#error U93: compile blocked until all approved original assets are recovered and staging/Windows acceptance is implemented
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
AppId={{D4D3D6F1-CBDC-44F7-9C3A-28922A731146}
AppName=OPSIS Wallpapers - Unified REVIEW Candidate
AppVersion=1.4.6
AppPublisher=GS App Labs
DefaultDirName={autopf}\Opsis - Desktop Customization
UsePreviousAppDir=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputFolder}
OutputBaseFilename=OpsisWallpapers-Compatible-1.4.6-REVIEW
Compression=lzma2/max
SolidCompression=yes
UninstallFilesDir={app}\wallpapers\packs\opsis-next-migration-installer
UninstallDisplayName=OPSIS Wallpapers - Unified REVIEW Candidate
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
[Files]
; R21: keep creator credit outside video; this source is included in future validated installer.
Source: "cinematic-r21\\Fog-Valley-ATTRIBUTION.txt"; DestDir: "{app}\\wallpapers\\credits"; DestName: "opsis-100-066.txt"; Flags: ignoreversion
Source: "{#PayloadRoot}\*"; DestDir: "{app}\wallpapers\packs\opsis-100"; Flags: recursesubdirs createallsubdirs
Source: "{#PreviewPayload}\*"; DestDir: "{app}\widgets\wallpaper\scenes\europe-preview"; Flags: recursesubdirs createallsubdirs
[Code]
#include "legacy-addon-migration.iss"

function CheckTarget: String;
begin
  Result := CheckMigrationTarget(ExpandConstant('{app}'));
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
    Problem := CheckMigrationTarget(Target);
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
  Result := BeginMigration(ExpandConstant('{app}'));
end;
