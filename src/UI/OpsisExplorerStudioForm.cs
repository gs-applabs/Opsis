using System;
using System.Drawing;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>
/// Guarded, reversible HKCU Explorer preferences. Does not manipulate protected
/// Explorer command-bar, undocumented tab hooks or third-party shell extensions.
/// </summary>
public sealed class OpsisExplorerStudioForm : EraChromeWindow
{
    private readonly CheckBox _extensions = new() { Text = "Show file extensions / Επεκτάσεις αρχείων", AutoSize = true };
    private readonly CheckBox _hidden = new() { Text = "Show hidden items / Κρυφά στοιχεία", AutoSize = true };
    private readonly CheckBox _compact = new() { Text = "Compact file spacing / Συμπαγής προβολή", AutoSize = true };
    private readonly CheckBox _statusBar = new() { Text = "Status bar / Γραμμή κατάστασης", AutoSize = true };
    private readonly CheckBox _sync = new() { Text = "Sync provider notifications / Ειδοποιήσεις συγχρονισμού", AutoSize = true };
    private readonly CheckBox _handlers = new() { Text = "Preview handlers / Χειριστές προεπισκόπησης", AutoSize = true };
    private readonly ComboBox _home = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
    private Dictionary<string,int>? _observed;
    private Action? _previewStateChanged;
    private readonly Panel _preview = new() { Height = 178, Dock = DockStyle.Bottom };
    private Dictionary<string,int> RequestedOptions() => new(StringComparer.Ordinal)
    {
        ["HideFileExt"] = _extensions.Checked ? 0 : 1,
        ["Hidden"] = _hidden.Checked ? 1 : 2,
        ["UseCompactMode"] = _compact.Checked ? 1 : 0,
        ["LaunchTo"] = _home.SelectedIndex == 0 ? 1 : 2,
        ["ShowStatusBar"] = _statusBar.Checked ? 1 : 0,
        ["ShowSyncProviderNotifications"] = _sync.Checked ? 1 : 0,
        ["ShowPreviewHandlers"] = _handlers.Checked ? 1 : 0
    };

