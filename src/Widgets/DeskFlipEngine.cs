using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using MotionDesk.Services;

namespace MotionDesk.Widgets;

public sealed class DeskFlipOverlay : Form
{
    internal static int WindowLimit(string style) => style == "Compact list" ? 30 : style == "Thumbnail grid" ? 20 : 12;
    private const int MaximumVisitedWindows = 4096;
    private const uint WmNull = 0;
    private const uint SmtoAbortIfHung = 2;
    private const uint PwRenderFullContent = 2;
    private const int DwmwaCloaked = 14;
    private readonly List<Entry> _entries = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 250 };
    private readonly string _style;
    private readonly PointF[] _texturePoints = new PointF[3];
    private int _selection;
    private float _position, _transitionFrom, _target;
    private long _transitionStarted;
    private bool _closing, _disposedResources;
    private bool _altSession;
    private readonly bool _winSession;
    private bool _animationRunning;
    private static readonly System.Threading.SemaphoreSlim CaptureGate = new(1, 1);

    private sealed record Entry(IntPtr Handle, uint ProcessId, uint ThreadId, Bitmap? Snapshot);

    public DeskFlipOverlay() : this(DeskFlipEngine.Style) { }

    internal DeskFlipOverlay(string style, bool altSession = false, int direction = 1, IEnumerable<IntPtr>? fixtureWindows = null, bool winSession = false)
    {
        _altSession = altSession;
        _winSession = winSession;
        _style = SystemInformation.HighContrast ? "Compact list" : style;
        AccessibleName = "DeskFlip window switcher";
        var foreground = GetForegroundWindow();
        Bounds = Screen.FromHandle(foreground).Bounds;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        BackColor = SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(20, 35, 49);
        // DeskFlip lists windows from every screen; suppress the entire Opsis
        // overlay while any connected display is marked for presentation.
        if (!DeskFlipEngine.CanOpen()) return;
        // Never capture the entire desktop: a composite screenshot cannot
        // reliably enforce the individual window's capture restrictions.
        foreach (var window in (fixtureWindows ?? CandidateWindows(WindowLimit(_style))).Distinct().Take(WindowLimit(_style)))
        {
            uint thread = GetWindowThreadProcessId(window, out uint pid);
            if (thread != 0 && pid != 0 && IsEligibleWindow(window)) _entries.Add(new Entry(window, pid, thread, null));
        }
        int front = _entries.FindIndex(e => e.Handle == foreground);
        _selection = InitialSelection(_entries.Count, front, direction);
        _position = _target = _selection;
        _timer.Tick += (_, _) => Animate();
    }

    internal bool HasWindows => _entries.Count > 0;
    internal bool IsAltSession => _altSession;
    internal bool IsWinSession => _winSession;
    internal int SelectedIndex => _selection;
    internal int AvailableCount => _entries.Count(IsAvailable);
    internal static int FindAvailable(int count, int start, int direction, Func<int,bool> eligible)
    {
        if (count <= 0) return -1;
        int index = Math.Clamp(start, 0, count - 1);
        int step = direction < 0 ? -1 : 1;
        for (int i = 0; i < count; i++)
        {
            if (eligible(index)) return index;
            index = (index + step + count) % count;
        }
        return -1;
    }
    internal static int TickInterval(bool animation, bool altSession) => animation ? 16 : altSession ? 32 : 250;
    private void UpdateCadence()
    {
        _timer.Interval = TickInterval(_animationRunning, _altSession);
        if (!_timer.Enabled) _timer.Start();
    }
    private void RevokeAndClose()
    {
        _closing = true;
        _timer.Stop();
        Close();
        if (_altSession) DeskFlipEngine.DisableAltTab();
        if (_winSession) DeskFlipEngine.DisableWinTab();
    }
    internal static int InitialSelection(int count, int foreground, int direction) =>
        count <= 1 || foreground < 0 || foreground >= count ? 0 : (foreground + (direction < 0 ? count - 1 : 1)) % count;
    internal static bool ShouldCommitAlt(bool session, bool altDown, bool admitted, bool foreground) =>
        session && !altDown && admitted && foreground;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        AppSettings.SettingsSaved += OnPrivacyChanged;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        if (!DeskFlipEngine.CanOpen()) { RevokeAndClose(); return; }
        Activate();
        Focus();
        UpdateCadence();
        if (_style != "Compact list" && Opsis.UI.OpsisMotion.Enabled) _ = PopulateSnapshotsAsync();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => OnPrivacyChanged();
    private void OnPrivacyChanged()
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            try { BeginInvoke((Action)OnPrivacyChanged); }
            catch (InvalidOperationException) { }
            return;
        }
        if (!DeskFlipEngine.CanOpen()) { RevokeAndClose(); return; }
        DiscardIneligibleSnapshots();
        Invalidate();
    }

    // PrintWindow can block even after WM_NULL succeeds. Keep at most one
    // capture worker globally; a hung third-party window never blocks Opsis UI
    // or causes additional capture workers to accumulate.
    private async System.Threading.Tasks.Task PopulateSnapshotsAsync()
    {
        if (!CaptureGate.Wait(0)) return;
        try
        {
            int thumbnailEdge = RetainedThumbnailEdge(_entries.Count);
            for (int i = 0; i < _entries.Count && !_closing && !IsDisposed && Opsis.UI.OpsisMotion.Enabled; i++)
            {
                var entry = _entries[i];
                if (!DeskFlipEngine.CanOpen()) { RevokeAndClose(); return; }
                var image = await System.Threading.Tasks.Task.Run(() => CaptureWindow(entry, thumbnailEdge));
                if (_closing || IsDisposed || i >= _entries.Count || !DeskFlipEngine.CanOpen())
                {
                    image?.Dispose();
                    if (!_closing && !IsDisposed) RevokeAndClose();
                    return;
                }
                if (image != null)
                {
                    if (!MayRetainSnapshot(Opsis.UI.OpsisMotion.Enabled, MatchesWindow(entry), AllowsWindowSnapshot(entry.Handle)))
                    { image.Dispose(); continue; }
                    _entries[i] = _entries[i] with { Snapshot = image };
                    Invalidate();
                }
            }
        }
        catch (Exception ex) { RotatingLogger.Write("DeskFlip snapshot worker: " + ex.Message); }
        finally { CaptureGate.Release(); }
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!_closing && Visible)
        {
            Close();
            if (_altSession) DeskFlipEngine.DisableAltTab();
            if (_winSession) DeskFlipEngine.DisableWinTab();
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!DeskFlipEngine.CanOpen()) { RevokeAndClose(); return true; }
        switch (keyData)
        {
            case Keys.Escape: Close(); return true;
            case Keys.Home: SelectIndex(0); return true;
            case Keys.End: SelectIndex(_entries.Count - 1); return true;
            case Keys.Enter:
            case Keys.Space: SwitchTo(_selection); return true;
            case Keys.Left:
            case Keys.Up:
            case Keys.Tab | Keys.Shift: MoveSelection(-1); return true;
            case Keys.Right:
            case Keys.Down:
            case Keys.Tab: MoveSelection(1); return true;
            // The registered WM_HOTKEY owner handles Alt combinations once.
            case Keys.Tab | Keys.Alt:
            case Keys.Tab | Keys.Alt | Keys.Shift: if (_altSession) return true; break;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e.Delta != 0) MoveSelection(e.Delta < 0 ? 1 : -1);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (_style != "Flip 3D")
        {
            for (int i = 0; i < _entries.Count; i++)
                if (FlatBounds(i).Contains(e.Location)) { SwitchTo(i); return; }
            return;
        }
        foreach (var (index, depth) in VisibleCards().OrderBy(card => card.Depth))
        {
            using var polygon = new GraphicsPath();
            polygon.AddPolygon(Project(_entries[index], depth));
            if (!polygon.IsVisible(e.Location)) continue;
            SwitchTo(index);
            return;
        }
    }

    private void SelectIndex(int index)
    {
        if (index < 0 || index >= _entries.Count) return;
        int next = FindAvailable(_entries.Count, index, index < _selection ? -1 : 1, i => IsAvailable(_entries[i]));
        if (next < 0) { RevokeAndClose(); return; }
        _animationRunning = false;
        _selection = next; _position = _target = next;
        if (Visible) UpdateCadence();
        Invalidate();
    }

    internal void MoveSelection(int direction)
    {
        if (_closing || IsDisposed || Disposing) return;
        if (!DeskFlipEngine.CanOpen()) { RevokeAndClose(); return; }
        if (_entries.Count < 2) return;
        int step = direction < 0 ? -1 : 1;
        int next = FindAvailable(_entries.Count, Wrap(_selection + step), step, i => IsAvailable(_entries[i]));
        if (next < 0) { RevokeAndClose(); return; }
        if (next == _selection) return;
        if (_style != "Flip 3D" || !Opsis.UI.OpsisMotion.Enabled || SystemInformation.HighContrast)
        {
            _animationRunning = false;
            _selection = next;
            if (Visible) UpdateCadence();
            _position = _target = _selection;
            Invalidate();
            return;
        }
        int distance = step > 0 ? Wrap(next - _selection) : Wrap(_selection - next);
        _target += step * distance;
        _selection = next;
        _transitionFrom = _position;
        _transitionStarted = Environment.TickCount64;
        _animationRunning = true;
        if (Visible) UpdateCadence();
    }

    private int Wrap(int index) => ((index % _entries.Count) + _entries.Count) % _entries.Count;

    internal bool RepairSelection()
    {
        if (_closing || IsDisposed || Disposing || _entries.Count == 0) return false;
        if (!IsAvailable(_entries[_selection])) SelectIndex(_selection);
        return !_closing && !IsDisposed && !Disposing;
    }

    private void Animate()
    {
        if (!DeskFlipEngine.CanOpen()) { RevokeAndClose(); return; }
        if (_entries.Count == 0 || AvailableCount == 0) { RevokeAndClose(); return; }
        // A disappearing selection must never leave the visible highlight
        // pointing at an unavailable target in the ordinary fallback overlay.
        // Alt release still refuses stale activation rather than switching
        // to an unexpected window.
        if (!_altSession && !RepairSelection()) return;
        if (_winSession && GetForegroundWindow() != Handle) { RevokeAndClose(); return; }
        if (_altSession)
        {
            bool foreground = GetForegroundWindow() == Handle;
            if (!foreground) { RevokeAndClose(); return; }
            if (ShouldCommitAlt(true, (GetAsyncKeyState(0x12) & 0x8000) != 0, true, foreground))
            { SwitchTo(_selection); return; }
        }
        // Existing timer runs slowly while a non-animated overlay is visible.
        // Repaint to remove stale titles/pixels even without user input.
        if (!_animationRunning) { Invalidate(); return; }
        var progress = !Opsis.UI.OpsisMotion.Enabled || SystemInformation.HighContrast ? 1f : Math.Clamp((Environment.TickCount64 - _transitionStarted) / 195f, 0, 1);
        var ease = 1 - MathF.Pow(1 - progress, 3);
        _position = _transitionFrom + (_target - _transitionFrom) * ease;
        if (progress >= 1) { _position = _target = _selection; _animationRunning = false; UpdateCadence(); }
        Invalidate();
    }

    internal bool SwitchTo(int index)
    {
        if (_closing || index < 0 || index >= _entries.Count) return false;
        _closing = true;
        var entry = _entries[index];
        var handle = entry.Handle;
        bool switched = false;
        try
        {
            // Keep the initiating foreground overlay alive until the activation
            // request completes. Closing first can lose foreground permission.
            if (!CanActivateTarget(DeskFlipEngine.CanOpen(), MatchesWindow(entry), IsEligibleWindow(handle))) return false;
            if (IsIconic(handle)) ShowWindow(handle, 9);
            // Restoration can change the target or trigger a session/privacy hold.
            switched = CanActivateTarget(DeskFlipEngine.CanOpen(), MatchesWindow(entry), IsEligibleWindow(handle)) &&
                SetForegroundWindow(handle);
            return switched;
        }
        finally
        {
            try { Close(); }
            finally
            {
                if (!switched && _altSession) DeskFlipEngine.DisableAltTab();
                if (!switched && _winSession) DeskFlipEngine.DisableWinTab();
            }
        }
    }

    internal static bool CanActivateTarget(bool admitted, bool sameWindow, bool visible) => admitted && sameWindow && visible;

    private static bool MatchesWindow(Entry entry) => IsWindow(entry.Handle) &&
        GetWindowThreadProcessId(entry.Handle, out uint pid) == entry.ThreadId && pid == entry.ProcessId;

    private static bool IsAvailable(Entry entry) => MatchesWindow(entry) && IsEligibleWindow(entry.Handle);

    private IEnumerable<(int Index, float Depth)> VisibleCards()
    {
        if (_entries.Count == 0) yield break;
        int head = (int)MathF.Ceiling(_position);
        float fraction = head - _position;
        int cardCount = fraction > .001f ? _entries.Count - 1 : _entries.Count;
        for (int i = 0; i < cardCount; i++)
        {
            float depth = fraction + i;
            if (depth > 8.8f) break;
            yield return (Wrap(head + i), depth);
        }

        // The card leaving the front slides down and right until the next one takes its place.
        if (fraction > .001f) yield return (Wrap(head - 1), fraction - 1);
    }

    private PointF[] Project(Entry entry, float depth)
    {
        float scale = MathF.Pow(.895f, depth);
        float aspect = entry.Snapshot is { } image ? (float)image.Width / image.Height : 1.58f;
        float width = Math.Min(Width * .55f, Height * .64f * aspect) * scale;
        float height = width / aspect;
        float centerX = Width * .625f - Width * .095f * depth / (1 + Math.Abs(depth) * .115f);
        float centerY = Height * .585f - Height * .067f * depth / (1 + Math.Abs(depth) * .15f);
        float left = centerX - width * .56f, right = centerX + width * .44f;
        return
        [
            new(left, centerY - height * .39f), new(right, centerY - height * .515f),
            new(right, centerY + height * .49f), new(left, centerY + height * .305f)
        ];
    }

    // Revalidate retained pixels on the existing repaint path. No new
    // scheduler, capture worker or disk IO is needed for affinity checks.
    internal static bool MayRetainSnapshot(bool motionEnabled, bool sameWindow, bool captureAllowed) =>
        motionEnabled && sameWindow && captureAllowed;

    internal static string TitleForDisplay(string title, bool sameWindow, bool visible) =>
        sameWindow && visible ? title : "Window unavailable / Μη διαθέσιμο παράθυρο";

    private static string CurrentTitle(Entry entry) => IsAvailable(entry)
        ? TitleForDisplay(GetTitle(entry.Handle), true, true)
        : TitleForDisplay(string.Empty, false, false);

    private void DiscardIneligibleSnapshots()
    {
        bool motionEnabled = Opsis.UI.OpsisMotion.Enabled;
        for (int i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            if (entry.Snapshot == null) continue;
            if (MayRetainSnapshot(motionEnabled, MatchesWindow(entry), AllowsWindowSnapshot(entry.Handle))) continue;
            _entries[i] = entry with { Snapshot = null };
            entry.Snapshot.Dispose();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        // A hold may change without a SettingsSaved or DisplaySettingsChanged event.
        // Never paint retained window titles or pixels after admission is revoked.
        if (!DeskFlipEngine.CanOpen())
        {
            graphics.Clear(BackColor);
            foreach (var entry in _entries)
                entry.Snapshot?.Dispose();
            for (int i = 0; i < _entries.Count; i++)
                _entries[i] = _entries[i] with { Snapshot = null };
            if (!_closing && IsHandleCreated)
            {
                _closing = true;
                BeginInvoke((Action)RevokeAndClose);
            }
            return;
        }
        DiscardIneligibleSnapshots();
        graphics.Clear(BackColor);
        using var tint = new SolidBrush(Color.FromArgb(70, 5, 19, 30));
        if (!SystemInformation.HighContrast) graphics.FillRectangle(tint, ClientRectangle);
        else graphics.Clear(SystemColors.Window);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        if (_style != "Flip 3D")
        {
            for (int i = 0; i < _entries.Count; i++) DrawFlat(graphics, i);
            return;
        }
        foreach (var (index, depth) in VisibleCards().OrderByDescending(card => card.Depth))
            DrawWindow(graphics, _entries[index], depth);
    }

    private Rectangle FlatBounds(int index)
    {
        int columns = _style == "Compact list" ? Math.Min(3, Math.Max(1, (_entries.Count + 9) / 10))
            : Math.Min(4, Math.Max(1, _entries.Count));
        int rows = Math.Max(1, (_entries.Count + columns - 1) / columns);
        int pad = Math.Max(8, Math.Min(Width, Height) / 60);
        int w = Math.Max(1, (Width - 4 * pad) / columns - pad);
        int h = Math.Max(1, Math.Min((Height - 4 * pad) / rows - pad, _style == "Compact list" ? 64 : Height / 3));
        int left = (Width - columns * (w + pad) + pad) / 2;
        int top = (Height - rows * (h + pad) + pad) / 2;
        return new Rectangle(left + index % columns * (w + pad), top + index / columns * (h + pad), w, h);
    }

    private void DrawFlat(Graphics graphics, int index)
    {
        var box = FlatBounds(index);
        var entry = _entries[index];
        bool active = index == _selection;
        bool hc = SystemInformation.HighContrast;
        using var fill = new SolidBrush(hc ? (active ? SystemColors.Highlight : SystemColors.Window) : (active ? Color.FromArgb(235, 39, 81, 112) : Color.FromArgb(230, 26, 43, 58)));
        using var rim = new Pen(hc ? SystemColors.WindowText : (active ? Color.White : Color.FromArgb(130, 170, 195)), active ? 2f : 1f);
        graphics.FillRectangle(fill, box);
        graphics.DrawRectangle(rim, box);
        int labelHeight = Math.Min(32, box.Height);
        if (entry.Snapshot is { } image && box.Height > labelHeight + 8 && box.Width > 8)
        {
            float scale = Math.Min((box.Width - 8f) / image.Width, (box.Height - labelHeight - 8f) / image.Height);
            int w = Math.Max(1, (int)(image.Width * scale)), h = Math.Max(1, (int)(image.Height * scale));
            graphics.DrawImage(image, new Rectangle(box.X + (box.Width - w) / 2, box.Y + 4, w, h));
        }
        var label = _style == "Compact list" ? box : new Rectangle(box.X, box.Bottom - labelHeight, box.Width, labelHeight);
        TextRenderer.DrawText(graphics, CurrentTitle(entry), SystemFonts.MessageBoxFont, label, hc ? (active ? SystemColors.HighlightText : SystemColors.WindowText) : Color.White,
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }

    private void DrawWindow(Graphics graphics, Entry entry, float depth)
    {
        var p = Project(entry, depth);
        var shadow = p.Select(point => new PointF(point.X + 5, point.Y + 8)).ToArray();
        using var shadowFill = new SolidBrush(Color.FromArgb(95, Color.Black));
        graphics.FillPolygon(shadowFill, shadow);

        using var backing = new SolidBrush(Color.FromArgb(240, 30, 53, 73));
        graphics.FillPolygon(backing, p);
        if (entry.Snapshot is { } image)
        {
            int strips = depth < 3 ? 18 : 10;
            for (int i = 0; i < strips; i++)
            {
                float left = (float)i / strips, right = Math.Min(1f, (i + 1.13f) / strips);
                // Homogeneous depth makes the nearer edge wider while preserving straight window borders.
                float u = left / (1.32f - .32f * left), v = right / (1.32f - .32f * right);
                _texturePoints[0] = Lerp(p[0], p[1], u);
                _texturePoints[1] = Lerp(p[0], p[1], v);
                _texturePoints[2] = Lerp(p[3], p[2], u);
                graphics.DrawImage(image, _texturePoints,
                    new RectangleF(left * image.Width, 0, (right - left) * image.Width, image.Height), GraphicsUnit.Pixel);
            }
        }
        else
        {
            var left = (int)p[0].X + 14;
            var top = (int)p[0].Y + 14;
            TextRenderer.DrawText(graphics, CurrentTitle(entry), SystemFonts.MessageBoxFont,
                new Rectangle(left, top, Math.Max(16, (int)p[1].X - left - 20), 32),
                Color.White, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        if (depth > .25f)
        {
            using var distance = new SolidBrush(Color.FromArgb((int)Math.Clamp(depth * 9, 0, 76), 5, 17, 28));
            graphics.FillPolygon(distance, p);
        }
        using var rim = new Pen(depth < .45f ? Color.FromArgb(227, 218, 242, 250) : Color.FromArgb(150, 166, 204, 222),
            depth < .45f ? 1.7f : 1.15f) { LineJoin = LineJoin.Round };
        graphics.DrawPolygon(rim, p);
    }

    private static PointF Lerp(PointF a, PointF b, float t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    internal static bool WithinCaptureBudget(int width, int height) =>
        width > 0 && height > 0 && width <= 7680 && height <= 4320 &&
        (long)width * height <= 16L * 1024 * 1024;

    // Respect explicit OS capture restrictions. The documented query can
    // fail for non-layered windows; use title-only fallback for unknown
    // layered windows rather than trying another capture API.
    internal static bool AllowsCaptureAffinity(bool querySucceeded, uint affinity, bool layered) =>
        querySucceeded ? affinity == 0 : !layered;

    internal static bool AllowsWindowSnapshot(IntPtr handle)
    {
        if (!IsEligibleWindow(handle) || IsIconic(handle)) return false;
        bool layered = (GetWindowLong(handle, -20) & 0x80000) != 0;
        bool known = GetWindowDisplayAffinity(handle, out uint affinity);
        return AllowsCaptureAffinity(known, affinity, layered);
    }

    // Bound the total retained 32-bit pixel storage; one transient source bitmap
    // is still governed by WithinCaptureBudget. No new cache or timer.
    internal static int RetainedThumbnailEdge(int count) =>
        Math.Min(1024, (int)Math.Sqrt((32L * 1024 * 1024) / (4L * Math.Max(1, count))));

    private static Bitmap? CaptureWindow(Entry entry, int thumbnailEdge)
    {
        var handle = entry.Handle;
        if (!MatchesWindow(entry) || !AllowsWindowSnapshot(handle) || IsIconic(handle) || SendMessageTimeout(handle, WmNull, UIntPtr.Zero, IntPtr.Zero,
                SmtoAbortIfHung, 70, out _) == IntPtr.Zero || !GetWindowRect(handle, out var area)) return null;
        int width = area.Right - area.Left, height = area.Bottom - area.Top;
        if (!WithinCaptureBudget(width, height)) return null;
        try
        {
            using var source = new Bitmap(width, height, PixelFormat.Format32bppRgb);
            bool captured;
            using (var graphics = Graphics.FromImage(source))
            {
                var dc = graphics.GetHdc();
                // WM_NULL, allocation and GetHdc can all take time. Revalidate
                // the original HWND identity and affinity at the capture boundary.
                try { captured = MatchesWindow(entry) && AllowsWindowSnapshot(handle) &&
                    PrintWindow(handle, dc, PwRenderFullContent); }
                finally { graphics.ReleaseHdc(dc); }
            }
            if (!captured || !MatchesWindow(entry) || !AllowsWindowSnapshot(handle)) return null;
            float scale = Math.Min(1, (float)thumbnailEdge / Math.Max(width, height));
            return new Bitmap(source, Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)));
        }
        catch (Exception ex) when (ex is ExternalException or ArgumentException) { return null; }
    }

    internal static bool IsEligibleWindow(IntPtr handle)
    {
        if (!IsWindow(handle) || !IsWindowVisible(handle)) return false;
        int style = GetWindowLong(handle, -20);
        if ((style & 0x80) != 0 || (GetWindow(handle, 4) != IntPtr.Zero && (style & 0x40000) == 0)) return false;
        return DwmGetWindowAttribute(handle, DwmwaCloaked, out int cloaked, sizeof(int)) != 0 || cloaked == 0;
    }

    private static IReadOnlyList<IntPtr> CandidateWindows(int limit)
    {
        var windows = new List<IntPtr>();
        int visited = 0;
        EnumWindows((handle, _) =>
        {
            if (++visited > MaximumVisitedWindows) return false;
            if (!IsEligibleWindow(handle) || GetWindowTextLength(handle) == 0) return true;
            windows.Add(handle);
            return windows.Count < limit;
        }, IntPtr.Zero);
        return windows;
    }

    private static string GetTitle(IntPtr handle)
    {
        var title = new StringBuilder(Math.Clamp(GetWindowTextLength(handle) + 1, 1, 512));
        GetWindowText(handle, title, title.Capacity);
        return title.ToString();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposedResources)
        {
            _disposedResources = true;
            _closing = true;
            AppSettings.SettingsSaved -= OnPrivacyChanged;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            _timer.Dispose();
            foreach (var entry in _entries) entry.Snapshot?.Dispose();
            _entries.Clear();
        }
        base.Dispose(disposing);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect { public int Left, Top, Right, Bottom; }
    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr handle, StringBuilder title, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowLong(IntPtr handle, int index);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr handle, uint command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr handle, out WindowRect area);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr handle, int attribute, out int value, int bytes);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr handle, int command);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr handle, IntPtr dc, uint flags);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowDisplayAffinity(IntPtr handle, out uint affinity);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(
        IntPtr handle, uint message, UIntPtr wParam, IntPtr lParam, uint flags, uint timeout, out UIntPtr result);
}

