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
    private bool _loading;
    private string? _deviceId;
    private float _originalVolume;
    private int _originalPercent;
    private bool _originalMute;
    private readonly EraCommandButton _apply = new() { Text = "Apply / Εφαρμογή", Dock = DockStyle.Bottom, Height = 34, Enabled = false };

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

    private OpsisVolumeFlyout(string style, bool quickSettings)
    {
        Text = quickSettings ? "Opsis — Quick settings / Γρήγορες ρυθμίσεις" : "Opsis — Volume / Ένταση";
        StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true;
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ClientSize = quickSettings ? new Size(460, 430) : style == "Large" ? new Size(420, 200) : new Size(300, 180);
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
        var reload = new EraCommandButton { Text = "Refresh / Ανανέωση", Dock = DockStyle.Bottom, Height = 30 };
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
            shortcuts.Controls.AddRange(new Control[]{battery,network,brightness,plan,links});
            void Link(string text, string uri)
            {
                var button = new Button { Text = text, AutoSize = true };
                button.Click += (_, _) =>
                {
                    if (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold) return;
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true }); }
                    catch (Exception ex) { _status.Text = ex.Message; }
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
            var native = new Button { Text = "Windows Quick Settings", AutoSize = true };
            native.Click += (_, _) =>
            {
                if (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold) return;
                try { WindowsUpdateGuard.RequireNativeWrite(); Close(); VirtualWorkspaces.OpenQuickSettings(); }
                catch (Exception ex) { if (!IsDisposed) _status.Text=ex.Message; }
            };
            if(spectrum)SpectrumShellStyle.ApplyButton(native,palette,false);
            links.Controls.Add(native);
            var notifications = new Button { Text = "Windows Notifications / Ειδοποιήσεις Windows", AutoSize = true };
            notifications.Click += (_, _) =>
            {
                try { WindowsUpdateGuard.RequireNativeWrite(); Close(); VirtualWorkspaces.OpenNotifications(); }
                catch (Exception ex) { if (!IsDisposed) _status.Text=ex.Message; }
            };
            if(spectrum)SpectrumShellStyle.ApplyButton(notifications,palette,false);
            links.Controls.Add(notifications);
            Controls.Add(shortcuts);
            Shown += (_, _) => RefreshPower();
            reload.Click += (_, _) => RefreshPower();
        }
        if(spectrum){SpectrumShellStyle.ApplyButton(_apply,palette,false);SpectrumShellStyle.ApplyButton(reload,palette,false);}
        Controls.Add(_apply); Controls.Add(reload); Controls.Add(_mute); Controls.Add(_volume); Controls.Add(_status);
        _volume.AccessibleName="Volume / Ένταση";
        _volume.ValueChanged += (_, _) => UpdateApply();
        _mute.CheckedChanged += (_, _) => UpdateApply();
        _apply.Click += (_, _) => ApplyVolume();
        Shown += (_, _) => Reload();
        FormClosed += (_, _) => { if (ReferenceEquals(_current, this)) _current = null; };
    }
    private void Reload()
    {
        _loading = true;
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            _originalVolume = device.AudioEndpointVolume.MasterVolumeLevelScalar;
            _originalPercent = Math.Clamp((int)Math.Round(_originalVolume * 100), 0, 100);
            _originalMute = device.AudioEndpointVolume.Mute;
            _volume.Value = _originalPercent;
            _mute.Checked = _originalMute;
            _deviceId = device.ID;
            _status.Text = device.FriendlyName;
            _volume.Enabled = _mute.Enabled = true;
        }
        catch (Exception ex) { _status.Text = "Audio unavailable: " + ex.Message; _volume.Enabled = _mute.Enabled = false; }
        finally { _loading = false; UpdateApply(); }
    }

    private void UpdateApply()
    {
        if (_loading) return;
        _apply.Enabled = _volume.Enabled && (_volume.Value != _originalPercent || _mute.Checked != _originalMute);
        _apply.Text = _apply.Enabled ? "Apply / Εφαρμογή" : "Applied / Εφαρμόστηκε";
    }

    internal static bool HasAudioConflict(float originalVolume, bool originalMute, float currentVolume, bool currentMute, bool editVolume, bool editMute) =>
        (editVolume && (!float.IsFinite(originalVolume) || !float.IsFinite(currentVolume) ||
            Math.Abs(originalVolume - currentVolume) > .005f)) || (editMute && originalMute != currentMute);

    internal static bool AudioReadback(float requested, float actual) =>
        float.IsFinite(requested) && float.IsFinite(actual) && requested >= 0f && requested <= 1f &&
        actual >= 0f && actual <= 1f && Math.Abs(requested-actual)<=.005f;

    private void ApplyVolume()
    {
        if (!_volume.Enabled || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold || SafeModeService.IsSafeMode) return;
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            // Avoid writing an old device's settings to a new device after a switch.
            if (!string.Equals(device.ID, _deviceId, StringComparison.Ordinal)) { Reload(); return; }
            var endpoint = device.AudioEndpointVolume;
            bool editVolume = _volume.Value != _originalPercent;
            bool editMute = _mute.Checked != _originalMute;
            if (HasAudioConflict(_originalVolume, _originalMute, endpoint.MasterVolumeLevelScalar, endpoint.Mute, editVolume, editMute))
            {
                Reload();
                _status.Text = "Audio changed elsewhere; review refreshed values / Ο ήχος άλλαξε εξωτερικά.";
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
            Reload();
        }
        catch (Exception ex) { Reload(); _status.Text = "Audio result may be partial / Ελέγξτε ξανά: " + ex.Message; }
    }
}
