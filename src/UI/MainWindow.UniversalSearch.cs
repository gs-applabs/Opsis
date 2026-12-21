using MotionDesk.Services;
using MotionDesk.Widgets;

namespace MotionDesk.UI;

public sealed partial class MainWindow
{
    private HoverButton? _headerThemeToggle;
    private HoverButton? _headerThemePicker;
    private TextBox? _universalSearch;
    private UniversalSearchField? _universalSearchField;
    private ListBox? _universalSearchResults;
    private readonly Dictionary<string, string> _visitedSearchText = new(StringComparer.Ordinal);

    private sealed record SearchDestination(string Title, string Terms, Action? Open, string? Scope=null)
    {
        public override string ToString() => Scope==null?Title:Title+" · "+Scope;
    }

    // Reuse the existing Greek/Greeklish matcher. Exact title and title-prefix
    // matches take precedence over broad keyword matches; no new search index.
    internal static int SearchDestinationRank(string title,string terms,string query)
    {
        if(string.IsNullOrWhiteSpace(query)||!PageSearch.Matches(terms,query))return 0;
        string key=PageSearch.Normalize(query.Trim()),caption=PageSearch.Normalize(title).Trim();
        if(key.Length==0)return 0;
        if(caption==key)return 10000;
        if(caption.StartsWith(key,StringComparison.Ordinal))return 8000+SearchLanguage.Score(title,query);
        if(PageSearch.Matches(title,query))return 4000+SearchLanguage.Score(title,query);
        return 100+SearchLanguage.Score(terms,query);
    }

    private static void AddSkinSelector(Control card, Control origin)
    {
        var choices = Enum.GetValues<WindowSkin>().Where(skin => skin != WindowSkin.Split).ToArray();
        string[] labels = choices.Select(skin => skin == WindowSkin.Classic ? StudioText("Classic", "Κλασικό") : skin.ToString()).ToArray();
        FxCombo(card, StudioText("Window skin", "Skin παραθύρου"), labels,
            labels[Array.IndexOf(choices, SelectedSkin(AppSettings.Load()))],
            label => (origin.FindForm() as MainWindow)?.SetWindowSkin(choices[Array.IndexOf(labels, label)]));
    }

    private void AttachUniversalSearch()
    {
        var wrap = new Panel { Dock = DockStyle.Right, Width = 370, BackColor = Color.Transparent };
        var field = _universalSearchField = new UniversalSearchField(() => CurrentSkinColors);
        var input = _universalSearch = field.Input;
        input.Name = "universal-feature-search";
        var themeToggle = _headerThemeToggle = new HoverButton(keyboard: true)
        {
            Name = "header-theme-toggle",
            Width = 40, Height = 34, Text = ThemeManager.Current.IsDark ? "☀" : "☾",
            AccessibleName = StudioText("Switch light / dark theme", "Εναλλαγή φωτεινού / σκοτεινού θέματος"),
            ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.Surface,
            HoverBackColor = UiTheme.SurfaceHover, Cursor = Cursors.Hand
        };
        themeToggle.Click += (_, _) => QueueThemeSelection(OpsisThemeCatalog.Toggle(AppSettings.Peek().ThemeMode, ThemeManager.Current.IsDark));
        var themePicker = _headerThemePicker = new HoverButton(keyboard: true)
        {
            Name = "header-theme-picker", Width = 40, Height = 34, Text = "◐",
            AccessibleName = StudioText("Choose application theme", "Επιλογή θέματος εφαρμογής"),
            ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.Surface,
            HoverBackColor = UiTheme.SurfaceHover, Cursor = Cursors.Hand
        };
        themePicker.Click += (_, _) => ShowHeaderThemePicker(themePicker);
        wrap.Controls.Add(themePicker);
        wrap.Controls.Add(field);
        wrap.Controls.Add(themeToggle);
        _header.Controls.Add(wrap);
        wrap.BringToFront();
        wrap.Resize += (_, _) => ArrangeField();
        input.FontChanged += (_, _) => ArrangeField();
        void ArrangeField()
        {
            int inset = 8;
            int height = Math.Max(input.PreferredHeight + 10, (int)Math.Round(34d * field.DeviceDpi / 96));
            int toggleWidth = Math.Max(40, (int)Math.Round(40d * field.DeviceDpi / 96));
            themeToggle.SetBounds(Math.Max(inset, wrap.ClientSize.Width - inset - toggleWidth),
                Math.Max(0, (wrap.ClientSize.Height - height) / 2), toggleWidth, height);
            themePicker.SetBounds(Math.Max(inset, themeToggle.Left - inset - toggleWidth),
                themeToggle.Top, toggleWidth, height);
            field.SetBounds(inset, Math.Max(0, (wrap.ClientSize.Height - height) / 2),
                Math.Max(1, themePicker.Left - 2 * inset), height);
            if (_universalSearchResults is { Visible: true } list) PositionSearchResults(list);
        }
        ArrangeField();
        input.TextChanged += (_, _) => UpdateUniversalSearch();
        input.GotFocus += (_, _) => UpdateUniversalSearch();
        input.LostFocus += (_, _) =>
        {
            if (IsHandleCreated) BeginInvoke(() => { if (!input.IsDisposed && !input.Focused && _universalSearchResults?.Focused != true) HideUniversalSearch(); });
        };
        input.KeyDown += (_, e) =>
        {
            var results = _universalSearchResults;
            switch (e.KeyCode)
            {
                case Keys.Down when results is { Visible: true } && results.Items.Count > 0:
                    results.SelectedIndex = Math.Min(results.Items.Count - 1, results.SelectedIndex + 1);
                    break;
                case Keys.Tab when !e.Shift && results is { Visible: true } && results.Items.Count > 0:
                    results.Focus();
                    break;
                case Keys.Up when results is { Visible: true } && results.Items.Count > 0:
                    results.SelectedIndex = Math.Max(0, results.SelectedIndex - 1);
                    break;
                case Keys.Enter:
                    if (results is { Visible: true, SelectedItem: SearchDestination item }) OpenSearchDestination(item);
                    // A hidden, stale result must never execute. Only the explicit
                    // advanced-search entry may open the legacy command/app palette.
                    else if (!string.IsNullOrWhiteSpace(input.Text)) UpdateUniversalSearch();
                    break;
                case Keys.Escape:
                    HideUniversalSearch();
                    input.Clear();
                    break;
                default: return;
            }
            e.SuppressKeyPress = true;
        };
    }

