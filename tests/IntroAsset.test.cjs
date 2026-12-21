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


test('R7 uses only the recovered exact bytes and keeps the existing legacy mode', () => {
  const targets=read('tools/intro/r5/IntroR5.targets');
  const native=read('src/UI/InstallerIntro.cs');
  const js=read('assets/intro/intro.js');
  const video='48ad9fc604d5ce1486cd54d70357157d39c07b80219fef786b4cd88281daeb68',poster='69ad0f69608c5ac27ead06bab11cbf6505489fb4bcf45f593338e6ef96c83457';
  assert.ok(targets.toLowerCase().includes(video) && targets.toLowerCase().includes(poster));
  assert.ok(native.includes(video) && native.includes(poster));
  assert.match(targets,/RequireR7Intro/);
  assert.match(js,/createElement\('video'\)/);
  assert.match(js,/get\('rev'\)==='r7'/);
  const files=[['tools/intro/r7/recovered/OPSIS.mp4',video],['tools/intro/r7/recovered/posters/OPSIS.png',poster]];
  const present=files.map(([p])=>fs.existsSync(path.join(root,p)));
  assert.equal(present[0],present[1],'R7 must be a complete pair');
  for(const [p,hash] of files)if(fs.existsSync(path.join(root,p)))assert.equal(crypto.createHash('sha256').update(fs.readFileSync(path.join(root,p))).digest('hex'),hash);
});
