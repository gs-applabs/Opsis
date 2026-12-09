// Deterministic derivation from approved existing glass Spectrum master.
// No third-party packages. Run from repository root: node tools/branding/build-spectrum-icons.cjs [--check]
const fs=require('node:fs'),zlib=require('node:zlib');
function concat(arr){let a=new Uint8Array(arr.reduce((s,x)=>s+x.length,0)),p=0;for(let x of arr){a.set(x,p);p+=x.length}return a}
function render(source, width, height, size) {
  const dst = new Uint8Array(size*size*4);
  // Source artwork sphere centre/radius in its original 454px coordinate space.
  // Leave one transparent pixel of optical padding; 4x4 coverage at the edge.
  const radius = Math.min(width,height)*0.491;
  const cx=width/2, cy=height*0.495;
  for(let y=0;y<size;y++) for(let x=0;x<size;x++){
    let sums=[0,0,0], coverage=0;
    for(let sy=0;sy<4;sy++)for(let sx=0;sx<4;sx++){
      const u=(x+(sx+.5)/4-size/2)/(size/2), v=(y+(sy+.5)/4-size/2)/(size/2);
      if(u*u+v*v>0.97*0.97)continue;
      let px=Math.max(0,Math.min(width-1,cx+u*radius/0.97-.5)),py=Math.max(0,Math.min(height-1,cy+v*radius/0.97-.5));
      const ix=Math.floor(px),iy=Math.floor(py), nx=Math.min(width-1,ix+1),ny=Math.min(height-1,iy+1),fx=px-ix,fy=py-iy;
      const sample=c=>source[(iy*width+ix)*4+c]*(1-fx)*(1-fy)+source[(iy*width+nx)*4+c]*fx*(1-fy)+source[(ny*width+ix)*4+c]*(1-fx)*fy+source[(ny*width+nx)*4+c]*fx*fy;
      const a=sample(3)/255;coverage+=a;
      for(let c=0;c<3;c++)sums[c]+=sample(c)*a;
    }
    const i=(y*size+x)*4;
    if(coverage){for(let c=0;c<3;c++)dst[i+c]=Math.round(sums[c]/coverage);dst[i+3]=Math.round(coverage*255/16);}
  }
  return dst;
}
function unfilter(raw,w,h) {
  const stride=w*4, out=new Uint8Array(stride*h);
  const paeth=(a,b,c)=>{const p=a+b-c,pa=Math.abs(p-a),pb=Math.abs(p-b),pc=Math.abs(p-c);return pa<=pb&&pa<=pc?a:pb<=pc?b:c;};
  for(let y=0;y<h;y++){const f=raw[y*(stride+1)];if(f>4)throw Error("PNG filter");
    for(let x=0;x<stride;x++){const i=y*stride+x,a=x>=4?out[i-4]:0,b=y?out[i-stride]:0,c=y&&x>=4?out[i-stride-4]:0;out[i]=(raw[y*(stride+1)+1+x]+(f===0?0:f===1?a:f===2?b:f===3?Math.floor((a+b)/2):paeth(a,b,c)))&255;}}
  return out;
}
function pngParts(bytes) {
  const dv=new DataView(bytes.buffer,bytes.byteOffset,bytes.byteLength),w=dv.getUint32(16),h=dv.getUint32(20);
  if(w!==454||h!==454||bytes[24]!==8||bytes[25]!==6||bytes[28]!==0)throw Error("Unexpected Spectrum master format");
  const parts=[];let p=8;
  while(p+12<=bytes.length){const n=dv.getUint32(p),name=String.fromCharCode(...bytes.slice(p+4,p+8));if(p+12+n>bytes.length)throw Error("PNG chunk");if(name==="IDAT")parts.push(bytes.slice(p+8,p+8+n));p+=n+12;if(name==="IEND")break;}
  return {w,h,data:concat(parts)};
}
function be(n){return Uint8Array.of(n>>>24,n>>>16,n>>>8,n);}
function chunk(name,data){const type=Uint8Array.from(name,c=>c.charCodeAt(0)),all=concat([type,data]);let crc=0xffffffff;
  for(const x of all){crc^=x;for(let j=0;j<8;j++)crc=(crc>>>1)^((crc&1)?0xedb88320:0);}
  return concat([be(data.length),all,be((crc^0xffffffff)>>>0)]);
}
function png(pixels,size){
  const raw=new Uint8Array(size*(size*4+1));for(let y=0;y<size;y++)raw.set(pixels.subarray(y*size*4,(y+1)*size*4),y*(size*4+1)+1);
  const parts=[Uint8Array.of(0x78,0x01)];let a=1,b=0;
  for(const x of raw){a=(a+x)%65521;b=(b+a)%65521;}
  for(let p=0;p<raw.length;){const n=Math.min(65535,raw.length-p),inv=n^65535;parts.push(Uint8Array.of(p+n===raw.length?1:0,n&255,n>>>8,inv&255,inv>>>8),raw.subarray(p,p+n));p+=n;}
  parts.push(be((b<<16)|a));
  return concat([Uint8Array.of(137,80,78,71,13,10,26,10),chunk("IHDR",concat([be(size),be(size),Uint8Array.of(8,6,0,0,0)])),chunk("IDAT",concat(parts)),chunk("IEND",new Uint8Array())]);
}
function dib(pixels,size){
  const maskStride=Math.ceil(size/32)*4,maskSize=maskStride*size,buf=new Uint8Array(40+size*size*4+maskSize),v=new DataView(buf.buffer);
  v.setUint32(0,40,true);v.setInt32(4,size,true);v.setInt32(8,size*2,true);v.setUint16(12,1,true);v.setUint16(14,32,true);v.setUint32(20,size*size*4+maskSize,true);
  for(let y=0;y<size;y++)for(let x=0;x<size;x++){const i=((size-1-y)*size+x)*4,j=40+(y*size+x)*4;buf[j]=pixels[i+2];buf[j+1]=pixels[i+1];buf[j+2]=pixels[i];buf[j+3]=pixels[i+3];if(!pixels[i+3])buf[40+size*size*4+y*maskStride+(x>>3)]|=128>>(x&7);}
  return buf;
}
function ico(source,w,h){const sizes=[16,20,24,32,40,48,64,96,128,256],frames=sizes.map(s=>s===256?png(render(source,w,h,s),s):dib(render(source,w,h,s),s));
  const header=new Uint8Array(6+16*sizes.length),v=new DataView(header.buffer);v.setUint16(2,1,true);v.setUint16(4,sizes.length,true);let offset=header.length;
  sizes.forEach((s,i)=>{const p=6+16*i;header[p]=header[p+1]=s===256?0:s;v.setUint16(p+4,1,true);v.setUint16(p+6,32,true);v.setUint32(p+8,frames[i].length,true);v.setUint32(p+12,offset,true);offset+=frames[i].length;});
  return concat([header,...frames]);
}
const p=pngParts(fs.readFileSync("tools/intro/icons/spectrum-blue.png")), source=unfilter(zlib.inflateSync(p.data),p.w,p.h);
const art=png(render(source,p.w,p.h,384),384), icon=ico(source,p.w,p.h);
const targets={"tools/intro/icons/spectrum-glass-transparent.png":art,"assets/Opsis.ico":icon,"suite/icons/opsis.ico":icon};
for(const [path,data] of Object.entries(targets)){if(process.argv.includes("--check")){if(!fs.readFileSync(path).equals(Buffer.from(data)))throw Error("Spectrum derivative mismatch: "+path);}else fs.writeFileSync(path,data);}
console.log("Spectrum derivatives verified/generated: 384px transparent artwork and ten ICO sizes.");


