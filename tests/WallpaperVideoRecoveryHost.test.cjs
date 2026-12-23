'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const html = fs.readFileSync(require.resolve('../src/Widgets/wallpaper/index.html'),'utf8');
const script = html.match(/<script>([\s\S]*?)<\/script>/)[1];
test('video recovery is wired without replacing the current wallpaper scene policy', () => {
    assert.doesNotThrow(() => new Function(script));
    assert.ok(html.includes('<script src="video-recovery.js"></script>'));
    assert.doesNotMatch(script,/activeVideo\(|nextVideo\(|currentVideoUri|crossfadeTo\(/);
    assert.match(script,/allowed: \(\) => \(cfg.mode === 'Video' && !isPaused && !reduceWallpaperMotion\(\)\) \|\| studioMotionAllowed\(\)/);
    assert.match(script,/GetCurrentVideoUri\(\)/);
    assert.match(script,/AdvanceVideo\(\)/);
    assert.match(script,/ensureVideoRecovery\(\)\.automaticAdvance\(\)/);
    assert.match(script,/previousMode === 'Video' && cfg.mode !== 'Video'\) videoRecovery\?\.reset\(\)/);
    assert.match(script,/videoRecovery\?\.pause\(\)/);
    assert.match(script,/function startDesktop\(\) \{\s*videoRecovery\?\.reset\(\)/);
    assert.match(script,/function startWaves\(\)[\s\S]*?if \(!studioMotionAllowed\(\)\) \{[\s\S]*?videoRecovery\?\.reset\(\)/);
    assert.match(script,/function startMedia\(\) \{\s*videoRecovery\?\.reset\(\)/);
    assert.match(script,/applyAudioConfig\(\)/);
});

test('hybrid Tide retains one decoder owner, fixed native source and separate texture contribution',()=>{
 const host=fs.readFileSync(require.resolve('../src/Widgets/WallpaperWindow.cs'),'utf8');
 const renderer=fs.readFileSync(require.resolve('../src/Widgets/wallpaper/studio-scenes.js'),'utf8');
 assert.equal((script.match(/window\.createOpsisVideoRecovery\(/g)||[]).length,1);
 assert.match(host,/"gallery", "motion", "tide\.webm"/);
 assert.match(host,/mode != "Studio Tide"/);
 assert.match(script,/v\.loop = true; v\.muted = true/);
 assert.match(script,/studioMotionAdmitted && !studioMotionAllowed\(\)/);
 assert.match(renderer,/id === 'Studio Tide' && bindMotionPlate\(video\)/);
 assert.match(renderer,/video\.videoWidth\*video\.videoHeight <= 8294400/);
});

test('hybrid fallback does not repeatedly reset an already retired decoder',()=>{
 assert.match(script,/const recovery = videoRecovery\?\.state\(\);\s*if \(recovery\?\.current \|\| recovery\?\.busy\) videoRecovery\.reset\(\)/);
});

test('static desktop backdrop sits behind both video layers, including during fade', () => {
    assert.ok(html.indexOf('<div id="desk"></div>') < html.indexOf('<video id="videoA"'));
    assert.ok(html.indexOf('<div id="desk"></div>') < html.indexOf('<video id="videoB"'));
    assert.match(script, /fallback: \(\) => \{ if \(cfg.mode === 'Video'\) showVideoBackdrop\(\); \}/);
    assert.match(script, /show: \(\) => \{ if \(cfg.mode !== 'Video'\) return; showVideoBackdrop\(\); applyAudioConfig\(\); \}/);
    const nativeHost=fs.readFileSync(require.resolve('../src/Widgets/WallpaperWindow.cs'),'utf8');
    assert.match(nativeHost,/desk = effectiveMode is "Desktop" or "Video" or "Image" or "Page" \? DeskInfo\(\) : null/);
});

test('image and page backdrop remains behind the media, and stale image decode cannot reveal',()=>{
    assert.ok(html.indexOf('<div id="desk"></div>')<html.indexOf('<img id="mediaImg"'));
    assert.ok(html.indexOf('<div id="desk"></div>')<html.indexOf('<iframe id="mediaFrame"'));
    assert.match(script,/const decoded = await decodeMediaImage\(\);\s*if \(generation !== mediaGeneration \|\| cfg.mode !== 'Image' \|\| cfg.imageUri !== src\) return;/);
    assert.match(script,/if \(!decoded\) \{\s*mediaImg.removeAttribute\('src'\);\s*mediaSrc = '';/);
    assert.match(script,/if \(!readySent && await prepareFirstFrame\(\)\) await signalReady\(\)/);
});
