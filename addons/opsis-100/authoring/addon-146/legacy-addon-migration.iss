// Migration only for known add-on paths and exact registered product identities.
// Never execute a legacy uninstaller. Never delete or overwrite preserved content.
const
  LegacyKey = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{D289C942-61CC-49B6-9CE0-78DE72938C1A}_is1';
  RecoveryKey = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{D90D9C46-21BF-4DC4-A5D2-FBCED19304F8}_is1';
  ReviewKey = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{E69D49DB-DA75-4F7C-BF1C-5D0A7CE6B216}_is1';
  Migration142Key = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{60D7D5B4-3962-4A99-81AD-33A42C389043}_is1';
  Compact143Key = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{BB906807-CCEB-4D9A-95F3-BB01B3A081C7}_is1';
  Compatible144Key = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{6E4CE89E-ECD0-49A7-AFC2-DA53EB271E24}_is1';
  Christmas145Key = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{6B53AD88-5B18-4EC3-9A2F-B2AB14408E05}_is1';
  AttrReparsePoint = $400;
  InvalidAttributes = $FFFFFFFF;

var
  BackupRoot, MigrationTarget: String;
  OriginalDirs, SavedDirs: TArrayOfString;
  RetireKeys, RetireViews: TArrayOfString;
  MigrationCommitted: Boolean;

function GetFileAttributesW(Name: String): LongWord;
  external 'GetFileAttributesW@kernel32.dll stdcall';

function Linked(Path: String): Boolean;
var A: LongWord;
begin
  A := GetFileAttributesW(Path);
  Result := (A <> InvalidAttributes) and ((A and AttrReparsePoint) <> 0);
end;

function RootFor(View: String): Integer;
begin
  if View = '64' then Result := HKLM64 else Result := HKLM32;
end;

function KnownKey(Key, Target, Folder, View: String): Boolean;
var Loc, U, N, Prefix, Tail: String;
    R: Integer;
begin
  Result := False;
  R := RootFor(View);
  if not RegKeyExists(R, Key) then Exit;
  if not RegQueryStringValue(R, Key, 'InstallLocation', Loc) then Exit;
  if CompareText(AddBackslash(Loc), AddBackslash(Target)) <> 0 then Exit;
  if not RegQueryStringValue(R, Key, 'DisplayName', N) then Exit;
  if Key = LegacyKey then begin
    if Pos('opsis - wallpapers add-on', Lowercase(N)) <> 1 then Exit;
  end else if Key = RecoveryKey then begin
    if Pos('opsis wallpapers - recovery candidate', Lowercase(N)) <> 1 then Exit;
  end else if Pos('opsis wallpapers - unified review candidate', Lowercase(N)) <> 1 then Exit;
  if not RegQueryStringValue(R, Key, 'UninstallString', U) then Exit;
  StringChangeEx(U, '"', '', True);
  Prefix := AddBackslash(Target) + Folder + '\unins';
  if CompareText(Copy(U, 1, Length(Prefix)), Prefix) <> 0 then Exit;
  Tail := Copy(U, Length(Prefix) + 1, Length(U));
  if Length(Tail) <> 7 then Exit;
  Result := (CompareText(Copy(Tail, 4, 4), '.exe') = 0)
    and (Tail[1] >= '0') and (Tail[1] <= '9')
    and (Tail[2] >= '0') and (Tail[2] <= '9')
    and (Tail[3] >= '0') and (Tail[3] <= '9');
end;

function HasKnownOwner(Target: String): Boolean;
begin
  Result := DirExists(AddBackslash(Target)+'wallpapers\packs\opsis-110-installer')
    or KnownKey(LegacyKey,Target,'wallpapers\packs\opsis-110-installer','64')
    or KnownKey(LegacyKey,Target,'wallpapers\packs\opsis-110-installer','32')
    or KnownKey(RecoveryKey,Target,'wallpapers\packs\opsis-recovery-candidate-installer','64')
    or KnownKey(RecoveryKey,Target,'wallpapers\packs\opsis-recovery-candidate-installer','32')
    or KnownKey(ReviewKey,Target,'wallpapers\packs\opsis-unified-review-installer','64')
    or KnownKey(ReviewKey,Target,'wallpapers\packs\opsis-unified-review-installer','32')
