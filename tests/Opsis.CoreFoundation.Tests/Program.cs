using MotionDesk.Services;
using MotionDesk.Containers;
using System.Drawing;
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
Check(!WindowsPlatformCapabilities.SupportsProductBuild(22631) && !WindowsPlatformCapabilities.SupportsProductBuild(26099) &&
    WindowsPlatformCapabilities.SupportsProductBuild(26100) && WindowsPlatformCapabilities.SupportsProductBuild(26200) &&
    WindowsPlatformCapabilities.SupportsProductBuild(26300), "3750 minimum product build");
Check(!WindowsPlatformCapabilities.CanRequestNativeMutation(22631, 19041, false, false) &&
    WindowsPlatformCapabilities.SameSupportedFamily(26100, 26100) &&
    !WindowsPlatformCapabilities.SameSupportedFamily(26100, 26200), "legacy admission and main build separation");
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
Check(DependencyManifest.DesktopRuntimeMajor == 11 && DependencyManifest.DesktopRuntimeArchitecture == "x64", "manifest runtime identity");
Check(!DependencyAdmission.IsRegisteredVersion(" 1.2.3.4") && !DependencyAdmission.IsRegisteredVersion("1.2.3.2147483648"), "registration whitespace and overflow refused");
// Real layout engine, deterministic geometry with negative secondary-display origins.
foreach (var mode in new[] {"Grid","Split","Stack","Columns"})
foreach (int count in Enumerable.Range(1,12))
{
    var area = new System.Drawing.Rectangle(-1920, -200, 1920, 1080);
    var slots = AutoTileLayout.Arrange(area,count,mode,12);
    Check(slots.Length==count && slots.All(x=>x.Width>0 && x.Height>0 && area.Contains(x)) &&
        slots.SelectMany((x,i)=>slots.Skip(i+1).Select(y=>!x.IntersectsWith(y))).All(x=>x),
        "tiling bounded non-overlap "+mode+" "+count);
}
Check(AutoTileLayout.Arrange(new System.Drawing.Rectangle(0,0,1920,1080),13,"Grid").Length==0,
    "tiling refuses excessive window count");
var trace = new List<string>();
using (var scope = new CoreStartupScope(CancellationToken.None, (name, ex) => trace.Add("error:" + name)))
{
    scope.Start("first", () => trace.Add("start:first"), () => trace.Add("undo:first"));
    try { scope.Start("second", () => throw new IOException("partial start"), () => trace.Add("undo:second")); }
    catch (IOException) { }
}
Check(trace.SequenceEqual(new[]{"start:first","undo:second","undo:first"}), "partial startup failure rolls back in reverse order exactly once");
trace.Clear();
using (var cancellation = new CancellationTokenSource())
using (var scope = new CoreStartupScope(cancellation.Token, (name, ex) => trace.Add("error:" + name)))
{
    scope.Start("first", () => {}, () => trace.Add("undo:first"));
    try { scope.Start("second", cancellation.Cancel, () => { trace.Add("undo:second"); throw new IOException("cleanup"); }); }
    catch (OperationCanceledException) { trace.Add("cancelled"); }
}
Check(trace.SequenceEqual(new[]{"undo:second","error:second","undo:first","cancelled"}), "cancellation rolls back despite independent cleanup failure");
trace.Clear();
using (var scope = new CoreStartupScope(CancellationToken.None, (_, _) => {}))
{
    scope.Start("transferred", () => {}, () => trace.Add("unexpected"));
    scope.Commit();
}
Check(trace.Count == 0, "committed startup transfers ownership without duplicate stop");
using (var cancellation = new CancellationTokenSource())
{
    cancellation.Cancel();
    using var scope = new CoreStartupScope(cancellation.Token, (_, _) => {});
    bool refused = false;
    try { scope.Start("not started", () => trace.Add("unexpected"), () => trace.Add("unexpected")); }
    catch (OperationCanceledException) { refused = true; }
    Check(refused && trace.Count == 0, "pre-cancelled startup executes nothing");
}
Check(!CoreStartupScope.TryCleanup("fault", () => throw new IOException(), (_, _) => throw new IOException()), "shutdown failure remains failure even if logger fails");
var stopped3750 = new List<string>();
bool orderedStop3750 = CoreStartupScope.StopOrdered((name, stop) => { stopped3750.Add(name); stop(); },
    new("activity", [], () => {}),
    new("dock", ["activity"], () => {}),
    new("overlay", ["dock"], () => throw new IOException("injected owner failure")));
Check(!orderedStop3750 && stopped3750.SequenceEqual(new[]{"overlay","dock","activity"}),
    "3750 shutdown graph reverses dependencies and continues after owner failure");
