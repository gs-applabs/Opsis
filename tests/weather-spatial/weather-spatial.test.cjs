// Node built-in test runner; DOM and GPU context are simulated safely.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const src = fs.readFileSync(path.join(__dirname,'../../src/Widgets/wallpaper/weather-spatial.js'),'utf8');

test('Off and 2.5D modes never request a GPU context', () => {
  let createCount = 0;
  const el = { style:{}, setAttribute(){}, remove() {} };
  const waves = { parentNode:{ insertBefore(){createCount++;} }, nextSibling:null };
  const sandbox = {window:{},document:{
    getElementById(){return waves;},
    createElement(){return el;}
  },Math,Float32Array};
  vm.runInNewContext(src,sandbox);
  const spatial=sandbox.window.OpsisWeatherSpatial;
  spatial.setMode('Off'); spatial.update(.016,{rain:1,snow:0,seconds:2},'High',false);
  spatial.setMode('2.5D'); spatial.update(.016,{rain:1,snow:0,seconds:2},'High',false);
  assert.equal(createCount,0);
  assert.equal(spatial.mode(),'2.5D');
});

test('GPU unavailable safely falls back without creating an active overlay', () => {
  const el = {style:{},setAttribute(){},remove(){this.removed=true;},getContext(){return null;}};
  const waves = { parentNode:{ insertBefore(){ } }, nextSibling:null };
  const sandbox={window:{innerWidth:1920,innerHeight:1080},document:{
    getElementById(){return waves;},createElement(){return el;}
  },Math,Float32Array};
  vm.runInNewContext(src,sandbox);
  const spatial=sandbox.window.OpsisWeatherSpatial;
  spatial.setMode('3D');
  assert.doesNotThrow(()=>spatial.update(.016,{rain:1,snow:0,seconds:2},'Balanced',false));
  assert.equal(spatial.supported(),false);
  assert.equal(el.removed,true);
  spatial.dispose();
  assert.equal(spatial.supported(),true);
});

test('reduced motion and low-power profiles skip GPU allocation', () => {
  let created=0;
  const sandbox={window:{},document:{createElement(){created++;return {};},getElementById(){return {};}},Math,Float32Array};
  vm.runInNewContext(src,sandbox);
  const spatial=sandbox.window.OpsisWeatherSpatial;
  spatial.setMode('3D');
  spatial.update(.016,{rain:1},'High',true);
  spatial.update(.016,{rain:1},'Low Power',false);
  spatial.update(.016,{rain:1},'Battery',false);
  assert.equal(created,0);
});

test('both quality tiers build complete finite triangles for every Greek scene and manual landmark', () => {
  const folder=path.join(__dirname,'../../src/Widgets/wallpaper');
  const context={window:{}};
  vm.runInNewContext(fs.readFileSync(path.join(folder,'weather-landscape.js'),'utf8'),context);
  const {build}=context.window.OpsisWeatherLandscape;
  const cities=['capitals','islands'].flatMap(name=>JSON.parse(fs.readFileSync(path.join(folder,'scenes',name+'.json'))));
  const manual=['rioantirrio','patras-lighthouse','nafplio-bourtzi','mountain-lake'];
  for (const city of [...cities,...manual.map(id=>({id}))]) {
    const balanced=build(city.id,city,false), high=build(city.id,city,true);
    assert.ok(balanced.length>0 && high.length>balanced.length,city.id);
    for(const data of [balanced,high]) {
      assert.equal(data.length%18,0,city.id);
      assert.ok(data.every(Number.isFinite),city.id);
    }
  }
});

test('photo grade SDR tone mapping is bounded and monotonic', () => {
  const sandbox={window:{}};
  vm.runInNewContext(fs.readFileSync(path.join(__dirname,'../../src/Widgets/wallpaper/weather-atmosphere.js'),'utf8'),sandbox);
  const a=sandbox.window.OpsisWeatherAtmosphere;
  assert.equal(a.toneMap(0),0); assert.equal(a.toneMap(1),1);
  let previous=0;
  for(let n=0;n<=100;n++){const mapped=a.toneMap(n/100); assert.ok(mapped>=previous && mapped<=1); previous=mapped;}
  assert.ok(a.photoGrade(.8,0,{storm:0,rain:0,fog:0}).exposure > a.photoGrade(.1,0,{storm:0,rain:0,fog:0}).exposure);
});


