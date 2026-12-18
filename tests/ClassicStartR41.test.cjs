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

test('era chrome respects disabled native system commands and hidden control box',()=>{
 const chrome=fs.readFileSync(path.join(__dirname,'../src/UI/EraChromeWindow.cs'),'utf8');
 assert.match(chrome,/_minimize.Visible=ControlBox&&MinimizeBox/);
 assert.match(chrome,/_maximize.Visible=ControlBox&&MaximizeBox/);
 assert.match(chrome,/CaptionAction.Minimize when ControlBox&&MinimizeBox/);
 assert.match(chrome,/CaptionAction.Maximize when ControlBox&&MaximizeBox/);
 assert.match(chrome,/_customFrame && ControlBox && keyData==/);
});

test('era caption buttons use distinct historical geometry in live and preview paths',()=>{
 const chrome=fs.readFileSync(path.join(__dirname,'../src/UI/EraChromeWindow.cs'),'utf8');
 const metrics=[...chrome.matchAll(/"(XP|Vista|7|8|10|11)"=>new\(([^\n]+)\),/g)].filter(m=>m[2].includes('false')&&m[2].includes('f,'));
 assert.equal(metrics.length,6);
 assert.equal(new Set(metrics.map(m=>m[2])).size,6);
 assert.match(chrome,/var metrics=CaptionMetricsFor\(_chromeEra,action\)/);
 assert.match(chrome,/bool eight=!high&&era=="8",modern=/);
 assert.match(chrome,/metrics.RoundedGlyph/);
 for(const file of ['AeroWindowPreview.cs','ShellProfilePreview.cs'])
   assert.match(fs.readFileSync(path.join(__dirname,'../src/UI',file),'utf8'),/CaptionMetricsFor\(/);
});
