using MotionDesk.Services;

namespace MotionDesk.UI;

public sealed partial class MainWindow
{
    internal static bool StudioGreek => LocalizationManager.CurrentLanguage == "el";
    internal static string StudioText(string english, string greek) => StudioGreek ? greek : english;
    internal static Color StudioAccent => UiTheme.AccentCyan;

    private static Color AccentCaptionColor(Color background)
    {
        static double Linear(byte component)
        {
            double channel = component / 255d;
            return channel <= .04045 ? channel / 12.92 : Math.Pow((channel + .055) / 1.055, 2.4);
        }

        double luminance = .2126 * Linear(background.R) + .7152 * Linear(background.G) + .0722 * Linear(background.B);
        return luminance >= .179 ? Color.Black : Color.White;
    }

    internal static Button StudioButton(string text, Action action, int width = 140, bool emphasized = false)
    {
        const int inset = 32;
        int captionWidth = TextRenderer.MeasureText(text, UiTheme.FontBody, Size.Empty, TextFormatFlags.NoPadding).Width;
        width = Math.Max(width, Math.Min(392, captionWidth + inset));
        var background = emphasized ? UiTheme.AccentCyan : UiTheme.Surface;
        var button = new HoverButton(keyboard: true)
        {
            Text = text, Width = width, Height = CaptionHeight(text, width, inset, UiTheme.FontBody),
            Padding = new Padding(14, 3, 14, 3), FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
            BackColor = background, BaseColor = background,
            HoverBackColor = emphasized ? BlendChrome(background, UiTheme.SurfaceHover, .19f) : UiTheme.SurfaceHover,
            ForeColor = emphasized ? AccentCaptionColor(background) : UiTheme.TextPrimary,
            Font = UiTheme.FontBody, Cursor = Cursors.Hand, UseMnemonic = false
        };
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = UiTheme.Border;
        button.TextAlign = ContentAlignment.MiddleCenter;
        button.Click += (_, _) => action();
        return button;
    }

