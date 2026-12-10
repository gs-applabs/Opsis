using System.Diagnostics;
using System.Drawing.Drawing2D;
using MotionDesk.Services;
using MotionDesk.Widgets;

namespace MotionDesk.UI;

// The welcome guide shared by the GS App Labs applications: it covers the content of the main window (theme background at
// 0.93), is modeless, has five pages, and on closing shrinks into the logo of the window. Clicking outside the card does nothing.
internal sealed class WelcomeGuide : Form
{
    internal const int PageCount = 5, ShrinkMs = 400, FadeMs = 160;
    private const double CoverOpacity = 0.93;

    private readonly MainWindow _main;
    private readonly bool _animate = SystemInformation.UIEffectsEnabled && AppSettings.Peek().EnableAnimations;
    private readonly System.Windows.Forms.Timer _pulse = new() { Interval = 40 };
    private readonly System.Windows.Forms.Timer _closing = new() { Interval = 15 };
    private readonly Stopwatch _clock = Stopwatch.StartNew(), _closeClock = new();
    private readonly Panel _card = new() { Name = "welcome-card" };
    private readonly BufferedPanel _logo = new() { Name = "welcome-logo", TabStop = false };
    private readonly Panel _dots = new() { TabStop = false };
    private readonly BufferedPanel _bullets = new() { Name = "welcome-bullets", TabStop = false };
    private string[] _items = [];
    private readonly Label _name = Caption(), _version = Caption(), _welcome = Caption(), _title = Caption(), _body = Caption();
    private readonly CheckBox _dontShow = new() { Checked = true, AutoSize = true };
    private readonly Opsis.UI.FlatButton _back = new(), _next = new(), _skip = new(), _family = new(), _dark = new(), _light = new();
    private readonly ComboBox _language = new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
    private readonly Label _languageLabel = Caption(), _themeLabel = Caption();
    private bool _finished, _filling;
    private Rectangle _shrinkFrom;
    private Bitmap? _shrinkImage;

    // The logo repaints 25 times a second for its pulse: drawn off screen first, or the cleared background flickers through.
    private sealed class BufferedPanel : Panel
    {
        internal BufferedPanel() => SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    internal int Page { get; private set; }
    internal bool OpenFamilyAfterClose { get; private set; }

    private static Label Caption() => new() { TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false };

    internal WelcomeGuide(MainWindow main)
    {
        _main = main;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        KeyPreview = true;
        DoubleBuffered = true;
        Opacity = CoverOpacity;

        foreach (var button in new[] { _back, _next, _skip, _family, _dark, _light }) button.AutoSize = false;
        _card.Controls.AddRange([_logo, _name, _version, _welcome, _title, _body, _bullets, _languageLabel, _language, _themeLabel, _dark, _light, _family, _dots, _dontShow, _skip, _back, _next]);
        _card.Paint += PaintCard;
        _logo.Paint += PaintLogo;
        _dots.Paint += PaintDots;
        _bullets.Paint += PaintBullets;
        Controls.Add(_card);

        _back.Click += (_, _) => GoTo(Page - 1);
        _next.Click += (_, _) => { if (Page == PageCount - 1) Finish(); else GoTo(Page + 1); };
        _skip.Click += (_, _) => Finish();
        _family.Click += (_, _) => { OpenFamilyAfterClose = true; Finish(); };
        _dark.Click += (_, _) => _main.SetThemeFromGuide(dark: true);
        _light.Click += (_, _) => _main.SetThemeFromGuide(dark: false);
        _language.SelectedIndexChanged += (_, _) =>
        {
            if (_filling || _language.SelectedIndex < 0) return;
            LocalizationManager.SetLanguage(_language.SelectedIndex == 0 ? "Follow" : LocalizationManager.Supported[_language.SelectedIndex - 1].Code);
        };
        _pulse.Tick += (_, _) => _logo.Invalidate();
        _closing.Tick += (_, _) => StepClose();
        LocalizationManager.Changed += ApplyTexts;
        ThemeManager.Changed += ApplyColors;
        ThemeManager.Repainted += ApplyColors;
        _main.LocationChanged += OnMainChanged;
        _main.SizeChanged += OnMainChanged;
        _main.FormClosed += OnMainClosed;
        _main.VisibleChanged += OnMainVisibility;

        ApplyColors();
        ApplyTexts();
        FitToMain();
        if (_animate) _pulse.Start();
    }

    private float Scaled => _main.DeviceDpi / 96f;
    private int Px(int logical) => (int)Math.Round(logical * Scaled);

    internal void GoTo(int page)
    {
        Page = Math.Clamp(page, 0, PageCount - 1);
        ApplyTexts();
        Arrange();
        _next.Focus();
    }

