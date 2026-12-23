using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text.Json;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        var wallpaper = Path.GetFullPath(args[0]);
        var results = Directory.CreateDirectory(args[1]);
        // Hosted Windows runners have no dedicated GPU. SwiftShader exercises the
        // WebView2 WebGL2 implementation and never changes Opsis runtime options.
        Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS",
            "--use-gl=angle --use-angle=swiftshader --enable-unsafe-swiftshader");
        Application.EnableVisualStyles();
        using var form = new Form { ClientSize = new Size(960, 540) };
        using var web = new WebView2 { Dock = DockStyle.Fill };
        form.Controls.Add(web);
        int status = 1;
        form.Shown += async (_, _) =>
        {
            try
            {
                await web.EnsureCoreWebView2Async().WaitAsync(TimeSpan.FromSeconds(45));
                var core = web.CoreWebView2;
                core.SetVirtualHostNameToFolderMapping("weather.test", wallpaper, CoreWebView2HostResourceAccessKind.DenyCors);
                var loaded = new TaskCompletionSource<bool>();
                core.NavigationCompleted += (_, e) => loaded.TrySetResult(e.IsSuccess);
                core.Navigate("https://weather.test/index.html");
                if (!await loaded.Task.WaitAsync(TimeSpan.FromSeconds(30))) throw new Exception("Wallpaper navigation failed");
                var cities = File.ReadAllText(Path.Combine(wallpaper, "scenes", "capitals.json"));
                await core.ExecuteScriptAsync($"OpsisLandmarks.setCities({cities})");
                foreach (var id in new[] { "parthenon", "whitetower", "rioantirrio", "patras-lighthouse", "nafplio-bourtzi" })
                {
                    var result = await core.ExecuteScriptAsync($$"""
                        (() => {
                          const c = document.getElementById('test-frame') || document.createElement('canvas');
                          c.id='test-frame'; c.width=innerWidth; c.height=innerHeight;
                          c.style='position:fixed;inset:0;z-index:10000'; document.body.appendChild(c);
                          WeatherWallpaper.resize(c.width,c.height);
                          OpsisWeatherSpatial.setMode('3D');
                          WeatherWallpaper.setConfig({realistic:true,landmarks:true,reducedMotion:false,landmarkId:'{{id}}',spatialMode:'3D',timeSim:'Day',weatherSim:'Clear'});
                          let sample=null, requested=null;
                          const renderer=window.OpsisWeatherSpatial;
                          const update=renderer.update;
                          renderer.update=(...args)=>{
                            requested={quality:args[2],reduced:args[3],id:args[4]?.id,mode:renderer.mode()};
                            const surface=update(...args);
                            if (surface) {
                              const gl=surface.getContext('webgl2'), px=new Uint8Array(4);
                              gl.readPixels(gl.drawingBufferWidth>>1,gl.drawingBufferHeight>>2,1,1,gl.RGBA,gl.UNSIGNED_BYTE,px);
                              sample={rgba:[...px],error:gl.getError()};
                            }
                            return surface;
                          };
                          try { WeatherWallpaper.draw(c.getContext('2d'),.033,{id:'High'}); }
                          finally { renderer.update=update; }
                          return requested?.id==='{{id}}' && sample?.rgba[3]===255 && sample.error===0 ? true :
                            {sample,requested,location:OpsisLandmarks.byId('{{id}}'),size:[c.width,c.height],status:renderer.failureReason()};
                        })()
                        """);
                    if (result != "true") throw new Exception($"Missing 3D foreground for {id}: {result}");
                    await Task.Delay(150);
                    using var png = File.Create(Path.Combine(results.FullName, id + ".png"));
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, png);
                }
                foreach (var mode in new[] { "2.5D", "Off" })
                {
                    var cleared = await core.ExecuteScriptAsync($"OpsisWeatherSpatial.setMode({JsonSerializer.Serialize(mode)}); !document.getElementById('opsis-weather-spatial')");
                    if (cleared != "true") throw new Exception("Unexpected GL layer in " + mode);
                }
                form.ClientSize = new Size(1280, 720);
                foreach (var (id, time, weather) in new[] {
                    ("patras", "Dusk", "Clear"), ("whitetower", "Night", "Clear"),
                    ("parthenon", "Day", "PartlyCloudy") })
                {
                    var setup = await core.ExecuteScriptAsync($$"""
                        (() => {
                          const c=document.getElementById('test-frame');
                          c.width=innerWidth; c.height=innerHeight;
                          WeatherWallpaper.resize(c.width,c.height);
                          OpsisWeatherSpatial.setMode('2.5D');
                          WeatherWallpaper.setConfig({realistic:true,landmarks:true,reducedMotion:false,
                            landmarkId:'{{id}}',spatialMode:'2.5D',timeSim:'{{time}}',weatherSim:'{{weather}}'});
                          WeatherWallpaper.draw(c.getContext('2d'),.033,{id:'High'});
                          return true;
                        })()
                        """);
                    if (setup != "true") throw new Exception("Cannot configure 2.5D " + id);
                    var ready = false;
                    for (int attempt=0; attempt<60 && !ready; attempt++)
                    {
                        await Task.Delay(150);
                        ready = await core.ExecuteScriptAsync($"WeatherWallpaper._state().readyPhoto === '{id}'") == "true";
                    }
                    if (!ready) throw new Exception("Missing 2.5D photograph for " + id);
                    var drawn = await core.ExecuteScriptAsync("""
                        (() => {
                          const ctx=document.getElementById('test-frame').getContext('2d');
                          for(let i=0;i<24;i++) WeatherWallpaper.draw(ctx,.1,{id:'High'});
                          return !document.getElementById('opsis-weather-spatial');
                        })()
                        """);
                    if (drawn != "true") throw new Exception("2.5D scene isolation failed");
                    await Task.Delay(250);
                    using var png = File.Create(Path.Combine(results.FullName, $"25d-{id}-{time}.png"));
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, png);
                }
                // Use the published Studio renderer and its actual pointer message route.
                // Keep time fixed so temporal animation cannot be mistaken for mouse response.
                await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia",
                    "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"no-preference\"}]}");
                await core.ExecuteScriptAsync("""
                    (() => {
                      // Hosted runners intentionally use SwiftShader. Only the test
                      // context bypasses the hardware caveat; production remains unchanged.
                      const original=HTMLCanvasElement.prototype.getContext;
                      HTMLCanvasElement.prototype.getContext=function(type,options) {
                        if(type==='webgl') return original.call(this,type,{...options,failIfMajorPerformanceCaveat:false});
                        return original.call(this,type,options);
                      };
                    })()
                    """);
                var pointerResult = await core.ExecuteScriptAsync("""
                    (() => {
                      const c=document.getElementById('test-frame');
                      c.width=640;c.height=360;
                      const ctx=c.getContext('2d',{willReadFrequently:true});
                      cfg.mode='Studio Prism';
                      cfg.studioPointerStrength=100;
                      cfg.perf={reducedMotion:false};
                      studioPointer.reset();
                      const fixedTime=2.5;
                      function frame(motion) {
                        OpsisStudioScenes.draw(ctx,cfg.mode,c.width,c.height,fixedTime,motion);
                        return ctx.getImageData(0,0,c.width,c.height).data;
                      }
                      const neutral=frame(studioPointer.step(.1,100));
                      const renderer=OpsisStudioScenes.status();
                      function point(x,y) {
                        window.opsisPush({opsis:true,type:'studio-pointer',x,y,overDesktop:true});
                        let m;for(let i=0;i<60;i++)m=studioPointer.step(.1,100);
                        return frame(m);
                      }
                      const left=point(.15,.25),right=point(.85,.75);
                      const activeMotion=studioPointer.step(.1,100);
                      function changed(a,b) {
                        let count=0;
                        for(let i=0;i<a.length;i+=4)
                          if(Math.abs(a[i]-b[i])+Math.abs(a[i+1]-b[i+1])+Math.abs(a[i+2]-b[i+2])>6)count++;
                        return count;
                      }
                      window.opsisPush({opsis:true,type:'studio-pointer',x:0,y:0,overDesktop:false});
                      let center;for(let i=0;i<120;i++)center=studioPointer.step(.1,100);
                      const recentered=frame(center);
                      cfg.perf={reducedMotion:true};syncStudioPointer();
                      window.opsisPush({opsis:true,type:'studio-pointer',x:1,y:0,overDesktop:true});
                      const reduced=frame(studioPointer.step(.1,100));
                      const evidence={width:c.width,height:c.height,mode:cfg.mode,fixedTime,
                        leftVsRight:changed(left,right),leftVsNeutral:changed(left,neutral),
                        recenteredVsNeutral:changed(recentered,neutral),reducedVsNeutral:changed(reduced,neutral)};
                      evidence.renderer=renderer;evidence.motion=activeMotion;
                      evidence.pointerAllowed=studioPointerAllowed();
                      evidence.osReducedMotion=matchMedia('(prefers-reduced-motion: reduce)').matches;
                      evidence.pass=renderer.mode==='webgl' && activeMotion.weight>.99 &&
                        evidence.leftVsRight>100 && evidence.leftVsNeutral>100 &&
                        evidence.recenteredVsNeutral===0 && evidence.reducedVsNeutral===0;
                      cfg.perf={reducedMotion:false};syncStudioPointer();
                      point(.15,.25);
                      window.captureStudioPointer=()=>point(.85,.75).length;
                      return evidence;
                    })()
                    """);
                File.WriteAllText(Path.Combine(results.FullName,"pointer-evidence.json"), pointerResult);
                using (var evidence=JsonDocument.Parse(pointerResult))
                {
                    if (!evidence.RootElement.TryGetProperty("pass",out var pass) || !pass.GetBoolean())
                        throw new Exception("Interactive Studio fixed-time pixel comparison failed: "+pointerResult);
                }
                using (var png=File.Create(Path.Combine(results.FullName,"interactive-prism-left.png")))
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,png);
                await core.ExecuteScriptAsync("window.captureStudioPointer()");
                using (var png=File.Create(Path.Combine(results.FullName,"interactive-prism-right.png")))
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,png);
                // Three procedural scenes must also demonstrate scene-specific interaction,
                // using exactly the same published shader renderer.
                var depthResult=await core.ExecuteScriptAsync("""
                    (() => {
                      const c=document.getElementById('test-frame');c.width=480;c.height=270;
                      const ctx=c.getContext('2d');
                      const results=[];
                      for(const id of ['Studio Canyon','Studio Snowfall','Studio Fireflies']){
                        const frame=m=>{OpsisStudioScenes.draw(ctx,id,c.width,c.height,4.0,m);return ctx.getImageData(0,0,c.width,c.height).data;};
                        const a=frame({x:.15,y:.30,weight:1}),b=frame({x:.85,y:.70,weight:1});
                        const render=OpsisStudioScenes.status();
                        let changed=0;
                        for(let i=0;i<a.length;i+=4)if(Math.abs(a[i]-b[i])+Math.abs(a[i+1]-b[i+1])+Math.abs(a[i+2]-b[i+2])>6)changed++;
                        results.push({id,changed,render,pass:render.mode==='webgl'&&changed>100});
                      }
                      // The new scenes must retain a fixed upper sky and exact neutral pixels.
                       for(const id of ['Studio Aurora','Studio Dunes','Studio Tide','Studio Caldera']){
                         const frame=m=>{OpsisStudioScenes.draw(ctx,id,c.width,c.height,4.0,m);return ctx.getImageData(0,0,c.width,c.height).data;};
                         const a=frame({x:.18,y:.82,weight:1}),b=frame({x:.82,y:.82,weight:1});
                         const n1=frame({x:.18,y:.82,weight:0}),n2=frame({x:.82,y:.82,weight:0});
                         const render=OpsisStudioScenes.status();
                         let changed=0,skyChanged=0,neutralChanged=0;
                         for(let i=0;i<a.length;i+=4){
                           const difference=Math.abs(a[i]-b[i])+Math.abs(a[i+1]-b[i+1])+Math.abs(a[i+2]-b[i+2]);
                           if(difference>6)changed++;
                           if(i<c.width*Math.floor(c.height*.1)*4 && difference!==0)skyChanged++;
                           if(n1[i]!==n2[i]||n1[i+1]!==n2[i+1]||n1[i+2]!==n2[i+2])neutralChanged++;
                         }
                         results.push({id,changed,skyChanged,neutralChanged,render,
                           pass:render.mode==='webgl'&&changed>100&&skyChanged===0&&neutralChanged===0});
                       }
                       return {results,pass:results.every(x=>x.pass)};
                    })()
                    """);
                File.WriteAllText(Path.Combine(results.FullName,"pointer-depth-evidence.json"),depthResult);
                using(var evidence=JsonDocument.Parse(depthResult))
                    if(!evidence.RootElement.GetProperty("pass").GetBoolean())
                        throw new Exception("Layered Studio pointer comparison failed: "+depthResult);
                // All native Studio modes: execute the real published renderer at two
                // times and three fixed-time pointer states. Synchronous draws exercise
                // procedural fallback for photo plates; decoded-photo evidence is separate.
                var allStudio=await core.ExecuteScriptAsync("""
                    (() => {
                      const ids=['Aurora','Nebula','Tide','Dunes','Prism','Ink','Neon','Forest','Eclipse','Abyss',
                        'Alpine','Cedar','Caldera','Fjord','Lightning','Kelp','Atoll','Medusa','Reef','Lunar',
                        'Saturn','Meteor','Corona','Opal','Obsidian','Silk','Petals','Canyon','Snowfall','Fireflies'];
                      const photos=new Set(['Neon','Forest','Alpine','Cedar','Fjord','Reef']);
                      const c=document.getElementById('test-frame');c.width=480;c.height=270;
                      const ctx=c.getContext('2d',{willReadFrequently:true});
                      const results=[];
                      function changed(a,b){let n=0;for(let i=0;i<a.length;i+=4)
                        if(a[i]!==b[i]||a[i+1]!==b[i+1]||a[i+2]!==b[i+2])n++;return n;}
                      for(const name of ids){
                        const id='Studio '+name;
                        const frame=(t,x,y,weight)=>{OpsisStudioScenes.draw(ctx,id,c.width,c.height,t,{x,y,weight});
                          return ctx.getImageData(0,0,c.width,c.height).data;};
                        const a=frame(1,.5,.5,0),b=frame(9,.5,.5,0),p=frame(1,.22,.23,.85),q=frame(1,.92,.9,.9),n=frame(1,.22,.23,0);
                        const render=OpsisStudioScenes.status(),temporal=changed(a,b),pointer=changed(a,p),corner=changed(a,q),neutral=changed(a,n);
                        results.push({id,render,temporal,pointer,corner,neutral,pass:OpsisStudioScenes.has(id)&&render.mode==='webgl'&&render.scene===id&&temporal>0&&neutral===0&&(!photos.has(name)||pointer===0&&corner===0)});
                      }
                      return {scope:'Published Studio WebGL; synchronous photo fallback, synthetic input',results,pass:results.length===30&&results.every(r=>r.pass)};
                    })()
                    """).WaitAsync(TimeSpan.FromSeconds(120));
                File.WriteAllText(Path.Combine(results.FullName,"studio-all-motion-evidence.json"),allStudio);
                using(var allEvidence=JsonDocument.Parse(allStudio))
                    if(!allEvidence.RootElement.GetProperty("pass").GetBoolean())
                        throw new Exception("Full Studio motion sweep failed: "+allStudio);
                // Original generated test texture: a short WebM recorded locally
                // in the actual WebView. This is diagnostic media, not approved art.
                var productionProfile = args.Length > 2 ? args[2] : null;
                if (productionProfile is not null)
                {
                    if (productionProfile is not ("2k" or "4k")) throw new Exception("Unknown production profile");
                    var asset = new FileInfo(Path.Combine(wallpaper, "gallery", "motion", "tide.webm"));
                    if (!asset.Exists || asset.Length <= 0 || asset.Length > 100L * 1024 * 1024)
                        throw new Exception("Production texture missing or outside host budget");
                    var fixture = JsonSerializer.Serialize(new { ready = true, uri = "https://weather.test/gallery/motion/tide.webm", bytes = asset.Length, type = "video/webm;codecs=vp9", profile = productionProfile });
                    await core.ExecuteScriptAsync("window.hybridFixture=" + fixture);
                }
                else
                await core.ExecuteScriptAsync("""
                    (() => {
                      window.hybridFixture={ready:false,error:''};
                      (async()=>{
                        const c=document.createElement('canvas');c.width=320;c.height=180;
                        const g=c.getContext('2d');const stream=c.captureStream(15);
                        const type=['video/webm;codecs=vp9','video/webm;codecs=vp8'].find(t=>MediaRecorder.isTypeSupported(t));
                        if(!type)throw Error('WebM MediaRecorder unavailable');
                        const rec=new MediaRecorder(stream,{mimeType:type,videoBitsPerSecond:350000});
                        const chunks=[];
                        rec.ondataavailable=e=>{if(e.data.size)chunks.push(e.data);};
                        const done=new Promise((res,rej)=>{rec.onstop=res;rec.onerror=rej;});
                        rec.start();
                        try{
                          for(let i=0;i<24;i++){
                            g.fillStyle='#13233a';g.fillRect(0,0,c.width,c.height);
                            for(let j=0;j<20;j++){
                              g.fillStyle=j%2?'#bbc9df':'#374d68';
                              g.fillRect(0,(j*13+i*3)%180,320,4);
                            }
                            await new Promise(r=>setTimeout(r,67));
                          }
                        } finally {rec.stop();stream.getTracks().forEach(t=>t.stop());}
                        await done;
                        const blob=new Blob(chunks,{type:'video/webm'});
                        if(blob.size<100)throw Error('Empty WebM fixture');
                        hybridFixture={ready:true,uri:URL.createObjectURL(blob),bytes:blob.size,type};
                      })().catch(e=>{hybridFixture.error=String(e);});
                    })()
                    """);
                bool fixtureReady=false;
                for(int attempt=0;attempt<80&&!fixtureReady;attempt++){
                    await Task.Delay(150);
                    fixtureReady=await core.ExecuteScriptAsync("hybridFixture.ready")=="true";
                }
                if(!fixtureReady)throw new Exception("Hybrid fixture failed: "+await core.ExecuteScriptAsync("hybridFixture.error"));
                await core.ExecuteScriptAsync("""
                    (() => {
                      cfg.mode='Studio Tide';cfg.studioMotionUri=hybridFixture.uri;
                      cfg.performanceMode='Balanced';cfg.perf={reducedMotion:false};
                      videoRecovery?.reset();
                      void syncStudioMotion();
                    })()
                    """);
                bool textureReady=false;
                for(int attempt=0;attempt<80&&!textureReady;attempt++){
                    await Task.Delay(150);
                    textureReady=await core.ExecuteScriptAsync("!!studioMotionVideo()")=="true";
                }
                if(!textureReady)throw new Exception("Hybrid decode failed: "+await core.ExecuteScriptAsync("videoRecovery.state()"));
                var hybridResult=await core.ExecuteScriptAsync("""
                    (() => {
                      const c=document.getElementById('test-frame');c.width=640;c.height=360;
                      const ctx=c.getContext('2d');
                      const video=studioMotionVideo();
                      const frame=(m,v)=>{OpsisStudioScenes.draw(ctx,cfg.mode,c.width,c.height,3.0,m,v);
                        return ctx.getImageData(0,0,c.width,c.height).data;};
                      const neutral={x:.5,y:.5,weight:0};
                      const base=frame(neutral,null),withVideo=frame(neutral,video),status=OpsisStudioScenes.status();
                      const left=frame({x:.2,y:.8,weight:1},video),right=frame({x:.8,y:.8,weight:1},video);
                      function changed(a,b){let n=0;for(let i=0;i<a.length;i+=4)
                        if(Math.abs(a[i]-b[i])+Math.abs(a[i+1]-b[i+1])+Math.abs(a[i+2]-b[i+2])>6)n++;return n;}
                      const overlay=changed(base,withVideo),pointer=changed(left,right);
                      const source={width:video.videoWidth,height:video.videoHeight,muted:video.muted,loop:video.loop};
                      cfg.perf={reducedMotion:true};applyReducedMotion();
                      const released=videoLayers.every(v=>v.paused&&!v.getAttribute('src'));
                      const after=frame(neutral,studioMotionVideo());
                      const fallback=changed(base,after);
                      if(hybridFixture.uri.startsWith('blob:')) URL.revokeObjectURL(hybridFixture.uri);
                      return {overlay,pointer,fallback,released,source,status,fixtureBytes:hybridFixture.bytes,profile:hybridFixture.profile||'diagnostic',
                        pass:status.mode==='webgl'&&status.hybrid&&overlay>100&&pointer>100&&fallback===0&&released&&source.muted&&source.loop};
                    })()
                    """);
                File.WriteAllText(Path.Combine(results.FullName,"hybrid-tide-evidence.json"),hybridResult);
                using(var evidence=JsonDocument.Parse(hybridResult))
                    if(!evidence.RootElement.GetProperty("pass").GetBoolean())
                        throw new Exception("Hybrid Tide WebM comparison failed: "+hybridResult);
                if (productionProfile is not null)
                {
                    using var productionEvidence = JsonDocument.Parse(hybridResult);
                    var source = productionEvidence.RootElement.GetProperty("source");
                    var expected = productionProfile == "4k" ? (3840, 2160) : (2560, 1440);
                    if (source.GetProperty("width").GetInt32() != expected.Item1 ||
                        source.GetProperty("height").GetInt32() != expected.Item2)
                        throw new Exception("Production decode resolution mismatch: " + hybridResult);
                }
                // Exercise the shipped Signature sample inside a real child frame.
                // The synthetic parent sends the actual v1 messages; no test-only
                // renderer or pointer injection API is added to shipping code.
                var signatureFolder=Path.GetFullPath(Path.Combine(wallpaper,"..","..","wallpapers","samples","opsis-glass-signature"));
                core.SetVirtualHostNameToFolderMapping("signature.test",signatureFolder,CoreWebView2HostResourceAccessKind.DenyCors);
                var signatureLoaded=new TaskCompletionSource<bool>();
                core.NavigationCompleted += (_,e)=>signatureLoaded.TrySetResult(e.IsSuccess);
                form.ClientSize=new Size(960,540);
                // The shipping scene has default-src 'none' and must not be
                // weakened to allow an iframe. A temporary same-origin test
                // parent permits direct readback of the genuine child canvas.
                var testParent=Path.Combine(signatureFolder,".r41-pointer-smoke-parent-"+Guid.NewGuid().ToString("N")+".html");
                File.WriteAllText(testParent,"<!doctype html><meta charset=utf-8><title>Signature pointer smoke parent</title><body style='margin:0'></body>");
                try
                {
                    core.Navigate("https://signature.test/"+Path.GetFileName(testParent));
                    if(!await signatureLoaded.Task.WaitAsync(TimeSpan.FromSeconds(30)))throw new Exception("Signature test parent navigation failed");
                }
                finally { File.Delete(testParent); }
                await core.ExecuteScriptAsync("""
                    (() => {
                      const f=document.createElement('iframe');
                      f.id='signature-test-child';f.src='index.html';f.style='position:fixed;inset:0;width:100%;height:100%;border:0';
                      document.body.replaceChildren(f);
                      window.signatureRequests=[];
                      addEventListener('message',e=>{if(e.source===f.contentWindow&&e.data?.opsis==='subscribe')signatureRequests.push(e.data.pointer);});
                      window.signatureSend=d=>f.contentWindow.postMessage({opsis:true,...d},'*');
                      window.signatureApi=()=>f.contentWindow.OpsisGlassSignature;
                      window.signatureFrames={};
                      window.signatureCapture=key=>{
                        const api=signatureApi();api.renderAt(2.5);
                        const state=api.status(),doc=f.contentDocument;
                        let pixels;
                        if(state.renderer==='WebGL'){
                          const c=doc.getElementById('gpu'),gl=c.getContext('webgl');
                          pixels=new Uint8Array(c.width*c.height*4);
                          gl.readPixels(0,0,c.width,c.height,gl.RGBA,gl.UNSIGNED_BYTE,pixels);
                          if(gl.getError()!==0)throw Error('Signature WebGL readback failed');
                        }else{
                          const c=doc.getElementById('fx');
                          pixels=c.getContext('2d').getImageData(0,0,c.width,c.height).data;
                        }
                        signatureFrames[key]=pixels;
                        return state;
                      };
                    })()
                    """);
                bool signatureReady=false;
                for(int attempt=0;attempt<80&&!signatureReady;attempt++){
                    await Task.Delay(150);
                    signatureReady=await core.ExecuteScriptAsync("signatureApi()?.status().ready===true")=="true";
                }
                if(!signatureReady)throw new Exception("Signature child assets not ready");
                await core.ExecuteScriptAsync("signatureSend({type:'hello',version:1});signatureSend({type:'host-policy',policy:{targetFps:30,renderScale:1,pixelBudget:921600,reducedMotion:false}})");
                foreach(var renderer in new[]{"Auto","Canvas2D"}){
                    var label=renderer=="Auto"?"gpu":"cpu";
                    await core.ExecuteScriptAsync($"signatureApi().configure({{renderer:'{renderer}',quality:'Balanced',adaptive:false,pointerStrength:1}});signatureApi().resume();signatureSend({{type:'pointer',x:0,y:0,overDesktop:false}})");
                    await Task.Delay(1300);
                    await core.ExecuteScriptAsync($"signatureCapture('{label}-neutral')");
                    foreach(var (side,x,y) in new[]{("left",.22,.47),("right",.78,.53)}){
                        string sample=JsonSerializer.Serialize(new{type="pointer",x,y,overDesktop=true});
                        await core.ExecuteScriptAsync($"signatureApi().resume();signatureSend({sample})");
                        await Task.Delay(1000);
                        var state=await core.ExecuteScriptAsync($"signatureCapture('{label}-{side}')");
                        using(var parsed=JsonDocument.Parse(state)){
                            var root=parsed.RootElement;
                            if(root.GetProperty("renderer").GetString()!=(renderer=="Auto"?"WebGL":"Canvas2D")||
                                root.GetProperty("pointer").GetProperty("weight").GetDouble()<.9)
                                throw new Exception("Signature renderer or pointer inactive: "+state);
                        }
                        using var png=File.Create(Path.Combine(results.FullName,$"signature-{label}-{side}.png"));
                        await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,png);
                    }
                    await core.ExecuteScriptAsync("signatureApi().resume();signatureApi().configure({pointerStrength:0});signatureSend({type:'pointer',x:1,y:0,overDesktop:true})");
                    await Task.Delay(250);
                    await core.ExecuteScriptAsync($"signatureCapture('{label}-disabled')");
                }
                var signatureEvidence=await core.ExecuteScriptAsync("""
                    (() => {
                      function changed(a,b){
                        if(a.length!==b.length)return -1;
                        let n=0;for(let i=0;i<a.length;i+=4)
                          if(Math.abs(a[i]-b[i])+Math.abs(a[i+1]-b[i+1])+Math.abs(a[i+2]-b[i+2])>6)n++;
                        return n;
                      }
                      const results=['gpu','cpu'].map(k=>{
                        const leftVsRight=changed(signatureFrames[k+'-left'],signatureFrames[k+'-right']);
                        const disabledVsNeutral=changed(signatureFrames[k+'-disabled'],signatureFrames[k+'-neutral']);
                        return {k,leftVsRight,disabledVsNeutral,pass:leftVsRight>100&&disabledVsNeutral===0};
                      });
                      const subscription=signatureRequests.includes(true)&&signatureRequests.at(-1)===false;
                      return {results,subscription,pass:subscription&&results.every(r=>r.pass)};
                    })()
                    """);
                File.WriteAllText(Path.Combine(results.FullName,"signature-pointer-evidence.json"),signatureEvidence);
                using(var evidence=JsonDocument.Parse(signatureEvidence))
                    if(!evidence.RootElement.GetProperty("pass").GetBoolean())
                        throw new Exception("Signature interactive pixel comparison failed: "+signatureEvidence);

                // Exact predecessor and current source, isolated from the installed page.
                // No extra shipping renderer; reuse the real Studio JS on both sides.
                var comparisonRoot = Environment.GetEnvironmentVariable("OPSIS_REMASTER_COMPARE");
                if (!string.IsNullOrWhiteSpace(comparisonRoot))
                {
                    var comparison = Directory.CreateDirectory(comparisonRoot);
                    var snapshots = new List<object>();
                    foreach (var side in new[] { "before", "after" })
                    {
                        var folder = Path.Combine(comparison.FullName, side);
                        if (!File.Exists(Path.Combine(folder, "studio-landscapes.js")) ||
                            !File.Exists(Path.Combine(folder, "studio-scenes.js")))
                            throw new Exception("Missing exact comparison shaders: " + side);
                        File.WriteAllText(Path.Combine(folder, "index.html"), """
                            <!doctype html><meta charset="utf-8"><canvas id="frame"></canvas>
                            <script src="studio-landscapes.js"></script><script src="studio-scenes.js"></script>
                            """);
                    }
                    core.SetVirtualHostNameToFolderMapping("remaster.test", comparison.FullName,
                        CoreWebView2HostResourceAccessKind.DenyCors);
                    foreach (var side in new[] { "before", "after" })
                    {
                        var navigation = new TaskCompletionSource<bool>();
                        EventHandler<CoreWebView2NavigationCompletedEventArgs> completed = (_, e) => navigation.TrySetResult(e.IsSuccess);
                        core.NavigationCompleted += completed;
                        try {
                            core.Navigate("https://remaster.test/" + side + "/index.html");
                            if (!await navigation.Task.WaitAsync(TimeSpan.FromSeconds(30)))
                                throw new Exception("Comparison navigation failed: " + side);
                        } finally { core.NavigationCompleted -= completed; }
                        await core.ExecuteScriptAsync("""
                            (() => {
                              const original=HTMLCanvasElement.prototype.getContext;
                              HTMLCanvasElement.prototype.getContext=function(type,options) {
                                return type==='webgl' ? original.call(this,type,{...options,failIfMajorPerformanceCaveat:false})
                                  : original.call(this,type,options);
                              };
                            })()
                            """);
                        foreach (var (w,h) in Environment.GetEnvironmentVariable("OPSIS_REMASTER_4K")=="1"
                            ? new[] { (2560,1440),(3840,2160) } : new[] { (2560,1440) })
                        foreach (var (id,slug) in new[] { ("Studio Canyon","canyon"),("Studio Fireflies","fireflies"),("Studio Snowfall","snowfall"),("Studio Caldera","caldera") })
                        {
                            // Keep JavaScript braces literal. Serialize parameters separately
                            // instead of interpolating the C# raw JavaScript string.
                            var parameters = JsonSerializer.Serialize(new { width = w, height = h, scene = id });
                            var script = """
                                ((options) => {
                                  const c=document.getElementById('frame');c.width=options.width;c.height=options.height;
                                  const ctx=c.getContext('2d');
                                  const start=performance.now();
                                  OpsisStudioScenes.draw(ctx,options.scene,c.width,c.height,4,{x:.5,y:.5,weight:0});
                                  const render=OpsisStudioScenes.status();
                                  window.remasterPng=c.toDataURL('image/png').split(',')[1];
                                  const sample=ctx.getImageData(c.width>>1,c.height>>1,1,1).data;
                                  return {width:c.width,height:c.height,renderer:render.mode,reason:render.reason,
                                    alpha:sample[3],length:window.remasterPng.length,elapsedMs:performance.now()-start};
                                })
                                """ + "(" + parameters + ")";
                            var result = await core.ExecuteScriptAsync(script).WaitAsync(TimeSpan.FromMinutes(3));
                            using var parsed=JsonDocument.Parse(result);
                            var data=parsed.RootElement;
                            if (data.GetProperty("renderer").GetString()!="webgl" ||
                                data.GetProperty("width").GetInt32()!=w || data.GetProperty("height").GetInt32()!=h ||
                                data.GetProperty("alpha").GetInt32()!=255)
                                throw new Exception("Remaster frame render failed: "+result);
                            int length=data.GetProperty("length").GetInt32();
                            if(length<=0 || length>64*1024*1024)throw new Exception("Unexpected PNG size");
                            var name=$"remaster-{slug}-{side}-{w}x{h}.png";
                            using(var output=File.Create(Path.Combine(results.FullName,name)))
                            {
                                // Chunked transport avoids WebView2 message-size dependence.
                                for(int offset=0;offset<length;offset+=262144)
                                {
                                    var end=Math.Min(length,offset+262144);
                                    var chunk=await core.ExecuteScriptAsync($"window.remasterPng.slice({offset},{end})").WaitAsync(TimeSpan.FromSeconds(30));
                                    var encoded=JsonSerializer.Deserialize<string>(chunk);
                                    if(encoded is null || encoded.Length!=end-offset)
                                        throw new Exception("Incomplete PNG transfer: "+name);
                                    var bytes=Convert.FromBase64String(encoded);
                                    await output.WriteAsync(bytes);
                                }
                            }
                            using(var image=System.Drawing.Image.FromFile(Path.Combine(results.FullName,name)))
                                if(image.Width!=w||image.Height!=h)throw new Exception("PNG dimensions mismatch");
                            snapshots.Add(new { side, id, file=name, width=w, height=h, sha256=Convert.ToHexString(
                                System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(results.FullName,name)))).ToLowerInvariant(),
                                renderer="webgl", elapsedMs=data.GetProperty("elapsedMs").GetDouble() });
                            await core.ExecuteScriptAsync("window.remasterPng=null;OpsisStudioScenes.release()");
                        }
                    }
                    int expectedFrames=Environment.GetEnvironmentVariable("OPSIS_REMASTER_4K")=="1"?16:8;
                    if(snapshots.Count!=expectedFrames)throw new Exception("Incomplete before/after frame set");
                    File.WriteAllText(Path.Combine(results.FullName,"remaster-comparison-evidence.json"),
                        JsonSerializer.Serialize(new { baseline=Environment.GetEnvironmentVariable("OPSIS_REMASTER_BASE_SHA"),
                            source=Environment.GetEnvironmentVariable("GITHUB_SHA"), fixedTime=4, neutral=true,
                            expectedFrames, snapshots, scope="Hosted software WebGL fixed-frame evidence, not physical GPU or aesthetic approval" }));
                }

                // Same published product assembly and existing WebView2 harness.
                if (Environment.GetEnvironmentVariable("OPSIS_MUSIC_EVIDENCE") == "1")
                    await MusicVisualEvidence.CaptureAsync(core, wallpaper, results.FullName);
                status = 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); }
            finally { form.Close(); }
        };
        Application.Run(form);
        return status;
    }
}
