const test = require('node:test'), assert = require('node:assert'), fs = require('node:fs'), path = require('node:path');
const read = f => fs.readFileSync(path.join(__dirname, '..', f), 'utf8');
test('the WebView2 process tree is never suspended', () => {
  for (const dir of ['src/Widgets', 'src/Services'])
    for (const file of fs.readdirSync(path.join(__dirname, '..', dir)).filter(f => f.endsWith('.cs')))
      assert.doesNotMatch(read(dir + '/' + file), /NtSuspendProcess|SuspendThread/, file);
});
test('only the Crawler under the protected install folder skips approval', () => {
  const host = read('src/Services/PluginHost.cs');
  assert.match(host, /if \(!trustedRoot \|\| isWorker\) return false;/);
  assert.match(host, /entrypoints\.Length == 1 && Path\.GetFileName\(entrypoints\[0\]\)\.Equals\(CurrentCrawlerDll/);
  assert.match(host, /&& !IsBundledCrawlerPackage\(folder, trustedRoot, worker != null\)\)/);
});
test('the release installer carries its own .NET, so a runtime update cannot break the running app', () => {
  assert.match(read('installer/build.ps1'), /dotnet publish .*--self-contained true/);
  assert.doesNotMatch(read('installer.iss'), /DotNetDesktop11Present/);
  assert.doesNotMatch(read('installer/dependencies.iss'), /DotNet|dotnet/);
});
test('a plugin safety hold is said in the tray and in plugins.log, not only in the host log', () => {
  const tray = read('src/Widgets/TrayApplicationContext.cs');
  assert.match(tray, /PluginHoldLabel\(AppSettings\.Peek\(\)\.PluginsEnabled \? PluginHost\.Instance\.CrawlerSafetyHoldReason\(\)/);
  assert.match(tray, /RotatingLogger\.WritePlugin\("A Windows update is waiting for review/);
  for (const reason of ['windows-review', 'compatibility-restart', 'safe-mode']) assert.match(tray, new RegExp('"' + reason + '" => '));
});
test('only the protected bundled Crawler runs while a Windows update waits for review', () => {
  const host = read('src/Services/PluginHost.cs');
  assert.match(host, /runtimeHold \|\| reviewPending && !bundledCrawler/);
  assert.match(host, /if \(!IsBundledCrawlerPackage\(folder, trustedRoot, isWorker\)\) return false;/);
  assert.match(host, /if \(!RememberBundledCrawler\(folder, trustedRoot\) && review\) continue;/);
  assert.match(host, /!WindowsUpdateGuard\.RuntimeHold && IsKnownBundledCrawler\(p\.Folder\)\) PushCrawlerP0Environment/);
});
