const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs'),path=require('node:path');
const s=fs.readFileSync(path.join(__dirname,'../src/Widgets/ClassicStartMenu.cs'),'utf8');
test('classic start uses only focused local input, never a hidden list',()=>{
 assert.match(s,/if\(e.Modifiers!=Keys.None\|\|_ownedPopup!=null\)return/);
 assert.match(s,/bool listInput=_list.Visible&&\(_search.Focused\|\|_list.Focused\)/);
 assert.match(s,/case Keys.Enter when listInput&&SelectedApp\(\)/);
});
test('Windows 8 all apps and search share one view state',()=>{
 assert.match(s,/bool showList=_allPrograms\|\|words.Length>0/);
 assert.match(s,/_eightToggle.AccessibleName=showList/);
 assert.match(s,/_allPrograms=!_allPrograms/);
});
test('tile cache refresh uses actual identities and current pin preference',()=>{
 assert.match(s,/ReferenceEquals\(_tileSource,_cache\)&&_tileSignature==signature/);
 assert.match(s,/Apps=chosen.Select\(a=>new \{a.Target,a.Name,Rank=/);
 assert.match(s,/bool pinned = Pins\(\).ContainsKey\(app.Target\)/);
 assert.match(s,/selectedTarget==null\?-1:Array.FindIndex/);
});
