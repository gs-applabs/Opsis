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
Console.WriteLine($"Core foundation: {checks} checks passed.");