    private void ColorUniversalSearch()
    {
        if (_universalSearch == null || _universalSearchField == null) return;
        _universalSearch.AccessibleName = StudioText("Search Opsis", "Αναζήτηση στο Opsis");
        _universalSearch.PlaceholderText = _universalSearch.AccessibleName + "  ·  Ctrl+K";
        var palette = CurrentSkinColors;
        _universalSearchField.BackColor = palette.Surface;
        _universalSearch.BackColor = palette.Surface;
        _universalSearch.ForeColor = palette.Text;
        _universalSearchField.ApplySearchPalette();
        _universalSearchField.Invalidate();
        if (_headerThemeToggle is { IsDisposed: false } toggle)
        {
            toggle.Text = ThemeManager.Current.IsDark ? "☀" : "☾";
            toggle.AccessibleName = StudioText("Switch light / dark theme", "Εναλλαγή φωτεινού / σκοτεινού θέματος");
            toggle.BackColor = palette.Surface;
            toggle.ForeColor = palette.Text;
            toggle.HoverBackColor = UiTheme.SurfaceHover;
            toggle.Invalidate();
        }
        if (_headerThemePicker is { IsDisposed: false } picker)
        {
            picker.AccessibleName = StudioText("Choose application theme", "Επιλογή θέματος εφαρμογής");
            picker.BackColor = palette.Surface; picker.ForeColor = palette.Text;
            picker.HoverBackColor = UiTheme.SurfaceHover; picker.Invalidate();
        }
        if (_universalSearchResults is { } results)
        {
            results.BackColor = SystemInformation.HighContrast?SystemColors.Window:palette.Surface;
            results.ForeColor = SystemInformation.HighContrast?SystemColors.WindowText:palette.Text;
        }
    }

    private sealed class UniversalSearchField : Panel
    {
        private readonly Func<WindowSkinColors> _colors;
        private bool _arranging;
        internal TextBox Input { get; }
        internal Button ClearButton { get; }

