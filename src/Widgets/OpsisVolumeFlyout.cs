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
    private readonly TrackBar _volume = new() { Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, Dock = DockStyle.Top };
    private readonly CheckBox _mute = new() { Text = "Mute / Σίγαση", Dock = DockStyle.Top };
    private readonly Label _status = new() { Dock = DockStyle.Top, Height = 48, AutoEllipsis = true };
    private bool _loading;
    private string? _deviceId;
    private float _originalVolume;
    private int _originalPercent;
    private bool _originalMute;
    private readonly Button _apply = new() { Text = "Apply / Εφαρμογή", Dock = DockStyle.Bottom, Height = 34, Enabled = false };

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
        ClientSize = quickSettings ? new Size(420, 345) : style == "Large" ? new Size(420, 200) : new Size(300, 180);
        BackColor = UiTheme.PageBackground; ForeColor = UiTheme.TextPrimary;
        var reload = new Button { Text = "Refresh / Ανανέωση", Dock = DockStyle.Bottom, Height = 30 };
        reload.Click += (_, _) => Reload();
        if (quickSettings)
        {
            var shortcuts = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(6), AutoScroll = true };
            var battery = new Label { AutoSize = true, Margin = new Padding(6), MaximumSize = new Size(370, 0) };
            void RefreshPower()
            {
                var power = SystemInformation.PowerStatus;
                battery.Text = power.BatteryChargeStatus == BatteryChargeStatus.Unknown
                    ? "Battery unavailable / Μη διαθέσιμη μπαταρία"
                    : power.BatteryChargeStatus.HasFlag(BatteryChargeStatus.NoSystemBattery) ? "AC / Χωρίς μπαταρία"
                    : $"Battery / Μπαταρία: {Math.Round(power.BatteryLifePercent * 100)}% · {power.PowerLineStatus}";
            }
            shortcuts.Controls.Add(battery);
            void Link(string text, string uri)
            {
                var button = new Button { Text = text, AutoSize = true };
                button.Click += (_, _) =>
                {
                    if (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold) return;
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true }); }
                    catch (Exception ex) { _status.Text = ex.Message; }
                };
                shortcuts.Controls.Add(button);
            }
            Link("Wi-Fi / Δίκτυο", "ms-settings:network-wifi");
            Link("Bluetooth", "ms-settings:bluetooth");
            Link("Display / Οθόνη", "ms-settings:display");
            Link("Power / Ενέργεια", "ms-settings:powersleep");
            Link("Sound / Ήχος", "ms-settings:sound");
            Link("Notifications / Ειδοποιήσεις", "ms-settings:notifications");
            var native = new Button { Text = "Windows Quick Settings", AutoSize = true };
            native.Click += (_, _) =>
            {
                if (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold) return;
                Close(); VirtualWorkspaces.OpenQuickSettings();
            };
            shortcuts.Controls.Add(native);
            Controls.Add(shortcuts);
            Shown += (_, _) => RefreshPower();
            reload.Click += (_, _) => RefreshPower();
        }
        Controls.Add(_apply); Controls.Add(reload); Controls.Add(_mute); Controls.Add(_volume); Controls.Add(_status);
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
        (editVolume && Math.Abs(originalVolume - currentVolume) > .005f) || (editMute && originalMute != currentMute);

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
            if (editVolume) endpoint.MasterVolumeLevelScalar = _volume.Value / 100f;
            if (editMute) endpoint.Mute = _mute.Checked;
            Reload();
        }
        catch (Exception ex) { _status.Text = "Audio unavailable: " + ex.Message; }
    }
}
