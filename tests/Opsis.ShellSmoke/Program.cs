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
int originalExtensions = ExplorerViewProfiles.ReadOption("HideFileExt");
int originalHidden = ExplorerViewProfiles.ReadOption("Hidden");
int originalCompact = ExplorerViewProfiles.ReadOption("UseCompactMode");
int originalLaunch = ExplorerViewProfiles.ReadOption("LaunchTo");
int originalAlignment = TaskbarViewProfiles.IsWindows11 ? TaskbarViewProfiles.ReadOption("TaskbarAl") : 1;
try
{
    // Real Shell automation on an isolated local folder, only in disposable CI.
    if (Environment.GetEnvironmentVariable("OPSIS_NATIVE_EXPLORER_VM") == "1")
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            throw new InvalidOperationException("Native Explorer fixture requires disposable CI.");
        string viewFolder = Path.Combine(root, "native-explorer-view");
        Directory.CreateDirectory(viewFolder);
        File.WriteAllText(Path.Combine(viewFolder, "fixture.txt"), "view fixture");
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

    ExplorerViewProfiles.ApplyOption("HideFileExt", originalExtensions == 0 ? 1 : 0);
    Check(ExplorerViewProfiles.ReadOption("HideFileExt") != originalExtensions, "Explorer individual option");
    ExplorerViewProfiles.Restore();
    Check(ExplorerViewProfiles.ReadOption("HideFileExt") == originalExtensions, "Explorer restore");
    if (TaskbarViewProfiles.IsWindows11)
    {
        TaskbarViewProfiles.ApplyOption("TaskbarAl", originalAlignment == 0 ? 1 : 0);
        Check(TaskbarViewProfiles.ReadOption("TaskbarAl") != originalAlignment, "Taskbar individual option");
        TaskbarViewProfiles.Restore();
        Check(TaskbarViewProfiles.ReadOption("TaskbarAl") == originalAlignment, "Taskbar restore");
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