        internal UniversalSearchField(Func<WindowSkinColors> colors)
        {
            _colors = colors;
            DoubleBuffered = true;
            ResizeRedraw = true;
            Input = new TextBox { BorderStyle = BorderStyle.None, Font = UiTheme.FontBody, MaxLength = 160, TabIndex=0 };
            ClearButton=new Button
            {
                Name="universal-feature-clear",Text="×",Font=UiTheme.FontBody,FlatStyle=FlatStyle.Flat,
                UseVisualStyleBackColor=false,AutoSize=false,Visible=false,TabStop=true,TabIndex=1,
                AccessibleName=StudioText("Clear search","Εκκαθάριση αναζήτησης"),
                AccessibleDescription=StudioText("Clear query and close suggestions","Καθαρισμός όρου και κλείσιμο προτάσεων"),
                Cursor=Cursors.Hand
            };
            ClearButton.FlatAppearance.BorderSize=0;
            ClearButton.Click+=(_,_)=>{Input.Clear();Input.Focus();};
            Input.GotFocus += (_, _) => Invalidate();
            Input.LostFocus += (_, _) => Invalidate();
            Input.TextChanged+=(_,_)=>{PerformLayout();Invalidate();};
            Controls.Add(Input);Controls.Add(ClearButton);
            ApplySearchPalette();
        }

