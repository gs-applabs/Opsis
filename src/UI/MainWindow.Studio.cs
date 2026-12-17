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
            {
                // Keep the main branch's DPI and RTL improvements in the shared painter.
                int inset = Math.Max(2, 8 * combo.DeviceDpi / 96);
                var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
                flags |= combo.RightToLeft == RightToLeft.Yes
                    ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : TextFormatFlags.Left;
                var textBounds = new Rectangle(e.Bounds.X + inset, e.Bounds.Y,
                    Math.Max(0, e.Bounds.Width - inset * 2), e.Bounds.Height);
                if (textBounds.Width > 0 && textBounds.Height > 0)
                    TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[e.Index]),
                        combo.Font, textBounds, ink, flags);
            }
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
            combo.HandleCreated += OnHandleCreated;
            combo.HandleDestroyed += OnHandleDestroyed;
            combo.MouseEnter += OnHover;
            combo.MouseLeave += OnHover;
            combo.Disposed += OnDisposed;
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WmPaint) Frame();
        }

        private void OnHandleCreated(object? sender, EventArgs e) { ReleaseHandle(); AssignHandle(_combo.Handle); }
        private void OnHandleDestroyed(object? sender, EventArgs e) => ReleaseHandle();
        private void OnHover(object? sender, EventArgs e) => _combo.Invalidate();
        private void OnDisposed(object? sender, EventArgs e)
        {
            ReleaseHandle();
            _combo.HandleCreated -= OnHandleCreated;
            _combo.HandleDestroyed -= OnHandleDestroyed;
            _combo.MouseEnter -= OnHover;
            _combo.MouseLeave -= OnHover;
            _combo.Disposed -= OnDisposed;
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
    internal static void StyleStudioTabs(TabControl tabs)
    {
        if (tabs.DrawMode != TabDrawMode.Normal || SystemInformation.HighContrast) return;
        tabs.Font = UiTheme.FontBody;
        tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
        // Retain explicit caller layout (for example Help's wider tab padding).
        if (tabs.Padding == new Point(6, 3)) tabs.Padding = new Point(12, 6);
        int hovered = -1;
        tabs.MouseMove += (_, e) =>
        {
            int next = -1;
            for (int i = 0; i < tabs.TabCount; i++) if (tabs.GetTabRect(i).Contains(e.Location)) { next = i; break; }
            if (next != hovered) { hovered = next; tabs.Invalidate(); }
        };
        tabs.MouseLeave += (_, _) => { hovered = -1; tabs.Invalidate(); };
        tabs.DrawItem += (_, e) =>
        {
            if (e.Index < 0 || e.Index >= tabs.TabPages.Count) return;
            var palette = (tabs.FindForm() as MainWindow)?.CurrentSkinColors ?? ColorsFromTheme(ThemeManager.Current);
            bool current = e.Index == tabs.SelectedIndex;
            var at = tabs.GetTabRect(e.Index);
            var fill = current || hovered == e.Index ? palette.Hover : palette.Navigation;
            using var brush = new SolidBrush(fill);
            e.Graphics.FillRectangle(brush, at);
            using var outline = new Pen(ActionOutline(current ? palette.Accent : palette.Border, fill));
            if (at.Width > 1 && at.Height > 1)
                e.Graphics.DrawRectangle(outline, at.X, at.Y, at.Width - 1, at.Height - 1);
            if (at.Width <= 8 || at.Height <= 0) return;
            TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, tabs.Font, Rectangle.Inflate(at, -4, 0),
                ActionCaptionInk(current ? palette.Text : palette.Secondary, fill, tabs.Enabled),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (current)
            {
                using var pen = new Pen(ActionOutline(palette.Accent, fill), 2);
                if (at.Width > 10 && at.Height > 3)
                    e.Graphics.DrawLine(pen, at.Left + 5, at.Bottom - 2, at.Right - 5, at.Bottom - 2);
            }
            e.DrawFocusRectangle();
        };
        // The native page border of a TabControl is drawn white by Windows; paint it in the Opsis colours after every paint.
        new TabPaneBorderPainter(tabs);
    }

    private sealed class TabPaneBorderPainter : NativeWindow
    {
        private const int WmPaint = 0x000F;
        private readonly TabControl _tabs;

        internal TabPaneBorderPainter(TabControl tabs)
        {
            _tabs = tabs;
            if (tabs.IsHandleCreated) AssignHandle(tabs.Handle);
            tabs.HandleCreated += OnHandleCreated;
            tabs.HandleDestroyed += OnHandleDestroyed;
            tabs.Disposed += OnDisposed;
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WmPaint) PaintBorder();
        }

        private void OnHandleCreated(object? sender, EventArgs e) { ReleaseHandle(); AssignHandle(_tabs.Handle); }
        private void OnHandleDestroyed(object? sender, EventArgs e) => ReleaseHandle();
        private void OnDisposed(object? sender, EventArgs e)
        {
            ReleaseHandle();
            _tabs.HandleCreated -= OnHandleCreated;
            _tabs.HandleDestroyed -= OnHandleDestroyed;
            _tabs.Disposed -= OnDisposed;
        }

        private void PaintBorder()
        {
            if (_tabs.IsDisposed || !_tabs.IsHandleCreated || _tabs.TabCount == 0) return;
            var palette = (_tabs.FindForm() as MainWindow)?.CurrentSkinColors ?? ColorsFromTheme(ThemeManager.Current);
            int stripBottom = 0;
            for (int i = 0; i < _tabs.TabCount; i++) stripBottom = Math.Max(stripBottom, _tabs.GetTabRect(i).Bottom);
            var pane = new Rectangle(0, stripBottom, _tabs.ClientSize.Width, _tabs.ClientSize.Height - stripBottom);
            if (pane.Width < 8 || pane.Height < 8) return;
            using var g = Graphics.FromHwnd(_tabs.Handle);
            using var edge = new Pen(ActionOutline(palette.Border, UiTheme.PageBackground));
            using var fill = new Pen(UiTheme.PageBackground);
            g.DrawRectangle(edge, pane.X, pane.Y, pane.Width - 1, pane.Height - 1);
            for (int i = 1; i <= 2; i++) g.DrawRectangle(fill, pane.X + i, pane.Y + i, pane.Width - 1 - 2 * i, pane.Height - 1 - 2 * i);
        }
    }
}
