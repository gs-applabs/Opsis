'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
// These tests verify integration wiring and release gate structure, NOT a Windows build.
test('#12 plugin permissions are declared, readable, and included in trust digest', () => {
  const declaration = read('src/Services/PluginCapabilityManifest.cs');
  assert.match(declaration, /opsis-permissions\.json/);
  assert.match(declaration, /property\.Name\.ToLowerInvariant\(\) switch/);
  for(const [input,canonical] of [['network','network'],['audio','audio'],['localfiles','local-files']])
    assert.ok(declaration.includes('"'+input+'" => "'+canonical+'"'), input);
  assert.match(declaration,/!seen\.Add\(key\)/);
  assert.match(declaration,/if \(property\.Value\.GetBoolean\(\)\) caps\.Add\(key\)/);
  assert.match(declaration, /not an OS sandbox/i);
  assert.match(read('src/Services/PluginTrust.cs'), /opsis-permissions\.json/);
  assert.match(read('src/UI/MainWindow.cs'), /RevokePluginTrust/);
});
test('#13 widget system data is SHA bound and opt-in, revocable', () => {
  const consent=read('src/Services/WidgetConsentStore.cs');
  assert.match(consent, /Fingerprint/);
  assert.match(consent, /SHA256/);
  assert.match(consent, /Allowed\(/);
  assert.match(consent, /Revoke\(/);
  assert.match(read('src/Widgets/WidgetSdkView.cs'), /opsis:request-system/);
  assert.match(read('src/Widgets/WidgetEngine.cs'), /WidgetConsentStore.Revoke/);
});
test('#32 and #33 panorama is opt-in and monitor pair plus bezel stay bounded', () => {
  const source=read('src/Widgets/WallpaperWindow.cs');
  for (const token of ['PanoramaInfo','PanoramaFirstMonitor','PanoramaSecondMonitor','PanoramaBezelGapPx'])
    assert.ok(source.includes(token), token);
  assert.match(source, /Math\.Clamp\(cfg\.PanoramaBezelGapPx, 0, 400\)/);
  assert.match(read('src/Widgets/wallpaper/index.html'), /cfg\.panorama/);
  assert.match(read('src/UI/MainWindow.WallpaperMedia.cs'), /Apply panorama/);
});
test('#44/#45 joined zones need adjacent edges and a user-controlled boundary', () => {
  const zones=read('src/Widgets/ZoneLayoutStore.cs');
  assert.match(zones,/TryJoinAdjacent/);
  assert.match(zones,/TryResizeSharedBorder/);
  assert.match(zones,/!double\.IsFinite\(delta\)/);
  const tile=read('src/Services/AutoTileService.cs');
  assert.match(tile,/TrySpanWindow/);
  assert.match(tile,/RestoreSpan/);
  // Span suppression is transient; do not re-enable a preference the user disabled.
  assert.match(tile,/ShouldApplyAutomatic\(AutomaticAllowed, SpanUndo\.Count\)/);
  assert.match(tile,/PruneExpiredSpans\(\);\s*if \(!ShouldApplyAutomatic/);
  const span = tile.slice(tile.indexOf('internal static bool TrySpanWindow'), tile.indexOf('internal static bool RestoreSpan'));
  assert.ok(span.length > 0);
  assert.match(span,/SpanUndo\[window\]/);
  assert.doesNotMatch(span,/AutoTileEnabled\s*=|\.Save\(|AppSettings\.Update\(/);
  assert.match(read('tests/Opsis.ExperienceSmoke/Program.cs'), /!AutoTileService\.ShouldApplyAutomatic\(true, 1\)/);
  assert.match(read('src/Widgets/ZoneLayoutEditorForm.cs'), /TryResizeSharedBorder/);
});
test('#78 microphone input is explicit and output loopback remains default', () => {
  const code=read('src/Services/SharedLoopbackCapture.cs');
  assert.match(code,/WasapiLoopbackCapture/);
  assert.match(code,/new WasapiCapture\(device\)/);
  assert.match(code,/SelectInput/);
  assert.match(code,/DataFlow\.Capture/);
  assert.match(read('src/Music/MusicOverlaySettings.cs'), /InputDeviceId/);
  assert.match(read('src/Music/MusicOverlayPage.cs'), /audioInput/);
});
test('#92 installer dependencies do not download automatically in silent none', () => {
  const code=read('installer/dependencies.iss');
  assert.match(code, /\{param:DEPS\|none\}/);
  assert.match(code, /procedure DepsInstallSelected/);
  assert.match(code, /function DepsDownloadSelected/);
  assert.match(read('tools/qa-r9-windows.ps1'), /\.NET 11 SDK/);
});
test('#93 forced classic menu avoids native DLL and defines all 5 verbs', () => {
  const build=read('installer/explorer/Build-Explorer.ps1');
  assert.match(build,/ForceClassicMenu/);
  const menu=read('src/Services/DesktopMenu.cs');
  for(const cmd of ['new-container','prev-wallpaper','next-wallpaper','toggle-wallpaper','stop-wallpaper'])
    assert.ok(menu.includes('("'+cmd+'"'),cmd);
  assert.match(read('tools/qa-r9-windows.ps1'), /classic-explorer-five-commands/);
});
test('#99 upgrade side by side and uninstall are explicit Windows QA gates',()=>{
  const qa=read('tools/qa-r9-windows.ps1');
  for(const x of ['PreviousInstaller','PreviousSha256','LegacyInstaller','LegacySha256','installer-install-upgrade-uninstall','side-by-side-legacy-folder-guard'])
    assert.ok(qa.includes(x),x);
  assert.match(qa,/NOT_VERIFIED/);
  const w=read('.github/workflows/r9-release-qa.yml');
  assert.match(w,/windows-2022/);
  assert.match(w,/windows-2025/);
  assert.match(w,/if: success\(\)/);
});

// Port of MIT-licensed OpsisMediaSuite/test/visualizer-recovery.test.js at 338c85f91229fc88d98f2dab071eccee2595b6d3.
const V=require('../src/Music/suite-visualizers.js');

function fakeGl(surface){
 const state={lost:false};
 const results={getParameter:name=>name==='MAX_VIEWPORT_DIMS'?[8192,8192]:8192,getShaderParameter:()=>true,getProgramParameter:()=>true,
  getError:()=>'NO_ERROR',checkFramebufferStatus:()=>'FRAMEBUFFER_COMPLETE',isContextLost:()=>state.lost,getExtension:()=>null};
 state.gl=new Proxy({},{get:(_,key)=>{
  if(key==='drawingBufferWidth')return surface.width;
  if(key==='drawingBufferHeight')return surface.height;
  if(/^[A-Z0-9_]+$/.test(key))return key;
  return results[key]||(()=>({}));
 }});
 return state;
}

test('a lost graphics context is rebuilt a bounded number of times',t=>{
 const contexts=[];
 const previousDocument=Object.getOwnPropertyDescriptor(globalThis,'document');
 globalThis.document={createElement:()=>{const surface={width:0,height:0};surface.getContext=()=>{contexts.push(fakeGl(surface));return contexts.at(-1).gl;};return surface;}};
 t.after(()=>{if(previousDocument)Object.defineProperty(globalThis,'document',previousDocument);else delete globalThis.document;});
 const renderer=V.create(),mode=V.cinematicModes[0];
 const ctx=new Proxy({},{get:(_,key)=>key==='getTransform'?undefined:/^create/.test(key)?()=>({addColorStop(){}}):()=>{},set:()=>true});
 const frame=()=>{renderer.draw(mode,ctx,640,360,new Uint8Array(1024),new Uint8Array(1024).fill(128));return renderer.status().backend;};
 assert.equal(frame(),'webgl2');
 for(let loss=1;loss<=3;loss++){
  contexts.at(-1).lost=true;
  assert.equal(frame(),'legacy-canvas');
  assert.equal(frame(),'webgl2','recovered after loss '+loss);
 }
 contexts.at(-1).lost=true;
 assert.equal(frame(),'legacy-canvas');
 assert.equal(frame(),'legacy-canvas','a GPU that keeps failing is left alone');
 assert.equal(contexts.length,4);
});

test('shared renderer catalog and host stereo integration remain compatible',()=> {
 const renderer=require('../src/Music/suite-visualizers.js');
 assert.equal(renderer.baselineModes.length,20);
 assert.equal(renderer.creativeAssets.length,10);
 assert.equal(renderer.modes.length,30);
 assert.equal(new Set(renderer.modes).size,30);
 const settings=read('src/Music/MusicOverlaySettings.cs');
 for(const mode of renderer.modes)assert.ok(settings.includes('"'+mode+'"'),mode);
 assert.match(read('src/Music/WallpaperMusicSurface.cs'),/draw: renderer\.drawRegion/);
 assert.match(read('src/Music/DesktopMusicController.cs'),/audible && settings\.Preset == VisualPreset\.StereoConstellation/);
 assert.match(read('src/Music/DesktopMusicController.cs'),/spectrum\.GetBands\(\s*requestStereo \? stereoLeft : null, requestStereo \? stereoRight : null, out stereo\)/);
 assert.match(read('src/Services/AudioSpectrumService.cs'),/_privateInput\.CopyLatest\(_samples, left, right!, out stereoReady\)\s*:\s*SharedLoopbackCapture\.CopyLatest/);
 assert.match(read('src/Services/AudioSpectrumService.cs'),/_privateInput\?\.CopyStereo\(left, right\) \?\? SharedLoopbackCapture\.CopyStereo/);
 const wall=read('src/Music/wallpaper-music.js');
 assert.match(wall,/if \(frame\.preview\) \{\s*\/\/ Explicit gallery preview/);
 assert.match(wall,/left\?\.length === 256 && right\?\.length === 256/);
});
