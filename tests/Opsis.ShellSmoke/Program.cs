using MotionDesk.Services;

string root = Path.Combine(Path.GetTempPath(), "opsis-p1p2-smoke-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
Environment.SetEnvironmentVariable("OPSIS_APPDATA", root);
Console.WriteLine("Opsis isolated shell smoke: " + root);
int assertions = 0;
void Check(bool ok, string message)
{
    if (!ok) throw new Exception("ASSERT: " + message);
    Console.WriteLine("PASS " + message);
    assertions++;
}
if (args.Contains("--deterministic-tabs",StringComparer.Ordinal))
{
    try { ExplorerTabLifecycleChecks.RunDeterministic(Check); Console.WriteLine("PASS deterministic tabs: "+assertions); }
    finally { Directory.Delete(root,true); }
    return;
}
int originalExtensions = ExplorerViewProfiles.ReadOption("HideFileExt");
int originalHidden = ExplorerViewProfiles.ReadOption("Hidden");
int originalCompact = ExplorerViewProfiles.ReadOption("UseCompactMode");
int originalLaunch = ExplorerViewProfiles.ReadOption("LaunchTo");
int originalAlignment = TaskbarViewProfiles.IsWindows11 ? TaskbarViewProfiles.ReadOption("TaskbarAl") : 1;
try
{
    ExplorerTabLifecycleChecks.RunDeterministic(Check);
    ExplorerTabLifecycleChecks.RunNative(root, Check);
    // Real Shell automation on an isolated local folder, only in disposable CI.
    if (Environment.GetEnvironmentVariable("OPSIS_NATIVE_EXPLORER_VM") == "1")
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            throw new InvalidOperationException("Native Explorer fixture requires disposable CI.");
        string viewFolder = Path.Combine(root, "native-explorer-view");
        Directory.CreateDirectory(viewFolder);
        File.WriteAllText(Path.Combine(viewFolder, "fixture.txt"), "view fixture");
        File.WriteAllText(Path.Combine(viewFolder, "second.txt"), "second selection fixture");
        var launch = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false };
        launch.ArgumentList.Add(viewFolder);
        using var launchRequest = System.Diagnostics.Process.Start(launch);
        int? originalView = null;
        Exception? viewFailure = null;
        var deadline = DateTime.UtcNow.AddSeconds(25);
        while (DateTime.UtcNow < deadline && !originalView.HasValue)
        {
            try { originalView = ExplorerSessionStore.ReadNativeViewMode(viewFolder); }
            catch (Exception ex) { viewFailure = ex; Thread.Sleep(500); }
        }
        if (!originalView.HasValue) throw new InvalidOperationException("Real native Explorer view unavailable.", viewFailure);
        int chosen = originalView.Value == 4 ? 3 : 4;
        bool changed = false;
        try
        {
            Check(ExplorerSessionStore.ApplyNativeViewMode(viewFolder, originalView.Value, chosen) == chosen, "Actual native Explorer view changed");
            changed = true;
            Check(ExplorerSessionStore.ReadNativeViewMode(viewFolder) == chosen, "Actual native Explorer independent mode readback");
            bool conflict = false;
            try { ExplorerSessionStore.ApplyNativeViewMode(viewFolder, originalView.Value, chosen); }
            catch (InvalidOperationException) { conflict = true; }
            Check(conflict, "Actual native Explorer stale edit refused");
        }
        finally
        {
            int actual = ExplorerSessionStore.ReadNativeViewMode(viewFolder);
            if (actual == chosen) ExplorerSessionStore.ApplyNativeViewMode(viewFolder, chosen, originalView.Value);
            else if (actual != originalView.Value) throw new InvalidOperationException("Native view rollback refused external change.");
        }
        Check(changed && ExplorerSessionStore.ReadNativeViewMode(viewFolder) == originalView.Value, "Actual native Explorer original mode restored");

        // Native selection is independent of the advanced view properties below.
        string itemName = "fixture.txt";
        bool initiallySelected = ExplorerSessionStore.ReadNativeSelection(viewFolder).Contains(itemName,StringComparer.OrdinalIgnoreCase);
        try
        {
            var afterSelection = ExplorerSessionStore.SetNativeSelection(viewFolder,itemName,!initiallySelected,initiallySelected);
            Check(afterSelection.Contains(itemName,StringComparer.OrdinalIgnoreCase) != initiallySelected,"Actual native Explorer selection changed");
            Check(ExplorerSessionStore.ReadNativeSelection(viewFolder).Contains(itemName,StringComparer.OrdinalIgnoreCase) != initiallySelected,"Actual native Explorer selection independent readback");
            bool selectionConflict = false;
            try { ExplorerSessionStore.SetNativeSelection(viewFolder,itemName,!initiallySelected,initiallySelected); }
            catch (InvalidOperationException) { selectionConflict = true; }
            Check(selectionConflict,"Actual native Explorer stale selection refused");
        }
        finally
        {
            bool actual = ExplorerSessionStore.ReadNativeSelection(viewFolder).Contains(itemName,StringComparer.OrdinalIgnoreCase);
            if (actual != initiallySelected) ExplorerSessionStore.SetNativeSelection(viewFolder,itemName,initiallySelected,actual);
        }
        Check(ExplorerSessionStore.ReadNativeSelection(viewFolder).Contains(itemName,StringComparer.OrdinalIgnoreCase) == initiallySelected,"Actual native Explorer selection restored");
        var beforePair = ExplorerSessionStore.ReadNativeSelection(viewFolder);
        void SetFixtureSelection(string name, bool requested)
        {
            bool current = ExplorerSessionStore.ReadNativeSelection(viewFolder).Contains(name,StringComparer.OrdinalIgnoreCase);
            if (current != requested) ExplorerSessionStore.SetNativeSelection(viewFolder,name,requested,current);
        }
        try
        {
            SetFixtureSelection("fixture.txt",true);
            SetFixtureSelection("second.txt",true);
            var pair = ExplorerSessionStore.ReadNativeSelection(viewFolder);
            Check(pair.Contains("fixture.txt",StringComparer.OrdinalIgnoreCase) && pair.Contains("second.txt",StringComparer.OrdinalIgnoreCase),
                "Actual native Explorer additive selection preserves both items");
            SetFixtureSelection("fixture.txt",false);
            var remainder = ExplorerSessionStore.ReadNativeSelection(viewFolder);
            Check(!remainder.Contains("fixture.txt",StringComparer.OrdinalIgnoreCase) && remainder.Contains("second.txt",StringComparer.OrdinalIgnoreCase),
                "Actual native Explorer deselection preserves other item");
        }
        finally
        {
            foreach (var name in new[]{"fixture.txt","second.txt"})
                SetFixtureSelection(name,beforePair.Contains(name,StringComparer.OrdinalIgnoreCase));
        }
        Check(ExplorerSessionStore.ReadNativeSelection(viewFolder).SequenceEqual(beforePair,StringComparer.OrdinalIgnoreCase),
            "Actual native Explorer complete original selection restored");
        // Test actual COM properties on the same unique folder. Keep the original
        // values and fail closed on an unexpected state rather than force a reset.
        void RoundTripDetail(string property, string first, string second)
        {
            string original = ExplorerSessionStore.ReadNativeDetail(viewFolder, property);
            string requested = original == first ? second : first;
            Console.WriteLine($"Native Explorer {property}: original={original}; requested={requested}");
            try
            {
                Check(ExplorerSessionStore.ApplyNativeDetail(viewFolder, property, original, requested) == requested,
                    "Actual native Explorer " + property + " changed");
                Check(ExplorerSessionStore.ReadNativeDetail(viewFolder, property) == requested,
                    "Actual native Explorer " + property + " independent readback");
                bool conflict = false;
                try { ExplorerSessionStore.ApplyNativeDetail(viewFolder, property, original, requested); }
                catch (InvalidOperationException) { conflict = true; }
                Check(conflict, "Actual native Explorer " + property + " stale edit refused");
            }
            finally
            {
                string actual = ExplorerSessionStore.ReadNativeDetail(viewFolder, property);
                if (actual == requested) ExplorerSessionStore.ApplyNativeDetail(viewFolder, property, requested, original);
                else if (actual != original) throw new InvalidOperationException("Native property rollback refused external change: " + property);
            }
            Check(ExplorerSessionStore.ReadNativeDetail(viewFolder, property) == original,
                "Actual native Explorer " + property + " restored");
        }
        // Icon sizing is meaningful in icon mode, not Details/List. Restore the
        // original mode after the icon test, even when a test fails.
        try
        {
            ExplorerSessionStore.ApplyNativeViewMode(viewFolder, originalView.Value, 1);
            RoundTripDetail("IconSize", "48", "96");
        }
        finally
        {
            int actual = ExplorerSessionStore.ReadNativeViewMode(viewFolder);
            if (actual == 1) ExplorerSessionStore.ApplyNativeViewMode(viewFolder, 1, originalView.Value);
            else if (actual != originalView.Value) throw new InvalidOperationException("Native icon test mode changed externally.");
        }
        // Use Details to expose sort/group columns; restore previous mode.
        try
        {
            ExplorerSessionStore.ApplyNativeViewMode(viewFolder, originalView.Value, 4);
            RoundTripDetail("SortColumns", "prop:-System.ItemNameDisplay;", "prop:System.ItemNameDisplay;");
            RoundTripDetail("GroupBy", "System.ItemTypeText", "System.Null");
        }
        finally
        {
            int actual = ExplorerSessionStore.ReadNativeViewMode(viewFolder);
            if (actual == 4) ExplorerSessionStore.ApplyNativeViewMode(viewFolder, 4, originalView.Value);
            else if (actual != originalView.Value) throw new InvalidOperationException("Native detail test mode changed externally.");
        }
        string navigationFolder=Path.Combine(root,"native-explorer-navigation-target");
        Directory.CreateDirectory(navigationFolder);
        Check(ExplorerSessionStore.MatchesCapturedFolder(navigationFolder,
            ExplorerSessionStore.NavigateNativeFolder(viewFolder,navigationFolder)),
            "G16 U150 actual Explorer navigation verified");
        Check(ExplorerSessionStore.MatchesCapturedFolder(viewFolder,
            ExplorerSessionStore.NavigateNativeFolder(navigationFolder,viewFolder)),
            "G16 U150 actual Explorer navigation restored fixture location");
    }
    // Native tab probe only on the already opened disposable VM fixture.
    // Unknown accessibility layouts are explicitly NOT_TESTED, not PASS.
    if (Environment.GetEnvironmentVariable("OPSIS_NATIVE_EXPLORER_VM") == "1" &&
        Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
    {
        var nativeWindows = ExplorerNativeTabs.ListWindows().Where(w=>
            w.Title.Contains("native-explorer-view",StringComparison.OrdinalIgnoreCase)).ToArray();
        if (nativeWindows.Length != 1)
            Console.WriteLine("NOT_TESTED G16 U145 native tab fixture window not uniquely exposed");
        else
        {
            try
            {
                var commands=ExplorerNativeTabs.ReadCommands(nativeWindows[0]);
                if(commands.Menus.Length==0) Console.WriteLine("NOT_TESTED G16 U147 native Command Bar menu pattern absent");
                else
                {
                    Check(commands.Menus.Select(m=>m.Id).Distinct().Count()==commands.Menus.Length,
                        "G16 U147 actual native Command Bar capability inventory");
                    // Read-only probe: transient menu focus on VM not certified here.
                    Console.WriteLine("NOT_TESTED G16 U147 actual menu expansion/collapse not exercised");
                }
            }
            catch(Exception ex) when(ex is NotSupportedException or TimeoutException)
            { Console.WriteLine("NOT_TESTED G16 U147 native Command Bar provider: "+ex.GetType().Name); }
            ExplorerNativeTabs.Snapshot? observed = null;
            try { observed = ExplorerNativeTabs.Read(nativeWindows[0]); }
            catch (Exception ex) when (ex is NotSupportedException or TimeoutException)
            { Console.WriteLine("NOT_TESTED G16 U145 native tab provider: " + ex.GetType().Name); }
            if (observed != null)
            {
                Check(observed.Tabs.Length > 0 && observed.Tabs.Count(t=>t.Selected)==1,
                    "G16 U145 actual native Explorer accessibility tab inventory");
                var original = observed.Tabs.Single(t=>t.Selected);
                try
                {
                    string location=ExplorerNativeTabs.ReadSelectedFolder(observed);
                    Check(ExplorerSessionStore.MatchesCapturedFolder(Path.Combine(root,"native-explorer-view"),location),
                        "G16 U151 actual selected native tab filesystem PIDL verified");
                    if(observed.Tabs.Length==1)
                    {
                        var captured=ExplorerNativeTabs.CaptureOrderedFolders(observed);
                        Check(captured.Length==1 && ExplorerSessionStore.MatchesCapturedFolder(location,captured[0]),
                            "G16 U151 actual native tab ordered folder capture");
                    }
                    else Console.WriteLine("NOT_TESTED G16 U151 multiple-tab capture fixture not isolated");
                }
                catch(NotSupportedException ex)
                { Console.WriteLine("NOT_TESTED G16 U151 native selected folder provider: "+ex.Message); }
                if (observed.NewButtonId == null)
                    Console.WriteLine("NOT_TESTED G16 U145 native new-tab command not exposed");
                else
                {
                    var added = ExplorerNativeTabs.Create(observed);
                    Check(added.Tabs.Length == observed.Tabs.Length+1,
                        "G16 U145 actual native new-tab invocation and readback");
                    var created = added.Tabs.Single(t=>t.Selected);
                    var restored = ExplorerNativeTabs.Activate(added,original.Id);
                    Check(restored.Tabs.Single(t=>t.Selected).Id==original.Id,
                        "G16 U145 actual native original tab reselected");
                    // Close ONLY the tab created by this disposable VM fixture.
                    // If the provider exposes close only on the active tab,
                    // activate that known fixture tab explicitly first.
                    if (!ExplorerNativeTabs.CanClose(restored,created.Id))
                        restored = ExplorerNativeTabs.Activate(restored,created.Id);
                    if (ExplorerNativeTabs.CanClose(restored,created.Id))
                    {
                        var closed = ExplorerNativeTabs.Close(restored,created.Id);
                        Check(closed.Tabs.Select(t=>t.Id).SequenceEqual(observed.Tabs.Select(t=>t.Id)),
                            "G16 U146 actual native fixture tab close and preserved original order");
                        var selected = ExplorerNativeTabs.Activate(closed,original.Id);
                        Check(selected.Tabs.Single(t=>t.Selected).Id==original.Id,
                            "G16 U146 native original tab reselected after close");
                    }
                    else Console.WriteLine("NOT_TESTED G16 U146 native tab close button not exposed");
                }
            }
        }
    }
    // Independent real HKCU readback, not visual shell certification.
    if (Environment.GetEnvironmentVariable("OPSIS_NATIVE_EXPLORER_VM") == "1" && NativeStartPreferences.IsSupported)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            throw new InvalidOperationException("Native preference fixture requires disposable CI.");
        const string advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string start = @"Software\Microsoft\Windows\CurrentVersion\Start";
        const string search = @"Software\Microsoft\Windows\CurrentVersion\Search";
        int? ReadRaw(string path,string name)
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path,false);
            var raw = key?.GetValue(name,null,Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (raw == null) return null;
            if (raw is not int value || key!.GetValueKind(name) != Microsoft.Win32.RegistryValueKind.DWord)
                throw new InvalidOperationException("Unexpected original preference type: " + name);
            return value;
        }
        var originalStart = NativeStartPreferences.Read();
        var newStart = new Dictionary<string,int>
        {
            ["ShowRecentList"] = originalStart["ShowRecentList"] == 1 ? 0 : 1,
            ["Start_TrackDocs"] = originalStart["Start_TrackDocs"] == 1 ? 0 : 1
        };
        try
        {
            NativeStartPreferences.Apply(newStart,originalStart);
            Check(ReadRaw(start,"ShowRecentList")==newStart["ShowRecentList"] &&
                ReadRaw(advanced,"Start_TrackDocs")==newStart["Start_TrackDocs"],
                "Actual native Start recent preferences independent HKCU readback");
            bool stale = false;
            try { NativeStartPreferences.Apply(newStart,originalStart); }
            catch (InvalidOperationException) { stale = true; }
            Check(stale,"Actual native Start stale snapshot refused");
            int externalLayout = originalStart["Start_Layout"]==1 ? 2 : 1;
            using (var independentStart = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(advanced))
            {
                independentStart.SetValue("Start_Layout",externalLayout,Microsoft.Win32.RegistryValueKind.DWord);
                try
                {
                    NativeStartPreferences.Restore();
                    Check(ReadRaw(advanced,"Start_Layout")==externalLayout,"Actual native Start restore preserves unrelated layout edit");
                }
                finally
                {
                    if (originalStart["Start_Layout"] is int previousLayout) independentStart.SetValue("Start_Layout",previousLayout,Microsoft.Win32.RegistryValueKind.DWord);
                    else independentStart.DeleteValue("Start_Layout",false);
                }
            }
        }
        finally { if (NativeStartPreferences.HasBackup) NativeStartPreferences.Restore(); }
        Check(ReadRaw(start,"ShowRecentList")==originalStart["ShowRecentList"] &&
            ReadRaw(advanced,"Start_TrackDocs")==originalStart["Start_TrackDocs"],
            "Actual native Start exact original values or absence restored");
        var taskbarKeys = new[] { (advanced,"TaskbarAl"),(advanced,"TaskbarDa"),(advanced,"ShowTaskViewButton"),
            (search,"SearchboxTaskbarMode"),(advanced,"TaskbarGlomLevel"),(advanced,"MMTaskbarGlomLevel"),
            (advanced,"TaskbarBadges"),(advanced,"MMTaskbarEnabled"),(advanced,"MMTaskbarMode"),
            (advanced,"TaskbarFlashing"),(advanced,"ShowSecondsInSystemClock"),(advanced,"TaskbarSd"),(advanced,"TaskbarSn"),
            (@"Software\Microsoft\Windows\CurrentVersion\Feeds\DSB","OpenOnHover") };
        var originalTaskbar = taskbarKeys.ToDictionary(x=>x.Item2,x=>ReadRaw(x.Item1,x.Item2),StringComparer.Ordinal);
        var taskbarBackup = TaskbarViewProfiles.BackupPath;
        if (File.Exists(taskbarBackup)) throw new InvalidOperationException("Taskbar CI fixture requires a fresh backup.");
        var newTaskbar = new Dictionary<string,int>
        {
            ["TaskbarBadges"]=originalTaskbar["TaskbarBadges"]==1 ? 0 : 1,
            ["MMTaskbarEnabled"]=originalTaskbar["MMTaskbarEnabled"]==1 ? 0 : 1,
            ["MMTaskbarMode"]=originalTaskbar["MMTaskbarMode"]==2 ? 0 : 2,
            ["TaskbarFlashing"]=originalTaskbar["TaskbarFlashing"]==1 ? 0 : 1,
            ["ShowSecondsInSystemClock"]=originalTaskbar["ShowSecondsInSystemClock"]==1 ? 0 : 1,
            ["TaskbarSd"]=originalTaskbar["TaskbarSd"]==1 ? 0 : 1,
            ["TaskbarSn"]=originalTaskbar["TaskbarSn"]==1 ? 0 : 1,
            ["OpenOnHover"]=originalTaskbar["OpenOnHover"]==1 ? 0 : 1
        };
        try
        {
            // A stale observed value must refuse the entire batch before creating a backup.
            int observedBadge = TaskbarViewProfiles.ReadOption("TaskbarBadges");
            var staleExpected = newTaskbar.Keys.ToDictionary(n => n, TaskbarViewProfiles.ReadOption, StringComparer.Ordinal);
            staleExpected["TaskbarBadges"] = observedBadge == 0 ? 1 : 0;
            bool staleTaskbarRefused = false;
            try { TaskbarViewProfiles.ApplyOptions(newTaskbar, staleExpected); }
            catch (InvalidOperationException) { staleTaskbarRefused = true; }
            Check(staleTaskbarRefused && !File.Exists(taskbarBackup) &&
                taskbarKeys.All(p => ReadRaw(p.Item1, p.Item2) == originalTaskbar[p.Item2]),
                "G16 U73 stale observed Taskbar batch preserves all raw values and creates no backup");
            var expectedTaskbar = newTaskbar.Keys.ToDictionary(n => n, TaskbarViewProfiles.ReadOption, StringComparer.Ordinal);
            TaskbarViewProfiles.ApplyOptions(newTaskbar, expectedTaskbar);
            Check(newTaskbar.All(p=>ReadRaw(taskbarKeys.Single(k=>k.Item2==p.Key).Item1,p.Key)==p.Value),
                "Actual native Taskbar badge, multi-monitor, flashing and clock preferences independent HKCU readback");
            Check(ReadRaw(advanced,"TaskbarFlashing")==newTaskbar["TaskbarFlashing"] &&
                ReadRaw(advanced,"ShowSecondsInSystemClock")==newTaskbar["ShowSecondsInSystemClock"],
                "Actual native Taskbar flashing and clock preferences changed");
            Check(ReadRaw(advanced,"TaskbarSd")==newTaskbar["TaskbarSd"] && ReadRaw(advanced,"TaskbarSn")==newTaskbar["TaskbarSn"],
                "Actual native Taskbar desktop corner and share capability preferences changed");
            Check(ReadRaw(@"Software\Microsoft\Windows\CurrentVersion\Feeds\DSB","OpenOnHover")==newTaskbar["OpenOnHover"],
                "Actual native search-hover preference changed in its separate registry key");
            var backup = System.Text.Json.JsonSerializer.Deserialize<List<TaskbarViewProfiles.SavedValue>>(File.ReadAllText(taskbarBackup))!;
            Check(backup.Any(x=>x.Name=="TaskbarFlashing") && backup.Any(x=>x.Name=="ShowSecondsInSystemClock") &&
                !backup.Any(x=>x.Name=="TaskbarGlomLevel" || x.Name=="MMTaskbarGlomLevel"),
                "Actual native Taskbar backup excludes untouched newer preferences");
            Check(backup.Where(x=>x.RestoreOnReset).Select(x=>x.Name).ToHashSet().SetEquals(newTaskbar.Keys),
                "Actual native Taskbar backup marks only edited keys for restoration");
            // Simulate an independent Windows Settings change to an untouched baseline key.
            int independentAlignment = originalTaskbar["TaskbarAl"]==1 ? 0 : 1;
            using (var independentKey = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(advanced))
            {
                independentKey.SetValue("TaskbarAl",independentAlignment,Microsoft.Win32.RegistryValueKind.DWord);
                try
                {
                    TaskbarViewProfiles.Restore();
                    Check(ReadRaw(advanced,"TaskbarAl")==independentAlignment,
                        "Actual native Taskbar reset preserves unrelated external alignment edit");
                }
                finally
                {
                    if (originalTaskbar["TaskbarAl"] is int original) independentKey.SetValue("TaskbarAl",original,Microsoft.Win32.RegistryValueKind.DWord);
                    else independentKey.DeleteValue("TaskbarAl",false);
                }
            }
        }
        finally { if (TaskbarViewProfiles.HasBackup) TaskbarViewProfiles.Restore(); }
        Check(taskbarKeys.All(p=>ReadRaw(p.Item1,p.Item2)==originalTaskbar[p.Item2]),
            "Actual native Taskbar exact original values or absence restored");
        File.Delete(taskbarBackup);
    }
    // Actual IDesktopWallpaper read/change/readback/restore, restricted to CI.
    if (Environment.GetEnvironmentVariable("OPSIS_NATIVE_EXPLORER_VM") == "1")
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            throw new InvalidOperationException("Native wallpaper fixture requires disposable CI.");
        int originalPosition = DesktopWallpaperReader.ReadNativePosition();
        int requestedPosition = originalPosition == 3 ? 4 : 3;
        try
        {
            Check(DesktopWallpaperReader.ApplyNativePosition(originalPosition,requestedPosition) == requestedPosition,
                "Actual native desktop wallpaper position changed");
            Check(DesktopWallpaperReader.ReadNativePosition() == requestedPosition,
                "Actual native desktop wallpaper position independent readback");
            bool stalePosition = false;
            try { DesktopWallpaperReader.ApplyNativePosition(originalPosition,requestedPosition); }
            catch (InvalidOperationException) { stalePosition = true; }
            Check(stalePosition,"Actual native desktop wallpaper stale position refused");
        }
        finally
        {
            int actualPosition = DesktopWallpaperReader.ReadNativePosition();
            if (actualPosition == requestedPosition) DesktopWallpaperReader.ApplyNativePosition(requestedPosition,originalPosition);
            else if (actualPosition != originalPosition) throw new InvalidOperationException("Native wallpaper rollback refused external change.");
        }
        Check(DesktopWallpaperReader.ReadNativePosition() == originalPosition,"Actual native desktop wallpaper original position restored");
        uint originalColor = DesktopWallpaperReader.ReadNativeColor();
        uint firstColor = DesktopWallpaperReader.PackNativeColor(23,67,149);
        uint requestedColor = originalColor == firstColor ? DesktopWallpaperReader.PackNativeColor(171,48,21) : firstColor;
        try
        {
            Check(DesktopWallpaperReader.ApplyNativeColor(originalColor,requestedColor) == requestedColor,"Actual native desktop color changed");
            Check(DesktopWallpaperReader.ReadNativeColor() == requestedColor,"Actual native desktop color independent readback");
            bool staleColor = false;
            try { DesktopWallpaperReader.ApplyNativeColor(originalColor,requestedColor); } catch (InvalidOperationException) { staleColor = true; }
            Check(staleColor,"Actual native desktop stale color refused");
        }
        finally
        {
            uint actualColor = DesktopWallpaperReader.ReadNativeColor();
            if (actualColor == requestedColor) DesktopWallpaperReader.ApplyNativeColor(requestedColor,originalColor);
            else if (actualColor != originalColor) throw new InvalidOperationException("Native desktop color rollback refused external change.");
        }
        Check(DesktopWallpaperReader.ReadNativeColor() == originalColor,"Actual native desktop original color restored");
    }
    // Read-only validation / overwrite protection.
    Check(!AppearancePresets.List().Any(), "fresh preset store empty");
    Check(ExplorerViewProfiles.ReadOption("HideFileExt") is 0 or 1, "Explorer extensions read");
    bool rejected = false;
    try { ExplorerViewProfiles.ApplyOption("NonWhitelisted", 1); }
    catch (ArgumentOutOfRangeException) { rejected = true; }
    Check(rejected, "Explorer whitelist");
    rejected = false;
    try { ExplorerViewProfiles.ApplyOption("HideFileExt", 9); }
    catch (ArgumentOutOfRangeException ex) { rejected = ex.ParamName == "value"; }
    Check(rejected && ExplorerViewProfiles.ReadOption("HideFileExt") == originalExtensions, "Explorer invalid value denied before registry write");
    rejected = false;
    try { AppearancePresets.SaveCurrent("../bad"); }
    catch (ArgumentException) { rejected = true; }
    Check(rejected, "preset name traversal rejected");
    AppearancePresets.SaveCurrent("CI Smoke");
    Check(AppearancePresets.List().Contains("CI Smoke"), "preset stored");
    var saved = AppearancePresets.Read("CI Smoke");
    Check(saved.Name == "CI Smoke" && saved.Schema == 1, "preset roundtrip");
    Check(AppearancePresets.Preview("CI Smoke").Contains("Preview only"), "dry-run preview");
    rejected = false;
    try { AppearancePresets.SaveCurrent("CI Smoke"); }
    catch (IOException) { rejected = true; }
    Check(rejected, "no silent preset overwrite");
    AppearancePresets.Apply("CI Smoke");
    Check(ExplorerViewProfiles.ReadOption("HideFileExt") == originalExtensions, "no-op preset apply");
    AppearancePresets.Delete("CI Smoke");
    Check(!AppearancePresets.List().Any(), "preset delete");

    var observedExplorer = ExplorerViewProfiles.ReadOptions();
    ExplorerViewProfiles.ApplyOptions(new Dictionary<string,int>{{"HideFileExt",originalExtensions == 0 ? 1 : 0}},observedExplorer);
    Check(ExplorerViewProfiles.ReadOption("HideFileExt") != originalExtensions, "Explorer individual option");
    bool staleExplorer = false;
    try { ExplorerViewProfiles.ApplyOptions(new Dictionary<string,int>{{"HideFileExt",originalExtensions}},observedExplorer); }
    catch (InvalidOperationException) { staleExplorer = true; }
    Check(staleExplorer,"Actual Explorer stale preference snapshot refused");
    using (var independentExplorer = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
    {
        var oldStatus = independentExplorer.GetValue("ShowStatusBar");
        var oldStatusKind = oldStatus==null ? Microsoft.Win32.RegistryValueKind.Unknown : independentExplorer.GetValueKind("ShowStatusBar");
        int externalStatus = ExplorerViewProfiles.ReadOption("ShowStatusBar")==1 ? 0 : 1;
        independentExplorer.SetValue("ShowStatusBar",externalStatus,Microsoft.Win32.RegistryValueKind.DWord);
        try
        {
            ExplorerViewProfiles.Restore();
            Check(ExplorerViewProfiles.ReadOption("ShowStatusBar")==externalStatus,"Actual Explorer restore preserves unrelated status bar edit");
        }
        finally
        {
            if (oldStatus==null) independentExplorer.DeleteValue("ShowStatusBar",false);
            else independentExplorer.SetValue("ShowStatusBar",oldStatus,oldStatusKind);
        }
    }
    ExplorerViewProfiles.Restore();
    Check(ExplorerViewProfiles.ReadOption("HideFileExt") == originalExtensions, "Explorer restore");
    if (TaskbarViewProfiles.IsWindows11)
    {
        TaskbarViewProfiles.ApplyOption("TaskbarAl", originalAlignment == 0 ? 1 : 0);
        Check(TaskbarViewProfiles.ReadOption("TaskbarAl") != originalAlignment, "Taskbar individual option");
        TaskbarViewProfiles.Restore();
        Check(TaskbarViewProfiles.ReadOption("TaskbarAl") == originalAlignment, "Taskbar restore");
        bool invalidAutoHideExpected = false;
        try { TaskbarViewProfiles.ApplyAutoHide(0, 2); }
        catch (ArgumentOutOfRangeException ex) when (ex.ParamName == "expected") { invalidAutoHideExpected = true; }
        Check(invalidAutoHideExpected, "G16 U77 invalid observed auto-hide state refused before shell access");
        // No real toggle is required for this stale-state test. Only use
        // the disposable native Windows CI fixture, never a user's shell.
        if (Environment.GetEnvironmentVariable("OPSIS_NATIVE_EXPLORER_VM") == "1" &&
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" && TaskbarViewProfiles.ShellPresent)
        {
            int autoHideBefore = TaskbarViewProfiles.ReadAutoHide();
            string autoHideBackup = Path.Combine(root, "native-taskbar-autohide.json");
            bool backupExisted = File.Exists(autoHideBackup);
            bool staleAutoHide = false;
            try { TaskbarViewProfiles.ApplyAutoHide(autoHideBefore, 1 - autoHideBefore); }
            catch (InvalidOperationException ex) when (ex.Message.Contains("changed outside Opsis", StringComparison.Ordinal)) { staleAutoHide = true; }
            Check(staleAutoHide && TaskbarViewProfiles.ReadAutoHide() == autoHideBefore &&
                File.Exists(autoHideBackup) == backupExisted,
                "G16 U77 stale native auto-hide state refused without changing shell or backup");
        }
    }
}
finally
{
    // Explicitly restore all original Explorer values even after a failure.
    try { ExplorerViewProfiles.ApplyOption("HideFileExt", originalExtensions); } catch { }
    try { ExplorerViewProfiles.ApplyOption("Hidden", originalHidden); } catch { }
    try { ExplorerViewProfiles.ApplyOption("UseCompactMode", originalCompact); } catch { }
    try { ExplorerViewProfiles.ApplyOption("LaunchTo", originalLaunch); } catch { }
    if (TaskbarViewProfiles.IsWindows11)
        try { TaskbarViewProfiles.ApplyOption("TaskbarAl", originalAlignment); } catch { }
    try { Directory.Delete(root, true); } catch { }
}
Console.WriteLine($"COMPLETE {assertions} assertions");
