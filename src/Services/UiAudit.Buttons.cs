using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace MotionDesk.Services
{
    /// <summary>
    /// The second pass of `--ui-audit` with OPSIS_AUDIT_BUTTONS=1: every Personalization category tile, every option row
    /// (each choice applied, then put back) and every button of every page is really clicked. It changes Windows
    /// settings, so it runs only in Windows Sandbox or on a CI runner. Report: ui-buttons.jsonl.
    /// </summary>
    public static partial class UiAudit
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr data);

        // Buttons that would end the audit itself or the session it runs in. Everything else is clicked.
        private static readonly string[] Never =
        {
            "exit", "quit", "έξοδος", "restart", "επανεκκίνηση", "shut down", "shutdown", "τερματισμός", "sign out", "αποσύνδεση",
            "lock", "κλείδωμα", "sleep", "αναστολή", "uninstall", "απεγκατάσταση", "install update", "εγκατάσταση ενημέρωσης",
            "log off", "hibernate", "αδρανοποίηση", "relaunch", "as administrator", "ως διαχειριστής"
        };

        internal static bool ButtonAuditAllowed => Environment.GetEnvironmentVariable("OPSIS_AUDIT_BUTTONS") == "1" &&
            (Environment.UserName == "WDAGUtilityAccount" || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true");

        private static void ClickEverything(MotionDesk.UI.MainWindow win, string folder, List<string> problems)
        {
            using var log = new StreamWriter(Path.Combine(folder, "ui-buttons.jsonl")) { AutoFlush = true };
            string where = "start";
            bool confirm = false;          // true while an option row is applied: its question is answered Yes
            var said = new List<string>(); // texts of the message boxes of the current step
            var faults = new List<string>();
            var mine = new HashSet<IntPtr>();
            static string Describe(Exception e) => e.GetType().Name + ": " + e.Message + " @ " +
                string.Join(" <- ", (e.StackTrace ?? "").Split('\n').Take(8).Select(l => l.Trim()));
            System.Threading.ThreadExceptionEventHandler onFault = (_, e) => faults.Add(Describe(e.Exception));
            Application.ThreadException += onFault;

            using var stop = new System.Threading.CancellationTokenSource();
            var guard = new System.Threading.Thread(() =>
            {
                while (!stop.Token.WaitHandle.WaitOne(400))
                {
                    try
                    {
                        EnumWindows((h, _) =>
                        {
                            GetWindowThreadProcessId(h, out int pid);
                            if (pid != Environment.ProcessId || !IsWindowVisible(h)) return true;
                            var cls = new StringBuilder(64); GetClassName(h, cls, 64);
                            if (cls.ToString() != "#32770") return true;
                            var text = new StringBuilder();
                            EnumChildWindows(h, (child, _) =>
                            {
                                var kind = new StringBuilder(32); GetClassName(child, kind, 32);
                                var words = new StringBuilder(600); GetWindowText(child, words, 600);
                                if (kind.ToString() == "Static" && words.Length > 0) text.Append(words).Append(' ');
                                return true;
                            }, IntPtr.Zero);
                            var title = new StringBuilder(128); GetWindowText(h, title, 128);
                            lock (said) if (mine.Add(h)) said.Add(title + ": " + text.ToString().Trim());
                            // IDYES 6 / IDNO 7 / IDCANCEL 2 / IDOK 1: whichever the box has
                            foreach (int id in confirm ? new[] { 6, 1, 2 } : new[] { 7, 2, 1 }) PostMessage(h, 0x0111, (IntPtr)id, IntPtr.Zero);
                            return true;
                        }, IntPtr.Zero);
                    }
                    catch (Exception) { }
                }
            }) { IsBackground = true };
            guard.Start();

            // Our own dialogs are forms, not message boxes: a UI timer (it runs inside their modal loop) closes them.
            var keep = new HashSet<Form>(Application.OpenForms.Cast<Form>()) { win };
            var age = new Dictionary<Form, DateTime>();
            using var closer = new System.Windows.Forms.Timer { Interval = 500 };
            closer.Tick += (_, _) =>
            {
                foreach (var form in Application.OpenForms.Cast<Form>().Where(f => !keep.Contains(f)).ToArray())
                {
                    if (!age.TryGetValue(form, out var seen)) { age[form] = DateTime.UtcNow; continue; }
                    if (DateTime.UtcNow - seen < TimeSpan.FromSeconds(1.5)) continue;
                    try { log.WriteLine(JsonSerializer.Serialize(new { where, window = form.GetType().Name, title = form.Text })); form.Close(); age.Remove(form); }
                    catch (Exception ex) { faults.Add("closing " + form.GetType().Name + ": " + ex.Message); }
                }
            };
            closer.Start();

            void Step(string what, Action action, bool errorDialogsAreProblems = true)
            {
                where = what;
                lock (said) said.Clear();
                faults.Clear();
                var time = System.Diagnostics.Stopwatch.StartNew();
                try { action(); Pump(450); }
                catch (Exception ex) { faults.Add(Describe(ex)); }
                long ms = time.ElapsedMilliseconds;
                string[] boxes; lock (said) boxes = said.ToArray();
                bool error = win.Controls.Find("opsis-page-build-error", true).Length != 0;
                if (error) faults.Add("the page shows its error fallback");
                log.WriteLine(JsonSerializer.Serialize(new { where = what, ms, boxes, faults }));
                foreach (var fault in faults) problems.Add($"[{what}] {fault}");
                if (errorDialogsAreProblems && confirm)
                    foreach (var box in boxes.Skip(1)) problems.Add($"[{what}] message: {box}");
                if (win.IsDisposed) throw new InvalidOperationException("the main window was closed by " + what);
                if (!win.Visible) win.Show();
                if (win.WindowState == FormWindowState.Minimized) win.WindowState = FormWindowState.Normal;
            }

            static IEnumerable<Control> All(Control parent)
            {
                foreach (Control child in parent.Controls)
                {
                    yield return child;
                    foreach (var nested in All(child)) yield return nested;
                }
            }

            // A control is named by its card, type and text: a click may rebuild the page, so it is looked up again.
            static string Card(Control c)
            {
                for (var p = c.Parent; p != null; p = p.Parent)
                    if (p.Controls.OfType<Label>().FirstOrDefault() is { Text.Length: > 0 } title && p is FlowLayoutPanel) return title.Text;
                return "";
            }
            string Signature(Control c) => $"{Card(c)}|{c.GetType().Name}|{c.Name}|{c.AccessibleName}|{(c is Button ? c.Text : "")}";
            (string Key, Control Control)[] Find(Func<Control, bool> wanted)
            {
                var count = new Dictionary<string, int>();
                return All(win.ContentArea).Where(c => c.Visible && c.Enabled && wanted(c)).Select(c =>
                {
                    var key = Signature(c);
                    count[key] = count.GetValueOrDefault(key) + 1;
                    return ($"{key}#{count[key]}", c);
                }).ToArray();
            }

            // Option row: label, list, "Apply" button.
            static bool IsRow(Control c) => c is FlowLayoutPanel { Controls.Count: 3 } row && row.Controls[0] is Label &&
                row.Controls[1] is ComboBox && row.Controls[2] is Button;

            void Rows(string page)
            {
                var done = new HashSet<string>();
                while (true)
                {
                    var next = All(win.ContentArea).Where(c => c.Visible && IsRow(c)).FirstOrDefault(c => !done.Contains(c.Controls[0].Text));
                    if (next == null) return;
                    string label = next.Controls[0].Text;
                    done.Add(label);
                    Control? Row() => All(win.ContentArea).FirstOrDefault(c => c.Visible && IsRow(c) && c.Controls[0].Text == label);
                    var list = (ComboBox)next.Controls[1];
                    if (!list.Enabled || !next.Controls[2].Enabled)
                    { log.WriteLine(JsonSerializer.Serialize(new { where = page + " / " + label, unavailable = true })); continue; }
                    int original = list.SelectedIndex, count = list.Items.Count;
                    void Choose(int index, string what)
                    {
                        confirm = true;
                        Step($"{page} / {label} = {what}", () =>
                        {
                            if (Row() is not { } row || row.Controls[1] is not ComboBox box || !box.Enabled) return;
                            box.SelectedIndex = index;
                            ((Button)row.Controls[2]).PerformClick();
                        });
                        confirm = false;
                    }
                    for (int i = 0; i < count; i++)
                        if (i != original) Choose(i, list.Items.Count > i ? list.Items[i]!.ToString()! : i.ToString());
                    if (original >= 0) Choose(original, "back");
                }
            }

            void Buttons(string page, Action open)
            {
                var done = new HashSet<string>();
                for (int guardCount = 0; guardCount < 120; guardCount++)
                {
                    var next = Find(c => c is Button && c.Name != "open-opsis-help" && !c.Name.StartsWith("personalization-tab-", StringComparison.Ordinal) &&
                            !(c.Parent is { } p && IsRow(p)))
                        .FirstOrDefault(x => !done.Contains(x.Key));
                    if (next.Control == null) return;
                    done.Add(next.Key);
                    var button = (Button)next.Control;
                    string text = (button.Text + " " + button.AccessibleName).ToLowerInvariant();
                    if (Never.Any(text.Contains)) { log.WriteLine(JsonSerializer.Serialize(new { where = page, skipped = button.Text })); continue; }
                    Step($"{page} / button '{button.Text}{(button.Text.Length == 0 ? button.AccessibleName ?? button.Name : "")}'", button.PerformClick);
                    open();   // a button may navigate elsewhere: come back to the page under test
                }
            }

            var only = (Environment.GetEnvironmentVariable("OPSIS_AUDIT_PAGES") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            void Page(string name, Action open)
            {
                if (only.Length != 0 && !only.Any(o => name.StartsWith(o, StringComparison.OrdinalIgnoreCase))) return;
                Step(name + " / open", open);
                try
                {
                    using var shot = new System.Drawing.Bitmap(win.Width, win.Height);
                    win.DrawToBitmap(shot, new System.Drawing.Rectangle(0, 0, win.Width, win.Height));
                    shot.Save(Path.Combine(folder, "click-" + string.Concat(name.Split(Path.GetInvalidFileNameChars())) + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
                catch (Exception ex) { problems.Add($"[{name}] screenshot failed: {ex.Message}"); }
                Rows(name);
                Buttons(name, () => { open(); Pump(150); });
            }

            try
            {
                // 1. the Personalization category tiles
                win.NavigateTo("Personalization"); Pump(1000);
                var tiles = All(win.ContentArea).Where(c => c is Button && c.Name.StartsWith("personalization-tab-", StringComparison.Ordinal)).Select(c => c.Name).ToArray();
                if (tiles.Length == 0) problems.Add("[Personalization] no category tiles found");
                foreach (var tile in tiles)
                    Page("Personalization-" + tile["personalization-tab-".Length..], () =>
                    {
                        win.NavigateTo("Personalization"); Pump(200);
                        (win.Controls.Find(tile, true).FirstOrDefault() as Button)?.PerformClick();
                        Pump(600);
                    });
                // 2. the settings of Opsis, 3. every other page
                foreach (var key in win.PageKeys.OrderBy(k => k == "Settings" ? 0 : 1).Where(k => k != "Personalization"))
                    Page(key, () => { win.NavigateTo(key); Pump(600); });
            }
            catch (Exception ex) { problems.Add("button audit stopped at " + where + ": " + ex.Message); }
            finally { closer.Stop(); stop.Cancel(); guard.Join(); Application.ThreadException -= onFault; }
        }
    }
}
