'use strict';
// Hosted disposable Windows CI only. No production provider or synthetic SMTC session.
const fs = require('node:fs');
const path = require('node:path');
const { fileURLToPath } = require('node:url');
const { execFile } = require('node:child_process');
const { promisify } = require('node:util');
const exec = promisify(execFile);
const [root, wave, portText, output] = process.argv.slice(2);
const port = Number(portText), marker = path.basename(wave, '.wav');
if (process.platform !== 'win32' || process.env.GITHUB_ACTIONS !== 'true' ||
    process.env.RUNNER_ENVIRONMENT !== 'github-hosted' ||
    !Number.isInteger(port) || port < 1024 || port > 65535 ||
    !/^OPSIS-SMTC-[a-f0-9]{32}$/i.test(marker)) throw Error('Not an isolated CI media fixture');
const target = path.join(root, 'renderer', 'index.html').toLowerCase();
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
const report = { schema: 1, passed: false, marker, snapshots: [], errors: [], retriedShellOpen: false, clickedPlay: false };
let socket, seq = 0, pending = new Map();
function call(method, params = {}) {
    return new Promise((resolve, reject) => {
        const id = ++seq;
        const timer = setTimeout(() => { pending.delete(id); reject(Error(method + ' timeout')); }, 4000);
        pending.set(id, { resolve, reject, timer });
        socket.send(JSON.stringify({ id, method, params }));
    });
}
async function connect() {
    const until = Date.now() + 20000;
    while (Date.now() < until) {
        try {
            const response = await fetch('http://127.0.0.1:' + port + '/json/list', { signal: AbortSignal.timeout(1000) });
            const pages = await response.json();
            const p = pages.find(x => {
                try { return x.type === 'page' && fileURLToPath(x.url).toLowerCase() === target; } catch { return false; }
            });
            if (p) {
                const ws = new URL(p.webSocketDebuggerUrl);
                if (ws.protocol !== 'ws:' || ws.hostname !== '127.0.0.1' || Number(ws.port) !== port) throw Error('Non-loopback debugging target');
                socket = new WebSocket(ws);
                await new Promise((resolve, reject) => {
                    const timer = setTimeout(() => reject(Error('WebSocket open timeout')), 3000);
                    socket.addEventListener('open', () => { clearTimeout(timer); resolve(); }, { once: true });
                    socket.addEventListener('error', () => { clearTimeout(timer); reject(Error('WebSocket error')); }, { once: true });
                });
                socket.addEventListener('message', event => {
                    const m = JSON.parse(event.data);
                    if (m.id && pending.has(m.id)) {
                        const p = pending.get(m.id); pending.delete(m.id); clearTimeout(p.timer);
                        if (m.error) p.reject(Error(m.error.message)); else p.resolve(m.result);
                    }
                    if (m.method === 'Runtime.exceptionThrown' && report.errors.length < 20) {
                        report.errors.push(String(m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text).slice(0, 1000));
                    }
                });
                await call('Runtime.enable');
                return;
            }
        } catch (e) {
            if (socket) { try { socket.close(); } catch {} socket = null; }
            report.lastConnectError = String(e.message).slice(0, 300);
        }
        await sleep(350);
    }
    throw Error('Actual Media Suite renderer not ready');
}
const expression = '(' + function () {
    if (typeof engine === 'undefined' || typeof playlist === 'undefined' ||
        typeof currentTrackIndex === 'undefined' || !document.getElementById('btnPlay')) return { ready: false };
    const el = engine.activeEl, item = playlist[currentTrackIndex], button = document.getElementById('btnPlay');
    const rect = button.getBoundingClientRect();
    const session = navigator.mediaSession;
    return {
        ready: document.readyState === 'complete', count: playlist.length, index: currentTrackIndex,
        names: playlist.slice(0, 5).map(x => String(x.name || '').slice(0, 200)),
        title: String(item?.name || '').slice(0, 200),
        paused: el.paused, ended: el.ended, position: el.currentTime, duration: Number.isFinite(el.duration) ? el.duration : null,
        mediaError: el.error ? { code: el.error.code, message: el.error.message } : null,
        contextState: engine.ctx?.state || null, pending: Boolean(engine.pendingTransition),
        sessionTitle: session?.metadata?.title || '', sessionState: session?.playbackState || null,
        button: rect.width && rect.height ? { x: rect.x + rect.width / 2, y: rect.y + rect.height / 2 } : null
    };
}.toString() + ')()';
async function sample() {
    const result = await call('Runtime.evaluate', { expression, returnByValue: true });
    if (result.exceptionDetails) throw Error('Renderer snapshot exception: ' + result.exceptionDetails.text);
    const row = result.result.value;
    report.snapshots.push(row);
    if (report.snapshots.length > 100) report.snapshots.shift();
    return row;
}
const matches = v => v === marker || v === marker + '.wav';
async function main() {
    await connect();
    let row, until = Date.now() + 12000;
    do { row = await sample(); if (row.ready) break; await sleep(300); } while (Date.now() < until);
    if (!row?.ready) throw Error('Player renderer did not complete startup');
    // Real shell-open path after renderer readiness, only if initial open was lost.
    if (!row.names.some(matches)) {
        report.retriedShellOpen = true;
        await exec(process.execPath, [path.join(root, 'node_modules', 'electron', 'cli.js'), '.', wave], { cwd: root, timeout: 10000, windowsHide: true });
    }
    until = Date.now() + 16000;
    let prior = null, quiet = 0;
    while (Date.now() < until) {
        row = await sample();
        if (matches(row.title) && matches(row.sessionTitle) && row.sessionState === 'playing' &&
            !row.paused && row.contextState === 'running' && prior !== null && row.position > prior + .15) {
            report.passed = true;
            return;
        }
        prior = matches(row.title) && !row.paused ? row.position : null;
        quiet = row.paused && !row.pending && row.names.some(matches) ? quiet + 1 : 0;
        if (quiet >= 3 && !report.clickedPlay && row.button) {
            report.clickedPlay = true;
            const { x, y } = row.button;
            await call('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 });
            await call('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 });
        }
        await sleep(350);
    }
    throw Error('Actual audio did not advance with matching renderer MediaSession metadata');
}
main().catch(e => { report.failure = String(e.stack || e); process.exitCode = 1; }).finally(() => {
    if (socket) socket.close();
    for (const p of pending.values()) clearTimeout(p.timer);
    pending.clear();
    fs.writeFileSync(output, JSON.stringify(report, null, 2));
    console.log(JSON.stringify({ passed: report.passed, retriedShellOpen: report.retriedShellOpen, clickedPlay: report.clickedPlay,
        last: report.snapshots.at(-1), errors: report.errors, failure: report.failure }));
});