public static class DeskFlipEngine
{
    private static DeskFlipOverlay? _overlay;
    private static HotkeyManager? _altKeys;
    private static Control? _altOwner;
    private static HotkeyManager? _winKeys;
    private static Control? _winOwner;
    private static DeskFlipReservedShortcuts? _reserved;
    internal static bool ReservedAltEnabled => _reserved?.AltEnabled == true;
    internal static bool ReservedWinEnabled => _reserved?.WinEnabled == true;
    public static bool WinTabEnabled => _winKeys != null || ReservedWinEnabled;
    internal static bool WinTabReverseOnly { get; private set; }
    internal static string LastWinTabAttempt { get; private set; } = "not-attempted";
    internal static string LastAltPairDetail { get; private set; } = "not-attempted";
    internal static string LastWinPairDetail { get; private set; } = "not-attempted";
    public static bool AltTabEnabled => _altKeys != null || ReservedAltEnabled;
    internal static string LastAltTabAttempt { get; private set; } = "not-attempted";
    internal static bool IsAltTabConflict(string attempt) =>
        attempt is "forward-win32-1409" or "reverse-win32-1409";
    private const string ModuleId = "desktop.window-switcher";
    public static bool IsValidStyle(string style) => style is "Flip 3D" or "Thumbnail grid" or "Compact list";
    public static string Style
    {
        get
        {
            try
            {
                var state = OpsisModCore.Read();
                if (state.Options.TryGetValue(ModuleId, out var options) &&
                    options.TryGetValue("style", out var style) && IsValidStyle(style)) return style;
            }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
            { RotatingLogger.Write("DeskFlip preferences: " + ex.Message); }
            return "Flip 3D";
        }
    }

