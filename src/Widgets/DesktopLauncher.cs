using System.Diagnostics;
using MotionDesk.Services;
using MotionDesk.UI;

namespace MotionDesk.Widgets;

internal sealed class DesktopLauncher : Form
{
    private sealed record Entry(string Name, string Target, IntPtr Window = default, string Group = "", int PinRank = int.MaxValue, bool ShowGroup = false, uint WindowPid = 0, uint WindowThread = 0)
    {
        public override string ToString() => (PinRank != int.MaxValue ? "★ " : "") + Name +
            (ShowGroup && Group.Length > 0 ? "  ·  " + Group : "");
    }

    private static DesktopLauncher? _visible;
    private readonly TextBox _query = new() { Dock = DockStyle.Fill, Font = UiTheme.FontBody };
    private readonly ListView _results = new() { Dock = DockStyle.Fill, Font = UiTheme.FontBody,
        View = View.Details, HeaderStyle = ColumnHeaderStyle.None, FullRowSelect = true,
        HideSelection = false, MultiSelect = false, ShowGroups = false, ShowItemToolTips = true };
    private Entry? SelectedEntry => _results.SelectedItems.Count == 1 ? _results.SelectedItems[0].Tag as Entry : null;
    private readonly CancellationTokenSource _closing = new();
    private bool _closingDisposed;
    private readonly List<Image> _shortcutArt = new();
    private Entry[] _index = [];
    private readonly CheckBox _pinnedOnly = new() { AutoSize = true };
    private readonly ComboBox _startFolder = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly Button _moreResults = new() { AutoSize = true, Visible = false };
    private int _startResultLimit = 75;
    private const int MaximumStartResults = 1000;
    private readonly Button _pin = new() { AutoSize = true, Enabled = false };
    private readonly Button _pinUp = new() { AutoSize = true, Enabled = false };
    private readonly Button _pinDown = new() { AutoSize = true, Enabled = false };
    private bool _startMenu;
    private string? _startDisplay;
    private Rectangle _startAnchor;
    private bool _ownedDialog;
    private bool _pinUpdate;
    private readonly bool _signature = AppSettings.Peek().ThemeMode == "SignatureGlass" && !SystemInformation.HighContrast;

    internal static void Open()
    {
        if (_visible is { IsDisposed: false } existing)
        {
            if (!existing._startMenu) { existing.Activate(); return; }
            existing.Close();
        }
        var window = _visible = new DesktopLauncher();
        window.FormClosed += (_, _) => { if (ReferenceEquals(_visible, window)) _visible = null; };
        window.Show();
        window.Activate();
    }

    internal static void CloseStart()
    {
        if (_visible is { IsDisposed: false, _startMenu: true } menu) menu.Close();
        ClassicStartMenu.CloseCompanion();
    }

    internal static bool SameStartDisplay(string? current, string requested) =>
        current != null && string.Equals(current, requested, StringComparison.OrdinalIgnoreCase);

    internal static Form? StartWindowForTest => _visible is { IsDisposed: false, _startMenu: true } menu ? menu : null;
    internal static void CloseStartForDisplay(string display)
    {
        if (_visible is { IsDisposed: false, _startMenu: true } menu && SameStartDisplay(menu._startDisplay, display))
            menu.Close();
        ClassicStartMenu.CloseCompanion(display);
    }

    internal static void ReconcileStartAnchor(string display, Rectangle anchor, Rectangle work)
    {
        ClassicStartMenu.ReconcileCompanion(display, anchor, work);
        if (_visible is not { IsDisposed: false, _startMenu: true } menu || !SameStartDisplay(menu._startDisplay, display)) return;
        menu._startAnchor = anchor;
        menu.PositionStart(work);
    }

    private void PositionStart(Rectangle work)
    {
        if (work.Width <= 0 || work.Height <= 0) { Close(); return; }
        var minimum = new Size(Math.Min(430 * DeviceDpi / 96, work.Width), Math.Min(320 * DeviceDpi / 96, work.Height));
        if (MinimumSize != minimum) MinimumSize = minimum;
        var bounds = StartBounds(_startAnchor, work, Size);
        if (Bounds != bounds) Bounds = bounds;
    }

