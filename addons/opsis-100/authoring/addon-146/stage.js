// Stages the Wallpapers add-on 1.4.6 REVIEW payload: verified 1.4.5 base + owner-selected patches.
// Usage: node stage.js <workDir> <downloadsDir>   (workDir holds base/compact-validated-payload.zip)
'use strict';
const fs = require('fs'), path = require('path'), crypto = require('crypto');
const { execFileSync } = require('child_process');

const [work, downloads] = process.argv.slice(2).map(p => path.resolve(p));
const BASE_SHA = 'dd1f8d02f22487ceb0dfe032d64dede8439259f724efcf242eec3510626326d6';
const sha = file => crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
const ensure = (ok, message) => { if (!ok) throw new Error(message); };
const unzip = (zip, into) => { fs.mkdirSync(into, { recursive: true }); execFileSync('unzip', ['-q', '-o', zip, '-d', into]); };
const readJson = file => JSON.parse(fs.readFileSync(file, 'utf8').replace(/^﻿/, ''));

const baseZip = path.join(work, 'base', 'compact-validated-payload.zip');
ensure(sha(baseZip) === BASE_SHA, 'Unexpected 1.4.5 base');
const out = path.join(work, 'stage');
ensure(!fs.existsSync(out), 'Remove the old stage directory first: ' + out);
const tmp = path.join(work, 'stage-tmp');
fs.rmSync(tmp, { recursive: true, force: true });
unzip(baseZip, path.join(tmp, 'base'));
const payload = path.join(out, 'payload');
fs.mkdirSync(out, { recursive: true });
fs.renameSync(path.join(tmp, 'base', 'staged', 'payload'), payload);
fs.renameSync(path.join(tmp, 'base', 'preview'), path.join(out, 'preview'));
const inventory = readJson(path.join(tmp, 'base', 'staged', 'inventory.json'));
for (const f of inventory.files) ensure(sha(path.join(payload, f.path)) === f.sha256, 'Base file hash mismatch ' + f.path);
const themes = new Map(inventory.themes.map(t => [t.id, t.folder]));
const baseCount = themes.size;
const applied = [];

// The standard looping video page of the base add-on (it honours the host's pause call).
const videoPage = fs.readFileSync(path.join(payload, 'opsis-christmas-spectrum', 'index.html'), 'utf8');

function put(id, folder, files, patch, replaceFolder) {
    const dir = path.join(payload, folder);
    if (replaceFolder) fs.rmSync(dir, { recursive: true, force: true });
    fs.mkdirSync(dir, { recursive: true });
    for (const [name, source] of Object.entries(files)) fs.copyFileSync(source, path.join(dir, name));
    const manifest = readJson(path.join(dir, 'opsis-wallpaper.json'));
    ensure((manifest.WallpaperId || manifest.wallpaperId) === id, 'Manifest id mismatch in ' + folder);
    ensure(fs.existsSync(path.join(dir, 'index.html')), 'No index.html in ' + folder);
    ensure(!themes.has(id) || themes.get(id) === folder, 'Duplicate id ' + id);
    themes.set(id, folder);
    applied.push({ patch, id, folder, video: sha(path.join(dir, 'wallpaper.webm')) });
}
const writeTmp = (name, text) => { const file = path.join(tmp, name); fs.writeFileSync(file, text); return file; };
const standardPage = writeTmp('video-page.html', videoPage);

// 1. Curated four (Christmas V6, Inox Rails V4, Volos V7, Mechanical Time)
const curatedZip = path.join(downloads, 'OPSIS-1.4.6-Four-WebM-Upgrade-REVIEW.zip');
ensure(sha(curatedZip) === 'fccf31beaf07c8f961ca259df56744dc6e83f8e0bd827b899f4a2f77082cc519', 'Unexpected curated package');
unzip(curatedZip, path.join(tmp, 'curated'));
for (const id of ['opsis-christmas-spectrum', 'opsis-spectrum-inox-rails', 'opsis-volos-lantern-spectrum', 'opsis-cinematic-mechanical-time']) {
    const src = path.join(tmp, 'curated', 'media', id);
    const files = Object.fromEntries(fs.readdirSync(src).map(n => [n, path.join(src, n)]));
    put(id, themes.get(id) || id, files, 'curated-four');
}

// 2. Seasonal R5 (owner approved, docs/OPSIS-APPROVED-SEASONAL-R5.json)
const seasonalZip = path.join(downloads, 'OPSIS-Spectrum-Six-Seasonal-R5-REVIEW.zip');
ensure(sha(seasonalZip) === '34b22ab0417215b26d32986467f66bdb9ff13d63a9fb474d214d614432cd9b69', 'Unexpected seasonal R5 package');
unzip(seasonalZip, path.join(tmp, 'seasonal'));
for (const scene of ['autumn', 'carnival', 'easter', 'spring', 'summer', 'winter']) {
    const src = path.join(tmp, 'seasonal', 'wallpapers', scene);
    const id = readJson(path.join(src, 'opsis-wallpaper.json')).WallpaperId;
    put(id, id, { 'opsis-wallpaper.json': path.join(src, 'opsis-wallpaper.json'), 'poster.webp': path.join(src, 'poster.webp'),
        'wallpaper.webm': path.join(src, 'wallpaper.webm'), 'index.html': standardPage }, 'seasonal-r5');
}

