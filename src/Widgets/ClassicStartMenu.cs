using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using MotionDesk.Services;
using MotionDesk.UI;

namespace MotionDesk.Widgets;

/// <summary>
/// Opsis' own Start menu, laid out like the one of Windows XP, Vista, 7, 8 and 10: the same columns, places and
/// buttons. Drawn by Opsis with its own pictures; no Microsoft artwork. It does not change the Windows Start menu.
/// </summary>
internal sealed class ClassicStartMenu : Form
{
    internal sealed record App(string Name, string Target, IntPtr Icon16, IntPtr Icon32, int PinRank);

    // One line of the application list: an application, a letter heading, or (neither) a separator.
    private sealed record Row(App? App = null, string? Header = null, string? Title = null);

    private static ClassicStartMenu? _open;
    private static App[]? _cache;
    private static DateTime _cachedAt;

    private readonly string _style;
    private string? _companionDisplay;
    private Rectangle _companionAnchor, _companionWork;
    private readonly ListBox _list = new() { BorderStyle = BorderStyle.None, IntegralHeight = false };
    private readonly TextBox _search = new() { BorderStyle = BorderStyle.FixedSingle };
    private readonly Panel _tiles = new() { AutoScroll = true, BackColor = Color.Transparent };
    private readonly ToolTip _tips = new();
    private readonly List<Image> _pictures = [];
    private readonly Dictionary<int, Bitmap> _faces = [];
    private Row[] _rows = [];
    private bool _closing, _allPrograms;
    private Button? _elevenToggle,_eightToggle;
    private App[]? _tileSource;
    private string? _tileSignature;
    private Label? _elevenHeading;
    private bool ElevenDark => _style == "11" && UiTheme.PageBackground.GetBrightness() < .5f;

    private int S(int value) => value * DeviceDpi / 96;
    private static string T(string en, string el) => MainWindow.StudioText(en, el);

    /// <summary>Opens the menu next to the given bar or button, or closes it when it is already open.</summary>
    internal static void Toggle(string style, Rectangle anchor)
    {
        if (_open is { IsDisposed: false } current) { current.Close(); return; }
        var menu = _open = new ClassicStartMenu(style, anchor);
        menu.FormClosed += (_, _) => { if (ReferenceEquals(_open, menu)) _open = null; };
        menu.Show();
        menu.Activate();
        SetForegroundWindow(menu.Handle);
        if (menu._search.Visible) menu._search.Focus();
        else if(menu._list.Visible)menu._list.Focus();
        else menu.FocusFirstTile();
    }

    // Classic presentation is reused by the admitted companion, without
    // enabling the native Start key hooks or creating a second shell owner.
    internal static bool FitsCompanion(string style, Rectangle work, Rectangle anchor)
    {
        if (work.Width <= 0 || work.Height <= 0) return false;
        // Conservative space admission for fixed-layout historic menus.
        int scale = Math.Max(96, (int)Math.Ceiling(96.0 * Math.Min(anchor.Width, anchor.Height) / 38));
        int width = style == "11" ? 620 : style == "10" ? 670 : style == "XP" ? 384 : 410;
        int height = style == "11" ? 580 : style == "10" ? 560 : style == "XP" ? 500 : 530;
        return work.Width >= width * (long)scale / 96 && work.Height >= height * (long)scale / 96;
    }

    internal static void ToggleCompanion(string style, Rectangle anchor, Screen screen)
    {
        if (_open is { IsDisposed: false } current)
        {
            bool same = DesktopLauncher.SameStartDisplay(current._companionDisplay, screen.DeviceName) && current._style == style;
            current.Close();
            if (same) return;
        }
        Toggle(style, anchor);
        if (_open is { IsDisposed: false } menu)
        {
            menu._companionDisplay = screen.DeviceName;
            menu._companionAnchor = anchor; menu._companionWork = screen.WorkingArea;
            menu.DpiChanged += (_, _) => menu.Close();
        }
    }

    internal static void CloseCompanion(string? display = null)
    {
        if (_open is { IsDisposed: false, _companionDisplay: not null } menu &&
            (display == null || DesktopLauncher.SameStartDisplay(menu._companionDisplay, display))) menu.Close();
    }

    internal static void ReconcileCompanion(string display, Rectangle anchor, Rectangle work)
    {
        if (_open is { IsDisposed: false } menu && DesktopLauncher.SameStartDisplay(menu._companionDisplay, display) &&
            (menu._companionAnchor != anchor || menu._companionWork != work)) menu.Close();
    }

    internal static bool IsOpen => _open is { IsDisposed: false };
    internal static void CloseOpen() => _open?.Close();

    private Color ListBack => _style switch { "11" => ElevenDark ? Color.FromArgb(38, 40, 44) : Color.FromArgb(247, 248, 250), "8" => Color.FromArgb(37, 0, 95), "10" => Color.FromArgb(31, 31, 31), _ => Color.White };
    private Color ListInk => _style is "8" or "10" || ElevenDark ? Color.White : Color.FromArgb(24, 24, 24);
    private Color Highlight => _style switch
    {
        "XP" => Color.FromArgb(49, 106, 197), "Vista" => Color.FromArgb(188, 220, 244), "7" => Color.FromArgb(205, 232, 252),
        "8" => Color.FromArgb(90, 60, 170), "11" => ElevenDark ? Color.FromArgb(68, 72, 79) : Color.FromArgb(224, 232, 244), _ => Color.FromArgb(62, 62, 62)
    };

