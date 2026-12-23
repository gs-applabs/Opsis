'use strict';
const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const {create}=require('../src/Widgets/wallpaper/pointer-motion.js');
test('mouse moves scene gradually, with independent X and Y coordinates',()=>{
 const p=create();p.sample({overDesktop:true,x:1,y:0});
 const first=p.step(.016,50);assert.ok(first.x>.5&&first.x<1);assert.ok(first.y<.5&&first.y>0);
 for(let i=0;i<60;i++)p.step(.016,50);
 const end=p.step(.016,50);assert.ok(end.x>.99&&end.y<.01&&end.weight>.49&&end.weight<=.5);
});
test('leaving desktop smoothly recenters and releases optical influence',()=>{
 const p=create();p.sample({overDesktop:true,x:.9,y:.1});p.step(.1,100);
 p.sample({overDesktop:false,x:0,y:0});for(let i=0;i<120;i++)p.step(.1,100);
 assert.deepEqual(p.step(.1,100),{x:.5,y:.5,weight:0});
});
test('invalid input, disabled strength, and pause reset are neutral',()=>{
 const p=create();p.sample({overDesktop:true,x:NaN,y:1});assert.deepEqual(p.step(.1,100),{x:.5,y:.5,weight:0});
 p.sample({overDesktop:true,x:2,y:-1});const bounded=p.step(.1,100);assert.ok(bounded.x<=1&&bounded.y>=0);
 assert.deepEqual(p.step(.1,0),{x:.5,y:.5,weight:0});
 p.sample({overDesktop:true,x:1,y:0});p.reset();assert.deepEqual(p.step(.1,100),{x:.5,y:.5,weight:0});
});
test('monitor instances do not share pointer state',()=>{
 const a=create(),b=create();a.sample({overDesktop:true,x:1,y:1});a.step(.1,100);
 assert.deepEqual(b.step(.1,100),{x:.5,y:.5,weight:0});
});
test('native built-in routing stays separate from local iframe API (source contract)',()=>{
 const host=fs.readFileSync(require.resolve('../src/Widgets/WallpaperWindow.cs'),'utf8');
 const html=fs.readFileSync(require.resolve('../src/Widgets/wallpaper/index.html'),'utf8');
 assert.match(host,/WantsStudioPointer && !_bridge.ApiActive/);
 assert.match(host,/overDesktop && local \?/);
 assert.match(host,/studio \? "studio-pointer" : "pointer"/);
 assert.match(html,/msg\?\.type === 'studio-pointer'/);
 assert.match(html,/studioPointerAllowed\(\) \? cfg.studioPointerStrength : 0/);
});

test('three authored scenes use independent depth and local response instead of generic warp',()=>{
 const {fragment}=require('../src/Widgets/wallpaper/studio-scenes.js');
 for(const id of ['Studio Canyon','Studio Snowfall','Studio Fireflies']){
  const source=fragment(id);assert.match(source,/float weight=0\./);
  if(id==='Studio Canyon')assert.match(source,/cameraShift=pointerDepth\(\.95\)/);
  else assert.match(source,/pointerDepth\(\.20\+\.1[78]\*k\)/);
 }
 assert.match(fragment('Studio Canyon'),/float wake=pointerMotion.z/);
 assert.match(fragment('Studio Snowfall'),/float breeze=pointerMotion.z/);
 assert.match(fragment('Studio Fireflies'),/center\+=attract\*/);
 assert.match(fragment('Studio Prism'),/float weight=pointerMotion.z/);
});


test('Aurora, Dunes and Tide retain stationary sky with local terrain or water interaction',()=>{
 const {fragment}=require('../src/Widgets/wallpaper/studio-scenes.js');
 for(const id of ['Studio Aurora','Studio Dunes','Studio Tide'])assert.match(fragment(id),/float weight=0\./);
 assert.match(fragment('Studio Aurora'),/terrainX=x\+pointerDepth\(\.14\+\.24\*k\)\.x/);
 assert.match(fragment('Studio Aurora'),/lakeWake=pointerMotion\.z/);
 assert.match(fragment('Studio Dunes'),/pointerDepth\(\.18\+\.22\*k\)/);
 assert.match(fragment('Studio Dunes'),/sandWake=pointerMotion\.z/);
 assert.match(fragment('Studio Tide'),/horizon-pointerMotion\.y/);
});

test('P98 Canyon and Firefly retain original IDs, depth, and authored material layers',()=>{
 const {fragment,ids}=require('../src/Widgets/wallpaper/studio-scenes.js');
 assert.equal(ids.length,30);
 const canyon=fragment('Studio Canyon'),firefly=fragment('Studio Fireflies');
 for(const s of [canyon,firefly]){
  assert.match(s,/float weight=0\./);
  assert.match(s,/2\.\*PI\*mod\(t,30\.\)\/30\./);
 }
 for(const term of ['canyonSpur','bedding','lamina','fissure','reflectionHit','brokenFoam'])assert.ok(canyon.includes(term),term);
 for(const term of ['hollowTrunk','hollowGrass','moonMist','floorColor','pulse','pause','lantern'])assert.ok(firefly.includes(term),term);
 assert.match(canyon,/float wake=pointerMotion.z/);
 assert.match(firefly,/center\+=attract\*/);
});

test('P99 Winter Pines and Caldera preserve depth and add actual scene materials',()=>{
 const {fragment,ids}=require('../src/Widgets/wallpaper/studio-scenes.js');
 assert.equal(ids.length,30);
 const snow=fragment('Studio Snowfall'),caldera=fragment('Studio Caldera');
 for(const term of ['gullies','snowCap','snowLight','snowbank','flakePos'])assert.ok(snow.includes(term),term);
 for(const term of ['pumice','fissure','plaster','islandMask','trail'])assert.ok(caldera.includes(term),term);
 assert.match(snow,/float breeze=pointerMotion.z/);
 assert.match(caldera,/float weight=0\./);
 assert.match(caldera,/horizon-pointerMotion.y/);
});

test('Canyon and Firefly near geometry use stable seeds, local wind and occlusion without photo plates',()=>{
 const {fragment,ids,plate}=require('../src/Widgets/wallpaper/studio-scenes.js');
 assert.equal(ids.length,30);
 assert.equal(plate('Studio Canyon'),undefined);
 assert.equal(plate('Studio Fireflies'),undefined);
 const canyon=fragment('Studio Canyon'),firefly=fragment('Studio Fireflies');
 for(const term of ['canyonDistance','canyonTrace','canyonNormal','canyonShadow','canyonFloor','pointerDepth(.95)','reflectionHit'])assert.ok(canyon.includes(term),term);
 for(const term of ['hollowOldTree','hollowFern','rootFlare','treeOcclusion','fernCell','float visibility=1.-treeOcclusion'])assert.ok(firefly.includes(term),term);
 assert.match(canyon,/for\(int i=0;i<160;i\+\+\)/);
 assert.match(canyon,/reflect\(rd,n\)/);
 assert.match(firefly,/float fernSeed=hash\(vec2\(fernCell,91\.\)\)/);
});

test('reviewed forest overlaps adjacent tree crowns and preserves a perspective clearing',()=>{
 const {fragment}=require('../src/Widgets/wallpaper/studio-scenes.js');
 const s=fragment('Studio Fireflies');
 assert.match(s,/for\(int j=-1;j<=1;j\+\+\)/);
 for(const term of ['rootGround','pathWidth','pathZ','pathGrain','clearingLight'])assert.ok(s.includes(term),term);
});
