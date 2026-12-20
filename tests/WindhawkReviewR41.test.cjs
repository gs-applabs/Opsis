const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs'),path=require('node:path');
const read=f=>fs.readFileSync(path.join(__dirname,'..',f),'utf8');
test('Windhawk theme review binds current value, backup and profile to the guarded write',()=>{
 const s=read('src/Services/NativeShellThemeBridge.cs');
 assert.match(s,/ReadThemeReview\(string id\)/);
 assert.match(s,/SameProfile\(expectedProfile,path\)/);
 assert.match(s,/string.Equals\(original,expectedOriginal,StringComparison.Ordinal\)/);
 assert.match(s,/AtomicFile.WriteRecoveryBytes\(path,JsonSerializer.SerializeToUtf8Bytes\(backups\),\(\)=>RequireBackup\(before\)\)/);
 assert.match(s,/beforeLaunch:\(\)=>RequireBackup\(backups\)/);
});
test('Windhawk editor never defaults an unlisted observed setting to the first option',()=>{
 const s=read('src/UI/NativeShellThemeForm.cs');
 assert.match(s,/_theme.SelectedIndex=Array.IndexOf\(Selected.Themes,review.Current\)/);
 assert.match(s,/\(!unknown\|\|_replaceUnknown.Checked\)/);
 assert.match(s,/_original!=null&&_original!=_observed/);
 assert.match(s,/WriteReviewedTheme\(target.Id,null,expected,original,profile,true\)/);
});
test('reviewed settings keep progress visible without animation and fit available width',()=>{
 const s=read('src/UI/WindhawkReviewedSettingsForm.cs');
 assert.match(s,/_activity.Visible=_busy/);
 assert.match(s,/if\(!animate\)_activity.Value=_busy\?100:0/);
 assert.match(s,/actions.MaximumSize=new Size\(room,0\)/);
});

test('sorted setting rows retain exact keys and keyboard admission',()=>{
 const s=read('src/UI/NativeShellThemeForm.cs');
 assert.match(s,/grid.Rows\[row\].Tag=value.Key/);
 assert.match(s,/grid.Rows\[row\].Tag is not string key/);
 assert.doesNotMatch(s,/entries\[e.RowIndex\]/);
 assert.match(s,/e.Modifiers!=Keys.None\|\|e.KeyCode!=Keys.Enter/);
});
test('typed backup uses bounded exact bytes and rejects additional data',()=>{
 const s=read('src/Services/NativeShellThemeBridge.Typed.cs');
 assert.match(s,/input.Length is <=0 or >8192/);
 assert.match(s,/input.ReadExactly\(bytes\)/);
 assert.match(s,/input.ReadByte\(\)!=-1/);
 assert.match(s,/RejectReparsePath\(path\)/);
});

test('shell schematic derives relative taskbar geometry from the selected recipe',()=>{
 const s=read('src/UI/ShellProfilePreview.cs');
 assert.match(s,/recipe.Thickness\*\.66/);
 assert.match(s,/recipe.Width\/3/);
 assert.match(s,/recipe.TaskView\?22:0/);
 assert.match(s,/recipe.Alignment=="Center"\?\(420-groupWidth\)\/2:4/);
 // The 8.1-inspired profile uses the complete work area rather than
 // the old arbitrary 278px menu width. Retain the recipe geometry checks.
 assert.match(s,/int mw=recipe.Menu=="8"\?420/);
 assert.match(s,/int mh=recipe.Menu=="8"\?barTop/);
 assert.match(s,/int mx=recipe.Menu=="8"\?0/);
 assert.match(s,/int my=recipe.Menu=="8"\?0/);
 assert.match(s,/if\(recipe.Alignment=="Center"\)bx=Math.Max\(4,Math.Min\(bx,taskEnd-groupWidth\)\)/);
 assert.match(s,/EraExplorerLayout.For\(era\)/);
 assert.match(s,/OpsisStartButtonArt.Draw/);
});

test('provider scope and version must be reviewed before a scalar write',()=>{
 const s=read('src/Services/NativeShellThemeBridge.cs');
 const t=read('src/Services/NativeShellThemeBridge.Typed.cs');
 const inv=read('src/Services/OpsisModCompatibility.cs');
 assert.match(s,/major==2&&minor==0/);
 assert.match(s,/candidates.Count==1/);
 assert.match(s,/if\(theme!=null\)OpsisModCompatibility.RequireGlobalWindhawkScope\(id,host\)/);
 assert.match(inv,/portable==0&&\(userScoped==null\|\|userScoped is int flag&&flag==0\)/);
 assert.match(inv,/if\(matches!=1\)/);
 assert.match(t,/string.Equals\(original,expectedOriginal,StringComparison.Ordinal\)/);
});

test('read-only provider review cannot enter an unbound original-value editor',()=>{
 const s=read('src/UI/NativeShellThemeForm.cs');
 const t=read('src/UI/WindhawkReviewedSettingsForm.cs');
 assert.match(s,/_read.Enabled=!_working&&_provider\?\.CanReviewOriginal==true/);
 assert.match(s,/_provider\?\.CanReviewOriginal!=true\|\|entry==null/);
 assert.match(t,/_restore.Enabled=!_busy&&_canWrite/);
 assert.match(t,/if\(_busy\|\|!_canWrite\|\|_observed==null/);
});

test('expanded typed catalog only contains reviewed presentation controls',()=>{
 const s=read('src/Services/NativeShellThemeBridge.Typed.cs');
 assert.match(s,/"grayscaleBatteryIcon","Grayscale battery icon","Boolean"/);
 assert.match(s,/"showDesktopButtonWidth"[^\n]+Array.Empty<string>\(\),8,40/);
 assert.match(s,/"settingsItemOrder"[^\n]+Array.Empty<string>\(\),-1,20/);
 assert.match(s,/"menuHoverDelay"[^\n]+Array.Empty<string>\(\),200,1500/);
 for(const key of ['placeOnSecondaryBar','disabledInsteadOfHidden','showMenuChevrons'])assert.ok(s.includes('"'+key+'"'));
 assert.doesNotMatch(s,/new\("explorer-command-bar","(?:command|parameters|shortcut|runAsAdmin|items)"/);
 assert.doesNotMatch(s,/new\("taskbar-tray-system-icon-tweaks","(?:hideMicrophoneIcon|hideGeolocationIcon)"/);
});

test('provider launch rechecks current installation and ownership while signed binaries are held',()=>{
 const s=read('src/Services/NativeShellThemeBridge.cs');
 const start=s.indexOf('using var cliLock =');
 const end=s.indexOf('using var process = Process.Start(info)',start);
 assert.ok(start>=0&&end>start);
 const launch=s.slice(start,end);
 assert.match(launch,/RequireSignedCliPair\(cli, host\)/);
 assert.match(launch,/if \(theme != null\)\s+await EnsureWritable\(id\)/);
 assert.match(launch,/string.Equals\(FindCli\(\),cli,StringComparison.OrdinalIgnoreCase\)/);
 assert.match(launch,/beforeLaunch\?\.Invoke\(\);\s*if\(theme!=null\)OpsisModCompatibility.RequireGlobalWindhawkScope\(id,host\);\s*if\(theme!=null\)RequireOpsisOwnerAvailable\(id\);/);
});