stopped3750.Clear();
bool rejectedStop3750 = false;
try
{
    CoreStartupScope.StopOrdered((name, stop) => { stopped3750.Add(name); stop(); },
        new("a", ["b"], () => {}), new("b", ["a"], () => {}));
}
catch (InvalidDataException) { rejectedStop3750 = true; }
Check(rejectedStop3750 && stopped3750.Count == 0, "3750 shutdown validates whole graph before cleanup");
trace.Clear();
using (var cancellation = new CancellationTokenSource())
using (var scope = new CoreStartupScope(cancellation.Token, (_, _) => {}))
{
    scope.Start("before transfer", () => {}, () => trace.Add("undo"));
    cancellation.Cancel();
    bool refused = false;
    try { scope.Commit(); } catch (OperationCanceledException) { refused = true; }
    Check(refused && trace.SequenceEqual(new[]{"undo"}), "cancellation before ownership transfer rolls back");
}
trace.Clear();
using (var scope = new CoreStartupScope(CancellationToken.None, (_, _) => {}))
{
    scope.Start("first", () => {}, () => trace.Add("first"));
    scope.Start("second", () => {}, () => trace.Add("second"));
}
Check(trace.SequenceEqual(new[]{"second","first"}), "uncommitted early return reverses startup");
trace.Clear();
using (var scope = new CoreStartupScope(CancellationToken.None, (_, _) => {}))
{
    scope.Start("owner", () => {}, () => trace.Add("owner"));
    bool refused = false;
    try { scope.Start("invalid", () => trace.Add("unexpected"), null!); }
    catch (ArgumentNullException) { refused = true; }
    Check(refused && trace.Count == 0, "missing compensation refused before start");
}
Check(trace.SequenceEqual(new[]{"owner"}), "previous owner still compensated");
trace.Clear();
using (var cancellation = new CancellationTokenSource())
{
    cancellation.Cancel();
    using var scope = new CoreStartupScope(cancellation.Token, (_, _) => {});
    scope.Own("allocated", () => trace.Add("allocated"));
    try { scope.Start("not started", () => trace.Add("unexpected"), () => trace.Add("unexpected undo")); }
    catch (OperationCanceledException) { }
}
Check(trace.SequenceEqual(new[]{"allocated"}), "already allocated owner released after pre-cancellation");
trace.Clear();
using (var scope = new CoreStartupScope(CancellationToken.None, (name, _) => trace.Add("error:" + name)))
{
    scope.Start("mandatory", () => {}, () => trace.Add("mandatory"));
    bool ok = scope.StartOptional("optional", () => throw new IOException("fixture"), () => trace.Add("optional"));
    Check(!ok && !scope.IsClosed && trace.SequenceEqual(new[]{"optional","error:optional"}), "optional partial start compensates only failed owner");
    scope.Start("next", () => trace.Add("next"), () => trace.Add("undo:next"));
}
Check(trace.SequenceEqual(new[]{"optional","error:optional","next","undo:next","mandatory"}), "optional failure preserves independent owners and reverse cleanup");
trace.Clear();
using (var scope = new CoreStartupScope(CancellationToken.None, (_, _) => {}))
{
    scope.Start("mandatory", () => {}, () => trace.Add("mandatory"));
    bool refused = false;
    try { scope.StartOptional("unsafe", () => throw new IOException(), () => throw new IOException()); }
    catch (IOException) { refused = true; }
    Check(refused && scope.IsClosed && trace.SequenceEqual(new[]{"mandatory"}), "failed optional compensation aborts startup");
}
var delivered = new List<int>();
Action? listeners = () => delivered.Add(1);
listeners += () => throw new IOException("listener failed");
listeners += () => delivered.Add(3);
CoreEventDispatch.Publish(listeners, _ => throw new IOException("report failed"));
Check(delivered.SequenceEqual(new[]{1,3}), "settings listener failure cannot suppress remaining listeners");
delivered.Clear();
Action<int>? typed = x => delivered.Add(x);
typed += _ => throw new IOException();
typed += x => delivered.Add(x + 1);
CoreEventDispatch.Publish(typed, 7, _ => {});
Check(delivered.SequenceEqual(new[]{7,8}), "typed resource events deliver to all healthy listeners");
CoreEventDispatch.Publish((Action?)null, _ => throw new Exception());
Check(ResourceEvidence.RamUsed(25, 100) == 75 && ResourceEvidence.RamUsed(0, 0) == null &&
    ResourceEvidence.RamUsed(101, 100) == null && ResourceEvidence.RamUsed(double.NaN, 100) == null, "shared RAM evidence rejects invalid samples");
Check(ResourceEvidence.Evaluate(20,null,30,80,80,80,10) == ResourceEvidence.LoadState.Unknown,
    "missing enabled GPU evidence cannot release resource hold");
Check(ResourceEvidence.Evaluate(95,null,null,80,80,80,0) == ResourceEvidence.LoadState.Over,
    "confirmed pressure wins over unknown measurements");
Check(ResourceEvidence.Evaluate(20,null,30,80,0,80,10) == ResourceEvidence.LoadState.Calm,
    "disabled GPU threshold needs no additional polling");
Check(ResourceEvidence.Evaluate(75,null,30,80,0,80,10) == ResourceEvidence.LoadState.Over,
    "resource recovery hysteresis preserved");
