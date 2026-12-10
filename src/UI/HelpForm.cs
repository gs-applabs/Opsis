using MotionDesk.Services;
using Opsis.UI;

namespace MotionDesk.UI;

internal enum HelpSection { Instructions, License, History }

// Help, license and version history in one window, laid out like the GearWin help window: pill tabs, one scrolling page per
// tab with a title, icon headings and "name — what it does" lines, and a Close button at the bottom.
internal sealed class HelpForm : OpsisWindow
{
    private static HelpForm? _open;
    private readonly TabControl _tabs = new PagesOnly()
    {
        Name = "HelpTabs", Dock = DockStyle.Fill, Appearance = TabAppearance.FlatButtons, SizeMode = TabSizeMode.Fixed,
        ItemSize = new Size(0, 1), DrawMode = TabDrawMode.OwnerDrawFixed, TabStop = false
    };
    // The pills above choose the page, so the tab control draws no headers and no frame: its page fills it completely.
    private sealed class PagesOnly : TabControl
    {
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x1328) { m.Result = 1; return; }   // TCM_ADJUSTRECT
            base.WndProc(ref m);
        }
    }

    private readonly Opsis.UI.FlatButton[] _pills = new Opsis.UI.FlatButton[3];
    private readonly TabPage _licensePage;
    private readonly TabPage _historyPage;
    private readonly IReadOnlyList<(string Version, string Date)> _history;
    private readonly RichTextBox _instructions = CreateReader("HelpInstructions");
    private readonly RichTextBox _license = CreateReader("HelpLicense");
    private readonly RichTextBox _notes = CreateReader("HistoryNotes");
    private readonly TextBox _search = new() { Name = "HelpSearch", MaxLength = 100 };
    private readonly Label _searchHint = new() { AutoSize = true };
    private readonly Label _contextHint = new() { Name = "HelpContext", Dock = DockStyle.Fill,
        AutoEllipsis = true, Padding = new Padding(16, 3, 16, 3), Visible = false };
    private readonly Font _titleFont = new("Segoe UI", 15f, FontStyle.Bold);
    private readonly Font _headingFont = new("Segoe UI", 11.5f, FontStyle.Bold);
    private readonly Font _strongFont = new("Segoe UI", 10f, FontStyle.Bold);
    private readonly Font _textFont = new("Segoe UI", 10f);
    private readonly Font _glyphFont = new("Segoe MDL2 Assets", 12f);
    private readonly Font _monoFont = new("Consolas", 9f);
    private bool _instructionsOnly;
    private bool _licenseLoaded;
    private bool _historyLoaded;
    private bool _settingContext;
    private string _lastQuery = "";
    private int _matchIndex = -1;
    private sealed record HelpMatch(int Tab, int Offset, int Length);

    private static readonly (string Name, string English, string Greek)[] Topics =
    [
        ("Dashboard · Αρχική", "system information and quick actions", "πληροφορίες συστήματος και γρήγορες ενέργειες"),
        ("Wallpaper · Weather", "configure weather, animated wallpaper and scene selection", "καιρός, κινούμενο φόντο και τοπία"),
        ("DeskZones · Windows", "pick a template; export or import JSON after preview", "διάταξη παραθύρων από πρότυπα, εξαγωγή και εισαγωγή JSON"),
        ("DeskContainers · Files", "group desktop items into containers", "ομαδοποίηση εικονιδίων και αρχείων σε containers"),
        ("Widgets", "add and arrange desktop widgets", "προσθήκη και στοίχιση widget"),
        ("Theme · Appearance", "change palette and preview high contrast", "χρώματα και υψηλή αντίθεση"),
        ("Settings", "language, scale, permissions and application options", "γλώσσα, κλίμακα και άδειες"),
        ("Performance", "tune effects and use optional local diagnostics", "ρύθμιση εφέ και τοπικά διαγνωστικά"),
        ("Automation", "define profiles and triggers", "ορισμός προφίλ και κανόνων"),
        ("Profiles", "save and restore personal desktop profiles", "αποθήκευση και ανάκτηση προφίλ"),
        ("DeskStrip · Dock", "pin commands and organise the strip", "οργάνωση της γραμμής εφαρμογών"),
        ("DeskMusicVisualizer · Audio", "configure audio visualisations", "οπτικοποίηση μουσικής"),
        ("Personalization", "choose a category", "επιλογή κατηγορίας"),
        ("Personalization / appearance", "choose a theme, accent and visual materials; preview before applying", "θέμα, χρώμα έμφασης και υλικά, με προεπισκόπηση"),
        ("Personalization / start-taskbar", "Start and taskbar preferences; native and Opsis replacement options are distinct", "ρυθμίσεις Έναρξης και taskbar· οι εγγενείς διαφέρουν από την taskbar του Opsis"),
        ("Personalization / explorer", "change supported Explorer preferences and use restore to recover original values", "επιλογές Explorer με επαναφορά των αρχικών τιμών"),
        ("Personalization / desktop", "desktop effects and window switching; optional services can be suspended from the tray", "εφέ και εναλλαγή παραθύρων· αναστολή υπηρεσιών από το tray"),
        ("Personalization / shell", "review shell and menu changes; Windows compatibility holds may block writes", "αλλαγές shell και μενού· η συμβατότητα Windows μπορεί να εμποδίσει εγγραφές"),
        ("Personalization / wallpaper-widgets", "desktop scenes and widgets; reduced startup defers optional parts", "φόντα και widgets· η μειωμένη εκκίνηση αναβάλλει προαιρετικά μέρη"),
        ("Personalization / automation", "review profile and automation triggers before enabling them", "έλεγχος κανόνων αυτοματισμού πριν την ενεργοποίηση"),
        ("Personalization / ecosystem", "review package source, availability and permissions before importing or approving", "προέλευση, διαθεσιμότητα και άδειες πριν την εισαγωγή ή έγκριση"),
        ("Personalization / recovery", "create a backup before major changes; restore only the intended settings", "αντίγραφο πριν από σημαντικές αλλαγές· επαναφορά μόνο όσων θέλετε"),
        ("IconAtlas · Folder colour", "pick a local folder and a colour; the original icon is stored first and can be restored; unsupported folders may be refused", "χρώμα φακέλου: το αρχικό εικονίδιο αποθηκεύεται και επαναφέρεται· μη υποστηριζόμενοι φάκελοι μπορεί να απορριφθούν"),
        ("DeskFlip", "Flip 3D, thumbnail grid or compact list; Ctrl+Alt+F forward, Ctrl+Alt+Shift+J back; Enter selects, Esc cancels", "Flip 3D, πλέγμα ή λίστα· Ctrl+Alt+F εμπρός, Ctrl+Alt+Shift+J πίσω· Enter επιλογή, Esc ακύρωση"),
        ("Accent · Custom colour", "checks 4.5:1 text contrast on the Opsis page background and offers an adjusted colour", "προσαρμοσμένο χρώμα με έλεγχο αντίθεσης 4.5:1 και πρόταση διόρθωσης"),
        ("Plugin approval · Έγκριση πρόσθετου", "read names, publishers, signatures and capabilities first; offline checks skip revocation and DLLs are not sandboxed", "διαβάστε DLL, εκδότες, υπογραφές και δυνατότητες· ο έλεγχος εκτός σύνδεσης δεν ελέγχει ανάκληση και τα DLL δεν απομονώνονται"),
        ("About · Information", "version, licences and updates", "εκδόσεις, άδειες και ενημερώσεις"),
    ];

    private const string StepsEnglish =
            "FIRST STEPS\n1. Open a category in the sidebar. Use Ctrl+K to search functions and settings.\n2. Select a control and press F1 for contextual help.\n3. Read any unavailable-action explanation before enabling an optional feature.\n\n" +
            "CONTAINERS — DESKTOP FILES\n1. Open DeskContainers, or right-click the Opsis tray icon and open its Containers submenu.\n2. Choose New container, New note or New portal. Drag files into a data container to add references; removing a reference does not delete the file.\n3. Use the container menu for its settings. Ctrl+Alt+Shift+H toggles container visibility; Ctrl+` opens Spot Search if the shortcut is available.\n4. Use Backup now or Snapshots in the tray before major layout changes. Restore icons is available in the same menu.\n\n" +
            "WINDOW SWITCHING\n1. Open Personalization and locate DeskFlip.\n2. Choose Flip 3D, Thumbnail grid or Compact list.\n3. Ctrl+Alt+F opens/cycles forward; Ctrl+Alt+Shift+J reverses, if registered. Tab/Shift+Tab, arrows and mouse navigate; Enter selects, Esc cancels.\n4. Choose separate styles for the Alt+Tab pair and Win+Tab pair. Try each pair independently for this session; both directions must register or neither stays enabled. Alternatively choose Try Win+Shift+Tab only to preserve native Win+Tab and use DeskFlip in reverse; restore the current Win mode before changing it. Alt release selects; Win mode uses Enter. Windows may refuse reserved chords (1409).\n5. Restore each pair or all Windows shortcuts from Personalization; tray provides separate restore actions. Opening Windows Task View restores Win+Tab first; virtual desktops remain accessible. Normal registration uses no hook. Experimental reserved Alt/Win Tab remapping is separately opt-in and session-only; it filters only the selected Tab chords, stores no typing, and is not certified for physical keyboard use. Restore the current mode before enabling it. Win+Tab may interact with Start; restore if needed. No permanent Windows change.\n\n" +
            "RECOVERY AND SAFETY\nIf a Windows update holds a plugin, open Personalization → Recovery & safety. Review Windows changes, explicitly approve only after checking compatibility, then exit Opsis completely and restart. A pending review is not a plugin installation failure.\n\n" +
            "VISUALIZER AND WORKSPACES\nChoose the display and input explicitly. A missing selected display suspends the visualizer instead of moving it to another monitor. Stop preview ends the temporary preview. Virtual desktop navigation can be cancelled from its existing workspace card.\n\n" +
            "HELP AND HISTORY\nOpen About → Help, then History to read changes by version. Plugin availability and compatibility are shown separately in About. Experimental or planned functions are not presented as available.";

    private const string StepsGreek =
            "ΠΡΩΤΑ ΒΗΜΑΤΑ\n1. Άνοιξε μια κατηγορία από το πλευρικό μενού. Με Ctrl+K αναζήτησε λειτουργίες και ρυθμίσεις.\n2. Επίλεξε ένα στοιχείο και πάτησε F1 για σχετική βοήθεια.\n3. Διάβασε την αιτία μη διαθεσιμότητας πριν ενεργοποιήσεις προαιρετική λειτουργία.\n\n" +
            "DESKCONTAINERS — ΑΡΧΕΙΑ ΕΠΙΦΑΝΕΙΑΣ\n1. Άνοιξε την καρτέλα Containers ή το αντίστοιχο υπομενού με δεξί κλικ στο tray.\n2. Δημιούργησε container, σημείωση ή portal φακέλου. Σύρε αρχεία σε container δεδομένων για να προσθέσεις αναφορές. Η αφαίρεση αναφοράς δεν διαγράφει το αρχείο.\n3. Χρησιμοποίησε το μενού του container για τις ρυθμίσεις του. Ctrl+Alt+Shift+H για απόκρυψη/εμφάνιση, Ctrl+` για Spot Search αν είναι διαθέσιμη η συντόμευση.\n4. Χρησιμοποίησε το αντίγραφο ασφαλείας ή τα στιγμιότυπα διάταξης από το tray πριν από μεγάλες αλλαγές. Η επαναφορά εικονιδίων βρίσκεται στο ίδιο μενού.\n\n" +
            "DESKFLIP — ΕΝΑΛΛΑΓΗ ΠΑΡΑΘΥΡΩΝ\n1. Άνοιξε την Εξατομίκευση και εντόπισε το DeskFlip.\n2. Επίλεξε Flip 3D, Thumbnail grid ή Compact list.\n3. Ctrl+Alt+F εμπρός, Ctrl+Alt+Shift+J πίσω, εφόσον καταχωρήθηκαν. Tab/Shift+Tab, βέλη και ποντίκι για πλοήγηση· Enter για επιλογή, Esc για ακύρωση.\n4. Επιλέξτε χωριστή εμφάνιση για κάθε ζεύγος Alt+Tab και Win+Tab. Δοκιμάστε κάθε ζεύγος ανεξάρτητα για τη συνεδρία· απαιτούνται και οι δύο καταχωρίσεις. Εναλλακτικά δοκιμάστε μόνο Win+Shift+Tab: το Win+Tab παραμένει εγγενές. Επαναφέρετε την τρέχουσα λειτουργία Win πριν την αλλαγή. Αφήστε Alt για επιλογή, ενώ στη λειτουργία Win πατήστε Enter. Τα Windows μπορεί να αρνηθούν δεσμευμένες συντομεύσεις (1409).\n5. Επαναφορά κάθε ζεύγους ή όλων από την Εξατομίκευση, χωριστή επαναφορά από το tray. Η προβολή εργασιών Windows επαναφέρει πρώτα το Win+Tab· οι εικονικές επιφάνειες παραμένουν προσβάσιμες. Η κανονική καταχώριση δεν χρησιμοποιεί hook. Η πειραματική αντιστοίχιση δεσμευμένων Alt/Win+Tab ενεργοποιείται χωριστά μόνο για τη συνεδρία, φιλτράρει τις επιλεγμένες συντομεύσεις Tab και δεν καταγράφει πληκτρολόγηση. Δεν έχει πιστοποιηθεί με φυσικό πληκτρολόγιο. Επαναφέρετε πρώτα την τρέχουσα λειτουργία· αν εμφανιστεί το Start ή άλλη αστοχία, επαναφέρετε. Χωρίς μόνιμη αλλαγή Windows.\n\n" +
            "ΑΝΑΚΤΗΣΗ ΚΑΙ ΑΣΦΑΛΕΙΑ\nΑν μια ενημέρωση Windows αναστείλει πρόσθετο, άνοιξε Εξατομίκευση → Ανάκτηση & ασφάλεια. Έλεγξε τις αλλαγές, έγκρινε ρητά μόνο μετά τον έλεγχο συμβατότητας, κλείσε πλήρως το Opsis και άνοιξέ το ξανά. Η εκκρεμής έγκριση δεν σημαίνει αποτυχία εγκατάστασης προσθέτου.\n\n" +
            "VISUALIZER ΚΑΙ WORKSPACES\nΕπίλεξε ρητά οθόνη και είσοδο. Αν λείπει η επιλεγμένη οθόνη, ο visualizer αναστέλλεται αντί να μεταφερθεί αλλού. Η διακοπή προεπισκόπησης τερματίζει την προσωρινή προβολή. Η μετάβαση εικονικής επιφάνειας ακυρώνεται από την υπάρχουσα κάρτα workspace.\n\n" +
            "ΒΟΗΘΕΙΑ ΚΑΙ ΙΣΤΟΡΙΚΟ\nΣχετικά → Βοήθεια → Ιστορικό για αλλαγές ανά έκδοση. Η διαθεσιμότητα και συμβατότητα προσθέτων εμφανίζεται χωριστά στα Σχετικά. Οι πειραματικές ή σχεδιαζόμενες λειτουργίες δεν παρουσιάζονται ως διαθέσιμες.";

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
        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(Math.Min(780, screen.Width - 40), Math.Min(760, screen.Height - 60));
        MinimumSize = new Size(620, 460);
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Close();
            if (e.KeyCode == Keys.F3) { Search(_search.Text, advance: true); e.Handled = true; e.SuppressKeyPress = true; }
        };

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 10) };
        // Welcome guide lifecycle remains a separate 3750 reconciliation; do not expose an unavailable action.
        var family = Pill("help-family", LocalizationManager.T("Tray.Family"), primary: true);
        family.Click += (_, _) => Widgets.FamilyWindows.ShowFamily();
        buttons.Controls.Add(family);
        var instructionsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        instructionsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        instructionsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        instructionsLayout.Controls.Add(buttons, 0, 0);
        instructionsLayout.Controls.Add(_instructions, 0, 1);

        var instructionsPage = CreatePage("Help.TabInstructions", instructionsLayout);
        _licensePage = CreatePage("Help.TabLicense", _license);
        _historyPage = CreatePage("Help.TabHistory", _notes);
        _historyPage.Name = "HelpHistory";
        _notes.AccessibleName = LocalizationManager.T("Help.TabHistory");
        _tabs.TabPages.AddRange([instructionsPage, _licensePage, _historyPage]);
        _tabs.SelectedIndexChanged += (_, _) => { LoadActivePage(); MarkPills(); };

        var pillRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(14, 10, 14, 0), Margin = new Padding(0) };
        foreach (var item in new[] { HelpSection.Instructions, HelpSection.License, HelpSection.History })
        {
            int index = (int)item;
            var pill = Pill("help-tab-" + index, _tabs.TabPages[index].Text, primary: false);
            pill.Click += (_, _) => _tabs.SelectedIndex = index;
            _pills[index] = pill;
            pillRow.Controls.Add(pill);
        }

        var findRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(16, 6, 16, 0), Margin = new Padding(0) };
        findRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        findRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        _search.PlaceholderText = MainWindow.StudioText("Search help (Greeklish supported)", "Αναζήτηση βοήθειας (και Greeklish)");
        _search.AccessibleName = _search.PlaceholderText;
        _search.Font = UiTheme.FontBody;
        _search.BorderStyle = BorderStyle.FixedSingle;
        _search.TextChanged += (_, _) => { if (!_settingContext) { _instructionsOnly = false; Search(_search.Text); } };
        _searchHint.Text = MainWindow.StudioText("Enter a topic or word; F3 finds again", "Γράψε θέμα ή λέξη· F3 για νέα αναζήτηση");
        _searchHint.Font = UiTheme.FontBody;
        _search.Dock = DockStyle.Fill;
        _searchHint.Dock = DockStyle.Fill;
        _searchHint.AutoSize = false;
        _searchHint.TextAlign = ContentAlignment.MiddleLeft;
        _searchHint.AutoEllipsis = true;
        findRow.Controls.Add(_search, 0, 0);
        findRow.Controls.Add(_searchHint, 1, 0);

        var close = Pill("help-close", LocalizationManager.T("Common.Close"), primary: true);
        close.Width = Math.Max(120, close.Width);
        close.Click += (_, _) => Close();
        var closeRow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(14, 8, 14, 0), Margin = new Padding(0) };
        closeRow.Controls.Add(close);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        _contextHint.Font = UiTheme.FontBody;
        root.Controls.Add(pillRow, 0, 0);
        root.Controls.Add(findRow, 0, 1);
        root.Controls.Add(_contextHint, 0, 2);
        root.Controls.Add(_tabs, 0, 3);
        root.Controls.Add(closeRow, 0, 4);
        Controls.Add(root);
        if (LocalizationManager.CurrentLanguage == "ar") _instructions.RightToLeft = _notes.RightToLeft = RightToLeft.Yes;
        _tabs.SelectedIndex = (int)section;
        Recolour();
        MarkPills();
        OpsisTheme.Changed += Recolour;
        Disposed += (_, _) =>
        {
            OpsisTheme.Changed -= Recolour;
            foreach (var font in new[] { _titleFont, _headingFont, _strongFont, _textFont, _glyphFont, _monoFont }) font.Dispose();
        };
    }

    private static Opsis.UI.FlatButton Pill(string name, string text, bool primary)
    {
        var button = new Opsis.UI.FlatButton { Name = name, Text = text, AutoSize = false, Font = UiTheme.FontBody, Primary = primary, Margin = new Padding(0, 0, 8, 0) };
        button.Size = new Size(TextRenderer.MeasureText(text, button.Font).Width + 38, 34);
        return button;
    }

    private void MarkPills()
    {
        for (int i = 0; i < _pills.Length; i++)
            if (_pills[i] != null) { _pills[i].Primary = i == _tabs.SelectedIndex; _pills[i].Invalidate(); }
    }

    // A page is composed in an off-screen reader and handed over in one step. Written line by line into the visible one, it
    // followed the text and scrolled by itself for seconds when its tab was first opened.
    private static void Fill(RichTextBox box, Action<RichTextBox> write)
    {
        using var draft = new RichTextBox { Font = box.Font, Width = box.Width, RightToLeft = box.RightToLeft, DetectUrls = false, ScrollBars = RichTextBoxScrollBars.None };
        write(draft);
        box.Rtf = draft.Rtf;
        box.Select(0, 0);
    }

    // ---- page writing --------------------------------------------------------------------------------------------------

    private void Put(RichTextBox box, string text, Font font, Color color, int indent = 0, int hanging = 0)
    {
        box.SelectionStart = box.TextLength;
        box.SelectionLength = 0;
        box.SelectionIndent = indent;
        box.SelectionHangingIndent = hanging;
        box.SelectionFont = font;
        box.SelectionColor = color;
        box.SelectedText = text;
    }

    private void Title(RichTextBox box, string text) => Put(box, text + "\n", _titleFont, OpsisTheme.Current.Text);

    private void Note(RichTextBox box, string text) => Put(box, text + "\n", _textFont, UiTheme.TextSecondary);

    private void Heading(RichTextBox box, string glyph, string text)
    {
        Put(box, "\n", _textFont, OpsisTheme.Current.Text);
        Put(box, glyph + "   ", _glyphFont, UiTheme.AccentCyan);
        Put(box, text + "\n", _headingFont, OpsisTheme.Current.Text);
    }

    private void Item(RichTextBox box, string name, string text)
    {
        Put(box, "•  ", _strongFont, UiTheme.AccentCyan, 8, 16);
        if (name.Length != 0) Put(box, name + (text.Length == 0 ? "" : " — "), _strongFont, OpsisTheme.Current.Text, 8, 16);
        Put(box, text + "\n", _textFont, name.Length == 0 ? OpsisTheme.Current.Text : UiTheme.TextSecondary, 8, 16);
    }

    private void Divider(RichTextBox box) => Put(box, "\n" + new string('─', 40) + "\n\n", _textFont, UiTheme.TextSecondary);

    private static string[] Lines(string text) =>
        text.Replace("\\n", "\n").Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static (string Name, string Text) Split(string line, params string[] separators)
    {
        foreach (var separator in separators)
        {
            int at = line.IndexOf(separator, StringComparison.Ordinal);
            if (at > 0) return (line[..at].Trim(), line[(at + separator.Length)..].Trim());
        }
        return ("", line);
    }

    private void WriteInstructions() => Fill(_instructions, box =>
    {
        string T(string key) => LocalizationManager.T(key);
        string S(string english, string greek) => MainWindow.StudioText(english, greek);
        Title(box, "Opsis - Desktop Customization");
        foreach (var tip in Lines(T("Guide.Page5.Bullets"))) Item(box, "", tip);

        string[] glyphs = ["\uE91B", "\uE71D", "\uE8A9", "\uE713"];
        for (int page = 1; page <= glyphs.Length; page++)
        {
            Heading(box, glyphs[page - 1], T($"Guide.Page{page}.Title"));
            Note(box, T($"Guide.Page{page}.Body"));
            foreach (var line in Lines(T($"Guide.Page{page}.Bullets"))) Item(box, "", line);
        }

        Heading(box, "\uE946", S("Step by step", "Βήμα προς βήμα"));
        foreach (var line in Lines(T("About.InstructionsList")))
        {
            int dot = line.IndexOf(". ", StringComparison.Ordinal);
            var (name, text) = Split(dot is > 0 and < 3 ? line[(dot + 2)..] : line, ": ", "：");
            Item(box, name, text);
        }

        Heading(box, "\uE765", S("Keyboard shortcuts", "Συντομεύσεις πληκτρολογίου"));
        foreach (var line in Lines(T("About.ShortcutsList")))
        {
            if (line.StartsWith("# ")) Put(box, line[2..] + "\n", _strongFont, UiTheme.AccentCyan, 8);
            else
            {
                var (keys, text) = Split(line, "  ");
                Item(box, keys, text);
            }
        }

        Heading(box, "\uE8F1", S("Pages and features", "Σελίδες και λειτουργίες"));
        foreach (var (name, english, greek) in Topics) Item(box, name, S(english, greek));

        foreach (var line in Lines(S(StepsEnglish, StepsGreek)))
        {
            int dot = line.IndexOf(". ", StringComparison.Ordinal);
            if (dot is > 0 and < 3) Item(box, "", line[(dot + 2)..]);
            else Heading(box, "\uE7BA", line);
        }
    });

    private void WriteLicense() => Fill(_license, box =>
    {
        _licenseLoaded = true;
        Title(box, MainWindow.StudioText("License and credits", "Άδεια χρήσης και αναφορές"));
        Note(box, LocalizationManager.T("About.LicenseSummary"));
        Divider(box);
        // the legal files are shown verbatim; only the Markdown marks are taken out
        var plain = System.Text.RegularExpressions.Regex.Replace(ReadLegalText().Replace("\r", ""), @"(?m)^(#{1,6}|>) ?|\*\*|`", "");
        Put(box, plain + "\n", _monoFont, UiTheme.TextSecondary);
    });

    private void WriteHistory() => Fill(_notes, box =>
    {
        _historyLoaded = true;
        Title(box, LocalizationManager.T("Help.TabHistory"));
        if (_history.Count == 0) Note(box, LocalizationManager.T("VersionHistory.NoNotes"));
        for (int i = 0; i < _history.Count; i++)
        {
            var (version, date) = _history[i];
            var title = $"{LocalizationManager.T("VersionHistory.VersionPrefix")} {version}";
            if (!string.IsNullOrWhiteSpace(date)) title += "   •   " + date;
            if (i == 0) title += "   •   " + LocalizationManager.T("VersionHistory.Current");
            Heading(box, "\uE81C", title);
            string key = "VersionNotes." + version;
            var notes = LocalizationManager.T(key);
            if (notes == key || string.IsNullOrWhiteSpace(notes)) { Note(box, LocalizationManager.T("VersionHistory.NoNotes")); continue; }
            foreach (var line in Lines(notes))
            {
                if (line.StartsWith("+ ") || line.StartsWith("~ ")) Item(box, "", line[2..]);
                else Note(box, line.StartsWith("= ") ? line[2..] : line);
            }
        }
    });

    private void LoadActivePage()
    {
        if (_tabs.SelectedTab == _licensePage && !_licenseLoaded) WriteLicense();
        if (_tabs.SelectedTab == _historyPage && !_historyLoaded) WriteHistory();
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
        void Collect(string content, int tab)
        {
            int offset = 0;
            foreach (var line in content.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.Length > 0 && SearchLanguage.Matches(line, query))
                    matches.Add(new HelpMatch(tab, offset, line.Length));
                offset += line.Length + 1;
            }
        }
        Collect(_instructions.Text, (int)HelpSection.Instructions);
        // Contextual F1 remains within instructions. Manual searches retain all tabs.
        if (!_instructionsOnly)
        {
            if (!_historyLoaded) WriteHistory();
            Collect(_notes.Text, (int)HelpSection.History);
            if (!_licenseLoaded) WriteLicense();
            Collect(_license.Text, (int)HelpSection.License);
        }
        // F1 lands on the line that is about the topic, not merely the first one that mentions the word
        if (_instructionsOnly)
        {
            string page = _instructions.Text.Replace("\r\n", "\n");
            matches = matches.OrderBy(m => page.Substring(m.Offset, m.Length).TrimStart('•', ' ').StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();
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
        var reader = hit.Tab == (int)HelpSection.Instructions ? _instructions : hit.Tab == (int)HelpSection.License ? _license : _notes;
        reader.SelectionStart = Math.Clamp(hit.Offset, 0, reader.TextLength);
        reader.SelectionLength = Math.Min(hit.Length, reader.TextLength - reader.SelectionStart);
        reader.ScrollToCaret();
        _searchHint.Text = MainWindow.StudioText($"Match {_matchIndex + 1}/{matches.Count} · F3 next",
            $"Αποτέλεσμα {_matchIndex + 1}/{matches.Count} · F3 επόμενο");
    }

    private static TabPage CreatePage(string titleKey, Control content)
    {
        var page = new TabPage(LocalizationManager.T(titleKey)) { Padding = new Padding(16, 10, 8, 4), UseVisualStyleBackColor = false };
        page.Controls.Add(content);
        return page;
    }

    private static RichTextBox CreateReader(string name) => new()
    {
        Name = name, Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, Font = UiTheme.FontBody,
        DetectUrls = false, ScrollBars = RichTextBoxScrollBars.Vertical, HideSelection = false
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

    private void Recolour()
    {
        if (IsDisposed || Disposing) return;
        if (InvokeRequired) { try { BeginInvoke(Recolour); } catch (InvalidOperationException) { } return; }
        var theme = OpsisTheme.Current;
        BackColor = theme.Background;
        foreach (TabPage page in _tabs.TabPages) page.BackColor = theme.Background;
        _tabs.BackColor = theme.Background;
        foreach (var reader in new[] { _instructions, _license, _notes })
        {
            reader.BackColor = theme.Background;
            reader.ForeColor = theme.Text;
            GlassBlur.ApplyScrollbarTheme(reader, ThemeManager.Current.IsDark);
        }
        _search.BackColor = theme.Surface;
        _search.ForeColor = theme.Text;
        PaintChildren(this, theme.Text, theme.Background);
        // the colours live in the text runs, so the pages are written again with the new theme
        WriteInstructions();
        if (_licenseLoaded) WriteLicense();
        if (_historyLoaded) WriteHistory();
        LoadActivePage();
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
