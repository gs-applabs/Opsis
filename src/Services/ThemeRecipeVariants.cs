using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MotionDesk.Services;

/// <summary>
/// Named theme variants over the existing preset + weather scene pair: compare two recipes and
/// compose a new one from chosen components. Data only; applying stays with the existing owners.
/// </summary>
public static class ThemeRecipeVariants
{
    public enum Component { Explorer, Taskbar, StartButton, HotCorners, Materials, Weather }

    public sealed record Recipe(AppearancePresets.Preset Appearance, WeatherSceneComposer.Scene Scene);
    public sealed record Difference(Component Component, string Setting, string Left, string Right);

    internal static readonly IReadOnlyDictionary<Component, string[]> AppearanceFields = new Dictionary<Component, string[]>
    {
        [Component.Explorer] = ["HideFileExt", "Hidden", "CompactMode", "ExplorerLaunchTo", "ExplorerStatusBar",
            "ExplorerSyncNotifications", "ExplorerPreviewHandlers"],
        [Component.Taskbar] = ["TaskbarAlignment", "TaskbarWidgets", "TaskbarTaskView", "TaskbarSearch", "TaskbarCombine",
            "SecondaryTaskbarCombine", "OpsisTaskbar"],
        [Component.StartButton] = ["OpsisStartButtonStyle"],
        [Component.HotCorners] = ["HotCornersEnabled", "TopLeft", "TopRight", "BottomLeft", "BottomRight", "DwellMs",
            "EdgePixels", "PauseOnFullscreen"],
        [Component.Materials] = ["Materials"],
    };

    internal static readonly string[] SceneFields =
        ["Weather", "Time", "Wind", "Landmark", "PhotoFocus", "Glass", "RainLandscape", "RainGlass", "ShowInfo"];

    public static Recipe Current(string name) =>
        new(AppearancePresets.Capture(name), WeatherSceneComposer.Capture(name));

    public static Recipe Local(string name) => new(AppearancePresets.Read(name), WeatherSceneComposer.Read(name));

    public static Recipe FromBundle(string file)
    {
        var (appearance, scene) = OpsisThemeBundle.ReadReviewedSettings(OpsisThemeBundle.Review(file));
        return new Recipe(appearance, scene);
    }

    /// <summary>Names that have both a preset and a scene, so they can be loaded as a variant.</summary>
    public static IReadOnlyList<string> LocalNames() => AppearancePresets.List()
        .Intersect(WeatherSceneComposer.List(), StringComparer.Ordinal).ToArray();

    /// <summary>Settings that differ, in stable component and field order. Names are not compared.</summary>
    public static IReadOnlyList<Difference> Compare(Recipe left, Recipe right)
    {
        var result = new List<Difference>();
        var (la, ra) = (Object(left.Appearance), Object(right.Appearance));
        var (ls, rs) = (Object(left.Scene), Object(right.Scene));
        foreach (var component in Enum.GetValues<Component>())
        {
            var (l, r, fields) = component == Component.Weather ? (ls, rs, SceneFields) : (la, ra, AppearanceFields[component]);
            foreach (var field in fields)
                if (!JsonNode.DeepEquals(l[field], r[field]))
                    result.Add(new Difference(component, field, Text(l[field]), Text(r[field])));
        }
        return result;
    }

    /// <summary>
    /// A new recipe: <paramref name="basis"/> with the chosen components taken from <paramref name="donor"/>.
    /// Neither input changes. A setting the donor does not specify keeps the basis value.
    /// </summary>
    public static Recipe Compose(Recipe basis, Recipe donor, IReadOnlyCollection<Component> take, string name)
    {
        var appearance = Object(basis.Appearance);
        var scene = Object(basis.Scene);
        var (donorAppearance, donorScene) = (Object(donor.Appearance), Object(donor.Scene));
        foreach (var component in take.Distinct())
        {
            var (target, source, fields) = component == Component.Weather
                ? (scene, donorScene, SceneFields)
                : (appearance, donorAppearance, AppearanceFields[component]);
            foreach (var field in fields)
                if (source[field] is { } value) target[field] = value.DeepClone();
        }
        var trimmed = (name ?? "").Trim();
        appearance["Name"] = trimmed;
        scene["Name"] = trimmed;
        var recipe = new Recipe(appearance.Deserialize<AppearancePresets.Preset>()!, scene.Deserialize<WeatherSceneComposer.Scene>()!);
        AppearancePresets.Validate(recipe.Appearance);
        WeatherSceneComposer.Validate(recipe.Scene);
        return recipe;
    }

    public static void Save(Recipe recipe) =>
        OpsisThemeBundle.SaveNew(recipe.Appearance, recipe.Scene, "Before saving a theme variant");

    public static void Export(Recipe recipe, string destination) =>
        OpsisThemeBundle.Export(recipe.Appearance, recipe.Scene, destination);

    private static JsonObject Object<T>(T value) => JsonSerializer.SerializeToNode(value)!.AsObject();
    private static string Text(JsonNode? node) => node switch
    {
        null => "—",
        JsonValue value when value.TryGetValue<string>(out var text) => text,
        _ => node.ToJsonString()
    };
}
