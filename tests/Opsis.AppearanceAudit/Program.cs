// Turns every built-in appearance option on, one by one and together, and records what really changed on screen.
// Usage: Opsis.AppearanceAudit <outDir> [Opsis.exe]   (Windows Sandbox or GitHub runner only)
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using MotionDesk.Services;
using MotionDesk.UI;
using MotionDesk.Widgets;

internal static class Program
{
    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string Search = @"Software\Microsoft\Windows\CurrentVersion\Search";
    private const string SearchHover = @"Software\Microsoft\Windows\CurrentVersion\Feeds\DSB";
    private const string StartKey = @"Software\Microsoft\Windows\CurrentVersion\Start";
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private static readonly (string Path, string Name)[] Watched =
    {
        (Advanced, "TaskbarAl"), (Advanced, "TaskbarDa"), (Advanced, "ShowTaskViewButton"), (Search, "SearchboxTaskbarMode"),
        (Advanced, "TaskbarGlomLevel"), (Advanced, "MMTaskbarGlomLevel"), (Advanced, "TaskbarBadges"), (Advanced, "MMTaskbarEnabled"),
        (Advanced, "MMTaskbarMode"), (Advanced, "TaskbarFlashing"), (Advanced, "ShowSecondsInSystemClock"), (Advanced, "TaskbarSd"),
        (Advanced, "TaskbarSn"), (SearchHover, "OpenOnHover"),
        (Advanced, "Start_Layout"), (StartKey, "ShowAllPinsList"), (Advanced, "Start_IrisRecommendations"), (StartKey, "ShowRecentList"),
        (Advanced, "Start_TrackDocs"),
        (Advanced, "HideFileExt"), (Advanced, "Hidden"), (Advanced, "UseCompactMode"), (Advanced, "LaunchTo"), (Advanced, "ShowStatusBar"),
        (Advanced, "ShowSyncProviderNotifications"), (Advanced, "ShowPreviewHandlers"),
        (Personalize, "EnableTransparency")
    };

