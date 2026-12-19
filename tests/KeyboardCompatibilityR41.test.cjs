const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const read=p=>fs.readFileSync(path.join(__dirname,'..',p),'utf8');
test('legacy global keyboard owners cannot acquire native registration or hook resources',()=>{
 const manager=read('src/Widgets/HotkeyManager.cs'),flip=read('src/Widgets/DeskFlipReservedShortcuts.cs');
 assert.match(manager,/GlobalKeyboardEnabled => false/);
 assert.match(manager,/Probe\([^\n]+=>\(false,50\)/);
 assert.match(manager,/LastRegistrationError=50/);
 for(const s of [manager,flip])assert.doesNotMatch(s,/\b(?:RegisterHotKey|UnregisterHotKey|SetWindowsHookEx|CreateHandle)\s*\(/);
 assert.match(flip,/Installed=>false/);
});
test('classic Start uses mouse-only interception and no automatic keyboard injection',()=>{
 const s=read('src/Services/StartMenuKey.cs');
 assert.match(s,/SetWindowsHookEx\(14, Mouse/);
 assert.doesNotMatch(s,/SetWindowsHookEx\(13|\bOnKey\s*\(|\bkeybd_event\s*\(/);
 const toggle=s.slice(s.indexOf('private static void Toggle()'),s.indexOf('private static IntPtr OnMouse'));
 assert.doesNotMatch(toggle,/\b(?:Send|SendInput|Key)\s*\(/);
 assert.match(read('src/UI/MainWindow.cs'),/if \(!HotkeyManager.GlobalKeyboardEnabled\) return/);
});
