/* Shared OPSIS Spectrum renderer; pinned producer 2e47dbdbfa82fe1ed072d25542c643d420039c85, blob 9e05523fc42bddfa35515481f5a53f6d66ff5637.
 * The producer body below is unmodified. Static adapter: no runtime eval.
 */
(function(root,factory){
 const api=factory();if(typeof module==='object'&&module.exports)module.exports=api;else root.OpsisSharedVisualizers=api;
})(typeof globalThis!=='undefined'?globalThis:this,function(){
 'use strict';
 function createProducer(){
// Canvas visualizers adapted from the MIT-licensed Opsis Media Suite renderer (see OPSIS-MEDIA-SUITE-MIT.txt).
return (() => {
let vctx, canvas, freqData, timeData, palette;
let particles = [], previous = null;
const devicePixelRatio = 1;
function tone(index, opacity = 1) {
  const hex = palette[Math.abs(index) % palette.length] || '#a78bfa';
  const color = Number.parseInt(hex.slice(1), 16);
  return `rgba(${color >> 16},${(color >> 8) & 255},${color & 255},${opacity})`;
}

function bandAvg(from, to) {
  let sum = 0;
  for (let i = from; i < to; i++) sum += freqData[i];
  return sum / ((to - from) * 255);
}

function drawBars() {
  const w = canvas.width, h = canvas.height;
  
  const barCount = 64;
  const step = Math.floor(freqData.length / barCount);
  const barWidth = w / barCount;
  const grad = vctx.createLinearGradient(0, h, 0, 0);
  grad.addColorStop(0, tone(0));
  grad.addColorStop(1, tone(1));
  vctx.fillStyle = grad;
  for (let i = 0; i < barCount; i++) {
    const v = freqData[i * step] / 255;
    const barH = v * h;
    vctx.fillRect(i * barWidth + 1, h - barH, Math.max(0.5, barWidth - 2), barH);
  }
}
function drawWave() {
  const w = canvas.width, h = canvas.height;
  
  vctx.lineWidth = 2 * devicePixelRatio;
  vctx.strokeStyle = tone(2);
  vctx.beginPath();
  const step = w / timeData.length;
  for (let i = 0; i < timeData.length; i++) {
    const v = timeData[i] / 128 - 1;
    const y = h / 2 + v * h * 0.45;
    if (i === 0) vctx.moveTo(0, y); else vctx.lineTo(i * step, y);
  }
  vctx.stroke();
}
function drawCircular() {
  const w = canvas.width, h = canvas.height;
  
  const cx = w / 2, cy = h / 2;
  const baseR = Math.min(w, h) * 0.18;
  const bars = 90;
  vctx.strokeStyle = tone(0);
  vctx.lineWidth = 3 * devicePixelRatio;
  for (let i = 0; i < bars; i++) {
    const v = freqData[Math.floor((i / bars) * freqData.length)] / 255;
    const angle = (i / bars) * Math.PI * 2;
    const r1 = baseR;
    const r2 = baseR + v * (Math.min(w, h) * 0.35);
    vctx.beginPath();
    vctx.moveTo(cx + Math.cos(angle) * r1, cy + Math.sin(angle) * r1);
    vctx.lineTo(cx + Math.cos(angle) * r2, cy + Math.sin(angle) * r2);
    vctx.stroke();
  }
}
function drawMirrorBars() {
  const w = canvas.width, h = canvas.height;
  
  const barCount = 48;
  const step = Math.floor(freqData.length / barCount);
  const barWidth = w / barCount;
  const grad = vctx.createLinearGradient(0, 0, 0, h);
  grad.addColorStop(0, tone(1)); grad.addColorStop(0.5, tone(0)); grad.addColorStop(1, tone(1));
  vctx.fillStyle = grad;
  for (let i = 0; i < barCount; i++) {
    const v = freqData[i * step] / 255;
    const barH = v * h * 0.45;
    vctx.fillRect(i * barWidth + 1, h / 2 - barH, Math.max(0.5, barWidth - 2), barH * 2);
  }
}
function drawDualWave() {
  const w = canvas.width, h = canvas.height;
  
  const step = w / timeData.length;
  vctx.lineWidth = 2 * devicePixelRatio;
  [{ color: tone(2), scale: 0.4, offset: 0 }, { color: tone(1, 0.6), scale: 0.28, offset: 10 }].forEach((layer) => {
    vctx.strokeStyle = layer.color;
    vctx.beginPath();
    for (let i = 0; i < timeData.length; i++) {
      const v = timeData[i] / 128 - 1;
      const y = h / 2 + v * h * layer.scale + layer.offset;
      if (i === 0) vctx.moveTo(0, y); else vctx.lineTo(i * step, y);
    }
    vctx.stroke();
  });
}
function drawParticles() {
  const w = canvas.width, h = canvas.height;
  
  const bass = bandAvg(0, 16);
  if (Math.random() < 0.15 + bass * 0.5) {
    particles.push({ x: Math.random() * w, y: h, vy: -(1 + bass * 4) * devicePixelRatio, r: (2 + bass * 4) * devicePixelRatio, life: 1 });
  }
  particles.forEach((p) => { p.y += p.vy; p.life -= 0.01; });
  particles = particles.filter((p) => p.life > 0 && p.y > -20);
  vctx.fillStyle = tone(1);
  particles.forEach((p) => {
    vctx.globalAlpha = Math.max(0, p.life);
    vctx.beginPath(); vctx.arc(p.x, p.y, p.r, 0, Math.PI * 2); vctx.fill();
  });
  vctx.globalAlpha = 1;
}
function drawStarfield() {
  const w = canvas.width, h = canvas.height;
  
  const cx = w / 2, cy = h / 2;
  const treble = bandAvg(freqData.length - 32, freqData.length);
  if (particles.length < 120) particles.push({ a: Math.random() * Math.PI * 2, r: 0, speed: 1 + Math.random() * 2 });
  particles.forEach((p) => { p.r += p.speed * (1 + treble * 3); });
  particles = particles.filter((p) => p.r < Math.max(w, h));
  vctx.fillStyle = tone(3);
  particles.forEach((p) => {
    const x = cx + Math.cos(p.a) * p.r, y = cy + Math.sin(p.a) * p.r;
    vctx.beginPath(); vctx.arc(x, y, 1.5 * devicePixelRatio, 0, Math.PI * 2); vctx.fill();
  });
}
let tunnelT = 0;
function drawTunnel() {
  const w = canvas.width, h = canvas.height;
  
  const cx = w / 2, cy = h / 2;
  tunnelT += 0.02;
  const rings = 10;
  for (let i = 0; i < rings; i++) {
    const v = freqData[Math.floor((i / rings) * freqData.length)] / 255;
    const r = (i / rings) * Math.min(w, h) * 0.5 + v * 20;
    vctx.strokeStyle = tone(0, 0.15 + v * 0.5);
    vctx.lineWidth = 2 * devicePixelRatio;
    vctx.beginPath();
    vctx.arc(cx, cy, r, tunnelT + i, tunnelT + i + Math.PI * 1.5);
    vctx.stroke();
  }
}
let spiralT = 0;
function drawSpiral() {
  const w = canvas.width, h = canvas.height;
  
  const cx = w / 2, cy = h / 2;
  spiralT += 0.015;
  const n = 80;
  vctx.fillStyle = tone(2);
  for (let i = 0; i < n; i++) {
    const v = freqData[Math.floor((i / n) * freqData.length)] / 255;
    const angle = i * 0.35 + spiralT;
    const r = (i / n) * Math.min(w, h) * 0.48;
    const x = cx + Math.cos(angle) * r, y = cy + Math.sin(angle) * r;
    vctx.beginPath(); vctx.arc(x, y, (1.5 + v * 3) * devicePixelRatio, 0, Math.PI * 2); vctx.fill();
  }
}
function drawBattery() {
  const w = canvas.width, h = canvas.height;
  
  const cols = 32, rows = 12;
  const cw = w / cols, ch = h / rows;
  for (let c = 0; c < cols; c++) {
    const v = freqData[Math.floor((c / cols) * (freqData.length - 1))] / 255;
    const lit = Math.round(v * rows);
    for (let r = 0; r < rows; r++) {
      if (r < rows - lit) continue;
      vctx.fillStyle = r < rows * 0.25 ? tone(2) : r < rows * 0.5 ? tone(3) : tone(0);
      vctx.fillRect(c * cw + 1, r * ch + 1, cw - 2, ch - 2);
    }
  }
}
let plasmaT = 0;
function drawPlasma() {
  const w = canvas.width, h = canvas.height;
  
  plasmaT += 0.02;
  const bass = bandAvg(0, 16);
  const mid = bandAvg(16, 64);
  const blobs = [
    { x: w * (0.3 + Math.sin(plasmaT) * 0.1), y: h * 0.5, r: 60 + bass * 100, color: tone(0) },
    { x: w * (0.7 + Math.cos(plasmaT * 1.3) * 0.1), y: h * 0.5, r: 50 + mid * 90, color: tone(1) },
  ];
  blobs.forEach((b) => {
    const grad = vctx.createRadialGradient(b.x, b.y, 0, b.x, b.y, b.r * devicePixelRatio);
    grad.addColorStop(0, b.color); grad.addColorStop(1, 'transparent');
    vctx.globalAlpha = 0.55; vctx.fillStyle = grad;
    vctx.fillRect(0, 0, w, h);
  });
  vctx.globalAlpha = 1;
}
let lastBassPeak = 0;
function drawFireworks() {
  const w = canvas.width, h = canvas.height;
  
  const bass = bandAvg(0, 12);
  const now = performance.now();
  if (bass > 0.62 && now - lastBassPeak > 260) {
    lastBassPeak = now;
    const cx = Math.random() * w, cy = h * (0.25 + Math.random() * 0.3);
    const hue = Math.floor(Math.random() * 360);
    for (let i = 0; i < 28; i++) {
      const a = (i / 28) * Math.PI * 2;
      particles.push({ x: cx, y: cy, vx: Math.cos(a) * (2 + Math.random() * 2), vy: Math.sin(a) * (2 + Math.random() * 2), life: 1, hue });
    }
  }
  particles.forEach((p) => { p.x += p.vx; p.y += p.vy; p.vy += 0.03; p.life -= 0.015; });
  particles = particles.filter((p) => p.life > 0);
  particles.forEach((p) => {
    vctx.globalAlpha = Math.max(0, p.life);
    vctx.fillStyle = `hsl(${p.hue}, 85%, 65%)`;
    vctx.beginPath(); vctx.arc(p.x, p.y, 2 * devicePixelRatio, 0, Math.PI * 2); vctx.fill();
  });
  vctx.globalAlpha = 1;
}
let ribbonT = 0;
function drawRibbon() {
  const w = canvas.width, h = canvas.height;
  
  ribbonT += 0.03;
  const vol = bandAvg(0, freqData.length);
  vctx.strokeStyle = tone(0);
  vctx.lineWidth = (4 + vol * 22) * devicePixelRatio;
  vctx.lineCap = 'round';
  vctx.beginPath();
  for (let x = 0; x <= w; x += 6) {
    const y = h / 2 + Math.sin(x * 0.01 + ribbonT) * h * 0.22 * (0.4 + vol);
    if (x === 0) vctx.moveTo(x, y); else vctx.lineTo(x, y);
  }
  vctx.stroke();
}
function drawKaleidoscope() {
  const w = canvas.width, h = canvas.height;
  
  const cx = w / 2, cy = h / 2;
  const segments = 8, n = 40;
  for (let s = 0; s < segments; s++) {
    vctx.save();
    vctx.translate(cx, cy);
    vctx.rotate((s / segments) * Math.PI * 2);
    vctx.beginPath();
    for (let i = 0; i < n; i++) {
      const v = freqData[Math.floor((i / n) * freqData.length)] / 255;
      const r = (i / n) * Math.min(w, h) * 0.5;
      const x = r, y = Math.sin(i * 0.5) * v * 30;
      if (i === 0) vctx.moveTo(x, y); else vctx.lineTo(x, y);
    }
    vctx.strokeStyle = tone(1, 0.6);
    vctx.lineWidth = 2 * devicePixelRatio;
    vctx.stroke();
    vctx.restore();
  }
}
function drawRain() {
  const w = canvas.width, h = canvas.height;
  
  const vol = bandAvg(0, freqData.length);
  if (particles.length < 200 && Math.random() < 0.3 + vol * 0.6) {
    particles.push({ x: Math.random() * w, y: -10, vy: (4 + Math.random() * 5) * devicePixelRatio, len: (10 + Math.random() * 20) * devicePixelRatio });
  }
  particles.forEach((p) => { p.y += p.vy; });
  particles = particles.filter((p) => p.y - p.len < h);
  vctx.strokeStyle = tone(0, 0.55);
  vctx.lineWidth = 1.5 * devicePixelRatio;
  particles.forEach((p) => {
    vctx.beginPath(); vctx.moveTo(p.x, p.y - p.len); vctx.lineTo(p.x, p.y); vctx.stroke();
  });
}
let lastRingPeak = 0;
function drawPulseRings() {
  const w = canvas.width, h = canvas.height;
  
  const cx = w / 2, cy = h / 2;
  const bass = bandAvg(0, 12);
  const now = performance.now();
  if (bass > 0.55 && now - lastRingPeak > 200) {
    lastRingPeak = now;
    particles.push({ r: 10, life: 1 });
  }
  particles.forEach((p) => { p.r += 4 * devicePixelRatio; p.life -= 0.02; });
  particles = particles.filter((p) => p.life > 0);
  particles.forEach((p) => {
    vctx.globalAlpha = Math.max(0, p.life);
    vctx.strokeStyle = tone(1);
    vctx.lineWidth = 3 * devicePixelRatio;
    vctx.beginPath(); vctx.arc(cx, cy, p.r, 0, Math.PI * 2); vctx.stroke();
  });
  vctx.globalAlpha = 1;
}
let gridT = 0;
function drawGridWave() {
  const w = canvas.width, h = canvas.height;
  
  gridT += 0.05;
  const cols = 24;
  vctx.strokeStyle = tone(0, 0.5);
  vctx.lineWidth = 1.5 * devicePixelRatio;
  for (let row = 0; row < 5; row++) {
    vctx.beginPath();
    for (let c = 0; c <= cols; c++) {
      const v = freqData[Math.floor((c / cols) * (freqData.length - 1))] / 255;
      const x = (c / cols) * w;
      const y = h * (0.3 + row * 0.15) - v * 40 * devicePixelRatio - row * 10 + Math.sin(gridT + c * 0.3) * 4;
      if (c === 0) vctx.moveTo(x, y); else vctx.lineTo(x, y);
    }
    vctx.stroke();
  }
}
function drawVortex() {
  const w = canvas.width, h = canvas.height;
  
  const cx = w / 2, cy = h / 2;
  const treble = bandAvg(freqData.length - 32, freqData.length);
  if (particles.length < 100) {
    const a = Math.random() * Math.PI * 2;
    const r = Math.min(w, h) * 0.5;
    particles.push({ x: cx + Math.cos(a) * r, y: cy + Math.sin(a) * r, a, r });
  }
  particles.forEach((p) => { p.r -= (1 + treble * 4) * devicePixelRatio; p.a += 0.05; p.x = cx + Math.cos(p.a) * p.r; p.y = cy + Math.sin(p.a) * p.r; });
  particles = particles.filter((p) => p.r > 4);
  vctx.fillStyle = tone(3);
  particles.forEach((p) => { vctx.beginPath(); vctx.arc(p.x, p.y, 2 * devicePixelRatio, 0, Math.PI * 2); vctx.fill(); });
}
function drawSunburst() {
  const w = canvas.width, h = canvas.height;
  
  const cx = w / 2, cy = h / 2;
  const n = 48;
  for (let i = 0; i < n; i++) {
    const v = freqData[Math.floor((i / n) * freqData.length)] / 255;
    const a0 = (i / n) * Math.PI * 2, a1 = ((i + 0.8) / n) * Math.PI * 2;
    const r = Math.min(w, h) * 0.12 + v * Math.min(w, h) * 0.38;
    vctx.beginPath();
    vctx.moveTo(cx, cy);
    vctx.lineTo(cx + Math.cos(a0) * r, cy + Math.sin(a0) * r);
    vctx.lineTo(cx + Math.cos(a1) * r, cy + Math.sin(a1) * r);
    vctx.closePath();
    vctx.fillStyle = tone(Math.floor(i * 4 / n), 0.5);
    vctx.fill();
  }
}
function drawBubbles() {
  const w = canvas.width, h = canvas.height;
  
  const mid = bandAvg(16, 64);
  if (particles.length < 60 && Math.random() < 0.1 + mid * 0.3) {
    particles.push({ x: Math.random() * w, y: h + 10, r: (4 + Math.random() * 16) * devicePixelRatio, vy: -(0.5 + Math.random() * 1.5) * devicePixelRatio });
  }
  particles.forEach((p) => { p.y += p.vy; });
  particles = particles.filter((p) => p.y + p.r > 0);
  vctx.strokeStyle = tone(2, 0.7);
  vctx.lineWidth = 1.5 * devicePixelRatio;
  particles.forEach((p) => { vctx.beginPath(); vctx.arc(p.x, p.y, p.r, 0, Math.PI * 2); vctx.stroke(); });
}

const VIS_DRAW = {
  bars: drawBars, wave: drawWave, circular: drawCircular, mirrorBars: drawMirrorBars,
  dualWave: drawDualWave, particles: drawParticles, starfield: drawStarfield, tunnel: drawTunnel,
  spiral: drawSpiral, battery: drawBattery, plasma: drawPlasma, fireworks: drawFireworks,
  ribbon: drawRibbon, kaleidoscope: drawKaleidoscope, rain: drawRain, pulseRings: drawPulseRings,
  gridWave: drawGridWave, vortex: drawVortex, sunburst: drawSunburst, bubbles: drawBubbles,
};


return {
  draw(mode, context, x, y, width, height, frequency, waveform, colors) {
    const visualizer = VIS_DRAW[mode];
    if (!visualizer || width < 8 || height < 8) return;
    if (previous !== mode) { previous = mode; particles = []; }
    vctx = context;
    canvas = { width, height };
    freqData = frequency;
    timeData = waveform;
    palette = colors;
    vctx.save();
    try {
      vctx.beginPath();
      vctx.rect(x, y, width, height);
      vctx.clip();
      vctx.translate(x, y);
      visualizer();
    } finally { vctx.restore(); }
  },
  reset() { previous = null; particles = []; }
};
})();

 }
 const modes=Object.freeze(["bars","wave","circular","mirrorBars","dualWave","particles","starfield","tunnel","spiral","battery","plasma","fireworks","ribbon","kaleidoscope","rain","pulseRings","gridWave","vortex","sunburst","bubbles"]);

 // R5 original procedural recipes. No capture, scheduler, clock or network.
 // Hosts supply their existing audio samples and frame cadence.
 const creativeAssets=Object.freeze([{"id":"waterfall","label":"Spectrum Waterfall","icon":"M3 3H21M3 8H21M3 13H21M3 18H21M7 3V21M13 3V21M19 3V21","palette":["#13243c","#247caa","#2bc7d7","#fff0a1"],"version":1,"source":"GS App Labs original procedural geometry","license":"MIT","input":"frequency-waveform"},{"id":"frequencyTerrain","label":"Frequency Terrain","icon":"M2 19L7 9L11 14L16 4L22 19M2 22H22","palette":["#12314b","#247ba0","#4ee0db","#e8faff"],"version":1,"source":"GS App Labs original procedural geometry","license":"MIT","input":"frequency-waveform"},{"id":"stereoConstellation","label":"Stereo Phase Constellation","icon":"M12 2V22M2 12H22M5 19L19 5M6 17L9 16L11 10L16 8L18 5","palette":["#202d52","#7e9bf9","#78f7c7","#e8fff8"],"version":1,"source":"GS App Labs original procedural geometry","license":"MIT","input":"stereo"},{"id":"auroraRibbons","label":"Aurora Ribbons","icon":"M2 18C7 3 12 23 22 5M2 13C7 -2 12 18 22 2M2 22C7 8 12 28 22 10","palette":["#103b45","#21b7a3","#a0f4bd","#a98cfa"],"version":1,"source":"GS App Labs original procedural geometry","license":"MIT","input":"frequency-waveform"},{"id":"harmonicLattice","label":"Harmonic Lattice","icon":"M4 5L12 3L20 5V19L12 21L4 19ZM4 5L20 19M20 5L4 19M12 3V21M4 12H20","palette":["#22345c","#6788f2","#bd94ff","#f6e8ff"],"version":1,"source":"GS App Labs original procedural geometry","license":"MIT","input":"frequency-waveform"},{"id":"cinematicOrbit","label":"Cinematic Orbit","icon":"M12 8A4 4 0 1 1 11.99 8M2 12A10 5 0 1 1 1.99 12M5 4L19 20","palette":["#172744","#487bcf","#ffb65c","#fff2d6"],"version":1,"source":"GS App Labs original procedural geometry","license":"MIT","input":"frequency-waveform"}].map(x=>Object.freeze({...x,palette:Object.freeze(x.palette)})));
 const creativeIds=creativeAssets.map(x=>x.id);
 const rgba=(hex,alpha)=>{const n=parseInt(hex.slice(1),16);return 'rgba('+(n>>16)+','+((n>>8)&255)+','+(n&255)+','+Math.max(0,Math.min(1,alpha))+')';};
 function createCreative(){
  const bands=64,depth=32,history=new Uint8Array(bands*depth);let head=0,count=0,previous=null,phase=0;
  function reset(){history.fill(0);head=0;count=0;phase=0;previous=null;}
  const level=(f,i,n)=>{const start=Math.floor(i*f.length/n),end=Math.max(start+1,Math.floor((i+1)*f.length/n));let sum=0;for(let j=start;j<end;j++)sum+=f[j]||0;return sum/((end-start)*255);};
  function draw(mode,c,w,h,f,t,p,stereo){
   if(mode!==previous){reset();previous=mode;}phase=(phase+.026)%(2*Math.PI);
   const cx=w/2,cy=h/2,base=Math.min(w,h),bass=level(f,0,20);
   const line=(points,color,width=1)=>{c.strokeStyle=color;c.lineWidth=width;c.beginPath();points.forEach(([x,y],i)=>i?c.lineTo(x,y):c.moveTo(x,y));c.stroke();};
   if(mode==='waterfall'){
    for(let i=0;i<bands;i++)history[head*bands+i]=Math.round(255*level(f,i,bands));
    head=(head+1)%depth;count=Math.min(depth,count+1);
    const cw=w/bands,rh=h/depth;
    for(let row=0;row<count;row++){const offset=((head-1-row+depth)%depth)*bands;
     for(let i=0;i<bands;i++){const a=history[offset+i]/255;if(a<.018)continue;c.fillStyle=rgba(p[Math.min(3,Math.floor(a*4))%p.length],(.12+.88*a)*(1-row/depth*.55));c.fillRect(i*cw,row*rh,Math.ceil(cw),Math.ceil(rh));}
    }return;
   }
   if(mode==='frequencyTerrain'){
    for(let z=11;z>=0;z--){const d=z/11,y=h*(.89-.64*d),span=w*(1-.63*d),points=[];
     for(let x=0;x<=48;x++){const i=Math.min(63,Math.floor(x/48*64)),a=level(f,(i+z*3)%64,64);points.push([cx-span/2+x/48*span,y-a*h*(.18+.15*(1-d))]);}
     c.beginPath();points.forEach(([x,y],i)=>i?c.lineTo(x,y):c.moveTo(x,y));c.lineTo(cx+span/2,y+2);c.lineTo(cx-span/2,y+2);c.closePath();c.fillStyle=rgba(p[z%p.length],.035+.08*(1-d));c.fill();line(points,rgba(p[(z+1)%p.length],.18+.65*(1-d)),Math.max(.7,base/350));
    }return;
   }
   if(mode==='stereoConstellation'){
    // Missing stereo capability: axes only, never infer L/R from mono.
    const r=base*.43;
    line([[cx-r,cy],[cx+r,cy]],rgba(p[0],.55));line([[cx,cy-r],[cx,cy+r]],rgba(p[0],.55));
    line([[cx-r*.707,cy+r*.707],[cx+r*.707,cy-r*.707]],rgba(p[1%p.length],.28));
    if(!Array.isArray(stereo)||stereo.length!==2||!stereo.every(a=>a instanceof Uint8Array&&a.length>0))return;
    const n=Math.min(384,stereo[0].length,stereo[1].length),points=[];
    for(let i=0;i<n;i++){const j=Math.floor(i*stereo[0].length/n),k=Math.floor(i*stereo[1].length/n),l=(stereo[0][j]-128)/128,rh=(stereo[1][k]-128)/128;points.push([cx+(l-rh)*r*.5,cy-(l+rh)*r*.5]);}
    line(points,rgba(p[2%p.length],.55),Math.max(.8,base/300));c.fillStyle=rgba(p[3%p.length],.9);
    for(let i=0;i<points.length;i+=4)c.fillRect(points[i][0]-1,points[i][1]-1,2,2);
    return;
   }
   if(mode==='auroraRibbons'){
    for(let k=0;k<6;k++){const a=level(f,k,6),points=[],lower=[];
     for(let i=0;i<=72;i++){const x=w*i/72,v=Math.sin(i/72*6.28+phase+k*.48),y=h*(.23+k*.105)+v*h*(.055+.16*a)+Math.sin(i/72*14-phase*2)*h*.035;points.push([x,y]);lower.unshift([x,y+h*(.035+.12*a)]);}
     c.beginPath();[...points,...lower].forEach(([x,y],i)=>i?c.lineTo(x,y):c.moveTo(x,y));c.closePath();
     const g=c.createLinearGradient(0,h*.1,w,h*.9);g.addColorStop(0,rgba(p[k%p.length],.04));g.addColorStop(.5,rgba(p[(k+1)%p.length],.16+.38*a));g.addColorStop(1,rgba(p[(k+2)%p.length],.05));c.fillStyle=g;c.fill();
     line(points,rgba(p[(k+1)%p.length],.18+.65*a),Math.max(.65,base/320));
    }return;
   }
   if(mode==='harmonicLattice'){
    const cols=12,rows=7,points=[];
    for(let y=0;y<rows;y++){points[y]=[];for(let x=0;x<cols;x++){const a=level(f,(x+y*5)%48,48),xx=w*(.06+.88*x/(cols-1)),yy=h*(.1+.8*y/(rows-1))+(Math.sin(x*.65+y*.8+phase)*h*.065*a);points[y][x]=[xx,yy,a];}}
    for(let y=0;y<rows;y++)for(let x=0;x<cols;x++){const [xx,yy,a]=points[y][x];for(const [dx,dy] of [[1,0],[0,1],[1,1]]){const q=points[y+dy]?.[x+dx];if(q)line([[xx,yy],[q[0],q[1]]],rgba(p[(x+y)%p.length],.10+.55*Math.max(a,q[2])));}
     c.fillStyle=rgba(p[(x+y+2)%p.length],.22+.78*a);c.beginPath();c.arc(xx,yy,Math.max(.5,base*(.003+.012*a)),0,Math.PI*2);c.fill();
    }return;
   }
   if(mode==='cinematicOrbit'){
    for(let k=0;k<6;k++){const a=level(f,k,6),radius=base*(.12+k*.062),tilt=-.48+k*.19,points=[];
     const pos=theta=>{const x=Math.cos(theta)*radius,y=Math.sin(theta)*radius*(.36+k*.035);return [cx+x*Math.cos(tilt)-y*Math.sin(tilt),cy+x*Math.sin(tilt)+y*Math.cos(tilt)];};
     for(let i=0;i<=64;i++)points.push(pos(i/64*Math.PI*2));
     line(points,rgba(p[k%p.length],.22+.58*a),Math.max(.6,base/420));
     const [x,y]=pos(phase*(k%2?1:-1)*(1+k*.11)+k*1.1);c.fillStyle=rgba(p[(k+2)%p.length],.55+.45*a);c.beginPath();c.arc(x,y,Math.max(.8,base*(.006+.012*a)),0,Math.PI*2);c.fill();
    }
    const r=base*(.035+.065*bass),g=c.createRadialGradient(cx,cy,0,cx,cy,r*2);g.addColorStop(0,rgba(p[3%p.length],.95));g.addColorStop(.4,rgba(p[2%p.length],.5));g.addColorStop(1,rgba(p[0],0));c.fillStyle=g;c.fillRect(cx-r*2,cy-r*2,r*4,r*4);
   }
  }
  return {draw,reset};
 }

 const allModes=Object.freeze([...modes,...creativeIds]);
 const defaultPalette=Object.freeze(['#6366f1','#c084fc','#a78bfa','#e9d5ff']);
 function create(){
  const engine=createProducer(),creative=createCreative();let previousMode=null;
  const f=new Uint8Array(1024),t=new Uint8Array(1024);
  function samples(input,target,neutral){
   if(!(input instanceof Uint8Array)||!input.length){target.fill(neutral);return target;}
   if(input.length===target.length)return input;
   for(let i=0;i<target.length;i++)target[i]=input[Math.min(input.length-1,Math.floor(i*input.length/target.length))];
   return target;
  }
  function drawRegion(mode,ctx,x,y,width,height,frequency,waveform,colors=defaultPalette,stereo=null){
   if(!allModes.includes(mode)||!ctx||![x,y,width,height].every(Number.isFinite)||width<8||height<8)return false;
   const palette=Array.isArray(colors)&&colors.length&&colors.length<=32&&colors.every(s=>typeof s==='string'&&/^#[0-9a-f]{6}$/i.test(s))?colors:defaultPalette;
   if(previousMode!==mode){engine.reset();creative.reset();previousMode=mode;}
   if(creativeIds.includes(mode)){
    ctx.save();try{
     ctx.beginPath();ctx.rect(x,y,width,height);ctx.clip();ctx.translate(x,y);
     creative.draw(mode,ctx,width,height,samples(frequency,f,0),samples(waveform,t,128),palette===defaultPalette?creativeAssets.find(a=>a.id===mode).palette:palette,stereo);
    }finally{ctx.restore();}
   }else{
    // Native desktop host keeps its original frequency/waveform resolution.
    const ff=frequency instanceof Uint8Array&&frequency.length>=64&&frequency.length<=4096?frequency:samples(frequency,f,0);
    const tt=waveform instanceof Uint8Array&&waveform.length>=16&&waveform.length<=4096?waveform:samples(waveform,t,128);
    engine.draw(mode,ctx,x,y,width,height,ff,tt,palette);
   }
   return true;
  }
  return Object.freeze({
   drawRegion,
   draw(mode,ctx,w,h,frequency,waveform,colors=defaultPalette,dpr=1,stereo=null){
    if(!allModes.includes(mode)||!ctx||!Number.isFinite(w)||!Number.isFinite(h)||w<1||h<1)return false;
    const scale=Number.isFinite(dpr)?Math.max(1,Math.min(4,dpr)):1;
    const width=w/scale,height=h/scale;
    ctx.clearRect(0,0,w,h);
    if(width<8||height<8)return false;
    ctx.save();
    try{
     ctx.scale(scale,scale);
     return drawRegion(mode,ctx,0,0,width,height,samples(frequency,f,0),samples(waveform,t,128),colors,stereo);
    }finally{ctx.restore();}
   },
   reset(){engine.reset();creative.reset();previousMode=null;}
  });
 }
 return Object.freeze({modes:allModes,baselineModes:modes,creativeAssets,defaultPalette,create});
});
