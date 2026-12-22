'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname,'..');
const source = p => fs.readFileSync(path.join(root,p),'utf8');
const catalog = JSON.parse(source('suite/apps.json'));

test('family catalogue includes each independent companion application exactly once', () => {
  const ids = catalog.apps.map(a => a.id);
  assert.equal(new Set(ids).size, ids.length, 'duplicate family app identifiers');
  for (const [id,repo] of [['opsis','Opsis'],['newscrawler','OpsisNewsCrawler'],['chronikologio','san-shmera'],['mediasuite','OpsisMediaSuite']]) {
    const app = catalog.apps.find(a => a.id === id);
    assert.ok(app, `missing ${id}`);
    assert.equal(app.repo, repo);
    assert.ok(app.paths.length, `${id} has no executable candidate`);
  }
});

test('Chronikologio installer and plugin contract are mapped correctly', () => {
  const c = catalog.apps.find(a => a.id === 'chronikologio');
  assert.equal(c.installerAsset, '^ChronikologioSetup\\.exe$');
  assert.ok(c.paths.some(p => p.endsWith('Chronikologio\\Chronikologio.exe')));
  assert.ok(c.capabilities.el.some(p => p.includes('Σαν σήμερα')));
});

test('standalone Media Suite is treated as an external program, not a .NET plugin', () => {
  const m = catalog.apps.find(a => a.id === 'mediasuite');
  assert.ok(m.paths.some(p => p.includes('Opsis Media Suite.exe')));
  assert.doesNotMatch(m.paths.join(' '), /Plugin\.dll/i);
});

