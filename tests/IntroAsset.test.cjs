const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const root = path.join(__dirname, '..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const approved = '085ea37f65ddbd865fbb33a88ce810eb0047d417a62397e719625ae4789317e3';
const shipped = '35a74f4e3752d8f899742c9ca7f6e726770a3d09953492f10ac9eb125f69e539';   // H.264 High + AAC transcode of the approved WebM (intros are MP4 only)

test('the approved Opsis intro (R5) is shipped unchanged and verified by the build and installer', () => {
  const bytes = fs.readFileSync(path.join(root, 'tools', 'intro', 'r5', 'intro.webm'));
  assert.equal(crypto.createHash('sha256').update(bytes).digest('hex'), approved);
  const mp4 = fs.readFileSync(path.join(root, 'tools', 'intro', 'r5', 'intro.mp4'));
  assert.equal(crypto.createHash('sha256').update(mp4).digest('hex'), shipped);
  assert.ok(read('tools/intro/r5/IntroR5.targets').includes(shipped));
  assert.ok(read('installer/build.ps1').includes(shipped));
  assert.match(read('installer.iss'), /--installer-intro \{language\}"; Flags: waituntilterminated skipifsilent runasoriginaluser/);
});

test('nothing is drawn over the intro and it stays skippable', () => {
  assert.doesNotMatch(read('assets/intro/index.html'), /plate|caption/);
  assert.doesNotMatch(read('installer.iss'), /caption-plate/);
  const js = read('assets/intro/intro.js');
  assert.match(js, /Escape/);
  assert.match(js, /prefers-reduced-motion/);
  new Function(js);
});


test('installer poster and Explorer package identity use canonical Spectrum derivatives', () => {
  const {execFileSync}=require('node:child_process');
  execFileSync(process.execPath,['tools/branding/build-spectrum-icons.cjs','--check'],{cwd:root,stdio:'pipe'});
  assert.match(read('assets/intro/index.html'),/poster="poster-clean\.png"/);
  assert.match(read('src/UI/InstallerIntro.cs'),/poster-clean\.png/);
  assert.match(read('installer/explorer/AppxManifest.xml'),/Assets\\Tile150\.png/);
  assert.match(read('installer.iss'),/SetupIconFile=assets\\Opsis\.ico/);
  assert.match(read('installer.iss'),/WizardStyle=modern dark/);
  assert.match(read('installer.iss'),/WizardImageFile=wizard-product-dark\.png/);
});