    public static void SetStyle(string style)
    {
        if (!IsValidStyle(style)) throw new ArgumentOutOfRangeException(nameof(style));
        OpsisModCore.SetOption(ModuleId, "style", style);
    }

    internal static string ShortcutStyle(bool win)
    {
        try
        {
            var state = OpsisModCore.Read();
            if (state.Options.TryGetValue(ModuleId, out var options) && options.TryGetValue(win ? "winStyle" : "altStyle", out var style) && IsValidStyle(style)) return style;
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        { RotatingLogger.Write("DeskFlip shortcut preferences: " + ex.Message); }
        return win ? "Flip 3D" : Style;
    }
    internal static void SetShortcutStyle(bool win, string style)
    {
        if (!IsValidStyle(style)) throw new ArgumentOutOfRangeException(nameof(style));
        OpsisModCore.SetOption(ModuleId, win ? "winStyle" : "altStyle", style);
    }

    internal static bool CanOpen() =>
        RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.DesktopHotkeys) &&
        !WindowsUpdateGuard.RequiresReview && !WindowsUpdateGuard.RuntimeHold &&
        !MonitorTopologyService.IsPresentationDisplay();

    internal static void CloseOverlay() => _overlay?.Close();

    // Session-only opt-in. If either native registration fails, release both.
    // This native registration path never installs a hook or modifies Windows shell configuration.
    internal static bool TryEnableAltTab(Control owner)
    {
        if (!HotkeyManager.GlobalKeyboardEnabled) { LastAltTabAttempt = "windows-office-compatibility"; return false; }
        if (!AltTabEnabled) LastAltPairDetail = "not-attempted";
        if (!CanOpen()) { LastAltTabAttempt = "session-policy"; return false; }
        if (owner.IsDisposed || !owner.IsHandleCreated || owner.InvokeRequired)
        { LastAltTabAttempt = "invalid-owner"; return false; }
        if (ReservedAltEnabled) { LastAltTabAttempt = "restore-before-changing-mode"; return false; }
        if (AltTabEnabled)
        {
            bool sameOwner = ReferenceEquals(owner, _altOwner);
            LastAltTabAttempt = sameOwner ? "registered" : "different-owner";
            return sameOwner;
        }
        HotkeyManager? keys = null;
        try
        {
            keys = new HotkeyManager();
            bool forward = keys.RegisterAltTab(false, () => ShowCore(true, 1));
            int forwardError = keys.LastRegistrationError;
            bool reverse = keys.RegisterAltTab(true, () => ShowCore(true, -1));
            int reverseError = keys.LastRegistrationError;
            LastAltPairDetail = $"forward={forwardError}; reverse={reverseError}";
            if (!forward || !reverse)
            { LastAltTabAttempt = !forward ? $"forward-win32-{forwardError}" : $"reverse-win32-{reverseError}"; return false; }
            _altKeys = keys; _altOwner = owner;
            owner.Disposed += OnAltOwnerDisposed;
            owner.HandleDestroyed += OnAltOwnerDisposed;
            AppSettings.SettingsSaved += ReconcileAltTab;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnAltDisplayChanged;
            LastAltTabAttempt = "registered";
            return true;
        }
        catch (Exception ex)
        {
            LastAltTabAttempt = "exception-" + ex.GetType().Name;
            RotatingLogger.Write("DeskFlip Alt+Tab registration: " + ex.GetType().Name);
            if (ReferenceEquals(_altKeys, keys)) DisableAltTab();
            return false;
        }
        finally { if (!ReferenceEquals(_altKeys, keys)) keys?.Dispose(); }
    }

