const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const root = path.join(__dirname, '..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const approved = '35a74f4e3752d8f899742c9ca7f6e726770a3d09953492f10ac9eb125f69e539';

test('the approved Opsis intro (R5) is shipped unchanged and verified by the build and installer', () => {
  const bytes = fs.readFileSync(path.join(root, 'tools', 'intro', 'r5', 'intro.mp4'));
  assert.equal(crypto.createHash('sha256').update(bytes).digest('hex'), approved);
  assert.ok(read('tools/intro/r5/IntroR5.targets').includes(approved));
  assert.ok(read('installer/build.ps1').includes(approved));
  const setup = read('installer.iss');
  assert.match(setup, /Required OPSIS intro asset missing: intro\.mp4/);
  assert.doesNotMatch(setup, /intro\.webm/);
});

test('the intro shows only the Spectrum artwork and stays skippable', () => {
  const html = read('assets/intro/index.html');
  assert.doesNotMatch(html, /<video|plate|caption|poster-clean/);
  assert.match(html, /<audio id="intro"[^>]+src="intro\.mp4"/);
  assert.deepEqual(html.match(/<img\b[^>]*>/g), ['<img id="spectrum" src="spectrum-logo.png" alt="OPSIS Spectrum">']);
  const installer = read('installer.iss');
  assert.doesNotMatch(installer, /caption-plate/);
  const run = installer.split(/\r?\n/).find(line => line.includes('Parameters: "--installer-intro {language}"'));
  assert.ok(run && run.includes('waituntilterminated') && run.includes('skipifsilent'));
  assert.doesNotMatch(run, /postinstall|Description:/);
  assert.match(read('src/UI/InstallerIntro.cs'), /private void ShowFallback\(\)/);
  const js = read('assets/intro/intro.js');
  assert.match(js, /Escape/);
  assert.match(js, /prefers-reduced-motion/);
  new Function(js);
});


test('installer poster and Explorer package identity use canonical Spectrum derivatives', () => {
  const {execFileSync}=require('node:child_process');
  execFileSync(process.execPath,['tools/branding/build-spectrum-icons.cjs','--check'],{cwd:root,stdio:'pipe'});
  assert.match(read('assets/intro/index.html'),/src="spectrum-logo\.png"/);
  assert.match(read('src/UI/InstallerIntro.cs'),/spectrum-logo\.png/);
  assert.match(read('installer/explorer/AppxManifest.xml'),/Assets\\Tile150\.png/);
  assert.match(read('installer.iss'),/SetupIconFile=assets\\Opsis\.ico/);
  assert.match(read('src/Widgets/FamilyWindow.cs'),/new Bitmap\(AppWindowIcon\.SpectrumArtwork\)/);
});
