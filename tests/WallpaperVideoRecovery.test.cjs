'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const create = require('../src/Widgets/wallpaper/video-recovery.js');
const flush = async () => { for(let i=0;i<24;i++) await Promise.resolve(); };
function fixture() {
    let permitted = true, uri = 'file:///a.webm', next = 'file:///b.webm', reads = 0, advances = 0, shows = 0, fallbacks = 0; const failedUris = [];
    let clock = 0, id = 0; const pending = new Map();
    const timers = {setTimeout(fn,ms){pending.set(++id,{fn,at:clock+ms});return id;},clearTimeout(i){pending.delete(i);}};
    async function tick(ms) {
        const end=clock+ms;
        while(true){const list=[...pending].filter(([,p])=>p.at<=end).sort((a,b)=>a[1].at-b[1].at);if(!list.length)break;const [k,p]=list[0];clock=p.at;pending.delete(k);p.fn();await flush();}
        clock=end;await flush();
    }
    function layer() {
        const v={src:null,paused:true,ended:false,error:null,currentTime:0,loads:0,plays:0,mode:'ok',listeners:new Map(),classes:new Set(),
            addEventListener(k,f){if(!this.listeners.has(k))this.listeners.set(k,new Set());this.listeners.get(k).add(f);},
            removeEventListener(k,f){this.listeners.get(k)?.delete(f);},emit(k){for(const f of [...(this.listeners.get(k)||[])])f();},
            getAttribute(){return this.src;},removeAttribute(){this.src=null;},
            load(){this.loads++;this.error=null;this.ended=false;if(this.src&&this.mode==='ok')this.emit('canplay');if(this.src&&this.mode==='error')this.emit('error');},
            play(){this.plays++;if(this.mode==='reject')return Promise.reject(Error('play rejected'));if(this.mode==='hangplay')return new Promise(()=>{});this.paused=false;this.emit('play');return Promise.resolve();},
            pause(){this.paused=true;}};
        v.classList={add:k=>v.classes.add(k),remove:k=>v.classes.delete(k)};return v;
    }
    const layers=[layer(),layer()];let getCurrent=()=>uri, getNext=()=>next;
    const c=create({layers,allowed:()=>permitted,getCurrent:()=>{reads++;return getCurrent();},getNext:()=>{advances++;return getNext();},show:()=>shows++,fallback:uri=>{fallbacks++;failedUris.push(uri);},timers});
    return {c,layers,pending,tick,failedUris,allow:v=>permitted=v,uri:v=>uri=v,next:v=>next=v,currentFn:f=>getCurrent=f,nextFn:f=>getNext=f,counts:()=>({reads,advances,shows,fallbacks})};
}
test('same URI refresh retains playback clock and does not reload',async()=>{const f=fixture();assert.equal(await f.c.refresh(),true);const v=f.layers[0];v.currentTime=5;const n=v.loads;assert.equal(await f.c.refresh(),true);assert.equal(v.loads,n);assert.equal(v.currentTime,5);assert.equal(f.pending.size,0);});
test('successful crossfade releases outgoing after one timer',async()=>{const f=fixture();await f.c.refresh();const p=f.c.advance();await flush();assert.equal(f.c.state().active,1);assert.equal(f.layers[0].paused,false);await f.tick(700);assert.equal(await p,true);assert.equal(f.layers[0].src,null);assert.equal(f.pending.size,0);});
test('concurrent advance calls coalesce while bridge pending',async()=>{const f=fixture();await f.c.refresh();let finish;f.nextFn(()=>new Promise(r=>finish=r));const p=f.c.advance();await flush();assert.equal(await f.c.automaticAdvance(),false);assert.equal(await f.c.advance(),false);assert.equal(f.counts().advances,1);finish('file:///b.webm');await flush();await f.tick(700);assert.equal(await p,true);});
test('load error stops automatic retries and releases both layers',async()=>{const f=fixture();f.layers[0].mode='error';assert.equal(await f.c.refresh(),false);assert.equal(f.c.state().failed,true);assert.equal(await f.c.refresh(),false);assert.equal(await f.c.automaticAdvance(),false);assert.equal(f.counts().advances,0);assert.equal(f.counts().fallbacks,1);assert.ok(f.layers.every(v=>v.src===null&&v.paused));assert.equal(f.pending.size,0);});
test('load timeout leaves no listeners or active timers',async()=>{const f=fixture();f.layers[0].mode='hang';const p=f.c.refresh();await flush();await f.tick(5000);assert.equal(await p,false);assert.equal(f.layers[0].listeners.get('canplay').size,0);assert.equal(f.layers[0].listeners.get('error').size,1);assert.equal(f.pending.size,0);assert.equal(f.counts().fallbacks,1);});
test('bridge timeout blocks overlap until underlying promise settles',async()=>{const f=fixture();let finish;f.currentFn(()=>new Promise(r=>finish=r));const p=f.c.refresh();await flush();await f.tick(5000);assert.equal(await p,false);assert.equal(f.c.state().bridgePending,true);assert.equal(await f.c.advance(),false);finish('file:///late.webm');await flush();assert.equal(f.c.state().bridgePending,false);assert.equal(f.c.state().current,null);assert.equal(f.counts().shows,0);});
test('pause during incoming load cancels pending callbacks and preserves active clock',async()=>{const f=fixture();await f.c.refresh();f.layers[0].currentTime=4;f.layers[1].mode='hang';const p=f.c.advance();await flush();f.allow(false);f.c.pause();await flush();assert.equal(await p,false);f.layers[1].emit('canplay');assert.equal(f.layers[0].currentTime,4);assert.ok(f.layers.every(v=>v.paused));assert.equal(f.layers[1].src,null);assert.equal(f.pending.size,0);f.allow(true);assert.equal(await f.c.refresh(),true);assert.equal(f.layers[0].currentTime,4);});
test('pause during fade releases old layer and cancels fade timer',async()=>{const f=fixture();await f.c.refresh();const p=f.c.advance();await flush();f.allow(false);f.c.pause();await flush();assert.equal(await p,false);assert.equal(f.layers[0].src,null);assert.equal(f.layers[1].paused,true);assert.equal(f.pending.size,0);});
test('mode exit invalidates late bridge response without loading media',async()=>{const f=fixture();let finish;f.currentFn(()=>new Promise(r=>finish=r));const p=f.c.refresh();await flush();f.allow(false);f.c.reset();finish('file:///late.webm');await flush();assert.equal(await p,false);assert.ok(f.layers.every(v=>v.src===null));assert.equal(f.counts().shows,0);assert.equal(f.pending.size,0);});
test('active media error latches fallback; manual next recovers',async()=>{const f=fixture();await f.c.refresh();f.layers[0].emit('error');assert.equal(f.c.state().failed,true);assert.equal(await f.c.automaticAdvance(),false);assert.equal(await f.c.advance(),true);assert.equal(f.c.state().current,'file:///b.webm');assert.equal(f.c.state().failed,false);});
test('ended single pinned video restarts without crossfade',async()=>{const f=fixture();await f.c.refresh();f.next('file:///a.webm');const v=f.layers[0];v.currentTime=30;v.ended=true;v.emit('ended');await flush();assert.equal(v.currentTime,0);assert.equal(f.counts().advances,1);assert.equal(f.c.state().active,0);});
test('failed play times out and releases source',async()=>{const f=fixture();const v=f.layers[0];const original=v.play;v.play=()=>new Promise(()=>{});const p=f.c.refresh();await flush();await f.tick(5000);assert.equal(await p,false);assert.equal(v.src,null);assert.equal(f.pending.size,0);v.play=original;});
test('refresh during transition retains one trailing selection read',async()=>{const f=fixture();await f.c.refresh();const p=f.c.advance();await flush();f.uri('file:///b.webm');assert.equal(await f.c.refresh(),false);assert.equal(await f.c.refresh(),false);assert.equal(f.counts().reads,1);await f.tick(700);assert.equal(await p,true);await flush();assert.equal(f.counts().reads,2);assert.equal(f.c.state().current,'file:///b.webm');assert.equal(f.pending.size,0);});