// 3. Cinematic R9 REVIEW: ten legacy themes replaced by their video versions
const r9 = path.join(downloads, 'OPSIS-Cinematic-R9-Ten-Wallpapers-REVIEW');
const r9Folders = fs.readdirSync(r9).filter(n => /^OPSIS-Cinematic-R9-\d+-REVIEW$/.test(n));
ensure(r9Folders.length === 10, 'Expected ten R9 folders');
for (const name of r9Folders) {
    const src = path.join(r9, name);
    const id = readJson(path.join(src, 'opsis-wallpaper.json')).WallpaperId;
    ensure(themes.has(id), 'R9 theme not in base: ' + id);
    put(id, themes.get(id), Object.fromEntries(['index.html', 'opsis-wallpaper.json', 'poster.webp', 'wallpaper.webm']
        .map(n => [n, path.join(src, n)])), 'cinematic-r9-review', true);
}

// 4. Animated Rome and Cyberpunk review drafts, added as new themes
function addReview(id, name, category, video, poster, patch) {
    const manifest = writeTmp(id + '.json', JSON.stringify({ WallpaperId: id, Name: name, Author: 'OPSIS', Category: category,
        Collection: 'OPSIS REVIEW', Description: 'Review draft included on the owner\'s request.', Properties: [] }, null, 2));
    if (!poster) {
        poster = path.join(tmp, id + '-poster.webp');
        execFileSync('ffmpeg', ['-v', 'error', '-ss', '3', '-i', video, '-frames:v', '1', '-vf', 'scale=640:-2', '-y', poster]);
    }
    put(id, id, { 'opsis-wallpaper.json': manifest, 'poster.webp': poster, 'wallpaper.webm': video, 'index.html': standardPage }, patch);
}
addReview('opsis-review-ancient-rome-v15', 'Ancient Rome V15 REVIEW', 'Fantasy',
    path.join(downloads, 'AC03-Rome-V15-1080p60-30s.webm'), null, 'rome-v15-review');
unzip(path.join(downloads, 'OPSIS-Cyberpunk-07-SantoDomingo-P02-REVIEW.zip'), path.join(tmp, 'cyber'));
addReview('opsis-review-cyberpunk-07-santo-domingo', 'Cyberpunk 07 Santo Domingo P02 REVIEW', 'Cyberpunk',
    path.join(tmp, 'cyber', 'wallpaper.webm'), path.join(tmp, 'cyber', 'poster.webp'), 'cyberpunk-07-review');

// 5. Approved Weather 2026-12-08: apply every video whose exact bytes are present
const weather = readJson(path.join(__dirname, 'weather-approved-videos.json'));
const candidates = [];
(function walk(dir, depth) {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
        const p = path.join(dir, e.name);
        if (e.isDirectory() && depth < 3) walk(p, depth + 1);
        else if (/\.webm$/i.test(e.name)) candidates.push({ p, size: fs.statSync(p).size });
    }
})(downloads, 0);
const missingWeather = [];
for (const item of weather.items) {
    const hit = candidates.find(c => c.size === item.bytes && sha(c.p) === item.sha256);
    if (!hit) { missingWeather.push(item.id + ' ' + item.name + ' ' + item.revision); continue; }
    const folder = themes.get(item.id);
    const dir = path.join(payload, folder);
    const manifest = writeTmp(item.id + '.json', fs.readFileSync(path.join(dir, 'opsis-wallpaper.json'), 'utf8'));
    const poster = path.join(tmp, item.id + '-poster.webp');
    execFileSync('ffmpeg', ['-v', 'error', '-ss', '3', '-i', hit.p, '-frames:v', '1', '-vf', 'scale=640:-2', '-y', poster]);
    put(item.id, folder, { 'opsis-wallpaper.json': manifest, 'poster.webp': poster, 'wallpaper.webm': hit.p, 'index.html': standardPage },
        'weather-2026-12-08', true);
}

// Final inventory of what is actually staged
const files = [];
(function list(dir) {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
        const p = path.join(dir, e.name);
        if (e.isDirectory()) list(p);
        else files.push({ path: path.relative(payload, p).replace(/\\/g, '/'), bytes: fs.statSync(p).size, sha256: sha(p) });
    }
})(payload);
for (const [id, folder] of themes) ensure(fs.existsSync(path.join(payload, folder, 'opsis-wallpaper.json')), 'Missing theme ' + id);
const report = { version: '1.4.6', status: 'REVIEW', baseSha256: BASE_SHA, baseThemes: baseCount, themes: themes.size,
    files: files.length, europePreviewScenes: fs.readdirSync(path.join(out, 'preview'), { withFileTypes: true }).filter(e => e.isDirectory()).length,
    applied, missingWeather };
fs.writeFileSync(path.join(out, 'staging-report.json'), JSON.stringify(report, null, 2));
fs.rmSync(tmp, { recursive: true, force: true });
console.log(JSON.stringify({ themes: report.themes, files: report.files, preview: report.europePreviewScenes,
    applied: applied.length, missingWeather }, null, 1));