test('plugin host shares both contract and Opsis.UI singleton assemblies', () => {
  const host = source('src/Services/PluginHost.cs');
  assert.match(host,/typeof\(IOpsisNewsCrawlerPlugin\)\.Assembly/);
  assert.match(host,/typeof\(Opsis\.UI\.FlatButton\)\.Assembly/);
  assert.match(host,/CompatibleHostAssembly\(name, sharedUiAssembly\)/);
  assert.match(host,/available\.Version >= requested\.Version/);
  assert.match(host,/RequireDependencyIdentity\(requested, host\.GetName\(\)\)/);
  assert.match(host,/AssemblyName\.ReferenceMatchesDefinition\(requested, available\)/);
  assert.match(host,/token\.SequenceEqual\(available\.GetPublicKeyToken\(\)/);
});

test('host compatibility diagnostic reports both plugin IDs and registered feeds', () => {
  const d = source('src/Services/DesktopDiagnostics.cs');
  assert.match(d,/ids=\{/);
  assert.match(d,/PluginFeeds\.All\(\)/);
});

test('version metadata uses the single 3.6.0.3800 development identity', () => {
  assert.match(source('Opsis.csproj'), /<Import Project="Version\.props"/);
  assert.match(source('Version.props'), /<OpsisAppVersion>3\.6\.0\.3800<\/OpsisAppVersion>/);
  assert.match(source('Version.props'), /<InformationalVersion>\$\(OpsisAppVersion\)<\/InformationalVersion>/);
  assert.doesNotMatch(source('Version.props'), /source-preview/);
  assert.match(source('installer.iss'), /GetFileVersion\(PublishDir/);
});


test('new DLL plugins use 1.0.0.0 while shared host ABI remains versioned independently', () => {
  const workflow = source('.github/workflows/plugin-compatibility.yml');
  const gate = source('tools/check-plugin-dll-versions.ps1');
  assert.match(workflow, /check-plugin-dll-versions\.ps1 -CrawlerDir plugin-crawler -ChronikologioDir plugin-chronikologio -HostDir publish/);
  assert.match(gate, /File='OpsisNewsCrawler\.OpsisPlugin\.dll'; Assembly='OpsisNewsCrawler\.OpsisPlugin'; Version='1\.0\.0\.0'/);
  assert.match(gate, /File='Chronikologio\.OpsisPlugin\.dll'; Assembly='Chronikologio\.OpsisPlugin'; Version='1\.0\.0\.0'/);
  assert.match(gate, /\$identity\.Version\.ToString\(\) -ne \$spec\.Version/);
  assert.match(gate, /File='OpsisNewsCrawler\.Plugin\.Abstractions\.dll'; Assembly='OpsisNewsCrawler\.Plugin\.Abstractions'; Version='1\.0\.0\.0'/);
  assert.match(gate, /File='Opsis\.UI\.dll'; Assembly='Opsis\.UI'; Version='0\.1\.0\.0'/);
  assert.match(workflow, /Get-FileHash -LiteralPath \$group\.host -Algorithm SHA256/);
  assert.match(workflow, /Incompatible shared DLL/);
});

test('runtime plugin diagnostics surface the full four-part DLL version', () => {
  const diag = source('src/Services/DesktopDiagnostics.cs');
  assert.match(diag, /versions=\{/);
  assert.match(diag, /p\.Id \+ "@" \+ p\.Version/);
  assert.match(diag, /pluginDlls=\{/);
  const workflow = source('.github/workflows/plugin-compatibility.yml');
  for (const id of ['giorstergiopoulos', 'chronikologio']) assert.ok(workflow.includes(id));
  assert.match(workflow, /@1\\\.0\\\.0\\\.0/);
});


test('published plugin style is idempotent to avoid unnecessary SSD writes and watcher wakeups', () => {
  const code = source('src/Services/PluginUiStyle.cs');
  assert.match(code, /File\.Exists\(FilePath\)/);
  assert.match(code, /style\.GetString\(\) == Current/);
  assert.match(code, /JsonDocument\.Parse/);
});


test('Media Suite family card reflects the actual converter/player/photo capabilities', () => {
  const media = catalog.apps.find(a => a.id === 'mediasuite');
  assert.match(media.tagline.en, /converter and photo editor/);
  assert.ok(media.capabilities.en.some(v => v.includes('FFmpeg')));
  assert.ok(media.capabilities.el.some(v => v.includes('υπότιτλους')));
  assert.ok(media.capabilities.en.some(v => v.includes('20 languages')));
});

test('compatibility workflow pins reproducible provider commits and exact host source', () => {
  const workflow = source('.github/workflows/plugin-compatibility.yml');
  for (const provider of ['crawler', 'chronikologio']) {
    const input = workflow.match(new RegExp("inputs\\." + provider + "_ref \\|\\| '([a-f0-9]{40})'"));
    assert.ok(input, provider + ' must pin a full SHA');
    assert.ok(workflow.includes("default: '" + input[1] + "'"), provider + ' dispatch default must match PR pin');
  }
  const mediaPins = [...workflow.matchAll(/repository: gs-applabs\/OpsisMediaSuite\s+ref: ([^\r\n]+)/g)].map(m => m[1].trim());
  assert.equal(mediaPins.length, 2, 'both the live test and standalone suite test must pin the same provider');
  assert.equal(mediaPins[0], mediaPins[1]);
  const expectedSelector = "(github.ref_name == 'develop/3.6.0.3750' || github.ref_name == 'develop/3.6.0.3800' || github.base_ref == 'develop/3.6.0.3800' || github.ref_name == 'roadmap/r41-5-spectrum-brand' || github.base_ref == 'roadmap/r41-5-spectrum-brand' || startsWith(github.head_ref, 'codex/3750-') || startsWith(github.ref_name, 'codex/3750-'))";
  const prefix = '$' + '{{ ' + expectedSelector + " && '";
  const suffix = "' || '52c49db046a74c55edb046fc8df4b12d12cadce3' }}";
  assert.ok(mediaPins[0].startsWith(prefix) && mediaPins[0].endsWith(suffix), 'legacy pin and branch selector must stay exact');
  const currentPin = mediaPins[0].slice(prefix.length, -suffix.length);
  assert.match(currentPin, /^[a-f0-9]{40}$/, '3750 provider must pin a full SHA, never a branch');
  assert.notEqual(currentPin, '52c49db046a74c55edb046fc8df4b12d12cadce3');
  assert.equal(currentPin, 'fe9a6d3668564194d8c900005fe1c9e735a2e8fd', 'active development and R5 lane retain the exact approved media provider');
  assert.match(workflow, /ref: \$\{\{ github\.event\.pull_request\.head\.sha \|\| github\.sha \}\}/);
  assert.match(workflow, /compat-results\/source-identities\.json/);
});

test('PowerShell ABI gate uses terminating errors rather than stale native exit status', () => {
  const workflow = source('.github/workflows/plugin-compatibility.yml');
  const start = workflow.indexOf('name: Verify plugin 1.0.0.0 and host ABI identities');
  const end = workflow.indexOf('name: Verify exact shared assembly identities', start);
  assert.ok(start >= 0 && end > start);
  const step = workflow.slice(start,end);
  assert.match(step, /\$ErrorActionPreference = 'Stop'/);
  assert.match(step, /& \.\/tools\/check-plugin-dll-versions\.ps1/);
  assert.doesNotMatch(step, /if\s*\(\s*\$LASTEXITCODE/);
  const gate = source('tools/check-plugin-dll-versions.ps1');
  assert.match(gate, /throw .*incompatible assembly identity/);
  assert.match(gate, /throw .*FileVersion=/);
});

test('Executable paths never contain DLLs; bridge metadata separate',()=>{
 for(const a of catalog.apps) assert.ok(a.paths.every(p=>/\.exe$/i.test(p)),a.id);
 for(const id of ['newscrawler','chronikologio','mediasuite']) assert.match(catalog.apps.find(a=>a.id===id).pluginDll,/Plugin\.dll$/i);
});

test('OPSIS 3+ requires certified UI 0.6.1 and current development pins', () => {
  const lock = JSON.parse(source('suite/ecosystem-lock.json'));
  const compat = JSON.parse(source('suite/plugin-compatibility.json'));
  const bytes = fs.readFileSync(path.join(root, 'lib/Opsis.UI.dll'));
  const digest = require('node:crypto').createHash('sha256').update(bytes).digest('hex');
  assert.equal(lock.shared.minimumUiFileVersionForHost3Plus, '0.6.1.0');
  assert.equal(compat.sharedUi.fileVersion, lock.shared.uiFileVersion);
  assert.equal(lock.host, '3.6.0.3800');
  assert.equal(lock.shared.uiFileVersion, '0.7.0.0');
  assert.equal(lock.shared.uiEvidence.retainedCommit, '55271412f29883642949f5391263da029aaf33c5');
  assert.equal(lock.shared.previousUiEvidence.sha256, '73348d684f16f508402cd488f56e71f5779a9e33e325a2518b7924d647231095');
  assert.equal(bytes.length, lock.shared.uiEvidence.bytes);
  assert.equal(digest, lock.shared.uiEvidence.sha256);
  assert.equal(compat.sharedUi.sha256, digest);
  assert.ok(source('Opsis.csproj').includes('<OpsisCertifiedUiSha256>' + digest.toUpperCase() + '</OpsisCertifiedUiSha256>'));
  for (const [provider, input] of [['crawler','crawler_ref'], ['chronikologio','chronikologio_ref']]) {
    const pin = lock.developmentCompatibility[provider].source;
    assert.ok(source('.github/workflows/plugin-compatibility.yml').includes("inputs." + input + " || '" + pin + "'"));
  }
  assert.equal(lock.policy.productionApproval, false);
});

test('compatibility workflow retains exactly one provider gate and complete certified hash check', () => {
  const workflow = source('.github/workflows/plugin-compatibility.yml');
  assert.equal((workflow.match(/^  media-suite:/gm) || []).length, 1);
  assert.equal((workflow.match(/name: Load both plugins inside Opsis and verify calendar \+ feeds/g) || []).length, 1);
  assert.ok(workflow.includes("$lockedHash -notmatch '^[a-fA-F0-9]{64}$' -or"));
  assert.ok(workflow.includes("throw 'Host shared UI differs from the certified ecosystem lock'"));
});


test('retired Appearance is absent from active catalogs but its exact negative fixture remains', () => {
  const lock=JSON.parse(source('suite/ecosystem-lock.json'));
  const dev=JSON.parse(source('suite/development-lock.json'));
  const compat=JSON.parse(source('suite/plugin-compatibility.json'));
  assert.ok(!catalog.apps.some(x=>x.id==='appearance'||x.repo==='OpsisAppearance'));
  for(const manifest of [lock,dev]) {
    assert.ok(!manifest.providers.some(x=>x.id==='appearance'));
    assert.equal(manifest.legacyProviders.filter(x=>x.id==='appearance'&&x.status==='retired').length,1);
  }
  assert.ok(!compat.plugins.some(x=>x.dll==='OpsisAppearancePlugin.dll'));
  assert.equal(compat.legacyPlugins.filter(x=>x.dll==='OpsisAppearancePlugin.dll'&&x.status==='retired').length,1);
  const fixture=lock.legacyProviders.find(x=>x.id==='appearance');
  assert.equal(fixture.tag,'v1.7.5');
  assert.match(fixture.assets.find(x=>x.name==='OpsisAppearance-Plugin-1.7.5.zip').sha256,/^[a-f0-9]{64}$/);
  assert.match(source('src/Services/PluginHost.cs'),/ReplacedPluginDlls = \{ "OpsisAppearancePlugin\.dll" \}/);
  assert.match(source('src/Services/PluginCompatibilityCatalog.cs'),/PluginHost\.ReplacedPluginDlls\.Any/);
  const workflow=source('.github/workflows/3600-family-validation.yml');
  assert.ok(workflow.includes('$lock.legacyProviders | Where-Object id -eq $spec.id'));
  assert.ok(workflow.includes("Legacy Appearance exclusion not evidenced"));
});


test('compatibility workflow scopes Node discovery to active tests, never archived QA', () => {
  const workflow = source('.github/workflows/plugin-compatibility.yml');
  assert.ok(workflow.includes('Get-ChildItem -LiteralPath tests -Recurse -File'));
  assert.ok(workflow.includes('node --test @testFiles'));
  assert.ok(workflow.includes("throw 'No active Node tests found'"));
  assert.doesNotMatch(workflow, /^\s*node --test\s*$/m);
});


test('Crawler P0 environment preserves dispatch admission and all Windows shell holds', () => {
  const host = source('src/Services/PluginHost.cs');
  assert.match(host, /NotifyCrawlerP0EnvironmentChanged\(\)[\s\S]*?Snap\(\)\.Where\(CanDispatch\)/);
  assert.match(host, /shellHold \|= WindowsUpdateGuard\.RequiresReview \|\| WindowsUpdateGuard\.RuntimeHold \|\|\s*WindowsUpdateGuard\.RestartRequired/);
  assert.match(host, /DeskStripHostEngine\.SessionPermitted && DeskStripHostEngine\.Instance\.GetSettings\(\)\.StartEnabled/);
  assert.match(host, /GetMethod\("SetOpsisP0Environment"/);
  assert.match(host, /WeatherService\.GetWallpaperWeatherJsonAsync\(latitude, longitude\)/);
});


test('additive native plugin widgets use owner-scoped safe IDs and current admission', () => {
  const host = source('src/Services/PluginHost.cs');
  const widget = source('src/Widgets/WidgetEngine.cs');
  const main = source('src/UI/MainWindow.cs');
  assert.match(host, /AdditionalWidgetId[\s\S]*?SHA256\.HashData[\s\S]*?owner\.ToUpperInvariant\(\)[\s\S]*?key\.ToUpperInvariant\(\)/);
  assert.match(host, /GetAdditionalWidgets\(\)[\s\S]*?Snap\(\)\.Where\(CanDispatch\)/);
  assert.match(host, /provider\.GetWidgets\(\)\.Take\(64\)/);
  assert.match(host, /results\.Count >= 32/);
  assert.match(host, /if \(!CanDispatch\(owner\)\) return null;/);
  assert.match(widget, /else if \(widgetId\.StartsWith\("plugin-", StringComparison\.OrdinalIgnoreCase\)\)\s*InitializeAdditionalPluginWidget\(widgetId\);\s*else\s*_ = InitializeWebViewAsync\(\)/);
  assert.match(widget, /!PluginHost\.IsAdditionalWidgetId\(id\)/);
  assert.match(widget, /PluginHost\.Instance\.Changed -= _additionalWidgetChanged/);
  assert.match(widget, /area\.Dispose\(\);\s*Close\(\)/);
  assert.match(main, /FindAdditionalWidget\(id\) != null[\s\S]*?RequestWidget\(id,/);
});


test('historical Windows audit workflows discover only active Node tests', () => {
  for (const name of ['windows-audit.yml', '3.0-rc-vm-audit.yml', 'rc2-extra-gates.yml', '3600-family-validation.yml']) {
    const workflow = source('.github/workflows/' + name);
    assert.ok(workflow.includes('Get-ChildItem -LiteralPath tests -Recurse -File'), name);
    assert.ok(workflow.includes('node --test @testFiles'), name);
    assert.ok(workflow.includes("throw 'No active Node tests found'"), name);
    assert.doesNotMatch(workflow, /^\s*node --test\s*$/m, name);
  }
});


test('app widget catalog remains visible and reconciles late plugin availability without a second timer', () => {
  const main = source('src/UI/MainWindow.cs');
  const page = main.slice(main.indexOf('private void ShowWidgets()'), main.indexOf('private void ShowDeskZones()'));
  assert.match(page, /AddSection\(panel, StudioText\("Additional app widgets"/);
  assert.match(page, /entries\.Length == 0/);
  assert.match(page, /lastPluginWidgets\.SequenceEqual\(entries\)/);
  assert.match(page, /widgetsRefreshTimer\.Tick[\s\S]*?RefreshPluginWidgets\(\)[\s\S]*?RefreshActiveList\(\)/);
  assert.match(page, /Screen\.FromControl\(panel\)\.WorkingArea/);
  assert.match(page, /displayName = lastPluginWidgets/);
});