    private static void OnAltOwnerDisposed(object? sender, EventArgs e) => DisableAltTab();
    private static void OnAltDisplayChanged(object? sender, EventArgs e) => ReconcileAltTab();
    internal static void ReconcileAltTab()
    {
        var owner = _altOwner;
        if (owner == null || owner.IsDisposed) return;
        if (owner.InvokeRequired)
        {
            try { owner.BeginInvoke((Action)ReconcileAltTab); } catch (InvalidOperationException) { }
            return;
        }
        if (!CanOpen()) DisableAltTab();
    }

    internal static void DisableAltTab()
    {
        var keys = _altKeys; _altKeys = null;
        if (_reserved != null) _reserved.AltEnabled = false;
        ReleaseReservedIfIdle();
        var owner = _altOwner; _altOwner = null;
        if (owner != null)
        {
            owner.Disposed -= OnAltOwnerDisposed;
            owner.HandleDestroyed -= OnAltOwnerDisposed;
        }
        AppSettings.SettingsSaved -= ReconcileAltTab;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnAltDisplayChanged;
        keys?.Dispose();
        if (_overlay is { IsAltSession: true }) CloseOverlay();
    }

    internal static bool TryEnableWinTab(Control owner, bool reverseOnly = false)
    {
        if (!HotkeyManager.GlobalKeyboardEnabled) { LastWinTabAttempt = "windows-office-compatibility"; return false; }
        if (ReservedWinEnabled) { LastWinTabAttempt = "restore-before-changing-mode"; return false; }
        if (WinTabEnabled)
        {
            bool same = ReferenceEquals(owner, _winOwner) && reverseOnly == WinTabReverseOnly;
            LastWinTabAttempt = same ? (reverseOnly ? "reverse-only-registered" : "registered") : "restore-before-changing-mode";
            return same;
        }
        LastWinPairDetail = "not-attempted";
        if (!CanOpen()) { LastWinTabAttempt = "session-policy"; return false; }
        if (owner.IsDisposed || !owner.IsHandleCreated || owner.InvokeRequired)
        { LastWinTabAttempt = "invalid-owner"; return false; }
        HotkeyManager? keys = null;
        try
        {
            keys = new HotkeyManager();
            // An explicit reverse-only request must never attempt Win+Tab.
            bool forward = reverseOnly || keys.RegisterWinTab(false, () => ShowCore(false, 1, true));
            int forwardError = reverseOnly ? 0 : keys.LastRegistrationError;
            bool reverse = keys.RegisterWinTab(true, () => ShowCore(false, -1, true));
            int reverseError = keys.LastRegistrationError;
            LastWinPairDetail = reverseOnly ? $"forward=not-requested; reverse={reverseError}" : $"forward={forwardError}; reverse={reverseError}";
            if (!forward || !reverse)
            { LastWinTabAttempt = !forward ? $"forward-win32-{forwardError}" : $"reverse-win32-{reverseError}"; return false; }
            _winKeys = keys; _winOwner = owner; WinTabReverseOnly = reverseOnly;
            owner.Disposed += OnWinOwnerDisposed;
            owner.HandleDestroyed += OnWinOwnerDisposed;
            AppSettings.SettingsSaved += ReconcileWinTab;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnWinDisplayChanged;
            LastWinTabAttempt = reverseOnly ? "reverse-only-registered" : "registered";
            return true;
        }
        catch (Exception ex)
        {
            LastWinTabAttempt = "exception-" + ex.GetType().Name;
            if (ReferenceEquals(_winKeys, keys)) DisableWinTab();
            return false;
        }
        finally { if (!ReferenceEquals(_winKeys, keys)) keys?.Dispose(); }
    }

