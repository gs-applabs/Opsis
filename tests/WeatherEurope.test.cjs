'use strict';
const assert = require('node:assert/strict');
const engine = require('../src/Widgets/wallpaper/landmarks.js');
const greek = require('../src/Widgets/wallpaper/scenes/capitals.json');
const europe = require('../src/Widgets/wallpaper/scenes/europe.json');
const islands = require('../src/Widgets/wallpaper/scenes/islands.json');
const reference = require('../addons/opsis-100/authoring/europe-capitals.json');
const all = [...greek, ...islands, ...europe];
assert.equal(europe.length, 49);
assert.equal(new Set(all.map(c => c.id)).size, all.length);
engine.setCities(all);
for (const place of reference.scenes) {
    const athens = place.id === 'eu-athens';
    const id = athens ? 'parthenon' : place.id;
    assert.equal(engine.byId(id)?.id, id);
    assert.equal(engine.pickLandmark(place.lat, place.lon)?.id, id);
    assert.equal(engine.sceneOf(id).scene, athens ? 'photo' : 'city');
    if (!athens) {
        const city = engine.sceneOf(id).city;
        for (const key of ['name','nameEn','lat','lon','country']) assert.equal(city[key], place[key]);
        assert.ok(city.terrain && city.motif);
    }
}
assert.equal(engine.byId('eu-athens'), null);
console.log('PASS 50 Weather capitals with no add-on');