#ifdef CompactMigration
    or KnownKey(Migration142Key,Target,'wallpapers\packs\opsis-migration-installer','64')
    or KnownKey(Migration142Key,Target,'wallpapers\packs\opsis-migration-installer','32')
#ifdef CompatibleMigration
    or KnownKey(Compact143Key,Target,'wallpapers\packs\opsis-compact-migration-installer','64')
    or KnownKey(Compact143Key,Target,'wallpapers\packs\opsis-compact-migration-installer','32')
#ifdef ChristmasMigration
    or KnownKey(Compatible144Key,Target,'wallpapers\packs\opsis-compatible-migration-installer','64')
    or KnownKey(Compatible144Key,Target,'wallpapers\packs\opsis-compatible-migration-installer','32')
#ifdef NextMigration
    or KnownKey(Christmas145Key,Target,'wallpapers\packs\opsis-christmas-migration-installer','64')
    or KnownKey(Christmas145Key,Target,'wallpapers\packs\opsis-christmas-migration-installer','32')
#endif
#endif
#endif
#endif
    ;
end;

function CheckMigrationTarget(Target: String): String;
var B: String;
begin
  Result := '';
  B := AddBackslash(Target);
  if not FileExists(B+'Opsis.exe') then
    Result := 'Select an existing OPSIS installation containing Opsis.exe.'
  else if Linked(Target) or Linked(B+'wallpapers') or Linked(B+'wallpapers\packs')
    or Linked(B+'widgets') or Linked(B+'widgets\wallpaper') or Linked(B+'widgets\wallpaper\scenes')
    or Linked(B+'wallpaper-addon-backups') or Linked(B+'wallpapers\packs\opsis-100')
    or Linked(B+'wallpapers\packs\opsis-110-installer')
    or Linked(B+'wallpapers\packs\opsis-recovery-candidate-installer')
    or Linked(B+'wallpapers\packs\opsis-unified-review-installer')
    or Linked(B+'wallpapers\packs\opsis-migration-installer')
    or Linked(B+'wallpapers\packs\opsis-compact-migration-installer')
    or Linked(B+'widgets\wallpaper\scenes\europe-preview') then
    Result := 'A linked add-on directory was detected. No files have been changed.'
#ifdef CompactMigration
#ifndef CompatibleMigration
  else if not FileExists(B+'widgets\wallpaper\compact-addon-v1.capability') then
    Result := 'Update OPSIS to a build supporting compact WebP Weather posters first.'
  else if DirExists(B+'wallpapers\packs\opsis-compact-migration-installer') then
    Result := 'This compact migration-capable add-on is already installed.'
#else
#ifdef ChristmasMigration
  else if Linked(B+'wallpapers\packs\opsis-compatible-migration-installer') or Linked(B+'wallpapers\packs\opsis-christmas-migration-installer') then
    Result := 'A linked add-on directory was detected.'
#ifdef NextMigration
  else if Linked(B+'wallpapers\packs\opsis-next-migration-installer') or DirExists(B+'wallpapers\packs\opsis-next-migration-installer') then
    Result := 'This next add-on is already installed or linked.'
  else if DirExists(B+'wallpapers\packs\opsis-christmas-migration-installer') and not
    (KnownKey(Christmas145Key,Target,'wallpapers\packs\opsis-christmas-migration-installer','64') or
     KnownKey(Christmas145Key,Target,'wallpapers\packs\opsis-christmas-migration-installer','32')) then
    Result := 'Previous 1.4.5 add-on has no recognized registration.'
#else
  else if DirExists(B+'wallpapers\packs\opsis-christmas-migration-installer') then
    Result := 'This Christmas add-on is already installed.'
#endif
  else if DirExists(B+'wallpapers\packs\opsis-compatible-migration-installer') and not
    (KnownKey(Compatible144Key,Target,'wallpapers\packs\opsis-compatible-migration-installer','64') or
     KnownKey(Compatible144Key,Target,'wallpapers\packs\opsis-compatible-migration-installer','32')) then
    Result := 'Previous compatible add-on has no recognized registration.'
#else
  else if Linked(B+'wallpapers\packs\opsis-compatible-migration-installer') or DirExists(B+'wallpapers\packs\opsis-compatible-migration-installer') then
    Result := 'This compatible add-on is already installed.'