    private static string _out = "";
    private static int _shot;
    private static StreamWriter _log = null!;
    private static Dictionary<string, object?> _original = new();

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 1) return 2;
        if (Environment.UserName != "WDAGUtilityAccount" && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
        {
            Console.Error.WriteLine("Refused: this audit changes Windows settings. Run it only in Windows Sandbox or on a CI runner.");
            return 2;
        }
        _out = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(Path.Combine(_out, "shots"));
        Environment.SetEnvironmentVariable("OPSIS_APPDATA", Path.Combine(_out, "appdata"));
        _log = new StreamWriter(Path.Combine(_out, "audit.jsonl"), append: false) { AutoFlush = true };
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.ThreadException += (_, e) => Log("unhandled-ui-exception", false, e.Exception.ToString());
        try
        {
            Environment_();
            _original = Snapshot();
            OpenSources();
            if (Environment.GetEnvironmentVariable("AUDIT_ONLY") == "engine") { Engine(); EngineStart(); ClassicMenu(); Eras(); }
            else if (Environment.GetEnvironmentVariable("AUDIT_ONLY") == "eras") Eras();
            else if (Environment.GetEnvironmentVariable("AUDIT_ONLY") == "dark") DarkSwitch();
            else if (Environment.GetEnvironmentVariable("AUDIT_ONLY") == "card") Card(args.Length > 1 ? args[1] : @"C:\work\opsis\Opsis.exe");
            else
            {
                Taskbar();
                AutoHide();
                StartMenu();
                Explorer();
                Everything();
                ReplacementBar();
                Effects();
                Engine();
                EngineStart();
                ClassicMenu();
                Eras();
                if (args.Length > 1) FullApp(args[1]);
            }
            var left = Differences(_original, Snapshot());
            Log("final-registry-equals-original", left.Count == 0, string.Join("; ", left));
            Health("final");
            Log("done", true, "");
            return 0;
        }
        catch (Exception ex) { Log("harness-crashed", false, ex.ToString()); return 1; }
        finally { _log.Dispose(); }
    }

    private static void Environment_()
    {
        var screen = Screen.PrimaryScreen!.Bounds;
        bool held = WindowsUpdateGuard.EvaluateStartup();
        Log("environment", true, "", new
        {
            os = Environment.OSVersion.Version.ToString(), user = Environment.UserName, screen = screen.ToString(),
            trayWindow = FindWindow("Shell_TrayWnd", null) != IntPtr.Zero, explorer = Process.GetProcessesByName("explorer").Length,
            updateGuardHeld = held, review = WindowsUpdateGuard.RequiresReview,
            findings = OpsisModCompatibility.Scan().Select(x => x.Product).ToArray()
        });
        if (Process.GetProcessesByName("explorer").Length == 0) { Process.Start("explorer.exe"); Pump(8000); }
        Shot("environment");
    }

    // A few windows so the taskbar has something to group, label and preview.
    private static readonly List<Form> Sources = new();
    private static void OpenSources()
    {
        for (int i = 1; i <= 3; i++)
        {
            var f = new Form { Text = "Opsis audit window " + i, Size = new Size(360, 220), StartPosition = FormStartPosition.Manual, Location = new Point(40 * i, 40 * i) };
            f.Show(); Sources.Add(f);
        }
        Pump(2000);
    }

    private static void Taskbar()
    {
        foreach (var (path, name) in Watched.Take(14))
        {
            int current;
            try { current = TaskbarViewProfiles.ReadOption(name); }
            catch (Exception ex) { Log("taskbar:" + name, false, "read: " + ex.Message); continue; }
            foreach (int value in Enumerable.Range(0, 4).Where(v => v != current && TaskbarViewProfiles.IsValid(name, v)))
                Step($"taskbar:{name}={value}", () => TaskbarViewProfiles.ApplyOption(name, value), () => TaskbarViewProfiles.Restore(),
                    () => TaskbarViewProfiles.ReadOption(name) == value);
        }
        Step("taskbar:preset-minimal", TaskbarViewProfiles.ApplyMinimal, TaskbarViewProfiles.Restore, null);
        Step("taskbar:preset-standard", TaskbarViewProfiles.ApplyStandard, TaskbarViewProfiles.Restore, null);
    }

    private static void AutoHide() =>
        Step("taskbar:auto-hide", () => TaskbarViewProfiles.ApplyAutoHide(1), TaskbarViewProfiles.RestoreAutoHide, () => TaskbarViewProfiles.ReadAutoHide() == 1);

    private static void StartMenu()
    {
        var options = new (string Id, int Value)[]
        {
            ("Start_Layout", 1), ("Start_Layout", 2), ("ShowAllPinsList", 1), ("Start_IrisRecommendations", 0), ("ShowRecentList", 0), ("Start_TrackDocs", 0)
        };
        foreach (var (id, value) in options)
            Step($"start:{id}={value}", () => NativeStartPreferences.Apply(new() { [id] = value }), NativeStartPreferences.Restore,
                () => NativeStartPreferences.Read()[id] == value, before: OpenStart, after: CloseStart);
    }

    private static void Explorer()
    {
        string folder = Path.Combine(_out, "explorer-sample");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "visible-document.txt"), "x");
        File.WriteAllText(Path.Combine(folder, "another-picture.png"), "x");
        var hidden = Path.Combine(folder, "hidden-file.log");
        if (!File.Exists(hidden)) { File.WriteAllText(hidden, "x"); File.SetAttributes(hidden, FileAttributes.Hidden); }
        void Open() { Process.Start("explorer.exe", "\"" + folder + "\""); Pump(3500); }
        void Close() { CloseExplorerWindows(); Pump(1500); }
        var options = new (string Id, int Value)[]
        {
            ("HideFileExt", 0), ("Hidden", 1), ("UseCompactMode", 1), ("LaunchTo", 1), ("ShowStatusBar", 0),
            ("ShowSyncProviderNotifications", 0), ("ShowPreviewHandlers", 0)
        };
        foreach (var (id, value) in options)
            Step($"explorer:{id}={value}", () => ExplorerViewProfiles.ApplyOption(id, value), ExplorerViewProfiles.Restore,
                () => ExplorerViewProfiles.ReadOption(id) == value, before: Open, after: Close);
        Step("explorer:preset-productivity", ExplorerViewProfiles.ApplyProductivity, ExplorerViewProfiles.Restore, null, before: Open, after: Close);
    }

    private static void Everything()
    {
        Step("all-native-together", () =>
        {
            var errors = new List<string>();
            void Try(Action a) { try { a(); } catch (Exception ex) { errors.Add(ex.Message); } }
            Try(() => TaskbarViewProfiles.ApplyMinimal());
            foreach (var (name, v) in new[] { ("TaskbarGlomLevel", 2), ("TaskbarBadges", 0), ("ShowSecondsInSystemClock", 1), ("TaskbarSd", 0) })
                Try(() => TaskbarViewProfiles.ApplyOption(name, v));
            Try(() => NativeStartPreferences.Apply(new() { ["Start_Layout"] = 1, ["Start_IrisRecommendations"] = 0, ["ShowRecentList"] = 0 }));
            Try(() => ExplorerViewProfiles.ApplyProductivity());
            Try(() => TaskbarViewProfiles.ApplyAutoHide(1));
            Try(() => WindowsSystemSettings.SetTransparencyEffectsEnabled(!WindowsSystemSettings.GetTransparencyEffectsEnabled()));
            if (errors.Count > 0) throw new InvalidOperationException(string.Join(" | ", errors));
        }, () =>
        {
            var errors = new List<string>();
            void Try(Action a) { try { a(); } catch (Exception ex) { errors.Add(ex.Message); } }
            Try(() => TaskbarViewProfiles.RestoreAutoHide());
            Try(() => TaskbarViewProfiles.Restore());
            Try(() => NativeStartPreferences.Restore());
            Try(() => ExplorerViewProfiles.Restore());
            Try(() => WindowsSystemSettings.SetTransparencyEffectsEnabled((_original[Personalize + "\\EnableTransparency"] as int?) != 0));
            if (errors.Count > 0) throw new InvalidOperationException("restore: " + string.Join(" | ", errors));
        }, null);
    }

    private static void ReplacementBar()
    {
        RuntimeSessionPolicy.SetAllowed(RuntimeSessionPolicy.StartupMask(false));
        void Set(bool on)
        {
            var s = AppSettings.Load(); s.ReplaceWindowsTaskbar = on; s.Save();
            ReplacementTaskbar.RefreshSettings();
        }
        ReplacementTaskbar[] Bars() => Application.OpenForms.OfType<ReplacementTaskbar>().Where(f => f.Visible).ToArray();

        var baseline = Shot("replacement-baseline");
        try
        {
            Set(true); Pump(4000);
            var bars = Bars();
            var on = Shot("replacement-on");
            Log("replacement:on", bars.Length > 0, bars.Length > 0 ? "" : "no replacement taskbar appeared",
                new { bounds = bars.Select(b => b.Bounds.ToString()).ToArray(), changed = Diff(baseline, on) });
            foreach (var preset in OpsisTaskbarDesigner.BuiltInPresets)
                try
                {
                    var before = Shot("replacement-before-" + preset);
                    OpsisTaskbarDesigner.Save(OpsisTaskbarDesigner.CreatePreset(preset)); Pump(3000);
                    var after = Shot("replacement-preset-" + preset);
                    Log("replacement:preset=" + preset, Bars().Length > 0, "", new { bounds = Bars().Select(b => b.Bounds.ToString()).ToArray(), changed = Diff(before, after) });
                }
                catch (Exception ex) { Log("replacement:preset=" + preset, false, ex.ToString()); }
            OpsisTaskbarDesigner.Save(OpsisTaskbarDesigner.Default);
            foreach (var style in OpsisStartButtonArt.Styles)
                try
                {
                    StartStudioPreferences.SetStartButton(style); ReplacementTaskbar.RefreshStartButtonArt(); Pump(1500);
                    Shot("replacement-startbutton-" + style);
                    Log("replacement:start-button=" + style, true, "");
                }
                catch (Exception ex) { Log("replacement:start-button=" + style, false, ex.Message); }

            var me = Process.GetCurrentProcess();
            int gdi = GetGuiResources(me.Handle, 0), user = GetGuiResources(me.Handle, 1);
            for (int i = 0; i < 30; i++)
            {
                OpsisTaskbarDesigner.Save(OpsisTaskbarDesigner.CreatePreset(OpsisTaskbarDesigner.BuiltInPresets[i % OpsisTaskbarDesigner.BuiltInPresets.Count]));
                Set(true); Pump(150); Set(false); Pump(100);
            }
            GC.Collect(); GC.WaitForPendingFinalizers(); Pump(1500);
            int gdi2 = GetGuiResources(me.Handle, 0), user2 = GetGuiResources(me.Handle, 1);
            Log("replacement:30-toggles-leak", gdi2 - gdi < 150 && user2 - user < 100, "", new { gdi, gdiAfter = gdi2, user, userAfter = user2 });
        }
        finally
        {
            try { OpsisTaskbarDesigner.Save(OpsisTaskbarDesigner.Default); Set(false); } catch (Exception ex) { Log("replacement:off", false, ex.ToString()); }
            Pump(3000);
            var off = Shot("replacement-off");
            Log("replacement:off-restores-windows", Bars().Length == 0, "", new { leftVsBaseline = Diff(baseline, off) });
            Health("replacement");
        }
    }

    private static void Effects()
    {
        var baseline = Shot("effects-baseline");
        bool transparency = WindowsSystemSettings.GetTransparencyEffectsEnabled();
        Step("effects:transparency", () => WindowsSystemSettings.SetTransparencyEffectsEnabled(!transparency),
            () => WindowsSystemSettings.SetTransparencyEffectsEnabled(transparency), () => WindowsSystemSettings.GetTransparencyEffectsEnabled() != transparency);
        foreach (var id in OpsisFeatureSwitcher.Switchable)
            Step("feature:" + id, () => OpsisFeatureSwitcher.Set(id, true), () => OpsisFeatureSwitcher.Set(id, false), () => OpsisFeatureSwitcher.IsEnabled(id));
        Log("effects:after-all", true, "", new { leftVsBaseline = Diff(baseline, Shot("effects-after")) });
    }

    private static int TrayProcess()
    {
        var tray = FindWindow("Shell_TrayWnd", null);
        return tray == IntPtr.Zero ? 0 : Process.GetProcessesByName("explorer").FirstOrDefault()?.Id ?? 0;
    }

    private static int Painted() =>
        Registry.CurrentUser.OpenSubKey(@"Software\Opsis\ShellEngine")?.GetValue("Painted") is int n ? n : -1;

    // What the engine saw inside Explorer: tells why a build is not recognised.
    private static void DumpTree()
    {
        var module = Process.GetProcessesByName("explorer").Any(e =>
        {
            try { return e.Modules.Cast<ProcessModule>().Any(m => m.ModuleName.Equals("OpsisShell.dll", StringComparison.OrdinalIgnoreCase)); }
            catch { return false; }
        });
        Console.WriteLine($"TREE taskbar-thread={GetWindowThreadProcessId(FindWindow("Shell_TrayWnd", null), out var owner)} owner={owner} explorers={string.Join(",", Process.GetProcessesByName("explorer").Select(x => x.Id))}");
        var trayWindow = FindWindow("Shell_TrayWnd", null);
        EnumChildWindows(trayWindow, (child, _) =>
        {
            var name = new System.Text.StringBuilder(200); GetClassName(child, name, 200);
            uint childThread = GetWindowThreadProcessId(child, out int childProcess);
            Console.WriteLine($"TREE child {name} thread={childThread} process={childProcess}");
            return true;
        }, IntPtr.Zero);
        try
        {
            foreach (ProcessModule m in Process.GetProcessById(owner).Modules)
                if (m.ModuleName.Contains("Xaml", StringComparison.OrdinalIgnoreCase) || m.ModuleName.Contains("Taskbar", StringComparison.OrdinalIgnoreCase) || m.ModuleName.StartsWith("Opsis", StringComparison.OrdinalIgnoreCase))
                    Console.WriteLine($"TREE module {m.ModuleName} {m.FileVersionInfo.FileVersion}");
        }
        catch (Exception ex) { Console.WriteLine("TREE modules unavailable: " + ex.Message); }
        // A new window changes the taskbar: do its elements show up then?
        var extra = new Form { Text = "Opsis audit window after attach", Size = new Size(300, 200) };
        extra.Show(); Pump(4000); extra.Close(); Pump(2000);
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Opsis", "OpsisShell-tree.txt");
        string[] lines = Array.Empty<string>();
        if (File.Exists(file))
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            lines = new StreamReader(stream).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            File.WriteAllLines(Path.Combine(_out, "engine-tree.txt"), lines);
        }
        Console.WriteLine($"TREE module={module} lines={lines.Length} painted={Painted()} connections={Registry.CurrentUser.OpenSubKey(@"Software\Opsis\ShellEngine")?.GetValue("Connections")}");
        foreach (var line in lines.Take(400))
            Console.WriteLine("TREE " + line.TrimEnd());
    }

    private static IntPtr StartHostWindow()
    {
        for (var window = IntPtr.Zero; (window = FindWindowEx(IntPtr.Zero, window, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero;)
        {
            GetWindowThreadProcessId(window, out int process);
            try { if (Process.GetProcessById(process).ProcessName == "StartMenuExperienceHost") return window; }
            catch (ArgumentException) { }
        }
        return IntPtr.Zero;
    }

    // The Start menu half of the engine: the open menu really changes, and comes back.
    private static void EngineStart()
    {
        if (!ShellEngine.IsAvailable) return;
        try
        {
            OpenStart(); Pump(3000);
            var window = StartHostWindow();
            var baseline = Shot("start-engine-baseline");
            CloseStart(); Pump(1500);
            Console.WriteLine($"TREE start window={window}");
            if (window != IntPtr.Zero) SetProp(window, "OpsisShell.Trace", (IntPtr)1);
            ShellStartEngine.Apply(ShellEngine.Look.Accent); Pump(2000);
            OpenStart(); Pump(8000);
            var changed = Diff(baseline, Shot("start-engine-Accent"));
            int painted = ShellStartEngine.Painted();
            Log("engine:start-menu", changed.Screen > 2, changed.Screen > 2 ? "" : "nothing visible changed", new { changed, painted });
            CloseStart(); Pump(1500);
            ShellStartEngine.Apply(ShellEngine.Look.Windows); Pump(2000);
            OpenStart(); Pump(4000);
            var left = Diff(baseline, Shot("start-engine-restored"));
            Log("engine:start-menu:restore", left.Screen < 2, "", new { left });
            CloseStart(); Pump(1500);

            // Corners and hidden sections, without any background look.
            OpenStart(); Pump(3000); var plain = Shot("start-parts-baseline"); CloseStart(); Pump(1500);
            foreach (var (step, corner, hide, atLeast) in new[] { ("corners-square", 1, 0, 0.005), ("corners-large", 2, 0, 0.005), ("hide-recommended-and-all", 0, 3, 0.1), ("hide-pinned", 0, 4, 0.5) })
            {
                ShellStartEngine.SetCorner(corner); ShellStartEngine.SetHidden(hide); Pump(2000); OpenStart(); Pump(4000);
                var with = Diff(plain, Shot("start-" + step));
                CloseStart(); ShellStartEngine.SetCorner(0); ShellStartEngine.SetHidden(0); Pump(2000); OpenStart(); Pump(4000);
                var without = Diff(plain, Shot("start-" + step + "-restored"));
                CloseStart(); Pump(1500);
                Log("engine:start-menu:" + step, with.Screen > atLeast && without.Screen < 2, "", new { with, without });
            }

            // A dark look: the screenshot shows whether the text stays readable.
            ShellStartEngine.Apply(ShellEngine.Look.DarkBlur); Pump(2000); OpenStart(); Pump(3000);
            Shot("start-engine-DarkBlur"); CloseStart(); ShellStartEngine.Apply(ShellEngine.Look.Windows); Pump(1500);

            // Opsis stops (exit): the menu goes back by itself.
            ShellStartEngine.Apply(ShellEngine.Look.Accent); Pump(2000); OpenStart(); Pump(3000);
            ShellStartEngine.Suspend(); Pump(3000);
            var suspended = Diff(baseline, Shot("start-engine-suspended"));
            Log("engine:start-menu:suspend", suspended.Screen < 2, "", new { suspended });
            CloseStart(); ShellStartEngine.Apply(ShellEngine.Look.Windows);
        }
        catch (Exception ex) { Log("engine:start-menu", false, ex.ToString()); }
        var package = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Packages", "Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy");
        var tree = Directory.Exists(package)
            ? Directory.EnumerateFiles(package, "OpsisShell-tree.txt", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 }).FirstOrDefault() : null;
        var lines = Array.Empty<string>();
        if (tree is not null)
        {
            using var stream = new FileStream(tree, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            lines = new StreamReader(stream).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            File.WriteAllLines(Path.Combine(_out, "start-tree.txt"), lines);
        }
        Console.WriteLine($"TREE start lines={lines.Length}");
        foreach (var line in lines.Where(l => l.StartsWith("advise") || l.StartsWith("theme") || l.Contains("Acrylic") || l.Contains("Frame") || l.Contains("StartMenu.") || l.Contains("StartDocked.")).Take(120))
            Console.WriteLine("TREE start " + line.TrimEnd());
        var log = Path.Combine(AppPaths.AppDataFolder, "logs", "opsis.log");
        if (File.Exists(log))
            foreach (var line in File.ReadAllLines(log).Where(l => l.Contains("Start engine")).TakeLast(10)) Console.WriteLine("TREE start log " + line);
    }

    // Shape, hidden elements, icon size and clock of the real taskbar, each on the plain Windows look.
    private static void Parts(int explorer)
    {
        Pump(2000);
        var plain = Shot("parts-baseline");
        foreach (var (step, part, value, region, atLeast) in new[]
        {
            ("rounded", ShellEngine.Part.Shape, 1, "bar", 0.05), ("floating", ShellEngine.Part.Shape, 2, "bar", 2.0),
            ("hide-tray", ShellEngine.Part.Hide, 7, "tray", 2.0), ("hide-clock", ShellEngine.Part.Hide, 1, "tray", 1.0),
            ("icons-small", ShellEngine.Part.IconSize, 16, "bar", 0.1), ("icons-large", ShellEngine.Part.IconSize, 32, "bar", 0.1),
            ("clock-seconds", ShellEngine.Part.Clock, 1, "tray", 0.3), ("clock-12h", ShellEngine.Part.Clock, 3, "tray", 0.3),
        })
        {
            try
            {
                ShellEngine.Set(part, value); Pump(3000);
                var with = Diff(plain, Shot("part-" + step));
                ShellEngine.Set(part, 0); Pump(2500);
                var without = Diff(plain, Shot("part-" + step + "-restored"));
                double changed = region == "tray" ? with.Tray : with.Taskbar, left = region == "tray" ? without.Tray : without.Taskbar;
                Log("engine:" + step, changed > atLeast && left < 2 && TrayProcess() == explorer, changed > atLeast ? "" : "nothing visible changed", new { with, without });
            }
            catch (Exception ex) { Log("engine:" + step, false, ex.Message); }
        }
        // Shape together with a look.
        ShellEngine.Set(ShellEngine.Part.Shape, 2); ShellEngine.Apply(ShellEngine.Look.Accent); Pump(2500);
        var both = Diff(plain, Shot("part-floating-accent"));
        ShellEngine.Apply(ShellEngine.Look.Windows); ShellEngine.Set(ShellEngine.Part.Shape, 0); Pump(2500);
        Log("engine:floating-with-colour", both.Taskbar > 2 && Diff(plain, Shot("part-floating-accent-restored")).Taskbar < 2, "", new { both });
    }

    // Wheel over the taskbar = volume keys; middle click on an app button = that window closes.
    private static void TaskbarHabits()
    {
        var pressed = new List<int>();
        LowProc spy = (code, message, data) =>
        {
            if (code == 0 && message == 0x100) pressed.Add(Marshal.ReadInt32(data));
            return CallNextHookEx(IntPtr.Zero, code, message, data);
        };
        var hook = SetWindowsHookEx(13, spy, GetModuleHandle(null), 0);
        try
        {
            var screen = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
            TaskbarMouse.Apply(true, true); Pump(2500);
            SetCursorPos(screen.Width / 8, screen.Height - 20); Pump(300);
            mouse_event(0x0800, 0, 0, 120, IntPtr.Zero); Pump(700);
            mouse_event(0x0800, 0, 0, unchecked((uint)-120), IntPtr.Zero); Pump(700);
            bool overBar = pressed.Contains(0xAF) && pressed.Contains(0xAE);
            pressed.Clear();
            SetCursorPos(screen.Width / 2, screen.Height / 3); Pump(300);
            mouse_event(0x0800, 0, 0, 120, IntPtr.Zero); Pump(700);
            Log("taskbar:wheel-volume", overBar && !pressed.Contains(0xAF), "", new { overBar, desktop = pressed.Count });

            foreach (var inFront in new[] { true, false })
            {
                var app = Process.Start(new ProcessStartInfo(Path.Combine(System.Environment.SystemDirectory, "charmap.exe")) { UseShellExecute = true })!;
                Form? other = null;
                try
                {
                    Pump(5000);
                    if (!inFront) { other = new Form { Text = "Opsis audit other" }; other.Show(); other.Activate(); SetForegroundWindow(other.Handle); Pump(1500); }
                    app.Refresh();
                    var button = AppButton(app.MainWindowTitle);
                    if (button.IsEmpty) { Log("taskbar:middle-click-closes:" + (inFront ? "active" : "behind"), false, "no taskbar button found", new { app.MainWindowTitle }); continue; }
                    SetCursorPos(button.Left + button.Width / 2, button.Top + button.Height / 2); Pump(1500);
                    mouse_event(0x20, 0, 0, 0, IntPtr.Zero); mouse_event(0x40, 0, 0, 0, IntPtr.Zero);
                    Pump(3000);
                    Log("taskbar:middle-click-closes:" + (inFront ? "active" : "behind"), app.HasExited && (other is null || other.Visible), app.HasExited ? "" : "the window stayed open", null);
                }
                finally { if (!app.HasExited) app.Kill(); other?.Close(); Pump(1000); }
            }
        }
        catch (Exception ex) { Log("taskbar:habits", false, ex.ToString()); }
        finally { TaskbarMouse.Apply(false, false); UnhookWindowsHookEx(hook); GC.KeepAlive(spy); }
    }

    private static Rectangle AppButton(string title)
    {
        var tray = System.Windows.Automation.AutomationElement.FromHandle(FindWindow("Shell_TrayWnd", null));
        foreach (System.Windows.Automation.AutomationElement button in tray.FindAll(System.Windows.Automation.TreeScope.Descendants,
            new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Button)))
        {
            if (!button.Current.AutomationId.StartsWith("Appid:") || title.Length == 0 || !button.Current.Name.Contains(title)) continue;
            var r = button.Current.BoundingRectangle;
            return new Rectangle((int)r.Left, (int)r.Top, (int)r.Width, (int)r.Height);
        }
        return Rectangle.Empty;
    }

    private delegate IntPtr LowProc(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int id, LowProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int max);

    private static string Front()
    {
        var window = GetForegroundWindow();
        var title = new System.Text.StringBuilder(200);
        GetWindowText(window, title, 200);
        GetWindowThreadProcessId(window, out int id);
        string name; try { name = Process.GetProcessById(id).ProcessName; } catch (ArgumentException) { name = "?"; }
        return name + ": " + title;
    }

    // One tile per older Windows: everything changes together, and "back to my settings" restores it all.
    // Which of the two breaks the taskbar on a light to dark change: Explorer alone, or Explorer with the engine in it.
    private static void DarkSwitch()
    {
        var engine = new MotionDesk.Appearance.AppearanceEngine(new MotionDesk.Appearance.CurrentUserRegistry());
        var saved = engine.Snapshot();
        void Theme(bool dark) => engine.Apply(new MotionDesk.Appearance.Look
        {
            Name = "dark", Dark = dark, AccentRgb = 0x0078D7, AccentOnSurfaces = true, Transparency = true,
            TaskbarCentered = false, ShowSearch = true, ShowTaskView = true, TaskbarCombine = 0, Animations = true
        });
        string Painted() { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Opsis\ShellEngine"); return "Painted=" + k?.GetValue("Painted"); }
        void Note(string name) { Pump(20000); Shot(name); Log("dark:" + name, true, "", new { engine = Painted(), explorer = TrayProcess() }); }
        try
        {
            Pump(30000);
            Theme(false); Note("light-plain");
            Theme(true); Note("dark-plain");
            Theme(false); Note("light-again-plain");
            ShellEngine.ExpectExit(); RestartExplorer(); Pump(10000);
            try { ShellEngine.Apply(ShellEngine.Look.Custom); } catch (Exception ex) { Log("dark:engine", false, ex.Message); }
            Note("light-engine");
            Theme(true); Note("dark-engine");
            Theme(false); Note("light-again-engine");
        }
        catch (Exception ex) { Log("dark", false, ex.ToString()); }
        finally { try { ShellEngine.Apply(ShellEngine.Look.Windows); engine.Restore(saved); } catch (Exception ex) { Log("dark:cleanup", false, ex.Message); } }
    }

    private static void Eras()
    {
        var engine = new MotionDesk.Appearance.AppearanceEngine(new MotionDesk.Appearance.CurrentUserRegistry());
        var wallpaper = new MotionDesk.Appearance.RealWallpaper();
        var frames = new MotionDesk.Appearance.WindowEffectsEngine(new MotionDesk.Appearance.RealDwmWindows(() => false), new MotionDesk.Appearance.RealTaskbar(), () => false);
        var fx = new MotionDesk.Appearance.EffectsSettings();
        var windows = new EraExperience.Windows(() => fx, next => { fx = next; frames.Apply(next); });
        void Window(string name)
        {
            CloseExplorerWindows(); ShellEngine.ExpectExit(); RestartExplorer(); Pump(8000);
            Process.Start("explorer.exe", @"C:\Windows"); Pump(6000);
            frames.Apply(fx); Pump(2000); Shot(name); CloseExplorerWindows(); Pump(1000);
        }
        try
        {
            Pump(3000);
            var registry = Snapshot();
            var picture = wallpaper.Current().Path;
            var baseline = Shot("era-baseline");
            string Theme() { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return $"apps={k?.GetValue("AppsUseLightTheme") ?? "absent"} system={k?.GetValue("SystemUsesLightTheme") ?? "absent"}"; }
            Log("era:theme-before", true, "", new { theme = Theme() });
            Pump(60000);   // a fresh Sandbox or VM still runs its own start-up programs; one of them steals the focus
            foreach (var era in EraExperience.Eras)
            {
                var failed = EraExperience.Apply(era, engine, wallpaper, windows); Pump(9000);
                var desktop = Shot("era-" + era);
                var changed = Diff(baseline, desktop);
                Key(0x5B);
                var seen = new List<string>();
                for (int i = 0; i < 12; i++) { Pump(500); var front = Front(); if (seen.Count == 0 || seen[^1] != front) seen.Add(front); }
                bool menu = ClassicStartMenu.IsOpen;
                if (!menu) Log("era:foreground-" + era, true, "", new { seen });
                Shot("era-" + era + "-start");
                Key(0x1B); Pump(1500);
                bool left = Registry.CurrentUser.OpenSubKey(Advanced)?.GetValue("TaskbarAl") is int al && al == 0;
                Log("era:" + era, failed.Count == 0 && changed.Taskbar > 5 && changed.Screen > 5 && !string.Equals(wallpaper.Current().Path, picture, StringComparison.OrdinalIgnoreCase) && menu && left && EraExperience.Current == era,
                    string.Join("; ", failed), new { changed, menu, left });
                Window("era-" + era + "-window");
            }
            var problems = EraExperience.Restore(engine, wallpaper, windows); Pump(9000);
            var after = Diff(baseline, Shot("era-restored"));
            Log("era:theme-after", true, "", new { theme = Theme() });
            var values = Differences(registry, Snapshot());
            Log("era:restore", problems.Count == 0 && values.Count == 0 && EraExperience.Current is null &&
                    string.Equals(wallpaper.Current().Path, picture, StringComparison.OrdinalIgnoreCase) && after.Taskbar < 3,
                string.Join("; ", problems.Concat(values)), new { after });
            Window("era-restored-window");
        }
        catch (Exception ex) { Log("era", false, ex.ToString()); }
        finally { try { EraExperience.Restore(engine, wallpaper, windows); StartMenuKey.Apply("Off"); } catch (Exception ex) { Log("era:cleanup", false, ex.Message); } }
    }

    // Opsis' own Start menu: every style opens from the Windows key and the Start button, and Off gives Windows back.
    // The era tiles as the user presses them: inside a running Opsis, with its own window effects service.
    private static void Card(string exe)
    {
        Process? app = null;
        try
        {
            Pump(60000);
            Environment.SetEnvironmentVariable("OPSIS_APPDATA", null);   // the machine is thrown away; the experience is refused in an isolated run
            var wallpaper = new MotionDesk.Appearance.RealWallpaper();
            var picture = wallpaper.Current().Path;
            app = Process.Start(new ProcessStartInfo(exe, "--page Personalization") { UseShellExecute = true })!;
            Pump(25000);
            Shot("card-page");
            // Every button is a window of its own, so it is found by its text; one scrolled out of view is pressed by message.
            bool Press(string what, params string[] names)
            {
                for (int attempt = 0; attempt < 40; attempt++)
                {
                    var button = OpsisButton(names);
                    if (button != IntPtr.Zero)
                    {
                        CardRect(button, out var r);
                        var area = Screen.PrimaryScreen!.WorkingArea;
                        var middle = new Point((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
                        if (area.Contains(middle) && CardAt(middle) == button) Click(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom));
                        else CardPost(button, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero);
                        Pump(1500);
                        return true;
                    }
                    Pump(500);
                }
                Log("card:missing", false, what + " (" + string.Join(" / ", names) + ")");
                return false;
            }
            string Saved() => File.Exists(Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "Opsis", "era-backup.json")) ? "saved" : "none";
            string Caption() { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Opsis\ShellEngine"); return "Painted=" + k?.GetValue("Painted") + " ButtonWidth=" + k?.GetValue("ButtonWidth"); }
            foreach (var era in EraExperience.Eras)
            {
                if (!Press(era + " tile", "Windows " + era)) return;
                Pump(1000);
                Shot("card-" + era + "-ask");
                if (!Press("confirm", "Ναι", "Yes")) return;
                Pump(12000);
                if (!Press("no restart", "Όχι", "No")) return;
                Pump(4000);
                Shot("card-" + era);
                string current;
                try { current = File.ReadAllText(Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "Opsis", "era-backup.json")); }
                catch (IOException) { current = ""; }
                Log("card:apply-" + era, current.Contains("\"" + era + "\"") && !string.Equals(wallpaper.Current().Path, picture, StringComparison.OrdinalIgnoreCase), "", new { engine = Caption(), wallpaper = Path.GetFileName(wallpaper.Current().Path) });
            }
            if (!Press("back", "Όπως πριν", "Back to my settings")) return;
            if (!Press("confirm restore", "Ναι", "&Ναι", "Yes", "&Yes")) return;
            Pump(15000);
            Press("no restart", "Όχι", "&Όχι", "No", "&No");
            Pump(5000);
            Shot("card-restored");
            Log("card:restore", Saved() == "none" && string.Equals(wallpaper.Current().Path, picture, StringComparison.OrdinalIgnoreCase), "", new { saved = Saved(), engine = Caption() });
        }
        catch (Exception ex) { Log("card", false, ex.ToString()); }
        finally
        {
            var log = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "Opsis", "logs", "opsis.log");
            if (File.Exists(log)) File.Copy(log, @"C:\work\card-opsis.log", true);
            try { app?.Kill(); } catch (InvalidOperationException) { }
        }
    }

    private static IntPtr OpsisButton(string[] names)
    {
        var ids = Process.GetProcessesByName("Opsis").Select(p => p.Id).ToHashSet();
        var result = IntPtr.Zero;
        CardEnum((top, _) =>
        {
            CardProcess(top, out int id);
            if (!ids.Contains(id) || !CardVisible(top)) return true;
            CardChildren(top, (child, state) =>
            {
                var text = new System.Text.StringBuilder(200);
                CardText(child, text, text.Capacity);
                var value = text.ToString().Replace("&", "").Replace("\u2713 ", "");
                if (!CardVisible(child) || !names.Contains(value)) return true;
                result = child;
                return false;
            }, IntPtr.Zero);
            return result == IntPtr.Zero;
        }, IntPtr.Zero);
        return result;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct CardBounds { public int Left, Top, Right, Bottom; }
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "EnumChildWindows")] private static extern bool CardChildren(IntPtr parent, CardWindow callback, IntPtr state);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern int CardText(IntPtr handle, System.Text.StringBuilder text, int count);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowRect")] private static extern bool CardRect(IntPtr handle, out CardBounds bounds);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "WindowFromPoint")] private static extern IntPtr CardAt(Point point);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "PostMessageW")] private static extern bool CardPost(IntPtr handle, uint message, IntPtr w, IntPtr l);

    private delegate bool CardWindow(IntPtr handle, IntPtr state);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "EnumWindows")] private static extern bool CardEnum(CardWindow callback, IntPtr state);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")] private static extern int CardProcess(IntPtr handle, out int process);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "IsWindowVisible")] private static extern bool CardVisible(IntPtr handle);

    private static void ClassicMenu()
    {
        try
        {
            foreach (var style in new[] { "XP", "Vista", "7", "8", "10" })
            {
                StartMenuKey.Apply(style); Pump(2500);
                Key(0x5B); Pump(6000);
                bool open = ClassicStartMenu.IsOpen;
                bool held = (GetAsyncKeyState(0x5B) & 0x8000) != 0;
                if (held) Log("classic:windows-key-released", false, style + ": the Windows key stayed held");
                Shot("classic-" + style);
                Key(0x1B); Pump(1200);
                Log("classic:" + style, open && !held && !ClassicStartMenu.IsOpen, open ? "" : "the Windows key did not open it", new { open });
            }
            StartMenuKey.Apply("7"); Pump(3000);
            var button = StartMenuKey.StartButton;
            Click(button); Pump(3000);
            bool byClick = ClassicStartMenu.IsOpen;
            foreach (var c in "EDGE") Key((byte)c);
            Pump(1200); Shot("classic-search");
            Click(button); Pump(2000);
            Log("classic:start-button", byClick && !ClassicStartMenu.IsOpen, byClick ? "" : "the click did not open it", new { button = button.ToString(), byClick });
            StartMenuKey.Apply("Off"); Pump(1500);
            var before = Shot("classic-off-before");
            Key(0x5B); Pump(3000);
            var windows = Diff(before, Shot("classic-off-windows-start"));
            Log("classic:off-gives-windows-start", !ClassicStartMenu.IsOpen && windows.Screen > 10, "", new { windows });
            Key(0x1B); Pump(1200);
        }
        catch (Exception ex) { Log("classic:menu", false, ex.ToString()); }
        finally { StartMenuKey.Apply("Off"); ClassicStartMenu.CloseOpen(); }
    }

    private static void Click(Rectangle target)
    {
        SetCursorPos(target.Left + target.Width / 2, target.Top + target.Height / 2);
        mouse_event(2, 0, 0, 0, IntPtr.Zero); mouse_event(4, 0, 0, 0, IntPtr.Zero);
    }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, uint data, IntPtr extra);

    private static void KillExplorer()
    {
        foreach (var e in Process.GetProcessesByName("explorer")) { try { e.Kill(); e.WaitForExit(10000); } catch { } }
        Pump(6000);
        if (Process.GetProcessesByName("explorer").Length == 0) { Process.Start("explorer.exe"); }
        Pump(14000);
    }

    // The native engine: every look really changes the taskbar, Explorer survives, and every way out restores Windows.
    private static void Engine()
    {
        if (!ShellEngine.IsAvailable) { Log("engine:available", true, "", new { skipped = true, dll = File.Exists(ShellEngine.DllPath) }); return; }
        Pump(3000);
        var baseline = Shot("engine-baseline");
        int explorer = TrayProcess();
        using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Opsis\ShellEngine")) key.SetValue("Trace", 1, RegistryValueKind.DWord);
        try { ShellEngine.Apply(ShellEngine.Look.Accent); }
        catch (Exception ex) { Log("engine:first-load", false, ex.Message, new { painted = Painted() }); }
        Pump(3000);
        DumpTree();
        ShellEngine.Apply(ShellEngine.Look.Windows);
        foreach (var look in new[] { ShellEngine.Look.Clear, ShellEngine.Look.DarkBlur, ShellEngine.Look.LightBlur, ShellEngine.Look.Accent })
        {
            try
            {
                ShellEngine.Apply(look); Pump(2000);
                var changed = Diff(baseline, Shot("engine-" + look));
                Log("engine:" + look, changed.Taskbar > 1 && TrayProcess() == explorer, TrayProcess() != explorer ? "Explorer restarted" : changed.Taskbar > 1 ? "" : "nothing visible changed",
                    new { changed, painted = Painted() });
                ShellEngine.Apply(ShellEngine.Look.Windows); Pump(2000);
                var left = Diff(baseline, Shot("engine-" + look + "-restored"));
                Log("engine:" + look + ":restore", left.Taskbar < 2, left.Taskbar < 2 ? "" : "taskbar not restored", new { left });
            }
            catch (Exception ex) { Log("engine:" + look, false, ex.Message); }
        }
        try
        {
            for (int i = 0; i < 40; i++) { ShellEngine.Apply((ShellEngine.Look)(i % 5)); Pump(100); }
            ShellEngine.Apply(ShellEngine.Look.Windows); Pump(2000);
            Log("engine:40-switches", TrayProcess() == explorer && Diff(baseline, Shot("engine-after-switches")).Taskbar < 2, "");

            // Opsis suspends (exit, update hold): Windows look back.
            ShellEngine.Apply(ShellEngine.Look.Accent); Pump(1500); ShellEngine.Suspend(); Pump(2000);
            Log("engine:suspend-restores", Diff(baseline, Shot("engine-suspended")).Taskbar < 2, "");

            // The owner dies without saying goodbye: the engine restores by itself.
            ShellEngine.Apply(ShellEngine.Look.Accent); Pump(1500);
            var stranger = Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
            using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Opsis\ShellEngine")) key.SetValue("Owner", stranger.Id, RegistryValueKind.DWord);
            using (var signal = EventWaitHandle.OpenExisting(@"Local\Opsis.ShellEngine.Changed")) signal.Set();
            Pump(2000);
            var whileOwned = Diff(baseline, Shot("engine-owned"));
            stranger.Kill(); Pump(2500);
            var orphaned = Diff(baseline, Shot("engine-orphaned"));
            Log("engine:owner-death-restores", whileOwned.Taskbar > 1 && orphaned.Taskbar < 2, "", new { whileOwned, orphaned });
            ShellEngine.Apply(ShellEngine.Look.Windows);

            // Own colour, and another look while a window is maximized.
            ShellEngine.SetCustomColour(0xC02020); ShellEngine.Apply(ShellEngine.Look.Custom); Pump(1500);
            var custom = Shot("engine-custom");
            var customDiff = Diff(baseline, custom);
            Log("engine:own-colour", customDiff.Taskbar > 1, "", new { customDiff });
            ShellEngine.MaximizedLook = ShellEngine.Look.DarkBlur;
            var big = new Form { Text = "Opsis audit maximized", WindowState = FormWindowState.Maximized };
            big.Show(); big.Activate(); SetForegroundWindow(big.Handle); Pump(2500);
            var whileMaximized = Diff(custom, Shot("engine-maximized"));
            big.Close(); Pump(2500);
            var afterMaximized = Diff(custom, Shot("engine-unmaximized"));
            Log("engine:maximized-look", whileMaximized.Taskbar > 1 && afterMaximized.Taskbar < 2, "", new { whileMaximized, afterMaximized });
            ShellEngine.MaximizedLook = null;
            ShellEngine.Apply(ShellEngine.Look.Windows); Pump(1500);

            Parts(explorer);
            TaskbarHabits();

            // Explorer restarts normally (after the crash window): the look comes back by itself.
            ShellEngine.Apply(ShellEngine.Look.Accent); Pump(25000);
            KillExplorer(); Pump(20000);
            var reloaded = Diff(baseline, Shot("engine-reloaded"));
            Log("engine:reload-after-explorer-restart", reloaded.Taskbar > 1 && ShellEngine.Current == ShellEngine.Look.Accent, "",
                new { look = ShellEngine.Current.ToString(), changed = reloaded });

            // Explorer keeps dying: the engine must end up switched off, never in a loop.
            for (int i = 0; i < 4 && ShellEngine.Current != ShellEngine.Look.Windows; i++) { KillExplorer(); Pump(15000); }
            Pump(8000);
            var off = Diff(baseline, Shot("engine-off"));
            Log("engine:repeated-crashes-switch-off", ShellEngine.Current == ShellEngine.Look.Windows, "",
                new { look = ShellEngine.Current.ToString(), left = off });
            ShellEngine.Apply(ShellEngine.Look.Windows);
            var log = Path.Combine(AppPaths.AppDataFolder, "logs", "opsis.log");
            if (File.Exists(log))
                foreach (var line in File.ReadAllLines(log).Where(l => l.Contains("Shell engine")).TakeLast(30)) Console.WriteLine("TREE log " + line);
        }
        catch (Exception ex) { Log("engine:lifecycle", false, ex.ToString()); }
    }

    // The real application with the replacement taskbar and switches on: stays up, logs no crash, and killing it leaves Windows usable.
    private static void FullApp(string exe)
    {
        var data = Path.Combine(_out, "appdata-app");
        Directory.CreateDirectory(data);
        var saved = Environment.GetEnvironmentVariable("OPSIS_APPDATA");
        Environment.SetEnvironmentVariable("OPSIS_APPDATA", data);
        try
        {
            var s = AppSettings.Load();
            s.ReplaceWindowsTaskbar = true; s.HotCornersEnabled = true; s.CursorFxEnabled = true; s.WindowRulesEnabled = true;
            s.Save();
        }
        catch (Exception ex) { Log("app:settings", false, ex.Message); }
        var baseline = Shot("app-baseline");
        // Keep the process under test: without this an elevated Opsis starts itself again through Explorer.
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "opsis-relaunch.stamp"), "1");
        var p = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false })!;
        try
        {
            var samples = new List<object>();
            for (int i = 0; i < 12 && !p.HasExited; i++)
            {
                Pump(15000);
                if (p.HasExited) break;
                p.Refresh();
                samples.Add(new { t = (i + 1) * 15, ws = p.WorkingSet64 / 1048576, handles = p.HandleCount, threads = p.Threads.Count, responding = p.Responding });
            }
            Shot("app-running");
            Log("app:runs-3-minutes", !p.HasExited, p.HasExited ? "exited with " + p.ExitCode : "", new { samples });
            var crash = Path.Combine(data, "crash.log");
            Log("app:no-crash-log", !File.Exists(crash), File.Exists(crash) ? Head(crash, 3000) : "");
        }
        finally
        {
            if (!p.HasExited) { p.Kill(entireProcessTree: true); p.WaitForExit(10000); }
            Pump(5000);
            Log("app:killed-windows-usable", FindWindow("Shell_TrayWnd", null) != IntPtr.Zero && IsWindowVisible(FindWindow("Shell_TrayWnd", null)), "",
                new { leftVsBaseline = Diff(baseline, Shot("app-killed")) });
            Environment.SetEnvironmentVariable("OPSIS_APPDATA", saved);
            Health("app");
        }
    }

    // ---- one option: apply, look, verify, restore, look again ----
    private static void Step(string name, Action apply, Action restore, Func<bool>? applied, Action? before = null, Action? after = null)
    {
        string? error = null;
        bool readBack = true;
        Diffs changed = default, left = default, afterRestart = default;
        var registryBefore = Snapshot();
        List<string> registryChanged = new(), registryLeft = new();
        try
        {
            before?.Invoke();
            var a = Shot(name + "-0before");
            after?.Invoke();
            try
            {
                apply(); Pump(2500);
                registryChanged = Differences(registryBefore, Snapshot());
                if (applied != null) readBack = applied();
                before?.Invoke();
                var b = Shot(name + "-1applied");
                changed = Diff(a, b);
                after?.Invoke();
                // Nothing visible: is it only picked up when Explorer restarts?
                if (changed.Screen < 0.05 && changed.Taskbar < 0.2 && registryChanged.Count > 0)
                {
                    RestartExplorer();
                    before?.Invoke();
                    afterRestart = Diff(a, Shot(name + "-2restarted"));
                    after?.Invoke();
                }
            }
            catch (Exception ex) { error = "apply: " + ex.GetType().Name + ": " + ex.Message; after?.Invoke(); }
            try
            {
                restore(); Pump(2000);
                if (afterRestart.Screen > 0 || afterRestart.Taskbar > 0) RestartExplorer();
                before?.Invoke();
                left = Diff(a, Shot(name + "-3restored"));
                after?.Invoke();
            }
            catch (Exception ex) when (error != null && (ex is FileNotFoundException or DirectoryNotFoundException)) { } // nothing was changed, no backup to restore
            catch (Exception ex) { error = (error == null ? "" : error + " || ") + "restore: " + ex.GetType().Name + ": " + ex.Message; }
            registryLeft = Differences(registryBefore, Snapshot());
        }
        catch (Exception ex) { error = (error ?? "") + " harness: " + ex.Message; }
        Log(name, error == null && readBack && registryLeft.Count == 0, error ?? (readBack ? "" : "read-back did not match"),
            new { registryChanged, registryLeft, changed, afterRestart, left });
        Health(name);
    }

    private static int _explorerPid;
    private static void Health(string step)
    {
        var tray = FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) { Pump(6000); tray = FindWindow("Shell_TrayWnd", null); }
        bool responds = tray != IntPtr.Zero && SendMessageTimeout(tray, 0, IntPtr.Zero, IntPtr.Zero, 2, 5000, out _) != IntPtr.Zero;
        GetWindowThreadProcessId(tray, out int pid);
        if (_explorerPid != 0 && pid != 0 && pid != _explorerPid && !_expectedRestart) Log("instability:explorer-restarted", false, "after " + step);
        _explorerPid = pid; _expectedRestart = false;
        if (!responds) Log("instability:taskbar-not-responding", false, "after " + step);
    }

    private static bool _expectedRestart;
    private static void RestartExplorer()
    {
        _expectedRestart = true;
        var tray = FindWindow("Shell_TrayWnd", null);
        GetWindowThreadProcessId(tray, out int pid);
        if (pid != 0) try { var p = Process.GetProcessById(pid); p.Kill(); p.WaitForExit(10000); } catch (Exception ex) { Log("explorer-restart", false, ex.Message); }
        Pump(4000);
        if (FindWindow("Shell_TrayWnd", null) == IntPtr.Zero) { Process.Start("explorer.exe"); }
        for (int i = 0; i < 40 && FindWindow("Shell_TrayWnd", null) == IntPtr.Zero; i++) Pump(500);
        Pump(5000);
    }

    private static void OpenStart() { Key(0x5B); Pump(2500); }
    private static void CloseStart() { Key(0x1B); Pump(1200); }
    private static void Key(byte vk) { keybd_event(vk, 0, 0, IntPtr.Zero); keybd_event(vk, 0, 2, IntPtr.Zero); }

    private static void CloseExplorerWindows()
    {
        EnumWindows((h, _) =>
        {
            var name = new System.Text.StringBuilder(64);
            GetClassName(h, name, 64);
            if (name.ToString() == "CabinetWClass") PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
    }

    // ---- screen and registry ----
    private readonly record struct Diffs(double Screen, double Taskbar, double Tray);
    private sealed record Image(Color[] Screen, Color[] Taskbar, Color[] Tray);

    private static Image Shot(string name)
    {
        var bounds = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        using var bmp = new Bitmap(bounds.Width, bounds.Height);
        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
        var safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        bmp.Save(Path.Combine(_out, "shots", $"{++_shot:000}-{safe}.png"), ImageFormat.Png);
        var screen = new List<Color>(); var bar = new List<Color>(); var tray = new List<Color>();
        for (int y = 0; y < bmp.Height; y += 4)
            for (int x = 0; x < bmp.Width; x += 4)
            {
                if (y >= bmp.Height - 48 && x >= bmp.Width - 360) tray.Add(bmp.GetPixel(x, y));
                if (y >= bmp.Height - 56) { if (x < bmp.Width - 240) bar.Add(bmp.GetPixel(x, y)); } // the clock is left out: it changes by itself
                else screen.Add(bmp.GetPixel(x, y));
            }
        return new Image(screen.ToArray(), bar.ToArray(), tray.ToArray());
    }

    private static Diffs Diff(Image a, Image b)
    {
        static double Percent(Color[] x, Color[] y)
        {
            if (x.Length != y.Length || x.Length == 0) return 100;
            int n = 0;
            for (int i = 0; i < x.Length; i++)
                if (Math.Abs(x[i].R - y[i].R) + Math.Abs(x[i].G - y[i].G) + Math.Abs(x[i].B - y[i].B) > 30) n++;
            return Math.Round(100.0 * n / x.Length, 2);
        }
        return new Diffs(Percent(a.Screen, b.Screen), Percent(a.Taskbar, b.Taskbar), Percent(a.Tray, b.Tray));
    }

    private static Dictionary<string, object?> Snapshot() => Watched.ToDictionary(w => w.Path + "\\" + w.Name, w =>
    {
        using var key = Registry.CurrentUser.OpenSubKey(w.Path);
        return key?.GetValue(w.Name);
    });

    private static List<string> Differences(Dictionary<string, object?> a, Dictionary<string, object?> b) =>
        a.Where(x => !Equals(x.Value, b[x.Key])).Select(x => $"{x.Key.Split('\\')[^1]}: {x.Value ?? "(absent)"} -> {b[x.Key] ?? "(absent)"}").ToList();

    private static void Log(string step, bool ok, string error, object? data = null)
    {
        _log.WriteLine(JsonSerializer.Serialize(new { time = DateTime.Now.ToString("HH:mm:ss"), step, ok, error, data }));
        Console.WriteLine((ok ? "OK   " : "FAIL ") + step + (error.Length > 0 ? "  " + error.Split('\n')[0] : ""));
    }

    private static string Head(string file, int max) { var s = File.ReadAllText(file); return s.Length > max ? s[..max] : s; }

    private static void Pump(int ms)
    {
        var until = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < until) { Application.DoEvents(); Thread.Sleep(20); }
    }

    private delegate bool Visitor(IntPtr h, IntPtr p);
    private delegate bool ChildProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetProp(IntPtr window, string name, IntPtr value);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, ChildProc callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string? title);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Visitor v, IntPtr p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern int GetGuiResources(IntPtr process, int flags);
}
