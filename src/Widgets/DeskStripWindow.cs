using MotionDesk.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace MotionDesk.Widgets
{
    /// <summary>Ρυθμίσεις του DeskStrip (αποθηκεύονται μαζί με τα καρφιτσωμένα στο deskstrip\config.json).</summary>
    public sealed class DeskStripSettings
    {
        public List<string> Paths { get; set; } = new();
        /// <summary>Ids of Opsis-family apps already offered for automatic pinning (an app the user unpins stays unpinned).</summary>
        public List<string> AutoPinnedFamily { get; set; } = new();
        /// <summary>Monitor-specific pinned icon ordering (the base list remains the canonical membership).</summary>
        public Dictionary<string, List<string>> MonitorPinnedOrder { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Named launch groups: absolute app paths in exact user-specified start order.</summary>
        public Dictionary<string, List<string>> LaunchGroups { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public bool StartEnabled { get; set; }
        public DockPosition Position { get; set; } = DockPosition.Bottom;
        public bool AutoHide { get; set; } = false;
        public int IconSize { get; set; } = 44;               // 28..72
        public int LabelFontScalePercent { get; set; } = 100; // dock tooltip and window titles, independent from cards
        public bool Magnify { get; set; } = true;
        public bool ShowRunning { get; set; } = true;          // τρέχουσες (μη καρφιτσωμένες) εφαρμογές στο dock
        public string? Monitor { get; set; }
        public bool OnlyLocalWindows { get; set; }
        public bool AllMonitors { get; set; }
        public bool HideOnFullscreen { get; set; } = true;
        public bool ShowPreviews { get; set; } = true;
        public bool ShowWorkspaceLabel { get; set; } = false; // small live badge after the icons         // προεπισκόπηση παραθύρου στο hover
    }

    // "DeskStrip" — dock εφαρμογών του Opsis: καρφιτσωμένες + ΤΡΕΧΟΥΣΕΣ εφαρμογές με ένδειξη
    // ενεργού παραθύρου, μεγέθυνση στο hover, προεπισκόπηση παραθύρου (DWM thumbnail), auto-hide από οποιαδήποτε ακμή,
    // μενού δεξιού κλικ (άνοιγμα, διαχειριστής, τοποθεσία αρχείου, κλείσιμο, pin), σύρσιμο για αναδιάταξη και απόθεση αρχείων.
    // ΕΝΑ custom-painted παράθυρο (όχι ένα control ανά εικονίδιο): ένας μόνο animation timer που τρέχει ΜΟΝΟ όσο υπάρχει κίνηση.
    // Σε "Low" hardware tier: χωρίς μεγέθυνση/προεπισκοπήσεις και πιο αραιό polling — για αδύναμα συστήματα.
    public sealed class DeskStripWindow : Form
    {
        // ---- δεδομένα ---------------------------------------------------------------------------------------------
        private sealed class Item
        {
            public string Key = "";                 // διαδρομή καρφιτσώματος ή exe διαδρομή
            public string Display = "";
            public string? Target;                  // πραγματικό exe (λύνει .lnk)
            public bool Pinned;
            public List<IntPtr> Windows = new();
            public Bitmap? Icon;
            public bool OwnsIcon; // WindowIcon creates a bitmap; IconFor returns a shared cached bitmap.
            public double Scale = 1, Entrance = 1;
            public double Dot;                      // 0..1 fade της ένδειξης
            public bool Active;
            public string Title = "";
        }

        private readonly DeskStripSettings _s;
        private readonly string? _screenOverride;
        private int _displayIconSize;
        private string _workspaceLabel = "";
        internal event Action<DeskStripWindow>? SettingsChanged;
        private readonly List<Item> _items = new();
        private readonly Dictionary<string, string?> _lnkCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Bitmap?> _iconCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _pendingEntrance = new(StringComparer.OrdinalIgnoreCase);

        private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 350 };
        private readonly System.Windows.Forms.Timer _pollTimer;                 // τρέχουσες εφαρμογές + ενεργό παράθυρο
        private readonly System.Windows.Forms.Timer _animTimer = new();         // μόνο όσο υπάρχει κίνηση
        private readonly System.Windows.Forms.Timer _hideTimer = new() { Interval = 120 };
        private readonly System.Windows.Forms.Timer _hoverTimer = new() { Interval = 380 };
        private DockPopup? _popup;

        private PointF? _mouse;
        private double _scrollOffset;
        private int _hoverIndex = -1;
        private int _dropIndex = -1;
        private Point _dragStart;
        internal readonly record struct PointerTarget(string? Key,int Direction,MouseButtons Button);
        private PointerTarget? _pressedTarget;
        private long? _lastDragScroll;
        private bool _sourceDragActive;
        private bool _shown, _hiddenByAutoHide, _hiddenByFullscreen;
        private long _lastInside = Environment.TickCount64;
        private Point _slideFrom, _slideTo; private double _slideT = 1;
        private bool _dragActive, _contextOpen;
        private ContextMenuStrip? _activeContextMenu;
        // A single launch-group operation across the primary dock and its mirrors.
        private static System.Threading.CancellationTokenSource? _activeLaunchGroup;
        private System.Threading.CancellationTokenSource? _ownedLaunchGroup;

        private const string ReorderFormat = "application/x-opsis-deskstrip-item";
        private bool Low => PerformanceProfile.ForFeature(PerfFeature.DeskStrip).Tier == HardwareTier.Low;
        private Screen DockScreen => Screen.AllScreens.FirstOrDefault(screen => string.Equals(screen.DeviceName,(_screenOverride ?? _s.Monitor),StringComparison.OrdinalIgnoreCase))
            ?? Screen.PrimaryScreen ?? Screen.AllScreens[0];
        private bool MirrorPresent => DeskStripEdge.MirrorPresent(_screenOverride,Screen.AllScreens.Select(s=>s.DeviceName));
        private bool EligibleGlassSurface => !Low && DesktopMaterials.Get(DesktopSurface.DeskStrip).Mode != "Solid";
        private bool WantsGpu => EligibleGlassSurface &&
#if SIGNATURE_COMPOSITION_PREVIEW
            GlassService.Enabled;
        private GlassPaneBinder? _signaturePane;
#else
            GlassService.Manager != null;
#endif
        private int MaterialRadius => DesktopMaterials.Get(DesktopSurface.DeskStrip) is { UsesCustom: true } style ? style.Radius : 20;
        private bool Vertical => _s.Position is DockPosition.Left or DockPosition.Right;
        private double Cell => _s.IconSize * 1.32;
        private double MaxScale => _s.Magnify && !Low ? 1.5 : 1.0;
        private const int Pad = 10, IndicatorSpace = 12, Gap = 10;

        // 2.6.0 GPU glass: when on, this window is a LAYERED per-pixel-alpha window that only draws icons / dots (transparent background); the glass itself is a pane of
        // Opsis.Glass directly below it (real transparency, live refraction of what is behind). When off or unavailable everything is as before (DWM blur).
        private bool _wantGpu;
        private Action? _glassPolicyHandler;
        private Action? _lookHandler;
        private bool _dockResourcesReleased, _visualResourcesReleased;
        private bool _skipPersistenceAfterRestore;
        internal void SuppressPersistenceAfterRestore()
        {
            _skipPersistenceAfterRestore=true;
            if(!_dockResourcesReleased)_saveTimer.Stop();
        }
        private int _policyRefreshQueued;
        private int _glassPane = -1;
        private LayeredSurface? _layered;
        private bool _layeredDirty;
        private readonly System.Windows.Forms.Timer _layeredTimer = new() { Interval = 8 };

        public DeskStripWindow() : this(null, null) { }

        internal DeskStripWindow(DeskStripSettings? shared, string? screenOverride)
        {
            _s = shared ?? new DeskStripSettings();
            _screenOverride = screenOverride;
            _wantGpu = WantsGpu;
            MotionDesk.UI.Flicker.Attach(this);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.FromArgb(20, 20, 20);
            AllowDrop = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); try { SaveState(); } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { RotatingLogger.Write("DeskStrip save: "+ex.Message); } };
            _layeredTimer.Tick += (_, _) => { if (_layeredDirty) RepaintLayered(); else _layeredTimer.Stop(); };
            _animTimer.Interval = PerformanceProfile.ForFeature(PerfFeature.DeskStrip).DeskStripAnimationMs;
            _animTimer.Tick += (_, _) => AnimateStep();
            _pollTimer = new System.Windows.Forms.Timer { Interval = PerformanceProfile.ForFeature(PerfFeature.DeskStrip).DeskStripPollMs };
            _pollTimer.Tick += (_, _) =>
            {
                var budget = PerformanceProfile.ForFeature(PerfFeature.DeskStrip);
                _pollTimer.Interval = budget.DeskStripPollMs;
                _animTimer.Interval = budget.DeskStripAnimationMs;
                PollTick(); UpdateWorkspaceLabel();
            };
            _hideTimer.Tick += (_, _) => AutoHideTick();
            _hoverTimer.Tick += (_, _) => { _hoverTimer.Stop(); ShowPopupForHover(); };

            if (shared == null) LoadState();
            _hiddenByAutoHide = _s.AutoHide;
            _displayIconSize = _s.IconSize;
            SyncItems();
            UpdateWorkspaceLabel();
            ApplyLayout(animate: false);
            _pollTimer.Start();
            if (_s.AutoHide) _hideTimer.Start();
            _shown = true;

            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnScreenChanged;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnScreenChanged;
            _lookHandler = () =>
            {
                if (!IsHandleCreated || IsDisposed || Disposing || _dockResourcesReleased) return;
                try
                {
                    BeginInvoke(() =>
                    {
                        if (IsDisposed || Disposing || _dockResourcesReleased) return;
                        RefreshMaterial(); ApplyLayout(animate: false); Invalidate();
                    });
                }
                catch (InvalidOperationException) { }
            };
            _glassPolicyHandler = () =>
            {
                if (IsDisposed || Disposing || !IsHandleCreated || Interlocked.Exchange(ref _policyRefreshQueued, 1) != 0) return;
                try { BeginInvoke(() => { Interlocked.Exchange(ref _policyRefreshQueued, 0); if (!IsDisposed && !Disposing) RefreshMaterial(); }); }
                catch (InvalidOperationException) { Interlocked.Exchange(ref _policyRefreshQueued, 0); }
            };
            GlassService.PolicyChanged += _glassPolicyHandler;
            MotionDesk.UI.ThemeManager.Changed += _lookHandler; MotionDesk.UI.ThemeManager.Repainted += _lookHandler;
            FormClosed += (_, _) => ReleaseDockResources();
        }

        public DeskStripSettings Settings => _s;
        public IReadOnlyList<string> PinnedApps => _s.Paths;
        private IReadOnlyList<string> PinnedForThisMonitor()
        {
            var name = DockScreen.DeviceName;
            if (!_s.MonitorPinnedOrder.TryGetValue(name, out var order) || order == null) return _s.Paths;
            var valid = _s.Paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
            return order.Where(valid.Contains).Distinct(StringComparer.OrdinalIgnoreCase)
                .Concat(_s.Paths.Where(path => !order.Contains(path, StringComparer.OrdinalIgnoreCase))).ToList();
        }
        private const string SearchPrefix = "opsis://search/";
        internal static bool IsPinnedSearch(string path) => path.StartsWith(SearchPrefix, StringComparison.OrdinalIgnoreCase);
        private static string SearchQuery(string path) => Uri.UnescapeDataString(path[SearchPrefix.Length..]);

        /// <summary>Αλλαγή ρυθμίσεων από το UI: εφαρμόζεται αμέσως και αποθηκεύεται.</summary>
        public void UpdateSettings(Action<DeskStripSettings> change)
        {
            if (_dockResourcesReleased || RuntimeSessionPolicy.IsTerminating) return;
            var oldPos = _s.Position;
            change(_s);
            _s.IconSize = Math.Clamp(_s.IconSize, 28, 72);
            _s.LabelFontScalePercent = Math.Clamp(_s.LabelFontScalePercent, 85, 150);
            _popup?.HidePopup(); _popup?.Dispose(); _popup = null; // re-create with new font size on next hover
            _s.Paths = _s.Paths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            // Keep per-monitor order lists bounded to installed/pinned app ids.
            foreach (var monitor in _s.MonitorPinnedOrder.Keys.ToArray())
                _s.MonitorPinnedOrder[monitor] = _s.MonitorPinnedOrder[monitor]
                    .Where(path => _s.Paths.Contains(path, StringComparer.OrdinalIgnoreCase)).Take(300).ToList();
            ApplySharedSettings(animate: oldPos == _s.Position);
            QueueSave();
        }

        internal void ApplySharedSettings(bool animate = false)
        {
            if (_displayIconSize != _s.IconSize)
            {
                ReleaseItemIcons();
                foreach (var b in _iconCache.Values) b?.Dispose();
                _iconCache.Clear();
                _displayIconSize = _s.IconSize;
            }
            if (_s.AutoHide && !_hideTimer.Enabled)
            {
                _hiddenByAutoHide = true;
                _lastInside = Environment.TickCount64;
                _hideTimer.Start();
            }
            else if (!_s.AutoHide)
            {
                _hideTimer.Stop();
                _hiddenByAutoHide = false;
            }
            SyncItems();
            UpdateWorkspaceLabel();
            ApplyLayout(animate);
            UpdateDockVisibility();
        }

        internal void OpenDock()
        {
            // Create the native window even when starting hidden so Close releases the strip.
            _ = Handle;
            _hiddenByFullscreen = _s.HideOnFullscreen && AppActivity.IsFullscreenOn(DockScreen);
            UpdateDockVisibility();
        }

        private void UpdateDockVisibility()
        {
            if (!MirrorPresent || _hiddenByAutoHide || _hiddenByFullscreen)
            {
                _pressedTarget=null;
                HidePopup();
                _mouse = null;
                _hoverIndex = -1;
                _animTimer.Stop();
                if (Visible) Hide();
            }
            else if (!Visible)
            {
                ApplyLayout(animate: false);
                if(!MirrorPresent)return;
                _lastInside=Environment.TickCount64;
                Show();
                StartAnim();
            }
        }

        private void OnScreenChanged(object? sender, EventArgs e)
        {
            if (!IsHandleCreated || IsDisposed || Disposing || _dockResourcesReleased) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed || Disposing || _dockResourcesReleased) return;
                    MotionDesk.Services.HangTrace.Mark("DeskStrip.ApplyLayout: start");
                    ApplyLayout(animate: false);
                    UpdateDockVisibility();
                    MotionDesk.Services.HangTrace.Mark("DeskStrip.ApplyLayout: done");
                }));
            }
            catch (InvalidOperationException) { }
        }

        // ---- ανίχνευση παραθύρων ----------------------------------------------------------------------------------
        private int _familyCheck;

        /// <summary>Pins the installed Opsis-family apps (suite/apps.json) once each. Cheap: a handful of File.Exists, run at start and then about once a minute.</summary>
        private void AutoPinFamily()
        {
            try
            {
                var offered = new HashSet<string>(_s.AutoPinnedFamily, StringComparer.OrdinalIgnoreCase);
                var found = FamilyApp.AutoPinCandidates(FamilyApp.Load(), offered, a => a.InstalledPath);
                if (found.Count == 0) return;
                foreach (var (id, path) in found)
                {
                    _s.AutoPinnedFamily.Add(id);
                    if (!_s.Paths.Contains(path, StringComparer.OrdinalIgnoreCase)) { _s.Paths.Add(path); _pendingEntrance.Add(path); }
                }
                SyncItems(); ApplyLayout(animate: true); QueueSave();
            }
            catch (Exception) { }
        }

        private void PollTick()
        {
            if (_dockResourcesReleased || RuntimeSessionPolicy.IsTerminating) return;
            if(!MirrorPresent){UpdateDockVisibility();return;}
            // Mirrors share the primary's membership and receive its SettingsChanged event.
            // Only the primary checks the family catalogue.
            if (_screenOverride == null && _familyCheck++ % 40 == 0) AutoPinFamily();
            RefreshMaterial();
            bool fs = _s.HideOnFullscreen && AppActivity.IsFullscreenOn(DockScreen);
            if (fs != _hiddenByFullscreen)
            {
                _hiddenByFullscreen = fs;
                if (fs && _s.AutoHide) _hiddenByAutoHide = true;
                UpdateDockVisibility();
            }
            if (fs) return;
            if (SyncItems()) ApplyLayout(animate: true);
        }

        /// <summary>Συγχρονίζει τη λίστα (καρφιτσωμένα + τρέχοντα). Επιστρέφει true αν άλλαξε το πλήθος των στοιχείων.</summary>
        private bool SyncItems()
        {
            var windows = _s.ShowRunning || _s.Paths.Count > 0
                ? TaskWindowSnapshot.ReadOrRequest() : Array.Empty<WinApi.AppWindow>();
            var before = _items.Select(item => item.Key).ToArray();
            var previous = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
            foreach (var i in _items) previous[i.Key] = i;
            var list = new List<Item>();

            foreach (var path in PinnedForThisMonitor())
            {
                if (!previous.TryGetValue(path, out var it) || !it.Pinned)
                    it = new Item { Key = path, Pinned = true, Display = Path.GetFileNameWithoutExtension(path), Entrance = _pendingEntrance.Contains(path) ? 0 : 1 };
                it.Target ??= IsPinnedSearch(path) ? null : ResolveTarget(path);
                if (IsPinnedSearch(path)) it.Display = "🔎 " + SearchQuery(path);
                it.Icon ??= IconFor(path);
                it.Windows = new List<IntPtr>();
                list.Add(it);
            }
            // dictionaries instead of a linear search per window (windows x items)
            var pinnedByExe = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
            foreach (var i in list) { if (!i.Pinned) continue; if (i.Target != null) pinnedByExe.TryAdd(i.Target, i); pinnedByExe.TryAdd(i.Key, i); }
            var runningByKey = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
            foreach (var w in windows)
            {
                if (_s.OnlyLocalWindows && Screen.FromHandle(w.Handle).DeviceName != DockScreen.DeviceName) continue;
                pinnedByExe.TryGetValue(w.ExePath, out var pinned);
                if (pinned != null) { pinned.Windows.Add(w.Handle); pinned.Title = w.Title; continue; }
                if (!_s.ShowRunning) continue;
                // Οι UWP εφαρμογές (Αριθμομηχανή, Ρυθμίσεις...) τρέχουν όλες μέσα στο ApplicationFrameHost.exe: κάθε παράθυρο είναι δική του εφαρμογή.
                bool uwp = Path.GetFileName(w.ExePath).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);
                string key = uwp ? w.ExePath + "#" + w.Handle.ToInt64() : w.ExePath;
                runningByKey.TryGetValue(key, out var run);
                if (run == null)
                {
                    if (!previous.TryGetValue(key, out run) || run.Pinned)
                        run = new Item { Key = key, Pinned = false, Target = w.ExePath, Entrance = 0 };
                    run.Display = uwp ? w.Title : Path.GetFileNameWithoutExtension(w.ExePath);
                    run.Windows = new List<IntPtr>();
                    if (run.Icon == null)
                    {
                        if (uwp)
                        {
                            run.Icon = WinApi.WindowIcon(w.Handle);
                            run.OwnsIcon = run.Icon != null;
                        }
                        run.Icon ??= IconFor(w.ExePath);
                        if (!uwp && run.Icon == null)
                        {
                            run.Icon = WinApi.WindowIcon(w.Handle);
                            run.OwnsIcon = run.Icon != null;
                        }
                    }
                    list.Add(run); runningByKey[key] = run;
                }
                run.Windows.Add(w.Handle); run.Title = w.Title;
            }
            _pendingEntrance.Clear();
            var retained = list.ToHashSet();
            foreach (var removed in _items.Where(item => !retained.Contains(item)))
                ReleaseItemIcon(removed);
            _items.Clear(); _items.AddRange(list);
            PruneIconCaches();
            UpdateActiveFlags();
            bool changed=!before.SequenceEqual(_items.Select(item=>item.Key),StringComparer.OrdinalIgnoreCase);
            if(changed)
            {
                // A pointer press must not migrate to a new item after a poll,
                // or let the old hover preview refer to another window.
                _pressedTarget=null;
                _hoverIndex=-1;
                _mouse=null;
                HidePopup();
            }
            return changed;
        }

        private static void ReleaseItemIcon(Item item)
        {
            if (item.OwnsIcon) item.Icon?.Dispose();
            item.OwnsIcon = false;
            item.Icon = null;
        }

        private void ReleaseItemIcons()
        {
            foreach (var item in _items) ReleaseItemIcon(item);
        }

        // Cache only current dock items and their launch targets. The cache owns
        // these bitmaps; don't dispose any image still referenced by a current item.
        private void PruneIconCaches()
        {
            var keys = _items.SelectMany(item => new[] { item.Key, item.Target })
                .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            var liveIcons = _items.Select(item => item.Icon).OfType<Bitmap>().ToHashSet();
            foreach (var key in _iconCache.Keys.Where(key => !keys.Contains(key)).ToArray())
            {
                var bitmap = _iconCache[key];
                if (bitmap != null && liveIcons.Contains(bitmap)) continue;
                _iconCache.Remove(key);
                bitmap?.Dispose();
            }
            var pinned = _s.Paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var key in _lnkCache.Keys.Where(key => !pinned.Contains(key)).ToArray())
                _lnkCache.Remove(key);
        }

        private static bool SameApp(Item item, string exe) =>
            string.Equals(item.Target, exe, StringComparison.OrdinalIgnoreCase) || string.Equals(item.Key, exe, StringComparison.OrdinalIgnoreCase);

        private void UpdateActiveFlags()
        {
            IntPtr fg = WinApi.GetForegroundWindow();
            bool changed = false;
            foreach (var i in _items)
            {
                bool active = i.Windows.Contains(fg);
                double target = i.Windows.Count > 0 ? 1 : 0;
                if (active != i.Active || Math.Abs(i.Dot - target) > 0.01) { i.Active = active; changed = true; }
            }
            if (changed) StartAnim();
        }

        private string? ResolveTarget(string path)
        {
            if (_lnkCache.TryGetValue(path, out var cached)) return cached;
            string? target = path;
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                target = null;
                try
                {
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                    dynamic lnk = shell.CreateShortcut(path);
                    string t = lnk.TargetPath;
                    if (!string.IsNullOrWhiteSpace(t)) target = t;
                }
                catch (Exception) { }
            }
            _lnkCache[path] = target;
            return target;
        }

        // ---- εικονίδια --------------------------------------------------------------------------------------------
        private Bitmap? IconFor(string path)
        {
            if (_iconCache.TryGetValue(path, out var c)) return c;
            if (IsPinnedSearch(path))
            {
                var icon = new Bitmap(64, 64);
                using (var g = Graphics.FromImage(icon))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using var pen = new Pen(Color.White, 5);
                    g.DrawEllipse(pen, 10, 9, 32, 32);
                    g.DrawLine(pen, 38, 38, 56, 56);
                }
                return _iconCache[path] = icon;
            }
            Bitmap? bmp = null;
            try
            {
                int size = Math.Max(64, (int)(_s.IconSize * 1.6));
                string source = path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? (ResolveTarget(path) ?? path) : path;
                if (File.Exists(source) && (source.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || source.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)))
                {
                    using var big = Icon.ExtractIcon(source, 0, size);
                    if (big != null) bmp = big.ToBitmap();
                }
                if (bmp == null && (File.Exists(path) || Directory.Exists(path)))
                {
                    using var ic = Icon.ExtractAssociatedIcon(path);
                    if (ic != null) bmp = ic.ToBitmap();
                }
            }
            catch (Exception) { }
            _iconCache[path] = bmp;
            return bmp;
        }

        // ---- διάταξη ----------------------------------------------------------------------------------------------
        private int SeparatorIndex() => _items.FindLastIndex(i => i.Pinned) + 1;      // πρώτο μη καρφιτσωμένο
        private bool HasSeparator => _items.Any(i => i.Pinned) && _items.Any(i => !i.Pinned);

        private const int WorkspaceBadgeWidth = 112;
        private double AxisLength() => Pad * 2 + _items.Count * Cell + (HasSeparator ? Gap : 0)
            + (_s.ShowWorkspaceLabel ? WorkspaceBadgeWidth : 0);

        private void UpdateWorkspaceLabel()
        {
            if (!_s.ShowWorkspaceLabel) { _workspaceLabel = ""; return; }
            var current = VirtualWorkspaces.CurrentDesktop();
            var ids = VirtualWorkspaces.DesktopIds();
            var index = Array.IndexOf(ids, current);
            string label = current == Guid.Empty ? "Workspace" :
                VirtualWorkspaces.Name(current) ?? $"Desktop {(index >= 0 ? index + 1 : 1)}";
            if (string.Equals(label, _workspaceLabel, StringComparison.Ordinal)) return;
            _workspaceLabel = label;
            if (IsHandleCreated && !IsDisposed) Invalidate();
        }
        private double Thickness() => Pad + _s.IconSize * MaxScale + IndicatorSpace + Pad;

        internal DeskStripEdge.AxisViewport ScrollViewport =>
            DeskStripEdge.Viewport(AxisLength(),Vertical?Height:Width,_scrollOffset);

        private double CenterOf(int i)
        {
            double c = Pad + Cell * (i + 0.5);
            if (HasSeparator && i >= SeparatorIndex()) c += Gap;
            return ScrollViewport.Position(c);
        }

        private Rectangle TargetBounds(Rectangle area) =>
            DeskStripEdge.FitDock(area,_s.Position,(int)Math.Ceiling(Math.Max(Cell*2+Pad*2,AxisLength())),(int)Thickness());

        private void UpdateScrollDescription()
        {
            var view=ScrollViewport;
            AccessibleName="DeskStrip";
            AccessibleDescription=view.Overflow
                ? $"Scroll dock with arrows or wheel / Κύλιση με βέλη ή ροδέλα · {view.Offset/view.MaxOffset:P0}"
                : "All dock items fit / Όλα τα στοιχεία χωρούν";
        }

        internal bool ScrollItems(int direction) => ScrollItemsCore(direction,false);

        private bool ScrollItemsCore(int direction,bool duringDrag)
        {
            if(_dockResourcesReleased||(!duringDrag&&(_dragActive||_sourceDragActive))||
                _contextOpen||direction==0||!MirrorPresent||RuntimeSessionPolicy.IsTerminating)return false;
            var view=ScrollViewport;
            if(!view.Overflow)return false;
            double offset=Math.Clamp(view.Offset+Math.Sign(direction)*Cell*3,0,view.MaxOffset);
            if(Math.Abs(offset-view.Offset)<.01)return false;
            _scrollOffset=offset;
            _hoverIndex=-1;_mouse=null;_pressedTarget=null;_dropIndex=-1;
            HidePopup();
            UpdateScrollDescription();
            Invalidate();
            StartAnim();
            return true;
        }

        // Reserve requested bounds even when auto-hidden. During an animated
        // move reserve the swept rectangle as well, so the existing taskbar
        // refresh cannot place an overlay in the dock's path.
        internal Rectangle TaskbarReservation
        {
            get
            {
                if(!MirrorPresent)return Rectangle.Empty;
                var target = TargetBounds(DockScreen.WorkingArea);
                return Visible ? Rectangle.Union(Bounds, target) : target;
            }
        }

        private void ApplyLayout(bool animate)
        {
            if(!MirrorPresent){UpdateDockVisibility();return;}
            var r = TargetBounds(DockScreen.WorkingArea);
            // Yield existing bars before any visible movement, not one tick
            // after overlap. The existing bar timer will resolve placement.
            ShellAuthorityManager.YieldToDock(Visible ? Rectangle.Union(Bounds, r) : r);
            if(Size!=r.Size||Location!=r.Location)_pressedTarget=null;
            Size = r.Size;
            var view=ScrollViewport;
            if(Math.Abs(view.Offset-_scrollOffset)>.01)
            {
                _scrollOffset=view.Offset;
                _hoverIndex=-1;_mouse=null;_pressedTarget=null;_dropIndex=-1;
                HidePopup();
            }
            UpdateScrollDescription();
            UpdateRegion();
            if (!animate || !_shown || !IsHandleCreated || !Visible) { _slideT = 1; Location = r.Location; Invalidate(); return; }
            _slideFrom = Location; _slideTo = r.Location; _slideT = 0;
            StartAnim();
        }

        private void UpdateRegion()
        {
            if (_wantGpu) { Region = null; return; }   // the alpha of the layered window and the pane give the rounded shape
            try { using var p = MotionDesk.UI.UiTheme.RoundedPath(new Rectangle(0, 0, Width, Height), MaterialRadius); Region = new Region(p); } catch (Exception) { }
        }

        // ---- animation --------------------------------------------------------------------------------------------
        private void StartAnim() { if (Visible && !_animTimer.Enabled) _animTimer.Start(); }

        private void AnimateStep()
        {
            bool active = false;
            if (_slideT < 1)
            {
                _slideT = Math.Min(1, _slideT + (Low ? 0.2 : 0.12));
                double e = 1 - Math.Pow(1 - _slideT, 3);
                Location = new Point((int)(_slideFrom.X + (_slideTo.X - _slideFrom.X) * e), (int)(_slideFrom.Y + (_slideTo.Y - _slideFrom.Y) * e));
                active = true;
            }
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                double target = TargetScale(i);
                if (Math.Abs(it.Scale - target) > 0.004) { it.Scale += (target - it.Scale) * (Low ? 0.5 : 0.35); active = true; } else it.Scale = target;
                if (it.Entrance < 1) { it.Entrance = Math.Min(1, it.Entrance + 0.12); active = true; }
                double dot = it.Windows.Count > 0 ? 1 : 0;
                if (Math.Abs(it.Dot - dot) > 0.02) { it.Dot += (dot - it.Dot) * 0.3; active = true; } else it.Dot = dot;
            }
            Invalidate();
            if (!active && _mouse == null) _animTimer.Stop();
        }

        private double TargetScale(int i)
        {
            if (_mouse == null || MaxScale <= 1.0) return 1;
            double axis = Vertical ? _mouse.Value.Y : _mouse.Value.X;
            if(!ScrollViewport.Contains(axis))return 1;
            double d = axis - CenterOf(i), sigma = Cell * 1.05;
            return 1 + (MaxScale - 1) * Math.Exp(-(d * d) / (2 * sigma * sigma));
        }

        // ---- auto-hide --------------------------------------------------------------------------------------------
        private void AutoHideTick()
        {
            if (_dockResourcesReleased || RuntimeSessionPolicy.IsTerminating || !_s.AutoHide) return;
            if(!MirrorPresent){UpdateDockVisibility();return;}
            if(_hiddenByFullscreen)return;
            var p=Cursor.Position;
            var screen=DockScreen;
            var area=screen.WorkingArea;
            var shown=TargetBounds(area);
            bool atEdge=DeskStripEdge.RevealArea(area,shown,_s.Position).Contains(p);
            long now=Environment.TickCount64;
            if(_hiddenByAutoHide)
            {
                if(!atEdge)return;
                // Do not wait for the slower existing poll to notice fullscreen.
                if(_s.HideOnFullscreen&&AppActivity.IsFullscreenOn(screen))
                { _hiddenByFullscreen=true;UpdateDockVisibility();return; }
                _hiddenByAutoHide=false;
                _lastInside=now;
                UpdateDockVisibility();
                return;
            }
            bool inside=Bounds.Contains(p)||DeskStripEdge.KeepAliveArea(area,shown,_s.Position).Contains(p);
            bool popup=_popup is { Visible:true };
            if(inside||popup||_contextOpen||_dragActive||_sourceDragActive)_lastInside=now;
            else if(DeskStripEdge.ShouldHide(inside,popup,_contextOpen,_dragActive||_sourceDragActive,now,_lastInside))
            {
                _hiddenByAutoHide=true;
                UpdateDockVisibility();
            }
        }

        // ---- hit-testing ------------------------------------------------------------------------------------------
        internal int HitTest(Point p)
        {
            double axis = Vertical ? p.Y : p.X;
            if(!ClientRectangle.Contains(p)||!ScrollViewport.Contains(axis))return -1;
            for (int i = 0; i < _items.Count; i++)
                if (Math.Abs(axis - CenterOf(i)) <= Cell / 2) return i;
            return -1;
        }

        internal int InsertionIndex(Point p)
        {
            double axis = Vertical ? p.Y : p.X;
            if(!ClientRectangle.Contains(p)||!ScrollViewport.Contains(axis))return -1;
            int pinned = _items.Count(i => i.Pinned);
            for (int i = 0; i < pinned; i++) if (axis < CenterOf(i)) return i;
            return pinned;
        }

        // ---- ζωγραφική --------------------------------------------------------------------------------------------
        protected override void OnPaint(PaintEventArgs e) { if (!_wantGpu) PaintStrip(e.Graphics, glass: false); }

        // ---- GPU glass: layered painting ---------------------------------------------------------------------------
        protected override void OnInvalidated(InvalidateEventArgs e)
        {
            base.OnInvalidated(e);
            if (!_wantGpu || !Visible || IsDisposed || Disposing || _dockResourcesReleased) return;
            _layeredDirty = true;
            if (!_layeredTimer.Enabled) _layeredTimer.Start();   // coalesce: at most one repaint per 8 ms
        }

        private void RepaintLayered()
        {
            if (!_wantGpu || !IsHandleCreated || IsDisposed || Disposing || !Visible || Width <= 0 || Height <= 0)
            {
                _layeredDirty = false;
                _layeredTimer.Stop();
                return;
            }
            _layeredDirty = false;
            _layered ??= new LayeredSurface();
            using (var g = _layered.Begin(Width, Height))
            {
#if SIGNATURE_COMPOSITION_PREVIEW
                bool glass = _signaturePane?.HasPane == true;
                if (!glass)
                {
                    // The layered foreground stays readable even when device creation
                    // fails. Do not recreate its HWND on every failed GPU attempt.
                    var material = DesktopMaterials.Get(DesktopSurface.DeskStrip);
                    var fallback = SystemInformation.HighContrast ? SystemColors.Window :
                        material.UsesCustom ? material.Color : Color.FromArgb(24, 26, 34);
                    using var path = MotionDesk.UI.UiTheme.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), MaterialRadius);
                    using var brush = new SolidBrush(Color.FromArgb(255, fallback));
                    g.FillPath(brush, path);
                }
                PaintStrip(g, glass);