    internal static Rectangle StartBounds(Rectangle bar, Rectangle work, Size preferred)
    {
        int width = Math.Clamp(preferred.Width, 1, Math.Max(1, work.Width));
        int height = Math.Clamp(preferred.Height, 1, Math.Max(1, work.Height));
        bool vertical = bar.Height > bar.Width;
        int x = vertical ? (bar.Left < work.Left + work.Width / 2 ? bar.Right : bar.Left - width) : bar.Left;
        int y = vertical ? bar.Top : bar.Top > work.Top + work.Height / 2 ? bar.Top - height : bar.Bottom;
        return new Rectangle(Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - width)),
            Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - height)), width, height);
    }

    internal static void OpenStart(Rectangle bar, Screen screen)
    {
        var menuStyle = StartStudioPreferences.EffectiveCompanionMenu(
            StartStudioPreferences.Read().CompanionMenuStyle, SystemInformation.HighContrast);
        if (menuStyle != "Opsis" && ClassicStartMenu.FitsCompanion(menuStyle, screen.WorkingArea, bar))
        {
            if (_visible is { IsDisposed: false } prior) prior.Close();
            ClassicStartMenu.ToggleCompanion(menuStyle, bar, screen);
            return;
        }
        ClassicStartMenu.CloseCompanion();
        if (_visible is { IsDisposed: false } current)
        {
            bool toggle = current._startMenu && SameStartDisplay(current._startDisplay, screen.DeviceName);
            current.Close();
            if (toggle) return;
        }
        var window = _visible = new DesktopLauncher(startMenu: true)
        {
            _startDisplay = screen.DeviceName, _startAnchor = bar, StartPosition = FormStartPosition.Manual
        };
        window.FormClosed += (_, _) => { if (ReferenceEquals(_visible, window)) _visible = null; };
        try
        {
            window.PositionStart(screen.WorkingArea);
            window.DpiChanged += (_, _) =>
            {
                if (window.IsDisposed || !window.IsHandleCreated) return;
                window.BeginInvoke(new Action(() =>
                {
                    if (window.IsDisposed || window.Disposing) return;
                    var target = Screen.AllScreens.FirstOrDefault(x => SameStartDisplay(window._startDisplay, x.DeviceName));
                    if (target == null) { window.Close(); return; }
                    window.PositionStart(target.WorkingArea);
                    window.ResizeResultColumns();
                }));
            };
            window.Show();
            window.PositionStart(screen.WorkingArea);
            window.ResizeResultColumns();
            window.Activate();
        }
        catch
        {
            if (ReferenceEquals(_visible, window)) _visible = null;
            window.Dispose();
            throw;
        }
    }

    private DesktopLauncher(bool startMenu = false)
    {
        _startMenu = startMenu;
        Text = MainWindow.StudioText("Desktop launcher", "Εκκινητής εφαρμογών");
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        ClientSize = startMenu ? new Size(690, 510) : new Size(575, 390);
        MinimumSize = new Size(430, 320);
        var spectrum=SpectrumShellStyle.Current;
        bool spectrumStart=startMenu&&!SystemInformation.HighContrast;
        BackColor = SystemInformation.HighContrast?SystemColors.Window:spectrumStart?spectrum.Base:UiTheme.PageBackground;
        ForeColor = SystemInformation.HighContrast?SystemColors.WindowText:spectrumStart?spectrum.Ink:UiTheme.TextPrimary;
        _query.AccessibleName = Text;
        _query.MaxLength = 1024;
        _query.PlaceholderText = MainWindow.StudioText("Search apps, open windows or desktop files", "Αναζήτηση εφαρμογών, παραθύρων ή αρχείων επιφάνειας");
        _query.BackColor = SystemInformation.HighContrast ? SystemColors.Window : spectrumStart?spectrum.Surface:UiTheme.Surface;
        _query.ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : spectrumStart?spectrum.Ink:UiTheme.TextPrimary;
        _results.BackColor = _query.BackColor;
        _results.ForeColor = _query.ForeColor;
        _results.AccessibleName = MainWindow.StudioText("Launcher results", "Αποτελέσματα εκκινητή");
        _results.Columns.Add("Application", 380);
        _results.Columns.Add("Group", 160);
        _results.Resize += (_, _) => ResizeResultColumns();
        if (startMenu)
        {
            try { _results.View = StartStudioPreferences.LauncherView(StartStudioPreferences.Read().DisplayStyle); }
            catch (Exception ex) { RotatingLogger.Write("Start layout: " + ex.Message); }
            if (_results.View == View.Tile)
            {
                int dpi = DeviceDpi;
                _results.TileSize = new Size(230 * dpi / 96, 64 * dpi / 96);
            }
        }
        if (_signature || spectrumStart) _results.BorderStyle = BorderStyle.FixedSingle;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Padding = new Padding(14) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(_query, 0, 0);
        layout.Controls.Add(_results, 0, 1);
        if (startMenu)
        {
            Text = MainWindow.StudioText("Opsis Start", "Έναρξη Opsis");
            _query.AccessibleName = Text;
            Deactivate += (_, _) => { if (Visible && !IsDisposed && !_ownedDialog) Close(); };
            layout.RowCount = 3;
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var shortcuts = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
                Padding = new Padding(6), BackColor=spectrumStart?spectrum.Surface:BackColor, ForeColor=ForeColor };
            shortcuts.Padding=new Padding(0,6,0,0);
            _results.Margin=new Padding(0,8,8,0);
            var heading = new Label { AutoSize = true, Font = UiTheme.FontSubheading, Text = MainWindow.StudioText("Quick access", "Γρήγορη πρόσβαση"), Margin = new Padding(3, 8, 3, 8) };
            actions.Controls.Add(heading);
            void Add(string label, Action action, string? role = null)
            {
                var button = new Button { Text = label, AutoSize = true };
                button.Click += (_, _) =>
                {
                    Close();
                    try { action(); }
                    catch (Exception ex) { RotatingLogger.WriteException("Start shortcut action failed", ex); MessageBox.Show(ex.Message, "Opsis"); }
                };
                StyleShortcut(button);
                button.Width = 154;
                button.AutoSize = false;
                button.Height = 36;
                if (role != null && !SystemInformation.HighContrast)
                {
                    var picture = EraShellIconArt.Render("Opsis",role,Math.Clamp(20*DeviceDpi/96,16,64),20);
                    if (picture != null)
                    {
                        _shortcutArt.Add(picture);button.Image=picture;
                        button.ImageAlign=ContentAlignment.MiddleLeft;button.TextImageRelation=TextImageRelation.ImageBeforeText;
                    }
                }
                actions.Controls.Add(button);
            }
            _pinnedOnly.Text = MainWindow.StudioText("Pinned only", "Μόνο καρφιτσωμένα");
            _pinnedOnly.CheckedChanged += (_, _) => { _startResultLimit = 75; Filter(); };
            shortcuts.Controls.Add(_pinnedOnly);
            _startFolder.AccessibleName = MainWindow.StudioText("Start menu folder", "Φάκελος μενού Έναρξη");
            _startFolder.Items.Add(MainWindow.StudioText("All folders", "Όλοι οι φάκελοι"));
            _startFolder.SelectedIndex = 0;
            _startFolder.SelectedIndexChanged += (_, _) => { _startResultLimit = 75; Filter(); };
            shortcuts.Controls.Add(_startFolder);
            _moreResults.Text = MainWindow.StudioText("Show more", "Περισσότερα");
            _moreResults.Click += (_, _) => { _startResultLimit = Math.Min(MaximumStartResults, _startResultLimit + 75); Filter(); };
            StyleShortcut(_moreResults);
            shortcuts.Controls.Add(_moreResults);
            _pin.Text = MainWindow.StudioText("Pin", "Καρφίτσωμα");
            _pin.Click += (_, _) => ToggleSelectedPin();
            StyleShortcut(_pin);
            shortcuts.Controls.Add(_pin);
            _pinUp.Text = MainWindow.StudioText("Pin up", "Πάνω");
            _pinDown.Text = MainWindow.StudioText("Pin down", "Κάτω");
            _pinUp.AccessibleName = MainWindow.StudioText("Move pinned shortcut up", "Μετακίνηση καρφιτσωμένου προς τα πάνω");
            _pinDown.AccessibleName = MainWindow.StudioText("Move pinned shortcut down", "Μετακίνηση καρφιτσωμένου προς τα κάτω");
            _pinUp.Click += (_, _) => MoveSelectedPin(-1);
            _pinDown.Click += (_, _) => MoveSelectedPin(1);
            StyleShortcut(_pinUp); StyleShortcut(_pinDown);
            shortcuts.Controls.Add(_pinUp); shortcuts.Controls.Add(_pinDown);
            _results.SelectedIndexChanged += (_, _) => UpdatePinButton();
            Add(MainWindow.StudioText("Windows Start", "Έναρξη Windows"), VirtualWorkspaces.OpenNativeStart);
            Add(MainWindow.StudioText("OPSIS Explorer", "Εξερεύνηση OPSIS"), () => { using var browser = new OpsisFileBrowser(); browser.ShowDialog(); }, "folder");
            Add(MainWindow.StudioText("Windows Explorer", "Εξερεύνηση Windows"), () => Process.Start("explorer.exe"), "computer");
            Add(MainWindow.StudioText("Opsis settings", "Ρυθμίσεις Opsis"), () => TrayApplicationContext.OpenPage?.Invoke("Settings"), "settings");
            Add(MainWindow.StudioText("Task View", "Προβολή εργασιών"), VirtualWorkspaces.OpenTaskView, "desktop");
            try
            {
                var power=new Label{AutoSize=true,Font=UiTheme.FontSubheading,Text=MainWindow.StudioText("Session and power","Συνεδρία και τροφοδοσία"),Margin=new Padding(3,12,3,4)};
                actions.Controls.Add(power);
                foreach (var action in StartStudioPreferences.Read().PowerActions)
                    Add(action, () => RunPowerAction(action));
            }
            catch (Exception ex) { RotatingLogger.Write("Start power settings: " + ex.Message); }
            // Keep search/results and pin controls in the primary column; the
            // action rail can scroll independently and is not another launcher.
            layout.ColumnCount = 2;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 184));
            layout.SetColumnSpan(_query, 2);
            layout.Controls.Add(actions, 1, 1);
            layout.SetRowSpan(actions, 2);
            layout.Controls.Add(shortcuts, 0, 2);
            void AdaptRail()
            {
                int rail = SpectrumShellStyle.RailWidth(layout.ClientSize.Width,DeviceDpi);
                layout.ColumnStyles[1].Width = rail;
                foreach (Button button in actions.Controls.OfType<Button>())
                {
                    button.Width = Math.Max(80, rail - SystemInformation.VerticalScrollBarWidth - actions.Padding.Horizontal - 12);
                    button.Height = Math.Max(36,36*DeviceDpi/96);
                    button.AutoEllipsis=true;
                }
            }
            layout.Resize += (_, _) => AdaptRail();
            DpiChanged+=(_,_)=>AdaptRail();
            AdaptRail();
        }
        Controls.Add(layout);
        if (startMenu)
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = spectrumStart?spectrum.Base:BackColor };
            header.Paint += (_, e) =>
            {
                int size = Math.Min(header.Height - 12, 48);
                if (size < 12) return;
                if(spectrumStart)OpsisStartButtonArt.Draw(e.Graphics,new Rectangle(14,(header.Height-size)/2,size,size),OpsisStartButtonArt.DefaultStyle);
                using var font = new Font("Segoe UI", 17, FontStyle.Bold);
                TextRenderer.DrawText(e.Graphics, Text, font, new Rectangle(size+25, 0, Math.Max(1, header.Width-size-40), header.Height),
                    ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                if(spectrumStart)SpectrumShellStyle.Ribbon(e.Graphics,new Rectangle(0,header.Height-3,header.Width,3),spectrum);
                else {using var rim=new Pen(SystemColors.WindowText);e.Graphics.DrawLine(rim,0,header.Height-1,header.Width,header.Height-1);}
            };
            Controls.Add(header);
        }
        // Quick Look from the launcher: F3/Space shows file contents without executing a handler.
        // Files with reparse points or larger than 64 MiB are not previewed.
        int nextRow = layout.RowCount;
        layout.RowCount++;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var preview = new Button
        {
            Text = MainWindow.StudioText("Preview selected file (F3)", "Προεπισκόπηση αρχείου (F3)"),
            Dock = DockStyle.Fill, Height = 32, AccessibleName = "Preview selected file"
        };
        StyleShortcut(preview);
        preview.Click += (_, _) => PreviewSelection();
        var launcherTools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        launcherTools.Controls.Add(preview);
        var conflicts = new Button
        {
            Text = MainWindow.StudioText("Shortcut conflicts", "Συγκρούσεις συντομεύσεων"),
            AutoSize = true
        };
        StyleShortcut(conflicts);
        conflicts.Click += (_, _) =>
        {
            _ownedDialog = true;
            try { HotkeyDiagnosticDialog.Open(this); }
            finally { _ownedDialog = false; }
        };
        launcherTools.Controls.Add(conflicts);
        layout.Controls.Add(launcherTools, 0, nextRow);
        _query.TextChanged += (_, _) => { _startResultLimit = 75; Filter(); };
        _results.DoubleClick += (_, _) => LaunchSelection();
        KeyDown += (_, e) =>
        {
            switch (e.KeyCode)
            {
                case Keys.Escape:
                    if (_startMenu && _query.Text.Length > 0) { _query.Clear(); _query.Focus(); }
                    else Close();
                    break;
                case Keys.Enter when _query.Focused || _results.Focused: LaunchSelection(); break;
                case Keys.F3: PreviewSelection(); break;
                case Keys.Home when e.Control && _results.Items.Count > 0: SelectResultAt(0); break;
                case Keys.End when e.Control && _results.Items.Count > 0: SelectResultAt(_results.Items.Count - 1); break;
                case Keys.Up when _query.Focused && _results.Items.Count > 0: MoveSelection(-1); break;
                case Keys.Down when _query.Focused && _results.Items.Count > 0: MoveSelection(1); break;
                default: return;
            }
            e.SuppressKeyPress = true;
        };
        Shown += async (_, _) =>
        {
            _query.Focus();
            var token = _closing.Token;
            try
            {
                var entries = await Task.Run(() => ReadEntries(token, startMenu), token);
                if (token.IsCancellationRequested || IsDisposed) return;
                _index = entries;
                if (_startMenu)
                {
                    _startFolder.BeginUpdate();
                    try
                    {
                        while (_startFolder.Items.Count > 1) _startFolder.Items.RemoveAt(_startFolder.Items.Count - 1);
                        _startFolder.Items.AddRange(entries.Where(x => x.Group.Length > 0).Select(x => x.Group)
                            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).Cast<object>().ToArray());
                        _startFolder.SelectedIndex = 0;
                    }
                    finally { _startFolder.EndUpdate(); }
                }
                Filter();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!IsDisposed && !Disposing) _query.PlaceholderText = ex.Message; }
        };
        // Dispose also covers a failed Show, which need not raise FormClosed.
        Disposed += (_, _) =>
        {
            if (_closingDisposed) return;
            _closingDisposed = true;
            _closing.Cancel(); _closing.Dispose();
            foreach(var picture in _shortcutArt) picture.Dispose();
            _shortcutArt.Clear();
        };
    }

    private void ResizeResultColumns()
    {
        if (_results.Columns.Count < 2) return;
        int available = Math.Max(100, _results.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4);
        int group = Math.Min(180 * DeviceDpi / 96, available / 3);
        _results.Columns[0].Width = available - group;
        _results.Columns[1].Width = group;
        if (_results.View == View.Tile)
            _results.TileSize = new Size(Math.Max(120, Math.Min(230 * DeviceDpi / 96, available)), 64 * DeviceDpi / 96);
        else if (_results.View == View.List)
            _results.Columns[0].Width = Math.Min(240 * DeviceDpi / 96, available);
    }

    private void MoveSelection(int direction)
    {
        if (_results.Items.Count == 0) return;
        int selected = _results.SelectedIndices.Count > 0 ? _results.SelectedIndices[0] : -1;
        int next = Math.Clamp(selected + direction, 0, _results.Items.Count - 1);
        SelectResultAt(next);
    }

    private void SelectResultAt(int index)
    {
        if (index < 0 || index >= _results.Items.Count) return;
        _results.Items[index].Selected = true;
        _results.Items[index].Focused = true;
        _results.EnsureVisible(index);
    }

    private void StyleShortcut(Button button)
    {
        if (!_signature && !_startMenu || SystemInformation.HighContrast) return;
        if(_startMenu){SpectrumShellStyle.ApplyButton(button,SpectrumShellStyle.Current,false);return;}
        button.FlatStyle = FlatStyle.Flat;
        button.UseVisualStyleBackColor = false;
        button.BackColor = UiTheme.Surface;
        button.ForeColor = UiTheme.TextPrimary;
        button.FlatAppearance.BorderColor = UiTheme.Border;
        button.FlatAppearance.MouseOverBackColor = UiTheme.SurfaceHover;
    }

    internal static void RunPowerAction(string action)
    {
        if (!StartStudioPreferences.AvailablePowerActions.Contains(action)) return;
        if (action != "Lock" && MessageBox.Show("Save your work first. Continue with " + action + "?", "Opsis",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        try
        {
            if (action == "Lock") { LockWorkStation(); return; }
            var args = action switch { "Sign out" => "/l", "Restart" => "/r /t 0", "Shut down" => "/s /t 0", _ => throw new InvalidOperationException() };
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), args) { UseShellExecute = false, CreateNoWindow = true });
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Opsis"); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool LockWorkStation();

    private static Entry[] ReadEntries(CancellationToken token, bool startMenu)
    {
        var entries = WinApi.EnumerateAppWindows().Select(window =>
        {
            var identity = TaskbarWindowPreview.Identity(window.Handle);
            return new Entry(window.Title, window.ExePath, window.Handle, WindowPid: identity.Pid, WindowThread: identity.Thread);
        }).Where(x => x.WindowPid != 0 && x.WindowThread != 0).ToList();
        StartStudioPreferences.Data preferences;
        try { preferences = StartStudioPreferences.Read(); }
        catch (Exception ex) { RotatingLogger.Write("Start preferences: " + ex.Message); preferences = new(); }
        var ranks = preferences.PinnedShortcuts.Select((path, index) => (path, index))
            .GroupBy(x => x.path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().index, StringComparer.OrdinalIgnoreCase);
        foreach (var shortcut in StartStudioPreferences.ScanShortcuts(token))
            entries.Add(new Entry(shortcut.Name, shortcut.Path, Group: shortcut.Group,
                PinRank: ranks.TryGetValue(shortcut.Path, out int rank) ? rank : int.MaxValue,
                ShowGroup: startMenu && preferences.GroupByFolder));
        foreach (var special in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
        {
            string root = Environment.GetFolderPath(special);
            if (!Directory.Exists(root)) continue;
            var options = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = false,
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
            try
            {
                foreach (var path in Directory.EnumerateFileSystemEntries(root, "*", options).Take(5000))
                {
                    token.ThrowIfCancellationRequested();
                    entries.Add(new Entry(Path.GetFileName(path), path));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return entries.DistinctBy(entry => entry.Window != IntPtr.Zero ? entry.Window.ToString() : entry.Target,
            StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private void Filter()
    {
        string query = _query.Text.Trim();
        var words = query.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        string? groupFilter = _startMenu && _startFolder.SelectedIndex > 0 ? _startFolder.SelectedItem as string : null;
        var matches = _index.Where(entry => (!_startMenu || !_pinnedOnly.Checked || entry.PinRank != int.MaxValue) &&
            (groupFilter == null || string.Equals(entry.Group, groupFilter, StringComparison.OrdinalIgnoreCase))).Select(entry =>
            {
                int sum = 0;
                foreach (string word in words)
                {
                    int folderScore = entry.Group.Length == 0 ? -100_000 : Score(entry.Group, word);
                    int score = Math.Max(Score(entry.Name, word), folderScore < 0 ? folderScore : Math.Max(1, folderScore - 25));
                    // A folder match is useful but ranks below an exact application match.
                    if (score < 0) return (entry, score: -1);
                    sum += score;
                }
                return (entry, score: sum);
            })
            .Where(pair => pair.score >= 0)
            .OrderByDescending(pair => pair.score).ThenBy(pair => pair.entry.PinRank).ThenByDescending(pair => pair.entry.Window != IntPtr.Zero)
            .ThenBy(pair => pair.entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take((_startMenu && !_pinnedOnly.Checked ? _startResultLimit : ResultLimit(_startMenu && _pinnedOnly.Checked)) + 1)
            .Select(pair => pair.entry).ToList();
        int limit = _startMenu && !_pinnedOnly.Checked ? _startResultLimit : ResultLimit(_startMenu && _pinnedOnly.Checked);
        bool hasMore = matches.Count > limit;
        if (hasMore) matches.RemoveAt(matches.Count - 1);
        _moreResults.Visible = _startMenu && !_pinnedOnly.Checked && hasMore && limit < MaximumStartResults;
        if (groupFilter == null && (!_startMenu || !_pinnedOnly.Checked) && query.Length > 0 && Path.IsPathFullyQualified(query) && !query.StartsWith(@"\") && (File.Exists(query) || Directory.Exists(query)))
            matches.Insert(0, new Entry(query, query));
        _results.BeginUpdate();
        try
        {
            var previous = SelectedEntry;
            _results.Items.Clear();
            foreach (var entry in matches)
            {
                string name = (entry.PinRank != int.MaxValue ? "★ " : "") + entry.Name;
                string group = entry.ShowGroup ? entry.Group : "";
                var item = new ListViewItem(_results.View == View.List && group.Length > 0 ? name + " · " + group : name)
                {
                    Tag = entry, ToolTipText = entry.Target
                };
                item.SubItems.Add(group);
                _results.Items.Add(item);
            }
            if (_results.Items.Count > 0)
            {
                int index = previous == null ? 0 : matches.FindIndex(x => x.Window == previous.Window &&
                    string.Equals(x.Target, previous.Target, StringComparison.OrdinalIgnoreCase));
                var item = _results.Items[Math.Max(0, index)];
                item.Selected = true;
                item.Focused = true;
                item.EnsureVisible();
            }
        }
        finally { _results.EndUpdate(); }
        if (_startMenu) UpdatePinButton();
    }

    internal static int ResultLimit(bool pinnedOnly) => pinnedOnly ? 250 : 75;

    private void UpdatePinButton()
    {
        if (!_startMenu || _pinUpdate || IsDisposed) return;
        var entry = SelectedEntry;
        _pin.Enabled = entry != null && entry.Window == IntPtr.Zero && entry.Group.Length > 0;
        bool ordered = _pin.Enabled && entry!.PinRank != int.MaxValue && _pinnedOnly.Checked && _startFolder.SelectedIndex <= 0 && string.IsNullOrWhiteSpace(_query.Text);
        _pinUp.Enabled = ordered && _index.Any(x => x.PinRank < entry!.PinRank);
        _pinDown.Enabled = ordered && _index.Any(x => x.PinRank != int.MaxValue && x.PinRank > entry!.PinRank);
        _pin.Text = entry != null && entry.PinRank != int.MaxValue
            ? MainWindow.StudioText("Unpin", "Ξεκαρφίτσωμα")
            : MainWindow.StudioText("Pin", "Καρφίτσωμα");
    }

    private void ToggleSelectedPin()
    {
        if (!_startMenu || _pinUpdate || SelectedEntry is not Entry entry ||
            entry.Window != IntPtr.Zero || entry.Group.Length == 0) return;
        _pinUpdate = true;
        try
        {
            StartStudioPreferences.SetPinned(entry.Target, entry.PinRank == int.MaxValue);
            RefreshPinRanks();
        }
        catch (Exception ex)
        {
            // An error must not close the Start popup while the user is interacting.
            _query.PlaceholderText = ex.Message;
            RotatingLogger.Write("Start pin: " + ex.Message);
        }
        finally { _pinUpdate = false; }
        Filter();
    }

    private void RefreshPinRanks()
    {
        var ranks = StartStudioPreferences.Read().PinnedShortcuts
            .Select((path, rank) => (path, rank))
            .GroupBy(x => x.path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().rank, StringComparer.OrdinalIgnoreCase);
        _index = _index.Select(x => x.Group.Length > 0
            ? x with { PinRank = ranks.TryGetValue(x.Target, out int rank) ? rank : int.MaxValue }
            : x).ToArray();
    }

    private void MoveSelectedPin(int direction)
    {
        if (!_startMenu || _pinUpdate || !_pinnedOnly.Checked || !string.IsNullOrWhiteSpace(_query.Text) ||
            SelectedEntry is not Entry entry || entry.PinRank == int.MaxValue) return;
        _pinUpdate = true;
        try
        {
            var visiblePins = _index.Where(x => x.PinRank != int.MaxValue).Select(x => x.Target).ToArray();
            StartStudioPreferences.MoveVisiblePinned(entry.Target, direction, visiblePins);
            RefreshPinRanks();
        }
        catch (Exception ex) { _query.PlaceholderText = ex.Message; RotatingLogger.Write("Start pin order: " + ex.Message); }
        finally { _pinUpdate = false; }
        Filter();
    }

    internal static int Score(string label, string term) => SearchLanguage.Score(label, term);

    internal static bool MatchesStartShortcut(string name, string group, string query) =>
        query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .All(word => SearchLanguage.Score(name, word) >= 0 || SearchLanguage.Score(group, word) >= 0);

    private void PreviewSelection()
    {
        if (SelectedEntry is not Entry item || item.Window != IntPtr.Zero) return;
        try
        {
            if (!Path.IsPathFullyQualified(item.Target) || !File.Exists(item.Target)) return;
            var file = new FileInfo(item.Target);
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length > 64L * 1024 * 1024) return;
            QuickLookPreview.Show(item.Target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
    }

    private void LaunchSelection()
    {
        if (SelectedEntry is not Entry selected) return;
        try
        {
            if (selected.Window != IntPtr.Zero)
            {
                if (!TaskbarWindowPreview.MatchesWindow(selected.Window, selected.WindowPid, selected.WindowThread))
                    throw new InvalidOperationException("Window is no longer available or its identity changed.");
                WinApi.BringToFront(selected.Window);
            }
            else if (selected.Group.Length > 0 && !StartStudioPreferences.CanLaunchShortcut(selected.Target))
                throw new InvalidOperationException("Start shortcut is no longer available or is linked.");
            else if (SafeLaunch.Reject(selected.Target) is { } reason)
                throw new InvalidOperationException(reason);
            else Process.Start(new ProcessStartInfo(selected.Target) { UseShellExecute = true });
            Close();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            if (_startMenu)
            {
                // A modal dialog would deactivate and close this transient popup.
                _query.PlaceholderText = ex.Message;
                RotatingLogger.Write("Start launch: " + ex.Message);
                return;
            }
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