Check(ResourceEvidence.Evaluate(20,null,30,double.NaN,0,80,10) == ResourceEvidence.LoadState.Unknown &&
    ResourceEvidence.Evaluate(20,null,30,-1,0,80,10) == ResourceEvidence.LoadState.Unknown &&
    ResourceEvidence.Evaluate(20,null,30,101,0,80,10) == ResourceEvidence.LoadState.Unknown &&
    ResourceEvidence.Evaluate(20,null,30,80,0,80,-1) == ResourceEvidence.LoadState.Unknown,
    "invalid resource configuration never releases hold as calm");
trace.Clear();
using (var scope = new CoreStartupScope(CancellationToken.None, (_, _) => {}))
{
    scope.Start("owner", () => trace.Add("start"), () => trace.Add("undo"));
    bool refused = false;
    try { scope.StartOptional("OWNER", () => trace.Add("unexpected"), () => trace.Add("unexpected undo")); }
    catch (InvalidOperationException) { refused = true; }
    Check(refused && scope.IsClosed && trace.SequenceEqual(new[]{"start","undo"}),
        "duplicate lifecycle owner refused with exactly one rollback");
}
trace.Clear();
using (var scope = new CoreStartupScope(CancellationToken.None, (_, _) => {}))
{
    scope.StartOrdered(new("dependent", ["owner"], () => trace.Add("dependent"), () => trace.Add("undo:dependent")),
        new("owner", [], () => trace.Add("owner"), () => trace.Add("undo:owner")));
}
Check(trace.SequenceEqual(new[]{"owner","dependent","undo:dependent","undo:owner"}), "real lifecycle batch follows graph and reverse compensation");
trace.Clear();
using (var scope = new CoreStartupScope(CancellationToken.None, (_, _) => {}))
{
    try { scope.StartOrdered(new("A", ["B"], () => trace.Add("unexpected"), () => {}), new("B", ["A"], () => {}, () => {})); }
    catch (InvalidDataException) { }
    Check(scope.IsClosed && trace.Count == 0, "invalid lifecycle graph refuses all side effects");
}
var clock = new ManualClock();
trace.Clear();
using (var scope = new CoreStartupScope(CancellationToken.None, (_, _) => {}, TimeSpan.FromSeconds(2), clock))
{
    scope.Start("first", () => {}, () => trace.Add("first"));
    bool expired = false;
    try { scope.StartOptional("second", () => clock.Advance(3), () => trace.Add("second")); }
    catch (TimeoutException) { expired = true; }
    Check(expired && scope.IsClosed && trace.SequenceEqual(new[]{"second","first"}), "global deadline rolls back optional owner and previous services");
}
var ctx = new ManualContext();
var signal = new CoreRefreshSignal();
int refreshes = 0;
bool active = true;
for (int n=0;n<100;n++) signal.Request(ctx, () => active, () => refreshes++, _ => {});
Check(ctx.Pending == 1, "100 state change notifications coalesce into one pending callback");
ctx.Drain();
Check(refreshes == 1, "coalesced notification delivered once on owner context");
signal.Request(ctx, () => active, () => refreshes++, _ => {});
active = false; ctx.Drain();
Check(refreshes == 1, "queued refresh does not run after owner exit");
active = true;
signal.Request(ctx, () => active, () => refreshes++, _ => {});
signal.Close();
ctx.Drain();
for(int i=0;i<100;i++) signal.Request(ctx, () => true, () => refreshes++, _ => {});
Check(refreshes == 1 && ctx.Pending == 0, "terminal refresh close drops queued work and permanently rejects new requests");
var workClock = new ManualClock();
var visits = new List<int>();
int cursor = 0;
var items = new[]{1,2,3,4};
int RunBudget() => ResourceEvidence.RunBudgetedBatch(items, ref cursor, TimeSpan.FromSeconds(2),
    item => { visits.Add(item); workClock.Advance(1); }, workClock);
Check(RunBudget() == 2 && cursor == 2, "work budget yields before more items after deadline");
Check(RunBudget() == 2 && cursor == 0 && visits.SequenceEqual(items), "work budget rotates fairly across timer ticks");
Check(ResourceEvidence.RunBudgetedBatch(items, ref cursor, TimeSpan.FromSeconds(1),
    item => workClock.Advance(10), workClock) == 1, "single slow item is cooperative and never forcibly interrupted");
Check(ResourceEvidence.RunBudgetedBatch(Array.Empty<int>(), ref cursor, TimeSpan.FromSeconds(1), _ => {}, workClock) == 0 && cursor == 0,
    "empty owner batch consumes no work");