test('native photo cities use a safe procedural fallback while the WebP loads', () => {
  const sandbox={window:{}};
  vm.runInNewContext(fs.readFileSync(path.join(__dirname,'../../src/Widgets/wallpaper/city-landscape.js'),'utf8'),sandbox);
  const noop=()=>{};
  const gradient={addColorStop:noop};
  const g=new Proxy({}, {get:(target,key)=>target[key]??(key==='createLinearGradient'?()=>gradient:noop),set:(target,key,value)=>(target[key]=value,true)});
  const pal={amb:.8,fog:0,haze:[120,140,160],hor:[150,160,170]};
  for(const terrain of ['city','plain','unknown']) assert.doesNotThrow(()=>sandbox.window.OpsisCityLandscape.draw(g,{id:'eu-test-'+terrain,terrain,motif:'photo'},960,250,pal));
});

 
// Exercise the exact shipping upload helper with a deterministic GL/staging double.
// The existing real WebView smoke still requires WebGL and pixel differences.
function signatureUploadFixture(errors,limit=4096){
  const source=fs.readFileSync(path.join(__dirname,'../../wallpapers/samples/opsis-glass-signature/signature.js'),'utf8');
  const start=source.indexOf(' function uploadSignatureTexture(');
  const end=source.indexOf(' function initGPU(){',start);
  assert.ok(start>=0&&end>start);
  const calls=[], pixels=new Uint8ClampedArray(16);
  const ctx={translate:(...a)=>calls.push(['translate',...a]),scale:(...a)=>calls.push(['scale',...a]),drawImage:(...a)=>calls.push(['draw',...a]),getImageData:(...a)=>{calls.push(['read',...a]);return {data:pixels};}};
  const staging={width:0,height:0,getContext:()=>ctx};
  const gl={NO_ERROR:0,CONTEXT_LOST_WEBGL:37442,MAX_TEXTURE_SIZE:3379,UNPACK_FLIP_Y_WEBGL:37440,TEXTURE_2D:3553,RGBA:6408,UNSIGNED_BYTE:5121,
    getParameter:()=>limit,getError:()=>errors.shift()??0,isContextLost:()=>false,
    pixelStorei:(...a)=>calls.push(['flip',...a]),texImage2D:(...a)=>calls.push(['upload',...a])};
  const sandbox={document:{createElement:()=>staging}};
  vm.runInNewContext(source.slice(start,end)+';this.upload=uploadSignatureTexture;',sandbox);
  return {gl,calls,staging,pixels,upload:sandbox.upload};
}
test('Signature direct image upload keeps original resolution',()=>{
  const f=signatureUploadFixture([0,0]);
  assert.equal(f.upload(f.gl,{complete:true,naturalWidth:3840,naturalHeight:2160},'scene'),'image');
  assert.equal(f.calls.filter(c=>c[0]==='upload').length,1);
  assert.equal(f.calls.some(c=>c[0]==='draw'),false);
});
test('Signature GL image error stages flipped RGBA and releases canvas',()=>{
  const f=signatureUploadFixture([0,1282,0]);
  assert.equal(f.upload(f.gl,{complete:true,naturalWidth:4,naturalHeight:2},'mask'),'rgba');
  assert.deepEqual(f.calls.find(c=>c[0]==='scale'),['scale',1,-1]);
  const uploads=f.calls.filter(c=>c[0]==='upload');
  assert.equal(uploads.length,2);
  assert.equal(uploads[1].at(-1),f.pixels);
  assert.deepEqual([f.staging.width,f.staging.height],[1,1]);
  assert.equal(f.calls.at(-1).at(-1),true);
});
test('Signature oversized image respects actual GPU texture limit',()=>{
  const f=signatureUploadFixture([0,0],1024);
  assert.equal(f.upload(f.gl,{complete:true,naturalWidth:4096,naturalHeight:2048},'scene'),'rgba');
  assert.deepEqual(f.calls.find(c=>c[0]==='read'),['read',0,0,1024,512]);
  assert.equal(f.calls.filter(c=>c[0]==='upload').length,1);
});
test('Signature persistent GL failure remains failure with exact diagnostics',()=>{
  const f=signatureUploadFixture([0,1282,1285]);
  assert.throws(()=>f.upload(f.gl,{complete:true,naturalWidth:4,naturalHeight:2},'mask'),/mask texture upload failed: direct=0x502 staged=0x505/);
  assert.deepEqual([f.staging.width,f.staging.height],[1,1]);
});
test('Signature lost context and incomplete image never retry allocation',()=>{
  const f=signatureUploadFixture([0,37442]);
  assert.throws(()=>f.upload(f.gl,{complete:true,naturalWidth:4,naturalHeight:2},'scene'),/context lost/);
  assert.equal(f.calls.filter(c=>c[0]==='upload').length,1);
  assert.throws(()=>f.upload(f.gl,{complete:false,naturalWidth:4,naturalHeight:2},'scene'),/source unavailable/);
});

