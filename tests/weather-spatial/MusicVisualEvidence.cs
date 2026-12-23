using Microsoft.Web.WebView2.Core;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal static class MusicVisualEvidence
{
    // Test only. The production overlay uses the guarded WallpaperMusicSurface
    // path; this harness executes its actual embedded installer in a disposable
    // WebView2 with the published wallpaper document, never a second renderer.
    private const string ProducerBlob = "e4094b2806d509e41286ca60975cb02319df6ace";
    private static readonly string[] Modes = [
        "bars","wave","circular","mirrorBars","dualWave","particles","starfield","tunnel","spiral","battery",
        "plasma","fireworks","ribbon","kaleidoscope","rain","pulseRings","gridWave","vortex","sunburst","bubbles",
        "waterfall","frequencyTerrain","stereoConstellation","auroraRibbons","harmonicLattice","cinematicOrbit","cymaticPlate","spectralPrism","ferrofluid","sonicMechanism"
    ];

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    internal static async Task CaptureAsync(CoreWebView2 core, string wallpaper, string output)
    {
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true")
            throw new InvalidOperationException("Music evidence requires the isolated CI harness.");
        var publish=Directory.GetParent(Directory.GetParent(wallpaper)!.FullName)!.FullName;
        var assembly=Assembly.LoadFrom(Path.Combine(publish,"Opsis.dll"));
        using var resource=assembly.GetManifestResourceStream("OpsisMusicOverlay.suite-visualizers.js")
            ?? throw new InvalidOperationException("Published shared renderer missing");
        using var bytes=new MemoryStream();resource.CopyTo(bytes);
        var jsBytes=bytes.ToArray();
        // Git blob identity, not a signature or cryptographic publisher claim.
        var header=Encoding.ASCII.GetBytes("blob "+jsBytes.Length+"\0");
        var blob=Convert.ToHexString(SHA1.HashData(header.Concat(jsBytes).ToArray())).ToLowerInvariant();
        if(blob!=ProducerBlob)throw new InvalidOperationException("Published shared renderer differs from pinned Media Suite producer: "+blob);
        var owner=assembly.GetType("OpsisMusicOverlay.WallpaperMusicSurface",true)!;
        var field=owner.GetField("Installer",BindingFlags.Static|BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Actual installer script owner missing");
        var installer=(field.GetValue(null) as Lazy<string>)?.Value
            ?? throw new InvalidOperationException("Actual installer script missing");
        var navigation=new TaskCompletionSource<bool>();
        EventHandler<CoreWebView2NavigationCompletedEventArgs> completed=(_,e)=>navigation.TrySetResult(e.IsSuccess);
        core.NavigationCompleted+=completed;
        try{
            core.Navigate("https://weather.test/index.html");
            if(!await navigation.Task.WaitAsync(TimeSpan.FromSeconds(30)))throw new InvalidOperationException("Published wallpaper navigation failed");
        }finally{core.NavigationCompleted-=completed;}
        // The real product Guard enforces file URI / exact local page. This CI
        // uses the existing virtual-host mapping; it intentionally does not claim
        // native Guard, session, physical audio or installed Explorer acceptance.
        // Hosted CI deliberately allows the existing shared shader to exercise
        // SwiftShader. The actual product keeps its major-performance-caveat
        // rejection and intact Canvas fallback. No production flag is changed.
        await core.ExecuteScriptAsync("""
            (()=>{const original=HTMLCanvasElement.prototype.getContext;
              HTMLCanvasElement.prototype.getContext=function(type,options){
                return type==='webgl2'?original.call(this,type,{...options,failIfMajorPerformanceCaveat:false}):original.call(this,type,options);
              };return true;})()
            """);
        var initialized=await core.ExecuteScriptAsync("(()=>{"+installer+"})()").WaitAsync(TimeSpan.FromSeconds(20));
        if(initialized!="true")throw new InvalidOperationException("Actual embedded overlay installer returned "+initialized);
        using var brandResource=assembly.GetManifestResourceStream("opsis-spectrum-glass.png")
            ?? throw new InvalidOperationException("Published Spectrum emblem missing");
        using var brandStream=new MemoryStream();brandResource.CopyTo(brandStream);
        var brandBytes=brandStream.ToArray();
        if(brandBytes.Length==0)throw new InvalidOperationException("Published Spectrum emblem empty");
        var expectedBrand="data:image/png;base64,"+Convert.ToBase64String(brandBytes);
        var expected=JsonSerializer.Serialize(Modes);
        var setup=await core.ExecuteScriptAsync("""
            (() => {
              if(JSON.stringify(OpsisSharedVisualizers.modes)!==JSON.stringify(EXPECTED) || !window.opsisMusicPainter || typeof window.opsisSuiteVisualizer?.diagnostics!=='function' || document.querySelectorAll('#opsisMusicVisualizer').length!==1)return {modes:OpsisSharedVisualizers.modes,painter:!!window.opsisMusicPainter,canvasCount:document.querySelectorAll('#opsisMusicVisualizer').length};
              cfg.mode='Waves';isPaused=false;
              const wx=document.getElementById('wxInfo');if(wx)wx.style.display='none';
              const encode=a=>btoa(String.fromCharCode(...a));
              const frequency=encode(Uint8Array.from({length:512},(_,i)=>i<16?245:Math.round(65+140*Math.exp(-i/240)*(.5+.5*Math.sin(i/11)))));
              const wave=encode(Uint8Array.from({length:256},(_,i)=>Math.round(128+75*Math.sin(i/13)+18*Math.sin(i/5))));
              const right=encode(Uint8Array.from({length:256},(_,i)=>Math.round(128+65*Math.cos(i/11))));
              const frame={x:.5,y:.65,width:100,height:100,colors:['#87eaff','#a896ff','#ff8bc9','#ffe7ac'],bands:Array.from({length:64},(_,i)=>.3+.5*Math.exp(-i/28)),preview:false,reducedMotion:true,frequency,waveform:wave,stereoLeft:wave,stereoRight:right,updateCover:false};
              const suite=window.opsisSuiteVisualizer,draw=suite.draw;
              let sample=null;
              suite.draw=function(mode,ctx,x,y,w,h,f,t,p,stereo){
                const result=draw(mode,ctx,x,y,w,h,f,t,p,stereo),m=ctx.getTransform(),c=ctx.canvas;
                const left=Math.max(0,Math.floor(m.a*x+m.e)),top=Math.max(0,Math.floor(m.d*y+m.f)),right=Math.min(c.width,Math.ceil(m.a*(x+w)+m.e)),bottom=Math.min(c.height,Math.ceil(m.d*(y+h)+m.f));
                if(right<=left||bottom<=top){sample={mode,result,visible:0,stereo:false};return result;}
                const pixels=ctx.getImageData(left,top,right-left,bottom-top).data;let visible=0,hash=2166136261;
                for(let i=0;i<pixels.length;i+=4){if(pixels[i+3])visible++;for(let j=0;j<4;j++)hash=Math.imul(hash^pixels[i+j],16777619)>>>0;}
                sample={mode,result,visible,hash,backend:suite.status().backend,reason:suite.diagnostics().reason,resolution:suite.resolution(),feedback:suite.feedback(),stereo:Array.isArray(stereo)&&stereo.length===2,region:[left,top,right,bottom]};
                return result;
              };
              window.opsisMusicEvidence={
                run(mode,kind='paired'){
                  suite.reset();let result;
                  const input={...frame,colors:OpsisSharedVisualizers.cinematicPalettes[mode]||frame.colors,preset:mode,preview:kind==='preview',reducedMotion:kind!=='live',stereoLeft:kind==='mono'?null:frame.stereoLeft,stereoRight:kind==='mono'?null:frame.stereoRight};
                  for(let i=0;i<36;i++){sample=null;result=opsisMusicPainter.paint(input);if(i>=9&&sample?.visible>0)break;}
                  const c=document.getElementById('opsisMusicVisualizer');
                  return {mode,result,sample,width:c.width,height:c.height,visible:c.style.visibility==='visible',pointerTransparent:getComputedStyle(c).pointerEvents==='none'};
                },
                promotional(expectedBrand,kind){
                  const c=document.getElementById('opsisMusicVisualizer'),ctx=c.getContext('2d'),original=ctx.drawImage;
                  const now=Object.getOwnPropertyDescriptor(performance,'now');
                  let emblem=null, result=false;
                  // Fix time in this test only, isolating the frequency response.
                  Object.defineProperty(performance,'now',{configurable:true,value:()=>12000});
                  ctx.drawImage=function(image,...args){
                    if(image instanceof HTMLImageElement && image.src===expectedBrand)
                      emblem={width:image.naturalWidth,height:image.naturalHeight,rect:args};
                    return original.call(this,image,...args);
                  };
                  try{
                    const input={...frame,trackKey:'promotional-evidence',preset:'spectrumPromotional',
                      colors:['#173c78','#35cbf9','#c651ed','#dfefff'],
                      reducedMotion:kind==='still',frequency:encode(new Uint8Array(512).fill(kind==='loud'?230:0))};
                    for(let i=0;i<36;i++){sample=null;result=opsisMusicPainter.paint(input);}
                    const data=ctx.getImageData(0,0,c.width,c.height).data;
                    let visible=0,hash=2166136261;
                    for(let i=0;i<data.length;i+=4){if(data[i+3])visible++;for(let k=0;k<4;k++)hash=Math.imul(hash^data[i+k],16777619)>>>0;}
                    return {result,emblem,visible,hash,shown:c.style.visibility==='visible',
                      pointerTransparent:getComputedStyle(c).pointerEvents==='none',sharedDraw:sample!==null,
                      width:c.width,height:c.height};
                  }finally{
                    ctx.drawImage=original;
                    if(now)Object.defineProperty(performance,'now',now);else delete performance.now;
                  }
                },
                stop(){suite.draw=draw;opsisMusicPainter.remove();return !document.getElementById('opsisMusicVisualizer')&&!window.opsisMusicPainter;},
                hidden(mode){cfg.mode=mode;const c=document.getElementById('opsisMusicVisualizer');const result=opsisMusicPainter.paint({...frame,preset:'bars'});cfg.mode='Waves';return result&&c.style.visibility==='hidden';},
                paused(){isPaused=true;const c=document.getElementById('opsisMusicVisualizer');const result=opsisMusicPainter.paint({...frame,preset:'bars'});isPaused=false;return result&&c.style.visibility==='hidden';}
              };
              return true;
            })()
            """.Replace("EXPECTED",expected));
        if(setup!="true")throw new InvalidOperationException("Shared mode inventory or actual canvas missing: "+setup);
        var results=new List<object>();
        foreach(var mode in Modes)
        {
            var json=await core.ExecuteScriptAsync("opsisMusicEvidence.run("+JsonSerializer.Serialize(mode)+")").WaitAsync(TimeSpan.FromSeconds(30));
            using var parsed=JsonDocument.Parse(json);var root=parsed.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty("sample",out var sample)||sample.ValueKind!=JsonValueKind.Object)
                throw new InvalidOperationException("Actual overlay sample missing for "+mode+": "+json);
            if(!root.GetProperty("result").GetBoolean()||!root.GetProperty("visible").GetBoolean()||
                !root.GetProperty("pointerTransparent").GetBoolean()||sample.GetProperty("mode").GetString()!=mode||
                !sample.GetProperty("result").GetBoolean()||sample.GetProperty("visible").GetInt32()<=0||
                (sample.GetProperty("backend").GetString()!="webgl2")||
                (mode=="stereoConstellation"&&!sample.GetProperty("stereo").GetBoolean()))
                throw new InvalidOperationException("Actual overlay region did not render "+mode+": "+json);
            var encoded=JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("document.getElementById('opsisMusicVisualizer').toDataURL('image/png').split(',')[1]"));
            if(string.IsNullOrEmpty(encoded)||encoded.Length>12*1024*1024)throw new InvalidOperationException("Invalid overlay PNG "+mode);
            var png=Convert.FromBase64String(encoded);var name="music-overlay-"+mode+".png";var target=Path.Combine(output,name);
            File.WriteAllBytes(target,png);
            using(var image=System.Drawing.Image.FromFile(target))
                if(image.Width!=root.GetProperty("width").GetInt32()||image.Height!=root.GetProperty("height").GetInt32())
                    throw new InvalidOperationException("Overlay PNG dimensions "+mode);
            if(Array.IndexOf(Modes,mode)>=20){
                await Task.Delay(100);
                using var screen=File.Create(Path.Combine(output,"music-wallpaper-"+mode+".png"));
                await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,screen);
            }
            results.Add(new {mode,file=name,sha256=Sha256(png),width=root.GetProperty("width").GetInt32(),height=root.GetProperty("height").GetInt32(),sample=sample.Clone()});
            Console.WriteLine("PASS actual published WebView2 music overlay: "+mode);
        }
        // Separate native-branded preset, never counted in the 30 producer modes.
        string promoCall="opsisMusicEvidence.promotional("+JsonSerializer.Serialize(expectedBrand)+",";
        string promotionalJson="";
        for(int i=0;i<30;i++){
            promotionalJson=await core.ExecuteScriptAsync(promoCall+"\"still\")").WaitAsync(TimeSpan.FromSeconds(20));
            using var probe=JsonDocument.Parse(promotionalJson);
            if(probe.RootElement.GetProperty("emblem").ValueKind==JsonValueKind.Object)break;
            await Task.Delay(100);
        }
        var promo=await core.ExecuteScriptAsync("""
            (() => {
              const run=kind=>opsisMusicEvidence.promotional(BRAND,kind);
              const still=run('still'),again=run('still'),quiet=run('quiet'),loud=run('loud');
              const all=[still,again,quiet,loud];
              const pass=all.every(x=>x.result&&x.shown&&x.pointerTransparent&&!x.sharedDraw&&x.emblem?.width>0&&x.emblem?.height>0&&x.visible>0)&&
                still.hash===again.hash&&quiet.hash!==loud.hash&&loud.visible>quiet.visible&&
                all.every(x=>JSON.stringify(x.emblem)===JSON.stringify(still.emblem));
              return {still,again,quiet,loud,pass};
            })()
            """.Replace("BRAND",JsonSerializer.Serialize(expectedBrand))).WaitAsync(TimeSpan.FromSeconds(30));
        using var promoDoc=JsonDocument.Parse(promo);
        if(!promoDoc.RootElement.GetProperty("pass").GetBoolean())throw new InvalidOperationException("Spectrum Promotional: "+promo);
        var promoEncoded=JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("document.getElementById('opsisMusicVisualizer').toDataURL('image/png').split(',')[1]"));
        if(string.IsNullOrEmpty(promoEncoded)||promoEncoded.Length>12*1024*1024)throw new InvalidOperationException("Invalid promotional PNG");
        var promoPng=Convert.FromBase64String(promoEncoded);
        File.WriteAllBytes(Path.Combine(output,"music-overlay-spectrumPromotional.png"),promoPng);
        await Task.Delay(100);
        using(var screenshot=File.Create(Path.Combine(output,"music-wallpaper-spectrumPromotional.png")))
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,screenshot);
        Console.WriteLine("PASS actual published Spectrum Promotional: exact embedded emblem, stationary reduced-motion composition and frequency response.");
        var stereo=await core.ExecuteScriptAsync("""
            (() => {
              const paired=opsisMusicEvidence.run('stereoConstellation','paired'),mono=opsisMusicEvidence.run('stereoConstellation','mono'),preview=opsisMusicEvidence.run('stereoConstellation','preview');
              const live=opsisMusicEvidence.run('plasma','live'),still=opsisMusicEvidence.run('plasma','preview');
              const applicationHidden=opsisMusicEvidence.hidden('Application'),pausedHidden=opsisMusicEvidence.paused(),removed=opsisMusicEvidence.stop();
              const pass=paired.sample.stereo&&!mono.sample.stereo&&preview.sample.stereo&&paired.sample.hash!==mono.sample.hash&&
                paired.sample.visible>mono.sample.visible&&mono.sample.visible>0&&live.sample.feedback.active&&live.sample.feedback.frames>1&&!still.sample.feedback.active&&still.sample.feedback.bytes===0&&applicationHidden&&pausedHidden&&removed;
              return {paired,mono,preview,live,still,applicationHidden,pausedHidden,removed,pass};
            })()
            """).WaitAsync(TimeSpan.FromSeconds(30));
        using var stereoDoc=JsonDocument.Parse(stereo);
        if(!stereoDoc.RootElement.GetProperty("pass").GetBoolean())throw new InvalidOperationException("Stereo fallback / overlay lifecycle: "+stereo);
        if(results.Count!=30||results.Select(x=>JsonSerializer.Serialize(x)).Distinct().Count()!=30)throw new InvalidOperationException("Incomplete mode evidence");
        File.WriteAllText(Path.Combine(output,"music-visual-evidence.json"),JsonSerializer.Serialize(new {
            commit=Environment.GetEnvironmentVariable("GITHUB_SHA"),producerBlob=blob,producerSha256=Sha256(jsBytes),
            scope="Published embedded renderer in real WebView2, synthetic independent sample vectors and CI software WebGL2; not native guard, installed Explorer, physical GPU/audio or comparative aesthetic certification",
            modes=results,stereo=stereoDoc.RootElement.Clone(),
            promotional=new {mode="spectrumPromotional",emblemSha256=Sha256(brandBytes),file="music-overlay-spectrumPromotional.png",sha256=Sha256(promoPng),samples=promoDoc.RootElement.Clone()}
        },new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine("PASS actual embedded shared renderer 30/30 plus separate Spectrum Promotional, paired versus mono fallback, preview and teardown.");
    }
}