    public OpsisExplorerStudioForm()
    {
        Text = "Opsis — Explorer Studio";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(700, 560);
        MinimumSize = new Size(560, 390);
        BackColor = UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.FontBody;
        var title = new Label
        {
            Dock = DockStyle.Top, Height = 65, Padding = new Padding(14, 10, 12, 8),
            Text = "Explorer Studio 2.0\nHKCU-only, reversible Explorer views. No command-bar DLL injections."
        };
        Controls.Add(title);
        var options = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Padding = new Padding(17, 15, 8, 7), AutoScroll = true
        };
        _home.Items.AddRange(new object[] { "This PC / Αυτός ο υπολογιστής", "Home / Αρχική" });
        // OPSIS-native staged editing: the observed Windows snapshot is the
        // baseline, not an assumed factory default. Undo never writes to Windows.
        var editRows = new List<(string Key, Control Marker, string Caption, Button Undo, Action<int> Set)>();
        FlowLayoutPanel groupBody = options;
        void BeginGroup(string caption)
        {
            var section = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                Margin = new Padding(0, 6, 0, 6) };
            var toggle = new Button { AutoSize = true, Text = "▾ " + caption, AccessibleName = caption,
                BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary };
            var body = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                Padding = new Padding(8, 2, 0, 2) };
            toggle.Click += (_, _) =>
            {
                body.Visible = !body.Visible;
                toggle.Text = (body.Visible ? "▾ " : "▸ ") + caption;
                toggle.AccessibleDescription = body.Visible ? "Expanded / Ανοιχτό" : "Collapsed / Κλειστό";
            };
            section.Controls.Add(toggle); section.Controls.Add(body);
            options.Controls.Add(section);
            groupBody = body;
        }
        void AddEditRow(string key, Control editor, Control marker, Action<int> set)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
            string caption = marker.Text;
            var undo = new Button { AutoSize = true, Text = "↶", Enabled = false,
                AccessibleName = "Undo unsaved change / Αναίρεση: " + caption };
            undo.Click += (_, _) => { if (_observed != null && _observed.TryGetValue(key, out int value)) set(value); };
            if (marker != editor)
            {
                var field = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                field.Controls.Add(marker); field.Controls.Add(editor); row.Controls.Add(field);
            }
            else row.Controls.Add(editor);
            row.Controls.Add(undo);
            groupBody.Controls.Add(row);
            editRows.Add((key, marker, caption, undo, set));
        }
        var pendingSummary = new Label { AutoSize = true, MaximumSize = new Size(490, 0),
            Text = "Pending edits / Εκκρεμείς αλλαγές: 0 · ↶ Undo / Αναίρεση" };
        options.Controls.Add(pendingSummary);
        BeginGroup("File view / Προβολή αρχείων");
        AddEditRow("HideFileExt", _extensions, _extensions, v => _extensions.Checked = v == 0);
        AddEditRow("Hidden", _hidden, _hidden, v => _hidden.Checked = v == 1);
        AddEditRow("UseCompactMode", _compact, _compact, v => _compact.Checked = v == 1);
        AddEditRow("ShowStatusBar", _statusBar, _statusBar, v => _statusBar.Checked = v == 1);
        BeginGroup("Explorer behavior / Συμπεριφορά Explorer");
        AddEditRow("ShowSyncProviderNotifications", _sync, _sync, v => _sync.Checked = v == 1);
        AddEditRow("ShowPreviewHandlers", _handlers, _handlers, v => _handlers.Checked = v == 1);
        var homeLabel = new Label { Text = "Open Explorer at / Εκκίνηση Explorer", AutoSize = true };
        AddEditRow("LaunchTo", _home, homeLabel, v => _home.SelectedIndex = v == 1 ? 0 : 1);
        var undoAll = new Button { Text = "Discard staged edits / Αναίρεση όλων", AutoSize = true, Enabled = false };
        undoAll.Click += (_, _) =>
        {
            if (_observed == null) return;
            foreach (var row in editRows) row.Set(_observed[row.Key]);
        };
        options.Controls.Add(undoAll);
        var commands = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Width = 480 };
        string era = "10";
        try
        {
            var selected = StartStudioPreferences.Read().CompanionMenuStyle;
            if (selected is "XP" or "Vista" or "7" or "8" or "10" or "11") era = selected;
            else if (selected=="Opsis") era="11";
        }
        catch (Exception ex) { RotatingLogger.Write("Explorer icon presentation: " + ex.Message); }
        foreach (var target in new[] { ("This PC", "shell:MyComputerFolder", "computer"), ("Home", "shell:HomeFolder", "folder"),
            ("Downloads", "shell:Downloads", "downloads"), ("Recycle Bin", "shell:RecycleBinFolder", "recycle-empty") })
        {
            var button = new Button { AutoSize = true, Text = target.Item1, AccessibleName = target.Item1,
                TextImageRelation = TextImageRelation.ImageBeforeText, Padding = new Padding(3) };
            if (!SystemInformation.HighContrast)
            {
                var art = EraShellIconArt.Render(era, target.Item3, Math.Clamp(24 * DeviceDpi / 96, 16, 96));
                button.Image = art;
                button.Disposed += (_, _) => art?.Dispose();
            }
            button.Click += (_, _) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target.Item2) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
            };
            commands.Controls.Add(button);
        }
        options.Controls.Add(new Label { AutoSize = true, Text = "Explorer shortcuts / Συντομεύσεις (not native command bar)" });
        options.Controls.Add(commands);
        var tabs = new Button { AutoSize = true, Text = "Open folder in Explorer / Άνοιγμα φακέλου" };
        tabs.Click += (_, _) =>
        {
            using var picker = new FolderBrowserDialog();
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(picker.SelectedPath) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
        };
        options.Controls.Add(tabs);
        var ownExplorer = new Button { AutoSize = true, Text = "OPSIS Explorer / Εξερεύνηση OPSIS" };
        ownExplorer.Click += (_,_) => { using var browser = new OpsisFileBrowser(); browser.ShowDialog(this); };
        options.Controls.Add(ownExplorer);
        var shellPicker = new Button { Text="Shell Picker / Επιλογή Shell", AutoSize=true };
        shellPicker.Click += (_,_) => { try { if(ShellPickerForm.Open(this)) Close(); } catch(Exception ex) { MessageBox.Show(this,ex.Message,"Shell Picker"); } };
        options.Controls.Add(shellPicker);
        var nativeEditor = new Button { Text = "Windows Folder Options / Επιλογές φακέλων", AutoSize = true };
        nativeEditor.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("control.exe", "folders") { UseShellExecute = false }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
        };
        options.Controls.Add(nativeEditor);
        var liveView = new Button { AutoSize = true, Text = "Live native folder view / Εγγενής προβολή φακέλου" };
        liveView.Click += (_, _) => ShowLiveView();
        options.Controls.Add(liveView);
        var nativeSelection = new Button { AutoSize = true, Text = "Native Explorer selection / Επιλογή αρχείων" };
        nativeSelection.Click += (_, _) => ShowNativeSelection();
        options.Controls.Add(nativeSelection);
        var nativeTabs = new Button { AutoSize = true, Text = "Native Explorer tabs / Καρτέλες Explorer" };
        nativeTabs.Click += (_, _) => ShowNativeTabs();
        options.Controls.Add(nativeTabs);
        var nativeCommands = new Button { AutoSize=true, Text="Native Command Bar / Γραμμή εντολών" };
        nativeCommands.Click += (_,_)=>ShowNativeCommands();
        options.Controls.Add(nativeCommands);
        var session = new Button { Text = "Explorer session / Συνεδρία φακέλων", AutoSize = true };
        session.Click += (_, _) =>
        {
            using var dialog = new Form { Text = "Explorer folder session", StartPosition = FormStartPosition.CenterParent,
                ClientSize = new Size(780, 470), MinimumSize = new Size(620, 400), BackColor = UiTheme.PageBackground, ForeColor = UiTheme.TextPrimary };
            using var sessionCancellation = new System.Threading.CancellationTokenSource();
            var sessionToken = sessionCancellation.Token;
            dialog.FormClosing += (_, _) => sessionCancellation.Cancel();
            var folders = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };
            var footerSession = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 105, AutoScroll = true };
            var named = new ComboBox { Width = 235, DropDownStyle = ComboBoxStyle.DropDown };
            var namedBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 78, AutoScroll = true };
            namedBar.Controls.Add(new Label { Text = "Named session / Ονομασία συνεδρίας", AutoSize = true });
            namedBar.Controls.Add(named);
            var saveNamed = new Button { Text = "Save named / Αποθήκευση", AutoSize = true };
            var loadNamed = new Button { Text = "Load named / Φόρτωση", AutoSize = true };
            var deleteNamed = new Button { Text = "Delete named / Διαγραφή", AutoSize = true };
            var renameNamed = new Button { Text = "Rename / Μετονομασία", AutoSize = true };
            var importNamed = new Button { Text = "Import JSON / Εισαγωγή", AutoSize = true };
            var exportNamed = new Button { Text = "Export JSON / Εξαγωγή", AutoSize = true };
            var duplicateNamed = new Button { Text = "Duplicate / Αντιγραφή", AutoSize = true };
            var mergeNamed = new Button { Text = "Append saved / Προσθήκη συνεδρίας", AutoSize = true };
            var importLibrary = new Button { Text = "Import library / Εισαγωγή βιβλιοθήκης", AutoSize = true };
            var exportLibrary = new Button { Text = "Export library / Εξαγωγή βιβλιοθήκης", AutoSize = true };
            namedBar.Controls.AddRange([saveNamed, loadNamed, mergeNamed, renameNamed, duplicateNamed, deleteNamed, importNamed, exportNamed, importLibrary, exportLibrary]);
            namedBar.Height = 108;
            var addFolder = new Button { Text = "Add folder / Προσθήκη", AutoSize = true };
            var removeFolder = new Button { Text = "Remove selected / Αφαίρεση", AutoSize = true };
            var upFolder = new Button { Text = "↑", AutoSize = true, AccessibleName = "Move folder up" };
            var downFolder = new Button { Text = "↓", AutoSize = true, AccessibleName = "Move folder down" };
            var capture = new Button { Text = "Capture open folders", AutoSize = true };
            var appendCapture = new Button { Text = "Append open folders / Προσθήκη ανοικτών", AutoSize = true };
            var selectAll = new Button { Text = "Select all / Επιλογή όλων", AutoSize = true };
            var selectNone = new Button { Text = "Deselect all / Αποεπιλογή", AutoSize = true };
            var save = new Button { Text = "Save checked", AutoSize = true };
            var load = new Button { Text = "Load saved", AutoSize = true };
            var restoreSession = new Button { Text = "Open checked folders", AutoSize = true };
            var cancelRestore = new Button { Text = "Cancel / Ακύρωση", AutoSize = true, Enabled = false };
            System.Threading.CancellationTokenSource? activeRestore = null;
            cancelRestore.Click += (_, _) => activeRestore?.Cancel();
            void Display(string[] paths) { folders.Items.Clear(); foreach (var path in paths) folders.Items.Add(path, true); }
            string[] SelectedFolders() => folders.CheckedItems.Cast<string>().ToArray();
            void SelectFolders(bool selected)
            {
                folders.BeginUpdate();
                try { for(int i=0;i<folders.Items.Count;i++) folders.SetItemChecked(i, selected); }
                finally { folders.EndUpdate(); }
            }
            selectAll.Click += (_,_) => SelectFolders(true);
            selectNone.Click += (_,_) => SelectFolders(false);
            void AppendPreview(string[] paths)
            {
                var old = folders.Items.Cast<string>().Select((path,i) =>
                    new ExplorerSessionStore.SessionPreviewRow(path,folders.GetItemChecked(i))).ToArray();
                var merged = ExplorerSessionStore.MergeReviewedFolders(old, paths);
                folders.BeginUpdate();
                try
                {
                    folders.Items.Clear();
                    foreach(var row in merged) folders.Items.Add(row.Path,row.Checked);
                }
                finally { folders.EndUpdate(); }
            }
            void TryAction(Action action) { try { action(); } catch (Exception err) { MessageBox.Show(dialog, err.Message, "Opsis"); } }
            void RefreshNamed(string? select = null)
            {
                var names = ExplorerSessionStore.ListNamed();
                named.Items.Clear(); named.Items.AddRange(names.Cast<object>().ToArray());
                named.Text = select ?? "";
            }
            void MoveFolder(int direction)
            {
                int from = folders.SelectedIndex, to = from + direction;
                if (from < 0 || to < 0 || to >= folders.Items.Count) return;
                var item = folders.Items[from]; bool isChecked = folders.GetItemChecked(from);
                folders.Items.RemoveAt(from);
                folders.Items.Insert(to, item);
                folders.SetItemChecked(to, isChecked);
                folders.SelectedIndex = to;
            }
            addFolder.Click += (_, _) => TryAction(() =>
            {
                using var picker = new FolderBrowserDialog();
                if (picker.ShowDialog(dialog) != DialogResult.OK) return;
                if (!ExplorerSessionStore.IsLocalFolderPath(picker.SelectedPath))
                    throw new InvalidOperationException("Only local fixed or removable drives are supported.");
                if (folders.Items.Cast<string>().Contains(picker.SelectedPath, StringComparer.OrdinalIgnoreCase)) return;
                if (folders.Items.Count >= ExplorerSessionStore.MaximumFolders) throw new InvalidOperationException("Maximum 64 folders.");
                folders.Items.Add(picker.SelectedPath, true);
            });
            removeFolder.Click += (_, _) => { if (folders.SelectedIndex >= 0) folders.Items.RemoveAt(folders.SelectedIndex); };
            upFolder.Click += (_, _) => MoveFolder(-1);
            downFolder.Click += (_, _) => MoveFolder(1);
            saveNamed.Click += (_, _) => TryAction(() =>
            {
                string name = named.Text.Trim();
                bool exists = ExplorerSessionStore.ListNamed().Contains(name, StringComparer.OrdinalIgnoreCase);
                if (exists)
                {
                    var expected = ExplorerSessionStore.ReadNamed(name);
                    if (MessageBox.Show(dialog, "Replace saved session " + name + "?\n\n" + string.Join("\n", expected),
                        "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    ExplorerSessionStore.ReplaceReviewedNamed(name, SelectedFolders(), expected);
                }
                else ExplorerSessionStore.SaveNamed(name, SelectedFolders());
                RefreshNamed(name);
            });
            loadNamed.Click += (_, _) => TryAction(() => Display(ExplorerSessionStore.ReadNamed(named.Text.Trim())));
            mergeNamed.Click += (_, _) => TryAction(() =>
            {
                AppendPreview(ExplorerSessionStore.ReadNamed(named.Text.Trim()));
                // Review and explicitly save or restore using the existing buttons.
            });
            importNamed.Click += (_, _) => TryAction(() =>
            {
                using var picker = new OpenFileDialog { Filter = "Explorer session (*.json)|*.json", CheckFileExists = true };
                if (picker.ShowDialog(dialog) != DialogResult.OK) return;
                var imported = ExplorerSessionStore.ReadPortableNamed(picker.FileName);
                Display(imported.Folders);
                named.Text = imported.Name;
                MessageBox.Show(dialog, "Imported for review only. Edit the folder list and save under a name if desired. No folders were opened. / Μόνο προεπισκόπηση.", "Opsis");
            });
            exportNamed.Click += (_, _) => TryAction(() =>
            {
                string name = named.Text.Trim();
                _ = ExplorerSessionStore.ReadNamed(name);
                using var picker = new SaveFileDialog { Filter = "Explorer session (*.json)|*.json",
                    FileName = "opsis-explorer-session.json", OverwritePrompt = false };
                if (picker.ShowDialog(dialog) != DialogResult.OK) return;
                ExplorerSessionStore.ExportPortableNamed(name, picker.FileName);
            });
            exportLibrary.Click += (_,_) => TryAction(() =>
            {
                using var picker=new SaveFileDialog { Filter="Explorer library (*.json)|*.json", FileName="opsis-explorer-library.json", OverwritePrompt=false };
                if(picker.ShowDialog(dialog)==DialogResult.OK) ExplorerSessionStore.ExportLibrary(picker.FileName);
            });
            importLibrary.Click += (_,_) => TryAction(() =>
            {
                using var picker=new OpenFileDialog { Filter="Explorer library (*.json)|*.json", CheckFileExists=true };
                if(picker.ShowDialog(dialog)!=DialogResult.OK)return;
                var library=ExplorerSessionStore.ReadLibrary(picker.FileName);
                using var review=new Form { Text="Review library / Έλεγχος βιβλιοθήκης", StartPosition=FormStartPosition.CenterParent, ClientSize=new Size(650,420), BackColor=UiTheme.PageBackground, ForeColor=UiTheme.TextPrimary };
                var entries=new CheckedListBox { Dock=DockStyle.Fill, CheckOnClick=true, HorizontalScrollbar=true };
                foreach(var item in library.Sessions)entries.Items.Add($"{item.Name} — {item.Folders.Length} folders",true);
                var apply=new Button { Dock=DockStyle.Bottom, Height=38, Text="Import checked; keep existing / Εισαγωγή χωρίς αντικατάσταση", DialogResult=DialogResult.OK };
                review.Controls.Add(entries);review.Controls.Add(apply);review.AcceptButton=apply;
                if(review.ShowDialog(dialog)!=DialogResult.OK)return;
                var checkedRows=entries.CheckedIndices.Cast<int>().Select(i=>library.Sessions[i]).ToArray();
                var result=ExplorerSessionStore.MergeLibrary(new ExplorerSessionStore.SessionLibrary(1,checkedRows));
                RefreshNamed();MessageBox.Show(dialog,$"Added / Προστέθηκαν: {result.Added}\nIdentical retained / Ίδιες διατηρήθηκαν: {result.Existing}\nName conflicts skipped / Συνώνυμες διαφορετικές παραλείφθηκαν: {result.Conflicts}","Opsis");
            });
            renameNamed.Click += (_, _) => TryAction(() =>
            {
                string oldName = named.Text.Trim();
                var expected = ExplorerSessionStore.ReadNamed(oldName);
                using var rename = new Form { Text = "Rename session / Μετονομασία", StartPosition = FormStartPosition.CenterParent,
                    ClientSize = new Size(420, 108), MinimumSize = new Size(350, 145),
                    BackColor = UiTheme.PageBackground, ForeColor = UiTheme.TextPrimary };
                var newName = new TextBox { Dock = DockStyle.Top, Text = oldName, MaxLength = 60,
                    AccessibleName = "New session name / Νέα ονομασία" };
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft };
                var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
                var cancel = new Button { Text = "Cancel / Ακύρωση", DialogResult = DialogResult.Cancel, AutoSize = true };
                buttons.Controls.AddRange([cancel, ok]);
                rename.Controls.Add(buttons); rename.Controls.Add(newName);
                rename.AcceptButton = ok; rename.CancelButton = cancel;
                newName.SelectAll();
                if (rename.ShowDialog(dialog) != DialogResult.OK) return;
                string requested = newName.Text.Trim();
                ExplorerSessionStore.RenameReviewedNamed(oldName, requested, expected);
                RefreshNamed(requested);
            });
            duplicateNamed.Click += (_, _) => TryAction(() =>
            {
                string source = named.Text.Trim();
                string stem = source.Length > 48 ? source[..48] : source;
                string[] existing = ExplorerSessionStore.ListNamed();
                string destination = stem + " Copy";
                for (int i = 2; existing.Contains(destination, StringComparer.OrdinalIgnoreCase); i++)
                    destination = stem + " Copy " + i;
                ExplorerSessionStore.DuplicateNamed(source, destination);
                RefreshNamed(destination);
                Display(ExplorerSessionStore.ReadNamed(destination));
            });
            deleteNamed.Click += (_, _) => TryAction(() =>
            {
                string name = named.Text.Trim();
                var expected = ExplorerSessionStore.ReadNamed(name);
                if (MessageBox.Show(dialog, "Delete saved session " + name + "? No actual files will be deleted.\n\n" + string.Join("\n", expected), "Opsis",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                ExplorerSessionStore.DeleteReviewedNamed(name, expected);
                RefreshNamed();
            });
            async Task RunSessionAction(Func<Task> action)
            {
                capture.Enabled = appendCapture.Enabled = selectAll.Enabled = selectNone.Enabled = save.Enabled = load.Enabled = restoreSession.Enabled =
                    namedBar.Enabled = addFolder.Enabled = removeFolder.Enabled = upFolder.Enabled = downFolder.Enabled = folders.Enabled = false;
                try { await action(); }
                catch (Exception err) { if (!dialog.IsDisposed && !dialog.Disposing) MessageBox.Show(dialog, err.Message, "Opsis"); }
                finally
                {
                    if (!dialog.IsDisposed && !dialog.Disposing)
                        capture.Enabled = appendCapture.Enabled = selectAll.Enabled = selectNone.Enabled = save.Enabled = load.Enabled = restoreSession.Enabled =
                            namedBar.Enabled = addFolder.Enabled = removeFolder.Enabled = upFolder.Enabled = downFolder.Enabled = folders.Enabled = true;
                }
            }
            capture.Click += async (_, _) => await RunSessionAction(async () =>
            {
                var paths = await Task.Run(ExplorerSessionStore.Capture);
                if (!dialog.IsDisposed && !dialog.Disposing) Display(paths);
            });
            appendCapture.Click += async (_,_) => await RunSessionAction(async () =>
            {
                var paths = await Task.Run(ExplorerSessionStore.Capture);
                if (!dialog.IsDisposed && !dialog.Disposing && !sessionToken.IsCancellationRequested)
                    AppendPreview(paths);
            });
            save.Click += (_, _) => TryAction(() =>
            {
                var selected=SelectedFolders();
                var expected=ExplorerSessionStore.Read();
                if(MessageBox.Show(dialog,"Replace the default folder session? / Αντικατάσταση συνεδρίας;\n"+string.Join("\n",expected),"Opsis",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                ExplorerSessionStore.SaveReviewed(selected,expected);
            });
            load.Click += (_, _) => TryAction(() => Display(ExplorerSessionStore.Read()));
            var reopenExisting = new CheckBox { Text = "Request reopening already open folders / Επανάνοιγμα ήδη ανοικτών φακέλων", AutoSize = true, Checked = false };
            restoreSession.Click += async (_, _) =>
            {
                bool reopen = reopenExisting.Checked;
                string question = reopen ? "Request opening all selected folders, including already open folders? Windows decides reuse and tab placement."
                    : "Open selected local folders, skipping those already open? Explorer decides window/tab placement.";
                if (MessageBox.Show(dialog, question, "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                var selected = SelectedFolders();
                await RunSessionAction(async () =>
                {
                    using var restoreCancellation = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(sessionToken);
                    activeRestore = restoreCancellation;
                    cancelRestore.Enabled = true;
                    try
                    {
                        var result = await Task.Run(() => ExplorerSessionStore.RestoreDetailed(selected, restoreCancellation.Token, reopen));
                        if (!dialog.IsDisposed && !dialog.Disposing && !sessionToken.IsCancellationRequested)
                            MessageBox.Show(dialog, $"Verified open / Επιβεβαιωμένα: {result.Verified}\nAlready open / Ήδη ανοικτά: {result.AlreadyOpen}\nUnverified requests / Μη επιβεβαιωμένα: {result.Unverified}\nSkipped / Παραλείφθηκαν: {result.Skipped}\nFailed / Απέτυχαν: {result.Failed}\nRemaining / Απομένουν: {result.Remaining}" +
                                (result.Interrupted ? "\nInterrupted / Διακόπηκε." : ""), "Opsis");
                    }
                    finally
                    {
                        activeRestore = null;
                        if (!dialog.IsDisposed && !dialog.Disposing) cancelRestore.Enabled = false;
                    }
                });
            };
            footerSession.Controls.AddRange([capture, appendCapture, save, load, restoreSession, cancelRestore, reopenExisting, addFolder, removeFolder, upFolder, downFolder, selectAll, selectNone]);
            dialog.Controls.Add(folders); dialog.Controls.Add(footerSession); dialog.Controls.Add(namedBar);
            TryAction(() => Display(ExplorerSessionStore.Read()));
            TryAction(() => RefreshNamed());
            dialog.ShowDialog(this);
        };
        options.Controls.Add(session);
        options.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(490, 0),
            Text = "Windows 11 tabs: Ctrl+T new tab · Ctrl+W close · Ctrl+Tab next. Native tab styling is not available here." });
        Controls.Add(options);

        _preview.BackColor = UiTheme.Surface;
        _preview.ForeColor = UiTheme.TextPrimary;
        _preview.Padding = new Padding(8);
        _preview.AccessibleName = "Explorer before and after — illustrative / Πριν και μετά — ενδεικτικά";
        _preview.Paint += (_, e) =>
        {
            if (_observed == null) return;
            var bounds = _preview.ClientRectangle;
            int width = (bounds.Width - 24) / 2;
            if (width < 120) return;
            ExplorerPreferencePreview.Draw(e.Graphics, new Rectangle(8, 4, width, bounds.Height - 8), _observed,
                "Current / Τρέχουσα");
            ExplorerPreferencePreview.Draw(e.Graphics, new Rectangle(16 + width, 4, width, bounds.Height - 8),
                RequestedOptions(), "Edited / Νέα");
        };
        _preview.Resize += (_,_) => _preview.Invalidate();
        Controls.Add(_preview);

        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 53, Padding = new Padding(12, 8, 8, 8) };
        var apply = new Button { Text = "Apply / Εφαρμογή", Width = 145, Height = 34 };
        var restore = new Button { Text = "Restore originals", Width = 145, Height = 34 };
        var refresh = new Button { Text = "Reload", Width = 90, Height = 34 };
        footer.Controls.Add(apply);
        footer.Controls.Add(restore);
        footer.Controls.Add(refresh);
        Controls.Add(footer);
        title.BringToFront();
        footer.BringToFront();

        void UpdatePreview()
        {
            _preview.Invalidate();
            var changed = _observed == null ? new HashSet<string>(StringComparer.Ordinal) :
                ExplorerViewProfiles.ReviewChanges(_observed, RequestedOptions()).Select(x => x.Name).ToHashSet(StringComparer.Ordinal);
            int count = changed.Count;
            foreach (var row in editRows)
            {
                bool dirty = changed.Contains(row.Key);
                row.Marker.Text = row.Caption + (dirty ? "  •" : "");
                row.Marker.AccessibleDescription = dirty ? "Unsaved change / Μη αποθηκευμένη αλλαγή" : "Matches current / Τρέχουσα τιμή";
                row.Marker.ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText :
                    dirty ? UiTheme.AccentCyan : UiTheme.TextPrimary;
                row.Undo.Enabled = dirty;
            }
            pendingSummary.Text = _observed == null ? "Read settings first / Απαιτείται ανάγνωση" :
                "Pending edits / Εκκρεμείς αλλαγές: " + count + " · ↶ Undo / Αναίρεση";
            undoAll.Enabled = count > 0;
            apply.Enabled = count > 0;
            apply.Text = "Apply / Εφαρμογή (" + count + ")";
        }
        foreach(var control in new[]{_extensions,_hidden,_compact,_statusBar,_sync,_handlers})
            control.CheckedChanged += (_,_) => UpdatePreview();
        _home.SelectedIndexChanged += (_,_) => UpdatePreview();
        // Re-evaluate after LoadValues publishes the complete observed snapshot.
        _previewStateChanged = UpdatePreview;
        bool ConfirmDiscard() => _observed == null ||
            ExplorerViewProfiles.ReviewChanges(_observed, RequestedOptions()).Count == 0 ||
            MessageBox.Show(this, "Discard unsaved Explorer edits? / Απόρριψη μη αποθηκευμένων αλλαγών;",
                "Opsis Explorer", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        refresh.Click += (_, _) => { if (ConfirmDiscard()) LoadValues(); };
        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing && !ConfirmDiscard()) e.Cancel = true;
        };
        apply.Click += (_, _) =>
        {
            if (WindowsUpdateGuard.RequiresReview || SafeModeService.IsSafeMode)
            {
                MessageBox.Show(this, "Windows compatibility review is required before changing Explorer.",
                    "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                if (_observed == null) throw new InvalidOperationException("Refresh Explorer settings first.");
                var observed = new Dictionary<string,int>(_observed,StringComparer.Ordinal);
                var reviewed = ExplorerViewProfiles.ReviewChanges(observed, RequestedOptions());
                if (reviewed.Count == 0) return;
                using var review = new Form { Text = "Explorer changes / Αλλαγές Explorer",
                    StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(640, 380),
                    MinimumSize = new Size(480, 300), BackColor = UiTheme.PageBackground, ForeColor = UiTheme.TextPrimary };
                var rows = new ListView { Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true,
                    BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary };
                rows.Columns.Add("Setting / Ρύθμιση", 220); rows.Columns.Add("Before / Πριν", 170); rows.Columns.Add("After / Μετά", 170);
                foreach(var change in reviewed)
                {
                    var item = new ListViewItem(ExplorerPreferencePreview.Label(change.Name)) { Tag = change, Checked = true };
                    item.SubItems.Add(ExplorerPreferencePreview.Value(change.Name,change.Before));
                    item.SubItems.Add(ExplorerPreferencePreview.Value(change.Name,change.After)); rows.Items.Add(item);
                }
                var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft };
                var accept = new Button { AutoSize = true, Text = "Apply checked / Εφαρμογή επιλογών", DialogResult = DialogResult.OK };
                var cancel = new Button { AutoSize = true, Text = "Cancel / Ακύρωση", DialogResult = DialogResult.Cancel };
                actions.Controls.AddRange([cancel,accept]);
                review.Controls.Add(rows);review.Controls.Add(actions);review.CancelButton=cancel;
                if(review.ShowDialog(this)!=DialogResult.OK)return;
                var changes = rows.CheckedItems.Cast<ListViewItem>().Select(item=>(ExplorerViewProfiles.PreferenceDelta)item.Tag!)
                    .ToDictionary(x=>x.Name,x=>x.After,StringComparer.Ordinal);
                if(changes.Count==0)return;
                OpsisRecoveryHub.Snapshot("Before Explorer Studio preference changes");
                ExplorerViewProfiles.ApplyOptions(changes,observed);
                LoadValues();
                // Unchecked edits are still drafts, not silently discarded.
                // Re-stage only against an unchanged baseline after readback.
                int staleDrafts = 0;
                foreach (var draft in reviewed.Where(x => !changes.ContainsKey(x.Name)))
                {
                    if (_observed == null || !_observed.TryGetValue(draft.Name, out int current))
                    { staleDrafts++; continue; }
                    if (current == draft.After) continue;
                    if (current != draft.Before) { staleDrafts++; continue; }
                    editRows.Single(x => x.Key == draft.Name).Set(draft.After);
                }
                MessageBox.Show(this, "Explorer settings applied. Some changes may appear in the next Explorer window." +
                    (staleDrafts > 0 ? "\n" + staleDrafts + " unchecked drafts need review because current settings changed or could not be read." : ""),
                    "Opsis Explorer", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Explorer", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
        restore.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Restore the original Explorer settings recorded before Opsis? Unsaved edits will be discarded.",
                "Opsis Explorer", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                OpsisRecoveryHub.Snapshot("Before reverting Explorer Studio settings");
                ExplorerViewProfiles.Restore();
                LoadValues();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis Explorer", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
        UseSavedEraChrome();
        LoadValues();
    }
    private void ShowNativeCommands()
    {
        using var dialog = new Form { Text="Native Explorer Command Bar / Γραμμή εντολών",
            StartPosition=FormStartPosition.CenterParent, ClientSize=new Size(680,370),
            BackColor=UiTheme.PageBackground, ForeColor=UiTheme.TextPrimary };
        var panel=new FlowLayoutPanel { Dock=DockStyle.Fill, FlowDirection=FlowDirection.TopDown,
            WrapContents=false, AutoScroll=true, Padding=new Padding(12) };
        dialog.Controls.Add(panel);
        panel.Controls.Add(new Label { AutoSize=true, MaximumSize=new Size(610,0),
            Text="Read actual View/Sort menu capabilities. No file operations or arbitrary command execution. / Μόνο εγγενή μενού προβολής και ταξινόμησης." });
        var windows=new ComboBox { Width=610, DropDownStyle=ComboBoxStyle.DropDownList };
        var menus=new ListBox { Width=610, Height=130 };
        var bar=new FlowLayoutPanel { Width=610, AutoSize=true };
        var refresh=new Button { AutoSize=true, Text="Refresh / Ανανέωση" };
        var read=new Button { AutoSize=true, Text="Read / Ανάγνωση" };
        var open=new Button { AutoSize=true, Text="Expand / Άνοιγμα" };
        var close=new Button { AutoSize=true, Text="Collapse / Κλείσιμο" };
        var status=new Label { AutoSize=true, MaximumSize=new Size(610,0) };
        bar.Controls.AddRange([refresh,read,open,close]);
        panel.Controls.Add(windows); panel.Controls.Add(menus); panel.Controls.Add(bar); panel.Controls.Add(status);
        ExplorerNativeTabs.CommandSnapshot? observed=null;
        bool busy=false;
        void Enable()
        {
            windows.Enabled=menus.Enabled=refresh.Enabled=!busy;
            read.Enabled=!busy && windows.SelectedItem is ExplorerNativeTabs.Window;
            var menu=menus.SelectedItem as ExplorerNativeTabs.CommandMenu;
            open.Enabled=!busy && observed!=null && menu!=null && !menu.Expanded;
            close.Enabled=!busy && observed!=null && menu!=null && menu.Expanded;
        }
        void Clear() { observed=null; menus.Items.Clear(); Enable(); }
        void Display(ExplorerNativeTabs.CommandSnapshot value)
        {
            observed=value; menus.Items.Clear(); menus.Items.AddRange(value.Menus.Cast<object>().ToArray());
            if(menus.Items.Count>0) menus.SelectedIndex=0;
            status.Text=value.Menus.Length==0?"No supported View/Sort menu pattern exposed.":"Verified native menus: "+value.Menus.Length;
        }
        async Task Run(Func<Task> action)
        {
            if(busy)return;
            busy=true; Enable();
            try { await action(); }
            catch(Exception ex) { if(!dialog.IsDisposed){Clear();status.Text=ex.Message;} }
            finally { busy=false;if(!dialog.IsDisposed)Enable(); }
        }
        async Task Refresh()
        {
            Clear(); var rows=await Task.Run(ExplorerNativeTabs.ListWindows);
            if(dialog.IsDisposed)return;
            windows.Items.Clear();windows.Items.AddRange(rows.Cast<object>().ToArray());
            if(rows.Length>0)windows.SelectedIndex=0;
        }
        async Task Change(bool expand)
        {
            var before=observed!; var id=((ExplorerNativeTabs.CommandMenu)menus.SelectedItem!).Id;
            var value=await Task.Run(()=>ExplorerNativeTabs.SetCommandMenu(before,id,expand));
            if(!dialog.IsDisposed)Display(value);
        }
        windows.SelectedIndexChanged+=(_,_)=>Clear();
        menus.SelectedIndexChanged+=(_,_)=>Enable();
        refresh.Click+=async(_,_)=>await Run(Refresh);
        read.Click+=async(_,_)=>await Run(async()=>
        {
            var owner=(ExplorerNativeTabs.Window)windows.SelectedItem!;
            Clear();var value=await Task.Run(()=>ExplorerNativeTabs.ReadCommands(owner));
            if(!dialog.IsDisposed)Display(value);
        });
        open.Click+=async(_,_)=>await Run(()=>Change(true));
        close.Click+=async(_,_)=>await Run(()=>Change(false));
        dialog.FormClosing+=(_,e)=>{if(busy && e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        dialog.Shown+=async(_,_)=>await Run(Refresh);
        Enable();dialog.ShowDialog(this);
    }

    private void ShowNativeTabs()
    {
        using var dialog = new Form { Text = "Native Explorer tabs / Καρτέλες Explorer",
            StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(690,440),
            MinimumSize = new Size(590,380), BackColor = UiTheme.PageBackground, ForeColor = UiTheme.TextPrimary };
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(12) };
        dialog.Controls.Add(panel);
        panel.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(610,0),
            Text = "Actual Windows Explorer tabs via UI Automation. Unknown or changed layouts are refused. / Πραγματικές καρτέλες Explorer, χωρίς επέμβαση σε αρχεία συστήματος." });
        var windows = new ComboBox { Width = 600, DropDownStyle = ComboBoxStyle.DropDownList };
        var tabs = new ListBox { Width = 600, Height = 190, HorizontalScrollbar = true };
        var bar = new FlowLayoutPanel { Width = 610, AutoSize = true, WrapContents = true };
        var refresh = new Button { Text = "Refresh windows / Παράθυρα", AutoSize = true };
        var read = new Button { Text = "Read tabs / Ανάγνωση", AutoSize = true };
        var activate = new Button { Text = "Activate / Ενεργοποίηση", AutoSize = true };
        var create = new Button { Text = "New tab / Νέα καρτέλα", AutoSize = true };
        var closeTab = new Button { Text = "Close tab / Κλείσιμο καρτέλας", AutoSize = true };
        var status = new Label { AutoSize = true, MaximumSize = new Size(610,0) };
        var readFolder = new Button { Text = "Read folder / Διαδρομή", AutoSize = true };
        var navigate = new Button { Text = "Navigate selected tab / Πλοήγηση καρτέλας", AutoSize = true };
        var capture = new Button { Text = "Capture tab folders / Αποθήκευση φακέλων καρτελών", AutoSize = true };
        var restoreTabs = new Button { Text = "Open saved folders as tabs / Επαναφορά σε καρτέλες", AutoSize = true };
        var moveLeft = new Button { Text = "Folder left / Φάκελος αριστερά", AutoSize = true };
        var moveRight = new Button { Text = "Folder right / Φάκελος δεξιά", AutoSize = true };
        var group = new Button { Text = "Group by parent / Ομαδοποίηση ανά γονικό", AutoSize = true };
        var cancelTabs = new Button { Text = "Cancel / Ακύρωση", AutoSize = true, Enabled = false };
        System.Threading.CancellationTokenSource? lifecycle = null;
        bar.Controls.AddRange([refresh,read,activate,create,closeTab,readFolder,navigate,capture,restoreTabs,moveLeft,moveRight,group,cancelTabs]);
        panel.Controls.Add(windows); panel.Controls.Add(tabs); panel.Controls.Add(bar); panel.Controls.Add(status);
        ExplorerNativeTabs.Snapshot? observed = null;
        bool busy = false;
        void Enable()
        {
            windows.Enabled = tabs.Enabled = refresh.Enabled = !busy;
            read.Enabled = !busy && windows.SelectedItem is ExplorerNativeTabs.Window;
            activate.Enabled = !busy && observed != null && tabs.SelectedItem is ExplorerNativeTabs.Tab t && t.Enabled && !t.Selected;
            create.Enabled = !busy && observed?.NewButtonId != null;
            closeTab.Enabled = !busy && observed != null && tabs.SelectedItem is ExplorerNativeTabs.Tab target && ExplorerNativeTabs.CanClose(observed,target.Id);
            readFolder.Enabled=!busy && observed!=null;
            navigate.Enabled=!busy && observed!=null && observed.Tabs.Count(t=>t.Selected && t.Enabled)==1;
            capture.Enabled=!busy && observed!=null && observed.Tabs.Length<=16 && observed.Tabs.All(t=>t.Enabled);
            restoreTabs.Enabled=!busy && observed?.NewButtonId!=null;
            bool movable=!busy && observed!=null && observed.Tabs.Length is >=2 and <=16 && observed.Tabs.All(t=>t.Enabled);
            group.Enabled=movable;
            moveLeft.Enabled=movable && tabs.SelectedIndex>0;
            moveRight.Enabled=movable && tabs.SelectedIndex>=0 && tabs.SelectedIndex<tabs.Items.Count-1;
            cancelTabs.Enabled=busy && lifecycle!=null;
        }
        void Clear() { observed=null; tabs.Items.Clear(); Enable(); }
        void Display(ExplorerNativeTabs.Snapshot value)
        {
            observed=value; tabs.Items.Clear(); tabs.Items.AddRange(value.Tabs.Cast<object>().ToArray());
            tabs.SelectedIndex=Array.FindIndex(value.Tabs,t=>t.Selected);
            status.Text = "Verified native tabs / Καρτέλες: " + value.Tabs.Length +
                (value.NewButtonId == null ? " — new-tab command not exposed." : "");
        }
        async Task Run(Func<Task> action)
        {
            if (busy) return;
            busy=true; Enable();
            try { await action(); }
            catch(Exception err) { if (!dialog.IsDisposed) { Clear(); status.Text = err.Message; } }
            finally { busy=false; if (!dialog.IsDisposed) Enable(); }
        }
        async Task RefreshWindows()
        {
            Clear(); var rows=await Task.Run(ExplorerNativeTabs.ListWindows);
            if (dialog.IsDisposed) return;
            windows.Items.Clear(); windows.Items.AddRange(rows.Cast<object>().ToArray());
            if (rows.Length>0) windows.SelectedIndex=0;
            status.Text = "Choose an open Explorer window and read its tabs.";
        }
        windows.SelectedIndexChanged += (_,_)=>Clear();
        tabs.SelectedIndexChanged += (_,_)=>Enable();
        refresh.Click += async (_,_)=>await Run(RefreshWindows);
        read.Click += async (_,_)=>await Run(async()=>
        {
            var owner=(ExplorerNativeTabs.Window)windows.SelectedItem!;
            Clear(); var value=await Task.Run(()=>ExplorerNativeTabs.Read(owner));
            if(!dialog.IsDisposed) Display(value);
        });
        activate.Click += async (_,_)=>await Run(async()=>
        {
            var before=observed!; var id=((ExplorerNativeTabs.Tab)tabs.SelectedItem!).Id;
            var value=await Task.Run(()=>ExplorerNativeTabs.Activate(before,id));
            if(!dialog.IsDisposed) Display(value);
        });
        create.Click += async (_,_)=>await Run(async()=>
        {
            var before=observed!;
            var value=await Task.Run(()=>ExplorerNativeTabs.Create(before));
            if(!dialog.IsDisposed) Display(value);
        });
        closeTab.Click += async (_,_)=>await Run(async()=>
        {
            var before=observed!;
            var target=(ExplorerNativeTabs.Tab)tabs.SelectedItem!;
            if (MessageBox.Show(dialog,"Close this actual Explorer tab? / Κλείσιμο της πραγματικής καρτέλας;\n"+target.Name,
                "OPSIS — Explorer",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            var value=await Task.Run(()=>ExplorerNativeTabs.Close(before,target.Id));
            if(!dialog.IsDisposed) Display(value);
        });
        readFolder.Click += async (_,_)=>await Run(async()=>
        {
            var before=observed!;
            string folder=await Task.Run(()=>ExplorerNativeTabs.ReadSelectedFolder(before));
            if(!dialog.IsDisposed)status.Text="Actual selected tab folder / Πραγματικός φάκελος: "+folder;
        });
        navigate.Click += async (_,_)=>await Run(async()=>
        {
            var before=observed!;
            string source=await Task.Run(()=>ExplorerNativeTabs.ReadSelectedFolder(before));
            if(dialog.IsDisposed)return;
            using var picker=new FolderBrowserDialog { SelectedPath=source, ShowNewFolderButton=false };
            if(picker.ShowDialog(dialog)!=DialogResult.OK)return;
            string destination=picker.SelectedPath;
            if(!Confirm("Navigate the selected native tab? / Πλοήγηση επιλεγμένης καρτέλας;\n"+source+"\n→ "+destination))return;
            await Lifecycle(token=>ExplorerNativeTabs.NavigateReviewedTab(before,source,destination,token));
        });
        capture.Click += async (_,_)=>await Run(async()=>
        {
            var before=observed!;
            if(MessageBox.Show(dialog,"Read each native tab in order, temporarily selecting it? Only unique local folders can be saved. / Ανάγνωση των καρτελών με προσωρινή εναλλαγή;",
                "Opsis",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            var paths=await Task.Run(()=>ExplorerNativeTabs.CaptureOrderedFolders(before));
            var after=await Task.Run(()=>ExplorerNativeTabs.Read(before.Owner));
            if(dialog.IsDisposed)return;
            Display(after);
            if(!ExplorerNativeTabs.SameTabLayout(before,after) ||
                before.Tabs.Single(t=>t.Selected).Id!=after.Tabs.Single(t=>t.Selected).Id)
                throw new InvalidOperationException("Tab state changed; no folder session saved.");
            using var review=new Form { Text="Review folder session / Έλεγχος συνεδρίας", StartPosition=FormStartPosition.CenterParent,
                ClientSize=new Size(650,350), MinimizeBox=false, MaximizeBox=false };
            var list=new ListBox { Dock=DockStyle.Fill, HorizontalScrollbar=true };
            list.Items.AddRange(paths.Cast<object>().ToArray());
            var name=new ComboBox { Dock=DockStyle.Top, DropDownStyle=ComboBoxStyle.DropDown, MaxLength=60,
                AccessibleName="Named session / Ονομασία συνεδρίας" };
            name.Items.AddRange(ExplorerSessionStore.ListNamed().Cast<object>().ToArray());
            var nameHint=new Label { Dock=DockStyle.Top, Height=32, Text="Leave blank for default session / Κενό όνομα για την προεπιλεγμένη συνεδρία" };
            var save=new Button { Text="Save ordered folders / Αποθήκευση", Dock=DockStyle.Bottom, Height=36, DialogResult=DialogResult.OK };
            var cancel=new Button { Text="Cancel / Ακύρωση", Dock=DockStyle.Bottom, Height=32, DialogResult=DialogResult.Cancel };
            review.Controls.Add(list); review.Controls.Add(name); review.Controls.Add(nameHint);
            review.Controls.Add(save); review.Controls.Add(cancel);
            review.CancelButton=cancel;
            if(review.ShowDialog(dialog)!=DialogResult.OK)return;
            string requested=name.Text.Trim();
            if(requested.Length==0)
            {
                var expected=ExplorerSessionStore.Read();
                if(!Confirm("Replace the default folder session? / Αντικατάσταση προεπιλεγμένης συνεδρίας;\n"+string.Join("\n",expected)))return;
                ExplorerSessionStore.SaveReviewed(paths,expected);
            }
            else
            {
                bool exists=ExplorerSessionStore.ListNamed().Contains(requested,StringComparer.OrdinalIgnoreCase);
                if(exists)
                {
                    var expected=ExplorerSessionStore.ReadNamed(requested);
                    if(!Confirm("Replace named session / Αντικατάσταση: "+requested+"?\n\n"+string.Join("\n",expected)))return;
                    ExplorerSessionStore.ReplaceReviewedNamed(requested,paths,expected);
                }
                else ExplorerSessionStore.SaveNamed(requested,paths);
            }
            status.Text="Saved verified folder order / Αποθηκεύτηκαν "+paths.Length+" φάκελοι: "+(requested.Length==0?"Default":requested);
        });
        bool Confirm(string text) => MessageBox.Show(dialog,text,"OPSIS — Explorer",
            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
        async Task Lifecycle(Func<System.Threading.CancellationToken,ExplorerNativeTabs.LifecycleResult> work)
        {
            using var source=new System.Threading.CancellationTokenSource();
            lifecycle=source; Enable();
            try
            {
                var result=await Task.Run(()=>work(source.Token));
                if(dialog.IsDisposed)return;
                Display(result.Final);
                status.Text="Verified tab order and folders / Επιβεβαιώθηκαν: "+result.Changed.Length;
            }
            finally { lifecycle=null; }
        }
        async Task Reorder(Func<string[],int[]> choose,string question)
        {
            var before=observed!;
            if(!Confirm("Temporarily select tabs to review their folders? / Προσωρινή επιλογή καρτελών για έλεγχο φακέλων;"))return;
            var paths=await Task.Run(()=>ExplorerNativeTabs.CaptureOrderedFolders(before));
            var current=await Task.Run(()=>ExplorerNativeTabs.Read(before.Owner));
            if(dialog.IsDisposed)return;
            if(!ExplorerNativeTabs.SameState(before,current))
                throw new InvalidOperationException("Explorer tabs changed during folder review.");
            var order=choose(paths);
            var proposed=order.Select(i=>paths[i]).ToArray();
            if(!Confirm(question+"\n\n"+string.Join("\n",paths.Select((p,i)=>(i+1)+". "+p+" → "+proposed[i]))))return;
            await Lifecycle(token=>ExplorerNativeTabs.ReorderReviewedFolders(current,order,paths,token));
        }
        Task Move(int direction)
        {
            int from=tabs.SelectedIndex, to=from+direction;
            return Reorder(paths=>
            {
                var order=Enumerable.Range(0,paths.Length).ToArray();
                (order[from],order[to])=(order[to],order[from]);
                return order;
            },"Swap the folders of two tabs? Tabs and their history stay in place. / Ανταλλαγή φακέλων δύο καρτελών;");
        }
        moveLeft.Click += async (_,_)=>await Run(()=>Move(-1));
        moveRight.Click += async (_,_)=>await Run(()=>Move(1));
        group.Click += async (_,_)=>await Run(()=>Reorder(ExplorerNativeTabs.AdjacentByParentOrder,
            "Move folders so those with the same parent are adjacent? Windows has no native tab groups. / Οι φάκελοι με κοινό γονικό θα μπουν δίπλα δίπλα· τα Windows δεν έχουν εγγενείς ομάδες καρτελών."));
        restoreTabs.Click += async (_,_)=>await Run(async()=>
        {
            var before=observed!;
            using var picker=new Form { Text="Choose folder session / Επιλογή συνεδρίας", StartPosition=FormStartPosition.CenterParent,
                ClientSize=new Size(650,350), BackColor=UiTheme.PageBackground, ForeColor=UiTheme.TextPrimary };
            var names=ExplorerSessionStore.ListNamed();
            var select=new ComboBox { Dock=DockStyle.Top, DropDownStyle=ComboBoxStyle.DropDownList };
            select.Items.Add("Default / Προεπιλεγμένη"); select.Items.AddRange(names.Cast<object>().ToArray());
            var folders=new CheckedListBox { Dock=DockStyle.Fill, CheckOnClick=true, HorizontalScrollbar=true };
            var append=new Button { Dock=DockStyle.Bottom, Height=40, Text="Append checked folders / Προσθήκη επιλεγμένων", DialogResult=DialogResult.OK };
            void LoadFolders()
            {
                folders.Items.Clear();
                try
                {
                    var paths=select.SelectedIndex<=0?ExplorerSessionStore.Read():ExplorerSessionStore.ReadNamed(names[select.SelectedIndex-1]);
                    foreach(var path in paths)folders.Items.Add(path,true);
                    append.Enabled=paths.Length>0;
                }
                catch(Exception error){append.Enabled=false;MessageBox.Show(picker,error.Message,"Opsis");}
            }
            select.SelectedIndexChanged+=(_,_)=>LoadFolders();
            var missingOnly=new CheckBox { Dock=DockStyle.Bottom, Height=34, Checked=false,
                Text="Skip already open folders (read existing tabs) / Παράλειψη ανοικτών φακέλων",
                Enabled=before.Tabs.Length<=ExplorerNativeTabs.MaximumLifecycleTabs };
            picker.Controls.Add(folders);picker.Controls.Add(select);picker.Controls.Add(missingOnly);picker.Controls.Add(append);
            select.SelectedIndex=0;
            if(picker.ShowDialog(dialog)!=DialogResult.OK)return;
            var checkedPaths=folders.CheckedItems.Cast<string>().ToArray();
            if(checkedPaths.Length is <1 or >ExplorerNativeTabs.MaximumLifecycleTabs)
                throw new InvalidOperationException("Select 1–"+ExplorerNativeTabs.MaximumLifecycleTabs+" folders.");
            if(missingOnly.Checked)
            {
                if(!Confirm("Read existing tab folders by briefly selecting each tab? / Ανάγνωση των ανοικτών καρτελών;"))return;
                var currentFolders=await Task.Run(()=>ExplorerNativeTabs.CaptureOrderedFolders(before));
                var after=await Task.Run(()=>ExplorerNativeTabs.Read(before.Owner));
                if(!ExplorerNativeTabs.SameState(before,after))
                    throw new InvalidOperationException("Explorer tabs changed during folder review.");
                before=after;
                checkedPaths=ExplorerNativeTabs.MissingFolders(checkedPaths,currentFolders);
                if(checkedPaths.Length==0){Display(after);status.Text="All requested folders are already open.";return;}
            }
            if(!Confirm("Append "+checkedPaths.Length+" saved folders as new tabs of this window? / Προσθήκη ως νέες καρτέλες;\n"+string.Join("\n",checkedPaths)))return;
            await Lifecycle(token=>ExplorerNativeTabs.RestoreTabs(before,checkedPaths,token));
        });
        cancelTabs.Click += (_,_)=>lifecycle?.Cancel();
        dialog.FormClosing += (_,e)=>{ if(busy && e.CloseReason==CloseReason.UserClosing) e.Cancel=true; };
        dialog.Shown += async (_,_)=>await Run(RefreshWindows);
        Enable(); dialog.ShowDialog(this);
    }

    private void ShowNativeSelection()
    {
        using var dialog = new Form { Text = "Native Explorer selection / Επιλογή αρχείων", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(640, 430), MinimumSize = new Size(520, 360), BackColor = UiTheme.PageBackground, ForeColor = UiTheme.TextPrimary };
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(12) };
        dialog.Controls.Add(panel);
        panel.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(570,0), Text = "Read and change selection in one actual open local Explorer folder. Enter a direct filename or folder name. No files are opened, renamed or deleted." });
        var folders = new ComboBox { Width = 560, DropDownStyle = ComboBoxStyle.DropDownList };
        var name = new TextBox { Width = 420, MaxLength = 255 };
        var list = new ListBox { Width = 560, Height = 145, HorizontalScrollbar = true };
        var refresh = new Button { Text = "Refresh folders", AutoSize = true };
        var read = new Button { Text = "Read selection", AutoSize = true };
        var select = new Button { Text = "Select item", AutoSize = true };
        var deselect = new Button { Text = "Deselect item", AutoSize = true };
        var status = new Label { AutoSize = true, MaximumSize = new Size(570,0) };
        panel.Controls.Add(folders); panel.Controls.Add(name); panel.Controls.Add(list);
        var actions = new FlowLayoutPanel { AutoSize = true, Width = 570, WrapContents = true };
        actions.Controls.AddRange([refresh, read, select, deselect]); panel.Controls.Add(actions); panel.Controls.Add(status);
        bool busy = false; string[]? observed = null;
        void Enable()
        {
            folders.Enabled = name.Enabled = list.Enabled = refresh.Enabled = !busy;
            read.Enabled = !busy && folders.SelectedItem is string;
            bool valid = !busy && observed != null && ExplorerSessionStore.ValidNativeChildName(name.Text);
            bool already = observed?.Contains(name.Text,StringComparer.OrdinalIgnoreCase) == true;
            select.Enabled = valid && !already;
            deselect.Enabled = valid && already;
        }
        void ShowItems(string[] items)
        {
            observed = items; list.Items.Clear(); list.Items.AddRange(items.Cast<object>().ToArray());
            status.Text = "Verified selected items: " + items.Length;
        }
        async Task Run(Func<Task> action)
        {
            busy = true; Enable();
            try { await action(); }
            catch (Exception ex) { observed = null; status.Text = ex.Message + " Refresh before retrying."; }
            finally { busy = false; Enable(); }
        }
        async Task RefreshFolders()
        {
            var paths = await Task.Run(ExplorerSessionStore.Capture);
            observed = null; list.Items.Clear(); folders.Items.Clear(); folders.Items.AddRange(paths.Cast<object>().ToArray());
            if (paths.Length > 0) folders.SelectedIndex = 0;
            status.Text = paths.Length == 0 ? "No local Explorer folders detected." : "Choose a folder and read selection.";
        }
        async Task Change(bool selected)
        {
            string folder = (string)folders.SelectedItem!, child = name.Text;
            bool expected = observed!.Contains(child,StringComparer.OrdinalIgnoreCase);
            ShowItems(await Task.Run(() => ExplorerSessionStore.SetNativeSelection(folder,child,selected,expected)));
        }
        folders.SelectedIndexChanged += (_,_) => { observed = null; list.Items.Clear(); Enable(); };
        name.TextChanged += (_,_) => Enable();
        list.SelectedIndexChanged += (_,_) => { if (list.SelectedItem is string item) name.Text = item; };
        refresh.Click += async (_,_) => await Run(RefreshFolders);
        read.Click += async (_,_) => await Run(async () => { string folder = (string)folders.SelectedItem!; ShowItems(await Task.Run(() => ExplorerSessionStore.ReadNativeSelection(folder))); });
        select.Click += async (_,_) => await Run(() => Change(true));
        deselect.Click += async (_,_) => await Run(() => Change(false));
        dialog.FormClosing += (_,e) => { if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
        dialog.Shown += async (_,_) => await Run(RefreshFolders);
        Enable(); dialog.ShowDialog(this);
    }

    private void ShowLiveView()
    {
        using var dialog = new Form { Text = "Native Explorer folder view", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(640, 380), MinimumSize = new Size(520, 350),
            BackColor = UiTheme.PageBackground, ForeColor = UiTheme.TextPrimary };
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(12) };
        dialog.Controls.Add(panel);
        panel.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(580,0),
            Text = "Changes the actual open local Explorer folder via Windows Shell automation. Open one view of the folder. Unsupported originals remain read-only. Undo applies to the selected property in this dialog, not a command-bar or tab replacement." });
        var folders = new ComboBox { Width = 560, DropDownStyle = ComboBoxStyle.DropDownList };
        var properties = new ComboBox { Width = 280, DropDownStyle = ComboBoxStyle.DropDownList };
        properties.Items.AddRange(new object[] { "View mode", "Icon size", "Sort columns", "Group by" });
        var values = new ComboBox { Width = 420, DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Value" };
        var refresh = new Button { AutoSize = true, Text = "Refresh open folders" };
        var read = new Button { AutoSize = true, Text = "Read native value" };
        var apply = new Button { AutoSize = true, Text = "Apply selected value" };
        var undo = new Button { AutoSize = true, Text = "Undo original value" };
        var navigate = new Button { AutoSize = true, Text = "Navigate folder / Μετάβαση" };
        var status = new Label { AutoSize = true, MaximumSize = new Size(570,0), Text = "Select an open folder and read its actual view." };
        panel.Controls.Add(folders); panel.Controls.Add(properties); panel.Controls.Add(values);
        var actions = new FlowLayoutPanel { AutoSize = true, Width = 570, WrapContents = true };
        actions.Controls.AddRange([refresh, read, apply, undo, navigate]); panel.Controls.Add(actions); panel.Controls.Add(status);
        bool busy = false; string? observed = null;
        var originals = new Dictionary<(string Folder, string Property), string>();
        string Property() => properties.SelectedIndex switch { 0 => "Mode", 1 => "IconSize", 2 => "SortColumns", 3 => "GroupBy", _ => "" };
        bool Valid(string value) => Property() == "Mode" ? int.TryParse(value,out int n) && ExplorerSessionStore.ValidNativeViewMode(n) : ExplorerSessionStore.ValidNativeDetail(Property(),value);
        string? Original() => folders.SelectedItem is string folder && originals.TryGetValue((folder,Property()),out var original) ? original : null;
        void Enable()
        {
            folders.Enabled = properties.Enabled = values.Enabled = refresh.Enabled = !busy;
            read.Enabled = !busy && folders.SelectedItem is string && properties.SelectedIndex >= 0;
            navigate.Enabled = !busy && folders.SelectedItem is string;
            apply.Enabled = !busy && observed != null && Valid(observed) && values.SelectedItem is KeyValuePair<string,string> choice && Valid(choice.Key);
            undo.Enabled = !busy && observed != null && Valid(observed) && Original() is string original && Valid(original) && original != observed;
        }
        void Populate()
        {
            values.Items.Clear();
            void Add(string key, string label) => values.Items.Add(new KeyValuePair<string,string>(key,label));
            if (Property() == "Mode")
            {
                string[] modes = { "Icons", "Small icons", "List", "Details", "Thumbnails", "Tiles", "Thumbstrip", "Content" };
                for (int k = 0; k < modes.Length; k++) Add((k+1).ToString(),modes[k]);
            }
            else if (Property() == "IconSize")
                foreach (int size in new[] {16,24,32,48,64,96,128,192,256}) Add(size.ToString(),size+" px");
            else
            {
                var columns = new[] { ("System.ItemNameDisplay","Name"),("System.DateModified","Date modified"),("System.ItemTypeText","Type"),("System.Size","Size"),("System.DateCreated","Date created") };
                if (Property() == "GroupBy") Add("System.Null","None");
                foreach (var column in columns)
                    if (Property() == "GroupBy") Add(column.Item1,column.Item2);
                    else { Add("prop:"+column.Item1+";",column.Item2+" ascending"); Add("prop:-"+column.Item1+";",column.Item2+" descending"); }
            }
        }
        void SelectValue(string actual)
        {
            for (int k=0;k<values.Items.Count;k++)
                if (values.Items[k] is KeyValuePair<string,string> item && item.Key == actual) { values.SelectedIndex=k; return; }
            values.SelectedIndex=-1;
        }
        async Task Run(Func<Task> action)
        {
            busy = true; Enable();
            try { await action(); }
            catch (Exception ex) { observed = null; status.Text = ex.Message + " Re-read before retrying; an in-flight Shell call may finish later."; }
            finally { busy = false; Enable(); }
        }
        async Task ReadFolders()
        {
            var paths = await Task.Run(ExplorerSessionStore.Capture);
            folders.Items.Clear(); folders.Items.AddRange(paths.Cast<object>().ToArray());
            if (folders.Items.Count > 0) folders.SelectedIndex = 0;
            status.Text = paths.Length == 0 ? "No local Explorer folders detected." : "Select a folder and read its native value.";
        }
        folders.SelectedIndexChanged += (_, _) => { observed = null; values.SelectedIndex = -1; Enable(); };
        properties.SelectedIndexChanged += (_, _) => { observed = null; Populate(); Enable(); };
        values.SelectedIndexChanged += (_, _) => Enable();
        refresh.Click += async (_, _) => await Run(ReadFolders);
        read.Click += async (_, _) => await Run(async () =>
        {
            string folder = (string)folders.SelectedItem!, property = Property();
            string current = await Task.Run(() => property == "Mode" ? ExplorerSessionStore.ReadNativeViewMode(folder).ToString() : ExplorerSessionStore.ReadNativeDetail(folder,property));
            originals.TryAdd((folder,property),current);
            observed = current; SelectValue(current);
            status.Text = "Native value: " + current + (Valid(current) ? "" : " — unsupported original, read-only.");
        });
        async Task Change(string requested)
        {
            string folder = (string)folders.SelectedItem!, property = Property(), expected = observed!;
            string actual = await Task.Run(() => property == "Mode" ? ExplorerSessionStore.ApplyNativeViewMode(folder,int.Parse(expected),int.Parse(requested)).ToString() : ExplorerSessionStore.ApplyNativeDetail(folder,property,expected,requested));
            observed = actual; SelectValue(actual);
            status.Text = "Verified native value: " + actual;
        }
        apply.Click += async (_, _) => await Run(() => Change(((KeyValuePair<string,string>)values.SelectedItem!).Key));
        undo.Click += async (_, _) => await Run(() => Change(Original()!));
        navigate.Click += async (_,_) =>
        {
            string source=(string)folders.SelectedItem!;
            using var picker=new FolderBrowserDialog { Description="Choose target local folder / Επιλέξτε φάκελο", SelectedPath=source };
            if(picker.ShowDialog(dialog)!=DialogResult.OK)return;
            string destination=picker.SelectedPath;
            if(MessageBox.Show(dialog,"Navigate the actual Explorer folder view? / Μετάβαση στον πραγματικό Explorer;\n"+source+" → "+destination,
                "Opsis",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            await Run(async()=>
            {
                string actual=await Task.Run(()=>ExplorerSessionStore.NavigateNativeFolder(source,destination));
                observed=null; values.SelectedIndex=-1;
                await ReadFolders();
                for(int k=0;k<folders.Items.Count;k++)
                    if(folders.Items[k] is string path && ExplorerSessionStore.MatchesCapturedFolder(actual,path))
                    { folders.SelectedIndex=k; break; }
                status.Text="Verified actual Explorer location / Επιβεβαιωμένη διαδρομή: "+actual;
            });
        };
        dialog.FormClosing += (_, e) => { if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
        dialog.Shown += async (_, _) => await Run(ReadFolders);
        properties.SelectedIndex=0;
        Enable(); dialog.ShowDialog(this);
    }

    private void LoadValues()
    {
        try
        {
            _observed = null;
            var values = ExplorerViewProfiles.ReadOptions();
            if (values.Any(p => !ExplorerViewProfiles.IsValid(p.Key,p.Value)))
                throw new InvalidOperationException("Unsupported current Explorer setting. Review in Windows Folder Options.");
            _extensions.Checked = values["HideFileExt"] == 0;
            _hidden.Checked = values["Hidden"] == 1;
            _compact.Checked = values["UseCompactMode"] == 1;
            _statusBar.Checked = values["ShowStatusBar"] == 1;
            _sync.Checked = values["ShowSyncProviderNotifications"] == 1;
            _handlers.Checked = values["ShowPreviewHandlers"] == 1;
            _home.SelectedIndex = values["LaunchTo"] == 1 ? 0 : 1;
            _observed = values;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Opsis Explorer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { _previewStateChanged?.Invoke(); }
    }
}