    private void ApplyColors()
    {
        if (IsDisposed) return;
        var colors = _main.GuidePalette;
        BackColor = UiTheme.PageBackground;
        _card.BackColor = UiTheme.Surface;
        foreach (var label in new[] { _name, _title }) label.ForeColor = colors.Text;
        foreach (var label in new[] { _version, _body, _languageLabel, _themeLabel }) label.ForeColor = colors.Secondary;
        _welcome.ForeColor = colors.Accent;
        _dontShow.ForeColor = colors.Text;
        _language.BackColor = UiTheme.Surface;
        MainWindow.StyleStudioInputs(_language);   // the same themed drop-down as the rest of the app
        _language.ForeColor = colors.Text;
        _dark.Primary = ThemeManager.Current.IsDark;
        _light.Primary = !ThemeManager.Current.IsDark;
        _next.Primary = true;
        Invalidate(true);
    }

    private void ApplyTexts()
    {
        if (IsDisposed) return;
        string T(string key) => LocalizationManager.T(key);
        bool rtl = LocalizationManager.CurrentLanguage == "ar";
        RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No;
        Text = T("Tray.Welcome");
        _name.Text = "Opsis";
        _version.Text = AppVersion.Label;
        _welcome.Text = T("Guide.Welcome");
        _title.Text = T($"Guide.Page{Page + 1}.Title");
        _body.Text = T($"Guide.Page{Page + 1}.Body");
        _items = T($"Guide.Page{Page + 1}.Bullets").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        _bullets.AccessibleName = string.Join(". ", _items);
        _back.Text = T("Guide.Back");
        _next.Text = T(Page == PageCount - 1 ? "Guide.Finish" : "Guide.Next");
        _skip.Text = T("Guide.Skip");
        _dontShow.Text = T("Guide.DontShow");
        _languageLabel.Text = T("Guide.Language");
        _themeLabel.Text = T("Guide.Theme");
        _dark.Text = T("Guide.Dark");
        _light.Text = T("Guide.Light");
        _family.Text = T("Guide.Family");

        _filling = true;
        _language.Items.Clear();
        _language.Items.Add(T("Settings.LanguageFollow"));
        foreach (var (_, _, native) in LocalizationManager.Supported) _language.Items.Add(native);
        string current = AppSettings.Peek().Language;
        _language.SelectedIndex = Math.Max(0, Array.FindIndex(LocalizationManager.Supported.ToArray(), s => s.Code == current) + 1);
        _filling = false;
        Arrange();
    }

    private void FitToMain()
    {
        Bounds = _main.RectangleToScreen(_main.ClientRectangle);
        Arrange();
    }

