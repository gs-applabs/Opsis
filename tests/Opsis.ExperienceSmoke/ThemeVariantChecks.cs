using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using MotionDesk.Services;

// R45-OPS-04: variants are data only. Runs against a temporary OPSIS_APPDATA; applies nothing.
internal static class ThemeVariantChecks
{
    internal static int Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "opsis-theme-variants-" + Guid.NewGuid().ToString("N"));
        var previous = Environment.GetEnvironmentVariable("OPSIS_APPDATA");
        Environment.SetEnvironmentVariable("OPSIS_APPDATA", root);
        int failures = 0, passed = 0;
        void Check(bool ok, string what)
        {
            if (ok) passed++; else { failures++; Console.WriteLine("FAIL " + what); }
        }
        try
        {
            var a = new ThemeRecipeVariants.Recipe(
                new AppearancePresets.Preset { Name = "Alpha", HideFileExt = 0, TaskbarAlignment = 1, TopLeft = "None" },
                new WeatherSceneComposer.Scene { Name = "Alpha", Weather = "Clear" });
            var b = new ThemeRecipeVariants.Recipe(
                new AppearancePresets.Preset { Name = "Beta", HideFileExt = 1, TaskbarAlignment = 0, TaskbarCombine = 2 },
                new WeatherSceneComposer.Scene { Name = "Beta", Weather = "Snow", RainGlass = 150 });
            string Snapshot(ThemeRecipeVariants.Recipe r) => JsonSerializer.Serialize(r.Appearance) + JsonSerializer.Serialize(r.Scene);
            var (beforeA, beforeB) = (Snapshot(a), Snapshot(b));

            var classified = ThemeRecipeVariants.AppearanceFields.Values.SelectMany(x => x).ToArray();
            var presetFields = typeof(AppearancePresets.Preset).GetProperties().Select(x => x.Name).Except(["Schema", "Name"]).ToArray();
            var sceneFields = typeof(WeatherSceneComposer.Scene).GetProperties().Select(x => x.Name).Except(["Schema", "Name"]).ToArray();
            Check(classified.Order().SequenceEqual(presetFields.Order()), "every preset setting belongs to exactly one component");
            Check(ThemeRecipeVariants.SceneFields.Order().SequenceEqual(sceneFields.Order()), "every scene setting is compared");

            Check(ThemeRecipeVariants.Compare(a, a).Count == 0, "identical recipes have no differences");
            var differences = ThemeRecipeVariants.Compare(a, b);
            Check(differences.Select(x => x.Setting).SequenceEqual(
                ["HideFileExt", "TaskbarAlignment", "TaskbarCombine", "Weather", "RainGlass"]), "differences are exact and ordered");

            var mixed = ThemeRecipeVariants.Compose(a, b, [ThemeRecipeVariants.Component.Taskbar, ThemeRecipeVariants.Component.Weather], " Mixed ");
            Check(mixed.Appearance.Name == "Mixed" && mixed.Scene.Name == "Mixed", "variant gets one trimmed name");
            Check(mixed.Appearance.TaskbarAlignment == 0 && mixed.Appearance.TaskbarCombine == 2 && mixed.Appearance.HideFileExt == 0 &&
                  mixed.Scene.Weather == "Snow" && mixed.Scene.RainGlass == 150, "only chosen components are reused");
            var kept = ThemeRecipeVariants.Compose(b, a, [ThemeRecipeVariants.Component.Taskbar], "Kept");
            Check(kept.Appearance.TaskbarCombine == 2, "a setting the donor does not specify is kept");
            Check(Snapshot(a) == beforeA && Snapshot(b) == beforeB, "composition never changes its inputs");
            Check(Snapshot(mixed) == Snapshot(ThemeRecipeVariants.Compose(a, b,
                [ThemeRecipeVariants.Component.Weather, ThemeRecipeVariants.Component.Taskbar], "Mixed")), "composition is deterministic");

            bool refused = false;
            try { ThemeRecipeVariants.Compose(a, b, [], "../escape"); } catch (ArgumentException) { refused = true; }
            Check(refused, "unsafe variant name refused");

            ThemeRecipeVariants.Save(mixed);
            Check(ThemeRecipeVariants.LocalNames().Contains("Mixed") && Snapshot(ThemeRecipeVariants.Local("Mixed")) == Snapshot(mixed),
                "saved variant reads back");
            refused = false;
            try { ThemeRecipeVariants.Save(mixed); } catch (IOException) { refused = true; }
            Check(refused, "existing variant is never overwritten");

            var bundle = Path.Combine(root, "mixed.opsis-theme");
            ThemeRecipeVariants.Export(mixed, bundle);
            Check(Snapshot(ThemeRecipeVariants.FromBundle(bundle)) == Snapshot(mixed), "variant round-trips through the existing bundle");
        }
        catch (Exception ex) { failures++; Console.WriteLine("FAIL " + ex); }
        finally
        {
            Environment.SetEnvironmentVariable("OPSIS_APPDATA", previous);
            try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        Console.WriteLine($"Theme variants: {passed} passed, {failures} failed");
        return failures == 0 ? 0 : 1;
    }
}
