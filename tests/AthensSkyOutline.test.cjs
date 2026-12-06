const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const source = fs.readFileSync(path.join(__dirname, '../src/Widgets/wallpaper/ancient-athens.js'), 'utf8');

test('Ancient Athens ships a measured sky outline and hands it to the detector', () => {
    const match = /const SKY_OUTLINE = \{ width: 512, height: 286, rows: \[([\d,]+)\] \};/.exec(source);
    assert.ok(match, 'SKY_OUTLINE is declared');
    const rows = match[1].split(',').map(Number);
    assert.equal(rows.length, 512);
    assert.ok(rows.every(n => Number.isInteger(n) && n >= 40 && n <= 90), 'every column stops at the horizon band of the 286-row canvas');
    assert.match(source, /OpsisSkyMask\.detect\(reference, reference\.src, SKY_OUTLINE\)/);
});

test('the night Acropolis patch stays inside the plateau, not the sky above the Parthenon', () => {
    const block = /const silhouette = \[([\s\S]*?)\];/.exec(source)[1];
    const points = [...block.matchAll(/\[\s*(\.\d+)\s*,\s*(\.\d+)\s*\]/g)].map(m => [Number(m[1]), Number(m[2])]);
    assert.ok(points.length >= 20);
    assert.ok(Math.min(...points.map(p => p[1])) >= .25, 'no point above the Parthenon apex');
});
