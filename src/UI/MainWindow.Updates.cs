using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.Widgets;

namespace MotionDesk.UI
{
    public sealed partial class MainWindow
    {
        private bool _aboutUpdateBusy;

        private void AddOpsisUpdateAction(Control card)
        {
            var button = NewHoverButton(LocalizationManager.T("About.UpdateCheckNow"), () => { });
            button.Name = "check-opsis-update";
            button.AccessibleName = StudioText("Check for OPSIS updates", "Έλεγχος ενημερώσεων OPSIS");
            card.Controls.Add(button);
            button.Click += async (_, _) => await RunAboutUpdateAsync(button, async (ct, progress) =>
            {
                var check = await UpdateCheckService.CheckAsync(ct);
                ct.ThrowIfCancellationRequested();
                if (!check.Succeeded)
                {
                    MessageBox.Show(this, LocalizationManager.T("About.UpdateFailed"), "OPSIS");
                    return;
                }
                if (check.Update is not { } update)
                {
                    MessageBox.Show(this, string.Format(LocalizationManager.T("About.UpdateUpToDate"), AppVersion.Label), "OPSIS");
                    return;
                }
                var newer = string.Format(LocalizationManager.T("About.UpdateNewer"), update.Version);
                if (!update.CanInstallAutomatically)
                {
                    if (MessageBox.Show(this, newer + "\n" + LocalizationManager.T("About.UpdateNoDigest"),
                            "OPSIS", MessageBoxButtons.OKCancel, MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) == DialogResult.OK)
                        OpenOfficialUpdatePage(update.PageUrl);
                    return;
                }
                if (MessageBox.Show(this, newer + "\n\n" + string.Format(LocalizationManager.T("About.UpdateConfirm"), update.Version),
                        LocalizationManager.T("About.UpdateConfirmTitle"), MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                var verified = await UpdateInstallerService.DownloadAsync(update, progress, ct);
                ct.ThrowIfCancellationRequested();
                UpdateInstallerService.LaunchAfterExit(verified.Path, verified.Sha256);
                if (_hostedByTray) TrayApplicationContext.RequestExit();
                else Application.Exit();
            });
        }

        private void AddPluginUpdateAction(Control card, string id, string name, string installedVersion)
        {
            var button = NewHoverButton(LocalizationManager.T("About.UpdateCheckNow"), () => { });
            button.Name = "check-plugin-update-" + id;
            button.AccessibleName = StudioText("Check updates for ", "Έλεγχος ενημερώσεων για ") + name;
            card.Controls.Add(button);
            button.Click += async (_, _) => await RunAboutUpdateAsync(button, async (ct, progress) =>
            {
                var target = PluginHost.Instance.GetOfficialUpdateTarget(id);
                if (target == null)
                {
                    MessageBox.Show(this, StudioText("No trusted update source is available for this plugin.",
                        "Δεν υπάρχει διαθέσιμη έμπιστη πηγή ενημέρωσης για αυτό το plugin."), name);
                    return;
                }
                var release = await UpdateCheckService.CheckPluginReleaseAsync(target.Value.Repository, target.Value.Asset, ct);
                ct.ThrowIfCancellationRequested();
                var current = string.Format(LocalizationManager.T("About.UpdateCurrentVersion"), installedVersion);
                var published = StudioText("Latest published product release: ", "Τελευταία δημοσιευμένη έκδοση προϊόντος: ") + release.Tag;
                var summary = current + "\n" + published;
                // Plugin ABI versions may be fixed while the product release tag changes.
                // Do not falsely assert a newer plugin version from these incomparable numbers.
                if (release.AssetUrl == null || release.Sha256 == null)
                {
                    var note = StudioText("No verified plugin ZIP is available in this release. No files have been changed. Open the official release page?",
                        "Δεν υπάρχει επαληθευμένο ZIP plugin σε αυτή την έκδοση. Δεν άλλαξε κανένα αρχείο. Άνοιγμα της επίσημης σελίδας έκδοσης;");
                    if (MessageBox.Show(this, summary + "\n\n" + note, name, MessageBoxButtons.YesNo,
                            MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                        OpenOfficialUpdatePage(release.PageUrl);
                    return;
                }
                if (!PluginPackageMaintenance.CanStageOfficialReplacement(target.Value.Folder))
                {
                    var note = StudioText("This package is not in the user-managed plugin folder. Use its official installer or package instructions; OPSIS will not overwrite installer-owned files. Open the release page?",
                        "Το πακέτο δεν ανήκει στον φάκελο plugins του χρήστη. Χρησιμοποιήστε τον επίσημο installer ή τις οδηγίες του πακέτου· το OPSIS δεν θα αντικαταστήσει αρχεία που διαχειρίζεται ο installer. Άνοιγμα σελίδας έκδοσης;");
                    if (MessageBox.Show(this, summary + "\n\n" + note, name, MessageBoxButtons.YesNo,
                            MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                        OpenOfficialUpdatePage(release.PageUrl);
                    return;
                }
                var confirm = StudioText("Download the verified published plugin package and stage it for the next startup? Identical contents are rejected. The existing approval is not transferred; version tags may differ from plugin ABI versions.",
                    "Λήψη του επαληθευμένου δημοσιευμένου πακέτου και προετοιμασία για την επόμενη εκκίνηση; Πανομοιότυπα περιεχόμενα απορρίπτονται. Η υπάρχουσα έγκριση δεν μεταφέρεται· η έκδοση προϊόντος μπορεί να διαφέρει από την έκδοση ABI του plugin.");
                if (MessageBox.Show(this, summary + "\n\n" + confirm, name,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                await PluginPackageMaintenance.StageOfficialReplacementAsync(target.Value.Folder, release, progress, ct);
                ct.ThrowIfCancellationRequested();
                MessageBox.Show(this, StudioText("Verified plugin replacement staged. Restart OPSIS to apply it and review the new package approval.",
                    "Η επαληθευμένη αντικατάσταση προετοιμάστηκε. Επανεκκινήστε το OPSIS για εφαρμογή και έγκριση του νέου πακέτου."), name);
            });
        }

        private async Task RunAboutUpdateAsync(Button button, Func<CancellationToken, IProgress<double>, Task> operation)
        {
            if (_aboutUpdateBusy)
            {
                MessageBox.Show(this, StudioText("An update operation is already in progress.", "Μια ενημέρωση βρίσκεται ήδη σε εξέλιξη."), "OPSIS");
                return;
            }
            _aboutUpdateBusy = true;
            using var cancellation = new CancellationTokenSource();
            EventHandler onDisposed = (_, _) => cancellation.Cancel();
            button.Disposed += onDisposed;
            var original = button.Text;
            button.Enabled = false;
            button.Text = LocalizationManager.T("About.UpdateChecking");
            var progress = new Progress<double>(p =>
            {
                if (!button.IsDisposed && !button.Disposing)
                    button.Text = string.Format(LocalizationManager.T("About.UpdateDownloading"), (int)(Math.Clamp(p, 0, 1) * 100));
            });
            try { await operation(cancellation.Token, progress); }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (!IsDisposed && !Disposing && !button.IsDisposed && !button.Disposing)
                    MessageBox.Show(this, ex.Message, "OPSIS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                _aboutUpdateBusy = false;
                button.Disposed -= onDisposed;
                if (!button.IsDisposed && !button.Disposing) { button.Text = original; button.Enabled = true; }
            }
        }

        private static void OpenOfficialUpdatePage(string page) =>
            Process.Start(new ProcessStartInfo(page) { UseShellExecute = true })?.Dispose();
    }
}
