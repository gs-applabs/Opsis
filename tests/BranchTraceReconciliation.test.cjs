const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const read = p => fs.readFileSync(path.join(__dirname, '..', p), 'utf8');

test('historical taskbar trace registration follows successful snapshot and retains removal', () => {
    const source = read('src/Services/UiAudit.cs');
    const start = source.indexOf('private static void VerifyTaskbarControls(');
    const end = source.indexOf('private static IEnumerable', start);
    assert.ok(start >= 0 && end > start);
    const body = source.slice(start, end);
    const snapshot = body.indexOf('var snapshot = engine.Snapshot();');
    const register = body.indexOf('Application.AddMessageFilter(traceFilter);');
    const remove = body.indexOf('Application.RemoveMessageFilter(traceFilter);');
    assert.ok(snapshot >= 0 && register > snapshot && remove > register);
    assert.match(body, /finally\s*\{\s*Application\.RemoveMessageFilter\(traceFilter\);\s*engine\.Restore\(snapshot\);/);
});

test('theme trace wraps direct refresh, not recursive context posting', () => {
    const source = read('src/UI/ThemeManager.cs');
    assert.match(source, /ui\.Post\(_ =>\s*\{\s*MotionDesk\.Services\.HangTrace\.Mark\("RefreshFromWindows: start"\);\s*RefreshNow\(\);\s*MotionDesk\.Services\.HangTrace\.Mark\("RefreshFromWindows: done"\);\s*\}, null\);/);
    assert.doesNotMatch(source, /ui\.Post\(_ =>\s*RefreshFromWindows\(/);
});
