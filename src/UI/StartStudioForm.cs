using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>
/// P1 Start Studio: searchable, optional launcher for Start Menu shortcuts.
/// It does not replace or inject code into the Windows Start menu.
/// </summary>
public sealed class StartStudioForm : EraChromeWindow
{
    private readonly System.Threading.CancellationTokenSource _scanCancellation = new();
    private bool _scanning;
    private readonly TextBox _search = new() { Dock = DockStyle.Top, PlaceholderText = "Search installed shortcuts / Αναζήτηση εφαρμογών…" };
    private readonly ListView _results = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false };
    private readonly Label _info = new() { Dock = DockStyle.Bottom, Height = 30, TextAlign = System.Drawing.ContentAlignment.MiddleLeft };
    private List<StartStudioPreferences.Shortcut> _entries = new();
    private HashSet<string> _pinned = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _pinOrder = new();
    private readonly CheckBox _pinnedOnly = new() { Text = "Pinned only / Μόνο καρφιτσωμένα", AutoSize = true, Margin = new Padding(7, 10, 10, 6) };
    private readonly Button _pinButton = new() { Text = "Pin / Unpin", Width = 120, Height = 30 };
    private readonly Button _pinPage = new() { Text = "Pin page / Καρφίτσωμα σελίδας", AutoSize = true, AccessibleName = "Pin current results page", Enabled=false };
    private readonly Button _unpinPage = new() { Text = "Unpin page / Ξεκαρφίτσωμα", AutoSize = true, AccessibleName = "Unpin current results page", Enabled=false };
    private readonly Button _refreshButton = new() { Text = "Refresh / Ανανέωση", Width = 160, Height = 30 };
    private readonly FlowLayoutPanel _toolbar = new() { Dock = DockStyle.Top, Height = 90, WrapContents = true };
    private readonly ComboBox _layoutStyle = new() { Width = 112, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox _groupByFolder = new() { Text = "Group / Ομάδες", Width = 140, AutoSize = false, Height = 30 };
    private readonly ComboBox _startStyle = new() { Width = 155, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _startPreview = new() { Width = 46, Height = 40, Text = "", AccessibleName = "Selected Opsis Start button preview" };
    private readonly System.Drawing.Icon? _startIcon = GetOpsisIcon();
    private bool _loadingPresentation;
    private const int PageSize = 150;
    private int _page;
    private bool _loadingGroups;
    private sealed record GroupChoice(string? Key, string Caption) { public override string ToString()=>Caption; }
    private readonly ComboBox _groupFilter = new() { Width = 180, DropDownStyle=ComboBoxStyle.DropDownList, AccessibleName="Application group / Ομάδα εφαρμογών" };
    private readonly Button _previous = new() { Text="← Page", AutoSize=true, AccessibleName="Previous results page", Enabled=false };
    private readonly Button _next = new() { Text="Page →", AutoSize=true, AccessibleName="Next results page", Enabled=false };

    public StartStudioForm()
    {
        Text = "Opsis — Start Studio";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new System.Drawing.Size(560, 380);
        Size = new System.Drawing.Size(760, 560);
        _results.Columns.Add("Application / Εφαρμογή", 360);
        _results.Columns.Add("Group / Ομάδα", 310);
        Controls.Add(_results);
        Controls.Add(_search);
        _toolbar.Controls.Add(_pinnedOnly);
        _toolbar.Controls.Add(_pinButton);
        _toolbar.Controls.Add(_pinPage); _toolbar.Controls.Add(_unpinPage);
        _pinPage.Click += (_, _) => ChangePagePins(true);
        _unpinPage.Click += (_, _) => ChangePagePins(false);
        var pinUp = new Button { Text = "↑ Pin", AutoSize = true, AccessibleName = "Move pinned application earlier" };
        var pinDown = new Button { Text = "↓ Pin", AutoSize = true, AccessibleName = "Move pinned application later" };
        pinUp.Click += (_, _) => MoveSelectedPin(-1);
        pinDown.Click += (_, _) => MoveSelectedPin(1);
        _toolbar.Controls.Add(pinUp); _toolbar.Controls.Add(pinDown);
        var organizePins=new Button { Text="Organize pins / Οργάνωση", AutoSize=true };
        organizePins.Click+=(_,_)=>OrganizePins();_toolbar.Controls.Add(organizePins);
        _toolbar.Controls.Add(_refreshButton);
        _groupFilter.Items.Add(new GroupChoice(null,"All groups / Όλες οι ομάδες"));
        _groupFilter.SelectedIndex=0;
        _toolbar.Controls.Add(_groupFilter);
        _toolbar.Controls.Add(_previous); _toolbar.Controls.Add(_next);
        _groupFilter.SelectedIndexChanged+=(_,_)=>{if(!_loadingGroups){_page=0;RefreshResults();}};
        _previous.Click+=(_,_)=>{if(_page>0){_page--;RefreshResults();}};
        _next.Click+=(_,_)=>{_page++;RefreshResults();};
        _layoutStyle.Items.AddRange(new object[] { "List", "Tiles", "Compact" });
        _toolbar.Controls.Add(_layoutStyle);
        _toolbar.Controls.Add(_groupByFolder);
        _startStyle.Items.AddRange(OpsisStartButtonArt.Styles);
        _toolbar.Controls.Add(new Label { Text = "Start Button", AutoSize = true, Margin = new Padding(8, 11, 3, 0) });
        _toolbar.Controls.Add(_startStyle);
        _startPreview.FlatStyle = FlatStyle.Flat;
        _startPreview.Paint += (_, e) => OpsisStartButtonArt.PaintButton(_startPreview, e,
            _startStyle.SelectedItem as string ?? OpsisStartButtonArt.DefaultStyle, _startIcon);
        _startPreview.Click += (_, _) => MessageBox.Show(this,
            "This button design applies to the Opsis Replacement Taskbar. Native Windows Start stays unchanged.",
            "Opsis Start Button", MessageBoxButtons.OK, MessageBoxIcon.Information);
        _toolbar.Controls.Add(_startPreview);
        var gallery = new Button { Text = "Design gallery / Συλλογή", AutoSize = true, Height = 36 };
        gallery.Click += (_, _) => ShowStartDesignGallery();
        _toolbar.Controls.Add(gallery);
        var nativeStart = new Button { Text = "Windows Start / Έναρξη Windows", AutoSize = true, Height = 30 };
        nativeStart.Click += (_, _) => { using var dialog = new NativeStartSettingsForm(); dialog.ShowDialog(this); };
        _toolbar.Controls.Add(nativeStart);
        var shellPicker = new Button { Text="Shell Picker / Επιλογή Shell", AutoSize=true };
        shellPicker.Click += (_,_) => { try { if(ShellPickerForm.Open(this)) Close(); } catch(Exception ex) { MessageBox.Show(this,ex.Message,"Shell Picker"); } };
        _toolbar.Controls.Add(shellPicker);
        var companionStyle = new ComboBox { Width = 125, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "OPSIS Start experience / Εμφάνιση Έναρξης OPSIS" };
        companionStyle.Items.AddRange(StartStudioPreferences.CompanionMenuStyles.Cast<object>().ToArray());
        try { companionStyle.SelectedItem = StartStudioPreferences.Read().CompanionMenuStyle; }
        catch (Exception ex) { RotatingLogger.Write("Start experience: " + ex.Message); }
        var saveCompanion = new Button { AutoSize = true, Text = "Apply menu / Εφαρμογή μενού" };
        saveCompanion.Click += (_, _) =>
        {
            if (companionStyle.SelectedItem is not string style) return;
            try
            {
                StartStudioPreferences.SetCompanionMenuStyle(style);
                EraChromeWindow.RefreshSavedChrome();
                MotionDesk.Widgets.DesktopLauncher.CloseStart();
                _info.Text = "OPSIS menu saved / Αποθηκεύτηκε: " + style;
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
        };
        _toolbar.Controls.Add(new Label { Text = "OPSIS menu", AutoSize = true, Margin = new Padding(8, 11, 3, 0) });
        _toolbar.Controls.Add(companionStyle); _toolbar.Controls.Add(saveCompanion);
        var chromeStyle = new ComboBox { Width = 136, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Window frame style / Εμφάνιση παραθύρων" };
        chromeStyle.Items.AddRange(StartStudioPreferences.WindowChromeStyles.Cast<object>().ToArray());
        try { chromeStyle.SelectedItem = StartStudioPreferences.Read().WindowChromeStyle; }
        catch (Exception ex) { RotatingLogger.Write("Window frame choice: " + ex.Message); }
        var saveChrome = new Button { AutoSize = true, Text = "Apply windows / Εφαρμογή παραθύρων" };
        saveChrome.Click += (_,_) =>
        {
            if (chromeStyle.SelectedItem is not string style) return;
            try
            {
                StartStudioPreferences.SetWindowChromeStyle(style);
                EraChromeWindow.RefreshSavedChrome();
                _info.Text = "Window appearance saved / Αποθηκεύτηκε: " + style;
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
        };
        _toolbar.Controls.Add(new Label { Text = "Window chrome", AutoSize = true, Margin = new Padding(8,11,3,0) });
        _toolbar.Controls.Add(chromeStyle); _toolbar.Controls.Add(saveChrome);
        var invocation = new Button { Text = "Start invocation / Κλήση Έναρξης", AutoSize = true, Height = 30 };
        invocation.Click += (_, _) =>
        {
            using var dialog = new AppDialog { Text = "Opsis Start invocation", StartPosition = FormStartPosition.CenterParent,
                ClientSize = new System.Drawing.Size(490, 250), MinimumSize = new System.Drawing.Size(420, 230) };
            var status = new Label { Dock = DockStyle.Fill, Padding = new Padding(12), Text =
                "Registered shortcut / Καταχωρισμένη συντόμευση: " + MotionDesk.Widgets.ReplacementTaskbar.StartShortcutStatus +
                Environment.NewLine + Environment.NewLine +
                "Opsis Start is opened only through an admitted, visible Opsis taskbar. Otherwise Windows Start opens. Native Win-key takeover is not supported." +
                Environment.NewLine + "Η Έναρξη Opsis ανοίγει μόνο μέσω επιτρεπόμενης ορατής γραμμής Opsis. Διαφορετικά ανοίγει η Έναρξη Windows." };
            Screen? target = null;
            var launch = new Button { Dock = DockStyle.Bottom, Height = 40, Text = "Open Start on this screen / Άνοιγμα Έναρξης στην οθόνη" };
            launch.Click += (_, _) =>
            {
                target = Screen.FromControl(dialog);
                dialog.DialogResult = DialogResult.OK;
            };
            var close = new Button { Dock = DockStyle.Bottom, Height = 34, Text = "Close / Κλείσιμο", DialogResult = DialogResult.Cancel };
            dialog.Controls.Add(status); dialog.Controls.Add(launch); dialog.Controls.Add(close); dialog.CancelButton = close;
            if (dialog.ShowDialog(this) == DialogResult.OK && target != null)
                MotionDesk.Widgets.ReplacementTaskbar.OpenStartForScreen(target);
        };
        _toolbar.Controls.Add(invocation);
        var power = new Button { Text = "Power menu / Τροφοδοσία", AutoSize = true, Height = 30 };
        power.Click += (_, _) =>
        {
            try
            {
                using var dialog = new Form { Text = "Opsis Start power menu", StartPosition = FormStartPosition.CenterParent,
                    ClientSize = new System.Drawing.Size(320, 250) };
                var list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true };
                var selected = StartStudioPreferences.Read().PowerActions;
                foreach (var action in StartStudioPreferences.AvailablePowerActions)
                    list.Items.Add(action, selected.Contains(action));
                var save = new Button { Text = "Save / Αποθήκευση", Dock = DockStyle.Bottom, Height = 36, DialogResult = DialogResult.OK };
                dialog.Controls.Add(list); dialog.Controls.Add(save); dialog.AcceptButton = save;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    StartStudioPreferences.SetPowerActions(list.CheckedItems.Cast<string>().ToArray());
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
        };
        _toolbar.Controls.Add(power);
        _toolbar.Height = 120;
        _toolbar.AutoScroll = true;
        Controls.Add(_toolbar);
        Controls.Add(_info);
        LoadSavedPresentation();
        _pinnedOnly.CheckedChanged += (_, _) => { _page=0; RefreshResults(); };
        _pinButton.Click += (_, _) => TogglePinned();
        _refreshButton.Click += async (_, _) => await LoadShortcutsAsync();
        // the saved layout and emblem are shown at once (a cheap local read): the pickers must not show defaults until the shortcut scan ends,
        // and a form that is reopened shows what was saved. Set BEFORE the change handlers are attached, so nothing is written back.
        try
        {
            var saved = StartStudioPreferences.Read();
            _layoutStyle.SelectedItem = saved.DisplayStyle;
            _groupByFolder.Checked = saved.GroupByFolder;
            _startStyle.SelectedItem = saved.StartButtonStyle;
        }
        catch (Exception ex) { RotatingLogger.Write("Start Studio saved presentation: " + ex.Message); }
        _startStyle.SelectedIndexChanged += (_, _) => ChangeStartButton();
        _layoutStyle.SelectedIndexChanged += (_, _) => ChangePresentation();
        _groupByFolder.CheckedChanged += (_, _) => ChangePresentation();
        _search.TextChanged += (_, _) => { _page=0; RefreshResults(); };
        _results.DoubleClick += (_, _) => OpenSelected();
        _results.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { OpenSelected(); e.SuppressKeyPress = true; }
        };
        _search.KeyDown += (_, e) =>
        {
            if (e.KeyCode is not (Keys.Down or Keys.Enter) || _scanning || _results.Items.Count == 0) return;
            if (_results.SelectedItems.Count == 0)
            {
                _results.Items[0].Selected = true;
                _results.Items[0].Focused = true;
                _results.Items[0].EnsureVisible();
            }
            if (e.KeyCode == Keys.Enter && _search.Text.Trim().Length > 0) OpenSelected();
            else _results.Focus();
            e.SuppressKeyPress = true;
        };
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                if (_search.Text.Length > 0) { _search.Clear(); _search.Focus(); }
                else Close();
                e.SuppressKeyPress = true;
            }
        };
        UseSavedEraChrome();
        Shown += async (_, _) => { _search.Focus(); await LoadShortcutsAsync(); };
        Disposed += (_, _) => { _scanCancellation.Cancel(); _scanCancellation.Dispose(); _startIcon?.Dispose(); };
    }

    private async System.Threading.Tasks.Task LoadShortcutsAsync()
    {
        if (_scanning || IsDisposed) return;
        _scanning = true;
        _refreshButton.Enabled = _pinButton.Enabled = _pinPage.Enabled = _unpinPage.Enabled = false;
        var token = _scanCancellation.Token;
        try
        {
            var items = await System.Threading.Tasks.Task.Run(() => StartStudioPreferences.ScanShortcuts(token), token);
            if (token.IsCancellationRequested || IsDisposed || Disposing) return;
            _entries = items.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            var oldGroup=(_groupFilter.SelectedItem as GroupChoice)?.Key;
            _loadingGroups=true;
            try
            {
                _groupFilter.Items.Clear();
                _groupFilter.Items.Add(new GroupChoice(null,"All groups / Όλες οι ομάδες"));
                foreach(var group in _entries.Select(x=>x.Group).Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(x=>x,StringComparer.CurrentCultureIgnoreCase))
                    _groupFilter.Items.Add(new GroupChoice(group,string.IsNullOrWhiteSpace(group)?"Ungrouped / Χωρίς ομάδα":group));
                _groupFilter.SelectedIndex=Math.Max(0,Array.FindIndex(_groupFilter.Items.Cast<GroupChoice>().ToArray(),x=>string.Equals(x.Key,oldGroup,StringComparison.CurrentCultureIgnoreCase)));
            }
            finally{_loadingGroups=false;_page=0;}
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing) _info.Text = ex.Message;
            return;
        }
        finally
        {
            _scanning = false;
            if (!IsDisposed && !Disposing)
            {
                _refreshButton.Enabled = _pinButton.Enabled = true;
                UpdatePagePinActions();
            }
        }
        RefreshResults();
    }

    // Presentation is local, bounded settings I/O; it must not wait on Start Menu scanning.
    private void LoadSavedPresentation()
    {
        try
        {
            var preferences = StartStudioPreferences.Read();
            _pinOrder = preferences.PinnedShortcuts.ToList();
            _pinned = _pinOrder.ToHashSet(StringComparer.OrdinalIgnoreCase);
            _loadingPresentation = true;
            try
            {
                _layoutStyle.SelectedItem = preferences.DisplayStyle;
                _groupByFolder.Checked = preferences.GroupByFolder;
                _startStyle.SelectedItem = preferences.StartButtonStyle;
            }
            finally { _loadingPresentation = false; }
        }
        catch (Exception ex)
        {
            // Fail visibly without blocking constructor or replacing unreadable settings.
            _info.Text = "Start Studio saved shortcuts: " + ex.Message;
            _pinOrder.Clear(); _pinned.Clear();
            _layoutStyle.SelectedItem = "List";
            _groupByFolder.Checked = true;
            _startStyle.SelectedItem = "Opsis Glass";
        }
        ApplyPresentation();
        RefreshResults();
    }

    private static System.Drawing.Icon? GetOpsisIcon()
    {
        try { return System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
        catch { return null; }
    }

    private void ShowStartDesignGallery()
    {
        using var dialog = new AppDialog { Text = "Start button designs / Σχέδια Έναρξης",
            StartPosition = FormStartPosition.CenterParent, ClientSize = new System.Drawing.Size(660, 580),
            MinimumSize = new System.Drawing.Size(460, 420), BackColor = UiTheme.PageBackground, ForeColor = UiTheme.TextPrimary };
        var grid = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(12), WrapContents = true };
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 135, BackColor = UiTheme.Surface };
        var label = new Label { Dock = DockStyle.Top, Height = 27, AutoEllipsis = true, TextAlign = System.Drawing.ContentAlignment.MiddleCenter };
        var canvas = new Panel { Dock = DockStyle.Fill, AccessibleName = "Start button preview / Προεπισκόπηση κουμπιού Έναρξης" };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.RightToLeft };
        var confirm = new Button { AutoSize = true, Text = "Apply / Εφαρμογή", DialogResult = DialogResult.OK };
        var cancel = new Button { AutoSize = true, Text = "Cancel / Ακύρωση", DialogResult = DialogResult.Cancel };
        actions.Controls.AddRange([cancel, confirm]);
        string selected = _startStyle.SelectedItem as string ?? OpsisStartButtonArt.DefaultStyle;
        void SelectDesign(string style)
        {
            selected = style;
            label.Text = style + " — Opsis taskbar only / Μόνο γραμμή Opsis";
            foreach (Button b in grid.Controls.OfType<Button>())
            {
                bool active = Equals(b.Tag, style);
                b.FlatAppearance.BorderSize = active ? 3 : 1;
                b.FlatAppearance.BorderColor = active
                    ? (SystemInformation.HighContrast ? SystemColors.Highlight : UiTheme.TextPrimary)
                    : UiTheme.Surface;
                b.AccessibleName = (string)b.Tag! + (active ? " · Selected / Επιλεγμένο" : "");
                b.Invalidate();
            }
            canvas.Invalidate();
        }
        canvas.SizeChanged += (_, _) => canvas.Invalidate();
        canvas.Paint += (_, e) =>
        {
            int half = canvas.ClientSize.Width / 2;
            if (half < 60 || canvas.ClientSize.Height < 20) return;
            int side = Math.Max(1, Math.Min(Math.Min(half - 12, canvas.ClientSize.Height - 8), (int)Math.Round(56 * canvas.DeviceDpi / 96.0)));
            using var dark = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(25, 30, 43));
            using var light = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(238, 241, 247));
            e.Graphics.FillRectangle(dark, 0, 0, half, canvas.ClientSize.Height);
            e.Graphics.FillRectangle(light, half, 0, canvas.ClientSize.Width - half, canvas.ClientSize.Height);
            OpsisStartButtonArt.Draw(e.Graphics, new System.Drawing.Rectangle((half-side)/2,4,side,side), selected, _startIcon);
            OpsisStartButtonArt.Draw(e.Graphics, new System.Drawing.Rectangle(half+(half-side)/2,4,side,side), selected, _startIcon);
        };
        foreach (var style in OpsisStartButtonArt.Styles)
        {
            var tile = new Button { Size = new System.Drawing.Size(126, 104), FlatStyle = FlatStyle.Flat,
                Margin = new Padding(5), AccessibleName = style, Text = "", Tag = style,
                BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary };
            tile.Paint += (_, e) =>
            {
                int captionHeight = Math.Max(30, (int)Math.Round(30 * tile.DeviceDpi / 96.0));
                int side = Math.Max(1, Math.Min(tile.ClientSize.Width - 12, tile.ClientSize.Height - captionHeight - 8));
                OpsisStartButtonArt.Draw(e.Graphics, new System.Drawing.Rectangle((tile.ClientSize.Width-side)/2, 4, side, side), style, _startIcon);
                TextRenderer.DrawText(e.Graphics, Equals(tile.Tag, selected) ? "✓ " + style : style, tile.Font,
                    new System.Drawing.Rectangle(2, tile.ClientSize.Height-captionHeight, Math.Max(1,tile.ClientSize.Width-4), captionHeight), tile.ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
            tile.Click += (_, _) => SelectDesign(style);
            grid.Controls.Add(tile);
        }
        bottom.Controls.Add(canvas); bottom.Controls.Add(label); bottom.Controls.Add(actions);
        dialog.Controls.Add(grid); dialog.Controls.Add(bottom); dialog.CancelButton = cancel; dialog.AcceptButton = confirm;
        SelectDesign(selected);
        if (dialog.ShowDialog(this) == DialogResult.OK) _startStyle.SelectedItem = selected;
    }

    private void ChangeStartButton()
    {
        _startPreview.Invalidate();
        if (_loadingPresentation || _startStyle.SelectedItem is not string style) return;
        try
        {
            StartStudioPreferences.SetStartButton(style);
            MotionDesk.Widgets.ReplacementTaskbar.RefreshStartButtonArt();
            _info.Text = "Start button: " + style + " — Opsis taskbar only";
        }
        catch (Exception ex) { _info.Text = "Start button: " + ex.Message; }
    }

    private void ChangePresentation()
    {
        if (_layoutStyle.SelectedItem is not string style || _loadingPresentation) return;
        try { StartStudioPreferences.SetDisplay(style, _groupByFolder.Checked); }
        catch (Exception ex) { _info.Text = "Start Studio: " + ex.Message; }
        ApplyPresentation();
        RefreshResults();
    }

    private void ApplyPresentation()
    {
        _results.BeginUpdate();
        try
        {
            var style = _layoutStyle.SelectedItem?.ToString() ?? "List";
            _results.View = style switch
            {
                "Tiles" => View.Tile,
                "Compact" => View.SmallIcon,
                _ => View.Details
            };
            _results.TileSize = new System.Drawing.Size(210, 66);
            _results.ShowGroups = _groupByFolder.Checked;
            if (style == "Compact") _results.Alignment = ListViewAlignment.Left;
        }
        finally { _results.EndUpdate(); }
    }

    private void TogglePinned()
    {
        if (_results.SelectedItems.Count != 1 || _results.SelectedItems[0].Tag is not string selected) return;
        if (!_entries.Any(x => string.Equals(x.Path, selected, StringComparison.OrdinalIgnoreCase))) return;
        try
        {
            var next = !_pinned.Contains(selected);
            StartStudioPreferences.SetPinned(selected, next);
            _pinOrder = StartStudioPreferences.Read().PinnedShortcuts.ToList();
            _pinned = _pinOrder.ToHashSet(StringComparer.OrdinalIgnoreCase);
            RefreshResults();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Start Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private string[] PagePaths() => _results.Items.Cast<ListViewItem>()
        .Select(item => item.Tag as string).OfType<string>().ToArray();

    private void UpdatePagePinActions()
    {
        var page = PagePaths();
        _pinPage.Enabled = !_scanning && page.Any(path => !_pinned.Contains(path));
        _unpinPage.Enabled = !_scanning && page.Any(_pinned.Contains);
    }

    private void ChangePagePins(bool pinned)
    {
        if (_scanning) return;
        var selected = PagePaths().Where(path => _pinned.Contains(path) != pinned).ToArray();
        if (selected.Length == 0) return;
        string message = pinned
            ? $"Pin {selected.Length} visible shortcuts? / Καρφίτσωμα {selected.Length} συντομεύσεων;"
            : $"Unpin {selected.Length} visible shortcuts? / Ξεκαρφίτσωμα {selected.Length} συντομεύσεων;";
        if (MessageBox.Show(this, message, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        if (_scanning || !selected.All(path => PagePaths().Contains(path, StringComparer.OrdinalIgnoreCase))) return;
        try
        {
            StartStudioPreferences.SetPinnedBatch(selected, pinned);
            _pinOrder = StartStudioPreferences.Read().PinnedShortcuts.ToList();
            _pinned = _pinOrder.ToHashSet(StringComparer.OrdinalIgnoreCase);
            RefreshResults();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void OrganizePins()
    {
        try
        {
            var expected=StartStudioPreferences.Read().PinnedShortcuts.ToArray();
            using var dialog=new Form { Text="Organize all pins / Οργάνωση καρφιτσωμένων", StartPosition=FormStartPosition.CenterParent, ClientSize=new System.Drawing.Size(620,430), MinimumSize=new System.Drawing.Size(480,350), BackColor=UiTheme.PageBackground, ForeColor=UiTheme.TextPrimary };
            var list=new ListBox { Dock=DockStyle.Fill, HorizontalScrollbar=true, DisplayMember="Label" };
            foreach(var path in expected)
            {
                var entry=_entries.FirstOrDefault(x=>string.Equals(x.Path,path,StringComparison.OrdinalIgnoreCase));
                list.Items.Add(new PinReviewRow(path,entry==null?Path.GetFileNameWithoutExtension(path)+" (not indexed / εκτός ευρετηρίου)":entry.Name+" — "+entry.Group));
            }
            var controls=new FlowLayoutPanel { Dock=DockStyle.Bottom, Height=75, AutoScroll=true };
            void Move(int offset)
            {
                int from=list.SelectedIndex,to=from+offset;
                if(from<0||to<0||to>=list.Items.Count)return;
                var item=list.Items[from];list.Items.RemoveAt(from);list.Items.Insert(to,item);list.SelectedIndex=to;
            }
            var up=new Button{Text="↑",AutoSize=true,AccessibleName="Move pin up"};up.Click+=(_,_)=>Move(-1);
            var down=new Button{Text="↓",AutoSize=true,AccessibleName="Move pin down"};down.Click+=(_,_)=>Move(1);
            var remove=new Button{Text="Remove pin / Αφαίρεση",AutoSize=true};remove.Click+=(_,_)=>{if(list.SelectedIndex>=0)list.Items.RemoveAt(list.SelectedIndex);};
            var save=new Button{Text="Save / Αποθήκευση",AutoSize=true,DialogResult=DialogResult.OK};
            var cancel=new Button{Text="Cancel / Ακύρωση",AutoSize=true,DialogResult=DialogResult.Cancel};
            controls.Controls.AddRange([up,down,remove,save,cancel]);dialog.Controls.Add(list);dialog.Controls.Add(controls);dialog.AcceptButton=save;dialog.CancelButton=cancel;
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            StartStudioPreferences.SaveReviewedPinOrder(expected,list.Items.Cast<PinReviewRow>().Select(x=>x.Path).ToArray());
            _pinOrder=StartStudioPreferences.Read().PinnedShortcuts.ToList();_pinned=_pinOrder.ToHashSet(StringComparer.OrdinalIgnoreCase);RefreshResults();
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
    private sealed record PinReviewRow(string Path,string Label);

    private void MoveSelectedPin(int direction)
    {
        if (_results.SelectedItems.Count != 1 || _results.SelectedItems[0].Tag is not string path || !_pinned.Contains(path)) return;
        try
        {
            if (!StartStudioPreferences.MoveVisiblePinned(path, direction, _results.Items.Cast<ListViewItem>()
                .Select(x=>x.Tag as string).OfType<string>())) return;
            _pinOrder = StartStudioPreferences.Read().PinnedShortcuts.ToList();
            RefreshResults();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
    }

    private void RefreshResults()
    {
        var term = _search.Text.Trim();
        var selected = _results.SelectedItems.Count == 1 ? _results.SelectedItems[0].Tag as string : null;
        var matches=StartStudioPreferences.FilterShortcuts(_entries,_pinOrder,(_groupFilter.SelectedItem as GroupChoice)?.Key,_pinnedOnly.Checked,term);
        int pageCount=Math.Max(1,(matches.Length+PageSize-1)/PageSize);
        _page=Math.Clamp(_page,0,pageCount-1);
        _previous.Enabled=_page>0;_next.Enabled=_page+1<pageCount;
        _results.BeginUpdate();
        try
        {
            _results.Items.Clear();
            _results.Groups.Clear();
            var groups = new Dictionary<string, ListViewGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in matches.Skip(_page*PageSize).Take(PageSize))
            {
                var item = new ListViewItem((_pinned.Contains(entry.Path) ? "★ " : "") + entry.Name);
                item.SubItems.Add(entry.Group);
                item.Tag = entry.Path;
                if (_groupByFolder.Checked)
                {
                    string groupName = _pinned.Contains(entry.Path) ? "Pinned / Καρφιτσωμένα" : entry.Group;
                    if (!groups.TryGetValue(groupName, out var group))
                    {
                        group = new ListViewGroup(groupName);
                        groups.Add(groupName, group);
                        _results.Groups.Add(group);
                    }
                    item.Group = group;
                }
                _results.Items.Add(item);
                if (string.Equals(selected, entry.Path, StringComparison.OrdinalIgnoreCase)) { item.Selected = true; item.Focused = true; }
            }
            _info.Text = $"{matches.Length} matches / {_entries.Count} indexed · {_page+1}/{pageCount} — Enter to launch / Άνοιγμα";
        }
        finally { _results.EndUpdate(); }
        UpdatePagePinActions();
    }

    private void OpenSelected()
    {
        if (_results.SelectedItems.Count != 1 || _results.SelectedItems[0].Tag is not string path) return;
        // Only launch shortcuts found in the Start Menu scan, never paths supplied in search text.
        if (!_entries.Any(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase)) ||
            !StartStudioPreferences.CanLaunchShortcut(path)) return;
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            Close();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis — Start Studio", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
}