    private void Arrange()
    {
        if (IsDisposed || _shrinkImage != null) return;
        bool last = Page == PageCount - 1;
        int width = Math.Clamp((int)(ClientSize.Width * 0.6), Px(320), Px(660));
        width = Math.Min(width, Math.Max(1, ClientSize.Width - Px(16)));
        int inner = width - Px(48), x = Px(24), y = Px(20);

        Font Face(int size, FontStyle style = FontStyle.Regular) => new("Segoe UI", size * Scaled, style, GraphicsUnit.Pixel);
        void Style(Control control, int size, FontStyle style = FontStyle.Regular)
        {
            if (Math.Abs(control.Font.Size - size * Scaled) > 0.1f || control.Font.Style != style || control.Font.Unit != GraphicsUnit.Pixel)
                control.Font = Face(size, style);
        }
        void Place(Control control, int height, int gap = 4)
        {
            control.SetBounds(x, y, inner, height);
            y += height + Px(gap);
        }
        int TextHeight(Label label) => TextRenderer.MeasureText(label.Text, label.Font, new Size(inner, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Px(4);

        Style(_name, 26, FontStyle.Bold); Style(_version, 13); Style(_welcome, 12, FontStyle.Bold);
        Style(_title, 20, FontStyle.Bold); Style(_body, 14);
        foreach (var control in new Control[] { _languageLabel, _themeLabel, _language, _dontShow, _back, _next, _skip, _family, _dark, _light }) Style(control, 13);

        bool rtl = RightToLeft == RightToLeft.Yes;
        // header as in the GearWin guide: the logo tile with name, version and welcome beside it
        int logo = Px(84), gap = Px(14);
        foreach (var label in new[] { _name, _version, _welcome }) label.TextAlign = ContentAlignment.MiddleLeft;
        Size Line(Label label) => TextRenderer.MeasureText(label.Text, label.Font, Size.Empty, TextFormatFlags.NoPrefix);
        int column = Math.Min(inner - logo - gap, new[] { _name, _version, _welcome }.Max(l => Line(l).Width) + Px(10));
        int start = x + (inner - logo - gap - column) / 2;
        _logo.SetBounds(rtl ? start + column + gap : start, y, logo, logo);
        int textX = rtl ? start : start + logo + gap, textY = y + Math.Max(0, (logo - Line(_name).Height - Line(_version).Height - Line(_welcome).Height) / 2);
        foreach (var label in new[] { _name, _version, _welcome })
        {
            label.SetBounds(textX, textY, column, Line(label).Height);
            textY = label.Bottom;
        }
        y += logo + Px(14);

        int contentTop = y;
        Place(_title, TextHeight(_title), 6);
        Place(_body, TextHeight(_body), 12);
        int list = _items.Sum(item => BulletHeight(item, inner) + Px(7));
        Place(_bullets, list, 8);
        _bullets.Invalidate();

        foreach (var control in new Control[] { _languageLabel, _language, _themeLabel, _dark, _light, _family }) control.Visible = last;
        if (last)
        {
            int half = (inner - Px(12)) / 2;
            _languageLabel.SetBounds(x, y, half, Px(20));
            _themeLabel.SetBounds(x + half + Px(12), y, half, Px(20));
            y += Px(22);
            _language.SetBounds(x, y + Px(3), half, Px(28));
            int theme = (half - Px(8)) / 2;
            _dark.SetBounds(x + half + Px(12), y, theme, Px(32));
            _light.SetBounds(_dark.Right + Px(8), y, theme, Px(32));
            y += Px(40);
            _family.SetBounds(x + inner / 6, y, inner * 2 / 3, Px(34));
            y += Px(42);
        }
        // the first four pages share one height, so the buttons do not jump while paging
        y = Math.Max(y, contentTop + Px(230));

        _dots.SetBounds(x, y, inner, Px(16));
        y += Px(28);
        int button = Math.Max(Px(96), inner / 5);
        _dontShow.Location = new Point(rtl ? x + inner - _dontShow.PreferredSize.Width : x, y);
        int row = y + Math.Max(Px(24), _dontShow.PreferredSize.Height) + Px(6);
        _skip.SetBounds(rtl ? x + inner - button : x, row, button, Px(28));
        _skip.Visible = !last;
        int middle = y + (row + Px(28) - y - Px(36)) / 2;
        _next.SetBounds(rtl ? x : x + inner - button, middle, button, Px(36));
        _back.SetBounds(rtl ? x + button + Px(8) : x + inner - 2 * button - Px(8), middle, button, Px(36));
        _back.Visible = Page > 0;
        y = row + Px(28) + Px(18);

        _card.SetBounds(Math.Max(0, (ClientSize.Width - width) / 2), Math.Max(0, (ClientSize.Height - y) / 2), width, Math.Min(y, ClientSize.Height));
        _card.AutoScroll = y > ClientSize.Height;
        _card.Invalidate(true);
        _dots.Invalidate();
    }

    private void PaintCard(object? sender, PaintEventArgs e)
    {
        using var pen = new Pen(_main.GuidePalette.Accent, Math.Max(1, Px(1)));
        e.Graphics.DrawRectangle(pen, 0, 0, _card.ClientSize.Width - 1, _card.ClientSize.Height - 1);
    }

    // 76x76 tile (corner 18) with the window logo, breathing 1 -> 1.07 over 1.6 s.
    private void PaintLogo(object? sender, PaintEventArgs e)
    {
        float pulse = _animate ? 1f + 0.07f * (1f - MathF.Cos((float)(_clock.ElapsedMilliseconds % 1600) / 1600f * MathF.Tau)) / 2f : 1f;
        float side = Px(76) * pulse, left = (_logo.Width - side) / 2, radius = Px(18) * 2 * pulse;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = new GraphicsPath();
        path.AddArc(left, left, radius, radius, 180, 90);
        path.AddArc(left + side - radius, left, radius, radius, 270, 90);
        path.AddArc(left + side - radius, left + side - radius, radius, radius, 0, 90);
        path.AddArc(left, left + side - radius, radius, radius, 90, 90);
        path.CloseFigure();
        using var accent = new SolidBrush(_main.GuidePalette.Accent);
        e.Graphics.FillPath(accent, path);
        int icon = (int)(side * 0.7f);
        _main.DrawWindowLogo(e.Graphics, new Rectangle((_logo.Width - icon) / 2, (_logo.Height - icon) / 2, icon, icon));
    }

    private TextFormatFlags BulletFlags => TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix |
        (RightToLeft == RightToLeft.Yes ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left);

    private int BulletHeight(string item, int width) =>
        TextRenderer.MeasureText(item, _body.Font, new Size(Math.Max(1, width - Px(22)), int.MaxValue), BulletFlags).Height;

    // One accent dot per line; wrapped text stays aligned under its first word.
    private void PaintBullets(object? sender, PaintEventArgs e)
    {
        var colors = _main.GuidePalette;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var accent = new SolidBrush(colors.Accent);
        bool rtl = RightToLeft == RightToLeft.Yes;
        int widest = _items.Length == 0 ? 0 : _items.Max(item => TextRenderer.MeasureText(item, _body.Font, Size.Empty, TextFormatFlags.NoPrefix).Width);
        int block = Math.Min(_bullets.Width, widest + Px(30)), left = (_bullets.Width - block) / 2, top = 0;
        foreach (var item in _items)
        {
            int height = BulletHeight(item, block), line = TextRenderer.MeasureText("Ag", _body.Font).Height;
            e.Graphics.FillEllipse(accent, rtl ? left + block - Px(10) : left + Px(3), top + (line - Px(6)) / 2, Px(6), Px(6));
            TextRenderer.DrawText(e.Graphics, item, _body.Font, new Rectangle(rtl ? left : left + Px(22), top, block - Px(22), height), colors.Text, _bullets.BackColor, BulletFlags);
            top += height + Px(7);
        }
    }

    private void PaintDots(object? sender, PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var colors = _main.GuidePalette;
        int dot = Px(9), gap = Px(8), left = (_dots.Width - (PageCount * dot + (PageCount - 1) * gap)) / 2;
        for (int i = 0; i < PageCount; i++)
        {
            int at = RightToLeft == RightToLeft.Yes ? PageCount - 1 - i : i;
            using var brush = new SolidBrush(i == Page ? colors.Accent : colors.Border);
            e.Graphics.FillEllipse(brush, left + at * (dot + gap), (_dots.Height - dot) / 2, dot, dot);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Finish(); return true; }
        if (keyData is Keys.Left or Keys.Right && !_language.Focused)
        {
            bool forward = (keyData == Keys.Right) != (RightToLeft == RightToLeft.Yes);
            GoTo(Page + (forward ? 1 : -1));
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // Records the choice, then leaves: the card shrinks into the window logo (a short fade when animations are off).
    internal void Finish()
    {
        if (_finished) return;
        _finished = true;
        var settings = AppSettings.Load();
        settings.WelcomeGuideShownFor = _dontShow.Checked ? VersionKey : "";
        settings.Save();
        _pulse.Stop();
        if (_animate && _card.Width > 1 && _card.Height > 1)
        {
            _shrinkImage = new Bitmap(_card.Width, _card.Height);
            _card.DrawToBitmap(_shrinkImage, new Rectangle(Point.Empty, _card.Size));
            _shrinkFrom = _card.Bounds;
            _card.Visible = false;
            TransparencyKey = Color.Empty;
            Opacity = CoverOpacity;
        }
        _closeClock.Restart();
        _closing.Start();
    }

    private void StepClose()
    {
        float t = Math.Min(1f, _closeClock.ElapsedMilliseconds / (float)(_animate ? ShrinkMs : FadeMs));
        Opacity = CoverOpacity * (1 - (_animate ? t * t : t));
        if (_animate) Invalidate();
        if (t >= 1f) { _closing.Stop(); Close(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_shrinkImage == null) return;
        float t = Math.Min(1f, _closeClock.ElapsedMilliseconds / (float)ShrinkMs);
        float eased = t < 0.5f ? 2 * t * t : 1 - MathF.Pow(-2 * t + 2, 2) / 2;
        var to = RectangleToClient(_main.WindowLogoOnScreen());
        var now = new RectangleF(_shrinkFrom.X + (to.X - _shrinkFrom.X) * eased, _shrinkFrom.Y + (to.Y - _shrinkFrom.Y) * eased,
            _shrinkFrom.Width + (to.Width - _shrinkFrom.Width) * eased, _shrinkFrom.Height + (to.Height - _shrinkFrom.Height) * eased);
        e.Graphics.DrawImage(_shrinkImage, now);
    }

    internal static string VersionKey => $"{AppVersion.Number.Major}.{AppVersion.Number.Minor}";

    private void OnMainChanged(object? sender, EventArgs e)
    {
        if (_main.WindowState != FormWindowState.Minimized) FitToMain();
    }

    private void OnMainClosed(object? sender, FormClosedEventArgs e) => Close();

    // Sent to the tray while the guide is open: it leaves with the window and comes back at the next normal start.
    private void OnMainVisibility(object? sender, EventArgs e) { if (!_main.Visible) Close(); }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pulse.Dispose();
            _closing.Dispose();
            _shrinkImage?.Dispose();
            LocalizationManager.Changed -= ApplyTexts;
            ThemeManager.Changed -= ApplyColors;
            ThemeManager.Repainted -= ApplyColors;
            _main.LocationChanged -= OnMainChanged;
            _main.SizeChanged -= OnMainChanged;
            _main.FormClosed -= OnMainClosed;
            _main.VisibleChanged -= OnMainVisibility;
        }
        base.Dispose(disposing);
    }
}
