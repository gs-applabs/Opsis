using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>Optional add-on packages offered in the Plugins area of the About page, and the live progress card in the sidebar.</summary>
public sealed partial class MainWindow
{
    private SidebarTaskPanel _sidebarTask = null!;
    private CancellationTokenSource? _addonCts;

    // ---- live progress in the sidebar (mirrored in the status bar, because the top-navigation skins have no sidebar) ----
    private void ShowSidebarTask(string title, string detail, double fraction)
    {
        if (IsDisposed || _sidebarTask == null) return;
        _sidebarTask.Compact = _sidebarCollapsed;
        _sidebarTask.Update(title, detail, fraction);
        _statusLabel.Text = title + " — " + detail;
    }

    private void HideSidebarTask()
    {
        if (!IsDisposed && _sidebarTask != null) _sidebarTask.Finish();
    }

    private static string T(string key) => LocalizationManager.T(key);

    /// <summary>The wallpapers add-on card (state, download + install, cancel). <paramref name="addHeader"/>: the Plugins heading is not on the page yet.</summary>
    private void BuildWallpaperAddOnCard(Control panel, bool addHeader)
    {
        if (addHeader) AddSection(panel, T("About.SectionPlugins"));
        AddText(panel, string.Format(T("Addon.Title"), WallpaperAddOnService.Version));
        AddText(panel, string.Format(T("Addon.Describe"), WallpaperAddOnService.WallpaperCount, (WallpaperAddOnService.ExpectedBytes + 524288) / 1048576));
        var status = WallpaperAddOnService.ReadStatus();
        string DescribePack(WallpaperAddOnService.Status value) => value.State == WallpaperAddOnService.PackState.NotInstalled
            ? T("Addon.StateNone")
            : StudioText("Pack folders: ", "Φάκελοι πακέτου: ") + value.InstalledCount +
              StudioText(" · Recognized web scenes: ", " · Αναγνωρισμένες web σκηνές: ") + value.RecognizedWebCount +
              Environment.NewLine + StudioText("Installed version and transaction receipt have not been verified.",
                  "Η εγκατεστημένη έκδοση και το αρχείο συναλλαγής δεν έχουν επαληθευτεί.");
        var state = AddText(panel, DescribePack(status));
        state.Name = "addon-wallpapers-state";
        var install = AddButton(panel, T("Addon.Button"), (_, _) => { });
        install.Name = "addon-wallpapers-install";
        var cancel = AddButton(panel, T("Addon.Cancel"), (_, _) => _addonCts?.Cancel());
        cancel.Name = "addon-wallpapers-cancel";
        cancel.Visible = false;
        install.Visible = status.State != WallpaperAddOnService.PackState.UpToDate;
        install.Click += async (_, _) =>
        {
            if (_addonCts != null) return; // one download at a time
            if (MessageBox.Show(this, string.Format(T("Addon.Confirm"), (WallpaperAddOnService.ExpectedBytes + 524288) / 1048576),
                    "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            using var cts = new CancellationTokenSource();
            _addonCts = cts;
            install.Enabled = false; cancel.Visible = true;
            string title = string.Format(T("Addon.Downloading"), WallpaperAddOnService.Version);
            try
            {
                ShowSidebarTask(title, "0 %", 0);
                var progress = new Progress<double>(f =>
                {
                    ShowSidebarTask(title, (int)(f * 100) + " %", f);
                    if (!state.IsDisposed) state.Text = title + ": " + (int)(f * 100) + " %";
                });
                string path = await WallpaperAddOnService.DownloadAsync(progress, cts.Token);
                ShowSidebarTask(T("Addon.Verifying"), "SHA-256", -1);
                cts.Token.ThrowIfCancellationRequested();
                // Cancellation is for download only, not for an installer transaction already in progress.
                if (!cancel.IsDisposed) cancel.Visible = false;
                string running = StudioText("Installer running — finish its wizard.", "Εκτελείται η εγκατάσταση — ολοκληρώστε τον οδηγό.");
                ShowSidebarTask(title, running, -1);
                if (!state.IsDisposed) state.Text = running;
                int exitCode = await WallpaperAddOnService.LaunchAndWaitAsync(path);
                if (IsDisposed || Disposing) return;
                if (exitCode != 0)
                    throw new InvalidOperationException(StudioText("Installer exit code: ", "Κωδικός εξόδου εγκαταστάτη: ") + exitCode);
                var refreshed = await Task.Run(() => WallpaperAddOnService.ReadStatus());
                if (IsDisposed || Disposing) return;
                string result = StudioText("Installer exited with code 0.", "Ο εγκαταστάτης τερμάτισε με κωδικό 0.") +
                    Environment.NewLine + DescribePack(refreshed);
                _statusLabel.Text = result;
                if (!state.IsDisposed) state.Text = result;
                if (!install.IsDisposed) install.Visible = refreshed.State != WallpaperAddOnService.PackState.UpToDate;
                // If the user navigated to Gallery while the wizard was open,
                // rebuild that page once to discover newly installed files.
                if (_currentPageKey == "Wallpaper")
                    SafeBuildPage("Wallpaper", ShowWallpaper);
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed && !Disposing) _statusLabel.Text = T("Addon.Canceled");
                if (!state.IsDisposed) state.Text = T("Addon.Canceled");
            }
            catch (InvalidDataException ex) when (ex.Message is "hash-mismatch" or "unexpected-size" or "too-large" or "incomplete")
            {
                string text = string.Format(T("Addon.Failed"), T("Addon.HashMismatch"));
                if (!IsDisposed && !Disposing) _statusLabel.Text = text;
                if (!state.IsDisposed) state.Text = text;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
            {
                string text = string.Format(T("Addon.Failed"), ex.Message);
                if (!IsDisposed && !Disposing) _statusLabel.Text = text;
                if (!state.IsDisposed) state.Text = text;
            }
            finally
            {
                _addonCts = null;
                HideSidebarTask();
                if (!install.IsDisposed) { install.Enabled = true; }
                if (!cancel.IsDisposed) cancel.Visible = false;
            }
        };
    }
}
