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
  assert.match(widget,/TrySetVolumeAndUnmute\(displayedAudio, volumeSlider.Value/);
  assert.match(widget,/GetBrightnessTarget\(\)/);
  assert.match(widget,/TrySetBrightness\(displayedBrightness, brightnessSlider.Value\)/);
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
