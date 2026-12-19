const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const vm=require('node:vm');
const source=fs.readFileSync(require.resolve('../src/Widgets/wallpaper/studio-scenes.js'),'utf8');
test('poster fallback can release and reacquire a scene without a GPU',()=>{
 const images=[],canvas={width:64,height:64,addEventListener(){},getContext(){return null;}};
 const sandbox={document:{createElement:()=>canvas},Image:class{constructor(){images.push(this);this.complete=true;this.naturalWidth=100;this.naturalHeight=50;}},console};
 vm.runInNewContext(fs.readFileSync(require.resolve('../src/Widgets/wallpaper/studio-landscapes.js'),'utf8'),sandbox);
 vm.runInNewContext(source,sandbox);
 const api=sandbox.OpsisStudioScenes;
 const draws=[];const ctx={save(){},restore(){},setTransform(){},drawImage(...args){draws.push(args);},fillRect(){}};
 api.draw(ctx,'Studio Aurora',200,100,0);
 assert.equal(draws.length,1);assert.equal(images[0].src,'gallery/aurora.jpg');
 api.release();api.release();
 assert.equal(canvas.width,1);assert.equal(canvas.height,1);
 api.draw(ctx,'Studio Aurora',200,100,0);
 assert.equal(draws.length,2);assert.equal(images.length,2);
});
test('existing scene owner retires graphics on mode changes and pause',()=>{
 const html=fs.readFileSync(require.resolve('../src/Widgets/wallpaper/index.html'),'utf8');
 assert.match(html,/OpsisStudioScenes.has\(previousMode\) && previousMode !== cfg.mode\) OpsisStudioScenes.release\?\.\(\)/);
 assert.match(html,/if \(OpsisStudioScenes.has\(cfg.mode\)\) OpsisStudioScenes.release\?\.\(\)/);
 for(const member of ['deleteProgram','deleteBuffer','deleteTexture','MAX_TEXTURE_SIZE'])assert.ok(source.includes(member));
});