    private ClassicStartMenu(string style, Rectangle anchor)
    {
        _style = style;
        Text = T("Opsis Start", "Έναρξη Opsis") + " — " + style;
        AccessibleName = Text;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;
        Font = new Font(style == "XP" ? "Tahoma" : "Segoe UI", style == "XP" ? 8.25f : 9f);

        var area = Screen.FromRectangle(anchor).WorkingArea;
        if (style == "8") Bounds = area;
        else
        {
            var size = style switch { "11" => new Size(S(620), S(580)), "10" => new Size(S(670), S(560)), "XP" => new Size(S(384), S(500)), _ => new Size(S(410), S(530)) };
            size = new Size(Math.Min(size.Width, area.Width), Math.Min(size.Height, area.Height));
            Bounds = DesktopLauncher.StartBounds(anchor, area, size);
        }

        _list.Font = Font;
        _list.BackColor = ListBack;
        _list.ForeColor = ListInk;
        _list.AccessibleName = T("Applications", "Εφαρμογές");
        _list.DrawMode = style == "8" ? DrawMode.OwnerDrawFixed : DrawMode.OwnerDrawVariable;
        _list.ItemHeight = S(36);
        _list.MeasureItem += (_, e) => { if (e.Index >= 0 && e.Index < _rows.Length) e.ItemHeight = Height(_rows[e.Index]); };
        _list.DrawItem += DrawApp;
        App? At(Point p) { int i = _list.IndexFromPoint(p); return i >= 0 && i < _rows.Length && _list.GetItemRectangle(i).Contains(p) ? _rows[i].App : null; }
        _list.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left && At(e.Location) is { } app) Launch(app); };
        _list.MouseMove += (_, e) => { int i = _list.IndexFromPoint(e.Location); if (At(e.Location) is not null && i != _list.SelectedIndex) _list.SelectedIndex = i; };
        _list.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right && At(e.Location) is { } app) PinMenu(app, _list, e.Location); };
        _search.PlaceholderText = style switch
        {
            "7" => T("Search programs and files", "Αναζήτηση προγραμμάτων και αρχείων"),
            "Vista" => T("Start Search", "Έναρξη αναζήτησης"),
            _ => T("Search programs", "Αναζήτηση προγραμμάτων")
        };
        _search.AccessibleName = _search.PlaceholderText;
        _search.TextChanged += (_, _) => Filter();
        Controls.Add(_list);
        Controls.Add(_search);

        switch (style)
        {
            case "XP": LayoutXp(); break;
            case "10": LayoutTen(); break;
            case "11": LayoutEleven(); break;
            case "8": LayoutEight(); break;
            default: LayoutSeven(); break;
        }

        KeyDown += OnKey;
        KeyPress += OnType;
        Deactivate += (_, _) => { if (!_closing && _ownedPopup is null) Close(); };
        FormClosing += (_, _) => _closing = true;
        Shown += (_, _) => Load();
    }

    // XP had no search box on the menu, and 8 and 10 show one only when you type.
    private void OnType(object? sender, KeyPressEventArgs e)
    {
        if (_search.Focused || char.IsControl(e.KeyChar)) return;
        _search.Visible = true;
        _search.BringToFront();
        _search.Focus();
        _search.Text += e.KeyChar;
        _search.SelectionStart = _search.Text.Length;
        e.Handled = true;
    }

    private int Height(Row row) => row.App is null ? S(row.Header is null ? 9 : 28)
        : S(_style switch { "XP" => row.Title is null ? 34 : 40, "10" => 36, _ => 32 });

    private Button Item(string text, Action? action, Color ink, Rectangle bounds, Image? icon = null, bool bold = false)
    {
        var button = Link(text, action, ink);
        button.Bounds = bounds;
        if (bold) button.Font = new Font(Font, FontStyle.Bold);
        if (icon is not null) { button.Image = icon; button.ImageAlign = ContentAlignment.MiddleLeft; button.TextImageRelation = TextImageRelation.ImageBeforeText; }
        return button;
    }

    private Image? ShellPicture(string role, string target, int size)
    {
        var eraArt = EraShellIconArt.Render(_style, role, size);
        if (eraArt != null) { _pictures.Add(eraArt); return eraArt; }
        var (_, handle) = Icons(target);
        if (handle == IntPtr.Zero) return null;
        using var icon = System.Drawing.Icon.FromHandle(handle);
        using var full = icon.ToBitmap();
        var picture = new Bitmap(full, size, size);
        _pictures.Add(picture);
        return picture;
    }

    // A small coloured button face with a symbol of the Windows symbol font.
    private Bitmap Square(Color colour, string glyph, int size)
    {
        var picture = new Bitmap(size, size);
        using var g = Graphics.FromImage(picture);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var fill = new SolidBrush(colour);
        g.FillRectangle(fill, 0, 0, size - 1, size - 1);
        using var edge = new Pen(Color.White);
        g.DrawRectangle(edge, 0, 0, size - 1, size - 1);
        using var font = new Font("Segoe MDL2 Assets", size * .55f, GraphicsUnit.Pixel);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(glyph, font, Brushes.White, new RectangleF(0, 1, size, size), format);
        _pictures.Add(picture);
        return picture;
    }

    // A drawn picture for the user: a head and shoulders on a coloured square.
    private Bitmap Avatar(int size)
    {
        if (_faces.TryGetValue(size, out var known)) return known;
        var picture = _faces[size] = new Bitmap(size, size);
        using var g = Graphics.FromImage(picture);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var back = new LinearGradientBrush(new Rectangle(0, 0, size, size), Color.FromArgb(120, 186, 240), Color.FromArgb(34, 92, 170), 60f);
        g.FillRectangle(back, 0, 0, size, size);
        g.FillEllipse(Brushes.White, size * .31f, size * .16f, size * .38f, size * .38f);
        g.FillEllipse(Brushes.White, size * .16f, size * .60f, size * .68f, size * .70f);
        _pictures.Add(picture);
        return picture;
    }

    private static string Folder(Environment.SpecialFolder folder) => Environment.GetFolderPath(folder);

    private (string Text, string Icon, Action Open, bool Bold)? Place(string key)
    {
        bool xp = _style == "XP";
        return key switch
        {
            "documents" => (xp ? T("My Documents", "Τα έγγραφά μου") : T("Documents", "Έγγραφα"), "shell:Personal", () => Open(Folder(Environment.SpecialFolder.MyDocuments)), xp),
            "pictures" => (xp ? T("My Pictures", "Οι εικόνες μου") : T("Pictures", "Εικόνες"), "shell:My Pictures", () => Open(Folder(Environment.SpecialFolder.MyPictures)), xp),
            "music" => (xp ? T("My Music", "Η μουσική μου") : T("Music", "Μουσική"), "shell:My Music", () => Open(Folder(Environment.SpecialFolder.MyMusic)), xp),
            "downloads" => (T("Downloads", "Λήψεις"), "shell:Downloads", () => Open("explorer.exe", "shell:Downloads"), false),
            "recent" => (xp ? T("My Recent Documents", "Τα πρόσφατα έγγραφά μου") : T("Recent Items", "Πρόσφατα στοιχεία"), "shell:Recent", () => Open("explorer.exe", "shell:Recent"), false),
            "computer" => (xp ? T("My Computer", "Ο Υπολογιστής μου") : T("Computer", "Υπολογιστής"), "shell:MyComputerFolder", () => Open("explorer.exe", "shell:MyComputerFolder"), xp),
            "network" => (T("Network", "Δίκτυο"), "shell:NetworkPlacesFolder", () => Open("explorer.exe", "shell:NetworkPlacesFolder"), false),
            "control" => (T("Control Panel", "Πίνακας Ελέγχου"), "shell:ControlPanelFolder", () => Open("control.exe"), false),
            "devices" => (xp ? T("Printers and Faxes", "Εκτυπωτές και φαξ") : T("Devices and Printers", "Συσκευές και εκτυπωτές"), "shell:PrintersFolder", () => Open("control.exe", "printers"), false),
            "defaults" => (T("Default Programs", "Προεπιλεγμένα προγράμματα"), "shell:ControlPanelFolder", () => Open("ms-settings:defaultapps"), false),
            "settings" => (T("Settings", "Ρυθμίσεις"), "shell:AppsFolder\\windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel", () => Open("ms-settings:"), false),
            "search" => (T("Search", "Αναζήτηση"), "shell:::{2559a1f0-21d7-11d4-bdaf-00c04f60b9f0}", () => Open("explorer.exe", "search-ms:"), false),
            "run" => (T("Run…", "Εκτέλεση…"), "shell:::{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}", RunDialog, false),
            "opsis" => (T("Opsis settings", "Ρυθμίσεις Opsis"), Application.ExecutablePath, () => TrayApplicationContext.OpenPage?.Invoke("Settings"), false),
            _ => null
        };
    }

    // The right-hand column: places, with a gap wherever a key is empty.
    private void Column(string[] keys, int x, int y, int width, int height, Color ink, bool icons)
    {
        foreach (var key in keys)
        {
            if (Place(key) is not { } place) { y += S(9); continue; }
            // Keep the original text-only Vista/7 places except for the
            // dedicated OPSIS entry, which always uses our Spectrum identity.
            Item(place.Text, place.Open, ink, new Rectangle(x, y, width, height),
                icons || key == "opsis" ? ShellPicture(key, place.Icon, S(22)) : null, place.Bold);
            y += height;
        }
    }

    private Button AllPrograms(Rectangle bounds, Color ink, bool bold)
    {
        var button = Item("▶  " + T("All Programs", "Όλα τα προγράμματα"), null, ink, bounds, null, bold);
        button.Click += (_, _) =>
        {
            _allPrograms = !_allPrograms;
            button.Text = _allPrograms ? "◀  " + T("Back", "Πίσω") : "▶  " + T("All Programs", "Όλα τα προγράμματα");
            Filter();
        };
        button.FlatAppearance.MouseOverBackColor = Highlight;
        return button;
    }

    private void LayoutXp()
    {
        int width = ClientSize.Width, height = ClientSize.Height;
        int top = S(64), bottom = height - S(44), column = S(192);
        _list.Bounds = new Rectangle(S(2), top, column, bottom - top - S(36));
        AllPrograms(new Rectangle(S(2), bottom - S(35), column, S(33)), Color.Black, bold: true).TextAlign = ContentAlignment.MiddleCenter;
        _search.Bounds = new Rectangle(S(6), bottom - S(30), column - S(8), S(24));
        _search.Visible = false;
        Column(["documents", "recent", "pictures", "music", "computer", "", "control", "settings", "devices", "", "search", "run", "opsis"],
            column + S(8), top + S(2), width - column - S(12), S(29), Color.FromArgb(10, 36, 106), icons: true);

        var off = Item(T("Turn Off Computer", "Τερματισμός"), null, Color.White, new Rectangle(width - S(156), bottom + S(6), S(152), S(32)),
            Square(Color.FromArgb(214, 66, 36), "", S(22)));
        off.Click += (_, _) => Power("Shut down");
        var log = Item(T("Log Off", "Αποσύνδεση"), null, Color.White, new Rectangle(width - S(282), bottom + S(6), S(122), S(32)),
            Square(Color.FromArgb(232, 160, 26), "", S(22)));
        log.Click += (_, _) => Power("Sign out");
    }

    // 7 and Vista: programs to the left, places to the right on glass, the picture of the user above them.
    private void LayoutSeven()
    {
        int width = ClientSize.Width, height = ClientSize.Height;
        bool seven=_style=="7";
        int column=S(seven?248:236),listLeft=S(seven?10:9),top=S(seven?12:10),bottom=height-S(46);
        _list.Bounds=new Rectangle(listLeft,top,column,bottom-top-S(34));
        AllPrograms(new Rectangle(listLeft,_list.Bottom,column,S(32)),Color.FromArgb(24,24,24),bold:!seven).BackColor=Color.White;
        _search.Bounds=new Rectangle(listLeft,height-S(34),column,S(24));

        int x=column+S(18),w=width-x-S(8);
        var user = Item(Environment.UserName, () => Open(Folder(Environment.SpecialFolder.UserProfile)), Color.White, new Rectangle(x, S(seven?82:78), w, S(30)));
        user.Font = new Font(Font.FontFamily, 10.5f, _style == "Vista" ? FontStyle.Bold : FontStyle.Regular);
        string[] keys = _style == "7"
            ? ["documents", "pictures", "music", "downloads", "", "computer", "", "control", "devices", "defaults", "opsis"]
            : ["documents", "pictures", "music", "", "search", "recent", "computer", "network", "", "control", "defaults", "opsis"];
        // Vista has one additional place and three separate power controls.
        // Fit its place rows independently so the last link never overlaps power.
        int placesTop=S(seven?114:108),powerTop=height-S(42);
        int gaps=keys.Count(k=>string.IsNullOrEmpty(k)),places=keys.Length-gaps;
        int rowHeight=Math.Max(S(20),Math.Min(S(seven?29:27),(powerTop-placesTop-gaps*S(9))/Math.Max(1,places)));
        Column(keys,x,placesTop,w,rowHeight,Color.White,icons:false);

        if (seven)
        {
            var shut = Item(T("Shut down", "Τερματισμός"), null, Color.White, new Rectangle(x, height - S(37), Math.Max(S(55),Math.Min(S(96),w-S(26))), S(28)));
            shut.TextAlign = ContentAlignment.MiddleCenter;
            shut.BackColor = Color.FromArgb(120, 190, 215, 245);
            shut.Click += (_, _) => Power("Shut down");
            var more = Item("▸", null, Color.White, new Rectangle(shut.Right+S(1),height-S(37),S(24),S(28)));
            more.BackColor = shut.BackColor;
            more.AccessibleName = T("More power options", "Άλλες επιλογές τροφοδοσίας");
            more.Click += (_, _) => PowerMenu(more);
        }
        else
        {
            int left = x + S(2);
            foreach (var (glyph, colour, name, action) in new (string, Color, string, Action<Control>)[]
            {
                ("", Color.FromArgb(214, 122, 24), T("Shut down", "Τερματισμός"), _ => Power("Shut down")),
                ("", Color.FromArgb(90, 104, 122), T("Lock", "Κλείδωμα"), _ => Power("Lock")),
                ("", Color.FromArgb(90, 104, 122), T("More power options", "Άλλες επιλογές τροφοδοσίας"), PowerMenu)
            })
            {
                var button = Item("", null, Color.White, new Rectangle(left, height - S(38), S(38), S(30)));
                button.Image = Square(colour, glyph, S(24));
                button.AccessibleName = name;
                _tips.SetToolTip(button, name);
                button.Click += (_, _) => action(button);
                left += S(42);
            }
        }
    }

    // 10: a narrow rail, the alphabetical list and the tiles.
    private void LayoutTen()
    {
        int rail = S(48), column = S(262), height = ClientSize.Height;
        int y = height - S(48);
        var glyphs = new Font("Segoe MDL2 Assets", 12f);
        Button Rail(string glyph, string name, int at)
        {
            var button = Item(glyph, null, Color.White, new Rectangle(0, at, rail, S(48)));
            button.Font = glyphs;
            button.TextAlign = ContentAlignment.MiddleCenter;
            button.AccessibleName = name;
            _tips.SetToolTip(button, name);
            return button;
        }
        foreach (var (glyph, name, action) in new (string, string, Action<Control>)[]
        {
            ("", T("Power", "Τροφοδοσία"), PowerMenu),
            ("", T("Settings", "Ρυθμίσεις"), _ => { Close(); Open("ms-settings:"); }),
            ("", T("Pictures", "Εικόνες"), _ => { Close(); Open(Folder(Environment.SpecialFolder.MyPictures)); }),
            ("", T("Documents", "Έγγραφα"), _ => { Close(); Open(Folder(Environment.SpecialFolder.MyDocuments)); }),
            ("", Environment.UserName, _ => { Close(); Open(Folder(Environment.SpecialFolder.UserProfile)); })
        })
        {
            var button = Rail(glyph, name, y);
            button.Click += (_, _) => action(button);
            y -= S(48);
        }
        Rail("", T("Opsis settings", "Ρυθμίσεις Opsis"), 0).Click += (_, _) => { Close(); TrayApplicationContext.OpenPage?.Invoke("Settings"); };
        _list.Bounds = new Rectangle(rail, S(6), column, height - S(12));
        _search.Bounds = new Rectangle(rail + S(8), height - S(34), column - S(16), S(24));
        _search.Visible = false;
        _tiles.Bounds = new Rectangle(rail + column + S(14), S(10), ClientSize.Width - rail - column - S(18), height - S(16));
        Controls.Add(_tiles);
    }

    // Windows 11-inspired companion: explicit pins, all apps, live search
    // and existing admitted user/power actions. No invented recent documents.
    private void LayoutEleven()
    {
        int w=ClientSize.Width,h=ClientSize.Height,margin=S(24);
        _search.Bounds=new Rectangle(margin,S(20),w-2*margin,S(34));
        _search.BackColor=ListBack;
        _search.ForeColor=ListInk;
        _elevenHeading=new Label { Text=T("Pinned","Καρφιτσωμένα"), Location=new Point(margin,S(72)),
            AutoSize=true, BackColor=Color.Transparent, ForeColor=ListInk, Font=new Font(Font,FontStyle.Bold) };
        Controls.Add(_elevenHeading);
        _elevenToggle=Item(T("All apps ›","Όλες οι εφαρμογές ›"),null,ListInk,new Rectangle(w-margin-S(132),S(62),S(132),S(36)));
        _elevenToggle.TextAlign=ContentAlignment.MiddleCenter;
        _elevenToggle.Click+=(_,_)=>{_allPrograms=!_allPrograms;_search.Clear();Filter();if(_allPrograms)_list.Focus();else _search.Focus();};
        var area=new Rectangle(margin,S(110),w-2*margin,h-S(184));
        _tiles.Bounds=area; _list.Bounds=area; _list.Visible=false;
        Controls.Add(_tiles);
        var user=Item(Environment.UserName,()=>Open(Folder(Environment.SpecialFolder.UserProfile)),ListInk,
            new Rectangle(margin,h-S(60),S(200),S(44)));
        user.Image=Avatar(S(30)); user.TextImageRelation=TextImageRelation.ImageBeforeText;
        Item(T("Settings","Ρυθμίσεις"),()=>Open("ms-settings:"),ListInk,
            new Rectangle(w-margin-S(206),h-S(60),S(124),S(44)));
        var power=Item(T("Power","Τροφοδοσία"),null,ListInk,new Rectangle(w-margin-S(82),h-S(60),S(82),S(44)));
        power.Click+=(_,_)=>PowerMenu(power);
    }

    private void FillElevenPins(Dictionary<string,int> pins)
    {
        if (_cache is null) return;
        var chosen=_cache.Where(a=>pins.ContainsKey(a.Target)).OrderBy(a=>pins[a.Target]).Take(250).ToArray();
        if(!BeginTileRefresh(chosen,pins))return;
        foreach(Control old in _tiles.Controls.Cast<Control>().ToArray())
        { (old as Button)?.Image?.Dispose(); old.Dispose(); }
        if(chosen.Length==0)
        {
            _tiles.Controls.Add(new Label { AutoSize=false, Width=Math.Max(S(100),_tiles.Width-S(20)),
                Height=S(70), TextAlign=ContentAlignment.MiddleCenter, ForeColor=ListInk,
                Text=T("Pin shortcuts from All apps to make them appear here.","Καρφιτσώστε συντομεύσεις από τις εφαρμογές για να εμφανιστούν εδώ.") });
            return;
        }
        int gap=S(6), across=6, cell=Math.Max(S(40),(_tiles.ClientSize.Width-S(20)-(across-1)*gap)/across);
        int height=S(86);
        for(int i=0;i<chosen.Length;i++)
        {
            var app=chosen[i];
            var tile=new Button { Bounds=new Rectangle((i%across)*(cell+gap),(i/across)*(height+gap),cell,height),
                FlatStyle=FlatStyle.Flat, BackColor=ListBack, ForeColor=ListInk, AutoEllipsis=true,
                Text=app.Name, AccessibleName=app.Name, TextAlign=ContentAlignment.MiddleCenter,
                ImageAlign=ContentAlignment.MiddleCenter, TextImageRelation=TextImageRelation.ImageAboveText, UseMnemonic=false };
            tile.FlatAppearance.BorderSize=0; tile.FlatAppearance.MouseOverBackColor=Highlight;
            var handle=app.Icon32!=IntPtr.Zero?app.Icon32:app.Icon16;
            if(handle!=IntPtr.Zero)
                using(var icon=System.Drawing.Icon.FromHandle(handle)) tile.Image=icon.ToBitmap();
            tile.Click+=(_,_)=>Launch(app);
            tile.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Apps&&e.Modifiers==Keys.None){e.Handled=true;e.SuppressKeyPress=true;PinMenu(app,tile,new Point(0,tile.Height));}};
            tile.MouseUp+=(_,e)=>{if(e.Button==MouseButtons.Right)PinMenu(app,tile,e.Location);};
            _tiles.Controls.Add(tile);
        }
    }

    // 8: the full screen of tiles.
    private void LayoutEight()
    {
        int width = ClientSize.Width, height = ClientSize.Height;
        Controls.Add(new Label { Text = T("Start", "Έναρξη"), ForeColor = Color.White, BackColor = Color.Transparent, AutoSize = true,
            Font = new Font("Segoe UI Light", 32f), Location = new Point(S(110), S(40)) });
        _search.Bounds = new Rectangle(width - S(360), S(100), S(290), S(28));
        _search.Visible = false;
        _tiles.Bounds = new Rectangle(S(116), S(136), width - S(160), height - S(214));
        _list.Bounds = _tiles.Bounds;
        _list.MultiColumn = true;
        _list.ColumnWidth = S(280);
        _list.Visible = false;
        Controls.Add(_tiles);
        var all = Item("", null, Color.White, new Rectangle(S(116), height - S(62), S(36), S(36)));
        all.Font = new Font("Segoe MDL2 Assets", 11f);
        all.TextAlign = ContentAlignment.MiddleCenter;
        all.FlatAppearance.BorderSize = 2;
        all.FlatAppearance.BorderColor = Color.White;
        all.AccessibleName = T("All apps", "Όλες οι εφαρμογές");
        _eightToggle=all;
        all.Click += (_, _) =>
        {
            _allPrograms=!_allPrograms;
            _search.Clear();Filter();
            if(_list.Visible)_list.Focus();else FocusFirstTile();
        };
        var user = Item(Environment.UserName, () => Open(Folder(Environment.SpecialFolder.UserProfile)), Color.White,
            new Rectangle(width - S(400), S(46), S(240), S(46)));
        user.Image = Avatar(S(40));
        user.TextImageRelation = TextImageRelation.TextBeforeImage;
        user.TextAlign = user.ImageAlign = ContentAlignment.MiddleRight;
        user.Font = new Font("Segoe UI", 12f);
        int x = width - S(150);
        foreach (var (glyph, name, action) in new (string, string, Action<Control>)[]
        {
            ("", T("Power", "Τροφοδοσία"), PowerMenu),
            ("", T("Search", "Αναζήτηση"), _ => { _search.Visible = true; _search.Focus(); })
        })
        {
            var button = Item(glyph, null, Color.White, new Rectangle(x, S(48), S(42), S(42)));
            button.Font = new Font("Segoe MDL2 Assets", 14f);
            button.TextAlign = ContentAlignment.MiddleCenter;
            button.AccessibleName = name;
            button.Click += (_, _) => action(button);
            x += S(46);
        }
    }

    private Button Link(string text, Action? action, Color color)
    {
        var button = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, ForeColor = color, BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, AccessibleName = text, UseMnemonic = false
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(90, Highlight);
        if (action is not null) button.Click += (_, _) => { Close(); action(); };
        Controls.Add(button);
        return button;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        int width = ClientSize.Width, height = ClientSize.Height;
        if (width < 2 || height < 2) return;
        void Fill(Rectangle r, Color top, Color bottom)
        {
            if (r.Width < 1 || r.Height < 1) return;
            using var brush = new LinearGradientBrush(r, top, bottom, LinearGradientMode.Vertical);
            g.FillRectangle(brush, r);
        }
        void Solid(Rectangle r, Color colour) { using var brush = new SolidBrush(colour); g.FillRectangle(brush, r); }
        void Frame(Rectangle r, Color colour, float thickness = 1) { using var pen = new Pen(colour, thickness); g.DrawRectangle(pen, r); }
        switch (_style)
        {
            case "XP":
                Fill(new Rectangle(0, 0, width, S(62)), Color.FromArgb(58, 140, 236), Color.FromArgb(22, 80, 194));
                g.DrawImage(Avatar(S(46)), S(8), S(8));
                Frame(new Rectangle(S(7), S(7), S(47), S(47)), Color.White, 2);
                using (var name = new Font("Tahoma", 11.5f, FontStyle.Bold))
                    TextRenderer.DrawText(g, Environment.UserName, name, new Rectangle(S(64), 0, width - S(70), S(62)), Color.White,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                Solid(new Rectangle(0, S(62), width, height - S(106)), Color.White);
                Solid(new Rectangle(0, S(61), width, S(3)), Color.FromArgb(244, 150, 40));
                Solid(new Rectangle(S(195), S(64), width - S(195), height - S(108)), Color.FromArgb(211, 229, 250));
                Solid(new Rectangle(S(195), S(64), 1, height - S(108)), Color.FromArgb(149, 189, 238));
                Solid(new Rectangle(S(8), height - S(81), S(178), 1), Color.FromArgb(200, 200, 200));
                Fill(new Rectangle(0, height - S(44), width, S(44)), Color.FromArgb(64, 138, 232), Color.FromArgb(24, 84, 200));
                Frame(new Rectangle(0, 0, width - 1, height - 1), Color.FromArgb(20, 76, 190), 2);
                break;
            case "Vista":
            case "7":
                bool seven = _style == "7";
                Fill(ClientRectangle, seven ? Color.FromArgb(82, 122, 172) : Color.FromArgb(52, 60, 70), seven ? Color.FromArgb(30, 56, 96) : Color.FromArgb(4, 6, 10));
                Fill(new Rectangle(0, 0, width, height / 4), Color.FromArgb(seven ? 110 : 70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
                int panelRight=_list.Right+S(4);
                var whitePanel=new Rectangle(S(6),S(7),Math.Max(1,panelRight-S(6)),Math.Max(1,height-S(52)));
                Solid(whitePanel,Color.White);
                Frame(whitePanel,Color.FromArgb(120,0,0,0));
                Solid(new Rectangle(_list.Left+S(8),_list.Bottom-1,Math.Max(1,_list.Width-S(16)),1),Color.FromArgb(214,214,214));
                int portrait=S(seven?62:68);
                var face=new Rectangle(panelRight+(width-panelRight-portrait)/2,S(seven?12:5),portrait,portrait);
                Fill(face,seven?Color.FromArgb(235,244,252):Color.FromArgb(201,222,238),seven?Color.FromArgb(136,181,218):Color.FromArgb(55,83,104));
                g.DrawImage(Avatar(portrait-S(8)),face.X+S(4),face.Y+S(4));
                Frame(face,Color.FromArgb(150,20,40,70),seven?1:2);
                Frame(new Rectangle(0, 0, width - 1, height - 1), Color.FromArgb(150, 200, 225, 255));
                break;
            case "11":
                Solid(ClientRectangle, ListBack);
                Solid(new Rectangle(0,height-S(70),width,S(70)), ElevenDark ? Color.FromArgb(30,32,36) : Color.FromArgb(234,238,244));
                Frame(new Rectangle(0,0,width-1,height-1),ElevenDark?Color.FromArgb(74,76,80):Color.FromArgb(208,215,225));
                break;
            case "10":
                Solid(ClientRectangle, Color.FromArgb(31, 31, 31));
                Solid(new Rectangle(0, 0, S(48), height), Color.FromArgb(43, 43, 43));
                using (var head = new Font("Segoe UI", 9f, FontStyle.Bold))
                    TextRenderer.DrawText(g, T("Pinned", "Καρφιτσωμένα"), head, new Point(_tiles.Left + S(2), S(10)), Color.White);
                break;
            default:
                Solid(ClientRectangle, Color.FromArgb(37, 0, 95));
                break;
        }
    }

    private void DrawApp(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _rows.Length) return;
        var row = _rows[e.Index];
        var g = e.Graphics;
        bool selected = row.App is not null && (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(selected ? Highlight : ListBack)) g.FillRectangle(back, e.Bounds);
        if (row.Header is { } header)
        {
            TextRenderer.DrawText(g, header, _list.Font, new Rectangle(e.Bounds.Left + S(10), e.Bounds.Top, e.Bounds.Width, e.Bounds.Height), ListInk,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            return;
        }
        if (row.App is not { } app)
        {
            using var line = new Pen(_style is "8" or "10" ? Color.FromArgb(80, 80, 80) : Color.FromArgb(200, 200, 200));
            g.DrawLine(line, e.Bounds.Left + S(8), e.Bounds.Top + e.Bounds.Height / 2, e.Bounds.Right - S(8), e.Bounds.Top + e.Bounds.Height / 2);
            return;
        }
        int size = Math.Min(S(_style == "XP" ? 30 : 24), e.Bounds.Height - S(4));
        var icon = app.Icon32 != IntPtr.Zero ? app.Icon32 : app.Icon16;
        if (icon != IntPtr.Zero)
        {
            var dc = g.GetHdc();
            try { DrawIconEx(dc, e.Bounds.Left + S(6), e.Bounds.Top + (e.Bounds.Height - size) / 2, icon, size, size, 0, IntPtr.Zero, 3); }
            finally { g.ReleaseHdc(dc); }
        }
        var ink = selected && _style == "XP" ? Color.White : ListInk;
        var area = new Rectangle(e.Bounds.Left + S(12) + size, e.Bounds.Top, e.Bounds.Width - S(16) - size, e.Bounds.Height);
        const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        if (row.Title is { } title)
        {
            using var bold = new Font(_list.Font, FontStyle.Bold);
            TextRenderer.DrawText(g, title, bold, new Rectangle(area.X, area.Y + S(4), area.Width, S(16)), ink, flags);
            TextRenderer.DrawText(g, app.Name, _list.Font, new Rectangle(area.X, area.Y + S(20), area.Width, S(16)),
                selected && _style == "XP" ? Color.White : Color.Gray, flags);
        }
        else TextRenderer.DrawText(g, app.Name, _list.Font, area, ink, flags | TextFormatFlags.VerticalCenter);
    }

    private async new void Load()
    {
        try
        {
            if (_cache is null || DateTime.UtcNow - _cachedAt > TimeSpan.FromMinutes(5))
            {
                var found = await RunSta(ReadApps);
                _cache = found; _cachedAt = DateTime.UtcNow;
            }
            if (!IsDisposed) Filter();
        }
        catch (Exception ex) { RotatingLogger.Write("Classic Start: " + ex.Message); }
    }

    private void Filter()
    {
        if (_cache is null || IsDisposed) return;
        var pins = Pins();
        var words = _search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var apps = _cache.Select(a => a with { PinRank = pins.TryGetValue(a.Target, out int rank) ? rank : int.MaxValue })
            .Where(a => words.All(w => SearchLanguage.Score(a.Name, w) >= 0))
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();

        var rows = new List<Row>();
        if (words.Length > 0 || _allPrograms || _style is "8" or "11") rows.AddRange(apps.Select(a => new Row(a)));
        else if (_style == "10")
        {
            foreach (var group in apps.GroupBy(a => a.Name.Length > 0 && char.IsLetter(a.Name[0]) ? char.ToUpper(a.Name[0]).ToString() : "#"))
            {
                rows.Add(new Row(Header: group.Key));
                rows.AddRange(group.Select(a => new Row(a)));
            }
        }
        else rows.AddRange(FrontPage(apps));
        string? selectedTarget=SelectedApp()?.Target;
        _rows = rows.ToArray();
        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            _list.Items.AddRange(_rows.Select(r => (object)(r.App?.Name ?? r.Header ?? "-")).ToArray());
            int retained=selectedTarget==null?-1:Array.FindIndex(_rows,r=>string.Equals(r.App?.Target,selectedTarget,StringComparison.OrdinalIgnoreCase));
            if(retained>=0)_list.SelectedIndex=retained;
            else if(words.Length>0)Select(0,1);
        }
        finally{_list.EndUpdate();}
        if(_style=="8")
        {
            bool showList=_allPrograms||words.Length>0;
            _list.Visible=showList;_tiles.Visible=!showList;
            if(_eightToggle!=null)
            {
                _eightToggle.Text=showList?"":"";
                _eightToggle.AccessibleName=showList?T("Back to tiles","Επιστροφή στα πλακίδια"):T("All apps","Όλες οι εφαρμογές");
            }
        }
        if (_style is "10" or "8") FillTiles(pins);
        if (_style == "11")
        {
            bool showList=_allPrograms||words.Length>0;
            _list.Visible=showList; _tiles.Visible=!showList;
            if(_elevenHeading!=null)_elevenHeading.Text=words.Length>0?T("Search results","Αποτελέσματα αναζήτησης"):showList?T("All apps","Όλες οι εφαρμογές"):T("Pinned","Καρφιτσωμένα");
            if(_elevenToggle!=null)_elevenToggle.Text=_allPrograms?T("‹ Back","‹ Πίσω"):T("All apps ›","Όλες οι εφαρμογές ›");
            if(!showList)FillElevenPins(pins);
        }
        Invalidate();
    }

    // XP, Vista and 7 show a short list first: the browser and the mail program (XP names them), the pinned and the
    // everyday programs, as many as fit. "All Programs" shows the rest.
    private List<Row> FrontPage(App[] apps)
    {
        var rows = new List<Row>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        App? Named(params string[] names) => names.Select(n => apps.FirstOrDefault(a => a.Name.Contains(n, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(a => a is not null);
        void Add(App? app, string? title = null) { if (app is not null && taken.Add(app.Target)) rows.Add(new Row(app, Title: title)); }
        if (_style == "XP")
        {
            Add(Named("Firefox", "Chrome", "Edge"), "Internet");
            Add(Named("Outlook", "Thunderbird", "Mail"), "E-mail");
            if (rows.Count > 0) rows.Add(new Row());
        }
        foreach (var app in apps.Where(a => a.PinRank != int.MaxValue).OrderBy(a => a.PinRank)) Add(app);
        foreach (var name in new[] { "Edge", "File Explorer", "Εξερεύνηση αρχείων", "Notepad", "Σημειωματάριο", "Paint", "Ζωγραφική", "Calculator", "Αριθμομηχανή", "Media Player", "Photos", "Φωτογραφίες" })
            Add(Named(name));
        foreach (var app in apps) { if (rows.Count >= 16) break; Add(app); }
        int used = 0;
        return rows.TakeWhile(r => (used += Height(r)) <= _list.Height).ToList();
    }

    // Moves to the next application row from "start" in the given direction.
    private void Select(int start, int step)
    {
        for (int i = start; i >= 0 && i < _rows.Length; i += step)
            if (_rows[i].App is not null) { _list.SelectedIndex = i; return; }
    }

    private void FillTiles(Dictionary<string, int> pins)
    {
        bool eight = _style == "8";
        // Pinned programs first; a new user gets the first programs by name.
        var chosen = _cache!.OrderBy(a => pins.TryGetValue(a.Target, out int rank) ? rank : int.MaxValue)
            .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).Take(eight ? 30 : 11).ToArray();
        if(!BeginTileRefresh(chosen,pins))return;
        foreach (Control old in _tiles.Controls.Cast<Control>().ToArray()) { (old as Button)?.Image?.Dispose(); old.Dispose(); }
        var tints = new[] { Color.FromArgb(0, 171, 169), Color.FromArgb(0, 138, 0), Color.FromArgb(218, 83, 44), Color.FromArgb(120, 60, 186),
            Color.FromArgb(45, 137, 239), Color.FromArgb(185, 29, 71), Color.FromArgb(214, 128, 0) };
        // A grid of square cells; some tiles are two cells wide. 8 fills columns of two cells, then moves right; 10 fills rows.
        int cell = S(eight ? 120 : 100), gap = S(eight ? 8 : 4), top = eight ? 0 : S(24);
        int rows = Math.Max(1, (_tiles.Height - top + gap) / (cell + gap));
        int across = eight ? 2 : Math.Max(2, (_tiles.Width + gap) / (cell + gap));
        int column = 0, row = 0, group = 0;
        for (int i = 0; i < chosen.Length; i++)
        {
            var app = chosen[i];
            bool wide = eight ? i % 5 == 0 : i == 0;
            if (wide && column + 2 > across) { column = 0; row++; }
            if (eight && row >= rows) { row = 0; column = 0; group++; }
            var bounds = new Rectangle(group * (2 * (cell + gap) + S(16)) + column * (cell + gap), top + row * (cell + gap),
                wide ? 2 * cell + gap : cell, cell);
            column += wide ? 2 : 1;
            if (column >= across) { column = 0; row++; }
            var tile = new Button
            {
                Bounds = bounds, FlatStyle = FlatStyle.Flat, ForeColor = Color.White, Text = app.Name, TextAlign = ContentAlignment.BottomLeft,
                ImageAlign = ContentAlignment.MiddleCenter, AutoEllipsis = true, AccessibleName = app.Name, UseMnemonic = false,
                BackColor = eight ? tints[i % tints.Length] : Color.FromArgb(0, 120, 215)
            };
            if (!eight) tile.Font = new Font(Font.FontFamily, 7.5f);
            tile.FlatAppearance.BorderSize = 0;
            var handle = app.Icon32 != IntPtr.Zero ? app.Icon32 : app.Icon16;
            if (handle != IntPtr.Zero)
                using (var icon = System.Drawing.Icon.FromHandle(handle)) tile.Image = icon.ToBitmap();
            tile.Click += (_, _) => Launch(app);
            tile.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Apps&&e.Modifiers==Keys.None){e.Handled=true;e.SuppressKeyPress=true;PinMenu(app,tile,new Point(0,tile.Height));}};
            tile.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) PinMenu(app, tile, e.Location); };
            _tiles.Controls.Add(tile);
        }
    }

    private bool BeginTileRefresh(App[] chosen,Dictionary<string,int> pins)
    {
        // A cache refresh may have the same count, but different names or
        // shortcut identities. Include actual order and geometry as well.
        string signature=System.Text.Json.JsonSerializer.Serialize(new
        {
            _tiles.ClientSize.Width,_tiles.ClientSize.Height,DeviceDpi,
            Apps=chosen.Select(a=>new {a.Target,a.Name,Rank=pins.TryGetValue(a.Target,out int rank)?rank:int.MaxValue})
        });
        if(ReferenceEquals(_tileSource,_cache)&&_tileSignature==signature)return false;
        _tileSource=_cache;_tileSignature=signature;return true;
    }

    private App? SelectedApp()=>_list.SelectedIndex>=0&&_list.SelectedIndex<_rows.Length?_rows[_list.SelectedIndex].App:null;
    private void FocusFirstTile()
    {
        if(_tiles.Visible&&_tiles.Controls.OfType<Button>().FirstOrDefault(b=>b.CanFocus) is { } first)first.Focus();
        else if(_list.Visible)_list.Focus();
        else if(_eightToggle is {CanFocus:true})_eightToggle.Focus();
        else if(_search.Visible)_search.Focus();
    }

    private static Dictionary<string, int> Pins()
    {
        try
        {
            return StartStudioPreferences.Read().PinnedShortcuts.Select((path, rank) => (path, rank))
                .GroupBy(x => x.path, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().rank, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) { RotatingLogger.Write("Classic Start pins: " + ex.Message); return new(StringComparer.OrdinalIgnoreCase); }
    }

    private Control? _ownedPopup;

    private void Popup(ContextMenuStrip menu, Control owner, Point at)
    {
        _ownedPopup = menu;
        menu.Closed += (_, _) =>
        {
            _ownedPopup = null;
            if (!IsDisposed) BeginInvoke(() => { menu.Dispose(); if (!IsDisposed && ActiveForm != this) Close(); });
        };
        menu.Show(owner, at);
    }

    private void PinMenu(App app, Control owner, Point at)
    {
        if (!app.Target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return;   // Store apps cannot be pinned here yet
        var menu = new ContextMenuStrip();
        // A tile may retain its initial record after an unpin. Read the
        // current preference, never infer it from that cached rank.
        bool pinned = Pins().ContainsKey(app.Target);
        menu.Items.Add(pinned ? T("Unpin", "Ξεκαρφίτσωμα") : T("Pin", "Καρφίτσωμα"), null, (_, _) =>
        {
            try { StartStudioPreferences.SetPinned(app.Target, !pinned); Filter(); }
            catch (Exception ex) { RotatingLogger.Write("Classic Start pin: " + ex.Message); }
        });
        Popup(menu, owner, at);
    }

    private void PowerMenu(Control owner)
    {
        var menu = new ContextMenuStrip();
        foreach (var (action, label) in new[] { ("Lock", T("Lock", "Κλείδωμα")), ("Sign out", T("Sign out", "Αποσύνδεση")),
            ("Restart", T("Restart", "Επανεκκίνηση")), ("Shut down", T("Shut down", "Τερματισμός")) })
            menu.Items.Add(label, null, (_, _) => Power(action));
        Popup(menu, owner, new Point(owner.Width, 0));
    }

    private void Power(string action) { Close(); DesktopLauncher.RunPowerAction(action); }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if(e.Modifiers!=Keys.None||_ownedPopup!=null)return;
        bool listInput=_list.Visible&&(_search.Focused||_list.Focused);
        switch (e.KeyCode)
        {
            case Keys.Escape: Close(); break;
            case Keys.Down when listInput:
                Select(_list.SelectedIndex+1,1);if(SelectedApp()!=null)_list.Focus();break;
            case Keys.Up when listInput:
                Select(_list.SelectedIndex<0?_rows.Length-1:_list.SelectedIndex-1,-1);if(SelectedApp()!=null)_list.Focus();break;
            case Keys.Enter when listInput&&SelectedApp() is { } app: Launch(app);break;
            case Keys.Apps when _list.Focused&&SelectedApp() is { } selected:
                var rect=_list.GetItemRectangle(_list.SelectedIndex);PinMenu(selected,_list,new Point(rect.Left,rect.Bottom));break;
            default: return;
        }
        e.Handled=true;e.SuppressKeyPress=true;
    }

    private void Launch(App app)
    {
        Close();
        try
        {
            if (app.Target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) Process.Start("explorer.exe", app.Target);
            else if (StartStudioPreferences.CanLaunchShortcut(app.Target)) Process.Start(new ProcessStartInfo(app.Target) { UseShellExecute = true });
            else RotatingLogger.Write("Classic Start: shortcut is no longer available or is linked.");
        }
        catch (Exception ex) { RotatingLogger.Write("Classic Start launch: " + ex.Message); }
    }

    private static void Open(string target, string arguments = "")
    {
        if (string.IsNullOrEmpty(target)) return;
        try { Process.Start(new ProcessStartInfo(target, arguments) { UseShellExecute = true }); }
        catch (Exception ex) { RotatingLogger.Write("Classic Start: " + ex.Message); }
    }

    private static void RunDialog()
    {
        try
        {
            var type = Type.GetTypeFromProgID("Shell.Application");
            if (type is null) return;
            dynamic shell = Activator.CreateInstance(type)!;
            shell.FileRun();
            Marshal.FinalReleaseComObject(shell);
        }
        catch (Exception ex) { RotatingLogger.Write("Classic Start run: " + ex.Message); }
    }

    private static Task<T2> RunSta<T2>(Func<T2> work)
    {
        var done = new TaskCompletionSource<T2>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => { try { done.SetResult(work()); } catch (Exception ex) { done.SetException(ex); } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    // Start menu shortcuts plus the Store applications of the Windows applications folder.
    private static App[] ReadApps()
    {
        var apps = new Dictionary<string, App>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var shortcut in StartStudioPreferences.ScanShortcuts(CancellationToken.None))
        {
            if (shortcut.Name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase)) continue;
            var (small, large) = Icons(shortcut.Path);
            apps.TryAdd(shortcut.Name, new App(shortcut.Name, shortcut.Path, small, large, int.MaxValue));
        }
        try
        {
            var type = Type.GetTypeFromProgID("Shell.Application");
            if (type is not null)
            {
                dynamic shell = Activator.CreateInstance(type)!;
                dynamic items = shell.NameSpace("shell:AppsFolder").Items();
                int count = items.Count;
                for (int i = 0; i < count && apps.Count < 3000; i++)
                {
                    dynamic item = items.Item(i);
                    string name = item.Name, id = item.Path;
                    // Store application identifiers look like "Family_hash!App".
                    if (string.IsNullOrWhiteSpace(name) || !id.Contains('!') || apps.ContainsKey(name)) continue;
                    var target = "shell:AppsFolder\\" + id;
                    var (small, large) = Icons(target);
                    apps.Add(name, new App(name, target, small, large, int.MaxValue));
                }
                Marshal.FinalReleaseComObject(shell);
            }
        }
        catch (Exception ex) { RotatingLogger.Write("Classic Start applications folder: " + ex.Message); }
        return apps.Values.ToArray();
    }

    // The handles are kept for the life of the process, one pair per application (the list is cached).
    private static readonly Dictionary<string, (IntPtr, IntPtr)> IconCache = new(StringComparer.OrdinalIgnoreCase);

    private static (IntPtr Small, IntPtr Large) Icons(string target)
    {
        lock (IconCache)
        {
            if (IconCache.TryGetValue(target, out var known)) return known;
            var result = (IntPtr.Zero, IntPtr.Zero);
            if (SHParseDisplayName(target, IntPtr.Zero, out var id, 0, out _) == 0 && id != IntPtr.Zero)
            {
                try
                {
                    var info = new SHFILEINFO();
                    // Through the system image list: the icon without the shortcut arrow.
                    var list = SHGetFileInfo(id, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x4008 /* PIDL, SYSICONINDEX */);
                    if (list != IntPtr.Zero) result = (IntPtr.Zero, ImageList_GetIcon(list, info.IconIndex, 1 /* transparent */));
                }
                finally { Marshal.FreeCoTaskMem(id); }
            }
            IconCache[target] = result;
            return result;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (Control tile in _tiles.Controls) (tile as Button)?.Image?.Dispose();
            _tips.Dispose();
            foreach (var picture in _pictures) picture.Dispose();
        }
        base.Dispose(disposing);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr Icon; public int IconIndex; public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHParseDisplayName(string name, IntPtr context, out IntPtr id, uint attributes, out uint found);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHGetFileInfoW")] private static extern IntPtr SHGetFileInfo(IntPtr id, uint attributes, ref SHFILEINFO info, uint size, uint flags);
    [DllImport("comctl32.dll")] private static extern IntPtr ImageList_GetIcon(IntPtr list, int index, uint flags);
    [DllImport("user32.dll")] private static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int width, int height, uint step, IntPtr brush, uint flags);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
}