#endif
  else if DirExists(B+'wallpapers\packs\opsis-compact-migration-installer') and not
    (KnownKey(Compact143Key,Target,'wallpapers\packs\opsis-compact-migration-installer','64') or
     KnownKey(Compact143Key,Target,'wallpapers\packs\opsis-compact-migration-installer','32')) then
    Result := 'Previous compact add-on has no recognized registration.'
#endif
  else if DirExists(B+'wallpapers\packs\opsis-migration-installer') and not
    (KnownKey(Migration142Key,Target,'wallpapers\packs\opsis-migration-installer','64') or
     KnownKey(Migration142Key,Target,'wallpapers\packs\opsis-migration-installer','32')) then
    Result := 'Previous migration folder has no recognized registration.'
#else
  else if DirExists(B+'wallpapers\packs\opsis-migration-installer') then
    Result := 'This migration-capable add-on is already installed. Uninstall it normally before reinstalling.'
#endif
  else if DirExists(B+'widgets\wallpaper\scenes\europe') then
    Result := 'Approved Europe pack exists. REVIEW will not replace approved scenes.'
  else if (DirExists(B+'wallpapers\packs\opsis-100') or
    DirExists(B+'wallpapers\packs\opsis-recovery-candidate-installer') or
    DirExists(B+'wallpapers\packs\opsis-unified-review-installer') or
    DirExists(B+'widgets\wallpaper\scenes\europe-preview')) and not HasKnownOwner(Target) then
    Result := 'Existing add-on data has no recognized owner. No files have been changed.';
end;

procedure RestoreMigration;
var I: Integer; Failed: String;
begin
  for I := GetArrayLength(OriginalDirs)-1 downto 0 do begin
    if not DirExists(SavedDirs[I]) then Continue;
    if DirExists(OriginalDirs[I]) then begin
      Failed := SavedDirs[I]+'.failed-new';
      if not RenameFile(OriginalDirs[I], Failed) then begin
        Log('Rollback needs manual restore: '+SavedDirs[I]); Continue;
      end;
    end;
    if not RenameFile(SavedDirs[I], OriginalDirs[I]) then
      Log('Rollback needs manual restore: '+SavedDirs[I])
    else Log('Restored '+OriginalDirs[I]);
  end;
end;

function SaveRegistration(Key, Folder, View: String): Boolean;
var N, ExitCode: Integer; FileName: String;
begin
  Result := True;
  if not KnownKey(Key,MigrationTarget,Folder,View) then Exit;
  N := GetArrayLength(RetireKeys);
  FileName := AddBackslash(BackupRoot)+'registry-'+IntToStr(N)+'.reg';
  Result := Exec(ExpandConstant('{sys}\reg.exe'),
    'export "HKLM\'+Key+'" "'+FileName+'" /y /reg:'+View, '',
    SW_HIDE, ewWaitUntilTerminated, ExitCode) and (ExitCode = 0) and FileExists(FileName);
  if not Result then Exit;
  SetArrayLength(RetireKeys,N+1); SetArrayLength(RetireViews,N+1);
  RetireKeys[N] := Key; RetireViews[N] := View;
end;