        private int Dpi(int pixels) => (int)Math.Round(pixels * DeviceDpi / 96d);

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Input == null || ClearButton==null || _arranging) return;
            _arranging=true;
            try
            {
                int left=Dpi(40),right=Dpi(14);
                bool clearWanted=Input.TextLength>0&&Width>=Dpi(118);
                if(clearWanted)
                {
                    int size=Math.Max(1,Math.Min(Dpi(26),Height-Dpi(4)));
                    ClearButton.SetBounds(Math.Max(left,Width-Dpi(8)-size),Math.Max(0,(Height-size)/2),size,size);
                    right=Width-ClearButton.Left+Dpi(4);
                }
                ClearButton.Visible=clearWanted;
                Input.SetBounds(left,Math.Max(1,(Height-Input.PreferredHeight)/2),Math.Max(1,Width-left-right),Input.PreferredHeight);
            }
            finally{_arranging=false;}
        }

        internal void ApplySearchPalette()
        {
            var palette=_colors();
            ClearButton.BackColor=SystemInformation.HighContrast?SystemColors.Window:palette.Surface;
            ClearButton.ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:palette.Text;
            ClearButton.FlatAppearance.MouseOverBackColor=SystemInformation.HighContrast?SystemColors.Control:palette.Surface;
            ClearButton.AccessibleName=StudioText("Clear search","Εκκαθάριση αναζήτησης");
            ClearButton.AccessibleDescription=StudioText("Clear query and close suggestions","Καθαρισμός όρου και κλείσιμο προτάσεων");
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width < 2 || Height < 2) return;
            var palette = _colors();
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var outline = UiTheme.RoundedPath(new Rectangle(1, 1, Width - 2, Height - 2), Height / 2);
            using var border = new Pen(Input.Focused ? palette.Accent : palette.Border);
            e.Graphics.DrawPath(border, outline);
            int size = Dpi(18);
            IconRenderer.Draw(e.Graphics, "Search", new Rectangle(Dpi(14), (Height - size) / 2, size, size),
                Input.Focused ? palette.Accent : palette.Secondary);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Width > 2 && Height > 2) UiTheme.ApplyRoundedRegion(this, Height / 2);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) Input.Focus();
        }
    }

    private void HideUniversalSearch()
    {
        if (_universalSearchResults is { IsDisposed: false } list)
        {
            list.Visible = false;
            list.Items.Clear();
        }
    }

    private void NavigatePersonalizationSection(string section)
    {
        if (!PersonalizationSections.Contains(section)) return;
        if (_personalizationSection != section) _lastPageKey = null;
        _personalizationSection = section;
        NavigateTo("Personalization");
    }

    private void OpenCatalogFeature(string moduleId)
    {
        var module = OpsisModCore.Catalog.FirstOrDefault(x => x.HasNativeImplementation && x.Id == moduleId);
        if (module == null) return;
        // Navigation only: all mutations and consent remain in the existing page/owner.
        string? page = module.Id switch
        {
            "desktop.snap-layouts" => "DeskZones",
            "desktop.spaces" or "desktop.multi-monitor" => "Wallpaper",
            "desktop.command-palette" => "Settings",
            "wallpaper.weather" or "wallpaper.scene-composer" or "wallpaper.scene-rules" or "wallpaper.scene-3d" => "Wallpaper",
            "wallpaper.performance" or "wallpaper.gpu-manager" => "Performance",
            "widgets.opsis" or "widgets.layout-studio" => "Widgets",
            _ => null
        };
        if (page != null && _navButtons.ContainsKey(page)) { NavigateTo(page); return; }
        NavigatePersonalizationSection(module.Group switch
        {
            "Safety" => "recovery",
            "Start" or "Taskbar" => "start-taskbar",
            "Explorer" => "explorer",
            "Desktop" or "Mouse" => module.Id == "windows.window-rules" ? "automation" : "desktop",
            "Themes" => "appearance",
            "Wallpaper" or "Widgets" => "wallpaper-widgets",
            "Automation" => "automation",
            _ => "ecosystem"
        });
    }

    private IEnumerable<SearchDestination> SearchDestinations()
    {
        var labels = new Dictionary<string, string>
        {
            ["Dashboard"] = "overview αρχική επισκόπηση",
            ["Wallpaper"] = "weather athens wallpaper lock gif music visualizer workspace φόντο καιρός αρχαία αθήνα κλείδωμα μουσική εικονική επιφάνεια",
            ["DeskMusicVisualizer"] = "music visualizer media oscilloscope spectrum audio μουσική ήχος οπτικοποίηση",
            ["DeskContainers"] = "containers rules smart layouts quick hide icons workspace selection references τίτλος κανόνες έξυπνα διατάξεις εικονίδια απόκρυψη ορατά χώροι εργασίας αναφορές",
            ["DeskStrip"] = "taskbar start toolbar dock replacement launch groups launch order pinned applications γραμμή εργασιών έναρξη ομάδες εκκίνησης σειρά εφαρμογών",
            ["DeskZones"] = "tiling zones gaps zoning snap snapping threshold grid workspace profiles monitor mapping παράθυρα ζώνες στοίβα πλέγμα στοίχιση προσκόλληση προφίλ οθόνες αντιστοίχιση",
            ["Theme"] = "skin atlas inspector index split studio classic colors theme θέμα χρώματα κλασικό εμφάνιση",
            ["Widgets"] = "widget catalog sdk plugin library κατάλογος πρόσθετα",
            ["Settings"] = "language sound scale settings γλώσσα μέγεθος ρυθμίσεις",
            ["Automation"] = "profiles automation triggers προφίλ αυτοματισμός",
            ["Personalization"] = "lockscreen cursors εξατομίκευση κλείδωμα δρομέας"
        };
        // Search the existing nine categories even before their controls have been built.
        // Keep the IDs in sync with PersonalizationSections; no second page or index.
        var categories = new (string Id, string Title, string Terms)[]
        {
            ("appearance", StudioText("Appearance", "Εμφάνιση"), "theme colors presets skin contrast material glass prismveil tint import χρώματα θέμα προφίλ υλικό απόχρωση εισαγωγή"),
            ("start-taskbar", StudioText("Start & Taskbar", "Έναρξη & Taskbar"), "start menu tray clock thumbnails gestures taskbar έναρξη γραμμή εργασιών ρολόι"),
            ("explorer", StudioText("Explorer", "Explorer"), "folders tabs command bar sessions library import conflicts icons explorer φάκελοι καρτέλες βιβλιοθήκη συνεδρίες εισαγωγή συγκρούσεις"),
            ("desktop", StudioText("Desktop effects", "Εφέ επιφάνειας"), "deskflip alt tab mouse corners screensaver desktop effects παράθυρα γωνίες ποντίκι"),
            ("shell", StudioText("Shell & menus", "Shell & μενού"), "context menu notification quick settings volume shell μενού ειδοποιήσεις ένταση"),
            ("wallpaper-widgets", StudioText("Weather & Widgets", "Καιρός & Widgets"), "rainmeter weather wallpaper widget glass hdr καιρός φόντο"),
            ("automation", StudioText("Automation & rules", "Αυτοματισμοί & κανόνες"), "automation rules window profiles triggers placement monitor geometry always on top αυτοματισμοί κανόνες παράθυρα τοποθέτηση οθόνες"),
            ("ecosystem", StudioText("Core & Gallery", "Πυρήνας & Gallery"), "plugins sdk mods windhawk gallery widgets core πρόσθετα πυρήνας συλλογή"),
            ("recovery", StudioText("Recovery & safety", "Ανάκτηση & ασφάλεια"), "rollback backup restore compatibility update ανάκτηση αντίγραφα επαναφορά ασφάλεια")
        };
        foreach (var category in categories.Where(c => PersonalizationSections.Contains(c.Id)))
        {
            string query = _universalSearch?.Text ?? "";
            yield return new SearchDestination(category.Title, category.Title + " " + category.Terms, () =>
            {
                NavigatePersonalizationSection(category.Id);
                PageSearch.Reveal(_content, query);
            },StudioText("Personalization","Εξατομίκευση"));
        }
        foreach (var (key, button) in _navButtons)
        {
            string header = button.AccessibleName ?? button.Text;
            string words = labels.GetValueOrDefault(key) + " " + _visitedSearchText.GetValueOrDefault(key);
            string query = _universalSearch?.Text ?? "";
            yield return new SearchDestination(header, header + " " + key + " " + words, () =>
            {
                NavigateTo(key);
                PageSearch.Reveal(_content, query);
            },StudioText("Page","Σελίδα"));
        }
    }

    private void UpdateUniversalSearch()
    {
        if (_universalSearch is not { } input) return;
        string query = input.Text.Trim();
        if (query.Length == 0) { HideUniversalSearch(); return; }
        if (_universalSearchResults == null)
        {
            _universalSearchResults = new ListBox { Name = "universal-feature-results", AccessibleName = StudioText("Search results", "Αποτελέσματα αναζήτησης"), IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle, Font = UiTheme.FontBody, TabStop = false };
            _universalSearchResults.MouseUp += (_, e) =>
            {
                int hit = _universalSearchResults.IndexFromPoint(e.Location);
                if (e.Button == MouseButtons.Left && hit >= 0 && _universalSearchResults.Items[hit] is SearchDestination item) OpenSearchDestination(item);
            };
            _universalSearchResults.LostFocus += (_, _) => { if (!input.Focused) HideUniversalSearch(); };
            _universalSearchResults.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape) { input.Focus(); HideUniversalSearch(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Enter && _universalSearchResults.SelectedItem is SearchDestination item) { OpenSearchDestination(item); e.SuppressKeyPress = true; }
            };
            Controls.Add(_universalSearchResults);
        }
        var list = _universalSearchResults;
        var entries = SearchDestinations().Select(item=>(Item:item,Rank:SearchDestinationRank(item.Title,item.Terms,query)))
            .Where(item=>item.Rank>0).OrderByDescending(item=>item.Rank).Take(8).Select(item=>item.Item).ToList();
        int matched=entries.Count;
        if(matched==0)entries.Add(new SearchDestination(StudioText("No matching features","Δεν βρέθηκαν λειτουργίες"),"",null));
        entries.Add(new SearchDestination(StudioText("Advanced commands and apps…", "Σύνθετες εντολές και εφαρμογές…"), "", () => ShowCommandPalette(query)));
        list.AccessibleDescription=matched==0?StudioText("No matching features. Advanced commands are a separate selectable action.","Δεν βρέθηκαν λειτουργίες. Οι σύνθετες εντολές είναι ξεχωριστή επιλογή."):
            StudioText("Feature results shown: ","Εμφανιζόμενα αποτελέσματα: ")+matched;
        list.Items.Clear();
        list.Items.AddRange(entries.ToArray());
        list.SelectedIndex = 0;
        PositionSearchResults(list);
        list.BackColor = SystemInformation.HighContrast?SystemColors.Window:CurrentSkinColors.Surface;
        list.ForeColor = SystemInformation.HighContrast?SystemColors.WindowText:CurrentSkinColors.Text;
        list.Visible = true;
        list.BringToFront();
    }

    private void PositionSearchResults(ListBox list)
    {
        if (_universalSearchField is not { IsHandleCreated: true } field) return;
        var anchor = PointToClient(field.PointToScreen(new Point(0, field.Height + 3)));
        int width=Math.Max(1,Math.Min(ClientSize.Width,Math.Max(field.Width,(int)Math.Round(340d*field.DeviceDpi/96))));
        int x=Math.Clamp(anchor.X,0,Math.Max(0,ClientSize.Width-width));
        int wanted=Math.Min((int)Math.Round(260d*field.DeviceDpi/96),list.ItemHeight*list.Items.Count+5);
        int below=Math.Max(0,ClientSize.Height-anchor.Y);
        int above=Math.Max(0,anchor.Y-field.Height-6);
        bool showAbove=below<wanted&&above>below;
        int height=Math.Max(1,Math.Min(wanted,showAbove?above:below));
        int y=showAbove?Math.Max(0,anchor.Y-field.Height-6-height):Math.Clamp(anchor.Y,0,Math.Max(0,ClientSize.Height-height));
        list.SetBounds(x,y,width,height);
    }

    private void OpenSearchDestination(SearchDestination item)
    {
        if(item.Open==null || _universalSearchResults is not {Visible:true} list || !list.Items.Contains(item))return;
        var action=item.Open;
        HideUniversalSearch();
        _universalSearch?.Clear();
        action();
    }
}
