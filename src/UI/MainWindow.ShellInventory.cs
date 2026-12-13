using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI
{
    public sealed partial class MainWindow
    {
        private void ShowShellCompatibilityInventory()
        {
            using var dialog = new AppDialog
            {
                Text = StudioText("Windhawk / Rainmeter inventory", "Απογραφή Windhawk / Rainmeter"),
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(800, 570),
                MinimumSize = new Size(520, 400), BackColor = UiTheme.PageBackground, ForeColor = UiTheme.TextPrimary
            };
            var tiles = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(8), WrapContents = true };
            var detail = new TextBox { Dock = DockStyle.Bottom, Height = 145, Multiline = true, ReadOnly = true,
                ScrollBars = ScrollBars.Vertical, BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, WrapContents = false };
            var refresh = new Button { AutoSize = true, Text = StudioText("Rescan", "Νέα σάρωση") };
            var close = new Button { AutoSize = true, Text = StudioText("Close", "Κλείσιμο"), DialogResult = DialogResult.Cancel };
            buttons.Controls.AddRange([refresh,close]);
            var note = new Label { Dock = DockStyle.Top, Height = 44,
                Text = StudioText("Local discovery only. No external mods are installed, executed or modified; preview describes the affected area, not a live screenshot.",
                    "Μόνο τοπική ανίχνευση. Δεν εγκαθίστανται, εκτελούνται ή τροποποιούνται εξωτερικά mods· η προεπισκόπηση περιγράφει την περιοχή αλλαγής.") };
            using var lifetime = new System.Threading.CancellationTokenSource();
            dialog.FormClosing += (_, _) => lifetime.Cancel();
            var token = lifetime.Token;
            void Tile(string title, string state, string description)
            {
                var tile = new Button { Width = 235, Height = 105, Margin = new Padding(5), FlatStyle = FlatStyle.Flat,
                    BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary, AccessibleName = title,
                    Text = title + Environment.NewLine + state };
                tile.Click += (_, _) =>
                {
                    foreach (Button b in tiles.Controls.OfType<Button>()) b.FlatAppearance.BorderSize = ReferenceEquals(b,tile) ? 3 : 1;
                    detail.Text = description;
                };
                tiles.Controls.Add(tile);
            }
            async System.Threading.Tasks.Task LoadInventory()
            {
                refresh.Enabled = false;
                detail.Text = StudioText("Reading installed configuration…", "Ανάγνωση εγκατεστημένης διαμόρφωσης…");
                try
                {
                    var inventory = await System.Threading.Tasks.Task.Run(OpsisModCompatibility.ScanInventory, token);
                    if (dialog.IsDisposed || dialog.Disposing || token.IsCancellationRequested) return;
                    foreach (Control old in tiles.Controls.Cast<Control>().ToArray()) old.Dispose();
                    foreach (var tool in inventory.Tools)
                        Tile(tool.Product, tool.Area + " · " + tool.Risk, tool.Product + Environment.NewLine + tool.Area + Environment.NewLine + tool.Advice);
                    foreach (var mod in inventory.Windhawk)
                        Tile(mod.Id, mod.Area + " · " + mod.State, "Windhawk: " + mod.Id + Environment.NewLine + mod.Area + Environment.NewLine +
                            mod.State + Environment.NewLine + mod.Advice);
                    detail.Text = tiles.Controls.Count == 0 ? StudioText("No known local tools or Windhawk configurations detected.", "Δεν εντοπίστηκαν γνωστά τοπικά εργαλεία ή διαμορφώσεις Windhawk.")
                        : StudioText("Select a tile to see the affected area and compatibility advice.", "Επίλεξε πλακίδιο για την περιοχή αλλαγής και τις οδηγίες συμβατότητας.");
                    if (tiles.Controls.OfType<Button>().FirstOrDefault() is Button first) first.PerformClick();
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                catch (Exception ex) { if (!dialog.IsDisposed && !dialog.Disposing) detail.Text = ex.Message; }
                finally { if (!dialog.IsDisposed && !dialog.Disposing) refresh.Enabled = true; }
            }
            dialog.Controls.Add(tiles); dialog.Controls.Add(note); dialog.Controls.Add(detail); dialog.Controls.Add(buttons);
            dialog.CancelButton = close;
            refresh.Click += async (_, _) => await LoadInventory();
            dialog.Shown += async (_, _) => await LoadInventory();
            dialog.ShowDialog(this);
        }
    }
}
