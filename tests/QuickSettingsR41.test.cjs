const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.join(__dirname, '..');
const source = fs.readFileSync(path.join(root,'src/Widgets/WidgetEngine.cs'),'utf8');
const widget = source.slice(source.indexOf('private void InitializeNativeQuickSettings()'), source.indexOf('// Νέο widget: χρήση/χωρητικότητα', source.indexOf('private void InitializeNativeQuickSettings()')));
test('Quick Settings exposes all fixed OS destinations without global keyboard hooks', () => {
  const links = [...widget.matchAll(/"ms-settings:([^"]+)"/g)].map(m=>m[1]).sort();
  assert.deepEqual(links, ['bluetooth','display','network','nightlight','notifications','personalization','powersleep','sound']);
  assert.doesNotMatch(widget,/RegisterHotKey|SetWindowsHookEx|SendKeys/);
  assert.match(widget,/AutoScroll = true/);
  assert.match(widget,/SelectionChangeCommitted/);
  assert.match(widget,/if \(plansBox.DroppedDown\) return/);
});
test('Quick Settings respects unavailable hardware and reads real state', () => {
  assert.match(widget,/GetVolumeTarget\(\)/);
  assert.match(widget,/TryToggleMute\(displayedAudio\)/);
  assert.match(widget,/TrySetVolumeAndUnmute\(expected, requested \/ 100f\)/);
  assert.match(widget,/GetBrightnessTarget\(\)/);
  assert.match(widget,/var expected = displayedBrightness;/);
  assert.match(widget,/TrySetBrightness\(expected, requested\)/);
  assert.match(widget,/TrySetActivePowerPlan\(activePlans\[0\]\.Guid/);
  const system = fs.readFileSync(path.join(root,"src/Services/SystemControlService.cs"),"utf8");
  assert.match(system,/GetVolumeSnapshot\(\)/);
  assert.match(system,/SameAudioReading\(expected, ReadDevice\(\), true, true\)/);
  assert.match(system,/GetBrightnessSnapshot\(\) => GetBrightnessTarget\(\)\?\.Percent/);
  assert.match(system,/SameBrightnessReading\(expected, GetBrightnessTarget\(\)\)/);
  assert.match(system,/PowerSetActiveScheme\(IntPtr.Zero, ref requested\) == 0 && ReadActivePowerPlan\(\) == requested/);
  assert.match(widget,/brightnessSlider.Enabled = actual.HasValue/);
  assert.match(widget,/GetIsNetworkAvailable\(\)/);
  assert.match(widget,/HistoricalTrayStatus\.BatteryPercent\(power\.BatteryChargeStatus,power\.BatteryLifePercent\)/);
  const shared = fs.readFileSync(path.join(root,'src/UI/HistoricalTrayStatus.cs'),'utf8');
  const classifier = shared.slice(shared.indexOf('internal static int? BatteryPercent('),shared.indexOf('internal static int? VolumePercent('));
  assert.match(classifier,/BatteryChargeStatus\.NoSystemBattery/);
  assert.match(classifier,/BatteryChargeStatus\.Unknown/);
  assert.match(classifier,/!float\.IsFinite\(fraction\)/);
  assert.match(classifier,/fraction<0f\|\|fraction>1f/);
  assert.match(classifier,/return null/);
  assert.match(widget,/Internet not verified/);
  assert.match(widget,/RefreshBrightnessUi\(\);\s*nextPlanRefresh/);
});
test('Quick Settings localization keys are present in all 14 supported dictionaries', () => {
  const files = fs.readdirSync(path.join(root,'locales')).filter(x=>x.endsWith('.json'));
  assert.equal(files.length,14);
  const keys = ["QuickSettings.Display","QuickSettings.Brightness","QuickSettings.NightLight","QuickSettings.NetworkConnected","QuickSettings.NetworkDisconnected","QuickSettings.Battery","QuickSettings.AcPower","QuickSettings.Mute","QuickSettings.Unmute","QuickSettings.OpenFailed"];
  for(const file of files) {
    const dict=JSON.parse(fs.readFileSync(path.join(root,'locales',file),'utf8'));
    for(const key of keys) assert.ok(typeof dict[key]==='string' && dict[key].trim(), file+': '+key);
  }
});

test('Quick Settings brightness coalesces edits and keeps read/write WMI off the UI thread', () => {
  assert.match(widget,/if \(brightnessWorker \|\| !BrightnessOwnerActive\(\)\) return;/);
  assert.match(widget,/await Task.Run\(SystemControlService.GetBrightnessTarget, brightnessLifetime\)/);
  assert.match(widget,/await Task.Delay\(180, brightnessLifetime\)/);
  assert.match(widget,/if \(revision != brightnessRevision \|\| brightnessSlider.Capture\) continue;/);
  assert.match(widget,/brightnessSlider.Enabled = false;\s*var result = await Task.Run/);
  assert.match(widget,/if \(!pendingBrightness.HasValue\) ApplyBrightnessReading\(reading\)/);
  assert.match(widget,/_quickSettingsActivity = active =>/);
  assert.match(widget,/brightnessEpoch\+\+;\s*pendingBrightness = null;\s*brightnessRevision\+\+/);
  assert.match(widget,/!brightnessLifetime.IsCancellationRequested && expected != null/);
  assert.match(widget,/finally\s*\{\s*brightnessWorker = false;/);
});
test('Quick Settings updates themed controls and reuses the existing subscription owner', () => {
  assert.match(widget,/ThemeManager.Changed -= frameThemeHandler/);
  assert.match(widget,/ThemeManager.Repainted -= frameThemeHandler/);
  assert.match(widget,/frameThemeHandler\?\.Invoke\(\);\s*ApplyQuickSettingsTheme\(\)/);
  assert.match(widget,/button.BackColor = UiTheme.Surface/);
  assert.match(widget,/button.ForeColor = UiTheme.TextPrimary/);
  assert.match(widget,/plansBox.ForeColor = UiTheme.TextPrimary/);
  assert.match(widget,/foreach \(var label in readouts\) label.ForeColor = UiTheme.TextSecondary/);
  assert.match(widget,/status.AutoEllipsis = false/);
  assert.match(widget,/networkLabel.AutoEllipsis = false/);
});

test('Quick Settings invalidates pending brightness edits on every inactive transition', () => {
  assert.match(source, /_quickSettingsActivity\?\.Invoke\(active\)/);
  assert.match(source, /AppActivity.FullscreenChanged -= ActivityChanged;\s*_quickSettingsActivity = null;/);
  assert.match(widget, /int epoch = brightnessEpoch;/);
  assert.match(widget, /if \(!BrightnessOwnerActive\(\) \|\| epoch != brightnessEpoch \|\| !pendingBrightness.HasValue\) return;/);
  assert.match(widget, /if \(!BrightnessOwnerActive\(\) \|\| epoch != brightnessEpoch\) return;\s*ApplyBrightnessReading\(result.Reading\)/);
  assert.match(widget, /brightnessRefreshRequested = active;\s*if \(active\) _ = RunBrightnessAsync\(\);/);
  assert.match(widget, /else if \(brightnessRefreshRequested\) _ = RunBrightnessAsync\(\);/);
});

test('Quick Settings audio edits coalesce, preserve endpoint snapshot, and never undo a subsequent mute', () => {
  assert.match(widget,/if \(volumeWorker \|\| !AudioOwnerActive\(\)\) return;/);
  assert.match(widget,/await Task.Delay\(100, volumeLifetime\)/);
  assert.match(widget,/if \(!AudioOwnerActive\(\) \|\| !pendingVolume.HasValue\) return;/);
  assert.match(widget,/if \(revision != volumeRevision\) continue;/);
  assert.match(widget,/var expected = displayedAudio;\s*pendingVolume = null;/);
  assert.match(widget,/if \(pendingVolume.HasValue \|\| volumeSlider.Capture\) return;\s*ReadVolumeUi\(\);/);
  assert.match(widget,/CancelVolumeEdit\(\); \/\/ explicit mute supersedes any deferred unmute\s*bool verified = displayedAudio != null && SystemControlService.TryToggleMute/);
  assert.match(widget,/brightnessActive = active;\s*CancelVolumeEdit\(\);\s*displayedAudio = null;/);
  assert.match(widget,/if \(active\) ReadVolumeUi\(\);/);
  assert.match(widget,/finally\s*\{\s*volumeWorker = false;/);
});

test('Quick Settings compact layout preserves usable slider space and measures localized rows', () => {
  assert.match(widget,/new ColumnStyle\(SizeType.Percent, 30\)/);
  assert.match(widget,/new ColumnStyle\(SizeType.Percent, 50\)/);
  assert.match(widget,/new ColumnStyle\(SizeType.Percent, 20\)/);
  assert.match(widget,/SystemInformation.VerticalScrollBarWidth/);
  assert.match(widget,/TextRenderer.MeasureText\(b.Text, b.Font/);
  assert.match(widget,/TextFormatFlags.WordBreak \| TextFormatFlags.NoPadding/);
  assert.match(widget,/height = Math.Max\(baseline, 3 \* buttonHeight\)/);
  assert.match(widget,/DpiChanged \+= \(_, _\) => ArrangeQuickSettings\(\)/);
  assert.match(widget,/status.TextChanged \+= \(_, _\) => ArrangeQuickSettings\(\)/);
});
