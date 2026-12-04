'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const html = fs.readFileSync(require.resolve('../src/Widgets/wallpaper/index.html'),'utf8');
const script = html.match(/<script>([\s\S]*?)<\/script>/)[1];

test('R87 real host script parses and loads the recovery controller', () => {
    assert.doesNotThrow(() => new Function(script));
    assert.ok(html.includes('<script src="video-recovery.js"></script>'));
    assert.doesNotMatch(script,/activeVideo\(|nextVideo\(|currentVideoUri|crossfadeTo\(/);
});
test('R87 exact host integration callbacks retain bridge and mode contract', async () => {
    const glue = script.slice(script.indexOf('function ensureVideoRecovery()'),script.indexOf('\nlet audioPollPending = false;'));
    const f = new Function('window','cfg','videoLayers','bridge','reduceWallpaperMotion','stopWaves','hideMedia','setDeskVisible',
        'let videoRecovery=null,isPaused=false;\n'+glue+'\nreturn {ensureVideoRecovery,playCurrentVideo,advanceVideo,pause:v=>isPaused=v};');
    let captured,creates=0,refresh=0,advance=0,reads=0,nexts=0,hide=0,stop=0,desk=0,reduced=false;const failed=[];
    const cfg={mode:'Video'};
    const obj=f({createOpsisVideoRecovery:o=>{captured=o;creates++;return {refresh:()=>++refresh,advance:()=>++advance};}},cfg,[{},{}],
        ()=>({GetCurrentVideoUri:()=>{reads++;return 'file:///test.webm'},AdvanceVideo:()=>{nexts++;return 'file:///next.webm'},ReportTrialPlaybackFailure:uri=>failed.push(uri)}),
        ()=>reduced,()=>stop++,()=>hide++,v=>{if(v===false)desk++});
    assert.equal(await obj.playCurrentVideo(),1);assert.equal(await obj.advanceVideo(),1);
    assert.equal(creates,1);
    assert.equal(await captured.getCurrent(),'file:///test.webm');assert.equal(reads,1);
    assert.equal(await captured.getNext(),'file:///next.webm');assert.equal(nexts,1);
    assert.ok(captured.allowed());
    obj.pause(true);assert.ok(!captured.allowed());
    obj.pause(false);reduced=true;assert.ok(!captured.allowed());
    reduced=false;cfg.mode='Desktop';assert.ok(!captured.allowed());
    captured.show();captured.fallback();assert.deepEqual([hide,stop,desk],[2,2,2]);
    captured.fallback('file:///candidate.webm');assert.deepEqual(failed,['file:///candidate.webm']);
});