test('ready-to-use Weather Auto resolves existing hardware tiers and power limits', () => {
  const sandbox={window:{},document:{}};
  vm.runInNewContext(src,sandbox);
  const resolve=sandbox.window.OpsisWeatherSpatial.resolveMode;
  assert.equal(resolve('Auto',{tier:'Low'},'Low Power',false),'Off');
  assert.equal(resolve('Auto',{tier:'Balanced',allow3D:false},'Balanced',false),'2.5D');
  assert.equal(resolve('Auto',{tier:'High',allow3D:true},'High',false),'3D');
  assert.equal(resolve('Auto',{tier:'High',allow3D:false},'High',false),'2.5D');
  assert.equal(resolve('Auto',{},'Balanced',false),'Off');
  for(const power of ['Battery','Low Power'])
    assert.equal(resolve('Auto',{tier:'High',allow3D:true},power,false),'Off');
  assert.equal(resolve('Auto',{tier:'High',allow3D:true},'High',true),'Off');
});
test('legacy depth preferences cannot override the unified automatic engine',()=>{
  const sandbox={window:{},document:{}};
  vm.runInNewContext(src,sandbox);
  const resolve=sandbox.window.OpsisWeatherSpatial.resolveMode;
  const perf=Object.freeze({tier:'High',allow3D:true});
  for(const value of ['Auto','Off','2.5D','3D','invalid',undefined]) {
    assert.equal(resolve(value,perf,'High',false),'3D');
    assert.equal(resolve(value,{tier:'Balanced'},'Balanced',false),'2.5D');
    assert.equal(resolve(value,{tier:'Low'},'Balanced',false),'Off');
    assert.equal(resolve(value,perf,'Battery',false),'Off');
    assert.equal(resolve(value,perf,'High',true),'Off');
  }
});
test('failed GPU resolves to depth-separated canvas on the next policy evaluation',()=>{
  const el={style:{},setAttribute(){},remove(){},getContext(){return null;}};
  const waves={parentNode:{insertBefore(){}},nextSibling:null};
  const sandbox={window:{innerWidth:1920,innerHeight:1080},document:{getElementById(){return waves;},createElement(){return el;}},Math,Float32Array};
  vm.runInNewContext(src,sandbox);
  const spatial=sandbox.window.OpsisWeatherSpatial;
  const perf={tier:'High',allow3D:true};
  spatial.setMode(spatial.resolveMode('Auto',perf,'High',false));
  spatial.update(.016,{rain:1,seconds:2},'High',false);
  assert.equal(spatial.supported(),false);
  assert.equal(spatial.resolveMode('Auto',perf,'High',false),'2.5D');
});
test('wallpaper UI has one owner for weather overlay and no manual depth picker',()=>{
  const read=p=>fs.readFileSync(path.join(__dirname,'../../',p),'utf8');
  const gallery=read('src/UI/MainWindow.WallpaperGallery.cs');
  const main=read('src/UI/MainWindow.cs');
  const elements=read('src/UI/MainWindow.WallpaperMedia.cs');
  assert.ok(!gallery.includes('WeatherDepthPicker')&&!main.includes('WeatherDepthPicker'));
  assert.ok(!gallery.includes('StudioPointerStrength'));
  assert.equal((main.match(/wallpaper-studio-pointer-settings/g)||[]).length,1);
  assert.equal((main.match(/wallpaper-weather-info-visible/g)||[]).length,1);
  assert.equal((main.match(/wallpaper-weather-info-card/g)||[]).length,1);
  assert.ok(!elements.includes('SetWeatherBlock('));
});
test('runtime governor updates the existing scene without saving preferences or restarting video rotation',()=>{
  const html=fs.readFileSync(path.join(__dirname,'../../src/Widgets/wallpaper/index.html'),'utf8');
  const source=html.slice(html.indexOf('window.opsisSetPerf = p =>'),html.indexOf('function perfProfile()'));
  assert.ok(source.includes('cfg.performanceMode = p.performanceMode'));
  assert.ok(source.includes('applyReducedMotion()'));
  assert.ok(!source.includes('startPolling()')&&!source.includes('motionDeskRefresh'));
  assert.ok(html.includes('window.OpsisWeatherSpatial?.resolveMode('));
  assert.ok(html.includes('spatialMode: effectiveWeatherDepth()'));
});


