using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>On-demand, OPSIS-owned local file browser. No Explorer replacement,
/// shell hooks, background indexing, file association changes or registry writes.
/// The existing ExplorerSessionStore remains the owner of saved folder sessions.</summary>
internal sealed class OpsisFileBrowser : EraChromeWindow
{
    private const int EntryLimit = 2500, HistoryLimit = 64;
    private sealed record Entry(string Path, string Name, bool Folder, bool Linked, bool Hidden, long? Bytes, DateTime Modified);
    private sealed record Listing(string Path, Entry[] Rows, bool Truncated);
    private readonly List<string> _history = new();
    private int _position = -1;
    private Listing? _listing;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _busy, _closed, _descending;
    private int _sort;
    private string _era = "Opsis";
    private readonly TextBox _address = new() { Dock = DockStyle.Fill, AccessibleName = "Folder path / Διαδρομή" };
    private readonly TextBox _search = new() { Dock = DockStyle.Fill, PlaceholderText = "Filter this folder / Φίλτρο φακέλου", AccessibleName = "Filter visible files" };
    private readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
        HideSelection = false, MultiSelect = false, ShowItemToolTips = true };
    private readonly ListBox _places = new() { Dock = DockStyle.Fill, IntegralHeight = false, AccessibleName = "Places / Τοποθεσίες" };
    private readonly Label _detail = new() { Dock = DockStyle.Fill, AutoEllipsis = true, Padding = new Padding(12) };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 32, Padding = new Padding(10,6,6,2), AutoEllipsis = true };
    private readonly FlowLayoutPanel _toolbar = new() { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
    private readonly ImageList _icons = new() { ColorDepth = ColorDepth.Depth32Bit };
    private readonly List<(Button Button, string Role)> _artButtons = new();
    private readonly List<Bitmap> _iconArtwork = new();
    private readonly ComboBox _profile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 108, AccessibleName = "Explorer visual profile" };
    private readonly Button _back, _forward, _up, _refresh, _go, _open, _native;
    private readonly CheckBox _hidden = new() { AutoSize = true, Text = "Hidden / Κρυφά" };
    private readonly ComboBox _view = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 116, AccessibleName = "File view" };
    private sealed record Place(string Name, string Path) { public override string ToString() => Name; }

    internal OpsisFileBrowser()
    {
        Text = "OPSIS Explorer";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1080, 670); MinimumSize = new Size(680, 440);
        AutoScaleMode = AutoScaleMode.Dpi; Font = UiTheme.FontBody;
        Icon = AppWindowIcon.Value;
        try { _era = StartStudioPreferences.Read().CompanionMenuStyle; }
        catch (Exception ex) { RotatingLogger.Write("Explorer profile: " + ex.Message); }
        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _back = Command("Back / Πίσω", "back", async () => await Travel(-1));
        _forward = Command("Forward / Εμπρός", "forward", async () => await Travel(1));
        _up = Command("Up / Πάνω", "up", async () => { if (_listing != null && Directory.GetParent(_listing.Path) is DirectoryInfo parent) await Navigate(parent.FullName); });
        _refresh = Command("Refresh / Ανανέωση", "refresh", async () => { if (_listing != null) await Navigate(_listing.Path, false); });
        _open = Command("Open / Reveal", "folder-open", OpenSelected);
        _native = Command("Windows Explorer", "computer", OpenNative);
        Command("Saved folders / Συνεδρίες", "recent", ChooseSessionFolder);
        _profile.Items.AddRange(StartStudioPreferences.CompanionMenuStyles.Concat(new[]{"11","Opsis Aero"}).Cast<object>().ToArray());
        _profile.SelectedItem = _era;
        _profile.SelectedIndexChanged += (_,_) => { if (_profile.SelectedItem is string style) { _era = style; ApplyAppearance(); } };
        _view.Items.AddRange(new object[] {"Details","List","Icons"});
        _view.SelectedIndex = 0;
        _view.SelectedIndexChanged += (_,_) => _list.View = _view.SelectedIndex switch {1 => View.List, 2 => View.LargeIcon, _ => View.Details};
        _toolbar.Controls.Add(_profile); _toolbar.Controls.Add(_view); _toolbar.Controls.Add(_hidden);
        _hidden.CheckedChanged += (_,_) => DisplayRows();
        header.Controls.Add(_toolbar,0,0);
        var addressRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
        addressRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); addressRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _go = new Button { AutoSize = true, Text = "Go / Μετάβαση", AccessibleName = "Navigate to folder" };
        _go.Click += async (_,_) => await Navigate(_address.Text);
        _address.KeyDown += async (_,e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await Navigate(_address.Text); } };
        addressRow.Controls.Add(_address,0,0); addressRow.Controls.Add(_go,1,0);
        header.Controls.Add(addressRow,0,1); header.Controls.Add(_search,0,2);
        _search.TextChanged += (_,_) => DisplayRows();
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Padding = new Padding(8,0,8,0) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,155));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,205));
        body.Controls.Add(_places,0,0); body.Controls.Add(_list,1,0); body.Controls.Add(_detail,2,0);
        body.Resize += (_,_) => { body.ColumnStyles[2].Width = body.ClientSize.Width < 850 ? 0 : 205; };
        _list.Columns.Add("Name / Όνομα",290); _list.Columns.Add("Type / Τύπος",108);
        _list.Columns.Add("Size / Μέγεθος",92); _list.Columns.Add("Modified / Τροποποίηση",148);
        _list.SmallImageList = _icons; _list.LargeImageList = _icons;
        _list.ColumnClick += (_,e) => { _descending = _sort == e.Column && !_descending; _sort = e.Column; DisplayRows(); };
        _list.SelectedIndexChanged += (_,_) => UpdateSelection();
        _list.DoubleClick += async (_,_) => await OpenSelected();
        _list.KeyDown += async (_,e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await OpenSelected(); } };
        AddPlace("Home / Αρχική",Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        AddPlace("Desktop / Επιφάνεια",Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        AddPlace("Documents / Έγγραφα",Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        AddPlace("Pictures / Εικόνες",Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        AddPlace("Music / Μουσική",Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
        _places.DoubleClick += async (_,_) => { if (_places.SelectedItem is Place p) await Navigate(p.Path); };
        _places.KeyDown += async (_,e) => { if (e.KeyCode == Keys.Enter && _places.SelectedItem is Place p) { e.SuppressKeyPress = true; await Navigate(p.Path); } };
        Controls.Add(body); Controls.Add(_status); Controls.Add(header);
        header.BringToFront(); _status.BringToFront();
        KeyPreview = true;
        KeyDown += async (_,e) =>
        {
            if (e.Alt && e.KeyCode == Keys.Left) { e.SuppressKeyPress = true; await Travel(-1); }
            else if (e.Alt && e.KeyCode == Keys.Right) { e.SuppressKeyPress = true; await Travel(1); }
            else if (e.Control && e.KeyCode == Keys.L) { e.SuppressKeyPress = true; _address.Focus(); _address.SelectAll(); }
            else if (e.Control && e.KeyCode == Keys.F) { e.SuppressKeyPress = true; _search.Focus(); }
            else if (e.KeyCode == Keys.F5 && _listing != null) { e.SuppressKeyPress = true; await Navigate(_listing.Path,false); }
        };
        ApplyAppearance(); EnableCommands();
        Shown += async (_,_) => await Navigate(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        FormClosed += (_,_) => { _closed = true; _lifetime.Cancel(); };
        Disposed += (_,_) =>
        {
            if (!_closed) { _closed = true; _lifetime.Cancel(); }
            _lifetime.Dispose(); _icons.Dispose();
            foreach (var art in _iconArtwork) art.Dispose();
            foreach (var item in _artButtons) item.Button.Image?.Dispose();
        };
    }

    private Button Command(string title, string role, Func<Task> action)
    {
        var b = new Button { Text = title, AutoSize = true, TextImageRelation = TextImageRelation.ImageBeforeText,
            Padding = new Padding(4), AccessibleName = title };
        b.Click += async (_,_) => { try { await action(); } catch (Exception ex) { if (!_closed) _status.Text = ex.Message; } };
        _toolbar.Controls.Add(b); _artButtons.Add((b,role)); return b;
    }
    private void AddPlace(string title, string path)
    {
        if (ExplorerSessionStore.IsLocalFolderSyntax(path)) _places.Items.Add(new Place(title,path));
    }
    private string ArtEra => _era is "Opsis" or "Opsis Aero" or "11" ? "10" : _era;
    private void ApplyAppearance()
    {
        bool high = SystemInformation.HighContrast;
        bool opsis = _era is "Opsis" or "11" or "Opsis Aero";
        var surface = high ? SystemColors.Window : _era=="Opsis Aero" ? Color.FromArgb(17,43,67) : opsis ? UiTheme.Surface : Color.White;
        var ink = high ? SystemColors.WindowText : _era=="Opsis Aero" ? Color.White : opsis ? UiTheme.TextPrimary : Color.FromArgb(25,34,45);
        var chrome = high ? SystemColors.Control : _era switch
        {
            "XP" => Color.FromArgb(216,231,249), "Vista" => Color.FromArgb(199,219,232),
            "7" => Color.FromArgb(222,239,250), "8" => Color.FromArgb(232,239,245),
            "10" => Color.FromArgb(241,244,248), "Opsis Aero" => Color.FromArgb(12,30,49), _ => UiTheme.PageBackground
        };
        BackColor = chrome; ForeColor = ink; _toolbar.BackColor = chrome; _toolbar.ForeColor = ink;
        foreach (Control field in new Control[]{_list,_places,_search,_address,_detail}) { field.BackColor = surface; field.ForeColor = ink; }
        foreach (var item in _artButtons)
        {
            item.Button.BackColor = surface; item.Button.ForeColor = ink;
            item.Button.FlatStyle = FlatStyle.Flat; item.Button.FlatAppearance.BorderColor = high ? SystemColors.WindowText : UiTheme.Border;
            var old = item.Button.Image;
            item.Button.Image = high ? null : EraShellIconArt.Render(ArtEra,item.Role,24);
            old?.Dispose();
        }
        _icons.Images.Clear();
        foreach (var art in _iconArtwork) art.Dispose();
        _iconArtwork.Clear();
        _icons.ImageSize = new Size(32,32);
        foreach (string role in new[]{"folder","documents","drive"})
        {
            var art = high ? null : EraShellIconArt.Render(ArtEra,role,32);
            if (art != null) { _iconArtwork.Add(art); _icons.Images.Add(role,art); }
        }
        _list.Invalidate();
        SetEraChrome(_era);
    }

    private static void RequireLocalFolder(string path)
    {
        if (!ExplorerSessionStore.IsLocalFolderPath(path))
            throw new InvalidOperationException("Choose a local fixed or removable drive folder.");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Folder not available.");
    }

    private static Listing ReadFolder(string raw, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        RequireLocalFolder(raw);
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        var entries = new List<Entry>();
        bool truncated = false;
        foreach (FileSystemInfo item in new DirectoryInfo(path).EnumerateFileSystemInfos())
        {
            token.ThrowIfCancellationRequested();
            if (entries.Count == EntryLimit) { truncated = true; break; }
            var attributes = item.Attributes;
            bool folder = (attributes & FileAttributes.Directory) != 0;
            bool linked = (attributes & FileAttributes.ReparsePoint) != 0;
            long? bytes = !folder && !linked && item is FileInfo f ? f.Length : null;
            entries.Add(new Entry(item.FullName,item.Name,folder,linked,(attributes & FileAttributes.Hidden) != 0,bytes,item.LastWriteTime));
        }
        return new Listing(path,entries.ToArray(),truncated);
    }

    private async Task Navigate(string path, bool record = true, int? newPosition = null)
    {
        if (_closed || _busy) return;
        _busy = true; EnableCommands(); _status.Text = "Reading folder / Ανάγνωση φακέλου…";
        try
        {
            var token = _lifetime.Token;
            var data = await Task.Run(() => ReadFolder(path,token),token);
            if (_closed || IsDisposed || token.IsCancellationRequested) return;
            _listing = data; _address.Text = data.Path; _search.Clear();
            if (record && (_position < 0 || !string.Equals(_history[_position],data.Path,StringComparison.OrdinalIgnoreCase)))
            {
                _history.RemoveRange(_position+1,_history.Count-_position-1);
                _history.Add(data.Path);
                if (_history.Count > HistoryLimit) _history.RemoveAt(0);
                _position = _history.Count-1;
            }
            else if (newPosition.HasValue) _position = newPosition.Value;
            DisplayRows();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!_closed) _status.Text = "Folder not opened: " + ex.Message; }
        finally { _busy = false; if (!_closed && !IsDisposed) EnableCommands(); }
    }
    private Task Travel(int direction)
    {
        int next = _position + direction;
        return next >= 0 && next < _history.Count ? Navigate(_history[next],false,next) : Task.CompletedTask;
    }
    private void DisplayRows()
    {
        if (_listing == null || _closed) return;
        string term = _search.Text.Trim();
        var rows = _listing.Rows.Where(x => term.Length == 0 || x.Name.Contains(term,StringComparison.CurrentCultureIgnoreCase))
            .Where(x => _hidden.Checked || !x.Hidden);
        IOrderedEnumerable<Entry> sorted = rows.OrderByDescending(x => x.Folder);
        sorted = _sort switch
        {
            1 => _descending ? sorted.ThenByDescending(x => TypeLabel(x)) : sorted.ThenBy(x => TypeLabel(x)),
            2 => _descending ? sorted.ThenByDescending(x => x.Bytes) : sorted.ThenBy(x => x.Bytes),
            3 => _descending ? sorted.ThenByDescending(x => x.Modified) : sorted.ThenBy(x => x.Modified),
            _ => _descending ? sorted.ThenByDescending(x => x.Name,StringComparer.CurrentCultureIgnoreCase) :
                sorted.ThenBy(x => x.Name,StringComparer.CurrentCultureIgnoreCase)
        };
        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            foreach (var row in sorted)
            {
                var item = new ListViewItem(row.Name) { Tag = row, ImageKey = row.Folder ? "folder" : "documents", ToolTipText = row.Path };
                item.SubItems.Add(TypeLabel(row)); item.SubItems.Add(row.Bytes is long n ? n.ToString("N0") : "—");
                item.SubItems.Add(row.Modified.ToString("g")); _list.Items.Add(item);
            }
        }
        finally { _list.EndUpdate(); }
        _status.Text = _list.Items.Count + " visible / ορατά" + (_listing.Truncated ? " · limited to first 2500 entries" : "");
        UpdateSelection();
    }
    private static string TypeLabel(Entry e) => e.Linked ? "Link (restricted)" : e.Folder ? "Folder" : Path.GetExtension(e.Name).ToUpperInvariant();
    private Entry? Selected => _list.SelectedItems.Count == 1 ? _list.SelectedItems[0].Tag as Entry : null;
    private void UpdateSelection()
    {
        _detail.Text = Selected is Entry item
            ? item.Name + "\n\n" + TypeLabel(item) + "\n" + (item.Bytes is long n ? n.ToString("N0") + " bytes\n" : "") + item.Modified.ToString("g") + "\n\n" + item.Path
            : "Select an item / Επιλέξτε στοιχείο";
        EnableCommands();
    }
    private void EnableCommands()
    {
        _go.Enabled = _places.Enabled = !_busy;
        _back.Enabled = !_busy && _position > 0;
        _forward.Enabled = !_busy && _position >= 0 && _position < _history.Count-1;
        _up.Enabled = !_busy && _listing != null && Path.GetPathRoot(_listing.Path) != _listing.Path;
        _refresh.Enabled = _native.Enabled = !_busy && _listing != null;
        _open.Enabled = !_busy && Selected is { Linked: false };
    }
    private async Task OpenSelected()
    {
        if (_busy || Selected is not Entry row || row.Linked) return;
        if (row.Folder) { await Navigate(row.Path); return; }
        // Keep this browser read-only: reveal the selected item in the native
        // Explorer for any file operation or execution.
        try
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(row.Path);
            if (!File.Exists(row.Path)) throw new FileNotFoundException("File no longer available.");
            var info = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
            info.ArgumentList.Add("/select," + row.Path);
            Process.Start(info)?.Dispose();
        }
        catch (Exception ex) { _status.Text = ex.Message; }
    }
    private async Task ChooseSessionFolder()
    {
        if (_closed || _busy) return;
        using var picker = new Form { Text = "Saved Explorer folders / Αποθηκευμένοι φάκελοι", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(640,380), MinimumSize = new Size(440,260), Font = UiTheme.FontBody };
        var sessions = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Saved session" };
        var folders = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true, AccessibleName = "Saved local folders" };
        var go = new Button { Dock = DockStyle.Bottom, Text = "Open folder / Άνοιγμα φακέλου", DialogResult = DialogResult.OK, Enabled = false, Height = 36 };
        sessions.Items.AddRange(ExplorerSessionStore.ListNamed().Cast<object>().ToArray());
        sessions.SelectedIndexChanged += (_,_) =>
        {
            folders.Items.Clear();
            if (sessions.SelectedItem is string name) folders.Items.AddRange(ExplorerSessionStore.ReadNamed(name).Cast<object>().ToArray());
            if (folders.Items.Count > 0) folders.SelectedIndex = 0;
        };
        folders.SelectedIndexChanged += (_,_) => go.Enabled = folders.SelectedItem is string;
        folders.DoubleClick += (_,_) => { if (go.Enabled) picker.DialogResult = DialogResult.OK; };
        picker.Controls.Add(folders); picker.Controls.Add(go); picker.Controls.Add(sessions);
        picker.AcceptButton = go;
        if (sessions.Items.Count > 0) sessions.SelectedIndex = 0;
        if (picker.ShowDialog(this) == DialogResult.OK && folders.SelectedItem is string folder) await Navigate(folder);
    }
    private Task OpenNative()
    {
        if (_listing == null || _busy) return Task.CompletedTask;
        RequireLocalFolder(_listing.Path);
        var info = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        info.ArgumentList.Add(_listing.Path);
        Process.Start(info)?.Dispose();
        return Task.CompletedTask;
    }
}
