using MotionDesk.Services;
using Opsis.UI;

namespace MotionDesk.UI;

internal enum HelpSection { Instructions, License, History }

internal sealed class HelpForm : OpsisWindow
{
    private static HelpForm? _open;
    private readonly TabControl _tabs = new() { Name = "HelpTabs", Dock = DockStyle.Fill };
    private readonly TabPage _licensePage;
    private readonly TabPage _historyPage;
    private readonly IReadOnlyList<(string Version, string Date)> _history;
    private readonly RichTextBox _instructions;
    private readonly RichTextBox _license;
    private readonly ListBox _versionPicker = new()
    {
        Name = "HistoryVersionPicker", Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false
    };
    private readonly RichTextBox _notes;
    private readonly TextBox _search = new() { Name = "HelpSearch", Width = 320, MaxLength = 100 };
    private readonly Label _searchHint = new() { AutoSize = true, Padding = new Padding(8, 6, 0, 0) };
    private readonly Label _contextHint = new() { Name = "HelpContext", Dock = DockStyle.Fill,
        AutoEllipsis = true, Padding = new Padding(12, 3, 12, 3), Visible = false };
    private bool _instructionsOnly;
    private bool _licenseLoaded;
    private bool _settingContext;
    private string _lastQuery = "";
    private int _matchIndex = -1;
    private sealed record HelpMatch(int Tab, int Version, int Offset, int Length);

    internal static void ShowSingle(IWin32Window? owner, IReadOnlyList<(string Version, string Date)> history,
        HelpSection section = HelpSection.Instructions, string? query = null, string? controlTopic = null, string? description = null)
    {
        if (_open is { IsDisposed: false } existing)
        {
            existing._tabs.SelectedIndex = (int)section;
            existing.ShowContextualHelp(query, controlTopic, description);
            if (existing.WindowState == FormWindowState.Minimized) existing.WindowState = FormWindowState.Normal;
            existing.Activate();
            return;
        }
        var form = new HelpForm(history, section);
        _open = form;
        form.ShowContextualHelp(query, controlTopic, description);
        form.FormClosed += (_, _) => _open = null;
        if (owner == null) form.Show();
        else form.Show(owner);
    }

    private static string CleanContext(string? value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var clean = new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length > limit ? clean[..limit] : clean;
    }

    // Never use edit-box text, selected values, paths or typed queries as help topics.
    internal static string ControlTopic(Control? control)
    {
        if (control == null) return "";
        var name = CleanContext(control.AccessibleName, 100);
        if (name.Length != 0) return name;
        if (control is ButtonBase)
        {
            name = CleanContext(control.Text, 100);
            if (name.Length != 0) return name;
        }
        name = CleanContext(control.Name, 100);
        if (name.Length != 0) return name;
        // A composite editor may focus an unnamed internal text box. Use only
        // explicitly authored accessibility metadata on its nearest ancestor,
        // never the ancestor's Text, selected value, Tag or arbitrary data.
        for (var parent = control.Parent; parent != null && parent is not Form; parent = parent.Parent)
        {
            name = CleanContext(parent.AccessibleName, 100);
            if (name.Length != 0) return name;
        }
        return "";
    }

    internal static string ControlDescription(Control? control)
    {
        for (var current = control; current != null && current is not Form; current = current.Parent)
        {
            var description = CleanContext(current.AccessibleDescription, 240);
            if (description.Length != 0) return description;
            // Named controls are independent topics; only unnamed internals
            // inherit a composite owner's authored accessibility description.
            if (!string.IsNullOrWhiteSpace(current.AccessibleName) ||
                !string.IsNullOrWhiteSpace(current.Name)) break;
        }
        return "";
    }

