'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const read = p => fs.readFileSync(path.join(__dirname, '..', p), 'utf8');
test('About update action follows the GearWin check/install/notes/progress model', () => {
    const source = read('src/UI/MainWindow.Updates.cs');
    for (const key of ['About.UpdateCheckNow','About.UpdateInstall','About.UpdateOpen','About.UpdateCurrentVersion']) assert.ok(source.includes(key), key);
    assert.match(source, /emphasized: true/);
    assert.match(source, /new ProgressBar/);
    assert.match(source, /install\.Visible = offer\?\.Install != null/);
    assert.match(source, /notes\.Visible = offer\?\.Page != null/);
    assert.match(source, /row\.Disposed \+= \(_, _\) => active\?\.Cancel\(\)/);
    assert.match(source, /UpdateInstallerService\.DownloadAsync/);
    assert.match(source, /PluginPackageMaintenance\.StageOfficialReplacementAsync/);
    const about = read('src/UI/MainWindow.cs');
    assert.match(about, /AddOpsisUpdateAction\(buildCard\)/);
    assert.match(about, /AddPluginUpdateAction\(details, capturedId, captured\.Name, captured\.Version\)/);
    assert.doesNotMatch(about, /Build and dependencies/);
});
test('compatibility workflow selects target branch, not synthetic PR ref', () => {
    const workflow = read('.github/workflows/plugin-compatibility.yml');
    assert.match(workflow, /\$targetBranch = if \(\$env:GITHUB_BASE_REF\)/);
    assert.match(workflow, /\$expectedHost = if \(\$targetBranch -in @\('develop\/3\.6\.0\.3750','develop\/3\.6\.0\.3800'\)\)/);
    assert.match(workflow, /VersionInfo\.FileVersion -ne \$expectedHost/);
});