test('weather mountains retain fixed anchors and the native 3D camera stays stationary',()=>{
  const weather=fs.readFileSync(path.join(__dirname,'../../src/Widgets/wallpaper/weather.js'),'utf8');
  const hills=weather.slice(weather.indexOf('function drawHillsLayer('),weather.indexOf('let snowTab = null;'));
  assert.ok(hills.length>1000);
  assert.doesNotMatch(hills,/g\.translate\(/);
  assert.match(hills,/const sway =/);
  assert.match(hills,/g\.rect\(x - th/);
  assert.match(src,/uniform\('angle', scene\.id==='rioantirrio'\?\.12:\.32\);/);
});
test('photo-water animation never copies source pixels and remains clipped at every aspect ratio',()=>{
  const sandbox={window:{}};
  vm.runInNewContext(fs.readFileSync(path.join(__dirname,'../../src/Widgets/wallpaper/weather-atmosphere.js'),'utf8'),sandbox);
  for(const [w,h] of [[960,540],[540,960],[1600,450]])for(const id of ['patras','patras-harbor','whitetower']){
    const calls=[];
    let clipped=false;
    const g={save(){},restore(){clipped=false;},translate(){},beginPath(){},moveTo(){},lineTo(){},closePath(){},
      clip(){clipped=true;},drawImage(){assert.fail('Photo-water must never resample static source pixels');},
      fillRect(...a){assert.ok(clipped);assert.ok(a.every(Number.isFinite));calls.push([this.globalAlpha,...a]);}};
    const draw=t=>{calls.length=0;sandbox.window.OpsisWeatherAtmosphere.drawPhotoWater(g,id,{},0,0,w,h,null,{wind:35,fog:0},t,true);return JSON.stringify(calls);};
    const a=draw(0),b=draw(5);
    assert.notEqual(a,b);assert.equal(calls.length,54);assert.ok(calls.every(c=>c[0]>=0&&c[0]<=.034));
  }
});


test('Signature floor effects share a conservative source-space boundary in both renderers',()=>{
  const signature=fs.readFileSync(path.join(__dirname,'../../wallpapers/samples/opsis-glass-signature/signature.js'),'utf8');
  assert.match(signature,/float floorMask=\(1\.-smoothstep\(\.075,\.105,q\.y\)\)/);
  assert.match(signature,/const start=b\.y\+b\.h\*\.895,end=b\.y\+b\.h;/);
  assert.match(signature,/g\.rect\(0,Y\(\.895\),effectW,effectH\);g\.clip\(\)/);
  assert.match(signature,/rctx\.fillStyle=floorFade;rctx\.fillRect/);
  const smooth=x=>{x=Math.max(0,Math.min(1,x));return x*x*(3-2*x);};
  for(const [w,h] of [[960,540],[540,960],[1600,450]]){
    const scale=Math.max(w/1672,h/941),height=941*scale,y=(h-height)/2;
    for(let row=0;row<h;row++){
      const v=(row+.5-y)/height;
      if(v<.89) assert.equal(1-smooth((1-v-.075)/.03),0);
    }
  }
});
