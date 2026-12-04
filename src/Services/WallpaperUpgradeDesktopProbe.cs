using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MotionDesk.Widgets;

namespace MotionDesk.Services;

// Only for an isolated GitHub Windows VM. Real host/COM/WorkerW, not the standalone WebView harness.
internal static class WallpaperUpgradeDesktopProbe
{
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string? windowName);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint="SystemParametersInfoW", SetLastError=true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool GetMotionPreference(uint action, uint param, out int value, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint="SystemParametersInfoW", SetLastError=true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetMotionPreference(uint action, uint param, IntPtr value, uint flags);

    internal static int Run(string fixtureFolder, string reportPath)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("OPSIS_E2E") != "1" ||
            Environment.Version.Major != 11 ||
            System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.X64)
            return 2;
        string? temp = Environment.GetEnvironmentVariable("RUNNER_TEMP");
        string? appdata = Environment.GetEnvironmentVariable("OPSIS_APPDATA");
        if (string.IsNullOrEmpty(temp) || string.IsNullOrEmpty(appdata)) return 2;
        var root = Path.GetFullPath(temp).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var data = Path.GetFullPath(appdata);
        var fixture = Path.GetFullPath(fixtureFolder);
        reportPath = Path.GetFullPath(reportPath);
        if (!data.StartsWith(root, StringComparison.OrdinalIgnoreCase) ||
            !fixture.StartsWith(root, StringComparison.OrdinalIgnoreCase) ||
            Directory.Exists(data) || File.Exists(data) || File.Exists(reportPath) ||
            !Directory.Exists(fixture)) return 2;

        var checks = new List<string>();
        var lastPlayback = new List<object>();
        bool actualComRestorationVerified = false;
        string[] attachTail = [];
        bool progmanPresent = false;
        int? originalUiEffects = null, originalClientAnimation = null;
        bool motionPreferencesRestored = false;
        bool motionPrepared = false;
        WallpaperHostEngine? host = null;
        bool startupBefore = StartupManager.IsStartupEnabled();
        int result = 1;
        string Sha(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant();
        void Require(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            checks.Add("PASS " + name);
        }
        void Pump(int milliseconds)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < milliseconds)
            { Application.DoEvents(); Thread.Sleep(15); }
        }
        T Await<T>(Task<T> task)
        {
            var clock = Stopwatch.StartNew();
            while (!task.IsCompleted && clock.ElapsedMilliseconds < 5000) Pump(20);
            if (!task.IsCompleted) throw new TimeoutException("Desktop WebView script timeout");
            return task.GetAwaiter().GetResult();
        }
        void Until(Func<bool> predicate, string name)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 25000)
            {
                Pump(100);
                if (predicate()) { checks.Add("PASS " + name); return; }
            }
            throw new TimeoutException(name);
        }
        bool Playing(string path, int width, int height)
        {
            var windows = Application.OpenForms.OfType<WallpaperWindow>().Where(w => !w.IsDisposed).ToArray();
            lastPlayback.Clear();
            if (windows.Length == 0) return false;
            string uri = JsonSerializer.Serialize(new Uri(path).AbsoluteUri);
            bool all = true;
            foreach (var window in windows)
            {
                var core = window.MusicRenderer;
                JsonElement? snapshot = null;
                if (core != null)
                {
                    string script = "(()=>{if(typeof ensureVideoRecovery!=='function')return {controller:false};"
                        + "const r=ensureVideoRecovery().state(),v=videoLayers[r.active];return {controller:true,mode:cfg.mode,"
                        + "uri:r.current,failed:r.failed,busy:r.busy,paused:v.paused,hostPaused:isPaused,reduced:reduceWallpaperMotion(),"
                        + "ready:v.readyState,error:v.error?.code??0,width:v.videoWidth,height:v.videoHeight,time:v.currentTime,"
                        + "matches:cfg.mode==='Video'&&r.current===" + uri
                        + "&&!r.failed&&!v.paused&&v.videoWidth===" + width + "&&v.videoHeight===" + height + "&&v.currentTime>0.15};})()";
                    using var d = JsonDocument.Parse(Await(core.ExecuteScriptAsync(script)));
                    snapshot = d.RootElement.Clone();
                }
                bool match = window.Visible && window.IsAttached && snapshot is JsonElement q &&
                    q.ValueKind == JsonValueKind.Object && q.TryGetProperty("matches",out var m) && m.ValueKind == JsonValueKind.True;
                lastPlayback.Add(new { visible=window.Visible, attached=window.IsAttached, coreReady=core!=null, snapshot });
                all &= match;
            }
            return all;
        }
        string Ticket(string candidate)
        {
            var p = Path.Combine(fixture, Path.GetFileNameWithoutExtension(candidate) + "-TRIAL.json");
            var fields = new {
                schema=1, scope="desktop-session-trial-only", collection="standard", wallpaperId="r94-fixture",
                mode="Video", originalPath=Path.Combine(fixture,"original.webm"),
                originalFingerprint=new string('a',64), candidatePath=candidate, candidateSHA256=Sha(candidate),
                candidateBytes=new FileInfo(candidate).Length, profile=new[]{1280,720,30},
                bundleFingerprint=new string('b',64), productionEligible=false
            };
            using (var stream = new FileStream(p,FileMode.CreateNew)) JsonSerializer.Serialize(stream,fields);
            return p;
        }
        void StartTrial(string ticket)
        {
            var trial = WallpaperUpgradeTrial.Open(ticket);
            if (!host!.StartUpgradeTrial(trial)) { trial.Dispose(); throw new InvalidOperationException("Trial start rejected"); }
        }
        try
        {
            Directory.CreateDirectory(data);
            Require(string.Equals(Path.GetFullPath(AppPaths.AppDataFolder),data,StringComparison.OrdinalIgnoreCase),"isolated appdata");
            // The disposable hosted VM defaults to reduced motion. Enable motion only
            // for this explicit CI scenario; do not bypass the production motion policy.
            Require(GetMotionPreference(0x103e,0,out int uiEffects,0),"read VM UI effects");
            Require(GetMotionPreference(0x1042,0,out int clientAnimation,0),"read VM client animations");
            originalUiEffects=uiEffects; originalClientAnimation=clientAnimation;
            Require(!SystemInformation.HighContrast,"VM is not in high contrast");
            if (uiEffects==0) Require(SetMotionPreference(0x103f,0,new IntPtr(1),2),"enable VM UI effects for test");
            if (clientAnimation==0) Require(SetMotionPreference(0x1043,0,new IntPtr(1),2),"enable VM client animations for test");
            var app=AppSettings.Load(); app.Glass.ReducedEffects=false; app.Save();
            Require(SystemInformation.UIEffectsEnabled,"VM UI effects enabled");
            motionPrepared=true;
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            string original=Path.Combine(fixture,"original.webm"), candidate=Path.Combine(fixture,"candidate.webm");
            string bad=Path.Combine(fixture,"invalid.webm");
            Require(File.Exists(original)&&File.Exists(candidate)&&!File.Exists(bad),"isolated media fixtures");
            // Deliberately nonplayable test-only EBML header; the real browser must report failure.
            File.WriteAllBytes(bad,[0x1a,0x45,0xdf,0xa3,1,2,3,4]);
            string validTicket=Ticket(candidate), invalidTicket=Ticket(bad);
            string originalHash=Sha(original), candidateHash=Sha(candidate);
            var settings=WallpaperSettings.Load();
            settings.Mode="Video";settings.VideoPath="";settings.VideoPaths=[original];
            settings.CurrentVideoIndex=0;settings.WeatherShowInfo=false;settings.WeatherLocationPrompted=true;
            settings.ScheduleEnabled=false;settings.RotateEveryMinutes=0;settings.AudioEnabled=false;
            settings.ScreenVideoOverride.Clear();settings.Save();
            host=WallpaperHostEngine.Instance;host.Enable();
            Until(()=>Playing(original,960,540),"actual attached original WebView playback");
            string config=Path.Combine(data,"wallpaper.json"), saved=Sha(config);
            StartTrial(validTicket);
            Until(()=>Playing(candidate,1280,720),"actual attached cinematic trial playback");
            Require(Sha(config)==saved,"trial preserved persisted wallpaper settings");
            Require(host.EndUpgradeTrial(),"explicit original return");
            Until(()=>Playing(original,960,540),"original restored through real host");
            Require(Sha(config)==saved,"explicit return preserved settings");
            StartTrial(invalidTicket);
            // Do not call ReportTrialPlaybackFailure directly. Browser media error must traverse the real COM bridge.
            Until(()=>host.UpgradeTrialUri(WallpaperSettings.Load())==null && Playing(original,960,540),
                "automatic original restoration via actual media error and COM bridge");
            actualComRestorationVerified = true;
            Require(Sha(config)==saved,"automatic restoration preserved settings");
            Require(Sha(original)==originalHash&&Sha(candidate)==candidateHash,"media unchanged");
            // A successful restore must have released the failed trial's Windows file lease.
            using (File.Open(bad,FileMode.Open,FileAccess.Write,FileShare.ReadWrite)) {}
            Require(true,"failed trial lease released");
            host.Disable();
            Until(()=>!Application.OpenForms.OfType<WallpaperWindow>().Any(w=>!w.IsDisposed&&w.Visible),"no visible wallpaper window after disable");
            result=0;
        }
        catch(Exception ex) { checks.Add("FAIL " + ex); }
        finally
        {
            progmanPresent = FindWindow("Progman",null) != IntPtr.Zero;
            try
            {
                var log=Path.Combine(data,"wallpaper-attach.log");
                if (File.Exists(log)) attachTail=File.ReadLines(log).TakeLast(40).ToArray();
            }
            catch(Exception ex) { checks.Add("Diagnostic log unavailable: " + ex.Message); }
            try { host?.Disable(); } catch(Exception ex) { checks.Add("FAIL cleanup " + ex.Message);result=1; }
            if (!startupBefore) StartupManager.SetStartup(false);
            bool restored=true;
            if (originalUiEffects is int ui) restored &= SetMotionPreference(0x103f,0,new IntPtr(ui==0?0:1),2);
            if (originalClientAnimation is int anim) restored &= SetMotionPreference(0x1043,0,new IntPtr(anim==0?0:1),2);
            motionPreferencesRestored=restored;
            if (!restored) { checks.Add("FAIL restore VM motion preferences"); result=1; }
            using var stream=new FileStream(reportPath,FileMode.CreateNew);
            JsonSerializer.Serialize(stream,new { schema=1,passed=result==0,runtime=Environment.Version.ToString(),
                os=Environment.OSVersion.VersionString,actualHost=true,actualComBridge=actualComRestorationVerified,bridgeIsTestDouble=false,
                progmanPresent, lastPlayback, attachTail, originalUiEffects, originalClientAnimation, motionPrepared, motionPreferencesRestored,
                scope="disposable Windows VM with synthetic fixtures; not physical GPU or general Windows certification",
                checks },new JsonSerializerOptions{WriteIndented=true});
        }
        return result;
    }
}