    private void ShowContextualHelp(string? page, string? topic, string? description)
    {
        page = CleanContext(page, 80);
        topic = CleanContext(topic, 100);
        description = CleanContext(description, 240);
        _instructionsOnly = page.Length != 0 || topic.Length != 0;
        _contextHint.Visible = _instructionsOnly;
        _contextHint.Text = _instructionsOnly ? MainWindow.StudioText(
            $"Page: {page} · Control: {topic}", $"Σελίδα: {page} · Στοιχείο: {topic}") +
            (description.Length == 0 ? "" : Environment.NewLine + description) : "";
        _contextHint.AccessibleName = _contextHint.Text;
        // The F1 route searches instructions only; never jumps to a licence or old release note.
        string chosen = topic;
        if (chosen.Length == 0 || !SearchLanguage.Matches(_instructions.Text, chosen)) chosen = page;
        _settingContext = true;
        try { _search.Text = chosen; }
        finally { _settingContext = false; }
        _lastQuery = "";
        _matchIndex = -1;
        if (_instructionsOnly)
        {
            _tabs.SelectedIndex = (int)HelpSection.Instructions;
            _instructions.Select(0, 0);
            Search(chosen);
        }
        else _searchHint.Text = MainWindow.StudioText("Enter a topic or word; F3 finds again", "Γράψε θέμα ή λέξη· F3 για νέα αναζήτηση");
    }

