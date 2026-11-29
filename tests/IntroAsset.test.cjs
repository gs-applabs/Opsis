const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const root = path.join(__dirname, '..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const approved = '6936ebd578698e5ba0e0801e6c4e0b81510838c5db22ad0984e76617aaca96ae';

test('the approved Opsis intro (R4) is shipped unchanged and verified by the build and installer', () => {
  const bytes = fs.readFileSync(path.join(root, 'tools', 'intro', 'master', 'intro.webm'));
  assert.equal(crypto.createHash('sha256').update(bytes).digest('hex'), approved);
  assert.ok(read('tools/intro/IntroAssets.targets').includes(approved));
  assert.ok(read('installer/build.ps1').includes(approved));
});

test('nothing is drawn over the intro and it stays skippable', () => {
  assert.doesNotMatch(read('assets/intro/index.html'), /plate|caption/);
  assert.doesNotMatch(read('installer.iss'), /caption-plate/);
  const js = read('assets/intro/intro.js');
  assert.match(js, /Escape/);
  assert.match(js, /prefers-reduced-motion/);
  new Function(js);
});
