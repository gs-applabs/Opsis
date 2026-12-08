using MotionDesk.Services;
using System.IO;

int checks = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception("ASSERT: " + description);
    Console.WriteLine("PASS " + description);
    checks++;
}
void Reject((string Id, string[] Requires)[] nodes, string description)
{
    try { _ = ModuleDependencyGraph.Order(nodes); }
    catch (InvalidDataException) { Check(true, description); return; }
    Check(false, description);
}
(string Id, string[] Requires)[] diamond =
[
    ("D", ["B", "c"]), ("C", ["a"]), ("B", ["A"]), ("A", [])
];
var expected = new[] { "A", "B", "C", "D" };
Check(ModuleDependencyGraph.Order(diamond).SequenceEqual(expected), "diamond dependency order and canonical identity");
Check(ModuleDependencyGraph.Order(diamond.Reverse()).SequenceEqual(expected), "stable across declaration order");
Check(ModuleDependencyGraph.Order(Array.Empty<(string, string[])>()).Length == 0, "empty catalog");
Check(ModuleDependencyGraph.Order(new (string, string[])[]{("z", []), ("a", [])}).SequenceEqual(new[]{"a","z"}), "independent nodes stable");
Reject([("A", []), ("a", [])], "duplicate IDs case insensitive");
Reject([("A", ["missing"])], "missing dependency refused");
Reject([("A", ["a"])], "self cycle refused");
Reject([("A", ["B"]), ("B", ["A"])], "two-node cycle refused");
Reject([("A", ["B"]), ("B", ["C"]), ("C", ["A"]), ("D", ["A"])], "long cycle and dependent refused");
Reject([("A", []), ("B", ["A", "a"])], "duplicate edges refused");
Reject([(" ", [])], "blank ID refused");
Reject([("A", [" "])], "blank requirement refused");
var chain = Enumerable.Range(0, 2048).Select(i => (i.ToString("D4"), i == 0 ? Array.Empty<string>() : new[]{(i-1).ToString("D4")})).Reverse();
var ordered = ModuleDependencyGraph.Order(chain);
Check(ordered.Length == 2048 && ordered[0] == "0000" && ordered[^1] == "2047", "deep graph without recursive stack");
Check(DependencyAdmission.IsRegisteredVersion("133.0.1.0"), "WebView2 valid registration");
foreach (string? invalid in new string?[]{null, "", "0.0.0.0", "junk", "1.2", "1.2.3", "-1.0.0.0"})
    Check(!DependencyAdmission.IsRegisteredVersion(invalid), "WebView2 invalid registration refused: " + invalid);
Check(WindowsPlatformCapabilities.SupportsBuild(26100, 22000), "Windows build admission");
Check(!WindowsPlatformCapabilities.SupportsBuild(19041, 22000), "unsupported build refused");
Check(!WindowsPlatformCapabilities.SupportsBuild(0, 19041), "unknown build refused");
Check(!WindowsPlatformCapabilities.CanRequestNativeMutation(26100, 19041, true, false), "safe mode blocks mutation");
Check(!WindowsPlatformCapabilities.CanRequestNativeMutation(26100, 19041, false, true), "update hold blocks mutation");
Check(WindowsPlatformCapabilities.CanRequestNativeMutation(26100, 19041, false, false), "platform admission when clear");
var reconcile = new CoreReconcileBatch(3);
int called = 0, errors = 0;
reconcile.Apply(4, "unchanged", () => called += 100, _ => {});
reconcile.Apply(1, "failed", () => throw new IOException("fixture"), _ => errors++);
reconcile.Apply(2, "independent", () => called++, _ => {});
Check(called == 1 && errors == 1 && reconcile.FailedMask == 1 && reconcile.Failures.SequenceEqual(new[]{"failed"}),
    "failed service does not block independent owner");
var retry = new CoreReconcileBatch(reconcile.FailedMask);
retry.Apply(1, "failed", () => called++, _ => {});
retry.Apply(2, "unchanged", () => called += 100, _ => {});
Check(called == 2 && retry.FailedMask == 0, "same-mask retry only failed group");
var group = new CoreReconcileBatch(2);
group.Apply(3, "group", () => throw new IOException("fixture"), _ => throw new Exception("logger failed"));
group.Apply(2, "next", () => called++, _ => {});
Check(called == 3 && group.FailedMask == 3 && group.Failures.Count == 1, "group retry and diagnostics isolation");
Console.WriteLine($"Core foundation: {checks} checks passed.");
