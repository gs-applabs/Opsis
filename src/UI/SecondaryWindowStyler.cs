using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MotionDesk.UI;

/// <summary>
/// 2.8.0.2510: every secondary window of Opsis (settings dialogs, the zone editor, mapping / mask / weather editors, the dialogs of the containers, prompts...) follows the design of the main
/// window: the colours of the active window skin (the same tokens the shared Opsis.UI controls use), a dark / skin-coloured title bar, the Opsis icon, flat Opsis-style standard controls and dark
/// scroll bars. It is done in ONE place: a message filter styles a top-level window the moment before its first paint, so no dialog needs its own code and none flashes in system colours.
/// Borderless windows (containers, widgets, wallpaper, overlays, the dock) and windows that already draw their own chrome (<see cref="OpsisWindow"/>, the main window) are left alone.
/// </summary>
internal sealed class SecondaryWindowStyler : IMessageFilter
{
    private const int WM_PAINT = 0x000F, WM_NCPAINT = 0x0085;
    private static SecondaryWindowStyler? _instance;
    private static readonly ConditionalWeakTable<Control, object> Done = new();
    private sealed class OwnedColors
    {
        public bool Back, Fore;
        public Color? LastBack, LastFore;
    }
    private static readonly ConditionalWeakTable<Control, OwnedColors> Colors = new();
    private static bool _restyleQueued;

    private static bool DefaultBack(Color c) => c == SystemColors.Control || c == SystemColors.Window ||
        c == SystemColors.ControlLight || c == SystemColors.ButtonFace || c == Color.Empty;
    private static bool DefaultFore(Color c) => c == SystemColors.ControlText || c == SystemColors.WindowText;

    private static void CaptureColors(Control c)
    {
        if (c.GetType().Namespace == "Opsis.UI") return;
        Colors.GetValue(c, x => new OwnedColors { Back = DefaultBack(x.BackColor), Fore = DefaultFore(x.ForeColor) });
        foreach (Control child in c.Controls) CaptureColors(child);
    }

    private static void ApplyBack(Control c, OwnedColors state, Color next)
    {
        if (!state.Back) return;
        if (state.LastBack is Color last && c.BackColor.ToArgb() != last.ToArgb())
        { state.Back = false; return; }
        c.BackColor = next;
        state.LastBack = c.BackColor;
    }

    private static void ApplyFore(Control c, OwnedColors state, Color next)
    {
        if (!state.Fore) return;
        if (state.LastFore is Color last && c.ForeColor.ToArgb() != last.ToArgb())
        { state.Fore = false; return; }
        c.ForeColor = next;
        state.LastFore = c.ForeColor;
    }

