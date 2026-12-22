using System;
using System.Drawing;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.UI;
using NAudio.CoreAudioApi;

namespace MotionDesk.Widgets;

/// <summary>On-demand default-output control using the already shipped WASAPI
/// library. No polling, no replacement of Windows volume flyout, no persistent COM session.</summary>
internal sealed class OpsisVolumeFlyout : Form
{
    private static OpsisVolumeFlyout? _current;
    private readonly EraVolumeTrackBar _volume = new() { Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, Dock = DockStyle.Top };
    private readonly EraCheckBox _mute = new() { Text = "Mute / Σίγαση", Dock = DockStyle.Top };
    private readonly Label _status = new() { Dock = DockStyle.Top, Height = 48, AutoEllipsis = true };
    private readonly Label _feedback = new() { Name = "audio-feedback", Dock = DockStyle.Fill, AutoEllipsis = true };
    private readonly Label _percent = new() { Name = "audio-percent", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight };
    internal sealed record AudioSnapshot(string Id, string Name, float Volume, bool Muted);
    private readonly Func<AudioSnapshot>? _readFixture;
    private bool _loading;
    private string? _deviceId;
    private float _originalVolume;
    private int _originalPercent;
    private bool _originalMute;
    private readonly EraCommandButton _apply = new() { Text = "Apply / Εφαρμογή", Dock = DockStyle.Bottom, Height = 34, Enabled = false };
    private readonly EraCommandButton _reload = new() { Text = "Refresh / Ανανέωση", Dock = DockStyle.Bottom, Height = 30 };
    private SpectrumShellStyle.Palette? _spectrumPalette;

    internal static void CloseCurrent() { _current?.Close(); _current = null; }
    internal static void Open(Rectangle anchor, string style, bool quickSettings = false)
    {
        if (style is not ("Compact" or "Large") || SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold) return;
        CloseCurrent();
        TaskbarWindowPreview.CloseCurrent();
        var form = _current = new OpsisVolumeFlyout(style, quickSettings);
        var work = Screen.FromRectangle(anchor).WorkingArea;
        form.Location = PopupPlacement.NearBar(anchor, work, form.Size);
        form.Show();
    }