trace.Clear();
int recoveryHolds = 0;
using (var scope = new CoreStartupScope(CancellationToken.None, (_, _) => {},
    onRecoveryFailure: () => recoveryHolds++))
{
    scope.Start("first", () => {}, () => trace.Add("first"));
    scope.Start("bad undo", () => {}, () => throw new IOException("cleanup failed"));
    try { scope.Start("bad start", () => throw new IOException("startup failed"),
        () => throw new IOException("cleanup failed")); }
    catch (IOException) { }
    Check(scope.RecoveryFailed && recoveryHolds == 1 && trace.SequenceEqual(new[]{"first"}),
        "failed compensation latches recovery exactly once and continues cleanup");
}
var exportRoot = Path.Combine(Path.GetTempPath(), "opsis-portable-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(exportRoot);
try
{
    var destination = Path.Combine(exportRoot, "portable.json");
    byte[] original = [1, 2, 3], replacement = [4, 5, 6];
    AtomicFile.WritePortableBytes(destination, original, false, () => {});
    Check(File.ReadAllBytes(destination).SequenceEqual(original), "portable export publishes complete bytes");
    bool refused = false;
    try { AtomicFile.WritePortableBytes(destination, replacement, false, () => {}); }
    catch (IOException) { refused = true; }
    Check(refused && File.ReadAllBytes(destination).SequenceEqual(original), "portable export cannot overwrite without consent");
    int admissions = 0;
    refused = false;
    try { AtomicFile.WritePortableBytes(destination, replacement, true, () =>
        { if (++admissions == 2) throw new IOException("target changed"); }); }
    catch (IOException) { refused = true; }
    Check(refused && admissions == 2 && File.ReadAllBytes(destination).SequenceEqual(original),
        "portable export rechecks target and preserves prior file on refusal");
    AtomicFile.WritePortableBytes(destination, replacement, true, () => {});
    Check(File.ReadAllBytes(destination).SequenceEqual(replacement) &&
        Directory.GetFiles(exportRoot).Length == 1, "approved export replaces atomically without backups or staging residue");
}
finally { Directory.Delete(exportRoot, true); }
var edgeStart = new Rectangle(-900, 200, 300, 240);
var edgeArea = new Rectangle(-1200, 0, 1200, 900);
var minEdge = new Size(80,60);
var edgeCases = new (ContainerResizeEdge Edge, Point Hit, Rectangle Expected)[]
{
    (ContainerResizeEdge.Left,new(0,120),new(-880,200,280,240)),
    (ContainerResizeEdge.Right,new(299,120),new(-900,200,320,240)),
    (ContainerResizeEdge.Top,new(150,0),new(-900,230,300,210)),
    (ContainerResizeEdge.Bottom,new(150,239),new(-900,200,300,270)),
    (ContainerResizeEdge.Left|ContainerResizeEdge.Top,new(2,2),new(-880,230,280,210)),
    (ContainerResizeEdge.Right|ContainerResizeEdge.Top,new(298,2),new(-900,230,320,210)),
    (ContainerResizeEdge.Left|ContainerResizeEdge.Bottom,new(2,238),new(-880,200,280,270)),
    (ContainerResizeEdge.Right|ContainerResizeEdge.Bottom,new(298,238),new(-900,200,320,270))
};
foreach(var fixture in edgeCases)
{
    Check(ContainerEdgeGeometry.Hit(edgeStart.Size,fixture.Hit,7,15)==fixture.Edge,"container hit "+fixture.Edge);
    Check(ContainerEdgeGeometry.Resize(edgeStart,new(20,30),fixture.Edge,edgeArea,minEdge)==fixture.Expected,"container opposite anchor "+fixture.Edge);
}
Check(ContainerEdgeGeometry.Hit(edgeStart.Size,new(150,120),7,15)==ContainerResizeEdge.None,"container interior remains interactive");
var shiftedArea=new Rectangle(-1000,100,800,600);
Check(ContainerEdgeGeometry.Resize(new Rectangle(-900,650,300,240),new Size(20,0),ContainerResizeEdge.Right,shiftedArea,minEdge)==new Rectangle(-900,460,320,240),"horizontal resize recovers inaccessible vertical axis");
Check(ContainerEdgeGeometry.Resize(new Rectangle(-1100,200,300,240),new Size(0,30),ContainerResizeEdge.Bottom,shiftedArea,minEdge)==new Rectangle(-1000,200,300,270),"vertical resize recovers inaccessible horizontal axis");
Check(ContainerEdgeGeometry.Resize(new Rectangle(-1100,200,1000,240),new Size(0,30),ContainerResizeEdge.Bottom,shiftedArea,minEdge)==new Rectangle(-1000,200,800,270),"perpendicular axis larger than work area is clamped");

Check(ContainerEdgeGeometry.Resize(edgeStart,new(9999,9999),ContainerResizeEdge.Left|ContainerResizeEdge.Top,edgeArea,minEdge)==new Rectangle(-680,380,80,60),"container minimum size on top-left drag");
Check(ContainerEdgeGeometry.Resize(edgeStart,new(9999,9999),ContainerResizeEdge.Right|ContainerResizeEdge.Bottom,edgeArea,minEdge)==new Rectangle(-900,200,900,700),"container monitor work area bounds");
var bottomContainer = new Rectangle(-900,600,300,240);
Check(ContainerEdgeGeometry.ResolveReveal(ContainerRevealEdge.Auto,edgeStart,edgeArea)==ContainerRevealEdge.Top,"top half auto anchor");
Check(ContainerEdgeGeometry.ResolveReveal(ContainerRevealEdge.Auto,bottomContainer,edgeArea)==ContainerRevealEdge.Bottom,"bottom half auto anchor");
Check(ContainerEdgeGeometry.ResolveReveal(ContainerRevealEdge.Bottom,edgeStart,edgeArea)==ContainerRevealEdge.Bottom,"manual override");
foreach(var edge in new[]{ContainerRevealEdge.Top,ContainerRevealEdge.Bottom})
{
    var title=ContainerEdgeGeometry.TitleBounds(bottomContainer,30,edge);
    Check(title.Height==32 && (edge==ContainerRevealEdge.Top?title.Top==bottomContainer.Top:title.Bottom==bottomContainer.Bottom),"collapsed anchor "+edge);
    Check(ContainerEdgeGeometry.ExpandFromTitle(title,bottomContainer.Size,edge)==bottomContainer,"reversible collapsed geometry "+edge);
}
Check(ContainerEdgeGeometry.ParseReveal("unknown")==ContainerRevealEdge.Auto && ContainerEdgeGeometry.RevealKey(ContainerRevealEdge.Bottom)=="bottom","old and unknown settings default to auto");
var portraitLeft = new Rectangle(-1180,120,180,560);
var portraitRight = new Rectangle(-200,120,180,560);
Check(ContainerEdgeGeometry.ResolveReveal(ContainerRevealEdge.Auto,portraitLeft,edgeArea)==ContainerRevealEdge.Left,"portrait on negative monitor left");
Check(ContainerEdgeGeometry.ResolveReveal(ContainerRevealEdge.Auto,portraitRight,edgeArea)==ContainerRevealEdge.Right,"portrait on negative monitor right");
Check(ContainerEdgeGeometry.ResolveReveal(ContainerRevealEdge.Top,portraitLeft,edgeArea)==ContainerRevealEdge.Top,"manual top overrides portrait");
Check(ContainerEdgeGeometry.ResolveReveal(ContainerRevealEdge.Right,edgeStart,edgeArea)==ContainerRevealEdge.Right,"manual right overrides landscape");
foreach(var edge in new[]{ContainerRevealEdge.Left,ContainerRevealEdge.Right})
{
    var title=ContainerEdgeGeometry.TitleBounds(portraitLeft,30,edge);
    Check(title.Width==32 && title.Height==portraitLeft.Height && (edge==ContainerRevealEdge.Left?title.Left==portraitLeft.Left:title.Right==portraitLeft.Right),"side strip anchor "+edge);
    Check(ContainerEdgeGeometry.ExpandFromTitle(title,portraitLeft.Size,edge)==portraitLeft,"side expand preserves width and height "+edge);
    title.Offset(60,40);
    var moved=portraitLeft;moved.Offset(60,40);
    Check(ContainerEdgeGeometry.ExpandFromTitle(title,portraitLeft.Size,edge)==moved,"moving side strip preserves full geometry "+edge);
    Check(ContainerEdgeGeometry.ParseReveal(ContainerEdgeGeometry.RevealKey(edge))==edge,"persist side mode "+edge);
}
var scrollViewport = new Rectangle(8,40,180,200);
Check(ContainerEdgeGeometry.DragScrollDelta(scrollViewport,new Point(20,40),28,18,100,500)==-18,"drag scroll top edge full speed");
Check(ContainerEdgeGeometry.DragScrollDelta(scrollViewport,new Point(20,239),28,18,100,500)==18,"drag scroll bottom edge full speed");
Check(ContainerEdgeGeometry.DragScrollDelta(scrollViewport,new Point(20,67),28,18,100,500)==-1,"drag scroll graded speed");
Check(ContainerEdgeGeometry.DragScrollDelta(scrollViewport,new Point(20,140),28,18,100,500)==0,"drag scroll centre stationary");
Check(ContainerEdgeGeometry.DragScrollDelta(scrollViewport,new Point(20,39),28,18,100,500)==0,"drag scroll ignores title and tabs");
Check(ContainerEdgeGeometry.DragScrollDelta(scrollViewport,new Point(188,239),28,18,100,500)==0,"drag scroll ignores outside");
Check(ContainerEdgeGeometry.DragScrollDelta(scrollViewport,new Point(20,40),28,18,3,500)==-3,"drag scroll clamps top");
Check(ContainerEdgeGeometry.DragScrollDelta(scrollViewport,new Point(20,239),28,18,498,500)==2,"drag scroll clamps bottom");
Check(ContainerEdgeGeometry.DragScrollDelta(scrollViewport,new Point(20,239),28,18,500,500)==0,"drag scroll stops at end");
Check(ContainerEdgeGeometry.DragScrollDelta(scrollViewport,new Point(20,40),28,18,0,0)==0,"no drag scroll for fitting content");
Check(ContainerEdgeGeometry.DragScrollDelta(new Rectangle(0,0,1,2),new Point(0,0),28,18,100,500)==0,"no drag scroll for tiny viewport");
var aeroLease = new AeroBackdropLease();
int? nativeBackdrop = 1;
bool backdropWritable = true, backdropReadable = true;
var backdropWrites = new List<int>();
int? ReadBackdrop() => backdropReadable ? nativeBackdrop : null;
bool WriteBackdrop(int value)
{
    backdropWrites.Add(value);
    if (!backdropWritable) return false;
    nativeBackdrop = value;
    return true;
}
void RefreshBackdrop(bool enabled) => aeroLease.Refresh(enabled,ReadBackdrop(),WriteBackdrop,ReadBackdrop);
RefreshBackdrop(true);
Check(nativeBackdrop==3&&aeroLease.OwnsRequest&&backdropWrites.SequenceEqual(new[]{3}),"Aero lease acquires ordinary backdrop");
RefreshBackdrop(true);
Check(backdropWrites.Count==1,"Aero lease avoids duplicate writes");
RefreshBackdrop(false);
Check(nativeBackdrop==1&&!aeroLease.OwnsRequest&&backdropWrites.SequenceEqual(new[]{3,1}),"Aero lease restores exact previous backdrop");
nativeBackdrop=2;backdropWrites.Clear();RefreshBackdrop(true);
Check(backdropWrites.Count==0&&!aeroLease.OwnsRequest,"Aero lease respects competing Mica");
nativeBackdrop=4;RefreshBackdrop(true);
Check(backdropWrites.Count==0,"Aero lease respects tabbed backdrop");
nativeBackdrop=0;RefreshBackdrop(true);nativeBackdrop=1;RefreshBackdrop(true);RefreshBackdrop(true);
Check(aeroLease.Yielded&&backdropWrites.SequenceEqual(new[]{3}),"Aero lease yields to later owner without reacquiring");
RefreshBackdrop(false);
Check(nativeBackdrop==1&&!aeroLease.Yielded&&backdropWrites.Count==1,"Aero lease never restores yielded request");
nativeBackdrop=0;RefreshBackdrop(true);aeroLease.Reset();nativeBackdrop=1;RefreshBackdrop(false);
Check(nativeBackdrop==1&&!aeroLease.OwnsRequest,"Aero handle generation forgets old restoration");
nativeBackdrop=0;backdropWrites.Clear();backdropReadable=false;RefreshBackdrop(true);
Check(backdropWrites.Count==0,"Aero lease never writes without initial readback");
backdropReadable=true;backdropWritable=false;RefreshBackdrop(true);
Check(!aeroLease.OwnsRequest&&nativeBackdrop==0,"Aero rejected acquisition does not claim ownership");
backdropWritable=true;RefreshBackdrop(true);backdropWritable=false;RefreshBackdrop(false);
Check(aeroLease.OwnsRequest&&nativeBackdrop==3,"Aero failed restoration retains lease");
backdropReadable=false;int beforeUnreadable=backdropWrites.Count;RefreshBackdrop(false);
Check(backdropWrites.Count==beforeUnreadable&&aeroLease.OwnsRequest,"Aero missing restore readback avoids blind write");
backdropReadable=true;backdropWritable=true;RefreshBackdrop(false);
Check(nativeBackdrop==0&&!aeroLease.OwnsRequest,"Aero restoration retry succeeds");
nativeBackdrop=1;backdropWrites.Clear();
aeroLease.Refresh(true,nativeBackdrop,v=>{nativeBackdrop=2;backdropWrites.Add(v);return true;},ReadBackdrop);
Check(aeroLease.Yielded&&!aeroLease.OwnsRequest&&nativeBackdrop==2,"Aero mismatched readback yields");
RefreshBackdrop(false);
Check(nativeBackdrop==2&&backdropWrites.Count==1,"Aero mismatched readback never overwrites later material");
aeroLease.Refresh(true,1,v=>{nativeBackdrop=v;return true;},()=>null);
Check(aeroLease.OwnsRequest,"Aero accepted request with missing readback keeps conditional lease");
RefreshBackdrop(false);
Check(nativeBackdrop==1&&!aeroLease.OwnsRequest,"Aero deferred readback permits conditional restoration");
Check(ExplorerClipboardPolicy.Parse(null)==ExplorerClipboardIntent.Copy,"clipboard unspecified effect copies");
Check(ExplorerClipboardPolicy.Parse(ExplorerClipboardPolicy.Encode(false))==ExplorerClipboardIntent.Copy,"clipboard copy round trip");
Check(ExplorerClipboardPolicy.Parse(ExplorerClipboardPolicy.Encode(true))==ExplorerClipboardIntent.Move,"clipboard cut round trip");
Check(ExplorerClipboardPolicy.Parse(new byte[]{5,0,0,0})==ExplorerClipboardIntent.Copy,"clipboard copy/link flag remains copy");
foreach(var badEffect in new[]{Array.Empty<byte>(),new byte[]{2},new byte[]{2,0,0,0,0},new byte[]{0,0,0,0},new byte[]{3,0,0,0},new byte[]{4,0,0,0},new byte[]{6,0,0,0},new byte[]{2,0,0,128}})
    Check(ExplorerClipboardPolicy.Parse(badEffect)==ExplorerClipboardIntent.Unsupported,"clipboard refuses malformed or ambiguous effect "+Convert.ToHexString(badEffect));
Check(ExplorerClipboardPolicy.SameVolume(@"C:\",@"c:\"),"clipboard same volume case independent");
Check(!ExplorerClipboardPolicy.SameVolume(@"C:\",@"D:\"),"clipboard refuses different volumes");
Check(!ExplorerClipboardPolicy.SameVolume(null,@"C:\"),"clipboard missing root refused");
var reviewedBackup=new Dictionary<string,string>{{"a","1"},{"b","false"}};
Check(ReviewedSettingConsent.SameBackups(reviewedBackup,new Dictionary<string,string>{{"b","false"},{"a","1"}}),"Windhawk backup map order independent");
Check(!ReviewedSettingConsent.SameBackups(reviewedBackup,new Dictionary<string,string>{{"a","2"},{"b","false"}}),"Windhawk backup changed refused");
Check(!ReviewedSettingConsent.SameBackups(reviewedBackup,new Dictionary<string,string>{{"a","1"}}),"Windhawk missing backup refused");
Check(!ReviewedSettingConsent.SameBackups(reviewedBackup,new Dictionary<string,string>{{"A","1"},{"b","false"}}),"Windhawk key exact");
Check(ReviewedSettingConsent.RestoreMatches("0","0"),"Windhawk exact reviewed restoration");
Check(!ReviewedSettingConsent.RestoreMatches("0","1"),"Windhawk stale restore refused");
Check(!ReviewedSettingConsent.RestoreMatches(null,null),"Windhawk missing restore refused");
Check(ShellTransitionAdmission.AllowsActive("p",7,"p",7),"shell active owner same profile and thread");
Check(!ShellTransitionAdmission.AllowsActive("p",7,"q",7),"shell active owner cannot enter another profile");
Check(!ShellTransitionAdmission.AllowsActive("p",7,"p",8),"shell active owner cannot enter another thread");
Check(!ShellTransitionAdmission.AllowsActive("p",0,"p",0),"shell owner thread missing");
string[] transitionPhases=["Preparing","ApplyingFiles","FilesCommitted","ActivatingOwner","Completed"];
for(int i=0;i<transitionPhases.Length-1;i++)
    Check(ShellTransitionAdmission.Next(transitionPhases[i])==transitionPhases[i+1],"shell sequential phase "+transitionPhases[i]);
Check(ShellTransitionAdmission.Next("Completed")==null&&ShellTransitionAdmission.Next("NativeFallback")==null&&ShellTransitionAdmission.Next("corrupt")==null,"shell terminal/invalid phases cannot advance");
Check(ExplorerBatchBudget.Fits(9999,ExplorerBatchBudget.MaximumBytes-1,1,1),"Explorer aggregate exact budget");
Check(!ExplorerBatchBudget.Fits(9999,0,2,0),"Explorer aggregate entry cap");
Check(!ExplorerBatchBudget.Fits(0,ExplorerBatchBudget.MaximumBytes,1,1),"Explorer aggregate byte cap");
Check(!ExplorerBatchBudget.Fits(0,0,1,long.MaxValue),"Explorer huge batch rejected without overflow");
Check(!ExplorerBatchBudget.Fits(-1,0,1,0)&&!ExplorerBatchBudget.Fits(0,0,1,-1),"Explorer negative budget refused");
Check(ReviewedSettingConsent.SameProfile("profile-A","profile-A"),"Windhawk reviewed profile retained");
Check(!ReviewedSettingConsent.SameProfile("profile-A","profile-B"),"Windhawk cross-profile write refused");
Check(!ReviewedSettingConsent.SameProfile(null,null)&&!ReviewedSettingConsent.SameProfile("",""),"Windhawk missing profile refused");
Check(!ReviewedSettingConsent.SameProfile("profile-A","PROFILE-A"),"Windhawk profile comparison exact");
Check(ShellTransitionAdmission.CanSelect(false,true,false),"shell clear companion admitted to review");
Check(!ShellTransitionAdmission.CanSelect(false,false,false),"shell pending/corrupt journal blocks companion");
Check(ShellTransitionAdmission.CanSelect(true,false,false),"shell native fallback available during recovery");
Check(!ShellTransitionAdmission.CanSelect(true,true,true),"shell active transition blocks even native picker");
Check(!ShellTransitionAdmission.CanSelect(false,true,true),"shell active transition blocks companion picker");
// R5: inject native operation results into the exact placement policy used by WallpaperInterop.
var targetPlacement = new Rectangle(-1080, -180, 1080, 1920);
var parentPlacement = new Point(-1920, -300);
var observedPlacement = targetPlacement;
int placeMoves = 0, placeOrders = 0;
bool placed = MotionDesk.Widgets.WallpaperPlacementPolicy.TryPlace(targetPlacement, () => parentPlacement,
    () => observedPlacement, (x,y) => { placeMoves++; return true; }, () => { placeOrders++; return true; }, () => true);
Check(placed && placeMoves == 0 && placeOrders == 1, "wallpaper already positioned, no redundant move");
observedPlacement = Rectangle.Empty;
placed = MotionDesk.Widgets.WallpaperPlacementPolicy.TryPlace(targetPlacement, () => parentPlacement,
    () => observedPlacement, (x,y) => { placeMoves++; if (x != 840 || y != 120) return false; observedPlacement = targetPlacement; return true; },
    () => true, () => true);
Check(placed && placeMoves == 1, "wallpaper portrait negative origin relative placement and readback");
Check(!MotionDesk.Widgets.WallpaperPlacementPolicy.TryPlace(targetPlacement, () => null, () => targetPlacement,
    (_,_) => throw new Exception("unexpected move"), () => throw new Exception("unexpected order"), () => true), "wallpaper missing parent geometry refuses");
Check(!MotionDesk.Widgets.WallpaperPlacementPolicy.TryPlace(targetPlacement, () => parentPlacement, () => Rectangle.Empty,
    (_,_) => false, () => throw new Exception("unexpected order"), () => true), "wallpaper move failure refuses");
Check(!MotionDesk.Widgets.WallpaperPlacementPolicy.TryPlace(targetPlacement, () => parentPlacement, () => targetPlacement,
    (_,_) => true, () => false, () => true), "wallpaper z-order failure refuses");
Check(!MotionDesk.Widgets.WallpaperPlacementPolicy.TryPlace(targetPlacement, () => parentPlacement, () => Rectangle.Empty,
    (_,_) => true, () => true, () => true), "wallpaper wrong final bounds refuses even after native success");
int parentChecks=0;
Check(!MotionDesk.Widgets.WallpaperPlacementPolicy.TryPlace(targetPlacement, () => parentPlacement, () => targetPlacement,
    (_,_) => true, () => true, () => ++parentChecks==1), "wallpaper parent disappears before final readback");
int originChecks=0;
Check(!MotionDesk.Widgets.WallpaperPlacementPolicy.TryPlace(targetPlacement, () => ++originChecks==1?parentPlacement:Point.Empty,
    () => targetPlacement, (_,_) => true, () => true, () => true), "wallpaper topology moves during attach");
Check(!MotionDesk.Widgets.WallpaperPlacementPolicy.TryPlace(new Rectangle(int.MaxValue,0,1,1), () => new Point(int.MinValue,0),
    () => null, (_,_) => throw new Exception("overflow move"), () => true, () => true), "wallpaper relative coordinate overflow rejected");
Check(!MotionDesk.Widgets.WallpaperPlacementPolicy.TryPlace(Rectangle.Empty, () => parentPlacement, () => null,
    (_,_) => true, () => true, () => true), "wallpaper empty target rejected");
Check(!MotionDesk.Widgets.WallpaperPlacementPolicy.NeedsHostRebuild(false,false,true,false), "wallpaper initial in-flight attach does not rebuild");
Check(!MotionDesk.Widgets.WallpaperPlacementPolicy.NeedsHostRebuild(false,false,false,false), "wallpaper pending retry does not rebuild");
Check(!MotionDesk.Widgets.WallpaperPlacementPolicy.NeedsHostRebuild(false,true,true,false), "wallpaper in-flight settle owns recovery");
Check(!MotionDesk.Widgets.WallpaperPlacementPolicy.NeedsHostRebuild(false,true,false,true), "wallpaper verified parent remains healthy");
Check(MotionDesk.Widgets.WallpaperPlacementPolicy.NeedsHostRebuild(false,true,false,false), "wallpaper lost verified parent rebuilds");
Check(MotionDesk.Widgets.WallpaperPlacementPolicy.NeedsHostRebuild(true,false,false,false), "wallpaper disposed renderer rebuilds");
Console.WriteLine($"Core foundation: {checks} checks passed.");

sealed class ManualClock : TimeProvider
{
    private long _time;
    public override long TimestampFrequency => 1;
    public override long GetTimestamp() => _time;
    public void Advance(long seconds) => _time += seconds;
}
sealed class ManualContext : SynchronizationContext
{
    private readonly Queue<(SendOrPostCallback, object?)> _queue = new();
    public int Pending => _queue.Count;
    public override void Post(SendOrPostCallback d, object? state) => _queue.Enqueue((d,state));
    public void Drain() { while (_queue.TryDequeue(out var item)) item.Item1(item.Item2); }
}