    /// <summary>Installs the filter once for the UI thread.</summary>
    public static void Install()
    {
        if (_instance != null) return;
        _instance = new SecondaryWindowStyler();
        Application.AddMessageFilter(_instance);
        // the skin / theme changed: windows that are open now follow it too
        ThemeManager.Changed += QueueRestyle;
        // Full changes only: continuous intensity previews retain their lightweight path.
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg is WM_PAINT or WM_NCPAINT && Control.FromHandle(m.HWnd) is Form f && ShouldStyle(f) && !Done.TryGetValue(f, out _))
            Style(f);
        return false;
    }

    private static void QueueRestyle()
    {
        if (_restyleQueued) return;
        var anchor = Application.OpenForms.Cast<Form>().FirstOrDefault(f => ShouldStyle(f) && f.IsHandleCreated);
        if (anchor == null) return;
        _restyleQueued = true;
        void Cancel(object? sender, EventArgs e)
        {
            anchor.HandleDestroyed -= Cancel;
            _restyleQueued = false;
        }
        anchor.HandleDestroyed += Cancel;
        try
        {
            anchor.BeginInvoke(new Action(() =>
            {
                anchor.HandleDestroyed -= Cancel;
                _restyleQueued = false;
                RestyleOpen();
            }));
        }
        catch (InvalidOperationException) { Cancel(anchor, EventArgs.Empty); }
    }

    private static void RestyleOpen()
    {
        foreach (Form f in Application.OpenForms.Cast<Form>().ToList())
            if (ShouldStyle(f)) Style(f);
    }

    /// <summary>Pure rule (tested): which windows are secondary windows of the application.</summary>
    internal static bool ShouldStyle(Form f) =>
        f is not MainWindow and not OpsisWindow && f.TopLevel && !f.IsDisposed && f.FormBorderStyle != FormBorderStyle.None && !"opsis-skip".Equals(f.Tag);

    internal static void Style(Form f)
    {
        Done.AddOrUpdate(f, new object());
        var t = new OpsisUiTokens();
        try
        {
            CaptureColors(f);
            if (ReferenceEquals(f.Icon, SystemIcons.Application) || f.ShowIcon) { try { f.Icon = AppWindowIcon.Value; } catch (Exception) { } }
            Recolor(f, t);
            // Recolor installs the single named ControlAdded handler for each node.
            TitleBar(f, t);
            f.Invalidate(true);
        }
        catch (Exception ex) { Services.RotatingLogger.Write("Secondary window style failed: " + ex.GetType().Name + ": " + ex.Message); }
    }

    // Preserve authored colours and explicit later changes. Only colours owned
    // by this adapter follow the next palette; shared Opsis.UI controls are untouched.
    private static void Recolor(Control c, OpsisUiTokens t)
    {
        if (c.GetType().Namespace == "Opsis.UI") return;                 // the shared controls draw from the tokens themselves
        var state = Colors.GetValue(c, x => new OwnedColors { Back = DefaultBack(x.BackColor), Fore = DefaultFore(x.ForeColor) });
        switch (c)
        {
            case Button b:
                // An authored swatch, image action or derived control owns its own
                // border and interaction feedback; do not silently replace those.
                bool standard = b.GetType() == typeof(Button) && state.Back && state.Fore &&
                    b.Image == null && b.ImageList == null;
                if (standard && !SystemInformation.HighContrast)
                {
                    b.FlatStyle = FlatStyle.Flat; b.UseVisualStyleBackColor = false;
                    b.FlatAppearance.BorderSize = Math.Max(1, b.FlatAppearance.BorderSize);
                    b.FlatAppearance.BorderColor = t.Border;
                    b.FlatAppearance.MouseOverBackColor = t.SurfaceHover;
                    b.FlatAppearance.MouseDownBackColor = t.SurfaceHover;
                }
                if (standard)
                {
                    ApplyBack(b, state, SystemInformation.HighContrast ? SystemColors.Control : t.Surface);
                    ApplyFore(b, state, SystemInformation.HighContrast ? SystemColors.ControlText :
                        Services.TextContrast.Readable(t.Text, b.BackColor));
                }
                // Reuse the main action painter on ordinary text actions only.
                // Keep native semantics, custom swatches, image buttons and authored colours.
                b.Paint -= PaintStandardAction;
                if (standard && !string.IsNullOrWhiteSpace(b.Text))
                    b.Paint += PaintStandardAction;
                break;
            case ComboBox cb:
                if (state.Back && state.Fore && cb.GetType() == typeof(ComboBox))
                {
                    if (!SystemInformation.HighContrast) cb.FlatStyle = FlatStyle.Flat;
                    ApplyBack(cb, state, SystemInformation.HighContrast ? SystemColors.Window : t.Surface);
                    ApplyFore(cb, state, SystemInformation.HighContrast ? SystemColors.WindowText :
                        Services.TextContrast.Readable(t.Text, cb.BackColor));
                }
                if (state.Back && state.Fore && cb.GetType() == typeof(ComboBox) &&
                    cb.DropDownStyle == ComboBoxStyle.DropDownList && cb.DrawMode == DrawMode.Normal)
                {
                    // the native selection box and list ignore BackColor: owner-draw them in the token colours
                    cb.DrawMode = DrawMode.OwnerDrawFixed;
                    cb.DrawItem += (s, e) =>
                    {
                        var box = (ComboBox)s!; var tk = new OpsisUiTokens();
                        bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
                        bool disabled = !box.Enabled || (e.State & DrawItemState.Disabled) != 0;
                        Color background = sel ? tk.SurfaceHover : box.BackColor;
                        Color foreground = Services.TextContrast.Readable(disabled ? tk.TextMuted : box.ForeColor, background);
                        if (SystemInformation.HighContrast)
                        {
                            background = sel ? SystemColors.Highlight : SystemColors.Window;
                            foreground = disabled ? SystemColors.GrayText : sel ? SystemColors.HighlightText : SystemColors.WindowText;
                        }
                        using (var bg = new SolidBrush(background)) e.Graphics.FillRectangle(bg, e.Bounds);
                        if (e.Index >= 0 && e.Index < box.Items.Count)
                            TextRenderer.DrawText(e.Graphics, box.GetItemText(box.Items[e.Index]), box.Font, new Rectangle(e.Bounds.X + 2, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 2), e.Bounds.Height), foreground, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                        if ((e.State & DrawItemState.Focus) != 0 && (e.State & DrawItemState.NoFocusRect) == 0)
                            ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, foreground, background);
                    };
                }
                break;
            case TabControl tabs:
                MainWindow.StyleStudioTabs(tabs);
                ApplyBack(tabs, state, t.Background);
                ApplyFore(tabs, state, t.Text);
                break;
            case TabPage page:
                page.UseVisualStyleBackColor = false;
                ApplyBack(page, state, t.Background);
                ApplyFore(page, state, t.Text);
                break;
            case TextBoxBase or ListBox or ListView or TreeView or NumericUpDown or DataGridView:
                ApplyBack(c, state, t.Surface); ApplyFore(c, state, Services.TextContrast.Readable(t.Text, c.BackColor));
                if (c is TextBoxBase or ListBox) { try { ((dynamic)c).BorderStyle = BorderStyle.FixedSingle; } catch (Exception) { } }
                GlassBlur.ApplyScrollbarTheme(c, t.IsDark);
                break;
            case CheckBox or RadioButton:
                ApplyBack(c, state, Color.Transparent);
                ApplyFore(c, state, Services.TextContrast.Readable(t.Text, c.Parent?.BackColor ?? t.Background)); break;
            default:
                if (c is not PictureBox) ApplyBack(c, state, t.Background);
                ApplyFore(c, state, Services.TextContrast.Readable(t.Text, c.BackColor.A == 0 ? c.Parent?.BackColor ?? t.Background : c.BackColor));
                if (c is ScrollableControl { AutoScroll: true }) GlassBlur.ApplyScrollbarTheme(c, t.IsDark);
                break;
        }
        foreach (Control child in c.Controls) Recolor(child, t);
        c.ControlAdded -= OnChildAdded; c.ControlAdded += OnChildAdded;
    }

    private static void PaintStandardAction(object? sender, PaintEventArgs e)
    {
        if (sender is not Button b || b.IsDisposed || SystemInformation.HighContrast ||
            b.Width < 30 || b.Height < 20 || !Colors.TryGetValue(b, out var state) ||
            !state.Back || !state.Fore || b.Image != null || b.ImageList != null ||
            state.LastBack?.ToArgb() != b.BackColor.ToArgb() || state.LastFore?.ToArgb() != b.ForeColor.ToArgb())
            return;
        var t = new OpsisUiTokens();
        var parent = b.Parent?.BackColor ?? t.Background;
        using (var bg = new SolidBrush(parent.A == 255 ? parent : t.Background))
            e.Graphics.FillRectangle(bg,b.ClientRectangle);
        bool hot = b.Enabled && b.ClientRectangle.Contains(b.PointToClient(Cursor.Position));
        var fill = hot ? t.SurfaceHover : b.BackColor;
        MainWindow.PaintActionButton(b,e.Graphics,fill,
            Services.TextContrast.Readable(b.Enabled ? b.ForeColor : t.TextMuted,fill),UiTheme.AccentCyan);
    }

    private static void OnChildAdded(object? sender, ControlEventArgs e)
    {
        if (e.Control == null) return;
        CaptureColors(e.Control);
        Recolor(e.Control, new OpsisUiTokens());
    }

    // ---- title bar: dark (immersive dark mode) and in the colours of the skin (Windows 11) ----
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_BORDER_COLOR = 34, DWMWA_CAPTION_COLOR = 35, DWMWA_TEXT_COLOR = 36;
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private static void TitleBar(Form f, OpsisUiTokens t)
    {
        void Apply()
        {
            try
            {
                int dark = t.IsDark ? 1 : 0; DwmSetWindowAttribute(f.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                int caption = Bgr(t.Background), text = Bgr(t.Text), border = Bgr(t.Border);
                DwmSetWindowAttribute(f.Handle, DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
                DwmSetWindowAttribute(f.Handle, DWMWA_TEXT_COLOR, ref text, sizeof(int));
                DwmSetWindowAttribute(f.Handle, DWMWA_BORDER_COLOR, ref border, sizeof(int));
            }
            catch (Exception) { }
        }
        f.HandleCreated -= OnHandleCreated;
        f.HandleCreated += OnHandleCreated;
        if (f.IsHandleCreated) Apply();
    }

    private static void OnHandleCreated(object? sender, EventArgs e)
    {
        if (sender is Form f && ShouldStyle(f)) TitleBar(f, new OpsisUiTokens());
    }

    private static int Bgr(Color c) => c.R | (c.G << 8) | (c.B << 16);
}
