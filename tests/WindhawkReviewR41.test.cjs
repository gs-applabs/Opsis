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