    internal static void StyleStudioDialog(Form dialog)
    {
        dialog.BackColor = UiTheme.PageBackground;
        dialog.ForeColor = UiTheme.TextPrimary;
        dialog.Font = UiTheme.FontBody;
        StyleStudioInputs(dialog);
        void Caption()
        {
            int dark = ThemeManager.Current.IsDark ? 1 : 0;
            try { DwmSetWindowAttribute(dialog.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            GlassBlur.ApplyRoundedCorners(dialog.Handle);
        }
        if (dialog.IsHandleCreated) Caption();
        else dialog.HandleCreated += (_, _) => Caption();
    }

    internal static void StyleStudioInputs(Control root)
    {
        switch (root)
        {
            case TextBox text:
                text.Font = UiTheme.FontBody;
                text.BackColor = UiTheme.Surface;
                text.ForeColor = UiTheme.TextPrimary;
                text.BorderStyle = BorderStyle.FixedSingle;
                break;
            case ListBox list:
                list.Font = UiTheme.FontBody;
                list.BackColor = UiTheme.Surface;
                list.ForeColor = UiTheme.TextPrimary;
                list.BorderStyle = BorderStyle.FixedSingle;
                break;
            case ComboBox combo:
                combo.Font = UiTheme.FontBody;
                combo.BackColor = UiTheme.Surface;
                combo.ForeColor = UiTheme.TextPrimary;
                StyleNativeCombo(combo);
                break;
            case NumericUpDown numeric:
                numeric.Font = UiTheme.FontBody;
                numeric.BackColor = UiTheme.Surface;
                numeric.ForeColor = UiTheme.TextPrimary;
                numeric.BorderStyle = BorderStyle.FixedSingle;
                return;
            case CheckBox check:
                check.Font = UiTheme.FontBody;
                check.ForeColor = UiTheme.TextPrimary;
                check.FlatStyle = FlatStyle.Flat;
                break;
            case RadioButton radio:
                radio.Font = UiTheme.FontBody;
                radio.ForeColor = SystemInformation.HighContrast ? SystemColors.ControlText : UiTheme.TextPrimary;
                if (radio.Appearance == System.Windows.Forms.Appearance.Button)
                {
                    radio.UseVisualStyleBackColor = false;
                    radio.BackColor = SystemInformation.HighContrast ? SystemColors.Control : UiTheme.Surface;
                    radio.FlatStyle = FlatStyle.Flat;
                    radio.FlatAppearance.BorderSize = 1;
                    radio.FlatAppearance.BorderColor = SystemInformation.HighContrast ? SystemColors.WindowText : UiTheme.TextSecondary;
                    radio.FlatAppearance.CheckedBackColor = SystemInformation.HighContrast ? SystemColors.ControlDark : UiTheme.SurfaceHover;
                    radio.FlatAppearance.MouseOverBackColor = SystemInformation.HighContrast ? SystemColors.Control : UiTheme.SurfaceHover;
                }
                break;
            case Button button when button.GetType() == typeof(Button) && button.FlatStyle == FlatStyle.Standard:
                button.Font = UiTheme.FontBody;
                if (string.IsNullOrWhiteSpace(button.AccessibleName) && !string.IsNullOrWhiteSpace(button.Text))
                    button.AccessibleName = button.Text;
                if (SystemInformation.HighContrast)
                {
                    button.FlatStyle = FlatStyle.System;
                    button.UseVisualStyleBackColor = true;
                    break;
                }
                button.ForeColor = UiTheme.TextPrimary;
                button.BackColor = UiTheme.Surface;
                button.FlatStyle = FlatStyle.Flat;
                button.UseVisualStyleBackColor = false;
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.BorderColor = ActionOutline(UiTheme.Border, button.BackColor);
                button.FlatAppearance.MouseOverBackColor = UiTheme.SurfaceHover;
                button.Cursor = Cursors.Hand;
                button.SizeChanged += (_, _) => ClipActionButton(button);
                ClipActionButton(button);
                button.Paint += (_, args) =>
                {
                    var colors = (button.FindForm() as MainWindow)?.CurrentSkinColors ?? ColorsFromTheme(ThemeManager.Current);
                    bool hot = button.Enabled && button.ClientRectangle.Contains(button.PointToClient(Cursor.Position));
                    PaintActionBackdrop(button, args);
                    PaintActionButton(button, args.Graphics, hot ? colors.Hover : button.BackColor,
                        button.Enabled ? button.ForeColor : colors.Muted, colors.Accent);
                };
                break;
            case TabPage page:
                page.UseVisualStyleBackColor = false;
                page.BackColor = UiTheme.PageBackground;
                page.ForeColor = UiTheme.TextPrimary;
                break;
            case TabControl tabs:
                StyleStudioTabs(tabs);
                break;
        }
        if (root is TextBoxBase or ListBox or ListView or TreeView or DataGridView ||
            root is ScrollableControl { AutoScroll: true })
            GlassBlur.ApplyScrollbarTheme(root, ThemeManager.Current.IsDark);
        foreach (Control child in root.Controls) StyleStudioInputs(child);
    }

    // Shared owner-draw for native selection-only ComboBox controls.
    // Editable and pre-authored drawing handlers retain their existing contract.
    internal static void StyleNativeCombo(ComboBox combo)
    {
        if (combo.GetType() != typeof(ComboBox)) return;
        // A pre-authored owner-draw combo owns its border and painting contract too.
        if (combo.DrawMode != DrawMode.Normal) return;
        combo.FlatStyle = SystemInformation.HighContrast ? FlatStyle.System : FlatStyle.Flat;
        if (combo.DropDownStyle != ComboBoxStyle.DropDownList) return;
        combo.DrawMode = DrawMode.OwnerDrawFixed;
        combo.DrawItem += (_, e) =>
        {
            var tokens = new OpsisUiTokens();
            bool selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            bool disabled = !combo.Enabled || (e.State & DrawItemState.Disabled) != 0;
            var fill = SystemInformation.HighContrast ? (selected ? SystemColors.Highlight : SystemColors.Window)
                : selected ? tokens.SurfaceHover : combo.BackColor;
            var ink = SystemInformation.HighContrast ? (disabled ? SystemColors.GrayText : selected ? SystemColors.HighlightText : SystemColors.WindowText)
                : TextContrast.Readable(disabled ? tokens.TextMuted : combo.ForeColor, fill);
            using (var brush = new SolidBrush(fill)) e.Graphics.FillRectangle(brush, e.Bounds);
            if (e.Index >= 0 && e.Index < combo.Items.Count)
                TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[e.Index]), combo.Font,
                    Rectangle.Inflate(e.Bounds, -2, 0), ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if ((e.State & DrawItemState.Focus) != 0 && (e.State & DrawItemState.NoFocusRect) == 0)
                ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, ink, fill);
        };
        // the flat native frame is a bright 1 px box with a boxed arrow: repaint the frame and the arrow in the Opsis colours
        if (!SystemInformation.HighContrast) new ComboFramePainter(combo);
    }

    private sealed class ComboFramePainter : NativeWindow
    {
        private const int WmPaint = 0x000F;
        private readonly ComboBox _combo;

        internal ComboFramePainter(ComboBox combo)
        {
            _combo = combo;
            if (combo.IsHandleCreated) AssignHandle(combo.Handle);
            combo.HandleCreated += (_, _) => { ReleaseHandle(); AssignHandle(combo.Handle); };
            combo.HandleDestroyed += (_, _) => ReleaseHandle();
            combo.MouseEnter += (_, _) => combo.Invalidate();
            combo.MouseLeave += (_, _) => combo.Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WmPaint) Frame();
        }

