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

test('active R5 branch uses the full existing host and opt-in composition gates without repinning', () => {
    const workflow = read('.github/workflows/plugin-compatibility.yml');
    const active = 'roadmap/r41-5-spectrum-brand';
    assert.ok(workflow.split('\n').find(line => line.includes('branches: [') && line.includes(active)));
    assert.ok(workflow.includes("$targetBranch -eq '" + active + "') { $targetBranch = 'develop/3.6.0.3800' }"));
    const consumerConditions = workflow.split('\n').filter(line => line.includes("github.ref_name == 'develop/3.6.0.3750'"));
    assert.equal(consumerConditions.length, 7);
    for (const line of consumerConditions) {
        assert.ok(line.includes("github.ref_name == '" + active + "'"), line);
        assert.ok(line.includes("github.base_ref == '" + active + "'"), line);
    }
    const preview = read('.github/workflows/r41-signature-host-preview.yml');
    assert.ok(preview.includes(active));
    assert.ok(preview.includes("'src/Widgets/DeskStripWindow.cs'"));
    assert.ok(preview.includes('521428b3e98c5591a4a29f77f8cd1c374a4b518c'));
    const lock = JSON.parse(read('suite/ecosystem-lock.json'));
    assert.equal(lock.shared.uiFileVersion, '0.7.0.0');
    assert.equal(lock.shared.uiEvidence.source, '86e34e326175d818b8e9de756c2bc2a84fe741b6');
    assert.equal(lock.shared.uiEvidence.gitBlob, '0a6bd61c1fa6e2de861643114b25643219552b00');
    assert.equal(lock.policy.productionApproval, false);
});