test('trial fallback reports exact failing media once',async()=>{const f=fixture();f.layers[0].mode='error';assert.equal(await f.c.refresh(),false);assert.deepEqual(f.failedUris,['file:///a.webm']);assert.equal(await f.c.refresh(),false);assert.deepEqual(f.failedUris,['file:///a.webm']);assert.equal(await f.c.automaticAdvance(),false);assert.equal(f.counts().advances,0);});


test('resume during a cancelled pending bridge read replays exactly one refresh',async()=>{
    const f=fixture();let finish;
    f.currentFn(()=>new Promise(r=>finish=r));const old=f.c.refresh();await flush();
    f.allow(false);f.c.pause();assert.equal(await old,false);
    f.allow(true);f.currentFn(()=> 'file:///resumed.webm');
    assert.equal(await f.c.refresh(),false);assert.equal(await f.c.refresh(),false);
    assert.equal(f.counts().reads,1);finish('file:///stale.webm');await flush();
    assert.equal(f.counts().reads,2);assert.equal(f.c.state().current,'file:///resumed.webm');
    assert.equal(f.counts().shows,1);assert.equal(f.pending.size,0);
});
test('short incoming clip ending during fade advances after the fade completes',async()=>{
    const f=fixture();await f.c.refresh();const first=f.c.advance();await flush();
    assert.equal(f.c.state().active,1);f.next('file:///c.webm');
    f.layers[1].ended=true;f.layers[1].paused=true;f.layers[1].emit('ended');await flush();
    assert.equal(f.counts().advances,1);await f.tick(700);assert.equal(await first,true);
    assert.equal(f.counts().advances,2);assert.equal(f.c.state().current,'file:///c.webm');
    await f.tick(700);assert.equal(f.c.state().busy,false);assert.equal(f.pending.size,0);
});
test('outgoing ended event during next selection does not skip the incoming clip',async()=>{
    const f=fixture();await f.c.refresh();let finish;f.nextFn(()=>new Promise(r=>finish=r));
    const p=f.c.advance();await flush();f.layers[0].ended=true;f.layers[0].emit('ended');
    finish('file:///b.webm');await flush();await f.tick(700);assert.equal(await p,true);
    assert.equal(f.counts().advances,1);assert.equal(f.c.state().current,'file:///b.webm');assert.equal(f.pending.size,0);
});
test('mode exit clears a deferred bridge refresh instead of restarting hidden video',async()=>{
    const f=fixture();let finish;f.currentFn(()=>new Promise(r=>finish=r));const p=f.c.refresh();await flush();
    f.allow(false);f.c.pause();await p;f.allow(true);await f.c.refresh();
    f.allow(false);f.c.reset();finish('file:///stale.webm');await flush();
    assert.equal(f.counts().reads,1);assert.equal(f.counts().shows,0);assert.ok(f.layers.every(v=>v.src===null));
});
test('a rejected stale bridge call also releases exactly one requested refresh',async()=>{
    const f=fixture();let reject;f.currentFn(()=>new Promise((_,r)=>reject=r));const p=f.c.refresh();await flush();
    f.allow(false);f.c.pause();await p;f.allow(true);f.currentFn(()=> 'file:///new.webm');await f.c.refresh();
    reject(Error('cancelled host request'));await flush();assert.equal(f.counts().reads,2);
    assert.equal(f.c.state().current,'file:///new.webm');assert.equal(f.counts().fallbacks,0);
});
test('explicit selection during a timed-out bridge waits for settlement, without a retry storm',async()=>{
    const f=fixture();let finish;f.currentFn(()=>new Promise(r=>finish=r));const p=f.c.refresh();await flush();
    await f.tick(5000);assert.equal(await p,false);assert.equal(f.counts().fallbacks,1);
    f.currentFn(()=> 'file:///replacement.webm');await f.c.refresh();await f.c.refresh();finish('file:///late.webm');await flush();
    assert.equal(f.counts().reads,2);assert.equal(f.c.state().current,'file:///replacement.webm');assert.equal(f.pending.size,0);
});
test('pause after an incoming ended event cancels its deferred advance',async()=>{
    const f=fixture();await f.c.refresh();const p=f.c.advance();await flush();
    f.layers[1].ended=true;f.layers[1].emit('ended');f.allow(false);f.c.pause();assert.equal(await p,false);
    await f.tick(1000);assert.equal(f.counts().advances,1);assert.ok(f.layers.every(v=>v.paused));assert.equal(f.pending.size,0);
});