    private static void OnWinOwnerDisposed(object? sender, EventArgs e) => DisableWinTab();
    private static void OnWinDisplayChanged(object? sender, EventArgs e) => ReconcileWinTab();
    internal static void ReconcileWinTab()
    {
        var owner = _winOwner;
        if (owner == null || owner.IsDisposed) return;
        if (owner.InvokeRequired)
        {
            try { owner.BeginInvoke((Action)ReconcileWinTab); } catch (InvalidOperationException) { }
            return;
        }
        if (!CanOpen()) DisableWinTab();
    }
    internal static void DisableWinTab()
    {
        var keys = _winKeys; _winKeys = null; WinTabReverseOnly = false;
        if (_reserved != null) _reserved.WinEnabled = false;
        ReleaseReservedIfIdle();
        var owner = _winOwner; _winOwner = null;
        if (owner != null)
        {
            owner.Disposed -= OnWinOwnerDisposed;
            owner.HandleDestroyed -= OnWinOwnerDisposed;
        }
        AppSettings.SettingsSaved -= ReconcileWinTab;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnWinDisplayChanged;
        keys?.Dispose();
        if (_overlay is { IsWinSession: true }) CloseOverlay();
    }
    internal static bool TryEnableReservedTab(Control owner, bool win)
    {
        if (!HotkeyManager.GlobalKeyboardEnabled) return false;
        if (!CanOpen() || owner.IsDisposed || !owner.IsHandleCreated || owner.InvokeRequired) return false;
        if (win ? WinTabEnabled : AltTabEnabled) return false; // explicit restore first
        try
        {
            _reserved ??= new DeskFlipReservedShortcuts((isWin, direction) =>
            {
                if (!CanOpen()) { RestoreWindowsShortcuts(); return; }
                ShowCore(!isWin, direction, isWin);
            });
            if (win)
            {
                _winOwner = owner;
                owner.Disposed += OnWinOwnerDisposed;
                owner.HandleDestroyed += OnWinOwnerDisposed;
                AppSettings.SettingsSaved += ReconcileWinTab;
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnWinDisplayChanged;
                _reserved.WinEnabled = true;
                LastWinTabAttempt = "experimental-remap-installed";
                LastWinPairDetail = "not-native-registration";
            }
            else
            {
                _altOwner = owner;
                owner.Disposed += OnAltOwnerDisposed;
                owner.HandleDestroyed += OnAltOwnerDisposed;
                AppSettings.SettingsSaved += ReconcileAltTab;
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnAltDisplayChanged;
                _reserved.AltEnabled = true;
                LastAltTabAttempt = "experimental-remap-installed";
                LastAltPairDetail = "not-native-registration";
            }
            return true;
        }
        catch (Exception ex)
        {
            RotatingLogger.Write("DeskFlip optional remap installation failed: " + ex.GetType().Name);
            if (win) DisableWinTab(); else DisableAltTab();
            return false;
        }
    }

