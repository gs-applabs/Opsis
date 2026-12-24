using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MotionDesk.Services;

// R45-OPS-01: deterministic, explainable rules. Pure evaluation; loads no profile.
internal static class AutomationRuleChecks
{
    internal static int Run()
    {
        int failures = 0, passed = 0;
        void Check(bool ok, string what)
        {
            if (ok) passed++; else { failures++; Console.WriteLine("FAIL " + what); }
        }
        try
        {
            var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "game" };
            var context = new AutomationService.RuleContext(true, false, 0.4f, 2, running);
            AutomationRule Rule(string name, string process = "", string power = "Any", int below = 0, int monitors = 0, bool enabled = true) =>
                new() { Name = name, Profile = "Work", TriggerProcess = process, PowerCondition = power,
                    BatteryBelowPercent = below, MonitorCount = monitors, Enabled = enabled };
            var rules = new[]
            {
                Rule("off", "game", enabled: false), Rule("empty"), Rule("ac", power: "AC"), Rule("low", below: 20),
                Rule("one", monitors: 1), Rule("other", "editor"), Rule("docked", monitors: 2), Rule("play", "game.exe")
            };
            var explained = AutomationService.Explain(rules, context);
            Check(explained.Select(x => x.State).SequenceEqual(new[]
            {
                AutomationService.RuleState.Disabled, AutomationService.RuleState.Incomplete,
                AutomationService.RuleState.PowerMismatch, AutomationService.RuleState.BatteryMismatch,
                AutomationService.RuleState.MonitorMismatch, AutomationService.RuleState.ProcessNotRunning,
                AutomationService.RuleState.Matches, AutomationService.RuleState.Matches
            }), "each rule gets its exact reason");
            Check(explained.Single(x => x.Wins).Rule.Name == "docked", "first match in saved order wins");
            Check(AutomationService.Match(rules[7], context with { Processes = null }) == AutomationService.RuleState.ProcessUnknown,
                "unknown process list is not a non-running program");
            Check(AutomationService.HasTrigger(Rule("dock", monitors: 3)) && !AutomationService.HasTrigger(Rule("bad", monitors: 17)),
                "monitor count is a bounded trigger");

            var plain = JsonSerializer.Serialize(Rule("p", "game"));
            Check(!plain.Contains("MonitorCount") && JsonSerializer.Serialize(Rule("p", monitors: 2)).Contains("\"MonitorCount\":2"),
                "existing rule files keep their shape");
            var template = AutomationService.ParseTemplate(System.Text.Encoding.UTF8.GetBytes(
                """{"Name":"Dock","Profile":"Work","TriggerProcess":"","MonitorCount":2}"""));
            Check(template.MonitorCount == 2 && !template.Enabled, "imported monitor rule stays disabled");
            var committed = AutomationService.SnapshotRules([Rule("a", monitors: 2)], []);
            var edited = AutomationService.SnapshotRules([Rule("a", monitors: 3)], committed);
            Check(!ReferenceEquals(edited[0], committed[0]) && edited[0].MonitorCount == 3, "editing the monitor count re-arms the rule");
        }
        catch (Exception ex) { failures++; Console.WriteLine("FAIL " + ex); }
        Console.WriteLine($"Rule preview: {passed} passed, {failures} failed");
        return failures == 0 ? 0 : 1;
    }
}
