'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const html = fs.readFileSync(require.resolve('../src/Widgets/wallpaper/index.html'), 'utf8');
const script = html.match(/<script>([\s\S]*?)<\/script>/)[1];
function fixture() {
    const pending = new Map();
    let id = 0, now = 0;
    function schedule(fn) { pending.set(++id, fn); return id; }
    const clear = id => pending.delete(id);
    const element = { style: {}, classList: { toggle() {} }, getContext: () => ({ setTransform() {} }), addEventListener() {}, pause() {} };
    const context = vm.createContext({
        document: { getElementById: () => element, body: element }, OpsisStudioScenes: { has: () => false },
        performance: { now: () => now }, spend: ms => { now += ms; }, console, addEventListener() {},
        matchMedia: () => ({ matches: false, addEventListener() {} }),
        OpsisPointerMotion: require('../src/Widgets/wallpaper/pointer-motion.js'),
        setInterval: schedule, setTimeout: schedule, requestAnimationFrame: schedule,
        clearInterval: clear, clearTimeout: clear, cancelAnimationFrame: clear, innerWidth: 640, innerHeight: 480
    });
    context.window = context;
    const run = s => vm.runInContext(s, context);
    run(script.replace(/window\.motionDeskRefresh\(\);\s*$/, ''));
    return { run, pending, setNow: value => { now = value; } };
}
test('pausing cancels weather, audio, retry and frame callbacks; repeated resume is idempotent', () => {
    const { run, pending } = fixture();
    run("cfg.mode = 'Weather'; updateWeatherInfo = () => {}; startPolling(); weatherPollHandles.push(setTimeout(pollWeatherOnce, 10)); waveLoopHandle = requestAnimationFrame(waveLoop)");
    assert.equal(pending.size, 4);
    run('motionDeskSetPaused(true)');
    assert.equal(pending.size, 0);
    run('motionDeskSetPaused(false); motionDeskSetPaused(false)');
    assert.equal(pending.size, 3);
    run('motionDeskSetPaused(true)');
    assert.equal(pending.size, 0);
});
test('late weather response cannot update a paused scene or create retries', async () => {
    const { run, pending } = fixture();
    const refresh = run(`cfg.mode = 'Weather'; window.WeatherWallpaper = { setWeather() { throw Error('stale'); } };
      let finish, writes = 0; WeatherWallpaper.setWeather = () => writes++;
      bridge = () => ({ RequestWeatherRefresh() {}, GetWeatherJson: () => new Promise(r => finish = r) });
      refreshWeather()`);
    run('motionDeskSetPaused(true); finish(\'{"ok":true}\')');
    await refresh;
    assert.equal(run('writes'), 0);
    assert.equal(pending.size, 0);
});
test('slow frames lower automatic scale while a fixed profile retains its resolution', () => {
    for (const adaptive of [false, true]) {
        const { run, setNow } = fixture();
        run(`cfg.perf = {targetFps: 30, renderScale: 1, adaptive: ${adaptive}}; renderFrame = () => spend(32); resizeCanvas = () => {}`);
        for (let i = 1; i <= 360; i++) {
            setNow(i * 50 + 32);
            run(`waveLoop(${i * 50})`);
        }
        const stats = run('opsisFrameStats()');
        assert.equal(stats.samples, 300);
        assert.equal(stats.p99Ms, 50);
        assert.equal(stats.adaptiveScale, adaptive ? .5 : 1);
    }
});
test('settings bursts merge into one refresh and one trailing refresh while busy', async () => {
    const { run } = fixture();
    await run('refreshChain');
    const work = run('let calls = 0, finish; doRefresh = async () => { if (++calls === 1) await new Promise(r => finish = r) }; motionDeskRefresh(); motionDeskRefresh()');
    await Promise.resolve();
    run('motionDeskRefresh(); motionDeskRefresh(); finish()');
    await work;
    assert.equal(run('calls'), 2);
});