        private void Frame()
        {
            if (_combo.IsDisposed || !_combo.IsHandleCreated || _combo.Width < 30 || _combo.Height < 12) return;
            var size = _combo.ClientSize;
            bool hot = _combo.Focused || _combo.ClientRectangle.Contains(_combo.PointToClient(Cursor.Position));
            var back = _combo.BackColor;
            using var g = Graphics.FromHwnd(_combo.Handle);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int arrowWidth = 24;
            using (var brush = new SolidBrush(back)) g.FillRectangle(brush, size.Width - arrowWidth - 1, 1, arrowWidth, size.Height - 2);
            Color ink = TextContrast.Readable(hot ? UiTheme.AccentCyan : UiTheme.TextSecondary, back);
            using (var chevron = new Pen(ink, 1.6f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round })
            {
                float cx = size.Width - arrowWidth / 2f - 1, cy = size.Height / 2f;
                g.DrawLines(chevron, new[] { new PointF(cx - 4, cy - 2), new PointF(cx, cy + 2), new PointF(cx + 4, cy - 2) });
            }
            using var frame = new Pen(ActionOutline(hot ? UiTheme.AccentCyan : UiTheme.Border, back));
            g.DrawRectangle(frame, 0, 0, size.Width - 1, size.Height - 1);
        }
    }

    // Shared tab layout for the main window and native secondary dialogs.
    // Tabbed pages choose their page with pills, as in the help window: the whole header strip and the page frame are painted
    // here instead of by Windows, which draws them as white boxes.
    internal static void StyleStudioTabs(TabControl tabs)
    {
        if (tabs.DrawMode != TabDrawMode.Normal || SystemInformation.HighContrast) return;
        tabs.Font = UiTheme.FontBody;
        tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
        if (tabs.Padding == new Point(6, 3)) tabs.Padding = new Point(18, 9);
        var painter = new PillTabPainter(tabs);
        tabs.MouseMove += (_, e) => painter.Hover(e.Location);
        tabs.MouseLeave += (_, _) => painter.Hover(new Point(-1, -1));
        tabs.SelectedIndexChanged += (_, _) => tabs.Invalidate();
        tabs.GotFocus += (_, _) => tabs.Invalidate();
        tabs.LostFocus += (_, _) => tabs.Invalidate();
    }

    private sealed class PillTabPainter : NativeWindow
    {
        private const int WmPaint = 0x000F, WmEraseBackground = 0x0014, WmPrintClient = 0x0318;
        private readonly TabControl _tabs;
        private int _hovered = -1;

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct PaintInfo
        {
            public IntPtr Hdc;
            public int Erase, Left, Top, Right, Bottom, Restore, IncUpdate;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] Reserved;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr BeginPaint(IntPtr window, out PaintInfo info);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool EndPaint(IntPtr window, ref PaintInfo info);

        internal PillTabPainter(TabControl tabs)
        {
            _tabs = tabs;
            if (tabs.IsHandleCreated) AssignHandle(tabs.Handle);
            tabs.HandleCreated += (_, _) => { ReleaseHandle(); AssignHandle(tabs.Handle); };
            tabs.HandleDestroyed += (_, _) => ReleaseHandle();
        }

        internal void Hover(Point at)
        {
            int next = -1;
            for (int i = 0; i < _tabs.TabCount; i++) if (_tabs.GetTabRect(i).Contains(at)) { next = i; break; }
            if (next != _hovered) { _hovered = next; _tabs.Invalidate(); }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmEraseBackground) { m.Result = 1; return; }
            if (m.Msg == WmPrintClient && m.WParam != IntPtr.Zero)
            {
                using var printed = Graphics.FromHdc(m.WParam);
                Draw(printed);
                return;
            }
            if (m.Msg != WmPaint) { base.WndProc(ref m); return; }
            var hdc = BeginPaint(Handle, out var info);
            try
            {
                if (_tabs.ClientSize.Width <= 0 || _tabs.ClientSize.Height <= 0) return;
                using var buffer = BufferedGraphicsManager.Current.Allocate(hdc, _tabs.ClientRectangle);
                Draw(buffer.Graphics);
                buffer.Render();
            }
            finally { EndPaint(Handle, ref info); }
        }

        private void Draw(Graphics g)
        {
            var palette = (_tabs.FindForm() as MainWindow)?.CurrentSkinColors ?? ColorsFromTheme(ThemeManager.Current);
            var behind = _tabs.Parent is { BackColor.A: 255 } parent ? parent.BackColor : UiTheme.PageBackground;
            g.Clear(behind);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            for (int i = 0; i < _tabs.TabCount; i++)
            {
                var at = Rectangle.Inflate(_tabs.GetTabRect(i), -3, -3);
                if (at.Width < 12 || at.Height < 12) continue;
                bool current = i == _tabs.SelectedIndex;
                var fill = current ? palette.Accent : i == _hovered ? palette.Hover : behind;
                using var path = UiTheme.RoundedPath(at, at.Height / 2);
                using var brush = new SolidBrush(fill);
                g.FillPath(brush, path);
                using var edge = new Pen(current ? (_tabs.Focused ? palette.Text : palette.Accent) : ActionOutline(palette.Border, behind));
                g.DrawPath(edge, path);
                TextRenderer.DrawText(g, _tabs.TabPages[i].Text, _tabs.Font, at,
                    current ? Color.White : ActionCaptionInk(palette.Text, fill, _tabs.Enabled),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }
}