function MoveOwned(Relative, LabelName: String): Boolean;
var Src, Dst: String; N: Integer;
begin
  Src := AddBackslash(MigrationTarget)+Relative;
  Result := True;
  if not DirExists(Src) then Exit;
  Dst := AddBackslash(BackupRoot)+LabelName;
  // Record before moving, so interrupted runs have a restoration map.
  Result := SaveStringToFile(AddBackslash(BackupRoot)+'restore-map.txt',Dst+' -> '+Src+#13#10,True);
  if not Result then Exit;
  Result := RenameFile(Src,Dst);
  if not Result then Exit;
  N := GetArrayLength(OriginalDirs);
  SetArrayLength(OriginalDirs,N+1); SetArrayLength(SavedDirs,N+1);
  OriginalDirs[N] := Src; SavedDirs[N] := Dst;
  Log('Preserved old add-on directory: '+Dst);
end;

function BeginMigration(Target: String): String;
var B, Stamp: String; N: Integer;
begin
  Result := CheckMigrationTarget(Target);
  if Result <> '' then Exit;
  if not HasKnownOwner(Target) then Exit;
  MigrationTarget := Target;
  B := AddBackslash(Target)+'wallpaper-addon-backups\';
  Stamp := GetDateTimeString('yyyymmdd-hhnnss','-',':');
  BackupRoot := B+Stamp; N := 0;
  while DirExists(BackupRoot) do begin
    N := N+1; BackupRoot := B+Stamp+'-'+IntToStr(N);
  end;
  if not ForceDirectories(BackupRoot) then begin
    Result := 'Could not create add-on backup. No files have been replaced.'; Exit;
  end;
  if not (SaveRegistration(LegacyKey,'wallpapers\packs\opsis-110-installer','64')
    and SaveRegistration(LegacyKey,'wallpapers\packs\opsis-110-installer','32')
    and SaveRegistration(RecoveryKey,'wallpapers\packs\opsis-recovery-candidate-installer','64')
    and SaveRegistration(RecoveryKey,'wallpapers\packs\opsis-recovery-candidate-installer','32')
    and SaveRegistration(ReviewKey,'wallpapers\packs\opsis-unified-review-installer','64')
    and SaveRegistration(ReviewKey,'wallpapers\packs\opsis-unified-review-installer','32')
#ifdef CompactMigration
    and SaveRegistration(Migration142Key,'wallpapers\packs\opsis-migration-installer','64')
    and SaveRegistration(Migration142Key,'wallpapers\packs\opsis-migration-installer','32')
#ifdef CompatibleMigration
    and SaveRegistration(Compact143Key,'wallpapers\packs\opsis-compact-migration-installer','64')
    and SaveRegistration(Compact143Key,'wallpapers\packs\opsis-compact-migration-installer','32')
#ifdef ChristmasMigration
    and SaveRegistration(Compatible144Key,'wallpapers\packs\opsis-compatible-migration-installer','64')
    and SaveRegistration(Compatible144Key,'wallpapers\packs\opsis-compatible-migration-installer','32')
#ifdef NextMigration
    and SaveRegistration(Christmas145Key,'wallpapers\packs\opsis-christmas-migration-installer','64')
    and SaveRegistration(Christmas145Key,'wallpapers\packs\opsis-christmas-migration-installer','32')
#endif
#endif
#endif
#endif
    ) then begin
      Result := 'Could not back up old registration. No files have been replaced.'; Exit;
  end;
  if not (MoveOwned('wallpapers\packs\opsis-100','opsis-100')
    and MoveOwned('wallpapers\packs\opsis-110-installer','opsis-110-installer')
    and MoveOwned('wallpapers\packs\opsis-recovery-candidate-installer','opsis-recovery-candidate-installer')
    and MoveOwned('wallpapers\packs\opsis-unified-review-installer','opsis-unified-review-installer')
#ifdef CompactMigration
    and MoveOwned('wallpapers\packs\opsis-migration-installer','opsis-migration-installer')
#ifdef CompatibleMigration
    and MoveOwned('wallpapers\packs\opsis-compact-migration-installer','opsis-compact-migration-installer')
#ifdef ChristmasMigration
    and MoveOwned('wallpapers\packs\opsis-compatible-migration-installer','opsis-compatible-migration-installer')
#ifdef NextMigration
    and MoveOwned('wallpapers\packs\opsis-christmas-migration-installer','opsis-christmas-migration-installer')
#endif
#endif
#endif
#endif
    and MoveOwned('widgets\wallpaper\scenes\europe-preview','europe-preview')) then begin
      RestoreMigration;
      Result := 'Could not move old add-on files. Close OPSIS and retry. Backup: '+BackupRoot;
      Exit;
  end;
  Log('Legacy add-on preserved; installing clean replacement.');
end;

procedure CurStepChanged(CurStep: TSetupStep);
var I: Integer;
begin
  if CurStep = ssDone then begin
    MigrationCommitted := True;
    for I := 0 to GetArrayLength(RetireKeys)-1 do begin
      if not RegDeleteKeyIncludingSubkeys(RootFor(RetireViews[I]),RetireKeys[I]) then
        Log('Old registration could not be retired: '+RetireKeys[I])
      else Log('Retired backed-up legacy add-on registration: '+RetireKeys[I]);
    end;
    if BackupRoot <> '' then
      SaveStringToFile(AddBackslash(BackupRoot)+'MIGRATION-COMPLETE.txt',
        'Original add-on preserved. Do not execute backed-up uninstallers.'+#13#10,False);
  end;
end;

procedure DeinitializeSetup;
begin
  if not MigrationCommitted then RestoreMigration;
end;
