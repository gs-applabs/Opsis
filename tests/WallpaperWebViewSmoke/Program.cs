using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text.Json;
internal static class Program
{
    [STAThread] static int Main(string[] args)
    {
        if(args.Length!=3 || File.Exists(args[2]) || Environment.Version.Major!=11 || System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture!=System.Runtime.InteropServices.Architecture.X64) return 2;
        Application.EnableVisualStyles();
        using var form=new Form{ClientSize=new Size(640,360)};
        using var web=new WebView2{Dock=DockStyle.Fill};form.Controls.Add(web);
        var status=1;var profile=Path.Combine(Path.GetTempPath(),"opsis-r30-"+Guid.NewGuid().ToString("N"));
        form.Shown+=async (_,_)=>{
            try{
                var env=await CoreWebView2Environment.CreateAsync(userDataFolder:profile).WaitAsync(TimeSpan.FromSeconds(45));
                await web.EnsureCoreWebView2Async(env).WaitAsync(TimeSpan.FromSeconds(45));
                var core=web.CoreWebView2;var loaded=new TaskCompletionSource<bool>();
                core.NavigationCompleted+=(_,e)=>loaded.TrySetResult(e.IsSuccess);
                core.Navigate(new Uri(Path.GetFullPath(args[0])).AbsoluteUri);
                if(!await loaded.Task.WaitAsync(TimeSpan.FromSeconds(30))) throw new Exception("Navigation failed");
                await core.CallDevToolsProtocolMethodAsync("Emulation.setEmulatedMedia","{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"no-preference\"}]}");
                Console.WriteLine(await core.ExecuteScriptAsync("JSON.stringify({reduced:matchMedia('(prefers-reduced-motion: reduce)').matches})"));
                var uri=JsonSerializer.Serialize(new Uri(Path.GetFullPath(args[1])).AbsoluteUri);
                await core.ExecuteScriptAsync("window.r92Uri="+uri+";window.r92Advances=0;bridge=()=>({GetCurrentVideoUri:async()=>window.r92Uri,AdvanceVideo:async()=>{window.r92Advances++;return window.r92Uri;}});cfg.mode='Video';cfg.perf={reducedMotion:false};void playCurrentVideo();");
                async Task<JsonElement> state(){
                    using var d=JsonDocument.Parse(await core.ExecuteScriptAsync("(()=>{const v=videoLayers[ensureVideoRecovery().state().active];return {t:v.currentTime,paused:v.paused,w:v.videoWidth,h:v.videoHeight,error:v.error?.code??0,reduced:reduceWallpaperMotion(),hostPaused:isPaused,muted:v.muted,ready:v.readyState}})()"));
                    return d.RootElement.Clone();
                }
                async Task<JsonElement> until(Func<JsonElement,bool> predicate){
                    for(int i=0;i<100;i++){var s=await state();if(s.GetProperty("error").GetInt32()!=0)throw new Exception("Media error "+s);if(predicate(s))return s;await Task.Delay(100);}
                    throw new Exception("Playback timeout "+await state());
                }
                var playing=await until(s=>s.GetProperty("w").GetInt32()==192&&s.GetProperty("h").GetInt32()==108&&!s.GetProperty("paused").GetBoolean()&&s.GetProperty("t").GetDouble()>.4);
                await core.ExecuteScriptAsync("window.motionDeskSetPaused(true)");
                var paused=await until(s=>s.GetProperty("paused").GetBoolean());
                await Task.Delay(500);var still=await state();
                if(Math.Abs(still.GetProperty("t").GetDouble()-paused.GetProperty("t").GetDouble())>.05)throw new Exception("Pause clock advanced");
                await core.ExecuteScriptAsync("window.motionDeskSetPaused(false)");
                var resumed=await until(s=>!s.GetProperty("paused").GetBoolean()&&s.GetProperty("t").GetDouble()>still.GetProperty("t").GetDouble()+.25);
                await core.ExecuteScriptAsync("window.motionDeskSetPaused(true)");var before=await state();
                await core.ExecuteScriptAsync("void playCurrentVideo()");await Task.Delay(200);var after=await state();
                if(!after.GetProperty("paused").GetBoolean()||Math.Abs(after.GetProperty("t").GetDouble()-before.GetProperty("t").GetDouble())>.05)throw new Exception("Same URI refresh reset or resumed");
                // Exercise a real failed media load and explicit recovery in the updated page.
                await core.ExecuteScriptAsync("window.motionDeskSetPaused(false);");
                await until(s=>!s.GetProperty("paused").GetBoolean());
                var missing=JsonSerializer.Serialize(new Uri(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!,"missing-"+Guid.NewGuid().ToString("N")+".webm")).AbsoluteUri);
                await core.ExecuteScriptAsync("window.r92Uri="+missing+";void playCurrentVideo();");
                async Task<bool> jsTrue(string expression) => (await core.ExecuteScriptAsync(expression))=="true";
                bool released=false;
                for(int i=0;i<120;i++){
                    if(await jsTrue("ensureVideoRecovery().state().failed && !ensureVideoRecovery().state().busy && videoLayers.every(v=>v.paused && v.getAttribute('src')===null)")){released=true;break;}
                    await Task.Delay(100);
                }
                if(!released)throw new Exception("Failed media was not released");
                await Task.Delay(700);
                if(!await jsTrue("window.r92Advances===0"))throw new Exception("Automatic retry unexpectedly advanced playlist");
                await core.ExecuteScriptAsync("window.r92Uri="+uri+";void advanceVideo();");
                var recovered=await until(s=>s.GetProperty("w").GetInt32()==192&&s.GetProperty("h").GetInt32()==108&&!s.GetProperty("paused").GetBoolean()&&s.GetProperty("t").GetDouble()>.25);
                if(!await jsTrue("!ensureVideoRecovery().state().failed && window.r92Advances===1"))throw new Exception("Manual recovery state mismatch");
                var result=new {runtime=Environment.Version.ToString(),hostPagePlayback=true,clockPauseResume=true,sameUriRefreshPreserved=true,failedMediaReleased=true,automaticRetrySuppressed=true,manualRecovery=true,recovered,bridgeIsTestDouble=true,desktopWorkerWCertified=false,hardwareCertified=false,webViewVersion=core.Environment.BrowserVersionString,playing,paused,still,resumed,after};
                using var output=new FileStream(args[2],FileMode.CreateNew);
                JsonSerializer.Serialize(output,result,new JsonSerializerOptions{WriteIndented=true});
                Console.WriteLine(JsonSerializer.Serialize(result));status=0;
            }catch(Exception e){Console.Error.WriteLine(e);}finally{form.Close();}
        };
        Application.Run(form);web.Dispose();
        try{Directory.Delete(profile,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        return status;
    }
}