test('native wallpaper timers retain single-flight and generation checks (source regression)', () => {
    const host = fs.readFileSync(require.resolve('../src/Widgets/WallpaperWindow.cs'), 'utf8');
    assert.match(host, /if \(_attachInFlight\) return;\s*timer\.Stop\(\);/);
    assert.match(host, /if \(!CanAttach \|\| _attachInFlight\) return;/);
    assert.match(host, /ReferenceEquals\(_settleTimer, timer\)/);
    assert.match(host, /if \(_pointerBusy \|\| IsDisposed/);
    assert.match(host, /finally \{ _pointerBusy = false; \}/);
    assert.match(host, /if \(!ReferenceEquals\(_displayDebounce, ticket\)\) return;/);
});

test('DeskStrip layered repaint retires invalid surface; wallpaper audio reuses rounding buffer', () => {
    const dock = fs.readFileSync(require.resolve('../src/Widgets/DeskStripWindow.cs'), 'utf8');
    const host = fs.readFileSync(require.resolve('../src/Widgets/WallpaperWindow.cs'), 'utf8');
    assert.match(dock, /Width <= 0 \|\| Height <= 0\)\s*\{\s*_layeredDirty = false;\s*_layeredTimer.Stop\(\);/);
    assert.match(host, /readonly double\[\] _roundedAudioBands = new double\[24\]/);
    assert.match(host, /JsonSerializer.Serialize\(_roundedAudioBands\)/);
});

// Source-contract regression, not a native Windows runtime test.
test('wallpaper reactivation rebuilds disposed desktop-host windows', () => {
    const host = fs.readFileSync(require.resolve('../src/Widgets/WallpaperWindow.cs'), 'utf8');
    const activation = host.slice(host.indexOf('private void ActivateRequestedScene()'));
    assert.match(activation, /bool freshlyBuilt = _windows\.Count == 0 \|\| _windows\.Any\(w => w\.IsDisposed\);\s*if \(freshlyBuilt\)\s*\{/);
    assert.match(activation, /RebuildWindows\(\);/);
});


test('changing local wallpaper retires the old pointer and audio subscriptions before new requests', async () => {
    const { run } = fixture();
    run(`let subscriptions=[],finishOld;
        bridge=()=>({SetSubscription:(...args)=>{subscriptions.push(args);if(subscriptions.length===1)return new Promise(r=>finishOld=r);}});
        cfg.mode='Page';cfg.pageLocal=true;localFrameReady=true;
        queueLocalSubscription(true,true,true)`);
    // Let the first asynchronous host call become in-flight.
    for(let i=0;i<8;i++)await Promise.resolve();
    assert.equal(run('subscriptions.length'),1);
    const work=run(`resetSignatureFrame();
        localFrameReady=true;
        queueLocalSubscription(false,false,true);
        queueLocalSubscription(false,false,true)`);
    run('finishOld()');await work;
    assert.equal(run('JSON.stringify(subscriptions)'), '[[true,true,true],[false,false,false],[false,false,true]]');
});
test('late page properties cannot cross a local scene generation', async () => {
    const { run } = fixture();
    const work=run(`let finishProps,posted=[];
        cfg.mode='Page';cfg.pageLocal=true;cfg.pageUri='file:///old/index.html';localFrameReady=true;
        mediaFrame.contentWindow={postMessage:m=>posted.push(m)};
        bridge=()=>({GetPagePropertiesJson:()=>new Promise(r=>finishProps=r),SetSubscription:()=>{}});
        opsisSendProps()`);
    run(`resetSignatureFrame();cfg.pageUri='file:///new/index.html';localFrameReady=true;finishProps('{"old":1}')`);
    await work;
    assert.equal(run('posted.length'),0);
});
test('paused local frames cannot receive delayed pointer/audio/system samples', () => {
    const { run } = fixture();
    run(`let posted=[];cfg.mode='Page';cfg.pageLocal=true;localFrameReady=true;
        mediaFrame.contentWindow={postMessage:m=>posted.push(m)};
        isPaused=true;
        for(const type of ['pointer','system','audio','pause'])postToFrame({type})`);
    assert.equal(run('JSON.stringify(posted)'), '[{"type":"pause"}]');
});

test('first-frame notification retries a rejected asynchronous bridge', async () => {
    const { run } = fixture();
    await run("let readyCalls = 0; bridge = () => ({ NotifyReady: async () => { if (++readyCalls === 1) throw Error('temporary'); } }); signalReady()");
    assert.equal(run('readySent'), false);
    await run('signalReady()');
    assert.equal(run('readySent'), true);
    await run('signalReady()');
    assert.equal(run('readyCalls'), 2);
});
test('first-frame notification does not consume readiness without a bridge', async () => {
    const { run } = fixture();
    await run('bridge = () => null; signalReady()');
    assert.equal(run('readySent'), false);
});
test('native first-frame budget cannot force an unready renderer visible (source contract)', () => {
    const host = fs.readFileSync(require.resolve('../src/Widgets/WallpaperWindow.cs'), 'utf8');
    assert.match(host, /if \(!_contentReady\) return;\s*if \(_webView != null\) _webView.Visible = true;/);
    assert.match(host, /if \(_readyRetries >= 3\)/);
    assert.match(host, /generation == _navigationGeneration/);
    assert.match(host, /_windows.Any\(w => w.NeedsDesktopRebuild\)/);
});

test('video backdrop uses existing desktop settings and is isolated from other scene modes', () => {
    const { run } = fixture();
    run(`let videoActions = [];
        stopWaves = () => videoActions.push('stop');
        hideMedia = () => videoActions.push('hide');
        applyDesk = d => videoActions.push(d.uri || d.color);
        setDeskVisible = v => videoActions.push(v);
        cfg.mode = 'Video'; cfg.desk = {uri:'file:///desk.jpg',color:'#abcdef'};`);
    assert.equal(run('showVideoBackdrop()'), true);
    assert.equal(run('JSON.stringify(videoActions)'), '["stop","hide","file:///desk.jpg",true]');
    run("cfg.mode = 'Studio Tide'; videoActions.length = 0");
    assert.equal(run('showVideoBackdrop()'), false);
    assert.equal(run('videoActions.length'), 0);
    run("cfg.mode = 'Video'; cfg.desk = null");
    assert.equal(run('showVideoBackdrop()'), true);
    assert.equal(run('JSON.stringify(videoActions)'), '["stop","hide","#101418",true]');
});
test('video with reduced motion or pause still establishes a static backdrop', async () => {
    const { run } = fixture();
    run(`let backdropCalls=0, refreshCalls=0;
        cfg.mode='Video'; isPaused=true;
        showVideoBackdrop=()=>{backdropCalls++;return true;};
        ensureVideoRecovery=()=>({refresh:async()=>{refreshCalls++;return false;}});`);
    assert.equal(await run('playCurrentVideo()'), false);
    assert.equal(run('backdropCalls'), 1);
    assert.equal(run('refreshCalls'), 1);
    run("cfg.mode='Studio Tide'");
    assert.equal(await run('playCurrentVideo()'), false);
    assert.equal(run('backdropCalls'), 1);
    assert.equal(run('refreshCalls'), 1);
});

test('image decode rejects failed or missing pixels and cancels its timeout', async () => {
    const { run, pending } = fixture();
    await run("mediaImg.decode=()=>Promise.reject(Error('broken')); decodeMediaImage()");
    assert.equal(pending.size,0);
    run("mediaImg.decode=()=>Promise.resolve(); mediaImg.naturalWidth=0; mediaImg.naturalHeight=0");
    assert.equal(await run('decodeMediaImage()'),false);
    run("mediaImg.naturalWidth=100; mediaImg.naturalHeight=50");
    assert.equal(await run('decodeMediaImage()'),true);
    assert.equal(pending.size,0);
});
test('image decode timeout and cancellation do not leave a timer or admit late pixels', async () => {
    const { run, pending } = fixture();
    let work=run("mediaImg.decode=()=>new Promise(()=>{}); decodeMediaImage()");
    assert.equal(pending.size,1);
    [...pending.values()][0]();
    assert.equal(await work,false);
    assert.equal(pending.size,0);
    work=run("let finishImage; mediaImg.decode=()=>new Promise(r=>finishImage=r); decodeMediaImage()");
    await Promise.resolve();
    run('cancelPendingMediaImage()');
    assert.equal(await work,false);
    assert.equal(pending.size,0);
    run('finishImage()');
});
test('failed canvas first frame cannot send readiness', async () => {
    const { run, pending } = fixture();
    assert.equal(await run("cfg.mode='Waves'; renderFrame=()=>{throw Error('fixture')}; prepareFirstFrame()"),false);
    assert.equal(pending.size,0);
});

test('canvas rendering failure is bounded and retains fallback rather than spinning', () => {
    const { run, pending } = fixture();
    run("cfg.mode='Waves'; bridge=()=>null; renderFrame=()=>{throw Error('fixture')}; applyDesk=()=>{}; setDeskVisible=()=>{}");
    for(let i=1;i<=4;i++) {
        pending.clear();
        run('waveLoop(1000)');
        assert.equal(run('consecutiveFrameFailures'),i);
        assert.equal(run('canvasFallbackActive'),true);
        assert.equal(pending.size,i<=3?1:0);
    }
    run('renderFrame=()=>{}; waveLoop(2000)');
    assert.equal(run('consecutiveFrameFailures'),0);
    assert.equal(run('canvasFallbackActive'),false);
});
test('late native desktop read cannot replace recovered canvas or other scene', async () => {
    const { run } = fixture();
    const work=run(`let finishDesk, fallbackWrites=0;
        bridge=()=>({GetDesktopWallpaperJson:()=>new Promise(r=>finishDesk=r)});
        canvasFallbackActive=true; applyDesk=()=>fallbackWrites++;
        readCanvasFallback(canvasRecoveryEpoch)`);
    run('restoreCanvasAfterFrame(); finishDesk(\'{"color":"#fff"}\')');
    await work;
    assert.equal(run('fallbackWrites'),0);
});


test('equivalent host performance profiles retain per-monitor adaptive history', () => {
    const { run } = fixture();
    run(`applyReducedMotion = () => {}; resizeCanvas = () => {}; sendSignaturePolicy = () => {};
        cfg.perf = { targetFps: 30, renderScale: 1, adaptive: true };
        adaptiveScale = .625; frameCount = 42; frameIndex = 42; slowMs = 1200; fastMs = 0;
        opsisSetPerf({ adaptive: true, renderScale: 1, targetFps: 30 });`);
    assert.equal(run('adaptiveScale'), .625);
    assert.equal(run('frameCount'), 42);
    assert.equal(run('slowMs'), 1200);
    run('opsisSetPerf({ targetFps: 60, renderScale: 1, adaptive: true })');
    assert.equal(run('adaptiveScale'), 1);
    assert.equal(run('frameCount'), 0);
    assert.equal(run('slowMs'), 0);
    run(`adaptiveScale = .75; frameCount = 20;
        opsisSetPerf({ targetFps: 60, renderScale: 1, adaptive: false });`);
    assert.equal(run('adaptiveScale'), 1);
    assert.equal(run('frameCount'), 0);
});
