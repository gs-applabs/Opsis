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
                      return {results,pass:results.every(x=>x.pass)};
                    })()
                    """);
                File.WriteAllText(Path.Combine(results.FullName,"pointer-depth-evidence.json"),depthResult);
                using(var evidence=JsonDocument.Parse(depthResult))
                    if(!evidence.RootElement.GetProperty("pass").GetBoolean())
                        throw new Exception("Layered Studio pointer comparison failed: "+depthResult);
                status = 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); }
            finally { form.Close(); }
        };
        Application.Run(form);
        return status;
    }
}