    private static void ReleaseReservedIfIdle()
    {
        if (_reserved is { AltEnabled: false, WinEnabled: false } old)
        {
            _reserved = null;
            old.Dispose();
        }
    }
    internal static void RestoreWindowsShortcuts()
    {
        try { DisableAltTab(); } finally { DisableWinTab(); }
    }

    public static void Show() => ShowCore(false, 1);
    // Explicit Aero card action, uses the same privacy policy and overlay owner.
    // Does not rewrite the saved DeskFlip style or acquire any reserved hotkey.
    internal static void ShowAeroFlip()
    {
        CloseOverlay();
        ShowCore(false,1,styleOverride:"Flip 3D");
    }
    internal static void ShowReverse() => ShowCore(false, -1);
    internal const Keys ReverseShortcutKey = Keys.J;

    private static void ShowCore(bool altSession, int direction, bool winSession = false, string? styleOverride = null)
    {
        if (!CanOpen())
        {
            CloseOverlay();
            if (altSession) DisableAltTab();
            if (winSession) DisableWinTab();
            return;
        }
        if (_overlay is { IsDisposed: false } existing && (existing.IsAltSession != altSession || existing.IsWinSession != winSession)) CloseOverlay();
        if (_overlay is { IsDisposed: false } shown)
        {
            shown.Activate();
            shown.MoveSelection(direction);
            return;
        }
        var overlay = new DeskFlipOverlay(styleOverride ?? (winSession ? ShortcutStyle(true) : altSession ? ShortcutStyle(false) : Style), altSession, direction, winSession: winSession);
        if (!overlay.HasWindows) { overlay.Dispose(); if (altSession) DisableAltTab(); if (winSession) DisableWinTab(); return; }
        _overlay = overlay;
        overlay.FormClosed += (_, _) => { if (ReferenceEquals(_overlay, overlay)) _overlay = null; };
        try { overlay.Show(); }
        catch { if (ReferenceEquals(_overlay, overlay)) _overlay = null; overlay.Dispose(); if (altSession) DisableAltTab(); if (winSession) DisableWinTab(); throw; }
    }
}
