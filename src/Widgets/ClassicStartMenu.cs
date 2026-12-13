using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using MotionDesk.Services;
using MotionDesk.UI;

namespace MotionDesk.Widgets;

/// <summary>
/// Opsis' own Start menu in the layouts people remember (XP, Vista, 7, 8, 10). Drawn by Opsis with its own
/// colours and no third-party artwork. It does not change the Windows Start menu.
/// </summary>
internal sealed class ClassicStartMenu : Form
{
    internal sealed record App(string Name, string Target, IntPtr Icon16, IntPtr Icon32, int PinRank);

    private sealed record Palette(Color Back, Color Back2, Color List, Color ListText, Color Side, Color SideText,
        Color Accent, Color Bar, Color BarText);

    private static ClassicStartMenu? _open;
    private static App[]? _cache;
    private static DateTime _cachedAt;

    private readonly string _style;
    private readonly Palette _colors;
    private readonly ListBox _list = new() { DrawMode = DrawMode.OwnerDrawFixed, BorderStyle = BorderStyle.None, IntegralHeight = false };
    private readonly TextBox _search = new() { BorderStyle = BorderStyle.FixedSingle };
    private readonly FlowLayoutPanel _tiles = new() { AutoScroll = true, BackColor = Color.Transparent };
    private readonly ToolTip _tips = new();
    private App[] _apps = [];
    private bool _closing;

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
        menu._search.Focus();
    }

    internal static bool IsOpen => _open is { IsDisposed: false };
    internal static void CloseOpen() => _open?.Close();

    private ClassicStartMenu(string style, Rectangle anchor)
    {
        _style = style;
        _colors = style switch
        {
            "XP" => new(Color.FromArgb(33, 87, 204), Color.FromArgb(68, 130, 232), Color.White, Color.Black,
                Color.FromArgb(214, 229, 250), Color.FromArgb(10, 36, 106), Color.FromArgb(49, 106, 197), Color.FromArgb(44, 100, 214), Color.White),
            "Vista" => new(Color.FromArgb(52, 66, 80), Color.FromArgb(12, 17, 24), Color.White, Color.FromArgb(20, 20, 20),
                Color.Transparent, Color.White, Color.FromArgb(160, 205, 240), Color.Transparent, Color.White),
            "7" => new(Color.FromArgb(206, 222, 240), Color.FromArgb(150, 178, 214), Color.White, Color.FromArgb(25, 25, 25),
                Color.Transparent, Color.FromArgb(14, 30, 58), Color.FromArgb(205, 232, 252), Color.Transparent, Color.FromArgb(14, 30, 58)),
            "8" => new(Color.FromArgb(30, 14, 74), Color.FromArgb(30, 14, 74), Color.FromArgb(30, 14, 74), Color.White,
                Color.Transparent, Color.White, Color.FromArgb(90, 60, 170), Color.Transparent, Color.White),
            _ => new(Color.FromArgb(32, 32, 32), Color.FromArgb(32, 32, 32), Color.FromArgb(32, 32, 32), Color.White,
                Color.FromArgb(43, 43, 43), Color.White, Color.FromArgb(65, 65, 65), Color.FromArgb(43, 43, 43), Color.White)
        };
        Text = T("Opsis Start", "Έναρξη Opsis") + " — " + style;
        AccessibleName = Text;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;
        Font = new Font(style == "XP" ? "Tahoma" : "Segoe UI", style == "XP" ? 8.5f : 9f);

        var screen = Screen.FromRectangle(anchor);
        var area = screen.WorkingArea;
        if (style == "8") Bounds = area;
        else
        {
            var size = style == "10" ? new Size(S(660), S(540)) : new Size(S(430), S(530));
            size = new Size(Math.Min(size.Width, area.Width), Math.Min(size.Height, area.Height));
            bool top = anchor.Top < area.Top + area.Height / 2;
            int x = Math.Clamp(anchor.Left, area.Left, area.Right - size.Width);
            int y = top ? area.Top : area.Bottom - size.Height;
            Bounds = new Rectangle(new Point(x, y), size);
        }
        if (style is "Vista" or "7") Opacity = SystemInformation.HighContrast ? 1 : 0.97;

        _list.Font = Font;
        _list.ItemHeight = S(style == "10" || style == "8" ? 36 : 30);
        _list.BackColor = _colors.List;
        _list.ForeColor = _colors.ListText;
        _list.AccessibleName = T("Applications", "Εφαρμογές");
        _list.DrawItem += DrawApp;
        _list.MouseClick += (_, e) => { int i = _list.IndexFromPoint(e.Location); if (i >= 0 && e.Button == MouseButtons.Left) Launch(_apps[i]); };
        _list.MouseMove += (_, e) => { int i = _list.IndexFromPoint(e.Location); if (i >= 0 && i != _list.SelectedIndex) _list.SelectedIndex = i; };
        _list.MouseUp += (_, e) => { int i = _list.IndexFromPoint(e.Location); if (i >= 0 && e.Button == MouseButtons.Right) PinMenu(_apps[i], _list, e.Location); };
        _search.PlaceholderText = T("Search programs", "Αναζήτηση προγραμμάτων");
        _search.AccessibleName = _search.PlaceholderText;
        _search.TextChanged += (_, _) => Filter();
        Controls.Add(_list);
        Controls.Add(_search);

        switch (style)
        {
            case "10": LayoutTen(); break;
            case "8": LayoutEight(); break;
            default: LayoutTwoColumns(); break;
        }

        KeyDown += OnKey;
        Deactivate += (_, _) => { if (!_closing && _ownedPopup is null) Close(); };
        FormClosing += (_, _) => _closing = true;
        Shown += (_, _) => Load();
    }

    // XP, Vista and 7: applications on the left, places on the right.
    private void LayoutTwoColumns()
    {
        int width = ClientSize.Width, height = ClientSize.Height;
        int top = _style == "XP" ? S(58) : S(10);
        int bottom = height - S(46);
        int left = _style == "XP" ? S(1) : S(10);
        int column = S(248);
        _list.Bounds = new Rectangle(left, top, column, bottom - top - (_style == "XP" ? S(30) : S(36)));
        _search.Bounds = new Rectangle(left + S(6), _list.Bottom + S(6), column - S(12), S(24));

        int x = left + column + S(10), y = top + S(8), w = width - x - S(10);
        if (_style != "XP")
        {
            var user = Link(Environment.UserName, () => Open(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), _colors.SideText);
            user.Font = new Font(Font.FontFamily, 11f, FontStyle.Bold);
            user.SetBounds(x, y, w, S(36)); y += S(44);
        }
        foreach (var (label, action) in Places())
        {
            var link = Link(label, action, _colors.SideText);
            if (_style == "XP") link.BackColor = _colors.Side;
            link.SetBounds(x, y, w, S(30)); y += S(33);
        }

        var shut = Link(T("Shut down", "Τερματισμός"), () => Power("Shut down"), _colors.BarText);
        var other = Link(_style == "XP" ? T("Log off", "Αποσύνδεση") : "▸", null, _colors.BarText);
        if (_style == "XP")
        {
            shut.BackColor = other.BackColor = _colors.Bar;
            shut.TextAlign = other.TextAlign = ContentAlignment.MiddleCenter;
            other.SetBounds(width - S(232), bottom + S(8), S(104), S(30));
            shut.SetBounds(width - S(122), bottom + S(8), S(112), S(30));
            other.Click += (_, _) => Power("Sign out");
        }
        else
        {
            shut.BackColor = other.BackColor = Color.FromArgb(_style == "Vista" ? 70 : 130, 255, 255, 255);
            shut.TextAlign = other.TextAlign = ContentAlignment.MiddleCenter;
            shut.SetBounds(width - S(154), bottom + S(6), S(112), S(30));
            other.SetBounds(width - S(40), bottom + S(6), S(30), S(30));
            other.AccessibleName = T("More power options", "Άλλες επιλογές τροφοδοσίας");
            other.Click += (_, _) => PowerMenu(other);
        }
    }

    // 10: a narrow rail, the alphabetical list and the tiles.
    private void LayoutTen()
    {
        int rail = S(48), column = S(264), height = ClientSize.Height;
        int y = height - S(48);
        foreach (var (glyph, name, action) in new (string, string, Action<Control>)[]
        {
            ("⏻", T("Power", "Τροφοδοσία"), c => PowerMenu(c)),
            ("⚙", T("Settings", "Ρυθμίσεις"), _ => Open("ms-settings:")),
            ("🗎", T("Documents", "Έγγραφα"), _ => Open(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))),
            ("👤", Environment.UserName, _ => Open(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))
        })
        {
            var button = Link(glyph, null, Color.White);
            button.Font = new Font("Segoe UI Symbol", 12f);
            button.TextAlign = ContentAlignment.MiddleCenter;
            button.AccessibleName = name;
            _tips.SetToolTip(button, name);
            button.BackColor = _colors.Bar;
            button.SetBounds(0, y, rail, S(48));
            button.Click += (_, _) => action(button);
            y -= S(48);
        }
        _search.Bounds = new Rectangle(rail + S(8), height - S(34), column - S(16), S(24));
        _list.Bounds = new Rectangle(rail, S(8), column, height - S(50));
        _tiles.Bounds = new Rectangle(rail + column + S(10), S(8), ClientSize.Width - rail - column - S(14), height - S(16));
        Controls.Add(_tiles);
    }

    // 8: the full screen of tiles.
    private void LayoutEight()
    {
        int width = ClientSize.Width, height = ClientSize.Height;
        var title = new Label { Text = T("Start", "Έναρξη"), ForeColor = Color.White, BackColor = Color.Transparent, AutoSize = true,
            Font = new Font("Segoe UI Light", 30f), Location = new Point(S(70), S(34)) };
        Controls.Add(title);
        _search.Bounds = new Rectangle(width - S(330), S(52), S(260), S(28));
        _tiles.Bounds = new Rectangle(S(70), S(130), width - S(140), height - S(210));
        _list.Bounds = _tiles.Bounds;
        _list.MultiColumn = true;
        _list.ColumnWidth = S(280);
        _list.Visible = false;
        Controls.Add(_tiles);
        var all = Link(T("All apps ↓", "Όλες οι εφαρμογές ↓"), null, Color.White);
        all.SetBounds(S(70), height - S(64), S(220), S(34));
        all.Click += (_, _) =>
        {
            _list.Visible = !_list.Visible; _tiles.Visible = !_list.Visible;
            all.Text = _list.Visible ? T("Tiles ↑", "Πλακίδια ↑") : T("All apps ↓", "Όλες οι εφαρμογές ↓");
        };
        var power = Link("⏻  " + Environment.UserName, null, Color.White);
        power.SetBounds(width - S(290), height - S(64), S(220), S(34));
        power.TextAlign = ContentAlignment.MiddleRight;
        power.Click += (_, _) => PowerMenu(power);
    }

    private IEnumerable<(string, Action)> Places()
    {
        string Folder(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        yield return (T("Documents", "Έγγραφα"), () => Open(Folder(Environment.SpecialFolder.MyDocuments)));
        yield return (T("Pictures", "Εικόνες"), () => Open(Folder(Environment.SpecialFolder.MyPictures)));
        yield return (T("Music", "Μουσική"), () => Open(Folder(Environment.SpecialFolder.MyMusic)));
        if (_style == "7") yield return (T("Downloads", "Λήψεις"), () => Open(Path.Combine(Folder(Environment.SpecialFolder.UserProfile), "Downloads")));
        yield return (_style == "XP" ? T("My Computer", "Ο Υπολογιστής μου") : T("Computer", "Υπολογιστής"),
            () => Open("explorer.exe", "shell:MyComputerFolder"));
        yield return (T("Control Panel", "Πίνακας Ελέγχου"), () => Open("control.exe"));
        yield return (T("Settings", "Ρυθμίσεις"), () => Open("ms-settings:"));
        if (_style == "XP") yield return (T("Run…", "Εκτέλεση…"), RunDialog);
        yield return (T("Opsis settings", "Ρυθμίσεις Opsis"), () => TrayApplicationContext.OpenPage?.Invoke("Settings"));
    }

    private Button Link(string text, Action? action, Color color)
    {
        var button = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, ForeColor = color, BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, AccessibleName = text, UseMnemonic = false
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(90, _colors.Accent);
        if (action is not null) button.Click += (_, _) => { Close(); action(); };
        Controls.Add(button);
        return button;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var all = ClientRectangle;
        if (all.Width < 1 || all.Height < 1) return;
        using (var back = new LinearGradientBrush(all, _colors.Back, _colors.Back2, LinearGradientMode.Vertical))
            e.Graphics.FillRectangle(back, all);
        if (_style == "XP")
        {
            using var header = new LinearGradientBrush(new Rectangle(0, 0, all.Width, S(58)), Color.FromArgb(61, 138, 235),
                Color.FromArgb(24, 82, 196), LinearGradientMode.Vertical);
            e.Graphics.FillRectangle(header, 0, 0, all.Width, S(57));
            using var name = new Font("Tahoma", 12f, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, Environment.UserName, name, new Rectangle(S(12), 0, all.Width - S(20), S(57)), Color.White,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            using var orange = new SolidBrush(Color.FromArgb(242, 150, 46));
            e.Graphics.FillRectangle(orange, 0, S(56), all.Width, S(2));
            using var side = new SolidBrush(_colors.Side);
            e.Graphics.FillRectangle(side, S(249), S(58), all.Width - S(249), all.Height - S(104));
            using var bar = new SolidBrush(_colors.Bar);
            e.Graphics.FillRectangle(bar, 0, all.Height - S(46), all.Width, S(46));
        }
        else if (_style is "Vista" or "7")
        {
            // The glass sheen along the top.
            var sheen = new Rectangle(0, 0, all.Width, Math.Max(1, all.Height / 4));
            using var light = new LinearGradientBrush(sheen, Color.FromArgb(_style == "Vista" ? 70 : 120, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical);
            e.Graphics.FillRectangle(light, sheen);
        }
        else if (_style == "10")
        {
            using var rail = new SolidBrush(_colors.Bar);
            e.Graphics.FillRectangle(rail, 0, 0, S(48), all.Height);
        }
    }

    private void DrawApp(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _apps.Length) return;
        var app = _apps[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(selected ? _colors.Accent : _colors.List)) e.Graphics.FillRectangle(back, e.Bounds);
        int size = _style is "XP" or "Vista" or "7" ? S(24) : S(22);
        var icon = app.Icon32 != IntPtr.Zero ? app.Icon32 : app.Icon16;
        if (icon != IntPtr.Zero)
        {
            var dc = e.Graphics.GetHdc();
            try { DrawIconEx(dc, e.Bounds.Left + S(6), e.Bounds.Top + (e.Bounds.Height - size) / 2, icon, size, size, 0, IntPtr.Zero, 3); }
            finally { e.Graphics.ReleaseHdc(dc); }
        }
        var text = selected && _style == "XP" ? Color.White : _colors.ListText;
        TextRenderer.DrawText(e.Graphics, app.Name, _list.Font,
            new Rectangle(e.Bounds.Left + S(12) + size, e.Bounds.Top, e.Bounds.Width - S(16) - size, e.Bounds.Height), text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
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
            .Where(a => words.All(w => SearchLanguage.Score(a.Name, w) >= 0));
        // 10 and 8 list alphabetically (the pinned ones are the tiles); the older menus put pinned first.
        apps = _style is "10" or "8"
            ? apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            : apps.OrderBy(a => a.PinRank).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase);
        _apps = apps.ToArray();
        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Items.AddRange(_apps.Select(a => (object)a.Name).ToArray());
        if (_apps.Length > 0 && words.Length > 0) _list.SelectedIndex = 0;
        _list.EndUpdate();
        if (_style == "8" && words.Length > 0 && !_list.Visible) { _list.Visible = true; _tiles.Visible = false; }
        if (_style is "10" or "8") FillTiles(pins);
    }

    private void FillTiles(Dictionary<string, int> pins)
    {
        if (_tiles.Tag is string shown && shown == string.Join("|", pins.Keys) + _cache!.Length) return;
        _tiles.Tag = string.Join("|", pins.Keys) + _cache!.Length;
        foreach (Control old in _tiles.Controls.Cast<Control>().ToArray()) { (old as Button)?.Image?.Dispose(); old.Dispose(); }
        // Pinned programs first; a new user gets the first programs by name.
        var chosen = _cache.OrderBy(a => pins.TryGetValue(a.Target, out int rank) ? rank : int.MaxValue)
            .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).Take(_style == "8" ? 32 : 12);
        var tints = new[] { Color.FromArgb(0, 120, 212), Color.FromArgb(0, 138, 90), Color.FromArgb(200, 80, 20), Color.FromArgb(122, 62, 180) };
        int index = 0;
        foreach (var app in chosen)
        {
            var tile = new Button
            {
                Size = new Size(S(_style == "8" ? 150 : 100), S(_style == "8" ? 140 : 100)), Margin = new Padding(S(3)),
                FlatStyle = FlatStyle.Flat, ForeColor = Color.White, Text = app.Name, TextAlign = ContentAlignment.BottomLeft,
                ImageAlign = ContentAlignment.MiddleCenter, AutoEllipsis = true, AccessibleName = app.Name, UseMnemonic = false,
                BackColor = _style == "8" ? tints[index++ % tints.Length] : Color.FromArgb(0, 99, 177)
            };
            tile.FlatAppearance.BorderSize = 0;
            var handle = app.Icon32 != IntPtr.Zero ? app.Icon32 : app.Icon16;
            if (handle != IntPtr.Zero)
                using (var icon = System.Drawing.Icon.FromHandle(handle)) tile.Image = icon.ToBitmap();
            tile.Click += (_, _) => Launch(app);
            tile.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) PinMenu(app, tile, e.Location); };
            _tiles.Controls.Add(tile);
        }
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
        bool pinned = app.PinRank != int.MaxValue || Pins().ContainsKey(app.Target);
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
        switch (e.KeyCode)
        {
            case Keys.Escape: Close(); break;
            case Keys.Down when _search.Focused && _apps.Length > 0: _list.SelectedIndex = Math.Min(_apps.Length - 1, _list.SelectedIndex + 1); break;
            case Keys.Up when _search.Focused && _apps.Length > 0: _list.SelectedIndex = Math.Max(0, _list.SelectedIndex - 1); break;
            case Keys.Enter when (_search.Focused || _list.Focused) && _list.SelectedIndex >= 0: Launch(_apps[_list.SelectedIndex]); break;
            default: return;
        }
        e.SuppressKeyPress = true;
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
