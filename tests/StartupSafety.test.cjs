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