    internal OpsisVolumeFlyout(string style, bool quickSettings, Func<AudioSnapshot>? readFixture = null)
    {
        _readFixture = readFixture;
        _volume.Name = "audio-volume";
        _mute.Name = "audio-mute";
        _status.Name = "audio-device";
        _apply.Name = "audio-apply";
        Text = quickSettings ? "Opsis — Quick settings / Γρήγορες ρυθμίσεις" : "Opsis — Volume / Ένταση";
        StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true;
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ClientSize = quickSettings ? new Size(460, 520) : style == "Large" ? new Size(420, 228) : new Size(300, 228);
        BackColor = UiTheme.PageBackground; ForeColor = UiTheme.TextPrimary;
        // Quick Settings is the independent Spectrum surface. Only the volume
        // flyout follows a selected historical companion profile.
        string era="Opsis";
        if(!quickSettings)
        {
            try{era=StartStudioPreferences.Read().CompanionMenuStyle;}catch(Exception){}
        }
        bool historical=EraModernControlArt.Any(era)&&!SystemInformation.HighContrast;
        bool spectrum=quickSettings&&!SystemInformation.HighContrast;
        var palette=SpectrumShellStyle.Current;
        if(spectrum){BackColor=palette.Base;ForeColor=palette.Ink;_status.ForeColor=palette.Ink;_mute.ForeColor=palette.Ink;}
        if(SystemInformation.HighContrast){BackColor=SystemColors.Window;ForeColor=SystemColors.WindowText;}
        _volume.SetProfile(era);
        var reload = _reload;
        if (spectrum) _spectrumPalette = palette;
        if(historical)
        {
            Font=EraShellTypography.Body(era);
            BackColor=era=="XP"?Color.FromArgb(236,233,216):era is "8" or "10" or "11"?Color.FromArgb(250,250,250):Color.FromArgb(240,244,248);
            ForeColor=Color.Black;
            _status.ForeColor=ForeColor;_mute.ForeColor=ForeColor;
            EraExplorerControls.Apply(_apply,era,false);
            EraExplorerControls.Apply(reload,era,false);
            _mute.SetProfile(era,false);
        }
        reload.Name = "audio-refresh";
        _feedback.ForeColor = _percent.ForeColor = ForeColor;
        _status.AccessibleName = "Audio output / Έξοδος ήχου";
        _feedback.AccessibleName = "Audio status / Κατάσταση ήχου";
        _percent.AccessibleName = "Volume percentage / Ποσοστό έντασης";
        var root = new TableLayoutPanel { Name = "audio-layout", Dock = DockStyle.Fill, ColumnCount = 1,
            RowCount = quickSettings ? 8 : 5, Padding = new Padding(6), BackColor = Color.Transparent };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,28));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
        root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        if (quickSettings)
        {
            // Fixed shell status and actions remain visible even if the
            // settings links above are scrolled. Audio actions stay last.
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,46));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
        }
        var volumeRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        volumeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        volumeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,52));
        _volume.Dock = DockStyle.Fill;
        _status.Dock = DockStyle.Fill;
        _mute.Dock = DockStyle.Fill;
        volumeRow.Controls.Add(_volume,0,0);
        volumeRow.Controls.Add(_percent,1,0);
        root.Controls.Add(_status,0,0);
        root.Controls.Add(volumeRow,0,1);
        root.Controls.Add(_mute,0,2);
        root.Controls.Add(_feedback,0,3);
        reload.Click += (_, _) => Reload();
        if (quickSettings)
        {
            var shortcuts = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(8), AutoScroll = true,
                FlowDirection=FlowDirection.TopDown,WrapContents=false };
            var network = new Label { AutoSize=true,Margin=new Padding(6),MaximumSize=new Size(390,0) };
            var brightness = new Label { AutoSize=true,Margin=new Padding(6),MaximumSize=new Size(390,0) };
            var plan = new Label { AutoSize=true,Margin=new Padding(6),MaximumSize=new Size(390,0) };
            var links = new FlowLayoutPanel{AutoSize=true,WrapContents=true,MaximumSize=new Size(408,0),Margin=Padding.Empty};
            var battery = new Label { AutoSize = true, Margin = new Padding(6), MaximumSize = new Size(370, 0) };
            void RefreshPower()
            {
                try
                {
                    var power=SystemInformation.PowerStatus;
                    int? level=HistoricalTrayStatus.BatteryPercent(power.BatteryChargeStatus,power.BatteryLifePercent);
                    battery.Text=level is int pct?$"Battery / Μπαταρία: {pct}% · {power.PowerLineStatus}":
                        power.BatteryChargeStatus!=BatteryChargeStatus.Unknown&&power.BatteryChargeStatus.HasFlag(BatteryChargeStatus.NoSystemBattery)?"No battery / Χωρίς μπαταρία":"Battery unavailable / Μη διαθέσιμη μπαταρία";
                }
                catch(Exception){battery.Text="Battery unavailable / Μη διαθέσιμη μπαταρία";}
                try{network.Text=System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()?"Network interface available · Internet not verified / Διαθέσιμη διεπαφή δικτύου":"No active interface / Χωρίς ενεργή διεπαφή";}
                catch(Exception){network.Text="Network unknown / Άγνωστο δίκτυο";}
                brightness.Text=SystemControlService.GetBrightnessSnapshot() is int b?$"Brightness / Φωτεινότητα: {b}%":"Brightness control unavailable / Μη διαθέσιμος έλεγχος φωτεινότητας";
                var active=SystemControlService.GetPowerPlans().Find(x=>x.IsActive);
                plan.Text=active==null?"Power plan unknown / Άγνωστο σχέδιο ενέργειας":"Power / Ενέργεια: "+active.Name;
                foreach(var label in new[]{battery,network,brightness,plan})label.AccessibleName=label.Text;
            }
            const string nativeHeading="Windows shortcuts / Συντομεύσεις Windows";
            var shortcutStatus = new Label { Name="quick-settings-native-status", Dock=DockStyle.Fill,
                AutoEllipsis=true, TextAlign=ContentAlignment.MiddleLeft, Margin=new Padding(6,2,6,2),
                Text=nativeHeading,AccessibleDescription=nativeHeading };
            shortcutStatus.AccessibleName="Windows shortcut status / Κατάσταση συντομεύσεων Windows";
            shortcuts.Controls.AddRange(new Control[]{battery,network,brightness,plan,links});
            var nativeActions=new TableLayoutPanel{Name="quick-settings-native-actions",Dock=DockStyle.Fill,
                ColumnCount=2,RowCount=1,Margin=Padding.Empty};
            nativeActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            nativeActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            void ShortcutFeedback(string text)
            {
                shortcutStatus.Text=text;
                shortcutStatus.AccessibleDescription=text;
            }
            void Link(string text, string uri)
            {
                var button = new Button { Text = text, AutoSize = true };
                button.Click += (_, _) =>
                {
                    if (_readFixture != null || RuntimeSessionPolicy.IsTerminating || SafeModeService.IsSafeMode ||
                        WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold ||
                        AppActivity.Snapshot.Locked || AppActivity.Snapshot.Remote)
                    { ShortcutFeedback("Settings request unavailable / Μη διαθέσιμο αίτημα ρυθμίσεων"); return; }
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true });
                        ShortcutFeedback("Settings requested / Ζητήθηκε άνοιγμα ρυθμίσεων");
                    }
                    catch (Exception) { ShortcutFeedback("Settings unavailable / Μη διαθέσιμες ρυθμίσεις"); }
                };
                if(spectrum)SpectrumShellStyle.ApplyButton(button,palette,false);
                links.Controls.Add(button);
            }
            Link("Network / Δίκτυο", "ms-settings:network");
            Link("Wi-Fi", "ms-settings:network-wifi");
            Link("Night light / Νυχτερινός φωτισμός", "ms-settings:nightlight");
            Link("Bluetooth", "ms-settings:bluetooth");
            Link("Display / Οθόνη", "ms-settings:display");
            Link("Power / Ενέργεια", "ms-settings:powersleep");
            Link("Sound / Ήχος", "ms-settings:sound");
            Link("Notifications / Ειδοποιήσεις", "ms-settings:notifications");
            Link("Lock screen / Spotlight", "ms-settings:lockscreen");
            Link("Start / Έναρξη", "ms-settings:personalization-start");
            Link("Taskbar / Γραμμή εργασιών", "ms-settings:taskbar");
            Button NativeButton(string id,string label,Func<bool> request)
            {
                var button=new Button{Name=id,Text=label,AutoSize=false,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter};
                button.AccessibleName=label.Replace(Environment.NewLine," / ");
                button.Click+=(_,_) =>
                {
                    if(_apply.Enabled)
                    {
                        ShortcutFeedback("Apply or discard audio edits first / Εφαρμογή ή απόρριψη αλλαγών ήχου πρώτα");
                        return;
                    }
                    if(_readFixture!=null)
                    {
                        ShortcutFeedback("Native request unavailable in fixture / Μη διαθέσιμο αίτημα στη δοκιμή");
                        return;
                    }
                    if(request()) Close();
                    else ShortcutFeedback("Windows request not confirmed / Μη επιβεβαιωμένο αίτημα Windows");
                };
                if(spectrum)SpectrumShellStyle.ApplyButton(button,palette,false);
                return button;
            }
            nativeActions.Controls.Add(NativeButton("quick-settings-native-panel",
                "Windows Quick Settings"+Environment.NewLine+"Γρήγορες ρυθμίσεις",VirtualWorkspaces.OpenQuickSettings),0,0);
            nativeActions.Controls.Add(NativeButton("quick-settings-notifications",
                "Windows Notifications"+Environment.NewLine+"Ειδοποιήσεις Windows",VirtualWorkspaces.OpenNotifications),1,0);
            shortcuts.Name = "quick-settings-shortcuts";
            root.Controls.Add(shortcuts,0,4);
            root.Controls.Add(shortcutStatus,0,5);
            root.Controls.Add(nativeActions,0,6);
            Shown += (_, _) => RefreshPower();
            reload.Click += (_, _) => { RefreshPower(); ShortcutFeedback(nativeHeading); };
        }
        if(spectrum){SpectrumShellStyle.ApplyButton(_apply,palette,false);SpectrumShellStyle.ApplyButton(reload,palette,false);}
        var actions = new TableLayoutPanel { Name = "audio-actions", Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        _apply.Dock = reload.Dock = DockStyle.Fill;
        actions.Controls.Add(reload,0,0);
        actions.Controls.Add(_apply,1,0);
        root.Controls.Add(actions,0,quickSettings ? 7 : 4);
        Controls.Add(root);
        _volume.AccessibleName="Volume / Ένταση";
        _volume.ValueChanged += (_, _) => UpdateApply(false);
        _mute.CheckedChanged += (_, _) => UpdateApply(false);
        _apply.Click += (_, _) => ApplyVolume();
        Shown += (_, _) => Reload();
        FormClosed += (_, _) => { if (ReferenceEquals(_current, this)) _current = null; };
    }
    private static AudioSnapshot ReadAudio()
    {
        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var endpoint = device.AudioEndpointVolume;
        return new AudioSnapshot(device.ID, device.FriendlyName, endpoint.MasterVolumeLevelScalar, endpoint.Mute);
    }

    private void Reload(string? message = null)
    {
        _loading = true;
        try
        {
            var snapshot = _readFixture == null ? ReadAudio() : _readFixture();
            if (string.IsNullOrWhiteSpace(snapshot.Id) || !SystemControlService.ValidVolume(snapshot.Volume))
                throw new InvalidOperationException("Invalid audio endpoint snapshot.");
            _originalVolume = snapshot.Volume;
            _originalPercent = Math.Clamp((int)Math.Round(_originalVolume * 100), 0, 100);
            _originalMute = snapshot.Muted;
            _volume.Value = _originalPercent;
            _mute.Checked = _originalMute;
            _deviceId = snapshot.Id;
            _status.Text = snapshot.Name;
            _volume.Enabled = _mute.Enabled = true;
            _feedback.Text = message ?? "Current values / Τρέχουσες τιμές";
        }
        catch (Exception)
        {
            _deviceId = null;
            _status.Text = "Audio unavailable / Μη διαθέσιμος ήχος";
            _volume.Enabled = _mute.Enabled = false;
            _feedback.Text = "Refresh to retry / Ανανέωση για νέα προσπάθεια";
        }
        finally { _loading = false; UpdateApply(true); }
    }

    private void UpdateApply(bool preserveFeedback)
    {
        if (_loading) return;
        bool available = _deviceId != null && _volume.Enabled;
        bool dirty = available && (_volume.Value != _originalPercent || _mute.Checked != _originalMute);
        _apply.Enabled = dirty;
        _reload.Text = dirty ? "Discard / Απόρριψη" : "Refresh / Ανανέωση";
        _reload.AccessibleName = dirty ? "Discard edits and refresh / Απόρριψη αλλαγών και ανανέωση" : _reload.Text;
        if (_spectrumPalette is { } palette)
        {
            SpectrumShellStyle.ApplyButton(_apply,palette,false);
            if (!dirty)
            {
                _apply.BackColor = palette.Base;
                _apply.ForeColor = palette.Edge;
                _apply.FlatAppearance.BorderColor = palette.Base;
                _apply.FlatAppearance.MouseOverBackColor = palette.Base;
                _apply.FlatAppearance.MouseDownBackColor = palette.Base;
            }
        }
        _percent.Text = available ? $"{_volume.Value}%" : "—";
        _apply.AccessibleName = _apply.Text;
        if (!preserveFeedback && available)
            _feedback.Text = dirty ? "Not applied / Μη εφαρμοσμένες αλλαγές" : "Current values / Τρέχουσες τιμές";
    }

    internal static bool HasAudioConflict(float originalVolume, bool originalMute, float currentVolume, bool currentMute, bool editVolume, bool editMute) =>
        (editVolume && (!float.IsFinite(originalVolume) || !float.IsFinite(currentVolume) ||
            Math.Abs(originalVolume - currentVolume) > .005f)) || (editMute && originalMute != currentMute);

    internal static bool AudioReadback(float requested, float actual) =>
        float.IsFinite(requested) && float.IsFinite(actual) && requested >= 0f && requested <= 1f &&
        actual >= 0f && actual <= 1f && Math.Abs(requested-actual)<=.005f;

    private void ApplyVolume()
    {
        // An isolated UI read fixture cannot write to the real host, even if Apply is clicked.
        if (_readFixture != null || !_apply.Enabled || !_volume.Enabled || _deviceId == null || RuntimeSessionPolicy.IsTerminating || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold || SafeModeService.IsSafeMode) return;
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            // Avoid writing an old device's settings to a new device after a switch.
            if (!string.Equals(device.ID, _deviceId, StringComparison.Ordinal)) { Reload("Output changed; review again / Άλλαξε η έξοδος ήχου"); return; }
            var endpoint = device.AudioEndpointVolume;
            bool editVolume = _volume.Value != _originalPercent;
            bool editMute = _mute.Checked != _originalMute;
            if (HasAudioConflict(_originalVolume, _originalMute, endpoint.MasterVolumeLevelScalar, endpoint.Mute, editVolume, editMute))
            {
                Reload("Audio changed elsewhere; review again / Ο ήχος άλλαξε εξωτερικά");
                return;
            }
            // Revalidate the actual default endpoint before each explicit write.
            // A partial/uncertain result is surfaced; never replay or overwrite a
            // concurrent external change to force an apparent success.
            void CheckDefault()
            {
                WindowsUpdateGuard.RequireNativeWrite();
                using var active=enumerator.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
                if (!string.Equals(active.ID,_deviceId,StringComparison.Ordinal))
                    throw new InvalidOperationException("Default audio endpoint changed; refresh.");
            }
            float requested=_volume.Value/100f;
            bool requestedMute=_mute.Checked;
            if(editVolume)
            {
                CheckDefault();
                if(HasAudioConflict(_originalVolume,_originalMute,endpoint.MasterVolumeLevelScalar,endpoint.Mute,true,false))
                    throw new InvalidOperationException("Volume changed externally; refresh.");
                endpoint.MasterVolumeLevelScalar=requested;
                if(!AudioReadback(requested,endpoint.MasterVolumeLevelScalar))
                    throw new InvalidOperationException("Volume readback differs; refresh.");
            }
            if(editMute)
            {
                CheckDefault();
                if(endpoint.Mute!=_originalMute) throw new InvalidOperationException("Mute changed externally; refresh.");
                endpoint.Mute=requestedMute;
                if(endpoint.Mute!=requestedMute) throw new InvalidOperationException("Mute readback differs; refresh.");
            }
            CheckDefault();
            if ((editVolume && !AudioReadback(requested,endpoint.MasterVolumeLevelScalar)) ||
                (editMute && endpoint.Mute!=requestedMute))
                throw new InvalidOperationException("Audio final readback differs; refresh.");
            Reload("Change read back / Η αλλαγή επαληθεύτηκε");
        }
        catch (Exception) { Reload("Result uncertain; review again / Αβέβαιο αποτέλεσμα, ελέγξτε ξανά"); }
    }
}
