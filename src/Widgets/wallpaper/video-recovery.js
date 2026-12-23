/* OPSIS video recovery controller. Browser media and bridge are injected for tests. */
(function (root, factory) {
    if (typeof module === 'object' && module.exports) module.exports = factory;
    else root.createOpsisVideoRecovery = factory;
})(globalThis, function createOpsisVideoRecovery({layers, allowed, getCurrent, getNext, show, fallback, timers = globalThis}) {
    const LOAD_MS = 5000, PLAY_MS = 5000, BRIDGE_MS = 5000, FADE_MS = 700;
    let active = 0, current = null, failed = false, failedUri = null, job = null, bridgePending = false, refreshRequested = false;
    const pauseLayer = v => { v.pause(); };
    function release(v) {
        v.pause(); v.classList.remove('active'); v.classList.add('videoHidden');
        if (v.getAttribute('src') !== null) { v.removeAttribute('src'); v.load(); }
    }
    function valid(j) { return job === j && !j.cancelled && allowed(); }
    function bounded(j, promise, ms, message) {
        return new Promise((resolve, reject) => {
            let done = false;
            const finish = (fn, value) => {
                if (done) return; done = true;
                timers.clearTimeout(timer); j.cancel.delete(cancel); fn(value);
            };
            const cancel = () => finish(reject, Error('cancelled'));
            const timer = timers.setTimeout(() => finish(reject, Error(message)), ms);
            j.cancel.add(cancel);
            Promise.resolve(promise).then(v => finish(resolve,v), e => finish(reject,e));
            if (!valid(j)) cancel();
        });
    }
    function cancelJob() {
        const j = job; job = null; refreshRequested = false;
        if (j) { j.cancelled = true; for (const cancel of [...j.cancel]) cancel(); }
    }
    function pause() {
        cancelJob(); layers.forEach(pauseLayer);
        release(layers[1-active]);
        if (!current) release(layers[active]);
    }
    function reset() {
        cancelJob(); current = null; failed = false; failedUri = null;
        layers.forEach(release); active = 0;
    }
    function fail(uri) {
        cancelJob(); current = null; failed = true; failedUri = uri || null;
        layers.forEach(release); fallback(failedUri);
    }
    async function readUri(j, next) {
        if (bridgePending) throw Error('previous bridge call pending');
        bridgePending = true;
        const request = Promise.resolve().then(() => {
            if (!valid(j)) throw Error('cancelled');
            return next ? getNext() : getCurrent();
        });
        const settled = () => {
            bridgePending = false;
            // A resume/selection refresh may have arrived after the old job was cancelled.
            // Consume it once after the bridge settles, never retry a failed URI on its own.
            if (!job && refreshRequested) {
                refreshRequested = false;
                if (allowed()) void run(false);
            }
        };
        request.then(settled, settled);
        return bounded(j,request,BRIDGE_MS,'bridge timeout');
    }
    async function load(j,v,uri) {
        let ready, error;
        const event = new Promise((resolve,reject) => {
            ready = () => resolve(); error = () => reject(Error('media load failed'));
            v.addEventListener('canplay',ready); v.addEventListener('error',error);
        });
        // Install timeout/rejection handlers before assigning src (events may be synchronous in tests).
        const wait = bounded(j,event,LOAD_MS,'media load timeout');
        try { try { v.src = uri; v.load(); } catch (_) { error(); } await wait; }
        finally { v.removeEventListener('canplay',ready); v.removeEventListener('error',error); }
    }
    async function play(j,v) {
        await bounded(j,Promise.resolve().then(() => {
            if (!valid(j)) throw Error('cancelled');
            return v.play();
        }),PLAY_MS,'media play timeout');
        if (v.error) throw Error('media error');
    }
    async function run(next, automatic = false) {
        if (!allowed() || job || bridgePending || (automatic && failed)) return false;
        const j = {cancelled:false,cancel:new Set(),endedLayer:null}; job = j;
        let uri = null;
        try {
            uri = await readUri(j,next);
            if (!valid(j)) return false;
            if (typeof uri !== 'string' || !uri) { fail(null); return false; }
            if (!next && failed && failedUri === uri) return false;
            const outgoing = layers[active];
            if (uri === current && outgoing.getAttribute('src') !== null && !outgoing.error) {
                if (next || outgoing.ended) {
                    j.endedLayer = null;
                    outgoing.currentTime = 0;
                }
                if (outgoing.paused || next) await play(j,outgoing);
                return valid(j);
            }
            const target = current ? 1-active : active;
            const incoming = layers[target];
            release(incoming); incoming.classList.remove('videoHidden');
            await load(j,incoming,uri);
            if (!valid(j)) return false;
            await play(j,incoming);
            if (!valid(j)) return false;
            show(); incoming.classList.add('active');
            if (incoming !== outgoing) outgoing.classList.remove('active');
            active = target; current = uri; failed = false; failedUri = null;
            if (incoming.ended) j.endedLayer = target;
            if (incoming !== outgoing) {
                // Keep one bounded fade; no stale timer can pause a newly reused layer.
                let timer;
                const fade = new Promise(resolve => { timer = timers.setTimeout(resolve,FADE_MS); });
                try { await bounded(j,fade,FADE_MS+1000,'fade timeout'); }
                finally { timers.clearTimeout(timer); }
                if (valid(j)) release(outgoing);
            }
            if (valid(j) && incoming.error) throw Error('media error after fade');
            return valid(j);
        } catch (e) {
            if (valid(j)) fail(uri || current);
            return false;
        } finally {
            if (job === j) {
                job = null;
                if (refreshRequested) {
                    refreshRequested = false;
                    if (allowed()) void run(false);
                } else if (allowed() && !failed && current && j.endedLayer === active && layers[active].ended) {
                    // A short incoming clip can end during the fade. Advance only after
                    // the current transition releases its outgoing layer.
                    void run(true,true);
                }
            }
        }
    }
    layers.forEach((v,i) => {
        v.addEventListener('ended', () => {
            if (i!==active || !current || !allowed()) return;
            if (job) job.endedLayer = i;
            else void run(true,true);
        });
        v.addEventListener('error', () => { if (i===active && current && !job && allowed()) fail(current); });
        v.addEventListener('play', () => { if (!allowed() || (!job && (i!==active || !current))) v.pause(); });
    });
    function refresh() {
        if ((job || bridgePending) && allowed()) { refreshRequested = true; return Promise.resolve(false); }
        return run(false);
    }
    return {refresh, advance:() => run(true), automaticAdvance:() => run(true,true), pause, reset,
        state:() => ({active,current,failed,busy:!!job,bridgePending})};
});