    internal static void SavePreview(string png, IReadOnlyList<(string Version, string Date)> history, int tab)
    {
        var section = tab switch { 1 => HelpSection.History, 2 => HelpSection.License, _ => HelpSection.Instructions };
        using var form = new HelpForm(history, section) { StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000) };
        form.Show();
        form.PerformLayout();
        Application.DoEvents();
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
        bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
    }

    private HelpForm(IReadOnlyList<(string Version, string Date)> history, HelpSection section)
    {
        _history = history;
        Name = "OpsisHelp";
        Text = $"Opsis - Desktop Customization {AppVersion.Label} · {LocalizationManager.T("Help.Title")}";
        Icon = AppWindowIcon.Value;
        ShowIcon = true;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(810, 660);
        MinimumSize = new Size(735, 410);
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Close();
            if (e.KeyCode == Keys.F3) { Search(_search.Text, advance: true); e.Handled = true; e.SuppressKeyPress = true; }
        };

        _instructions = CreateReader("HelpInstructions");
        _instructions.Text = (LocalizationManager.T("Welcome.Body") + "\n\n" + LocalizationManager.T("About.InstructionsList") + "\n\n" +
            LocalizationManager.T("About.ShortcutsList")).Replace("\\n", "\n");
        // Each section has both translated guidance and searchable feature keys.
        // F1 from the host jumps straight to the topic for the active page.
        _instructions.AppendText("\n\n" + string.Join("\n\n", new[]
        {
            "Dashboard · Overview / Αρχική: system information and quick actions · σύστημα και γρήγορες ενέργειες.",
            "Wallpaper · Weather / Φόντο: configure weather, animated wallpaper and scene selection · καιρός, κινούμενο φόντο και τοπία.",
            "DeskZones · Windows / Ζώνες: pick a template, export or import JSON after preview · διάταξη παραθύρων, εξαγωγή και εισαγωγή JSON.",
            "DeskContainers · Files / Αρχεία: group desktop items into containers · ομαδοποίηση εικονιδίων σε containers.",
            "Widgets · Ρολόι και καιρός: add and arrange desktop widgets · προσθήκη και στοίχιση widget.",
            "Theme · Appearance / Θέμα: change palette and preview high contrast · ρύθμιση χρωμάτων και αντίθεσης.",
            "Settings · Ρυθμίσεις: language, scale, permissions and application options · γλώσσα, κλίμακα και άδειες.",
            "Performance · Απόδοση: tune effects and use optional local diagnostics · ρύθμιση εφέ και τοπικά διαγνωστικά.",
            "Automation · Αυτοματισμός: define profiles and triggers · ορισμός προφίλ και κανόνων.",
            "Profiles · Προφίλ: save and restore personal desktop profiles · αποθήκευση και ανάκτηση.",
            "DeskStrip · Dock / Γραμμή: pin commands and organise the strip · οργάνωση γραμμής εφαρμογών.",
            "DeskMusicVisualizer · Audio / Ήχος: configure audio visualisations · ρύθμιση οπτικοποίησης μουσικής.",
            "Personalization · Εξατομίκευση: choose a category · επίλεξε κατηγορία.",
            MainWindow.StudioText("Personalization / appearance: choose a theme, accent and visual materials; preview before applying.", "Personalization / appearance: επίλεξε θέμα, χρώμα έμφασης και υλικά· προεπισκόπηση πριν την εφαρμογή."),
            MainWindow.StudioText("Personalization / start-taskbar: choose Start and taskbar preferences; native and Opsis replacement options are distinct.", "Personalization / start-taskbar: ρυθμίσεις Έναρξης και taskbar· οι εγγενείς επιλογές διαφέρουν από την taskbar του Opsis."),
            MainWindow.StudioText("Personalization / explorer: change supported Explorer preferences and use restore to recover original values.", "Personalization / explorer: αλλαγή υποστηριζόμενων επιλογών Explorer και επαναφορά αρχικών τιμών."),
            MainWindow.StudioText("Personalization / desktop: desktop effects and window switching; optional services can be suspended in the tray.", "Personalization / desktop: εφέ και εναλλαγή παραθύρων· αναστολή προαιρετικών υπηρεσιών από το tray."),
            MainWindow.StudioText("Personalization / shell: review shell and menu changes; Windows compatibility holds may block writes.", "Personalization / shell: έλεγχος αλλαγών shell και μενού· η συμβατότητα Windows μπορεί να εμποδίσει εγγραφές."),
            MainWindow.StudioText("Personalization / wallpaper-widgets: configure desktop scenes and widgets; reduced startup defers optional owners.", "Personalization / wallpaper-widgets: φόντα και widgets· η μειωμένη εκκίνηση αναβάλλει προαιρετικές υπηρεσίες."),
            MainWindow.StudioText("Personalization / automation: review profile and automation triggers before enabling them.", "Personalization / automation: έλεγξε προφίλ και κανόνες αυτοματισμού πριν την ενεργοποίηση."),
            MainWindow.StudioText("Personalization / ecosystem: review package source, availability and permissions before importing or approving.", "Personalization / ecosystem: έλεγξε προέλευση, διαθεσιμότητα και άδειες πριν την εισαγωγή ή έγκριση."),
            MainWindow.StudioText("Personalization / recovery: create a backup before major changes; restore only the intended settings.", "Personalization / recovery: δημιουργία αντιγράφου πριν σημαντικές αλλαγές· επαναφορά μόνο επιλεγμένων ρυθμίσεων."),
            "Choose folder colour / Επιλογή χρώματος φακέλου: select a local folder and colour. IconAtlas stores the original icon configuration before applying the generated icon. Use Restore original folder icon / Επαναφορά αρχικού εικονιδίου φακέλου to restore; unsupported or externally changed folders may be refused.",
            "DeskFlip / Flip 3D / Thumbnail grid / Compact list: Ctrl+Alt+F forward, Ctrl+Alt+Shift+J reverse; optional Alt+Tab and Win+Tab pairs require Windows registration. Enter selects, Esc cancels. Restore Windows shortcuts / Επαναφορά συντομεύσεων Windows.",
            "Custom colour / Custom color / Προσαρμοσμένο χρώμα / Accent / From wallpaper: the accent chooser checks 4.5:1 text contrast against the current Opsis page background and offers an adjusted colour before saving. It does not certify every Windows surface.",
            "Plugin approval / Έγκριση πρόσθετου: read the DLL names, publishers, signature results and capabilities before approving. Offline signature verification does not check revocation; in-process DLLs are not sandboxed.",
            "About · Information / Πληροφορίες: version, licences and updates · εκδόσεις και ενημερώσεις."
        }));
        // Practical paths use existing page identities and commands, not proposed features.
        _instructions.AppendText("\n\n" + MainWindow.StudioText(
            "FIRST STEPS\n1. Open a category in the sidebar. Use Ctrl+K to search functions and settings.\n2. Select a control and press F1 for contextual help.\n3. Read any unavailable-action explanation before enabling an optional feature.\n\n" +
            "CONTAINERS — DESKTOP FILES\n1. Open DeskContainers, or right-click the Opsis tray icon and open its Containers submenu.\n2. Choose New container, New note or New portal. Drag files into a data container to add references; removing a reference does not delete the file.\n3. Use the container menu for its settings. Ctrl+Alt+Shift+H toggles container visibility; Ctrl+` opens Spot Search if the shortcut is available.\n4. Use Backup now or Snapshots in the tray before major layout changes. Restore icons is available in the same menu.\n\n" +
            "WINDOW SWITCHING\n1. Open Personalization and locate DeskFlip.\n2. Choose Flip 3D, Thumbnail grid or Compact list.\n3. Ctrl+Alt+F opens/cycles forward; Ctrl+Alt+Shift+J reverses, if registered. Tab/Shift+Tab, arrows and mouse navigate; Enter selects, Esc cancels.\n4. Choose separate styles for the Alt+Tab pair and Win+Tab pair. Try each pair independently for this session; both directions must register or neither stays enabled. Alternatively choose Try Win+Shift+Tab only to preserve native Win+Tab and use DeskFlip in reverse; restore the current Win mode before changing it. Alt release selects; Win mode uses Enter. Windows may refuse reserved chords (1409).\n5. Restore each pair or all Windows shortcuts from Personalization; tray provides separate restore actions. Opening Windows Task View restores Win+Tab first; virtual desktops remain accessible. Normal registration uses no hook. Experimental reserved Alt/Win Tab remapping is separately opt-in and session-only; it filters only the selected Tab chords, stores no typing, and is not certified for physical keyboard use. Restore the current mode before enabling it. Win+Tab may interact with Start; restore if needed. No permanent Windows change.\n\n" +
            "HELP AND HISTORY\nOpen About → Help, then History to read changes by version. Plugin availability and compatibility are shown separately in About. Experimental or planned functions are not presented as available.",
            "ΠΡΩΤΑ ΒΗΜΑΤΑ\n1. Άνοιξε μια κατηγορία από το πλευρικό μενού. Με Ctrl+K αναζήτησε λειτουργίες και ρυθμίσεις.\n2. Επίλεξε ένα στοιχείο και πάτησε F1 για σχετική βοήθεια.\n3. Διάβασε την αιτία μη διαθεσιμότητας πριν ενεργοποιήσεις προαιρετική λειτουργία.\n\n" +
            "DESKCONTAINERS — ΑΡΧΕΙΑ ΕΠΙΦΑΝΕΙΑΣ\n1. Άνοιξε την καρτέλα Containers ή το αντίστοιχο υπομενού με δεξί κλικ στο tray.\n2. Δημιούργησε container, σημείωση ή portal φακέλου. Σύρε αρχεία σε container δεδομένων για να προσθέσεις αναφορές. Η αφαίρεση αναφοράς δεν διαγράφει το αρχείο.\n3. Χρησιμοποίησε το μενού του container για τις ρυθμίσεις του. Ctrl+Alt+Shift+H για απόκρυψη/εμφάνιση, Ctrl+` για Spot Search αν είναι διαθέσιμη η συντόμευση.\n4. Χρησιμοποίησε το αντίγραφο ασφαλείας ή τα στιγμιότυπα διάταξης από το tray πριν από μεγάλες αλλαγές. Η επαναφορά εικονιδίων βρίσκεται στο ίδιο μενού.\n\n" +
            "DESKFLIP — ΕΝΑΛΛΑΓΗ ΠΑΡΑΘΥΡΩΝ\n1. Άνοιξε την Εξατομίκευση και εντόπισε το DeskFlip.\n2. Επίλεξε Flip 3D, Thumbnail grid ή Compact list.\n3. Ctrl+Alt+F εμπρός, Ctrl+Alt+Shift+J πίσω, εφόσον καταχωρήθηκαν. Tab/Shift+Tab, βέλη και ποντίκι για πλοήγηση· Enter για επιλογή, Esc για ακύρωση.\n4. Επιλέξτε χωριστή εμφάνιση για κάθε ζεύγος Alt+Tab και Win+Tab. Δοκιμάστε κάθε ζεύγος ανεξάρτητα για τη συνεδρία· απαιτούνται και οι δύο καταχωρίσεις. Εναλλακτικά δοκιμάστε μόνο Win+Shift+Tab: το Win+Tab παραμένει εγγενές. Επαναφέρετε την τρέχουσα λειτουργία Win πριν την αλλαγή. Αφήστε Alt για επιλογή, ενώ στη λειτουργία Win πατήστε Enter. Τα Windows μπορεί να αρνηθούν δεσμευμένες συντομεύσεις (1409).\n5. Επαναφορά κάθε ζεύγους ή όλων από την Εξατομίκευση, χωριστή επαναφορά από το tray. Η προβολή εργασιών Windows επαναφέρει πρώτα το Win+Tab· οι εικονικές επιφάνειες παραμένουν προσβάσιμες. Η κανονική καταχώριση δεν χρησιμοποιεί hook. Η πειραματική αντιστοίχιση δεσμευμένων Alt/Win+Tab ενεργοποιείται χωριστά μόνο για τη συνεδρία, φιλτράρει τις επιλεγμένες συντομεύσεις Tab και δεν καταγράφει πληκτρολόγηση. Δεν έχει πιστοποιηθεί με φυσικό πληκτρολόγιο. Επαναφέρετε πρώτα την τρέχουσα λειτουργία· αν εμφανιστεί το Start ή άλλη αστοχία, επαναφέρετε. Χωρίς μόνιμη αλλαγή Windows.\n\n" +
            "ΒΟΗΘΕΙΑ ΚΑΙ ΙΣΤΟΡΙΚΟ\nΣχετικά → Βοήθεια → Ιστορικό για αλλαγές ανά έκδοση. Η διαθεσιμότητα και συμβατότητα προσθέτων εμφανίζεται χωριστά στα Σχετικά. Οι πειραματικές ή σχεδιαζόμενες λειτουργίες δεν παρουσιάζονται ως διαθέσιμες."));
        _license = CreateReader("HelpLicense");
        _notes = CreateReader("HistoryNotes");
        _notes.AccessibleName = LocalizationManager.T("Help.TabHistory");
        _versionPicker.AccessibleName = LocalizationManager.T("VersionHistory.VersionPrefix");
        _versionPicker.Font = UiTheme.FontBody;
        _versionPicker.SelectedIndexChanged += (_, _) => ReadSelectedNotes();

        var instructionsPage = CreatePage("Help.TabInstructions", _instructions);
        var licenseLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(4) };
        licenseLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        licenseLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        licenseLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        licenseLayout.Controls.Add(new Label { Text = MainWindow.StudioText("License and credits", "Άδεια χρήσης και αναφορές"),
            Font = UiTheme.FontSubheading, AutoSize = true, Margin = new Padding(0, 0, 0, 8) }, 0, 0);
        licenseLayout.Controls.Add(new Label { Text = LocalizationManager.T("About.LicenseSummary"),
            AutoSize = true, MaximumSize = new Size(640, 0), Margin = new Padding(0, 0, 0, 12) }, 0, 1);
        licenseLayout.Controls.Add(_license, 0, 2);
        _licensePage = CreatePage("Help.TabLicense", licenseLayout);
        var historyLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1
        };
        historyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 27));
        historyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 73));
        _versionPicker.Margin = new Padding(0, 0, 13, 0);
        _notes.Margin = new Padding(0);
        historyLayout.Controls.Add(_versionPicker, 0, 0);
        historyLayout.Controls.Add(_notes, 1, 0);
        _historyPage = CreatePage("Help.TabHistory", historyLayout);
        _historyPage.Name = "HelpHistory";

        _tabs.Font = UiTheme.FontBody;
        _tabs.Padding = new Point(18, 8);
        MainWindow.StyleStudioTabs(_tabs);
        _tabs.TabPages.AddRange([instructionsPage, _licensePage, _historyPage]);
        _tabs.SelectedIndexChanged += (_, _) => LoadActivePage();
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _contextHint.Font = UiTheme.FontBody;
        var findRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Padding = new Padding(12,7,12,2) };
        findRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        findRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        _search.PlaceholderText = MainWindow.StudioText("Search help (Greeklish supported)", "Αναζήτηση βοήθειας (και Greeklish)");
        _search.AccessibleName = _search.PlaceholderText;
        _search.Font = UiTheme.FontBody;
        _search.BorderStyle = BorderStyle.FixedSingle;
        _search.Height = 30;
        _search.TextChanged += (_, _) => { if (!_settingContext) { _instructionsOnly = false; Search(_search.Text); } };
        _searchHint.Text = MainWindow.StudioText("Enter a topic or word; F3 finds again", "Γράψε θέμα ή λέξη· F3 για νέα αναζήτηση");
        _searchHint.Font = UiTheme.FontBody;
        _search.Dock = DockStyle.Fill;
        _searchHint.Dock = DockStyle.Fill;
        _searchHint.TextAlign = ContentAlignment.MiddleLeft;
        _searchHint.AutoEllipsis = true;
        findRow.Controls.Add(_search,0,0);
        findRow.Controls.Add(_searchHint,1,0);
        findRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var guide = new Opsis.UI.FlatButton { Name = "help-welcome-guide", Text = LocalizationManager.T("Tray.Welcome"), AutoSize = true, Height = 30 };
        guide.Click += (_, _) =>
        {
            var main = Owner as MainWindow ?? Application.OpenForms.OfType<MainWindow>().FirstOrDefault();
            if (main == null) return;
            Close();
            main.ShowWelcomeGuide();
        };
        findRow.Controls.Add(guide,2,0);
        root.Controls.Add(findRow, 0, 0);
        root.Controls.Add(_contextHint, 0, 1);
        root.Controls.Add(_tabs, 0, 2);
        Controls.Add(root);
        MainWindow.StyleStudioInputs(root);
        _tabs.SelectedIndex = (int)section;
        LoadActivePage();
        Recolour();
        OpsisTheme.Changed += Recolour;
        Disposed += (_, _) => OpsisTheme.Changed -= Recolour;
    }

    private void Search(string? query, bool advance = false)
    {
        query = query?.Trim() ?? "";
        if (query.Length == 0)
        {
            _lastQuery = "";
            _matchIndex = -1;
            return;
        }
        var matches = new List<HelpMatch>();
        void Collect(string content, int tab, int version = -1)
        {
            int offset = 0;
            foreach (var line in content.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.Length > 0 && SearchLanguage.Matches(line, query))
                    matches.Add(new HelpMatch(tab, version, offset, line.Length));
                offset += line.Length + 1;
            }
        }
        Collect(_instructions.Text, 0);
        // Contextual F1 remains within instructions. Manual searches retain all tabs.
        if (!_instructionsOnly)
        {
            for (int i = 0; i < _history.Count; i++)
                Collect(FormatHistoryNotes(i), 2, i);
            if (!_licenseLoaded)
            {
                _license.Text = ReadLegalText();
                _licenseLoaded = true;
            }
            Collect(_license.Text, 1);
        }
        if (matches.Count == 0)
        {
            _lastQuery = query;
            _matchIndex = -1;
            _searchHint.Text = MainWindow.StudioText("No matching help topic", "Δεν βρέθηκε αντίστοιχο θέμα");
            return;
        }
        _matchIndex = advance && string.Equals(query, _lastQuery, StringComparison.OrdinalIgnoreCase)
            ? (_matchIndex + 1) % matches.Count : 0;
        _lastQuery = query;
        var hit = matches[_matchIndex];
        _tabs.SelectedIndex = hit.Tab;
        if (hit.Version >= 0)
        {
            LoadActivePage();
            _versionPicker.SelectedIndex = hit.Version;
        }
        var reader = hit.Tab == 0 ? _instructions : hit.Tab == 1 ? _license : _notes;
        reader.SelectionStart = Math.Clamp(hit.Offset, 0, reader.TextLength);
        reader.SelectionLength = Math.Min(hit.Length, reader.TextLength - reader.SelectionStart);
        reader.ScrollToCaret();
        _searchHint.Text = MainWindow.StudioText($"Match {_matchIndex + 1}/{matches.Count} · F3 next",
            $"Αποτέλεσμα {_matchIndex + 1}/{matches.Count} · F3 επόμενο");
    }

    private static TabPage CreatePage(string titleKey, Control content)
    {
        var page = new TabPage(LocalizationManager.T(titleKey)) { Padding = new Padding(14), UseVisualStyleBackColor = false };
        page.Controls.Add(content);
        return page;
    }

    private static RichTextBox CreateReader(string name) => new()
    {
        Name = name, Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, Font = UiTheme.FontBody,
        DetectUrls = false, ScrollBars = RichTextBoxScrollBars.Vertical
    };

    private static string ReadLegalText()
    {
        string Read(string name)
        {
            try { return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name)).Trim(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
        }
        var license = Read("LICENSE");
        if (license.Length == 0) license = LocalizationManager.T("About.LicenseSummary");
        var notices = Read("THIRD_PARTY_NOTICES.md");
        var credits = LocalizationManager.T("About.LandmarkCredits");
        var inspiration = MainWindow.StudioText(
            "DESIGN REFERENCES\nGearWin / OpsisUI: common interface conventions. Fences-style desktop grouping: a functional design reference. Rainmeter: declarative widget interoperability. References do not imply affiliation, bundled third-party code or required external applications.",
            "ΣΧΕΔΙΑΣΤΙΚΕΣ ΑΝΑΦΟΡΕΣ\nGearWin / OpsisUI: κοινή αισθητική διεπαφής. Ομαδοποίηση επιφάνειας τύπου Fences: λειτουργική αναφορά. Rainmeter: διαλειτουργικότητα δηλωτικών widgets. Οι αναφορές δεν συνεπάγονται συνεργασία, ενσωμάτωση ξένου κώδικα ή υποχρεωτική εγκατάσταση άλλων εφαρμογών.");
        return string.Join("\n\n", new[] { license, notices, credits, inspiration }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    private void LoadActivePage()
    {
        if (_tabs.SelectedTab == _licensePage && !_licenseLoaded)
        {
            _license.Text = ReadLegalText();
            _licenseLoaded = true;
        }
        if (_tabs.SelectedTab != _historyPage || _versionPicker.Items.Count != 0) return;
        if (_history.Count == 0)
        {
            _notes.Text = LocalizationManager.T("VersionHistory.NoNotes");
            return;
        }

        _versionPicker.BeginUpdate();
        try
        {
            _versionPicker.Items.AddRange(_history.Select(item => item.Version).Cast<object>().ToArray());
            _versionPicker.SelectedIndex = 0;
        }
        finally { _versionPicker.EndUpdate(); }
    }

    private void ReadSelectedNotes()
    {
        int index = _versionPicker.SelectedIndex;
        if (index < 0 || index >= _history.Count) return;
        _notes.Text = FormatHistoryNotes(index);
        _notes.SelectionStart = 0;
        _notes.ScrollToCaret();
    }

    private string FormatHistoryNotes(int index)
    {
        var (version, date) = _history[index];
        var title = $"{LocalizationManager.T("VersionHistory.VersionPrefix")} {version}";
        if (!string.IsNullOrWhiteSpace(date)) title += "   •   " + date;
        if (index == 0) title += "   •   " + LocalizationManager.T("VersionHistory.Current");
        string key = "VersionNotes." + version;
        var notes = LocalizationManager.T(key);
        var content = notes == key || string.IsNullOrWhiteSpace(notes)
            ? LocalizationManager.T("VersionHistory.NoNotes")
            : string.Join("\n\n", notes.Replace("\\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => line.StartsWith("+ ") || line.StartsWith("~ ") ? "• " + line[2..] :
                    line.StartsWith("= ") ? line[2..] : line));
        return title + "\n\n" + content;
    }

    private void DrawTab(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var theme = OpsisTheme.Current;
        using var background = new SolidBrush(e.Index == _tabs.SelectedIndex ? theme.Background : BackColor);
        e.Graphics.FillRectangle(background, e.Bounds);
        TextRenderer.DrawText(e.Graphics, _tabs.TabPages[e.Index].Text, _tabs.Font, e.Bounds, theme.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        if (e.Index == _tabs.SelectedIndex)
        {
            using var accent = new Pen(UiTheme.AccentCyan, 2);
            e.Graphics.DrawLine(accent, e.Bounds.Left + 5, e.Bounds.Bottom - 2, e.Bounds.Right - 5, e.Bounds.Bottom - 2);
        }
    }

    private void Recolour()
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { try { BeginInvoke(Recolour); } catch (InvalidOperationException) { } return; }
        var theme = OpsisTheme.Current;
        BackColor = theme.Background;
        foreach (TabPage page in _tabs.TabPages) page.BackColor = theme.Background;
        _instructions.BackColor = _license.BackColor = _notes.BackColor = _versionPicker.BackColor = theme.Background;
        _instructions.ForeColor = _license.ForeColor = _notes.ForeColor = _versionPicker.ForeColor = theme.Text;
        foreach (var reader in new Control[] { _instructions, _license, _notes, _versionPicker })
            GlassBlur.ApplyScrollbarTheme(reader, ThemeManager.Current.IsDark);
        // Labels, the search row and the layout panels were left on the system defaults: the search hint and the
        // licence text were dark on the dark Opsis background (unreadable).
        _search.BackColor = theme.Surface;
        _search.ForeColor = theme.Text;
        _tabs.BackColor = theme.Background;
        PaintChildren(this, theme.Text, theme.Background);
        _tabs.Invalidate();
    }

    private static void PaintChildren(Control parent, Color text, Color background)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is Label label) label.ForeColor = text;
            else if (child is TableLayoutPanel or FlowLayoutPanel) child.BackColor = background;
            PaintChildren(child, text, background);
        }
    }
}
