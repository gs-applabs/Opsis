using System;
using System.Diagnostics;
using System.Drawing;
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

        // GearWin Settings pattern: explicit check, separate install and release notes,
        // inline status and progress. Existing OPSIS theme and updater remain authoritative.
        internal sealed record AboutUpdateOffer(string Status, string? Page, Func<CancellationToken, IProgress<double>, Task<string>>? Install);

        // Progress<T> posts to whichever SynchronizationContext existed
        // at construction. Bind callbacks to the actual live WinForms owner
        // instead, and ignore reports after the owner has been disposed.
        private sealed class AboutUpdateProgress(Control owner,Action<double> update) : IProgress<double>
        {
            public void Report(double value)
            {
                if(owner.IsDisposed||owner.Disposing||!owner.IsHandleCreated)return;
                try
                {
                    if(owner.InvokeRequired)owner.BeginInvoke(new Action(()=>update(value)));
                    else update(value);
                }
                catch(InvalidOperationException) when(owner.IsDisposed||owner.Disposing||!owner.IsHandleCreated){}
            }
        }

        internal static int? ValidUpdatePercent(double sample,int previous)
        {
            if(!double.IsFinite(sample)||sample<0||sample>1)return null;
            int value=(int)Math.Round(sample*100);
            return value>=previous?value:null;
        }

        private void AddOpsisUpdateAction(Control card)
        {
            var automatic = new FlatToggle { Name = "auto-opsis-update", RowWidth = 660,
                Text = StudioText("Notify me of new releases", "Ειδοποίηση για νέες εκδόσεις"),
                Checked = AppSettings.Peek().UpdateCheckEnabled, BackColor = UiTheme.Surface,
                Margin = new Padding(0, 0, 0, 6) };
            automatic.CheckedChanged += (_, _) =>
            {
                try { AppSettings.Update(s => s.UpdateCheckEnabled = automatic.Checked); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "OPSIS"); }
            };
            card.Controls.Add(automatic);
            AddAboutUpdateActions(card, "opsis", AppVersion.Label, async ct =>
            {
                var check = await UpdateCheckService.CheckAsync(ct);
                ct.ThrowIfCancellationRequested();
                if (!check.Succeeded)
                    return new AboutUpdateOffer(LocalizationManager.T("About.UpdateFailed"), null, null);
                if (check.Update is not { } update)
                    return new AboutUpdateOffer(string.Format(LocalizationManager.T("About.UpdateUpToDate"), AppVersion.Label), null, null);
                var newer = string.Format(LocalizationManager.T("About.UpdateNewer"), update.Version);
                if (!update.CanInstallAutomatically)
                    return new AboutUpdateOffer(newer + " " + LocalizationManager.T("About.UpdateNoDigest"), update.PageUrl, null);
                return new AboutUpdateOffer(newer, update.PageUrl, async (token, progress) =>
                {
                    if (MessageBox.Show(this, string.Format(LocalizationManager.T("About.UpdateConfirm"), update.Version),
                        LocalizationManager.T("About.UpdateConfirmTitle"), MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return newer;
                    var current = await UpdateCheckService.CheckAsync(token);
                    token.ThrowIfCancellationRequested();
                    if(!UpdateCheckService.SameReviewedOffer(update,current))
                        throw new InvalidOperationException(StudioText("The published update changed or could not be rechecked. Check again.",
                            "Η δημοσιευμένη ενημέρωση άλλαξε ή δεν επαληθεύτηκε ξανά. Κάνε νέο έλεγχο."));
                    var verified = await UpdateInstallerService.DownloadAsync(update, progress, token);
                    token.ThrowIfCancellationRequested();
                    UpdateInstallerService.LaunchAfterExit(verified.Path, verified.Sha256);
                    if (_hostedByTray) TrayApplicationContext.RequestExit();
                    else Application.Exit();
                    return LocalizationManager.T("About.UpdateScheduled");
                });
            });
        }

        private void AddPluginUpdateAction(Control card, string id, string name, string installedVersion)
        {
            AddAboutUpdateActions(card, "plugin-" + id, installedVersion, async ct =>
            {
                var target = PluginHost.Instance.GetOfficialUpdateTarget(id);
                if (target == null)
                    return new AboutUpdateOffer(StudioText("No trusted update source is available for this plugin.",
                        "Δεν υπάρχει διαθέσιμη έμπιστη πηγή ενημέρωσης για αυτό το plugin."), null, null);
                var release = await UpdateCheckService.CheckPluginReleaseAsync(target.Value.Repository, target.Value.Asset, ct);
                ct.ThrowIfCancellationRequested();
                var summary = string.Format(LocalizationManager.T("About.UpdateCurrentVersion"), installedVersion) + "\n" +
                    StudioText("Latest published product release: ", "Τελευταία δημοσιευμένη έκδοση προϊόντος: ") + release.Tag;
                if (release.CrawlerProductVersion is { } published)
                {
                    if (!PluginHost.IsSupportedCrawlerRelease(published))
                        return new AboutUpdateOffer(summary + "\n" + StudioText("This Crawler release is not supported by this OPSIS host. Update the host before replacing the plugin.",
                            "Η έκδοση Crawler δεν υποστηρίζεται από το παρόν OPSIS. Ενημερώστε πρώτα το OPSIS."), release.PageUrl, null);
                    var installed = UpdateCheckService.ReadCrawlerProductVersion(installedVersion?.Split('+')[0]);
                    if (installed == null)
                        return new AboutUpdateOffer(summary + "\n" + StudioText("Installed product version cannot be verified.",
                            "Δεν επαληθεύεται η εγκατεστημένη έκδοση προϊόντος."), release.PageUrl, null);
                    if (published <= installed)
                        return new AboutUpdateOffer(string.Format(LocalizationManager.T("About.UpdateUpToDate"), installedVersion), release.PageUrl, null);
                }
                if (release.AssetUrl == null || release.Sha256 == null)
                    return new AboutUpdateOffer(summary + "\n" + StudioText("No verified plugin ZIP is available. See the official release.",
                        "Δεν υπάρχει επαληθευμένο ZIP plugin. Δείτε την επίσημη έκδοση."), release.PageUrl, null);
                if (!PluginPackageMaintenance.CanStageOfficialReplacement(target.Value.Folder))
                    return new AboutUpdateOffer(summary + "\n" + StudioText("Installer-owned package: use the official release instructions.",
                        "Πακέτο που διαχειρίζεται ο installer: ακολουθήστε τις επίσημες οδηγίες έκδοσης."), release.PageUrl, null);
                // Product tags and plugin ABI versions are not comparable. A replacement
                // requires explicit consent; the existing journal rejects identical packages.
                return new AboutUpdateOffer(summary, release.PageUrl, async (token, progress) =>
                {
                    var current = PluginHost.Instance.GetOfficialUpdateTarget(id);
                    if (current == null || current.Value != target.Value)
                        throw new InvalidOperationException("Plugin update source changed; check again.");
                    var confirm = StudioText("Stage the verified published plugin package for the next startup? Identical contents are rejected. Existing approval is not transferred. Product and ABI versions may differ.",
                        "Προετοιμασία του επαληθευμένου πακέτου για την επόμενη εκκίνηση; Πανομοιότυπα περιεχόμενα απορρίπτονται. Η έγκριση δεν μεταφέρεται. Οι εκδόσεις προϊόντος και ABI μπορεί να διαφέρουν.");
                    if (MessageBox.Show(this, summary + "\n\n" + confirm, name,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return summary;
                    var fresh=await UpdateCheckService.CheckPluginReleaseAsync(target.Value.Repository,target.Value.Asset,token);
                    token.ThrowIfCancellationRequested();
                    if(fresh!=release)throw new InvalidOperationException(StudioText("The published plugin package changed. Check again.",
                        "Το δημοσιευμένο πακέτο plugin άλλαξε. Κάνε νέο έλεγχο."));
                    await PluginPackageMaintenance.StageOfficialReplacementAsync(target.Value.Folder, release, progress, token);
                    return StudioText("Verified replacement staged. Restart OPSIS and review the new package approval.",
                        "Η αντικατάσταση προετοιμάστηκε. Επανεκκινήστε το OPSIS και εγκρίνετε το νέο πακέτο.");
                });
            });
        }

        internal void AddAboutUpdateActions(Control card, string key, string currentVersion,
            Func<CancellationToken, Task<AboutUpdateOffer>> checkRelease)
        {
            AboutUpdateOffer? offer = null;
            bool busy = false;
            CancellationTokenSource? active = null;
            var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true, Width = 660, MaximumSize = new Size(660, 0), Margin = new Padding(0, 0, 0, 6) };
            var check = StudioButton(LocalizationManager.T("About.UpdateCheckNow"), () => { }, 160);
            var install = StudioButton(LocalizationManager.T("About.UpdateInstall").Replace("&&", "&"), () => { }, 200, emphasized: true);
            var notes = StudioButton(LocalizationManager.T("About.UpdateOpen"), () => { }, 160);
            var cancel = StudioButton(StudioText("Cancel", "Ακύρωση"), () => active?.Cancel(), 110);
            check.Name = "check-" + key + "-update";
            install.Name = "install-" + key + "-update";
            notes.Name = "notes-" + key + "-update";
            cancel.Name = "cancel-" + key + "-update";
            foreach (var b in new[] { check, install, notes, cancel }) b.Margin = new Padding(0, 0, 10, 6);
            install.Visible = notes.Visible = cancel.Visible = false;
            row.Controls.AddRange(new Control[] { check, install, notes, cancel });
            card.Controls.Add(row);
            var bar = new ProgressBar { Width = 540, Height = 6, Minimum = 0, Maximum = 100, Visible = false,
                Margin = new Padding(0, 0, 0, 6), AccessibleName = LocalizationManager.T("About.UpdateDownloading").Replace("{0}", "") };
            bar.Name = "progress-" + key + "-update";
            bar.AccessibleName=StudioText("Update transfer progress","Πρόοδος μεταφοράς ενημέρωσης");
            card.Controls.Add(bar);
            void FitProgress() => bar.Width = Math.Max(1, Math.Min(540, card.ClientSize.Width - card.Padding.Horizontal - bar.Margin.Horizontal));
            card.ClientSizeChanged += (_, _) => { if (!bar.IsDisposed) FitProgress(); };
            FitProgress();
            var status = AddText(card, string.Format(LocalizationManager.T("About.UpdateCurrentVersion"), currentVersion));
            status.Name = "status-" + key + "-update";
            status.AccessibleName=StudioText("Update status","Κατάσταση ενημέρωσης");
            void SetStatus(string text)
            {
                if(status.IsDisposed)return;
                status.Text=text;status.AccessibleDescription=text;
            }
            bool Alive() => !IsDisposed && !Disposing && !row.IsDisposed && !row.Disposing;
            void RefreshActions()
            {
                if (!Alive()) return;
                check.Enabled = !busy;
                install.Visible = offer?.Install != null;
                notes.Visible = offer?.Page != null;
                install.Enabled = notes.Enabled = !busy;
                cancel.Visible = busy;
                if (!busy)
                {
                    bar.Visible=false;bar.Style=ProgressBarStyle.Blocks;bar.Value=0;
                    bar.AccessibleDescription="";
                }
            }
            row.Disposed += (_, _) => active?.Cancel();
            async Task Run(Func<CancellationToken, IProgress<double>, Task> action, bool downloading)
            {
                if (!Alive() || busy) return;
                if (_aboutUpdateBusy)
                {
                    SetStatus(StudioText("Another update is in progress.", "Μια άλλη ενημέρωση βρίσκεται σε εξέλιξη."));
                    return;
                }
                busy = _aboutUpdateBusy = true;
                using var cancellation = new CancellationTokenSource();
                active = cancellation;
                RefreshActions();
                int lastPercent=0;
                bar.Value=0;bar.Style=ProgressBarStyle.Marquee;bar.Visible=true;
                SetStatus(downloading?StudioText("Preparing update request; transfer length not yet known.",
                    "Προετοιμασία ενημέρωσης· το μέγεθος μεταφοράς δεν είναι ακόμη γνωστό."):LocalizationManager.T("About.UpdateChecking"));
                bar.AccessibleDescription=status.Text;
                var progress = new AboutUpdateProgress(row,p =>
                {
                    if (!Alive() || !ReferenceEquals(active, cancellation) || cancellation.IsCancellationRequested) return;
                    if(ValidUpdatePercent(p,lastPercent) is not int value)return;
                    lastPercent=value;
                    bar.Visible=true;bar.Style=ProgressBarStyle.Blocks;bar.Value=value;
                    SetStatus(value==100?StudioText("Transfer complete; verifying or staging the package.",
                        "Η μεταφορά ολοκληρώθηκε· επαλήθευση ή προετοιμασία πακέτου."):
                        string.Format(LocalizationManager.T("About.UpdateDownloading"),value));
                    bar.AccessibleDescription=status.Text;
                });
                try { await action(cancellation.Token, progress); }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                    if(Alive())
                    {
                        if(downloading&&offer!=null)offer=offer with{Install=null};
                        SetStatus(StudioText("Cancelled. Check again before installing.", "Ακυρώθηκε. Κάνε νέο έλεγχο πριν την εγκατάσταση."));
                    }
                }
                catch (Exception ex)
                {
                    if(Alive())
                    {
                        if(downloading&&offer!=null)offer=offer with{Install=null};
                        SetStatus(ex is System.IO.InvalidDataException
                            ? StudioText("Verification or package validation failed: ", "Αποτυχία επαλήθευσης ή ελέγχου πακέτου: ")+ex.Message
                            : LocalizationManager.T("About.UpdateFailed")+" "+ex.Message);
                    }
                }
                finally
                {
                    active = null;
                    busy = _aboutUpdateBusy = false;
                    RefreshActions();
                }
            }
            check.Click += async (_, _) => await Run(async (ct, _) =>
            {
                offer = null;
                RefreshActions();
                var next = await checkRelease(ct);
                ct.ThrowIfCancellationRequested();
                if (!Alive()) return;
                offer = next;
                SetStatus(next.Status);
            }, false);
            install.Click += async (_, _) =>
            {
                var selected = offer;
                if (selected?.Install == null) return;
                await Run(async (ct, progress) =>
                {
                    var result = await selected.Install(ct, progress);
                    if (!Alive()) return;
                    SetStatus(result);
                    // Successful staging is a terminal state until recheck; a declined
                    // confirmation returns the original offer status.
                    if (result != selected.Status) offer = selected with { Install = null };
                }, true);
            };
            notes.Click += (_, _) =>
            {
                if (busy || offer?.Page is not { } page) return;
                try { Process.Start(new ProcessStartInfo(page) { UseShellExecute = true })?.Dispose(); }
                catch (Exception ex) { if (Alive()) status.Text = ex.Message; }
            };
        }
    }
}