#else
                PaintStrip(g, glass: true);
#endif
            }
            _layered.Present(Handle, Location);
        }

        private void SyncGlassPane()
        {
#if SIGNATURE_COMPOSITION_PREVIEW
            if (!_wantGpu || !IsHandleCreated || IsDisposed || Disposing) return;
            if (_signaturePane == null)
            {
                _signaturePane = new GlassPaneBinder(this, 20, () => EligibleGlassSurface, DesktopSurface.DeskStrip, trackPolicyDemand: false);
                _signaturePane.PaneChanged += () =>
                {
                    if (!IsDisposed && !Disposing && IsHandleCreated) Invalidate();
                };
            }
            _signaturePane.Sync();
#else
            if (!_wantGpu || !IsHandleCreated || IsDisposed || Disposing) return;
            if (!Visible)
            {
                if (_glassPane >= 0) GlassService.ExistingManager?.RemovePane(_glassPane);
                _glassPane = -1;
                return;
            }
            var m = GlassService.Manager;
            if (m == null) return;
            if (_glassPane < 0) _glassPane = m.AddPane(Bounds, MotionDesk.Services.GlassService.Style(20, DesktopSurface.DeskStrip), clickThrough: true);
            else { m.MovePane(_glassPane, Location); m.ResizePane(_glassPane, Size); }
            m.PlaceBelow(_glassPane, Handle);
            m.SetPaneVisible(_glassPane, true);
#endif
        }

        protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); if (_wantGpu && Visible && !IsDisposed && !Disposing && !_dockResourcesReleased) { SyncGlassPane(); Invalidate(); } }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (_wantGpu && Visible && !IsDisposed && !Disposing && !_dockResourcesReleased) { SyncGlassPane(); Invalidate(); } }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            GlassService.SetSurfaceDemand(this, Visible && !Disposing && !IsDisposed && EligibleGlassSurface);
            if (!_wantGpu || Disposing || IsDisposed) return;
            SyncGlassPane();
            _layeredDirty = Visible;
            if (Visible) _layeredTimer.Start(); else _layeredTimer.Stop();
        }

        internal void PaintStrip(Graphics g, bool glass)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var material = DesktopMaterials.Get(DesktopSurface.DeskStrip);
            if (!glass)   // with GPU glass the pane below draws the tint, the refraction and the rim
            using (var bgPath = MotionDesk.UI.UiTheme.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), MaterialRadius))
            {
                var color = material.UsesCustom ? Color.FromArgb(Math.Max(Low ? 100 : 10, material.Opacity * 255 / 100), material.Color)
                    : Color.FromArgb(Low ? 215 : 70, 24, 26, 34);
                using var tint = new SolidBrush(color);
                g.FillPath(tint, bgPath);
                using var pen = new Pen(Color.FromArgb(70, 255, 255, 255));
                g.DrawPath(pen, bgPath);
            }

            Color accent = DesktopMaterial.OptionalColor(material.AccentColor, MotionDesk.UI.UiTheme.AccentCyan);
            int size = _s.IconSize;
            double edge = _s.Position switch   // συντεταγμένη της "βάσης" των εικονιδίων στον κάθετο άξονα
            {
                DockPosition.Bottom => Height - Pad - IndicatorSpace,
                DockPosition.Top => Pad + IndicatorSpace,
                DockPosition.Left => Pad + IndicatorSpace,
                _ => Width - Pad - IndicatorSpace,
            };

            var view=ScrollViewport;
            var clipped=g.Save();
            if(view.Overflow)g.SetClip(view.Clip(ClientSize,Vertical),CombineMode.Intersect);
            if (HasSeparator)
            {
                double sx = view.Position(Pad + Cell * SeparatorIndex() + Gap / 2.0);
                using var sep = new Pen(Color.FromArgb(70, 255, 255, 255), 1.5f);
                if (Vertical) g.DrawLine(sep, Pad + 6, (float)sx, Width - Pad - 6, (float)sx);
                else g.DrawLine(sep, (float)sx, Pad + 6, (float)sx, Height - Pad - 6);
            }

            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                double ent = 1 - Math.Pow(1 - it.Entrance, 3);
                double s = it.Scale * ent;
                double px = size * s;
                double c = CenterOf(i);
                if(view.Overflow&&(c+px/2+8<view.Start||c-px/2-8>view.End))continue;
                RectangleF r = _s.Position switch
                {
                    DockPosition.Bottom => new RectangleF((float)(c - px / 2), (float)(edge - px), (float)px, (float)px),
                    DockPosition.Top => new RectangleF((float)(c - px / 2), (float)edge, (float)px, (float)px),
                    DockPosition.Left => new RectangleF((float)edge, (float)(c - px / 2), (float)px, (float)px),
                    _ => new RectangleF((float)(edge - px), (float)(c - px / 2), (float)px, (float)px),
                };

                if (i == _hoverIndex)
                {
                    using var hb = new SolidBrush(Color.FromArgb(38, 255, 255, 255));
                    var hr = RectangleF.Inflate(r, 5, 5);
                    using var hp = MotionDesk.UI.UiTheme.RoundedPath(Rectangle.Round(hr), 11);
                    g.FillPath(hb, hp);
                }
                if (it.Icon != null && px >= 1) g.DrawImage(it.Icon, r);
                else
                {
                    using var fb = new SolidBrush(Color.FromArgb(90, accent));
                    g.FillEllipse(fb, r);
                }

                if (it.Dot > 0.02)
                {
                    int alpha = (int)(235 * it.Dot);
                    PointF center = _s.Position switch
                    {
                        DockPosition.Bottom => new PointF((float)c, Height - Pad + 1),
                        DockPosition.Top => new PointF((float)c, Pad - 1),
                        DockPosition.Left => new PointF(Pad - 1, (float)c),
                        _ => new PointF(Width - Pad + 1, (float)c),
                    };
                    float w = it.Active ? 16 : 5, h = 4;
                    var ir = Vertical ? new RectangleF(center.X - h / 2, center.Y - w / 2, h, w) : new RectangleF(center.X - w / 2, center.Y - h / 2, w, h);
                    using var db = new SolidBrush(Color.FromArgb(alpha, it.Active ? accent : Color.FromArgb(230, 230, 235)));
                    using var dp = MotionDesk.UI.UiTheme.RoundedPath(Rectangle.Round(ir), 2);
                    g.FillPath(db, dp);
                    if (it.Windows.Count > 1)
                    {
                        using var cf = new Font("Segoe UI", 7f, FontStyle.Bold);
                        using var cb = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255));
                        var rect = Vertical ? new RectangleF(r.Right - 4, r.Top - 2, 14, 12) : new RectangleF(r.Right - 8, r.Top - 4, 14, 12);
                        g.DrawString(it.Windows.Count.ToString(), cf, cb, rect);
                    }
                }
            }

            if (_s.ShowWorkspaceLabel)
            {
                var badgeOrigin = (float)view.Position(Pad + _items.Count * Cell + (HasSeparator ? Gap : 0));
                var rect = Vertical
                    ? new Rectangle(3, (int)badgeOrigin + 4, Width - 6, WorkspaceBadgeWidth - 8)
                    : new Rectangle((int)badgeOrigin + 4, 3, WorkspaceBadgeWidth - 8, Height - 6);
                using var badgeFill = new SolidBrush(Color.FromArgb(glass ? 115 : 65, accent));
                using var outline = MotionDesk.UI.UiTheme.RoundedPath(rect, 9);
                g.FillPath(badgeFill, outline);
                using var font = new Font("Segoe UI", Math.Max(8, _s.IconSize / 6f), FontStyle.Regular);
                TextRenderer.DrawText(g, _workspaceLabel, font, rect, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            }

            if (_dropIndex >= 0)   // δείκτης σημείου απόθεσης κατά το σύρσιμο
            {
                int pinnedCount = _items.Count(i => i.Pinned);
                double pos = _dropIndex < pinnedCount ? CenterOf(_dropIndex) - Cell / 2 : (pinnedCount > 0 ? CenterOf(pinnedCount - 1) + Cell / 2 : view.Position(Pad));
                using var dp = new Pen(accent, 3f);
                if (Vertical) g.DrawLine(dp, Pad, (float)pos, Width - Pad, (float)pos); else g.DrawLine(dp, (float)pos, Pad, (float)pos, Height - Pad);
            }
            g.Restore(clipped);
            if(view.Overflow)
            {
                void Arrow(int direction,float axis,bool enabled)
                {
                    float cross=(Vertical?Width:Height)/2f;
                    float tip=axis+direction*4,tail=axis-direction*3;
                    var pts=Vertical
                        ?new[]{new PointF(cross-5,tail),new PointF(cross,tip),new PointF(cross+5,tail)}
                        :new[]{new PointF(tail,cross-5),new PointF(tip,cross),new PointF(tail,cross+5)};
                    using var fill=new SolidBrush(Color.FromArgb(enabled?185:95,24,26,34));
                    var rect=Vertical?new Rectangle(0,direction<0?0:view.End,Width,view.Gutter):
                        new Rectangle(direction<0?0:view.End,0,view.Gutter,Height);
                    g.FillRectangle(fill,rect);
                    using var pen=new Pen(Color.FromArgb(enabled?255:105,Color.White),2f)
                        {StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                    g.DrawLines(pen,pts);
                }
                Arrow(-1,view.Gutter/2f,view.Offset>.01);
                Arrow(1,view.End+view.Gutter/2f,view.Offset<view.MaxOffset-.01);
            }
        }

        // ---- ποντίκι ----------------------------------------------------------------------------------------------
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _mouse = e.Location;
            int idx = HitTest(e.Location);
            if (idx != _hoverIndex) { _hoverIndex = idx; HidePopup(); if (idx >= 0) { _hoverTimer.Stop(); _hoverTimer.Start(); } }
            if(e.Button==MouseButtons.Left&&_pressedTarget is {Button:MouseButtons.Left,Key:string key}&&
                _items.Any(item=>item.Pinned&&string.Equals(item.Key,key,StringComparison.OrdinalIgnoreCase))&&
                (Math.Abs(e.X-_dragStart.X)>=SystemInformation.DragSize.Width||Math.Abs(e.Y-_dragStart.Y)>=SystemInformation.DragSize.Height))
            {
                _pressedTarget=null;_sourceDragActive=true;HidePopup();
                try{DoDragDrop(new DataObject(ReorderFormat,key),DragDropEffects.Move);}
                finally
                {
                    _sourceDragActive=false;_dragActive=false;_lastDragScroll=null;_dropIndex=-1;_pressedTarget=null;
                    if(!IsDisposed)Invalidate();
                }
            }
            StartAnim();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _mouse = null; _hoverIndex = -1; _hoverTimer.Stop();
            if (!ClientRectangle.Contains(PointToClient(Cursor.Position))) HidePopup();
            StartAnim();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if(e.Delta!=0)ScrollItems(-Math.Sign(e.Delta));
        }

        private PointerTarget? TargetAt(Point point,MouseButtons button)
        {
            if(!ClientRectangle.Contains(point)||button is not (MouseButtons.Left or MouseButtons.Middle or MouseButtons.Right))return null;
            int direction=ScrollViewport.Direction(Vertical?point.Y:point.X);
            if(direction!=0)return button==MouseButtons.Left?new PointerTarget(null,direction,button):null;
            int idx=HitTest(point);
            return idx>=0&&idx<_items.Count?new PointerTarget(_items[idx].Key,0,button):null;
        }

        internal void BeginPointerGesture(Point point,MouseButtons button)
        {
            _pressedTarget=TargetAt(point,button);
            _dragStart=point;
        }

        internal PointerTarget? CompletePointerGesture(Point point,MouseButtons button)
        {
            var pressed=_pressedTarget;_pressedTarget=null;
            var release=TargetAt(point,button);
            return pressed.HasValue&&release.HasValue&&pressed.Value.Direction==release.Value.Direction&&
                pressed.Value.Button==release.Value.Button&&string.Equals(pressed.Value.Key,release.Value.Key,StringComparison.OrdinalIgnoreCase)
                ?pressed:null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            BeginPointerGesture(e.Location,e.Button);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(CompletePointerGesture(e.Location,e.Button) is not {} target||
                _dockResourcesReleased||!MirrorPresent||RuntimeSessionPolicy.IsTerminating)return;
            if(target.Direction!=0){ScrollItems(target.Direction);return;}
            var item=_items.FirstOrDefault(x=>string.Equals(x.Key,target.Key,StringComparison.OrdinalIgnoreCase));
            if(item==null)return;
            HidePopup();
            if(e.Button==MouseButtons.Left)ActivateItem(item);
            else if(e.Button==MouseButtons.Middle)Launch(item,admin:false);
            else if(e.Button==MouseButtons.Right)ShowMenu(item,e.Location);
        }

        /// <summary>Κλικ: αν τρέχει → ενεργοποίηση (ή ελαχιστοποίηση αν είναι ήδη το μοναδικό ενεργό, κύκλος ανάμεσα σε πολλά), αλλιώς εκκίνηση.</summary>
        private void ActivateItem(Item it)
        {
            if (it.Windows.Count == 0) { Launch(it, admin: false); return; }
            IntPtr fg = WinApi.GetForegroundWindow();
            int at = it.Windows.IndexOf(fg);
            if (at >= 0 && it.Windows.Count == 1) WinApi.Minimize(fg);
            else WinApi.BringToFront(it.Windows[(at + 1) % it.Windows.Count]);
        }

        private void Launch(Item it, bool admin)
        {
            try
            {
                string target = it.Pinned ? it.Key : (it.Target ?? it.Key);
                if (IsPinnedSearch(target))
                {
                    MotionDesk.Containers.ContainerHost.Current?.ShowSpotSearch(SearchQuery(target));
                    return;
                }
                if (MotionDesk.Services.SafeLaunch.Reject(target) is { } why) { MotionDesk.Services.AttachLog.Write("dock launch refused: " + why + " (" + target + ")"); return; }
                var psi = new ProcessStartInfo(target) { UseShellExecute = true };
                if (admin) psi.Verb = "runas";
                Process.Start(psi);
                it.Entrance = 0.6; StartAnim();
            }
            catch (Exception) { /* ακυρώθηκε το UAC ή λείπει το αρχείο */ }
        }

        private void ShowMenu(Item it, Point at)
        {
            if (_dockResourcesReleased || IsDisposed || Disposing) return;
            _activeContextMenu?.Close();
            _activeContextMenu?.Dispose();
            var menu = new ContextMenuStrip { ShowImageMargin = false };
            _activeContextMenu = menu;
            menu.Items.Add(new ToolStripMenuItem(it.Display) { Enabled = false });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(it.Windows.Count > 0 ? "Νέο παράθυρο / New window" : LocalizationManager.T("DCMenu.Open"), null, (_, _) => Launch(it, false));
            menu.Items.Add("Εκτέλεση ως διαχειριστής / Run as administrator", null, (_, _) => Launch(it, true));
            string file = it.Target ?? it.Key;
            if (File.Exists(file) || Directory.Exists(file))
                menu.Items.Add("Άνοιγμα τοποθεσίας αρχείου / Open file location", null, (_, _) =>
                {
                    try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true }); } catch (Exception) { }
                });
            // The context menu uses the same background observation as the dock.
            // Never enumerate processes and HWNDs on the menu-opening UI callback.
            var handles = it.Windows.ToHashSet();
            var visible = handles.Count == 0 ? Array.Empty<WinApi.AppWindow>() :
                TaskWindowSnapshot.ReadOrRequest().Where(w => handles.Contains(w.Handle) && WinApi.SameWindowOwner(w)).ToArray();
            if (visible.Length > 1)
            {
                var windowsMenu = new ToolStripMenuItem("Παράθυρα εφαρμογής / App windows");
                for (var i = 0; i < visible.Length; i++)
                {
                    var window = visible[i];
                    var title = string.IsNullOrWhiteSpace(window.Title) ? $"Window {i+1}" : window.Title;
                    windowsMenu.DropDownItems.Add(new ToolStripMenuItem(title.Length > 90 ? title[..90] + "…" : title,
                        null, (_, _) => { if (WinApi.SameWindowOwner(window)) WinApi.BringToFront(window.Handle); }));
                }
                menu.Items.Add(windowsMenu);
            }
            if (visible.Length > 0)
                menu.Items.Add(visible.Length > 1 ? "Κλείσιμο όλων των παραθύρων / Close all windows" : "Κλείσιμο παραθύρου / Close window", null, (_, _) =>
                {
                    foreach (var window in visible)
                        if (WinApi.SameWindowOwner(window)) WinApi.Close(window.Handle);
                });
            menu.Items.Add(new ToolStripSeparator());
            var launchMenu = new ToolStripMenuItem("Ομάδες εκκίνησης / Launch groups");
            foreach (var group in _s.LaunchGroups.ToArray())
            {
                string name = group.Key;
                var launch = launchMenu.DropDownItems.Add(name, null, (_, _) => _ = LaunchGroupAsync(name));
                launch.Enabled = _activeLaunchGroup == null;
            }
            if (_activeLaunchGroup != null)
                launchMenu.DropDownItems.Add("Ακύρωση εκκίνησης / Cancel launch", null, (_, _) => _activeLaunchGroup?.Cancel());
            launchMenu.DropDownItems.Add(new ToolStripSeparator());
            launchMenu.DropDownItems.Add("Νέα ομάδα… / New group…", null, (_, _) => EditLaunchGroup(null));
            if (_s.LaunchGroups.Count > 0)
                launchMenu.DropDownItems.Add("Διαχείριση ομάδων… / Manage groups…", null, (_, _) => ManageLaunchGroups());
            menu.Items.Add(launchMenu);
            menu.Items.Add(LocalizationManager.T("DCM.DeskStripSettings"), null, (_, _) => TrayApplicationContext.OpenPage?.Invoke("DeskStrip"));
            menu.Items.Add(it.Pinned ? LocalizationManager.T("DCMenu.Unpin") : "Καρφίτσωμα στο dock / Pin to dock", null, (_, _) =>
            {
                if (it.Pinned) UnpinApp(it.Key); else PinApp(it.Target ?? it.Key);
            });
            MotionDesk.UI.OpsisTrayMenu.Attach(menu);
            _contextOpen = true;
            var ui = System.Threading.SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            menu.Closed += (_, _) =>
            {
                if (ReferenceEquals(_activeContextMenu, menu)) { _activeContextMenu = null; _contextOpen = false; }
                // WinForms still completes its modal menu dispatch after Closed.
                ui.Post(_ => { if (!menu.IsDisposed) menu.Dispose(); }, null);
            };
            try { menu.Show(this, at); }
            catch
            {
                if (ReferenceEquals(_activeContextMenu, menu)) { _activeContextMenu = null; _contextOpen = false; }
                menu.Dispose();
                throw;
            }
        }

        // #48: app restoration follows the saved order; failed apps do not block the rest.
        private async Task LaunchGroupAsync(string name)
        {
            if (_activeLaunchGroup != null || !_s.LaunchGroups.TryGetValue(name, out var paths)) return;
            bool Permitted() => !IsDisposed && !Disposing && !_dockResourcesReleased &&
                RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.DeskStrip) &&
                !WindowsUpdateGuard.RequiresReview && !WindowsUpdateGuard.RuntimeHold && !SafeModeService.IsSafeMode;
            if (!Permitted()) return;
            var ordered = paths.Take(51).ToArray();
            if(ordered.Length>50) { MessageBox.Show(this,"Launch group exceeds 50 applications. / Η ομάδα υπερβαίνει τις 50 εφαρμογές.","Opsis"); return; }
            using var cancellation = new System.Threading.CancellationTokenSource();
            _activeLaunchGroup = _ownedLaunchGroup = cancellation;
            int launched = 0, skipped = 0, failed = 0;
            try
            {
                if (MessageBox.Show(this, name + Environment.NewLine + string.Join(Environment.NewLine, ordered.Select(Path.GetFileName)) +
                    Environment.NewLine + "Start these applications in order?", "Opsis", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                foreach (var path in ordered)
                {
                    if (!Permitted() || cancellation.IsCancellationRequested) break;
                    if (!File.Exists(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                        MotionDesk.Services.SafeLaunch.Reject(path) != null) { skipped++; continue; }
                    try { using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); if(process!=null)launched++;else skipped++; }
                    catch (Exception ex) { failed++; MotionDesk.Services.AttachLog.Write("launch group app failed: " + ex.GetType().Name); }
                    await Task.Delay(850, cancellation.Token);
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (ReferenceEquals(_activeLaunchGroup, cancellation)) _activeLaunchGroup = null;
                if (ReferenceEquals(_ownedLaunchGroup, cancellation)) _ownedLaunchGroup = null;
                if (!IsDisposed && !Disposing && !_dockResourcesReleased && launched + skipped + failed > 0)
                    MessageBox.Show(this, $"Launch requests / Εκκινήσεις: {launched}\nSkipped / Παραλείψεις: {skipped}\nFailed / Αποτυχίες: {failed}\nRemaining / Απομένουν: {ordered.Length - launched - skipped - failed}", "Opsis");
            }
        }

        private void ManageLaunchGroups()
        {
            using var dialog = new Form { Text = "Opsis · Launch groups", ClientSize = new Size(480, 320),
                StartPosition = FormStartPosition.CenterParent };
            var list = new ListBox { Dock = DockStyle.Fill };
            var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 80, AutoScroll = true };
            void RefreshList() { list.Items.Clear(); list.Items.AddRange(_s.LaunchGroups.Keys.OrderBy(x => x).Cast<object>().ToArray()); if (list.Items.Count > 0) list.SelectedIndex = 0; }
            void Add(string text, Action run) { var button = new Button { Text = text, AutoSize = true }; button.Click += (_, _) => run(); row.Controls.Add(button); }
            Add("New / Νέα", () => { EditLaunchGroup(null); RefreshList(); });
            Add("Edit / Επεξεργασία", () => { if (list.SelectedItem is string name) { EditLaunchGroup(name); RefreshList(); } });
            Add("Combine / Συνένωση", () =>
            {
                using var review=new Form { Text="Combine launch groups / Συνένωση ομάδων",ClientSize=new Size(520,360),StartPosition=FormStartPosition.CenterParent };
                var names=_s.LaunchGroups.Keys.OrderBy(x=>x,StringComparer.CurrentCultureIgnoreCase).ToArray();
                var selected=new CheckedListBox { Dock=DockStyle.Fill,CheckOnClick=true };
                foreach(var name in names)selected.Items.Add(name,name.Equals(list.SelectedItem as string,StringComparison.OrdinalIgnoreCase));
                var apply=new Button { Dock=DockStyle.Bottom,Height=36,Text="Review applications / Έλεγχος εφαρμογών",DialogResult=DialogResult.OK };
                review.Controls.Add(selected);review.Controls.Add(apply);review.AcceptButton=apply;
                if(review.ShowDialog(dialog)!=DialogResult.OK)return;
                try
                {
                    var groups=selected.CheckedItems.Cast<string>().Select(name=>_s.LaunchGroups.TryGetValue(name,out var paths)?paths.ToArray():throw new InvalidOperationException("Group changed; review again."));
                    var merged=CombineLaunchGroups(groups);
                    if(merged.Count>0)EditLaunchGroup(null,merged);
                    RefreshList();
                }
                catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Opsis");}
            });
            Add("Delete / Διαγραφή", () =>
            {
                if (list.SelectedItem is not string name || MessageBox.Show(dialog, name + "?", "Opsis",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                _s.LaunchGroups.Remove(name); QueueSave(); RefreshList();
            });
            dialog.Controls.Add(list); dialog.Controls.Add(row); RefreshList(); dialog.ShowDialog(this);
        }

        internal static List<string> CombineLaunchGroups(IEnumerable<IEnumerable<string>> groups)
        {
            var merged=new List<string>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var paths in groups)
                foreach(var path in paths)
                {
                    if(!seen.Add(path))continue;
                    if(merged.Count>=50)throw new InvalidOperationException("Maximum 50 applications per group.");
                    merged.Add(path);
                }
            return merged;
        }

        internal static string LaunchGroupReviewToken(IReadOnlyDictionary<string,List<string>> groups) =>
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                JsonSerializer.SerializeToUtf8Bytes(groups.OrderBy(x=>x.Key,StringComparer.OrdinalIgnoreCase).ToArray())));

        private void EditLaunchGroup(string? existing, IReadOnlyList<string>? seed = null)
        {
            var token=LaunchGroupReviewToken(_s.LaunchGroups);
            if(existing!=null&&!_s.LaunchGroups.ContainsKey(existing))return;
            var initial=existing!=null?_s.LaunchGroups[existing].ToArray():seed?.ToArray()??Array.Empty<string>();
            var candidates=new List<string>();
            foreach(var path in _s.Paths)
            {
                string? executable=ResolveTarget(path);
                if(executable!=null&&File.Exists(executable)&&executable.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
                    candidates.Add(executable);
            }
            using var prompt=new MotionDesk.UI.DeskStripLaunchGroupDialog(existing,initial,candidates,
                _s.LaunchGroups.Keys.ToArray());
            if(prompt.ShowDialog(this)!=DialogResult.OK)return;
            if(!StringComparer.Ordinal.Equals(token,LaunchGroupReviewToken(_s.LaunchGroups)))
            {MessageBox.Show(this,"Launch groups changed; review again.","Opsis");return;}
            string requested=prompt.RequestedName;
            var chosen=prompt.RequestedPaths.ToList();
            if(!MotionDesk.UI.DeskStripLaunchGroupDialog.ValidSelection(existing,requested,chosen.Count,_s.LaunchGroups.Keys))
                return;
            if(existing!=null)_s.LaunchGroups.Remove(existing);
            _s.LaunchGroups[requested]=chosen;QueueSave();
        }

        // ---- προεπισκόπηση / tooltip -----------------------------------------------------------------------------
        private void ShowPopupForHover()
        {
            if (_dockResourcesReleased || RuntimeSessionPolicy.IsTerminating || !Visible ||
                _hoverIndex < 0 || _hoverIndex >= _items.Count || _dragActive || _sourceDragActive || _contextOpen) return;
            var it = _items[_hoverIndex];
            _popup ??= new DockPopup(_s.LabelFontScalePercent);
            var windows = it.Windows.Take(_s.ShowPreviews && !Low ? 3 : 0).ToList();
            _popup.ShowFor(it.Windows.Count == 1 && it.Title.Length > 0 ? it.Title : it.Display, windows, ItemScreenRect(_hoverIndex), _s.Position);
        }

        private Rectangle ItemScreenRect(int i)
        {
            double c = CenterOf(i), half = _s.IconSize / 2.0 + 4;
            var topLeft = Vertical ? new Point(0, (int)(c - half)) : new Point((int)(c - half), 0);
            var size = Vertical ? new Size(Width, (int)(half * 2)) : new Size((int)(half * 2), Height);
            var rect=new Rectangle(topLeft,size);
            var view=ScrollViewport;
            if(view.Overflow)rect=Rectangle.Intersect(rect,view.Clip(ClientSize,Vertical));
            return new Rectangle(PointToScreen(rect.Location),rect.Size);
        }

        private void HidePopup()
        {
            _hoverTimer.Stop();
            // The popup is transient: no hidden HWND/font/DWM owner between hovers.
            var popup = _popup; _popup = null;
            popup?.Dispose();
        }

        // ---- drag & drop ------------------------------------------------------------------------------------------
        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            e.Effect=AllowedDrop(e);
            _dragActive=e.Effect!=DragDropEffects.None;
            _lastDragScroll=null;
        }

        private static DragDropEffects AllowedDrop(DragEventArgs e)
        {
            var wanted=e.Data?.GetDataPresent(ReorderFormat)==true?DragDropEffects.Move:
                e.Data?.GetDataPresent(DataFormats.FileDrop)==true?DragDropEffects.Copy:DragDropEffects.None;
            return (e.AllowedEffect&wanted)!=0?wanted:DragDropEffects.None;
        }

        internal bool DragScrollAt(Point point,long now)
        {
            if(!_dragActive||!ClientRectangle.Contains(point))return false;
            int direction=ScrollViewport.Direction(Vertical?point.Y:point.X);
            if(direction==0){_lastDragScroll=null;return false;}
            if(!DeskStripEdge.MayDragScroll(direction,now,_lastDragScroll))return false;
            _lastDragScroll=now;
            return ScrollItemsCore(direction,true);
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            var allowed=AllowedDrop(e);
            var point=PointToClient(new Point(e.X,e.Y));
            _dragActive=allowed!=DragDropEffects.None;
            if(_dragActive)DragScrollAt(point,Environment.TickCount64);
            _dropIndex=_dragActive?InsertionIndex(point):-1;
            // Gutters navigate only. They are never a drop destination.
            e.Effect=_dropIndex<0?DragDropEffects.None:allowed;
            Invalidate();
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);_dropIndex=-1;_dragActive=false;_lastDragScroll=null;Invalidate();
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            int at = InsertionIndex(PointToClient(new Point(e.X, e.Y)));
            var allowed=AllowedDrop(e);
            _dropIndex=-1;_dragActive=false;_lastDragScroll=null;_pressedTarget=null;
            if(at<0||allowed==DragDropEffects.None||!MirrorPresent||RuntimeSessionPolicy.IsTerminating)
            {e.Effect=DragDropEffects.None;Invalidate();return;}
            e.Effect=allowed;
            if (e.Data?.GetData(ReorderFormat) is string key) MovePinned(key, at);
            else if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) AddFiles(files, at);
            Invalidate();
        }

        private void MovePinned(string key, int insertAt)
        {
            // Rearrangement is local to this monitor when multiple docks are enabled.
            var order = _s.AllMonitors && Screen.AllScreens.Length > 1
                ? PinnedForThisMonitor().ToList() : _s.Paths;
            int from = order.FindIndex(p => string.Equals(p, key, StringComparison.OrdinalIgnoreCase));
            if (from < 0) return;
            order.RemoveAt(from);
            if (insertAt > from) insertAt--;
            order.Insert(Math.Clamp(insertAt, 0, order.Count), key);
            if (!ReferenceEquals(order, _s.Paths))
                _s.MonitorPinnedOrder[DockScreen.DeviceName] = order;
            SyncItems(); ApplyLayout(false); QueueSave();
        }

        private void AddFiles(string[] files, int insertAt = -1)
        {
            bool changed = false;
            foreach (var f in files)
            {
                if (_s.Paths.Contains(f, StringComparer.OrdinalIgnoreCase)) continue;
                if (insertAt >= 0 && insertAt <= _s.Paths.Count) _s.Paths.Insert(insertAt++, f); else _s.Paths.Add(f);
                _pendingEntrance.Add(f); changed = true;
            }
            if (changed) { SyncItems(); ApplyLayout(true); QueueSave(); StartAnim(); }
        }

        // ---- API προς τα έξω --------------------------------------------------------------------------------------
        public void PinApp(string path) => AddFiles(new[] { path });

        public void UnpinApp(string path)
        {
            if (_s.Paths.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)) > 0) { SyncItems(); ApplyLayout(true); QueueSave(); }
        }

        private void ReleaseDockResources()
        {
            if (_dockResourcesReleased) return;
            _dockResourcesReleased = true;
            _ownedLaunchGroup?.Cancel();
            if (_lookHandler != null)
            {
                MotionDesk.UI.ThemeManager.Changed -= _lookHandler;
                MotionDesk.UI.ThemeManager.Repainted -= _lookHandler;
                _lookHandler = null;
            }
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnScreenChanged;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnScreenChanged;
            foreach (var timer in new[] { _saveTimer, _pollTimer, _animTimer, _hideTimer, _hoverTimer })
            {
                timer.Stop();
                timer.Dispose();
            }
            var contextMenu = _activeContextMenu;
            _activeContextMenu = null;
            _contextOpen = false;
            try { contextMenu?.Close(); } catch (Exception ex) { RotatingLogger.Write("DeskStrip menu close: " + ex.Message); }
            try { contextMenu?.Dispose(); } catch (Exception ex) { RotatingLogger.Write("DeskStrip menu dispose: " + ex.Message); }
            var popup = _popup;
            _popup = null;
            try { popup?.Close(); } catch (Exception ex) { RotatingLogger.Write("DeskStrip popup close: " + ex.Message); }
            try { popup?.Dispose(); } catch (Exception ex) { RotatingLogger.Write("DeskStrip popup dispose: " + ex.Message); }
            // Mirrors share primary settings; they never own durable persistence.
            if (_screenOverride == null)
                try { SaveState(); } catch (Exception ex) { RotatingLogger.Write("DeskStrip close save: " + ex.Message); }
            ReleaseItemIcons();
            foreach (var bitmap in _iconCache.Values) bitmap?.Dispose();
            _iconCache.Clear();
            _lnkCache.Clear();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_visualResourcesReleased)
            {
                _visualResourcesReleased = true;
                ReleaseDockResources();
                if (_glassPolicyHandler != null) { GlassService.PolicyChanged -= _glassPolicyHandler; _glassPolicyHandler = null; }
                GlassService.SetSurfaceDemand(this, false);
                _layeredTimer.Stop(); _layeredTimer.Dispose(); _layered?.Dispose();
#if SIGNATURE_COMPOSITION_PREVIEW
                _signaturePane?.Dispose(); _signaturePane = null;
#endif
                if (_glassPane >= 0) { GlassService.ExistingManager?.RemovePane(_glassPane); _glassPane = -1; }
            }
            base.Dispose(disposing);
        }

        // ---- παράθυρο: blur, DPI ----------------------------------------------------------------------------------
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 /*WS_EX_NOACTIVATE*/ | 0x80 /*TOOLWINDOW: όχι Alt-Tab*/ | (_wantGpu ? 0x00080000 /*WS_EX_LAYERED: GPU glass mode*/ : 0); return cp; }
        }

        protected override bool ShowWithoutActivation => true;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_wantGpu) { SyncGlassPane(); return; }
            ApplyBlur();
        }

        private const int WM_DPICHANGED = 0x02E0;
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_DPICHANGED && IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => ApplyLayout(false)));
        }

        private void ApplyBlur()
        {
            var material = DesktopMaterials.Get(DesktopSurface.DeskStrip);
            var tint = material.UsesCustom ? material.Color : Color.FromArgb(32, 34, 40);
            int alpha = material.UsesCustom ? material.Opacity * 255 / 100 : 102;
            int abgr = (alpha << 24) | (tint.B << 16) | (tint.G << 8) | tint.R;
            bool solid = Low || material.Mode == "Solid" || GlassService.Level == GlassLevel.Solid;
            var accent = new ACCENT_POLICY { AccentState = solid ? 0 : 3, GradientColor = abgr };
            BackColor = SystemInformation.HighContrast ? SystemColors.Window : solid && material.UsesCustom ? tint : Color.FromArgb(20, 20, 20);
            int size = Marshal.SizeOf(accent);
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new WINDOWCOMPOSITIONATTRIBDATA { Attribute = 19, SizeOfData = size, Data = ptr };
                SetWindowCompositionAttribute(Handle, ref data);
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            finally { Marshal.FreeHGlobal(ptr); }
        }

        private DesktopMaterial? _shownMaterial;

        private void RefreshMaterial()
        {
            if (!IsHandleCreated || IsDisposed || Disposing) return;
            GlassService.SetSurfaceDemand(this, Visible && EligibleGlassSurface);
            if (!Visible) return; // a hidden dock must not recreate the GPU device
            var material = DesktopMaterials.Get(DesktopSurface.DeskStrip);
            bool gpu = WantsGpu;
            if (gpu != _wantGpu)
            {
                if (_glassPane >= 0) GlassService.ExistingManager?.RemovePane(_glassPane);
                _glassPane = -1;
#if SIGNATURE_COMPOSITION_PREVIEW
                _signaturePane?.Dispose(); _signaturePane = null;
#endif
                _wantGpu = gpu;
                _shownMaterial = null;
                _layeredDirty = false;
                if (!gpu) { _layeredTimer.Stop(); _layered?.Dispose(); _layered = null; }
                RecreateHandle();
                UpdateRegion();
                Invalidate();
            }
            if (material == _shownMaterial) return;
            _shownMaterial = material;
            if (_wantGpu)
            {
                SyncGlassPane();
#if !SIGNATURE_COMPOSITION_PREVIEW
                if (_glassPane >= 0) GlassService.Manager?.SetStyle(_glassPane, GlassService.Style(20, DesktopSurface.DeskStrip));
#endif
            }
            else { ApplyBlur(); UpdateRegion(); }
            Invalidate();
        }

        // ---- αποθήκευση -------------------------------------------------------------------------------------------
        private static string ConfigPath => Path.Combine(AppPaths.AppDataFolder, "deskstrip", "config.json");
        private void QueueSave()
        {
            if (_dockResourcesReleased || RuntimeSessionPolicy.IsTerminating) return;
            QueuePersistence();
            SettingsChanged?.Invoke(this);
        }

        // A mirror delegates persistence to the primary without re-emitting
        // SettingsChanged and recursively re-entering monitor reconciliation.
        internal void QueuePersistence()
        {
            if (_screenOverride != null || _dockResourcesReleased || _skipPersistenceAfterRestore || RuntimeSessionPolicy.IsTerminating) return;
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void SaveState()
        {
            if (_screenOverride != null || _skipPersistenceAfterRestore) return;
            MotionDesk.Containers.NativeMigration.RejectReparsePath(ConfigPath);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(ConfigPath+".bak");
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            AtomicFile.WriteAllText(ConfigPath, JsonSerializer.Serialize(_s));
        }

        internal static List<string> ReadyPins(IEnumerable<string> taskbarPins, IEnumerable<string> fallback, Func<string,bool> allowed)
        {
            var pins=taskbarPins.Where(p=>!string.IsNullOrWhiteSpace(p)&&allowed(p)).Distinct(StringComparer.OrdinalIgnoreCase).Take(64).ToList();
            return pins.Count>0?pins:fallback.Where(p=>!string.IsNullOrWhiteSpace(p)&&allowed(p))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();
        }

        internal static DeskStripSettings FreshSettings()
        {
            var fallback=new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                Path.Combine(Environment.SystemDirectory,"notepad.exe")};
            return new DeskStripSettings { Paths=ReadyPins(TaskbarPinsReader.GetPinnedAppPaths(),fallback,p=>SafeLaunch.IsAllowed(p)) };
        }

        private void LoadState()
        {
            if (!File.Exists(ConfigPath) && !File.Exists(ConfigPath+".bak"))
            {
                _s.Paths=FreshSettings().Paths;
                return;
            }
            try
            {
                var state = JsonSerializer.Deserialize<DeskStripSettings>(AtomicFile.ReadAllText(File.Exists(ConfigPath)?ConfigPath:ConfigPath+".bak"));
                if (state == null) return;
                _s.Paths = (state.Paths ?? new()).Where(p => IsPinnedSearch(p) || File.Exists(p) || Directory.Exists(p)).ToList();
                _s.MonitorPinnedOrder = state.MonitorPinnedOrder ?? new(StringComparer.OrdinalIgnoreCase);
                _s.LaunchGroups = state.LaunchGroups ?? new(StringComparer.OrdinalIgnoreCase);
                _s.Position = Enum.IsDefined(state.Position) ? state.Position : DockPosition.Bottom;
                _s.AutoHide = state.AutoHide; _s.IconSize = Math.Clamp(state.IconSize == 0 ? 44 : state.IconSize, 28, 72);
                _s.LabelFontScalePercent = Math.Clamp(state.LabelFontScalePercent == 0 ? 100 : state.LabelFontScalePercent, 85, 150);
                _s.StartEnabled = state.StartEnabled;
                _s.Monitor = state.Monitor;
                _s.OnlyLocalWindows = state.OnlyLocalWindows;
                _s.AllMonitors = state.AllMonitors;
                _s.HideOnFullscreen = state.HideOnFullscreen;
                _s.AutoPinnedFamily = state.AutoPinnedFamily ?? new();
                _s.Magnify = state.Magnify; _s.ShowRunning = state.ShowRunning; _s.ShowPreviews = state.ShowPreviews;
                _s.ShowWorkspaceLabel = state.ShowWorkspaceLabel;
            }
            catch (JsonException) { }
            catch (IOException) { }
        }

        [StructLayout(LayoutKind.Sequential)] private struct ACCENT_POLICY { public int AccentState; public int AccentFlags; public int GradientColor; public int AnimationId; }
        [StructLayout(LayoutKind.Sequential)] private struct WINDOWCOMPOSITIONATTRIBDATA { public int Attribute; public IntPtr Data; public int SizeOfData; }
        [DllImport("user32.dll")] private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WINDOWCOMPOSITIONATTRIBDATA data);
    }

    /// <summary>Πλωτό tooltip/προεπισκόπηση πάνω από ένα εικονίδιο του dock: τίτλος + DWM thumbnails των παραθύρων.</summary>
    internal sealed class DockPopup : Form
    {
        private readonly List<IntPtr> _thumbs = new();
        private string _title = "";
        private const int ThumbW = 220, ThumbH = 140;
        private readonly Font _font;

        public DockPopup(int fontScalePercent = 100)
        {
            _font = new Font("Segoe UI Semibold", 9.5f * Math.Clamp(fontScalePercent, 85, 150) / 100f);
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(30, 32, 40); DoubleBuffered = true;
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80; return cp; } }

        public void ShowFor(string title, List<IntPtr> windows, Rectangle itemScreenRect, DockPosition position)
        {
            ClearThumbs();
            _title = title;
            int thumbs = windows.Count;
            var textSize = TextRenderer.MeasureText(title, _font);
            int w = Math.Max(textSize.Width + 24, thumbs > 0 ? thumbs * (ThumbW + 8) + 8 : 0);
            int headerH = Math.Max(30, textSize.Height + 10);
            int h = headerH + (thumbs > 0 ? ThumbH + 10 : 0);
            Size = new Size(w, h);
            var loc = position switch
            {
                DockPosition.Bottom => new Point(itemScreenRect.X + itemScreenRect.Width / 2 - w / 2, itemScreenRect.Top - h - 8),
                DockPosition.Top => new Point(itemScreenRect.X + itemScreenRect.Width / 2 - w / 2, itemScreenRect.Bottom + 8),
                DockPosition.Left => new Point(itemScreenRect.Right + 8, itemScreenRect.Y + itemScreenRect.Height / 2 - h / 2),
                _ => new Point(itemScreenRect.Left - w - 8, itemScreenRect.Y + itemScreenRect.Height / 2 - h / 2),
            };
            var wa = Screen.FromRectangle(itemScreenRect).WorkingArea;
            Location = new Point(Math.Clamp(loc.X, wa.X + 4, Math.Max(wa.X + 4, wa.Right - w - 4)), Math.Clamp(loc.Y, wa.Y + 4, Math.Max(wa.Y + 4, wa.Bottom - h - 4)));
            try { using var p = MotionDesk.UI.UiTheme.RoundedPath(new Rectangle(0, 0, w, h), 12); Region = new Region(p); } catch (Exception) { }
            if (!Visible) Show();
            Invalidate();
            for (int i = 0; i < thumbs; i++) AddThumb(windows[i], new Rectangle(8 + i * (ThumbW + 8), headerH, ThumbW, ThumbH));
        }

        public void HidePopup() { ClearThumbs(); if (Visible) Hide(); }

        private void AddThumb(IntPtr src, Rectangle dest)
        {
            if (WinApi.DwmRegisterThumbnail(Handle, src, out IntPtr thumb) != 0) return;
            if (WinApi.DwmQueryThumbnailSourceSize(thumb, out WinApi.SIZEL sz) == 0 && sz.X > 0 && sz.Y > 0)
            {
                double k = Math.Min(dest.Width / (double)sz.X, dest.Height / (double)sz.Y);
                int tw = (int)(sz.X * k), th = (int)(sz.Y * k);
                dest = new Rectangle(dest.X + (dest.Width - tw) / 2, dest.Y + (dest.Height - th) / 2, tw, th);
            }
            var props = new WinApi.DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = 0x1 | 0x4 | 0x8,  // RECTDESTINATION | OPACITY | VISIBLE
                rcDestination = new WinApi.RECT { Left = dest.Left, Top = dest.Top, Right = dest.Right, Bottom = dest.Bottom },
                opacity = 255, fVisible = true,
            };
            WinApi.DwmUpdateThumbnailProperties(thumb, ref props);
            _thumbs.Add(thumb);
        }

        private void ClearThumbs() { foreach (var t in _thumbs) WinApi.DwmUnregisterThumbnail(t); _thumbs.Clear(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using var pen = new Pen(Color.FromArgb(70, 255, 255, 255));
            g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(g, _title, _font, new Rectangle(10, 5, Width - 20, Math.Max(22, _font.Height + 4)), Color.White, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
        }

        protected override void Dispose(bool disposing) { if (disposing) { ClearThumbs(); _font.Dispose(); } base.Dispose(disposing); }
    }

    /// <summary>Win32 βοηθητικά του dock (απαρίθμηση "Alt-Tab" παραθύρων, ενεργοποίηση, εικονίδια, DWM thumbnails).</summary>
    internal static class WinApi
    {
        internal sealed record AppWindow(IntPtr Handle, string Title, string ExePath)
        {
            internal uint ProcessId { get; init; }
            internal uint ThreadId { get; init; }
        }

        internal static bool SameWindowOwner(AppWindow window)
        {
            uint thread = GetWindowThreadProcessId(window.Handle, out uint pid);
            return thread != 0 && pid != 0 && thread == window.ThreadId && pid == window.ProcessId && IsWindowVisible(window.Handle);
        }

        private delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] private static extern IntPtr GetClassLongPtr(IntPtr h, int i);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder s, ref int n);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);

        [StructLayout(LayoutKind.Sequential)] internal struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] internal struct DWM_THUMBNAIL_PROPERTIES { public int dwFlags; public RECT rcDestination, rcSource; public byte opacity; [MarshalAs(UnmanagedType.Bool)] public bool fVisible; [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly; }
        [StructLayout(LayoutKind.Sequential)] internal struct SIZEL { public int X, Y; }
        [DllImport("dwmapi.dll")] internal static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] internal static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] internal static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES p);
        [DllImport("dwmapi.dll")] internal static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZEL size);

        private const int GWL_EXSTYLE = -20;
        private const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000;
        private const int DWMWA_CLOAKED = 14;

        private static readonly HashSet<string> IgnoredClasses = new(StringComparer.OrdinalIgnoreCase)
            { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow" };

        /// <summary>Τα παράθυρα που θα εμφανίζονταν στο Alt-Tab (ορατά, χωρίς owner, όχι tool windows, όχι cloaked).</summary>
        public static List<AppWindow> EnumerateAppWindows() => EnumerateAppWindows(int.MaxValue, int.MaxValue);

        internal static List<AppWindow> EnumerateAppWindows(int maxResults, int maxVisited)
        {
            if (maxResults <= 0 || maxVisited <= 0) return new List<AppWindow>();
            var list = new List<AppWindow>();
            int visited = 0;
            uint me = (uint)Environment.ProcessId;
            var cls = new StringBuilder(128); var title = new StringBuilder(256);
            // Scope the process path cache to one enumeration, never across generations.
            var processPaths = new Dictionary<uint, string>();
            EnumWindows((h, _) =>
            {
                if (visited >= maxVisited || list.Count >= maxResults) return false;
                visited++;
                try
                {
                    if (!IsWindowVisible(h)) return true;
                    long ex = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
                    bool app = (ex & WS_EX_APPWINDOW) != 0;
                    if (!app && ((ex & WS_EX_TOOLWINDOW) != 0 || GetWindow(h, 4 /*GW_OWNER*/) != IntPtr.Zero)) return true;
                    if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
                    cls.Clear(); GetClassName(h, cls, 128);
                    if (IgnoredClasses.Contains(cls.ToString())) return true;
                    title.Clear(); GetWindowText(h, title, 256);
                    if (title.Length == 0) return true;
                    uint thread = GetWindowThreadProcessId(h, out uint pid);
                    if (thread == 0 || pid == 0) return true;
                    if (pid == me && title.ToString() != "Opsis") return true;           // τα δικά μας widgets/overlays όχι
                    if (!processPaths.TryGetValue(pid, out var exe))
                    {
                        exe = ImagePath(pid);
                        if (exe == null) return true;
                        processPaths[pid] = exe;
                    }
                    list.Add(new AppWindow(h, title.ToString(), exe) { ProcessId = pid, ThreadId = thread });
                }
                catch (Exception) { }
                return true;
            }, IntPtr.Zero);
            return list;
        }

        private static string? ImagePath(uint pid)
        {
            IntPtr h = OpenProcess(0x1000 /*QUERY_LIMITED_INFORMATION*/, false, pid);
            if (h == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; }
            finally { CloseHandle(h); }
        }

        public static void BringToFront(IntPtr h) { if (IsIconic(h)) ShowWindow(h, 9 /*SW_RESTORE*/); SetForegroundWindow(h); }
        public static void Minimize(IntPtr h) => ShowWindow(h, 6 /*SW_MINIMIZE*/);
        public static void Close(IntPtr h) => PostMessage(h, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero);

        /// <summary>Εικονίδιο παραθύρου (για UWP/εφαρμογές όπου το exe δεν δίνει το σωστό εικονίδιο).</summary>
        public static Bitmap? WindowIcon(IntPtr h)
        {
            try
            {
                SendMessageTimeout(h, 0x7F /*WM_GETICON*/, new IntPtr(2) /*ICON_SMALL2*/, IntPtr.Zero, 0x2, 100, out IntPtr ic);
                if (ic == IntPtr.Zero) SendMessageTimeout(h, 0x7F, new IntPtr(1) /*ICON_BIG*/, IntPtr.Zero, 0x2, 100, out ic);
                if (ic == IntPtr.Zero) ic = GetClassLongPtr(h, -14 /*GCL_HICON*/);
                return ic == IntPtr.Zero ? null : Icon.FromHandle(ic).ToBitmap();
            }
            catch (Exception) { return null; }
        }
    }

    public sealed class DeskStripHostEngine
    {
        private static DeskStripHostEngine? _instance;
        public static DeskStripHostEngine Instance => _instance ??= new DeskStripHostEngine();
        internal static bool ActivityDemand => _instance?.IsEnabled == true;
        internal DeskStripWindow? PrimaryOwner => _window;
        internal bool OwnersReleased => _window == null && _mirrors.Count == 0 && _monitorTimer == null;
        internal static IReadOnlyList<Rectangle> TaskbarReservations() => _instance?.CollectTaskbarReservations() ?? Array.Empty<Rectangle>();

        private IReadOnlyList<Rectangle> CollectTaskbarReservations()
        {
            var reservations = new List<Rectangle>();
            if (_window is { IsDisposed: false } primary && primary.TaskbarReservation is { Width:>0,Height:>0 } first)
                reservations.Add(first);
            foreach (var mirror in _mirrors.Values)
                if (!mirror.IsDisposed && mirror.TaskbarReservation is { Width:>0,Height:>0 } reservation) reservations.Add(reservation);
            return reservations;
        }

        private DeskStripWindow? _window;
        private readonly Dictionary<string, DeskStripWindow> _mirrors = new(StringComparer.OrdinalIgnoreCase);
        private System.Windows.Forms.Timer? _monitorTimer;
        public bool IsEnabled => _window is { IsDisposed: false };
        internal static bool SessionPermitted => ShellAuthorityManager.DockPermitted(
            RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.DeskStrip),
            WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold);
        internal static void ReconcileSessionIfCreated() => _instance?.ReconcileSession();
        internal static void CloseForExitIfCreated() => _instance?.CloseForExit();
        // Only after a successful reviewed restore; do not activate any
        // new owner before the user restarts. The normal close path must
        // not persist the previous in-memory configuration.
        internal static void CloseAfterReviewedRestoreIfCreated()
        {
            if(_instance is not {} host)return;
            host._resumeRequested=false;
            host._window?.SuppressPersistenceAfterRestore();
            try{host.CloseForExit();}
            catch(Exception ex){RotatingLogger.WriteException("DeskStrip cleanup after committed settings restore",ex);}
        }
        private bool _resumeRequested;
        private bool _sessionPermitted = SessionPermitted;

        private void ReconcileSession()
        {
            if (RuntimeSessionPolicy.IsTerminating)
            {
                _resumeRequested = false;
                CloseForExit();
                return;
            }
            bool permitted = SessionPermitted;
            if (_sessionPermitted == permitted && (permitted || !IsEnabled)) return;
            if (!permitted)
            {
                _resumeRequested |= IsEnabled;
                CloseForExit();
                PluginHost.Instance.NotifyCrawlerP0EnvironmentChanged();
            }
            else if (_resumeRequested)
            {
                // Resume the dock that was running; don't change its saved
                // StartEnabled option or recreate a dock explicitly disabled.
                OpenDock(persistStartup: false);
                _resumeRequested = false;
            }
            _sessionPermitted = permitted;
        }

        // Restoring an existing preference must not rewrite it or emit a
        // settings-change event merely because the session is suspended.
        internal void RestoreStartupSelection()
        {
            if (RuntimeSessionPolicy.IsTerminating) return;
            if (!GetSettings().StartEnabled) return;
            if (!SessionPermitted) { _resumeRequested = true; return; }
            OpenDock(persistStartup: false);
        }

        public void Enable()
        {
            if (RuntimeSessionPolicy.IsTerminating) return;
            if (!SessionPermitted)
            {
                _resumeRequested = true;
                UpdateSettings(settings => settings.StartEnabled = true);
                return;
            }
            OpenDock(persistStartup: true);
        }

        internal void OpenDock(bool persistStartup)
        {
            if (IsEnabled || !SessionPermitted) return;
            var opened = new DeskStripWindow();
            _window = opened;
            opened.SettingsChanged += OnSettingsChanged;
            // Direct Dispose is just as terminal as FormClosed.
            opened.Disposed += (_, _) =>
            {
                if (!ReferenceEquals(_window, opened)) return;
                opened.SettingsChanged -= OnSettingsChanged;
                _window = null;
                CloseForExit();
            };
            try
            {
                opened.OpenDock();
                if (persistStartup) opened.UpdateSettings(settings => settings.StartEnabled = true);
                else ReconcileMonitors();
                RefreshMonitorTimer();
                AppActivity.RequestRefresh();
                PluginHost.Instance.NotifyCrawlerP0EnvironmentChanged();
            }
            catch
            {
                CloseForExit();
                throw;
            }
        }

        public void Disable()
        {
            _resumeRequested = false;
            if (RuntimeSessionPolicy.IsTerminating) { CloseForExit(); return; }
            UpdateSettings(settings => settings.StartEnabled = false);
            CloseForExit();
            PluginHost.Instance.NotifyCrawlerP0EnvironmentChanged();
        }

        internal void CloseForExit()
        {
            var timer = _monitorTimer; _monitorTimer = null;
            var primary = _window; _window = null;
            var mirrors = _mirrors.Values.ToArray(); _mirrors.Clear();
            var failures = new List<Exception>();
            void Release(Action action)
            {
                try { action(); } catch (Exception ex) { failures.Add(ex); }
            }
            Release(() => timer?.Dispose());
            foreach (var mirror in mirrors) Release(() => ReleaseWindow(mirror));
            if (primary != null) Release(() => ReleaseWindow(primary));
            Release(TaskWindowSnapshot.ClearIfIdle);
            Release(AppActivity.RequestRefresh);
            if (failures.Count > 0) throw new AggregateException("DeskStrip owner cleanup failed.", failures);
        }

        private void ReleaseWindow(DeskStripWindow window)
        {
            window.SettingsChanged -= OnSettingsChanged;
            if (window.IsDisposed) return;
            try { window.Close(); }
            finally { if (!window.IsDisposed) window.Dispose(); }
        }

        internal static bool NeedsMirrorMonitor(bool enabled, bool allMonitors) => enabled && allMonitors;

        private void RefreshMonitorTimer()
        {
            if (!SessionPermitted || _window is not { IsDisposed: false } primary ||
                !NeedsMirrorMonitor(primary.Settings.StartEnabled, primary.Settings.AllMonitors))
            {
                _monitorTimer?.Dispose(); _monitorTimer = null;
                return;
            }
            if (_monitorTimer != null) return;
            _monitorTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _monitorTimer.Tick += (_, _) => ReconcileMonitors();
            _monitorTimer.Start();
        }

        private void ReconcileMonitors()
        {
            if (!SessionPermitted || _window is not { IsDisposed: false } primary) return;
            if (!NeedsMirrorMonitor(primary.Settings.StartEnabled, primary.Settings.AllMonitors))
            {
                var removed = _mirrors.Values.ToArray();
                _mirrors.Clear();
                foreach (var mirror in removed) ReleaseWindow(mirror);
                return;
            }
            var screens = Screen.AllScreens;
            var main = screens.FirstOrDefault(screen => screen.DeviceName == primary.Settings.Monitor) ??
                Screen.PrimaryScreen ?? screens.FirstOrDefault();
            var required = primary.Settings.StartEnabled && primary.Settings.AllMonitors && main != null
                ? screens.Where(screen => screen.DeviceName != main.DeviceName).Select(screen => screen.DeviceName).ToHashSet(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in _mirrors.Keys.Where(id => !required.Contains(id)).ToArray())
            {
                var mirror = _mirrors[id];
                _mirrors.Remove(id);
                ReleaseWindow(mirror);
            }
            foreach (var id in required)
            {
                if (_mirrors.TryGetValue(id, out var existing))
                {
                    if (!existing.IsDisposed) continue;
                    existing.SettingsChanged -= OnSettingsChanged;
                    _mirrors.Remove(id);
                }
                var mirror = new DeskStripWindow(primary.Settings, id);
                mirror.SettingsChanged += OnSettingsChanged;
                _mirrors[id] = mirror;
                mirror.Disposed += (_, _) =>
                {
                    if (_mirrors.TryGetValue(id, out var current) && ReferenceEquals(current, mirror))
                    {
                        mirror.SettingsChanged -= OnSettingsChanged;
                        _mirrors.Remove(id);
                    }
                };
                try { mirror.OpenDock(); }
                catch { _mirrors.Remove(id); ReleaseWindow(mirror); throw; }
            }
        }

        private void OnSettingsChanged(DeskStripWindow changed)
        {
            if (!SessionPermitted || changed.IsDisposed) return;
            ReconcileMonitors();
            RefreshMonitorTimer();
            if (_window is { IsDisposed: false } primary && !ReferenceEquals(primary, changed))
            {
                primary.QueuePersistence();
                primary.ApplySharedSettings();
            }
            foreach (var peer in _mirrors.Values.ToArray())
                if (!peer.IsDisposed && !ReferenceEquals(peer, changed)) peer.ApplySharedSettings();
        }

        public void PinApp(string path)
        {
            if (RuntimeSessionPolicy.IsTerminating) return;
            if (!IsEnabled) Enable();
            if (_window != null) _window.PinApp(path);
            else if (!_sessionPermitted)
                UpdateSettings(s =>
                {
                    if (!s.Paths.Contains(path, StringComparer.OrdinalIgnoreCase)) s.Paths.Add(path);
                });
        }

        public void UnpinApp(string path)
        {
            if (RuntimeSessionPolicy.IsTerminating) return;
            if (IsEnabled) _window?.UnpinApp(path);
            else UpdateSettings(settings => settings.Paths.RemoveAll(item => string.Equals(item, path, StringComparison.OrdinalIgnoreCase)));
        }

        public IReadOnlyList<string> GetPinnedApps() => _window?.PinnedApps ?? GetSettings().Paths;

        /// <summary>Τρέχουσες ρυθμίσεις (ή οι αποθηκευμένες αν το dock είναι κλειστό).</summary>
        public DeskStripSettings GetSettings()
        {
            if (_window is { IsDisposed: false }) return _window.Settings;
            try
            {
                string p = Path.Combine(AppPaths.AppDataFolder, "deskstrip", "config.json");
                if (File.Exists(p) || File.Exists(p+".bak"))
                    return JsonSerializer.Deserialize<DeskStripSettings>(AtomicFile.ReadAllText(File.Exists(p)?p:p+".bak")) ?? new DeskStripSettings();
                return DeskStripWindow.FreshSettings();
            }
            catch (Exception) { }
            return new DeskStripSettings();
        }

        public void UpdateSettings(Action<DeskStripSettings> change)
        {
            if (RuntimeSessionPolicy.IsTerminating) return;
            if (_window is { IsDisposed: false })
            {
                _window.UpdateSettings(change);
                PluginHost.Instance.NotifyCrawlerP0EnvironmentChanged();
                return;
            }
            var s = GetSettings(); change(s);
            try
            {
                string p = Path.Combine(AppPaths.AppDataFolder, "deskstrip", "config.json");
                Directory.CreateDirectory(Path.GetDirectoryName(p)!);
                AtomicFile.WriteAllText(p, JsonSerializer.Serialize(s));
                PluginHost.Instance.NotifyCrawlerP0EnvironmentChanged();
            }
            catch (IOException) { }
        }
    }
}
