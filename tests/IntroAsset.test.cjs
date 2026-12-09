const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const root = path.join(__dirname, '..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const approved = '085ea37f65ddbd865fbb33a88ce810eb0047d417a62397e719625ae4789317e3';

test('the approved Opsis intro (R5) is shipped unchanged and verified by the build and installer', () => {
  const bytes = fs.readFileSync(path.join(root, 'tools', 'intro', 'r5', 'intro.webm'));
  assert.equal(crypto.createHash('sha256').update(bytes).digest('hex'), approved);
  assert.ok(read('tools/intro/r5/IntroR5.targets').includes(approved));
  assert.ok(read('installer/build.ps1').includes(approved));
});

test('the intro shows only the Spectrum artwork and stays skippable', () => {
  const html = read('assets/intro/index.html');
  assert.doesNotMatch(html, /<video|plate|caption|poster-clean/);
  assert.match(html, /<audio id="intro"[^>]+src="intro\.webm"/);
  assert.deepEqual(html.match(/<img\b[^>]*>/g), ['<img id="spectrum" src="spectrum-logo.png" alt="OPSIS Spectrum">']);
  assert.doesNotMatch(read('installer.iss'), /caption-plate/);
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