// The poster's original layout is retained; only the old flat logo area changes.
// PNG compression may vary by encoder; verify decoded pixel equality.
function readParts(bytes){let dv=new DataView(bytes.buffer,bytes.byteOffset,bytes.byteLength),w=dv.getUint32(16),h=dv.getUint32(20),channels=bytes[25]===6?4:bytes[25]===2?3:0;if(bytes[24]!==8||!channels||bytes[28]!==0)throw Error("format");let parts=[],p=8;while(p+12<=bytes.length){let n=dv.getUint32(p),name=String.fromCharCode(...bytes.slice(p+4,p+8));if(name==="IDAT")parts.push(bytes.slice(p+8,p+8+n));p+=n+12;if(name==="IEND")break}return {w,h,channels,data:concat(parts)}}
function unfilterChannels(raw,w,h,ch){let stride=w*ch,out=new Uint8Array(stride*h);const paeth=(a,b,c)=>{let p=a+b-c,pa=Math.abs(p-a),pb=Math.abs(p-b),pc=Math.abs(p-c);return pa<=pb&&pa<=pc?a:pb<=pc?b:c};for(let y=0;y<h;y++){let f=raw[y*(stride+1)];if(f>4)throw Error("filter");for(let x=0;x<stride;x++){let i=y*stride+x,a=x>=ch?out[i-ch]:0,b=y?out[i-stride]:0,c=y&&x>=ch?out[i-stride-ch]:0;out[i]=(raw[y*(stride+1)+1+x]+(f===0?0:f===1?a:f===2?b:f===3?Math.floor((a+b)/2):paeth(a,b,c)))&255}}return out}
function composePoster(old,source,w,h){const result=old.slice(),size=190,mark=render(source,w,h,size);const left=640-size/2,top=240-size/2;
 // Keep all original text, footer and background outside this bounded logo patch.
 // Smoothly reconstruct only the covered background from its adjacent pixels.
 for(let y=138;y<=342;y++)for(let x=538;x<=742;x++){const i=(y*1280+x)*3,edge=Math.min(x-538,742-x,y-138,342-y),mix=Math.min(1,Math.max(0,edge/10));for(let c=0;c<3;c++){let a=old[(y*1280+538)*3+c],b=old[(y*1280+742)*3+c],bg=a+(b-a)*(x-538)/204;result[i+c]=Math.round(old[i+c]*(1-mix)+bg*mix)}}
 for(let y=0;y<size;y++)for(let x=0;x<size;x++){let i=(y*size+x)*4,j=((top+y)*1280+left+x)*3,a=mark[i+3]/255;for(let c=0;c<3;c++)result[j+c]=Math.round(result[j+c]*(1-a)+mark[i+c]*a)}
 return result
}
function encodePNG(p,w,h,ch,compress){let stride=w*ch,raw=new Uint8Array((stride+1)*h);for(let y=0;y<h;y++){raw[y*(stride+1)]=1;for(let x=0;x<stride;x++){let i=y*stride+x;raw[y*(stride+1)+1+x]=(p[i]-(x>=ch?p[i-ch]:0))&255}}let z=compress(raw);return concat([Uint8Array.of(137,80,78,71,13,10,26,10),chunk("IHDR",concat([be(w),be(h),Uint8Array.of(8,ch===4?6:2,0,0,0)])),chunk("IDAT",z),chunk("IEND",new Uint8Array())])}
function readPixels(path){const p=readParts(fs.readFileSync(path));return { ...p,pixels:unfilterChannels(zlib.inflateSync(p.data),p.w,p.h,p.channels)};}
function samePixels(path,pixels,w,h,ch){const p=readPixels(path);return p.w===w&&p.h===h&&p.channels===ch&&Buffer.from(p.pixels).equals(Buffer.from(pixels));}
const legacyPoster=readPixels("tools/intro/history/poster-clean-legacy.png");
if(legacyPoster.w!==1280||legacyPoster.h!==720||legacyPoster.channels!==3)throw Error("Unexpected legacy poster layout");
const extra=[["assets/intro/poster-clean.png",composePoster(legacyPoster.pixels,source,p.w,p.h),1280,720,3],
  ...[[50,"Store"],[150,"Tile150"],[44,"Tile44"]].map(([n,name])=>["installer/explorer/Assets/"+name+".png",render(source,p.w,p.h,n),n,n,4])];
for(const [path,pixels,w,h,ch] of extra){
  if(process.argv.includes("--check")){if(!samePixels(path,pixels,w,h,ch))throw Error("Spectrum derivative pixels mismatch: "+path);}
  else fs.writeFileSync(path,encodePNG(pixels,w,h,ch,raw=>zlib.deflateSync(raw,{level:9})));
}
console.log("Verified Spectrum poster and three Explorer identity tiles.");
