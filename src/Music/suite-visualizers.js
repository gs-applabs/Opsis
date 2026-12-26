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
 const creativeAssets=Object.freeze([{"id":"waterfall","label":"Spectrum Waterfall","icon":"M3 3H21M3 8H21M3 13H21M3 18H21M7 3V21M13 3V21M19 3V21","palette":["#13243c","#247caa","#2bc7d7","#fff0a1"],"version":1,"source":"GS App Labs original procedural geometry","license":"MIT","input":"frequency-waveform"},{"id":"frequencyTerrain","label":"Frequency Terrain","icon":"M2 19L7 9L11 14L16 4L22 19M2 22H22","palette":["#12314b","#247ba0","#4ee0db","#e8faff"],"version":1,"source":"GS App Labs original procedural geometry","license":"MIT","input":"frequency-waveform"},{"id":"stereoConstellation","label":"Stereo Phase Constellation","icon":"M12 2V22M2 12H22M5 19L19 5M6 17L9 16L11 10L16 8L18 5","palette":["#202d52","#7e9bf9","#78f7c7","#e8fff8"],"version":1,"source":"GS App Labs original procedural geometry","license":"MIT","input":"stereo"},{"id":"auroraRibbons","label":"Aurora Ribbons","icon":"M2 18C7 3 12 23 22 5M2 13C7 -2 12 18 22 2M2 22C7 8 12 28 22 10","palette":["#103b45","#21b7a3","#a0f4bd","#a98cfa"],"version":1,"source":"GS App Labs original procedural geometry","license":"MIT","input":"frequency-waveform"},{"id":"harmonicLattice","label":"Harmonic Lattice","icon":"M4 5L12 3L20 5V19L12 21L4 19ZM4 5L20 19M20 5L4 19M12 3V21M4 12H20","palette":["#22345c","#6788f2","#bd94ff","#f6e8ff"],"version":1,"source":"GS App Labs original procedural geometry","license":"MIT","input":"frequency-waveform"},{"id":"cinematicOrbit","label":"Cinematic Orbit","icon":"M12 8A4 4 0 1 1 11.99 8M2 12A10 5 0 1 1 1.99 12M5 4L19 20","palette":["#172744","#487bcf","#ffb65c","#fff2d6"],"version":1,"source":"GS App Labs original procedural geometry","license":"MIT","input":"frequency-waveform"},{"id":"cymaticPlate","label":"Cymatic Plate","icon":"M3 3H21V21H3ZM3 12H21M12 3V21M5 5L19 19M19 5L5 19","palette":["#171e28","#946d3c","#edbc6c","#fff2c8"],"version":1,"source":"GS App Labs original procedural shader — Acoustic standing-wave nodal sand on a resonant metal plate","license":"MIT","input":"frequency-waveform"},{"id":"spectralPrism","label":"Spectral Prism","icon":"M2 12H8L12 3L18 19H6L8 12M15 12L22 7M16 14L22 14M17 16L22 21","palette":["#111d36","#358bb8","#c77ae8","#fff1c8"],"version":1,"source":"GS App Labs original procedural shader — Optical transmission and dispersive refraction through a glass prism","license":"MIT","input":"frequency-waveform"},{"id":"ferrofluid","label":"Ferrofluid","icon":"M12 2L14 8L20 5L17 11L22 14L15 15L12 22L9 15L2 14L7 11L4 5L10 8Z","palette":["#111921","#354c59","#90c4d2","#f8e9ba"],"version":1,"source":"GS App Labs original procedural shader — Magnetically deformed reflective liquid surface with radial Rosensweig-like peaks","license":"MIT","input":"frequency-waveform"},{"id":"sonicMechanism","label":"Sonic Mechanism","icon":"M12 3V6M12 18V21M3 12H6M18 12H21M5 5L7 7M17 17L19 19M19 5L17 7M7 17L5 19M12 7A5 5 0 1 1 11.99 7","palette":["#161b23","#7e6345","#c9a46c","#b4d8e6"],"version":1,"source":"GS App Labs original procedural shader — Meshing mechanical gear train with engraved metal and audio-driven rotation","license":"MIT","input":"frequency-waveform"}].map(x=>Object.freeze({...x,palette:Object.freeze(x.palette)})));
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

   if(['cymaticPlate','spectralPrism','ferrofluid','sonicMechanism'].includes(mode))p=Array.from({length:4},(_,i)=>p[i%p.length]);
   // Distinct reduced-quality CPU paths: preserve the defining mechanism,
   // not an unrelated legacy animation. Each has bounded drawing work.
   if(mode==='cymaticPlate'){
    const s=base*.88,x0=cx-s/2,y0=cy-s/2;
    const g=c.createLinearGradient(x0,y0,x0+s,y0+s);g.addColorStop(0,p[0]);g.addColorStop(.5,p[1]);g.addColorStop(1,p[0]);c.fillStyle=g;c.fillRect(x0,y0,s,s);
    c.strokeStyle=p[2];c.lineWidth=Math.max(.6,s/180);c.strokeRect(x0,y0,s,s);
    for(let y=0;y<45;y++)for(let x=0;x<45;x++){const u=x/44,v=y/44,a=Math.sin(5*Math.PI*u)*Math.sin(3*Math.PI*v)-Math.sin(3*Math.PI*u)*Math.sin(5*Math.PI*v),b=Math.sin(7*Math.PI*u)*Math.sin(4*Math.PI*v)-Math.sin(4*Math.PI*u)*Math.sin(7*Math.PI*v),m=.5+.5*Math.sin(phase*2+bass*3),n=Math.abs(a*(1-m)+b*m);if(n<.22){c.fillStyle=rgba(p[3],.3+.7*(1-n/.22));c.fillRect(x0+u*s,y0+v*s,Math.max(1,s/100),Math.max(1,s/100));}}return;
   }
   if(mode==='spectralPrism'){
    const s=base*.43,tip=[cx,cy-s],a=[cx-s*.86,cy+s*.57],b=[cx+s*.86,cy+s*.57];
    const g=c.createLinearGradient(a[0],a[1],tip[0],tip[1]);g.addColorStop(0,rgba(p[1],.2));g.addColorStop(.6,rgba(p[2],.55));g.addColorStop(1,rgba(p[3],.75));
    c.beginPath();c.moveTo(...tip);c.lineTo(...a);c.lineTo(...b);c.closePath();c.fillStyle=g;c.fill();c.strokeStyle=p[3];c.lineWidth=Math.max(1,s/90);c.stroke();
    line([[0,cy+s*.12],[cx-s*.3,cy],[cx+s*.3,cy+s*.15]],rgba(p[3],.9),Math.max(1,s*.025));
    for(let i=0;i<6;i++){const y=cy+s*.15+(w-cx-s*.3)*(.03+i*.05)*(1+bass*.3);line([[cx+s*.3,cy+s*.15],[w,y]],'hsla('+i*50+',85%,70%,0.8)',Math.max(1,s*.025));}return;
   }
   if(mode==='ferrofluid'){
    const r=base*.38,points=[];for(let i=0;i<=180;i++){const a=i/180*Math.PI*2,k=r*(.83+.18*Math.pow(.5+.5*Math.cos(a*9+phase),6)*(1+bass));points.push([cx+k*Math.cos(a),cy+k*Math.sin(a)]);}
    const g=c.createRadialGradient(cx-r*.26,cy-r*.29,0,cx,cy,r*1.15);g.addColorStop(0,p[3]);g.addColorStop(.18,p[2]);g.addColorStop(.42,p[0]);g.addColorStop(.65,p[1]);g.addColorStop(.9,p[2]);g.addColorStop(1,p[0]);c.beginPath();points.forEach(([x,y],i)=>i?c.lineTo(x,y):c.moveTo(x,y));c.closePath();c.fillStyle=g;c.fill();c.strokeStyle=rgba(p[3],.7);c.stroke();return;
   }
   if(mode==='sonicMechanism'){
    const r=Math.min(base*.225,w*.18);for(let k=0;k<3;k++){const x=cx+r*(k===0?-1.56:k===1?.156:1.49),y=cy,rr=r*(k===0?1:k===1?.875:.646),teeth=k===0?18:k===1?16:12,a=(k===1?-1:1)*phase*(1+bass)*18/teeth;c.save();c.translate(x,y);c.rotate(a);const g=c.createLinearGradient(-rr,-rr,rr,rr);g.addColorStop(0,p[1]);g.addColorStop(.4,p[3]);g.addColorStop(.56,p[2]);g.addColorStop(1,p[0]);c.fillStyle=g;c.beginPath();for(let i=0;i<teeth*4;i++){const theta=i/(teeth*4)*Math.PI*2,rad=rr*(i%4===0||i%4===3?.85:1);i?c.lineTo(rad*Math.cos(theta),rad*Math.sin(theta)):c.moveTo(rad*Math.cos(theta),rad*Math.sin(theta));}c.closePath();c.moveTo(rr*.57,0);c.arc(0,0,rr*.57,0,Math.PI*2,true);c.fill('evenodd');for(let i=0;i<6;i++){const th=i*Math.PI/3;c.lineWidth=Math.max(1,rr*.10);c.strokeStyle=p[2];c.beginPath();c.moveTo(Math.cos(th)*rr*.2,Math.sin(th)*rr*.2);c.lineTo(Math.cos(th)*rr*.6,Math.sin(th)*rr*.6);c.stroke();}c.strokeStyle=p[3];c.lineWidth=Math.max(1,rr*.035);c.beginPath();c.arc(0,0,rr*.23,0,Math.PI*2);c.stroke();c.restore();}return;
   }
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

 // R5 quality pass: original fragment programs for three EXISTING modes.
 // One lazily allocated, bounded surface per existing renderer; no scheduler,
 // audio reader, texture download, duplicate mode or new dependency.
 const cinematicModes=Object.freeze(['plasma','tunnel','kaleidoscope','cymaticPlate','spectralPrism','ferrofluid','sonicMechanism','bars','wave','waterfall','frequencyTerrain','circular','mirrorBars','dualWave','battery','particles','starfield','fireworks','rain','bubbles','spiral','ribbon','pulseRings','gridWave','vortex','sunburst','stereoConstellation','auroraRibbons','harmonicLattice','cinematicOrbit']);
 const cinematicPalettes=Object.freeze({
  plasma:Object.freeze(['#102448','#146aaf','#3edcde','#ffca75']),
  tunnel:Object.freeze(['#071c32','#176d88','#fa7858','#ffe2b7']),
  kaleidoscope:Object.freeze(['#2a194f','#bb459c','#25e8b3','#ffdf81']),
  cymaticPlate:Object.freeze(["#171e28","#946d3c","#edbc6c","#fff2c8"]),
  spectralPrism:Object.freeze(["#111d36","#358bb8","#c77ae8","#fff1c8"]),
  ferrofluid:Object.freeze(["#111921","#354c59","#90c4d2","#f8e9ba"]),
  sonicMechanism:Object.freeze(["#161b23","#7e6345","#c9a46c","#b4d8e6"]),
  bars:Object.freeze(["#122137","#296f9b","#56dfe3","#f3dfaa"]),
  wave:Object.freeze(["#10283e","#197ca9","#72e5df","#e9fff7"]),
  waterfall:Object.freeze(["#13243c","#247caa","#2bc7d7","#fff0a1"]),
  frequencyTerrain:Object.freeze(["#12314b","#247ba0","#4ee0db","#e8faff"]),
  circular:Object.freeze(["#15293d","#257ba9","#70e7dc","#f9e3ac"]),
  mirrorBars:Object.freeze(["#182638","#4166b1","#6fe9eb","#e4b7f4"]),
  dualWave:Object.freeze(["#13283a","#2e75a0","#67efc3","#ffd6a0"]),
  battery:Object.freeze(["#15262d","#35796a","#80dbad","#ffe49a"]),
  particles:Object.freeze(["#20213b","#7566b5","#69cce3","#ffe8ba"]),
  starfield:Object.freeze(["#0b1937","#4777c7","#a1b9ff","#fff1d2"]),
  fireworks:Object.freeze(["#281a44","#be4777","#ffab52","#fff1c9"]),
  rain:Object.freeze(["#112c42","#4187a8","#8cc8d8","#e7fbff"]),
  bubbles:Object.freeze(["#1b3148","#508fa9","#b991e6","#f5eefe"]),
  spiral:Object.freeze(["#151f3b","#6655aa","#68deed","#fff0bb"]),
  ribbon:Object.freeze(["#182638","#5163aa","#74c9e8","#ffe3cc"]),
  pulseRings:Object.freeze(["#14223a","#506fd0","#68ead8","#fff5ba"]),
  gridWave:Object.freeze(["#101e33","#3e6ba2","#69d9d4","#c9edff"]),
  vortex:Object.freeze(["#15132b","#75459a","#ed875b","#fff1d2"]),
  sunburst:Object.freeze(["#32192a","#bd4e35","#ffa844","#fff4cb"]),
  stereoConstellation:Object.freeze(["#202d52","#7e9bf9","#78f7c7","#e8fff8"]),
  auroraRibbons:Object.freeze(["#103b45","#21b7a3","#a0f4bd","#a98cfa"]),
  harmonicLattice:Object.freeze(["#22345c","#6788f2","#bd94ff","#f6e8ff"]),
  cinematicOrbit:Object.freeze(["#172744","#487bcf","#ffb65c","#fff2d6"])
 });
 const shaderVertex='#version 300 es\nvoid main(){vec2 p=vec2(float((gl_VertexID<<1)&2),float(gl_VertexID&2));gl_Position=vec4(p*2.0-1.0,0.0,1.0);}';
 const shaderFragment=`#version 300 es
precision highp float;
uniform vec2 size;
uniform float time;
uniform vec4 audio;
uniform vec3 palette[4];
uniform int mode;
uniform highp sampler2D signalMap;
uniform int historyHead;
uniform int historyCount;
uniform highp sampler2D stereoMap;
uniform int stereoReady;
uniform highp sampler2D previousFrame;
uniform int feedbackReady;
uniform vec2 feedbackFlow;
out vec4 outColor;
const float PI=3.14159265359;
mat2 rot(float a){float c=cos(a),s=sin(a);return mat2(c,-s,s,c);}
float hash(vec2 p){return fract(sin(dot(p,vec2(127.1,311.7)))*43758.5453);}
float noise(vec2 p){vec2 i=floor(p),f=fract(p);f=f*f*(3.-2.*f);return mix(mix(hash(i),hash(i+vec2(1,0)),f.x),mix(hash(i+vec2(0,1)),hash(i+vec2(1)),f.x),f.y);}
float fbm(vec2 p){float v=0.,a=.5;for(int i=0;i<5;i++){v+=a*noise(p);p=rot(.61)*p*2.03+vec2(5.1,1.7);a*=.5;}return v;}
vec3 ramp(float t){t=clamp(t,0.,1.);return t<.34?mix(palette[0]*.15,palette[1],t/.34):t<.67?mix(palette[1],palette[2],(t-.34)/.33):mix(palette[2],mix(palette[3],vec3(1),.6),(t-.67)/.33);}
// Bounded signed-distance surface for a stylised ferrofluid sample.
float softUnion(float a,float b,float k){float h=clamp(.5+.5*(b-a)/k,0.,1.);return mix(b,a,h)-k*h*(1.-h);}
float spike(vec3 p,float h,float r){float y=clamp(p.y/h,0.,1.);return max(max(-p.y,p.y-h),(length(p.xz)-mix(r,.018,pow(y,.7)))*.65)-.012;}
float fluidSurface(vec3 v,float t,float bass,float mid){
 float rr=length(v.xz),a=atan(v.z,v.x);
 float disk=length(max(vec2(rr-.77,abs(v.y+.095)-.08),0.))+min(max(rr-.77,abs(v.y+.095)-.08),0.)-.055;
 float angle=mod(a+t*.20+PI/9.,2.*PI/9.)-PI/9.;
 vec2 folded=vec2(rr*cos(angle)-.49,rr*sin(angle));
 float ring=spike(vec3(folded.x,v.y+.035,folded.y),.36+.32*bass+.09*sin(t*1.1+a*3.),.14+.025*mid);
 float center=spike(vec3(v.x,v.y+.035,v.z),.43+.32*mid+.09*sin(t*.9),.21);
 return softUnion(softUnion(disk,ring,.07),center,.10);
}
// Real frequency and time-domain samples, not inferred from aggregate energy.
float inputSample(float x,int row){float at=clamp(x,0.,1.)*1023.;int a=int(floor(at));return mix(texelFetch(signalMap,ivec2(a,row),0).r,texelFetch(signalMap,ivec2(min(a+1,1023),row),0).r,fract(at));}
float historySample(float x,int age){if(age<0||age>=historyCount)return 0.;int row=2+(historyHead-1-age+32)%32;float at=clamp(x,0.,1.)*127.;int a=int(floor(at));return mix(texelFetch(signalMap,ivec2(a,row),0).r,texelFetch(signalMap,ivec2(min(a+1,127),row),0).r,fract(at));}
float spectrumBand(float index){float s=0.;for(int i=0;i<16;i++)s+=texelFetch(signalMap,ivec2(int(index)*16+i,0),0).r;return s/16.;}
void main(){
 vec2 uv=gl_FragCoord.xy/size,p=(2.*gl_FragCoord.xy-size)/min(size.x,size.y);
 float bass=audio.x,mid=audio.y,high=audio.z,wave=audio.w;
 float t=time;vec3 col=vec3(0);float opacity=0.;
 if(mode==0){
   // Continuous advected, multi-octave ionized field with fine filaments.
   vec2 q=p*(2.15+.6*bass);q+=vec2(.2*t,-.14*t);
   vec2 d=vec2(fbm(q+vec2(1.7,.32*t)),fbm(q+vec2(8.3,-.25*t)));
   vec2 r=vec2(fbm(q+3.5*d+vec2(0,4.2)),fbm(q+3.*d+vec2(6.7,1.5)));
   float n=fbm(q+4.*r);float fold=abs(sin(11.*n+2.*r.x+1.4*wave));
   float filament=exp(-fold*(6.+8.*high)),core=pow(clamp(n*1.25,0.,1.),2.5);
   float fall=exp(-.20*dot(p,p)),energy=.32+.68*bass;
   col=ramp(clamp(.08+.77*n+.2*mid,0.,1.))*(.32+2.0*core);
   col+=ramp(.82+.16*high)*filament*(.55+1.65*energy);
   opacity=clamp((.22+core*1.12+filament*.62)*fall,0.,.96);
 }else if(mode==1){
   // Perspective flight through a continuous faceted corridor. The
   // cylindrical UV is sampled in inverse depth, not drawn as flat rings.
   vec2 v=p-vec2(.12*sin(t*.4),.09*cos(t*.57));
   float radius=max(.075,length(v)),theta=atan(v.y,v.x);
   float z=1./radius;float travel=z*1.5+t*(.85+.9*bass);
   float sector=theta/PI*8.+.18*sin(z*.9+t*.5);
   vec2 cell=vec2(sector,travel);vec2 f=fract(cell),id=floor(cell);
   float edge=min(min(f.x,1.-f.x),min(f.y,1.-f.y));
   float wire=exp(-edge*(28.+20.*high));
   float bevel=smoothstep(.02,.18,edge)*(1.-smoothstep(.2,.48,edge));
   float light=.25+.75*pow(max(0.,cos(theta-1.2+sin(t*.3))),2.);
   float pulse=.35+.65*pow(.5+.5*cos(travel*1.05-2.*t),4.);
   float nearMask=smoothstep(.05,.21,radius),farLight=exp(-z*.16);
   vec3 material=ramp(.21+.48*hash(vec2(mod(id.x,16.),id.y))+.12*mid);
   col=material*(.30+1.15*bevel*light)+ramp(.86)*wire*pulse*(.75+1.6*bass);
   col*=sqrt(farLight)*(.75+.5*light);
   float vanishing=exp(-radius*radius*65.)*(.48+.52*wave);
   col+=palette[3]*vanishing;
   opacity=clamp((.32+.58*wire+.55*bevel)*nearMask*sqrt(farLight)+vanishing,0.,.97);
 }else if(mode==2){
   // Mirrored crystalline facets: triangular cells, colored refraction
   // and anisotropic edge reflections, not a second tunnel or plasma.
   float r=length(p),a=atan(p.y,p.x)+t*.22;
   float wedge=PI/6.;a=abs(mod(a+wedge,2.*wedge)-wedge);
   vec2 q=vec2(cos(a),sin(a))*r*(5.2+1.8*mid);
   q=rot(.15*sin(t*.7))*q; q+=vec2(.13*sin(t),.13*cos(t));
   vec2 lattice=vec2(q.x+q.y*.57735,q.y*1.1547),cell=floor(lattice),f=fract(lattice);
   float diag=abs(1.-f.x-f.y),edge=min(min(f.x,1.-f.x),min(min(f.y,1.-f.y),diag*.707));
   float facet=step(1.,f.x+f.y);float rnd=hash(cell+facet*vec2(13.7,4.3));
   float ray=pow(max(0.,cos(a*12.+t*.55+r*2.)),8.);
   float spec=pow(max(0.,cos((f.x-f.y)*2.8+3.*rnd+t*.4)),12.);
   float outline=exp(-edge*(34.+18.*high));
   col=ramp(fract(.78*rnd+.32*r+.13*sin(t*.5)+.2*bass))*(.35+1.4*spec+.9*ray);
   col+=ramp(.92)*outline*(.6+1.25*high);
   float aperture=1.-smoothstep(.83,1.45,r);
   opacity=clamp(aperture*(.40+.55*spec+.4*outline+.24*ray),0.,.96);
 }else if(mode==3){
   // Chladni plate: eigenmode interference, granular nodal deposits and brushed metal.
   vec2 q=rot(.09*sin(t*.4))*p;
   float plate=max(abs(q.x),abs(q.y));float border=1.-smoothstep(.97,.985,plate);
   vec2 xy=(q+1.)*.5;
   float mixMode=.5+.5*sin(t*.8+mid*3.);
   float f1=sin(5.*PI*xy.x)*sin(3.*PI*xy.y)-sin(3.*PI*xy.x)*sin(5.*PI*xy.y);
   float f2=sin(7.*PI*xy.x)*sin(4.*PI*xy.y)-sin(4.*PI*xy.x)*sin(7.*PI*xy.y);
   float displacement=mix(f1,f2,mixMode*.8)+.22*bass*sin(2.*PI*xy.x)*sin(6.*PI*xy.y);
   float nodes=exp(-abs(displacement)*(19.+12.*high));
   float grit=hash(floor(q*size.y*.48)),grain=pow(grit,5.);
   float brush=.78+.22*sin(q.y*size.y*1.6+noise(q*180.)*2.);
   float edge=exp(-abs(plate-.94)*150.);
   float heat=nodes*(.4+1.6*grain)*(.6+1.2*bass);
   col=palette[0]*(.4+.45*brush)+palette[1]*.17*brush;
   col+=ramp(.42+.50*grain)*heat+palette[3]*edge*.75;
   col+=palette[2]*exp(-abs(displacement)*4.)*.18*mid;
   opacity=border*(.48+.48*max(nodes,edge));
 }else if(mode==4){
   // Glass prism: a single incident beam, triangular material, six dispersive rays.
   vec2 q=p;float a=.18+.10*sin(t*.7)+.08*bass;q=rot(a)*q;
   vec2 top=vec2(0.,.72),left=vec2(-.65,-.42),right=vec2(.65,-.42);
   float d=max(-q.y-.42,max((q.y-.72)*.495+q.x*.869,(q.y-.72)*.495-q.x*.869));
   float glass=1.-smoothstep(-.012,.012,d),rim=exp(-abs(d)*95.);
   float incidence=exp(-abs(q.y+.12+q.x*.10)*(42.+high*26.))*step(q.x,-.32);
   vec3 dispersion=vec3(0);float rays=0.;
   for(int i=0;i<6;i++){
     float fi=float(i),angle=-.05-.12*fi-.09*mid*sin(t*.55+fi*.5);
     float beamY=-.16+(q.x-.17)*angle;
     float ray=exp(-abs(q.y-beamY)*(39.+12.*high))*smoothstep(.10,.48,q.x)*exp(-max(q.x-.4,0.)*.6);
     vec3 spectral=.5+.5*cos(vec3(0.,2.094,4.189)+fi*.88);
     dispersion+=ray*mix(spectral,ramp(fi/5.),.30);rays+=ray;
   }
   float internalRay=exp(-abs(q.y+.16-.15*q.x)*56.)*glass;
   float bevel=glass*exp(-abs(d+.04)*39.);
   float sheen=glass*pow(.5+.5*cos(9.*q.x-4.*q.y+t*.5),7.);
   col=palette[0]*glass*.5+palette[2]*(glass*.22+sheen*.7)+palette[3]*(rim*1.15+bevel*.55+incidence*(.8+bass)+internalRay*.75);
   col+=dispersion*(.75+1.4*mid);
   opacity=clamp(glass*.43+rim*.82+incidence*.9+rays*.72+internalRay*.4,0.,.96);
 }else if(mode==5){
   // Bounded 3D distance-field raymarch. Actual occluding peaks, finite-difference
   // surface normals, environment strips and a soft contact shadow.
   vec3 target=vec3(0.,.16,0.),eye=vec3(1.7,1.65,2.7),fw=normalize(target-eye),rt=normalize(cross(fw,vec3(0,1,0))),up=cross(rt,fw);
   vec3 origin=eye+(rt*p.x+up*p.y)*.96,dir=fw;
   float travel=0.;vec3 pos=origin;bool hit=false;
   for(int i=0;i<64;i++){pos=origin+dir*travel;float d=fluidSurface(pos,t,bass,mid);if(d<.003){hit=true;break;}travel+=max(.006,d*.8);if(travel>6.)break;}
   if(hit){
    const float e=.004;vec3 n=normalize(vec3(fluidSurface(pos+vec3(e,0,0),t,bass,mid)-fluidSurface(pos-vec3(e,0,0),t,bass,mid),fluidSurface(pos+vec3(0,e,0),t,bass,mid)-fluidSurface(pos-vec3(0,e,0),t,bass,mid),fluidSurface(pos+vec3(0,0,e),t,bass,mid)-fluidSurface(pos-vec3(0,0,e),t,bass,mid)));
    vec3 refl=reflect(dir,n);float fres=pow(1.-clamp(dot(n,-dir),0.,1.),4.);
    float strip=pow(max(0.,1.-abs(refl.x+.24)),20.)*smoothstep(-.8,.7,refl.y);
    float strip2=pow(max(0.,1.-abs(refl.z-.40)),25.)*smoothstep(-.4,.8,refl.y);
    float spec=pow(max(0.,dot(n,normalize(vec3(-.6,.9,.4)-dir))),34.);
    float sky=.5+.5*refl.y,occlusion=.45+.55*clamp((pos.y+.14)*3.,0.,1.);
    col=(palette[0]*.45+palette[1]*(.3+sky*.9)+palette[2]*(strip*1.9+fres*.5)+palette[3]*(strip2*1.25+spec*(1.+high)))*occlusion;
    opacity=.96;
   }else{float ground=-(origin.y+.19)/dir.y;vec3 g=origin+dir*ground;float shadow=exp(-dot(g.xz,g.xz)*3.3);col=palette[0]*.22;opacity=shadow*.36;}

 }else if(mode==6){
   // Three gears in a serial train: tooth pitch ratios, alternate spin,
   // no impossible closed odd-gear loop, all tips inside the viewport.
   vec2 view=p*max(1.,1.18/(size.x/min(size.x,size.y)));view.y-=.03;
   vec3 metal=vec3(0);float cover=0.;
   for(int i=0;i<3;i++){
     vec2 center=vec2(i==0?-.75:i==1?.075:.715,0.);
     float radius=i==0?.48:i==1?.42:.31,teeth=i==0?18.:i==1?16.:12.;
     vec2 q=view-center;float rr=length(q)/radius,aa=atan(q.y,q.x);
     float spin=(i==1?-1.:1.)*t*(.55+.5*bass)*(18./teeth)+(i==1?PI/teeth:0.);
     float tooth=.5+.5*cos((aa+spin)*teeth);
     float outer=.89+.11*smoothstep(.22,.62,tooth);
     float disc=1.-smoothstep(outer-.012,outer+.012,rr);
     float hub=smoothstep(.14,.20,rr),spoke=pow(abs(cos((aa+spin)*3.)),5.);
     float solid=disc*max(1.-smoothstep(.27,.34,rr),max(smoothstep(.64,.70,rr),smoothstep(.25,.55,spoke)))*hub;
     float groove=exp(-abs(fract(rr*18.)-.5)*36.);
     float edge=exp(-abs(rr-outer)*95.)+exp(-abs(rr-.22)*95.)+exp(-abs(rr-.70)*80.);
     float anis=.5+.5*cos(aa*2.-.7),brushed=.85+.15*sin(rr*size.y*1.5+hash(floor(q*90.))*3.);
     float boltAngle=mod(aa+spin+PI/3.,2.*PI/3.)-PI/3.;float bolt=exp(-length(vec2(rr-.80,boltAngle*.80))*80.);
     float bevel=clamp((outer-rr)*24.,0.,1.),light=.55+.45*cos(aa-.8);
     vec3 alloy=mix(palette[1],palette[2],anis)*brushed*(.48+.43*groove+.42*mid)*(.6+.4*bevel);
     alloy+=palette[3]*(edge*(.5+.7*high)*light+pow(anis,20.)*.4+bolt*.65);
     metal=mix(metal,alloy,solid);cover=max(cover,solid);
   }
   col=metal;opacity=clamp(cover*.96,0.,.96);

 }else if(mode==7){
   // Precision 64-band spectrum: exact bin groups, beveled luminous
   // columns, subtle machined face and signal-dependent reflections.
   float x=clamp((uv.x-.035)/.93,0.,.99999)*64.;float band=floor(x),u=fract(x);
   float value=spectrumBand(band);float height=.035+.82*value;
   float y=uv.y-.08;float side=min(u-.13,.87-u);
   float d=max(-side,max(-y,y-height));
   float body=1.-smoothstep(-.012,.025,d);
   float bevel=clamp(side*10.,0.,1.)*clamp((height-y)*25.,0.,1.);
   float face=.60+.40*pow(.5+.5*cos(u*6.283),2.);
   float seg=.82+.18*smoothstep(.15,.55,fract(y*35.));
   float top=exp(-abs(y-height)*135.)*smoothstep(.10,.19,u)*(1.-smoothstep(.81,.90,u));
   float halo=exp(-max(d,0.)*38.)*exp(-abs(y-height*.60)*1.3);
   float glint=.75+.25*cos(t*2.7-band*.12-y*4.);
   vec3 tint=ramp(clamp(.15+.65*value+.14*band/63.,0.,1.));
   col=tint*body*(.45+.70*bevel)*face*seg+palette[3]*top*(.55+value)*glint+tint*halo*.17;
   float grid=exp(-abs(fract(y*10.)-.5)*95.)*.10*step(0.,y)*step(y,.86);
   col+=palette[1]*grid;opacity=clamp(body*(.6+.35*value)+halo*.13+top*.3+grid,0.,.96)*smoothstep(0.,.025,uv.x)*(1.-smoothstep(.975,1.,uv.x));
 }else if(mode==8){
   // Oscilloscope: actual time-domain trace, not an FFT-driven sine.
   // Narrow phosphor core plus optical bloom; faint graticule remains at silence.
   float x=clamp((uv.x-.035)/.93,0.,1.),v=inputSample(x,1);
   float dy=abs(uv.y-(.5+(v-.50196)*.79));
   float core=exp(-dy*min(size.y*.85,650.)),glow=exp(-dy*55.);
   float sweep=.68+.32*exp(-abs(fract(x-t*.13+.5)-.5)*9.);
   float mask=smoothstep(.02,.045,uv.x)*(1.-smoothstep(.955,.98,uv.x));
   float gridX=exp(-abs(fract(x*12.)-.5)*90.),gridY=exp(-abs(fract(uv.y*8.)-.5)*90.);
   float grid=(gridX+gridY)*.065*mask,axis=exp(-abs(uv.y-.5)*300.)*.13;
   col=palette[1]*grid+palette[2]*axis+palette[2]*glow*.42*sweep+palette[3]*core*(.65+.65*sweep);
   opacity=clamp((core*.8+glow*.46+grid+axis)*mask,0.,.96);
 }else if(mode==9){
   // Time-frequency spectrogram: rows are previously observed FFT bins.
   // No duplicated future frames; unfilled history remains empty.
   float x=clamp((uv.x-.045)/.91,0.,1.),y=clamp((.92-uv.y)/.84,0.,.99999)*32.;
   int age=int(floor(y));float v=historySample(x,age);
   float grid=(exp(-abs(fract(y)-.5)*90.)+exp(-abs(fract(x*16.)-.5)*90.))*.045;
   float ready=age<historyCount?1.:0.;float panel=smoothstep(.02,.045,uv.x)*(1.-smoothstep(.955,.98,uv.x))*smoothstep(.055,.08,uv.y)*(1.-smoothstep(.92,.945,uv.y));
   vec3 heat=ramp(pow(v,.64));float textureGrain=.92+.08*hash(floor(uv*size*.6));
   float leading=exp(-abs(y-.5)*1.7)*v*(.65+.35*sin(t*4.));
   col=palette[0]*.15+heat*ready*(.10+v*1.35)*textureGrain+palette[3]*leading*.33+palette[1]*grid;
   opacity=panel*clamp(.17+ready*(.15+.65*v)+leading*.16+grid,0.,.96);
 }else if(mode==10){
   // Perspective frequency terrain: actual historical spectrum layers
   // projected into depth, occluding lit ridges and wire contours.
   vec3 terrain=vec3(0);float alpha=0.;
   for(int layer=11;layer>=0;layer--){
     float z=float(layer)/11.,span=mix(.88,.29,z),baseY=.13+.49*z;
     float x=(uv.x-.5)/span+.5;
     if(x<0.||x>1.)continue;
     int age=layer*2;float ready=age<historyCount?1.:0.;
     float spectralLevel=historySample(x,age);float left=historySample(max(0.,x-.014),age),right=historySample(min(1.,x+.014),age);
     float h=baseY+spectralLevel*mix(.36,.14,z);float floorY=baseY-.022;
     float body=step(floorY,uv.y)*(1.-smoothstep(h-.004,h+.004,uv.y))*ready;
     float edge=exp(-abs(uv.y-h)*180.)*ready;
     float light=clamp(.65+(left-right)*1.5,.18,1.);
     float vertical=exp(-abs(fract(x*24.)-.5)*65.);
     vec3 material=mix(palette[0],palette[1],1.-z)*(.42+.65*light)+palette[2]*vertical*.10;
     material+=ramp(.42+.5*spectralLevel)*pow(clamp((uv.y-floorY)/max(.02,h-floorY),0.,1.),2.)*.40;
     terrain=mix(terrain,material,body*.94);terrain+=palette[3]*edge*(.38+.52*spectralLevel)*(.83+.17*cos(t*3.-z*5.));
     alpha=max(alpha,body*.82+edge*.24);
   }
   col=terrain;opacity=clamp(alpha,0.,.96);
 }else if(mode==11){
   // Radial spectrum: 90 independent frequency sectors, instrument bezel,
   // directional emissive facets and engraved concentric calibration rings.
   float r=length(p),angle=fract(atan(p.y,p.x)/(2.*PI)+.25);
   float sector=angle*90.,idx=floor(sector),u=fract(sector);
   float value=inputSample((idx+.5)/90.,0),inner=.35,outer=inner+.54*value;
   float angularGap=min(u-.16,.84-u)*max(r,.25)*.069813;
   float d=max(-angularGap,max(inner-r,r-outer));
   float body=1.-smoothstep(-.001,.0035,d);
   float bevel=clamp(angularGap*230.,0.,1.)*clamp((outer-r)*65.,0.,1.);
   float tip=exp(-abs(r-outer)*190.)*step(.16,u)*step(u,.84);
   float face=.68+.32*cos(u*PI),glow=exp(-max(d,0.)*76.);
   float bezel=(1.-smoothstep(.335,.34,r))*smoothstep(.270,.278,r);
   float groove=exp(-abs(r-.29)*220.)+exp(-abs(r-.326)*220.);
   float dial=exp(-abs(r-.58)*220.)+exp(-abs(r-.79)*220.);
   float ticks=step(.88,fract(angle*90.))*smoothstep(.914,.92,r)*(1.-smoothstep(.95,.96,r));
   float light=.55+.45*cos(atan(p.y,p.x)-.9);
   vec3 tint=ramp(clamp(.15+.65*value+.14*idx/89.,0.,1.));
   col=palette[0]*bezel*(.45+.7*light)+palette[2]*groove*.23+palette[1]*(dial*.15+ticks*.42);
   col+=tint*(body*(.38+.96*bevel)*face+glow*.23)+palette[3]*tip*(.65+.65*value);
   opacity=clamp(body*.9+glow*.14+tip*.36+bezel*.88+groove*.18+dial*.14+ticks*.40,0.,.96);
 }else if(mode==12){
   // Mirrored spectrum: paired glass capsules centered on a metallic spine.
   // Both halves intentionally mirror one FFT, not separate stereo channels.
   float x=clamp((uv.x-.04)/.92,0.,.99999)*48.,idx=floor(x),u=fract(x);
   float value=inputSample((idx+.5)/48.,0),h=.012+.39*value;
   float sy=uv.y-.5,y=abs(sy),rad=.005;
   vec2 q=vec2((u-.5)*.92/48.,y)-vec2(0.,h*.5);
   vec2 boxQ=abs(q)-vec2(.0064,h*.5)+rad;
   float d=length(max(boxQ,vec2(0.)))+min(max(boxQ.x,boxQ.y),0.)-rad;
   float body=1.-smoothstep(-.001,.002,d),halo=exp(-max(d,0.)*105.);
   float cylinder=sqrt(max(0.,1.-pow(clamp((u-.5)/.35,-1.,1.),2.)));
   float reflection=exp(-abs(u-.31)*24.)*body;
   float cap=exp(-abs(y-h)*240.)*step(.16,u)*step(u,.84);
   float axial=exp(-y*12.),rib=.76+.24*cos(y*128.);
   float spine=exp(-abs(sy)*420.)+exp(-abs(y-.010)*300.)*.38;
   vec3 tint=sy>=0.?mix(palette[1],palette[2],.32+.62*value):mix(palette[1],palette[3],.22+.42*value);
   col=tint*(body*(.26+1.10*cylinder)*rib*(.64+.36*axial)+halo*.20)+palette[3]*(reflection*.4+cap*.65)+palette[2]*spine*.4;
   opacity=clamp(body*.88+halo*.12+cap*.18+spine*.40,0.,.96)*smoothstep(.015,.04,uv.x)*(1.-smoothstep(.96,.985,uv.x));
 }else if(mode==13){
   // Dual gain oscilloscope: two independently scaled views of the SAME
   // observed waveform, preserving the original non-stereo semantics.
   float x=clamp((uv.x-.045)/.91,0.,1.),v=inputSample(x,1)-.50196;
   float y=uv.y,upper=.73+.40*v,lower=.27+.24*v;
   float d1=abs(y-upper),d2=abs(y-lower);
   float fine=min(size.y*.85,650.);
   float beam1=exp(-d1*fine),beam2=exp(-d2*fine),glow1=exp(-d1*65.),glow2=exp(-d2*65.);
   float xGrid=exp(-abs(fract(x*12.)-.5)*130.);
   float yGrid=exp(-abs(fract(y*16.)-.5)*140.);
   float axis=exp(-abs(y-.73)*350.)+exp(-abs(y-.27)*350.);
   float separator=exp(-abs(y-.5)*310.);
   float sweep=.72+.28*exp(-abs(fract(x-t*.13+.5)-.5)*12.);
   float mask=smoothstep(.02,.045,uv.x)*(1.-smoothstep(.955,.98,uv.x))*smoothstep(.015,.04,y)*(1.-smoothstep(.96,.985,y));
   col=palette[0]*.15+palette[1]*(xGrid+yGrid)*.12+palette[2]*axis*.19+palette[1]*separator*.45;
   col+=palette[2]*(beam1*1.35+glow1*.36)*sweep+palette[3]*(beam2*1.22+glow2*.32)*sweep;
   opacity=mask*clamp(.055+(xGrid+yGrid)*.08+axis*.13+separator*.32+(beam1+beam2)*.75+(glow1+glow2)*.44,0.,.96);
 }else if(mode==14){
   // Segmented 32 by 12 LED meter: exact frequency-driven quantization,
   // dark unlit sockets, illuminated lenses, bevels and optical bloom.
   vec2 cell=vec2(clamp((uv.x-.045)/.91,0.,.99999)*32.,clamp((uv.y-.075)/.85,0.,.99999)*12.);
   vec2 id=floor(cell),q=fract(cell)-.5;
   float value=inputSample((id.x+.5)/32.,0),lit=step(id.y+.5,value*12.);
   vec2 boxQ=abs(q)-vec2(.39,.34)+.09;
   float d=length(max(boxQ,vec2(0.)))+min(max(boxQ.x,boxQ.y),0.)-.09;
   float lens=1.-smoothstep(-.018,.025,d),rim=exp(-abs(d)*35.);
   float bevel=clamp(-d*7.,0.,1.),hot=exp(-dot(q*vec2(3.1,3.8)+vec2(.20,-.44),q*vec2(3.1,3.8)+vec2(.20,-.44)));
   float halo=exp(-max(d,0.)*16.)*lit;
   float level=id.y/11.;vec3 tint=ramp(.22+.74*level);
   float glint=.92+.08*cos(t*3.+id.x*.18);
   col=palette[0]*(.45+.45*bevel)*lens+palette[1]*rim*.16;
   col+=tint*lit*(lens*(.52+.95*bevel+hot*.48)*glint+halo*.26)+palette[3]*rim*lit*.38;
   float mask=smoothstep(.025,.045,uv.x)*(1.-smoothstep(.955,.975,uv.x))*smoothstep(.045,.075,uv.y)*(1.-smoothstep(.925,.955,uv.y));
   opacity=mask*clamp(lens*(.32+.56*lit)+rim*.14+halo*.18,0.,.96);
 }else if(mode==15){
   // Luminous motes in three depth planes. Advected upward, with
   // depth-of-field, individual lifetimes and emissive dust highlights.
   vec3 lightSum=vec3(0);float cover=0.;
   for(int layer=0;layer<3;layer++){
     float z=float(layer),density=3.0+z*2.9;
     vec2 q=p*density-vec2(.16*sin(t*.4+z),t*(.22+.12*z)*(1.+bass));
     vec2 root=floor(q-.5);
     for(int iy=0;iy<2;iy++)for(int ix=0;ix<2;ix++){
       vec2 cell=root+vec2(float(ix),float(iy));float rnd=hash(cell+z*19.7);
       if(rnd<.43)continue;
       vec2 center=cell+.20+.60*vec2(hash(cell+vec2(12.1,z*7.)),hash(cell+vec2(4.5,z*13.)));
       center.x+=.12*sin(t*.7+rnd*12.+z);
       float radius=mix(.035,.18,pow(hash(cell+z*3.+4.7),2.))*(1.+.45*bass);
       float d=length(q-center),focus=layer==1?1.:.54;
       float core=exp(-pow(d/max(.013,radius*.48),2.)*2.2*focus);
       float bokeh=exp(-abs(d-radius)*mix(13.,48.,focus))*.10;
       float bloom=exp(-d*d/max(.003,radius*radius*4.))*.45;
       float life=.45+.55*pow(.5+.5*sin(t*.95+rnd*25.4),2.);
       float sparkle=pow(.5+.5*cos((q.x-center.x)*85.+(q.y-center.y)*63.),8.)*core*.25;
       float intensity=(core*2.15+bokeh+bloom*.85+sparkle)*life*(.38+.85*mid);
       vec3 tint=mix(ramp(.40+.55*rnd),palette[3],core*.48);
       lightSum+=tint*intensity*(.56+.22*z);
       cover=max(cover,intensity*.67);
     }
   }
   col=lightSum*1.55;opacity=clamp(pow(cover,.72),0.,.94);
 }else if(mode==16){
   // Perspective star flight: logarithmic inverse-depth star distribution,
   // moving outwards at different distances; no luminous corridor geometry.
   float r=max(.018,length(p)),a=fract(atan(p.y,p.x)/(2.*PI)+.5);
   float angular=a*176.,depth=log(r)*7.5-t*(.75+1.15*bass);
   vec2 cell=vec2(floor(angular),floor(depth));vec2 f=fract(vec2(angular,depth));
   float rnd=hash(vec2(mod(cell.x,176.),cell.y));
   float center=.15+.70*hash(cell+vec2(17.3,9.));
   float along=.14+.72*hash(cell+vec2(8.7,31.));
   float dx=(f.x-center)*r*6.283185/176.,dy=(f.y-along)*r/7.5;
   float width=mix(.0007,.0038,pow(rnd,4.))*(.62+.58*r);
   float star=exp(-dot(vec2(dx,dy),vec2(dx,dy))/max(width*width,.0000001)*2.1);
   float streak=exp(-abs(dx)/max(.0005,width*.65))*exp(-abs(dy)/max(.001,width*(2.+6.*bass)));
   float glare=exp(-length(vec2(dx,dy))/max(.001,width*4.5))*.38;
   float emitterEnabled=step(.49,rnd)*smoothstep(.025,.12,r);
   float scint=.68+.32*cos(t*4.3+rnd*25.);
   vec3 tint=mix(ramp(.43+.5*rnd),palette[3],star*.65);
   col=tint*(star*2.5+streak*.82+glare*.85)*emitterEnabled*scint*(.65+1.15*high);
   opacity=clamp(pow((star*.94+streak*.60+glare*.36)*emitterEnabled,.72),0.,.96);
 }else if(mode==17){
   // Ballistic fireworks: discrete launch/burst cycles, gravity and drag.
   // Frequency energy controls visible emission; silence is not a fake beat.
   vec3 lightSum=vec3(0);float cover=0.,emission=smoothstep(.025,.26,bass);
   for(int k=0;k<4;k++){
     float fi=float(k),clock=t*(.72+.05*fi)+.42+.18*fi;
     float cycle=floor(clock),age=fract(clock),rnd=hash(vec2(fi+4.,cycle+7.));
     vec2 origin=vec2(-1.04+fi*.69+(rnd-.5)*.24,.06+.44*hash(vec2(fi+15.,cycle+2.)));
     vec2 q=p-origin+vec2(0.,age*age*.48);
     float r=length(q),a=atan(q.y,q.x),sector=(a+PI)/(2.*PI)*34.;
     float rayID=floor(sector),phaseRay=fract(sector)-.5;
     float v=.58+.42*hash(vec2(rayID+fi*43.,cycle));
     float radius=(.13+.54*(1.-exp(-3.2*age)))*v*(.65+.70*bass);
     float distAngle=phaseRay*r*6.283185/34.;
     float head=exp(-length(vec2(distAngle,r-radius))*175.);
     float tailLength=(.08+.11*high)*(.45+.55*v);
     float tail=exp(-abs(distAngle)*440.)*smoothstep(radius-tailLength,radius-.015,r)*(1.-smoothstep(radius-.012,radius+.005,r));
     float sparks=pow(.5+.5*sin(r*290.+rayID*13.+fi),10.)*tail;
     float flare=exp(-length(vec2(distAngle,r-radius))*34.)*.44;
     float fade=(1.-smoothstep(.57,1.,age))*emission;
     vec3 tint=mix(ramp(fract(.27+fi*.27+rnd*.42)),palette[3],head*.55);
     float intensity=(head*2.6+tail*.85+sparks*1.05+flare)*fade;
     lightSum+=tint*intensity;cover=max(cover,intensity*.82);
   }
   col=lightSum*1.5;opacity=clamp(pow(cover,.70),0.,.96);
 }else if(mode==18){
   // Rain optics: tilted, independently advected drops in depth planes,
   // subpixel streak cores, soft light scatter and bright leading beads.
   vec3 lightSum=vec3(0);float cover=0.;
   vec2 view=rot(-.17)*p;
   for(int layer=0;layer<3;layer++){
     float z=float(layer),density=5.0+z*3.4;
     vec2 q=view*vec2(density,density*.58)+vec2(0.,t*(1.9+z*.8)*(1.+.65*bass));
     vec2 cell=floor(q),f=fract(q);float rnd=hash(cell+z*23.);
     float xpos=.12+.76*hash(cell+vec2(8.3,5.1)),yp=.18+.54*hash(cell+vec2(17.9,1.3));
     float len=.15+.35*hash(cell+vec2(4.7,12.3))+.16*mid;
     float dx=(f.x-xpos)/density,dy=(f.y-yp)/(density*.58);
     float width=.0009+.0006*z+.0008*high;
     float span=len/(density*.58);
     float taper=smoothstep(-span,-span*.62,dy)*(1.-smoothstep(.001,.012,dy));
     float core=exp(-abs(dx)/width)*taper;
     float halo=exp(-abs(dx)/(width*4.))*taper*.22;
     float bead=exp(-length(vec2(dx,dy))/(width*1.8));
     float emitterEnabled=step(.34,rnd),intensity=(core*.95+halo+bead*.7)*emitterEnabled*(.40+.25*z+.4*high);
     lightSum+=mix(palette[1],palette[3],.25+.22*z)*intensity;cover=max(cover,intensity*.86);
   }
   col=lightSum*1.35;opacity=clamp(pow(cover,.78),0.,.94);
 }else if(mode==19){
   // Rising soap bubbles: independent depth planes, thin-film interference,
   // Fresnel rims, reflected area lights and a translucent interior.
   vec3 lightSum=vec3(0);float cover=0.;
   for(int layer=0;layer<3;layer++){
     float z=float(layer),density=2.2+z*1.45;
     vec2 q=p*density-vec2(.12*sin(t*.55+z),t*(.22+.13*z)*(1.+.55*bass));
     vec2 root=floor(q-.5);
     for(int iy=0;iy<2;iy++)for(int ix=0;ix<2;ix++){
       vec2 cell=root+vec2(float(ix),float(iy));float rnd=hash(cell+z*31.);
       if(rnd<.61)continue;
       vec2 center=cell+.24+.52*vec2(hash(cell+vec2(4.1,z*3.)),hash(cell+vec2(8.9,z*6.)));
       center.x+=.13*sin(t*.95+rnd*19.);
       float radius=(.11+.22*hash(cell+7.4))*(.85+.22*mid);
       vec2 b=(q-center)/radius;float rr=length(b),aa=atan(b.y,b.x);
       float disc=1.-smoothstep(.985,1.025,rr);if(rr>1.16)continue;
       float normalZ=sqrt(max(0.,1.-rr*rr));
       float fres=pow(1.-normalZ,2.1),rim=exp(-abs(rr-.985)*36.);
       float film=.5+.5*cos(13.*normalZ+aa*2.2+rnd*6.28+t*.6);
       vec3 hue=.52+.48*cos(vec3(0.,2.094,4.189)+film*5.2+aa*.65);
       vec3 tint=mix(mix(palette[1],palette[2],film),hue,.70);
       float shine=exp(-dot((b-vec2(-.37,.43))*vec2(5.2,9.),(b-vec2(-.37,.43))*vec2(5.2,9.)))*1.5;
       float shine2=exp(-abs(rr-.75)*21.)*pow(max(0.,cos(aa+1.0)),13.)*.48;
       float interior=disc*(.06+.11*film),edge=(fres*.48+rim*.62)*disc;
       vec3 material=tint*(edge*2.0+interior*.8)+palette[3]*(shine+shine2)*disc;
       float alpha=clamp(interior+edge*.72+(shine+shine2)*.75,0.,.94);
       lightSum=mix(lightSum,material,alpha*.85)+material*.32;cover=max(cover,alpha);
     }
   }
   col=lightSum*1.40;opacity=clamp(pow(cover,.78),0.,.96);
 }else if(mode==20){
   // Spiral: one continuous Archimedean luminous helix, frequency mapped
   // along its radius, with reflective cross-section and fine beads.
   float r=length(p),a=atan(p.y,p.x),rad=clamp(r/.94,0.,1.);
   float v=inputSample(rad,0),pitch=5.1+1.4*mid;
   float k=(a-t*.63-r*pitch*2.*PI)/(2.*PI);
   float d=abs(fract(k+.5)-.5)*2.*PI*max(r,.03);
   float width=.014+.032*v;
   float body=exp(-pow(d/width,2.)),halo=exp(-d/(width*4.));
   float bead=pow(.5+.5*cos(r*170.-t*3.),12.)*body;
   float edge=exp(-abs(d-width*.62)/.005)*body;
   float mask=smoothstep(.03,.13,r)*(1.-smoothstep(.88,.98,r));
   vec3 tint=ramp(.22+.63*v+.12*rad);
   col=tint*(body*(1.15+1.3*v)+halo*.52)+palette[3]*(bead*1.35+edge*.48);
   opacity=mask*clamp(body*.95+halo*.41+bead*.30,0.,.96);
 }else if(mode==21){
   // Ribbon: one twisting fabric band. The actual waveform bends the
   // centerline; metallic silk highlights follow the local twist.
   float x=uv.x,signal=inputSample(x,1)-.50196;
   float cy=.51+.18*sin(x*2.*PI+t*.7)+.095*signal;
   float twist=cos(x*9.-t*.8),width=(.055+.065*mid)*(.26+.74*abs(twist));
   float y=(uv.y-cy)/max(width,.012),body=1.-smoothstep(.95,1.04,abs(y));
   float normal=sqrt(max(0.,1.-y*y)),facing=.45+.55*abs(twist);
   float highlight=exp(-pow((y-.45*sin(x*8.-t*.8))*6.,2.))*body;
   float weave=.85+.15*cos(y*60.+x*430.);
   float hem=exp(-abs(abs(y)-.92)*26.)*body;
   vec3 silk=mix(palette[1],palette[2],.5+.5*twist);
   col=silk*body*(.35+.65*normal)*facing*weave+palette[3]*(highlight*.9+hem*.48);
   col+=palette[1]*exp(-abs(y)*1.5)*.11;
   opacity=clamp(body*.88+hem*.18+exp(-abs(y)*2.8)*.16,0.,.96)*smoothstep(0.,.035,x)*(1.-smoothstep(.965,1.,x));
 }else if(mode==22){
   // Pulse rings: expanding wavefronts weighted by observed bass history.
   // No artificial beat detector; empty history does not create old pulses.
   float r=length(p),a=atan(p.y,p.x),sum=0.,hot=0.;
   for(int j=0;j<8;j++){
     int age=j*4;float energy=(historySample(.012,age)+historySample(.035,age)+historySample(.058,age))/3.;
     float gate=step(.16,energy)*step(float(age+1),float(historyCount));
     float radius=(float(j)+fract(t*.9))*.118+.025;
     float d=abs(r-radius),width=.004+.012*energy;
     float wavefront=exp(-d/width),tail=exp(-d/(width*5.));
     float shade=.70+.30*cos(a*3.+float(j)*.8-t);
     sum+=(wavefront*.9+tail*.20)*gate*energy*shade*(1.-radius*.56);
     hot+=wavefront*gate*energy*energy;
   }
   float core=exp(-r*r*180.)*(.08+.5*bass);
   col=palette[1]*sum*1.2+palette[2]*sum*1.7+palette[3]*(hot*1.4+core);
   opacity=(1.-smoothstep(.90,1.08,r))*clamp(sum*1.35+core*.8,0.,.96);
 }else if(mode==23){
   // Grid wave: a connected perspective surface, projected coordinate grid
   // rather than disconnected spectrum bars or historical terrain layers.
   float depth=clamp((uv.y-.15)/.75,0.,1.);
   float scale=mix(1.0,3.8,depth),x=(uv.x-.5)*scale+.5;
   float z=depth*8.;float spectral=inputSample(clamp(x,0.,1.),0);
   float displacement=.46*spectral*sin(x*9.+z*.75-t*1.3)+.19*mid*cos(x*17.-z*.4+t);
   vec2 q=vec2(x*19.,z+displacement);
   float gx=abs(fract(q.x+.5)-.5),gy=abs(fract(q.y+.5)-.5);
   float wire=exp(-min(gx,gy)*37.),glow=exp(-min(gx,gy)*10.);
   float joint=exp(-length(vec2(gx,gy))*19.);
   float lit=.36+.64*pow(.5+.5*cos(x*9.+z*.75-t*1.3),2.);
   float mask=smoothstep(0.,.04,x)*(1.-smoothstep(.96,1.,x))*smoothstep(.11,.18,uv.y)*(1.-smoothstep(.83,.94,uv.y));
   vec3 tint=ramp(.18+.58*spectral+.15*depth);
   col=tint*(wire*(.70+1.2*lit)+glow*.27)+palette[3]*joint*.85;
   opacity=mask*clamp(wire*.8+glow*.18+joint*.18,0.,.95);
 }else if(mode==24){
   // Vortex: a sheared inward accretion flow, optically dense disk,
   // asymmetric hot inner edge and advected turbulent detail.
   vec2 q=rot(.29)*p;q.y*=1.6;
   float r=max(length(q),.025),a=atan(q.y,q.x);
   float shear=a+3.8*log(r)+t*(.55+.45*high)/sqrt(r+.12);
   float lane=.5+.5*sin(shear*3.+noise(vec2(r*18.,shear*2.))*2.3);
   float turbulence=noise(vec2(r*42.-t*.8,shear*7.));
   float gas=pow(lane,3.)*(.28+.72*turbulence);
   float inner=smoothstep(.15,.23,r),outer=1.-smoothstep(.68,1.22,r);
   float heat=exp(-pow((r-.30)/(.13+.05*bass),2.));
   float doppler=.38+.62*pow(.5+.5*cos(a+.8),2.);
   float dust=(gas+.14*pow(lane,1.4))*inner*outer*(.65+mid);
   float edge=exp(-abs(r-.218)*65.)*inner;
   col=ramp(.22+.56*heat+.13*turbulence)*dust*(.95+2.2*heat)*doppler+palette[3]*edge*(.5+bass)*doppler;
   opacity=clamp(dust*1.30+heat*inner*outer*.33+edge*.65,0.,.96);
 }else if(mode==25){
   // Sunburst: glowing stellar photosphere and 48 independent FFT-driven
   // coronal sectors. Unlike the circular meter, light radiates from a disk.
   float r=length(p),a=atan(p.y,p.x),sector=fract(a/(2.*PI)+.5)*48.;
   float v=inputSample((floor(sector)+.5)/48.,0),u=fract(sector);
   float radius=.28+.035*bass,disc=1.-smoothstep(radius-.004,radius+.004,r);
   float granule=noise(rot(t*.22)*p*95.+vec2(t*4.2,-t*3.1));
   float limb=sqrt(max(0.,1.-r*r/(radius*radius)));
   float plume=pow(sin(u*PI),5.)*(.25+.75*v)*(.74+.26*cos(a*7.+t*4.+r*15.));
   float reach=.19+.56*v,tail=exp(-max(0.,r-radius)/max(.03,reach*.34));
   float corona=plume*tail*smoothstep(radius-.014,radius+.009,r)*(1.-smoothstep(radius+reach*.78,radius+reach,r));
   float haze=exp(-max(0.,r-radius)*10.)*smoothstep(radius-.02,radius+.02,r)*.22;
   float rim=exp(-abs(r-radius)*90.);
   col=disc*ramp(.54+.36*granule)*(.65+.85*limb)+ramp(.44+.43*v)*(corona*1.35+haze)+palette[3]*rim*.9;
   opacity=clamp(disc*.96+corona*.85+haze+rim*.38,0.,.96);
 }else if(mode==26){
   // Stereo vectorscope: only actual paired L/R data can populate density.
   // The neutral axes remain visible when stereo is unavailable.
   float r=length(p),mask=1.-smoothstep(.86,.94,r);
   float axes=exp(-abs(p.x)*240.)+exp(-abs(p.y)*240.);
   float diag=exp(-abs(p.x+p.y)*170.)*.65;
   float circle=exp(-abs(r-.42)*200.)+exp(-abs(r-.82)*200.);
   float trace=0.,bloom=0.;
   if(stereoReady==1){
     vec2 st=p*.5+.5;
     trace=texture(stereoMap,st).r;
     vec2 off=vec2(2.5/256.);
     bloom=(texture(stereoMap,st+vec2(off.x,0.)).r+texture(stereoMap,st-vec2(off.x,0.)).r+texture(stereoMap,st+vec2(0.,off.y)).r+texture(stereoMap,st-vec2(0.,off.y)).r)*.25;
   }
   col=palette[1]*(axes*.26+diag*.15+circle*.14)+palette[2]*(trace*.9+bloom*.55)+palette[3]*pow(trace,.65)*.9;
   opacity=mask*clamp(axes*.36+diag*.20+circle*.18+trace*.92+bloom*.65,0.,.96);
 }else if(mode==27){
   // Aurora: tall translucent atmospheric curtains, fine field-aligned rays,
   // layered emissive haze. No opaque silk ribbon or flat bands.
   vec3 emission=vec3(0);float cover=0.;
   for(int j=0;j<5;j++){
     float z=float(j),x=uv.x;
     float v=inputSample(clamp(x*.75+z*.06,0.,1.),0);
     float fold=sin(x*(7.5+z*.6)+z*1.7+t*.37)+.33*sin(x*19.+z*.8-t*.31);
     float baseY=.27+z*.075+fold*(.065+.055*v);
     float dy=uv.y-baseY,height=.18+.20*v;
     float vertical=smoothstep(-.04,.018,dy)*exp(-max(0.,dy)/height*3.1)*(1.-smoothstep(height*.8,height*1.25,dy));
     float ray=pow(.5+.5*cos(x*(130.+z*28.)+fold*4.+t*.55),4.);
     float foot=exp(-abs(dy)*65.);
     float energy=(vertical*(.37+1.22*ray)+foot*.55)*(.42+.74*v);
     vec3 tint=mix(palette[1],palette[2],clamp(.15+dy/height+z*.10,0.,1.));
     tint=mix(tint,palette[3],smoothstep(height*.24,height*.9,dy)*.70);
     emission+=tint*energy*(.72+z*.18);cover+=energy*.65;
   }
   col=emission*1.30;opacity=clamp(cover,0.,.96)*smoothstep(0.,.035,uv.x)*(1.-smoothstep(.965,1.,uv.x));
 }else if(mode==28){
   // Harmonic lattice: triangular crystal network, displaced junctions,
   // frequency-local nodes and lit filaments; topology differs from GridWave.
   vec2 q=p*4.7;float v=inputSample(clamp(uv.x,0.,1.),0);
   q+=vec2(.24*sin(q.y*.65+t*.9),.29*sin(q.x*.62+t*.8))*(.4+v);
   vec2 oblique=vec2(q.x+q.y*.57735,q.y*1.1547),cell=floor(oblique),f=fract(oblique);
   float edge=min(min(f.x,1.-f.x),min(min(f.y,1.-f.y),abs(f.x+f.y-1.)*.707));
   vec2 nearest=round(oblique);vec2 delta=oblique-nearest;
   float node=length(vec2(delta.x-.5*delta.y,delta.y*.866));
   float local=inputSample(fract((nearest.x+nearest.y*7.)/48.),0);
   float wire=exp(-edge*(40.+15.*high)),glow=exp(-edge*11.);
   float jewel=exp(-node*node/(.003+.008*local));
   float facet=step(1.,f.x+f.y),reflection=pow(.5+.5*cos((f.x-f.y)*4.+facet*2.+t*.5),9.);
   float material=(1.-smoothstep(.025,.20,edge))*.15*reflection;
   vec3 tint=ramp(.20+.65*local);
   col=tint*(wire*.75+glow*.22+jewel*.75)+palette[3]*(jewel*.8+material);
   opacity=clamp(wire*.55+glow*.18+jewel*.85+material,0.,.96)*exp(-dot(p,p)*.25);
 }else{
   // Cinematic orbit: reflective central sphere, six tilted elliptical
   // tracks and shaded satellites. Front/back occlusion by the sphere.
   float r=length(p),sphereR=.19+.06*bass;
   float disc=1.-smoothstep(sphereR-.003,sphereR+.003,r);
   vec3 n=vec3(p/max(sphereR,.01),sqrt(max(0.,1.-r*r/(sphereR*sphereR))));
   float light=max(0.,dot(n,normalize(vec3(-.6,.7,.9))));
   float spec=pow(max(0.,dot(n,normalize(vec3(-.28,.35,1.)))),28.);
   float rim=pow(1.-clamp(n.z,0.,1.),3.);
   float bands=.5+.5*sin(n.y*24.+3.*noise(n.xy*7.+t*.4));
   float storm=noise(n.xy*17.+vec2(t*.3,0.));
   vec3 planet=disc*(mix(palette[1],palette[2],bands*.44+storm*.22)*(.22+1.2*light)+palette[2]*rim*.9+palette[3]*spec*1.15);
   vec3 rings=vec3(0);float cover=0.;
   for(int j=0;j<6;j++){
     float k=float(j),energy=inputSample((k+.5)/6.,0),rad=.31+k*.114,tilt=-.58+k*.22;
     float squash=.32+k*.035;vec2 q=rot(tilt)*p;
     float er=length(vec2(q.x,q.y/squash));
     float d=abs(er-rad)*squash,front=step(0.,q.y);
     float occlusion=1.-disc*(1.-front);
     float wire=exp(-d*170.),glow=exp(-d*48.);
     float theta=t*(.65+k*.08)*(mod(k,2.)<.5?1.:-1.)+k*1.7;
     vec2 center=rot(-tilt)*vec2(cos(theta)*rad,sin(theta)*rad*squash);
     vec2 dmoon=p-center;float moonR=.013+.020*energy,mr=length(dmoon)/moonR;
     float moon=1.-smoothstep(.93,1.03,mr),moonLight=.30+.70*clamp(.5-dmoon.x/moonR*.48+dmoon.y/moonR*.35,0.,1.);
     float moonVisible=1.-disc*(1.-step(0.,sin(theta)));
     vec3 tint=ramp(.32+.45*energy+.05*k);
     rings+=tint*(wire*1.1+glow*.30)*occlusion+palette[3]*moon*moonLight*moonVisible;
     cover=max(cover,(wire*.67+glow*.23)*occlusion+moon*.95*moonVisible);
   }
   float atmosphere=exp(-abs(r-sphereR)*85.);
   col=planet+rings+palette[2]*atmosphere*.60;opacity=clamp(max(disc*.96,cover)+atmosphere*.24+exp(-r*r*20.)*.08,0.,.96);
 }
 // Soft highlight compression, no clipping to a flat white drawing.
 col=col/(vec3(.70)+col);col=pow(max(col,vec3(0)),vec3(.84));
 outColor=vec4(col,opacity);

 // Only cinematic mechanisms with an admitted temporal treatment use the
 // previous output. Read/write targets are different textures. Accumulate
 // premultiplied contributions, then return straight alpha for Canvas.
 if(feedbackReady==1){
   vec2 centered=uv-.5;
   vec2 warped=rot(feedbackFlow.x)*centered*feedbackFlow.y+.5;
   vec4 trail=texture(previousFrame,warped);
   float edge=smoothstep(.0,.035,warped.x)*smoothstep(.0,.035,warped.y)*(1.-smoothstep(.965,1.,warped.x))*(1.-smoothstep(.965,1.,warped.y));
   float oldAlpha=trail.a*edge*(.66+.10*bass);
   float addAlpha=oldAlpha*(1.-opacity)*.85;
   float combined=clamp(opacity+addAlpha,0.,.98);
   vec3 premult=col*opacity+trail.rgb*addAlpha;
   // Small, bounded luminous afterglow even over the current opaque core.
   premult+=trail.rgb*oldAlpha*opacity*.13;
   outColor=vec4(clamp(premult/max(combined,.0001),0.,1.),combined);
 }
}`;
 // Rasterize observed paired L/R samples into a fixed 256x256 density.
 // No second audio owner, no invented channel, no retained previous trace.
 function rasterStereo(stereo,target){
  if(!(target instanceof Uint8Array)||target.length!==65536)return false;
  target.fill(0);
  if(!Array.isArray(stereo)||stereo.length!==2||!stereo.every(a=>a instanceof Uint8Array&&a.length>0))return false;
  let px=0,py=0;
  for(let i=0;i<256;i++){
   const l=(stereo[0][Math.floor(i*stereo[0].length/256)]-128)/128,r=(stereo[1][Math.floor(i*stereo[1].length/256)]-128)/128;
   const x=Math.round((.5+.215*(l-r))*255),y=Math.round((.5+.215*(l+r))*255);
   if(i===0){px=x;py=y;}
   const dx=x-px,dy=y-py,steps=Math.max(1,Math.abs(dx),Math.abs(dy));
   for(let j=0;j<=steps;j++){const pos=Math.round(py+dy*j/steps)*256+Math.round(px+dx*j/steps);target[pos]=Math.min(255,target[pos]+128);}
   px=x;py=y;
  }
  return true;
 }
 // Resolution budget; previews keep their original cap.
 const renderTiers=Object.freeze([[1280,720],[1920,1080],[2560,1440],[3840,2160]].map(Object.freeze));
 function renderDimensions(width,height,density,tier=0,limitWidth=3840,limitHeight=3840){
  if(![width,height,density,limitWidth,limitHeight].every(Number.isFinite)||width<=0||height<=0||density<=0||limitWidth<1||limitHeight<1)return null;
  const [long,short]=renderTiers[Number.isInteger(tier)&&tier>=0&&tier<renderTiers.length?tier:0];
  const portrait=height>width,maxW=Math.min(portrait?short:long,limitWidth),maxH=Math.min(portrait?long:short,limitHeight);
  const scale=Math.min(density,maxW/width,maxH/height);
  return {width:Math.max(1,Math.floor(width*scale+1e-6)),height:Math.max(1,Math.floor(height*scale+1e-6))};
 }
 function createRenderBudget(maxTier=0,adaptive=true){
  const ceiling=Number.isInteger(maxTier)?Math.min(3,Math.max(0,maxTier)):0;
  let tier=adaptive?0:ceiling,fast=0,slow=0;
  function reset(){tier=adaptive?0:ceiling;fast=slow=0;}
  function observe(ms,canGrow){
   if(!adaptive||!Number.isFinite(ms)||ms<0)return tier;
   // Wall-clock draw duration, not a GPU timestamp.
   if(ms>25){fast=0;if(++slow>=3&&tier>0){tier--;slow=fast=0;}}
   else if(ms<10&&canGrow){slow=0;if(++fast>=90&&tier<ceiling){tier++;fast=slow=0;}}
   else {fast=slow=0;}
   return tier;
  }
  return Object.freeze({tier:()=>tier,ceiling,observe,reset});
 }
 // The mode IDs and underlying 30 mechanisms are unchanged. Different
 // transport directions emphasize their existing motion, not new presets.
 const feedbackProfiles=Object.freeze({
  plasma:Object.freeze([.006,1.008]),tunnel:Object.freeze([0.,1.030]),
  particles:Object.freeze([-.004,1.010]),starfield:Object.freeze([0.,1.026]),
  fireworks:Object.freeze([.002,.993]),spiral:Object.freeze([.019,1.005]),
  vortex:Object.freeze([-.025,1.018]),auroraRibbons:Object.freeze([-.002,1.003])
 });
 function feedbackEligible(mode,width,height){
  // Two RGBA8 surfaces, max combined 16,588,800 bytes (FHD).
  // Above this budget render the native scene directly, with no upscaling.
  return Object.hasOwn(feedbackProfiles,mode)&&Number.isInteger(width)&&Number.isInteger(height)&&width>0&&height>0&&width*height<=1920*1080;
 }
 function createCinematic(allowSoftware,maxTier,adaptive,enableFeedback){
  let surface=null,gl=null,program=null,vao=null,uniforms=null,signalTexture=null,stereoTexture=null,failed=false,phase=0,status='legacy-canvas',failureReason=null;
  let feedbackAllowed=enableFeedback,feedbackTargets=[],feedbackWidth=0,feedbackHeight=0,feedbackRead=0,feedbackFrames=0,feedbackUnavailable=false;
  const budget=createRenderBudget(maxTier,adaptive);let limitWidth=3840,limitHeight=3840,actualWidth=0,actualHeight=0;
  let historyHead=0,historyCount=0;const spectrumRow=new Uint8Array(128),stereoDensity=new Uint8Array(65536);
  function clearHistory(){historyHead=historyCount=0;spectrumRow.fill(0);stereoDensity.fill(0);}
  const rgb=hex=>{const n=parseInt(hex.slice(1),16);return [(n>>16)/255,((n>>8)&255)/255,(n&255)/255];};
  function clearFeedback(){
   if(gl)for(const item of feedbackTargets){try{gl.deleteFramebuffer(item.fbo);gl.deleteTexture(item.tex);}catch{}}
   feedbackTargets=[];feedbackWidth=feedbackHeight=feedbackRead=feedbackFrames=0;
  }
  function ensureFeedback(w,h){
   if(feedbackTargets.length===2&&feedbackWidth===w&&feedbackHeight===h)return true;
   clearFeedback();
   if(feedbackUnavailable)return false;
   try{
    gl.activeTexture(gl.TEXTURE2);
    for(let i=0;i<2;i++){
     const item={tex:gl.createTexture(),fbo:gl.createFramebuffer()};feedbackTargets.push(item);
     if(!item.tex||!item.fbo)throw Error('feedback allocation');
     gl.bindTexture(gl.TEXTURE_2D,item.tex);
     gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR);
     gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
     gl.texStorage2D(gl.TEXTURE_2D,1,gl.RGBA8,w,h);
     gl.bindFramebuffer(gl.FRAMEBUFFER,item.fbo);
     gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.COLOR_ATTACHMENT0,gl.TEXTURE_2D,item.tex,0);
     if(gl.checkFramebufferStatus(gl.FRAMEBUFFER)!==gl.FRAMEBUFFER_COMPLETE||gl.getError()!==gl.NO_ERROR)throw Error('feedback framebuffer');
     gl.clearColor(0,0,0,0);gl.clear(gl.COLOR_BUFFER_BIT);
    }
    feedbackWidth=w;feedbackHeight=h;return true;
   }catch{clearFeedback();feedbackUnavailable=true;return false;}
   finally{gl.bindFramebuffer(gl.FRAMEBUFFER,null);gl.bindTexture(gl.TEXTURE_2D,null);gl.activeTexture(gl.TEXTURE0);}
  }
  function release(){
   clearFeedback();feedbackUnavailable=false;
   if(gl){try{if(signalTexture)gl.deleteTexture(signalTexture);if(stereoTexture)gl.deleteTexture(stereoTexture);if(vao)gl.deleteVertexArray(vao);if(program)gl.deleteProgram(program);gl.getExtension('WEBGL_lose_context')?.loseContext();}catch{}}
   if(surface){surface.width=surface.height=0;}
   surface=gl=program=vao=uniforms=signalTexture=stereoTexture=null;phase=0;clearHistory();budget.reset();actualWidth=actualHeight=0;status='legacy-canvas';
  }
  // A driver restart or resume from sleep drops the context. Rebuild a few times;
  // a GPU that keeps failing stays on the canvas renderer.
  let losses=0;
  function lose(){failureReason='WebGL context lost';release();failed=++losses>3;return false;}
  function init(){
   if(failed)return false;
   if(gl)return !gl.isContextLost();
   if(typeof document==='undefined'||typeof document.createElement!=='function')return false;
   try{
    surface=document.createElement('canvas');surface.width=surface.height=16;
    gl=surface.getContext('webgl2',{alpha:true,premultipliedAlpha:false,antialias:false,depth:false,stencil:false,preserveDrawingBuffer:true,failIfMajorPerformanceCaveat:!allowSoftware});
    if(!gl)throw Error('WebGL2 unavailable');
    const viewport=gl.getParameter(gl.MAX_VIEWPORT_DIMS),renderbuffer=gl.getParameter(gl.MAX_RENDERBUFFER_SIZE);
    limitWidth=Math.min(3840,viewport[0],renderbuffer);limitHeight=Math.min(3840,viewport[1],renderbuffer);
    if(!(limitWidth>0&&limitHeight>0))throw Error('WebGL surface limits');
    const compile=(type,source)=>{const s=gl.createShader(type);if(!s)throw Error('shader');gl.shaderSource(s,source);gl.compileShader(s);if(!gl.getShaderParameter(s,gl.COMPILE_STATUS)){const e=gl.getShaderInfoLog(s);gl.deleteShader(s);throw Error(e||'shader compilation');}return s;};
    let vs=null,fs=null;
    try{vs=compile(gl.VERTEX_SHADER,shaderVertex);fs=compile(gl.FRAGMENT_SHADER,shaderFragment);program=gl.createProgram();if(!program)throw Error('program');gl.attachShader(program,vs);gl.attachShader(program,fs);gl.linkProgram(program);if(!gl.getProgramParameter(program,gl.LINK_STATUS))throw Error(gl.getProgramInfoLog(program)||'shader link');}
    finally{if(vs)gl.deleteShader(vs);if(fs)gl.deleteShader(fs);}
    vao=gl.createVertexArray();if(!vao)throw Error('vertex array');
    uniforms=Object.fromEntries(['size','time','audio','palette[0]','mode','signalMap','historyHead','historyCount','stereoMap','stereoReady','previousFrame','feedbackReady','feedbackFlow'].map(k=>[k,gl.getUniformLocation(program,k)]));
    if(Object.values(uniforms).some(v=>v===null))throw Error('uniform');
    // Fixed 34 KiB R8 texture. Two sample rows and 32 bounded history rows.
    signalTexture=gl.createTexture();if(!signalTexture)throw Error('signal texture');
    gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,signalTexture);
    gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.NEAREST);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.NEAREST);
    gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
    gl.pixelStorei(gl.UNPACK_ALIGNMENT,1);gl.texStorage2D(gl.TEXTURE_2D,1,gl.R8,1024,34);
    if(gl.getError()!==gl.NO_ERROR)throw Error('signal texture allocation');
    stereoTexture=gl.createTexture();if(!stereoTexture)throw Error('stereo texture');
    gl.activeTexture(gl.TEXTURE1);gl.bindTexture(gl.TEXTURE_2D,stereoTexture);
    gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
    gl.texStorage2D(gl.TEXTURE_2D,1,gl.R8,256,256);
    if(gl.getError()!==gl.NO_ERROR)throw Error('stereo texture allocation');
    gl.activeTexture(gl.TEXTURE0);
    return true;
   }catch(error){failureReason=String(error?.message||error).slice(0,2048);release();failed=true;return false;}
  }
  function draw(mode,ctx,x,y,w,h,f,t,p,stereo){
   if(!cinematicModes.includes(mode))return false;
   if(!init()){if(gl?.isContextLost())lose();return false;}
   try{
    const started=performance.now(),m=ctx.getTransform?.(),d=Math.max(1,Math.min(4,Math.hypot(m?.a??1,m?.b??0),Math.hypot(m?.c??0,m?.d??1)));
    const chosen=renderDimensions(w,h,d,budget.tier(),limitWidth,limitHeight),W=chosen.width,H=chosen.height;
    if(surface.width!==W||surface.height!==H){surface.width=W;surface.height=H;}
    actualWidth=gl.drawingBufferWidth;actualHeight=gl.drawingBufferHeight;
    if(actualWidth!==W||actualHeight!==H)throw Error('WebGL drawing buffer size mismatch');
    const band=(lo,hi)=>{let sum=0,n=0;for(let i=Math.floor(f.length*lo);i<Math.max(Math.floor(f.length*lo)+1,Math.floor(f.length*hi));i++){sum+=f[i]||0;n++;}return sum/(n*255);};
    let rms=0;for(let i=0;i<t.length;i++){const a=(t[i]-128)/128;rms+=a*a;}
    const energy=[band(0,.06),band(.06,.32),band(.32,1),Math.min(1,Math.sqrt(rms/Math.max(1,t.length))*2)];
    phase=(phase+.026)%4096;
    gl.viewport(0,0,W,H);gl.useProgram(program);gl.bindVertexArray(vao);gl.uniform2f(uniforms.size,W,H);gl.uniform1f(uniforms.time,phase);
    gl.uniform4fv(uniforms.audio,energy);gl.uniform3fv(uniforms['palette[0]'],Array.from({length:4},(_,i)=>rgb(p[i%p.length])).flat());gl.uniform1i(uniforms.mode,cinematicModes.indexOf(mode));
    gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,signalTexture);gl.uniform1i(uniforms.signalMap,0);
    if(['bars','wave','waterfall','frequencyTerrain','circular','mirrorBars','dualWave','battery','spiral','ribbon','pulseRings','gridWave','vortex','sunburst','stereoConstellation','auroraRibbons','harmonicLattice','cinematicOrbit'].includes(mode)){
      gl.texSubImage2D(gl.TEXTURE_2D,0,0,0,1024,1,gl.RED,gl.UNSIGNED_BYTE,f);
      gl.texSubImage2D(gl.TEXTURE_2D,0,0,1,1024,1,gl.RED,gl.UNSIGNED_BYTE,t);
      if(mode==='waterfall'||mode==='frequencyTerrain'||mode==='pulseRings'){
        for(let i=0;i<128;i++){let sum=0;for(let j=0;j<8;j++)sum+=f[i*8+j];spectrumRow[i]=Math.round(sum/8);}
        gl.texSubImage2D(gl.TEXTURE_2D,0,0,2+historyHead,128,1,gl.RED,gl.UNSIGNED_BYTE,spectrumRow);
        historyHead=(historyHead+1)%32;historyCount=Math.min(32,historyCount+1);
      }
    }
    gl.uniform1i(uniforms.historyHead,historyHead);gl.uniform1i(uniforms.historyCount,historyCount);
    const stereoReady=mode==='stereoConstellation'&&rasterStereo(stereo,stereoDensity);
    gl.activeTexture(gl.TEXTURE1);gl.bindTexture(gl.TEXTURE_2D,stereoTexture);gl.uniform1i(uniforms.stereoMap,1);
    gl.uniform1i(uniforms.stereoReady,stereoReady?1:0);
    if(stereoReady)gl.texSubImage2D(gl.TEXTURE_2D,0,0,0,256,256,gl.RED,gl.UNSIGNED_BYTE,stereoDensity);
    // Never sample the attached draw texture. A failed feedback allocation
    // disables the optional effect, not the existing native scene renderer.
    const wantsFeedback=feedbackAllowed&&feedbackEligible(mode,W,H);
    if(!wantsFeedback&&feedbackTargets.length)clearFeedback();
    const feedbackActive=wantsFeedback&&ensureFeedback(W,H);
    gl.activeTexture(gl.TEXTURE2);
    // In the direct branch bind the existing complete RGBA-compatible R8
    // signal texture. The shader does not read it when feedbackReady=0.
    gl.bindTexture(gl.TEXTURE_2D,feedbackActive?feedbackTargets[feedbackRead].tex:signalTexture);
    gl.uniform1i(uniforms.previousFrame,2);
    gl.uniform1i(uniforms.feedbackReady,feedbackActive&&feedbackFrames>0?1:0);
    gl.uniform2fv(uniforms.feedbackFlow,feedbackProfiles[mode]||[0,1]);
    gl.activeTexture(gl.TEXTURE0);
    if(feedbackActive)gl.bindFramebuffer(gl.FRAMEBUFFER,feedbackTargets[1-feedbackRead].fbo);
    gl.drawArrays(gl.TRIANGLES,0,3);
    if(feedbackActive){
     gl.bindFramebuffer(gl.READ_FRAMEBUFFER,feedbackTargets[1-feedbackRead].fbo);
     gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER,null);
     gl.blitFramebuffer(0,0,W,H,0,0,W,H,gl.COLOR_BUFFER_BIT,gl.NEAREST);
     gl.bindFramebuffer(gl.FRAMEBUFFER,null);feedbackRead=1-feedbackRead;
     feedbackFrames=Math.min(65535,feedbackFrames+1);
    }
    if(gl.isContextLost()||gl.getError()!==gl.NO_ERROR)throw Error('WebGL render');
    ctx.save();try{ctx.beginPath();ctx.rect(x,y,w,h);ctx.clip();ctx.translate(x,y);ctx.drawImage(surface,0,0,w,h);}finally{ctx.restore();}
    status='webgl2';
    const next=renderDimensions(w,h,d,Math.min(budget.ceiling,budget.tier()+1),limitWidth,limitHeight);
    budget.observe(performance.now()-started,next.width>W||next.height>H);return true;
   }catch(error){if(gl?.isContextLost())return lose();failureReason=String(error?.message||error).slice(0,2048);release();failed=true;return false;}
  }
  return {draw,release,status:()=>status,failureReason:()=>failureReason,resolution:()=>Object.freeze({width:actualWidth,height:actualHeight,tier:budget.tier(),ceiling:budget.ceiling}),setFeedbackAllowed(value){feedbackAllowed=enableFeedback&&value===true;if(!feedbackAllowed)clearFeedback();},feedback:()=>Object.freeze({active:feedbackTargets.length===2,frames:feedbackFrames,width:feedbackWidth,height:feedbackHeight,bytes:feedbackWidth*feedbackHeight*8}),resetPhase:()=>{phase=0;clearHistory();clearFeedback();budget.reset();actualWidth=actualHeight=0;status='legacy-canvas';}};
 }

 const allModes=Object.freeze([...modes,...creativeIds]);
 const defaultPalette=Object.freeze(['#6366f1','#c084fc','#a78bfa','#e9d5ff']);
 function create(options={}){
  const engine=createProducer(),creative=createCreative(),cinematic=createCinematic(options?.allowSoftware===true,options?.maxResolution==='uhd'?3:options?.maxResolution==='qhd'?2:0,options?.adaptive!==false,options?.feedback===true);let previousMode=null,backend='legacy-canvas';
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
   if(previousMode!==mode){engine.reset();creative.reset();if(!cinematicModes.includes(mode))cinematic.release();else cinematic.resetPhase();previousMode=mode;}
   backend='legacy-canvas';
   if(cinematic.draw(mode,ctx,x,y,width,height,samples(frequency,f,0),samples(waveform,t,128),palette===defaultPalette&&Object.hasOwn(cinematicPalettes,mode)?cinematicPalettes[mode]:palette,stereo)){backend=cinematic.status();return true;}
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
   status(){return Object.freeze({mode:previousMode,backend});},
   diagnostics(){return Object.freeze({backend,reason:cinematic.failureReason()});},
   resolution(){return cinematic.resolution();},
   feedback(){return cinematic.feedback();},
   setFeedbackAllowed(value){cinematic.setFeedbackAllowed(value);},
   reset(){engine.reset();creative.reset();cinematic.release();previousMode=null;backend='legacy-canvas';}
  });
 }
 return Object.freeze({modes:allModes,baselineModes:modes,creativeAssets,cinematicModes,cinematicPalettes,defaultPalette,rasterStereo,renderDimensions,createRenderBudget,feedbackProfiles,feedbackEligible,create});
});
