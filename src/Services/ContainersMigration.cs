using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using MotionDesk.Widgets;

namespace MotionDesk.Services
{
    // Compatibility serializer only. The native migration owns staging, validation
    // and publication; no legacy settings/layout writer or runtime entry point remains.
    internal static class ContainersMigration
    {
        /// <summary>Builds the containers.json text (DeskContainers schema) for the given legacy container states. Pixel sizes are divided by <paramref name="dpiScale"/>.</summary>
        internal static string Convert(IReadOnlyList<DeskContainerState> states, double dpiScale)
        {
            var array = new JsonArray();
            foreach (var s in states)
            {
                bool portal = !string.IsNullOrWhiteSpace(s.PortalFolder);
                bool note = s.IsNote && !portal;
                double h = Math.Max(60, s.Height / dpiScale);
                var container = new JsonObject
                {
                    ["Id"] = Guid.NewGuid().ToString(),
                    ["Title"] = string.IsNullOrWhiteSpace(s.Title) ? "Container" : s.Title,
                    ["X"] = Math.Round(s.X / dpiScale, 1),
                    ["Y"] = Math.Round(s.Y / dpiScale, 1),
                    ["Width"] = Math.Round(Math.Max(120, s.Width / dpiScale), 1),
                    ["Height"] = Math.Round(h, 1),
                    ["IsLocked"] = s.IsLocked ? "true" : "false",
                    ["IsHidden"] = "false",
                    ["IsRolled"] = s.IsRolledUp ? "true" : "false",
                    ["UnrolledHeight"] = Math.Round(h, 1),
                    ["CustomColor"] = null,
                    ["ContainerBorderThickness"] = 2
                };
                container["IconSize"] = s.IconPx switch { <= 16 => "Tiny", <= 24 => "Small", <= 32 => "Medium", <= 48 => "Large", _ => "Huge" };
                container["TitleTextSize"] = s.TitleFontSize switch { <= 10.5f => "Small", <= 12.5f => "Medium", <= 16.5f => "Large", <= 20.5f => "Extra Large", _ => "Huge" };
                string[] fonts = { "Segoe UI", "Segoe UI Semibold", "Arial", "Calibri", "Cambria", "Consolas", "Georgia", "Tahoma", "Trebuchet MS", "Verdana", "Comic Sans MS" };
                if (!string.IsNullOrWhiteSpace(s.TitleFontFamily) && fonts.Contains(s.TitleFontFamily)) container["TitleFontFamily"] = s.TitleFontFamily;

                if (portal)
                {
                    container["ItemsType"] = "Portal";
                    container["Items"] = "";                      // portal containers keep their folder in "Path" (Items stays an empty string)
                    container["Path"] = s.PortalFolder;
                    container["TabsEnabled"] = "false"; container["CurrentTab"] = 0; container["Tabs"] = new JsonArray();
                }
                else if (note)
                {
                    container["ItemsType"] = "Note";
                    container["Items"] = new JsonArray();
                    container["NoteContent"] = s.NoteText ?? "";
                    container["TextColor"] = "White";
                    container["TabsEnabled"] = "false"; container["CurrentTab"] = 0; container["Tabs"] = new JsonArray();
                }
                else
                {
                    container["ItemsType"] = "Data";
                    if (s.Tabs is { Count: > 1 })
                    {
                        container["Items"] = new JsonArray();
                        container["TabsEnabled"] = "true";
                        container["CurrentTab"] = Math.Clamp(s.ActiveTab, 0, s.Tabs.Count - 1);
                        var tabs = new JsonArray();
                        for (int i = 0; i < s.Tabs.Count; i++)
                            tabs.Add(new JsonObject { ["TabName"] = string.IsNullOrWhiteSpace(s.Tabs[i].Name) ? (i == 0 ? (s.Title ?? "Main") : $"Tab {i + 1}") : s.Tabs[i].Name, ["Items"] = ItemsOf(s.Tabs[i].Items) });
                        container["Tabs"] = tabs;
                    }
                    else
                    {
                        // A legacy one-tab container can keep all references inside that tab.
                        // Merge historical storage locations without duplicating paths.
                        var combined = (s.Items ?? new List<ContainerItem>())
                            .Concat((s.Paths ?? Array.Empty<string>()).Select(p => new ContainerItem { Path = p }))
                            .Concat(s.Tabs?.SelectMany(t => t.Items) ?? Enumerable.Empty<ContainerItem>())
                            .DistinctBy(item => item.Path, StringComparer.OrdinalIgnoreCase);
                        container["Items"] = ItemsOf(combined);
                        container["TabsEnabled"] = "false"; container["CurrentTab"] = 0; container["Tabs"] = new JsonArray();
                    }
                }
                array.Add(container);
            }
            return array.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }

        // Import directly into the sole native engine, without round-tripping
        // through a legacy format that drops properties or blank placeholders.
        internal static Opsis.Containers.ContainersDocument ConvertNative(
            IReadOnlyList<DeskContainerState> states, IReadOnlyList<Opsis.Containers.MonitorInfo> monitors)
        {
            var document = new Opsis.Containers.ContainersDocument { Profile = "Legacy custom" };
            foreach (var s in states)
            {
                var c = new Opsis.Containers.Container
                {
                    Id = Guid.NewGuid().ToString(),
                    Title = string.IsNullOrWhiteSpace(s.Title) ? "Container" : s.Title,
                    Geometry = Opsis.Containers.LegacyImporter.Normalize(s.X, s.Y, Math.Clamp(s.Width, 120, 16000),
                        Math.Clamp(s.Height, 60, 16000), monitors),
                    Locked = s.IsLocked, RolledUp = s.IsRolledUp,
                    ExcludeFromQuickHide = s.ExcludeFromQuickHide,
                    UnrolledHeight = Math.Clamp(s.Height, 60, 16000),
                    Kind = !string.IsNullOrWhiteSpace(s.PortalFolder) ? Opsis.Containers.ContainerKind.Portal :
                        s.IsNote ? Opsis.Containers.ContainerKind.Note : Opsis.Containers.ContainerKind.Data,
                    Extra = new()
                };
                c.Appearance.IconSize = Math.Clamp(s.IconPx, 16, 128);
                c.TitleBar.FontSize = float.IsFinite(s.TitleFontSize) ? Math.Clamp(s.TitleFontSize, 6, 36) : 12;
                c.TitleBar.FontFamily = string.IsNullOrWhiteSpace(s.TitleFontFamily) ? "Segoe UI" : s.TitleFontFamily;
                if (s.AccentColorArgb != 0)
                    c.Appearance.FrameColor = $"#{s.AccentColorArgb & 0xFFFFFF:X6}";
                c.Extra["opsisShowItemLabels"] = JsonSerializer.SerializeToElement(s.ShowLabels);
                if (double.IsFinite(s.WindowOpacity) && s.WindowOpacity < 1)
                    c.Extra[MotionDesk.Containers.ContainerWindow.BackgroundOpacityKey] = JsonSerializer.SerializeToElement((int)Math.Round(Math.Clamp(s.WindowOpacity, .2, 1) * 100));
                // Preserve original data for settings that do not have a safe
                // exact native equivalent; do not activate automatic moves.
                c.Extra["opsisLegacySettings"] = JsonSerializer.SerializeToElement(new
                {
                    s.WindowOpacity, s.SortMode, s.AutoCollectExtensions, s.PlaceNewIconsHereByDefault,
                    s.AccentColorArgb
                });
                c.Extra["opsisSortMode"] = JsonSerializer.SerializeToElement(s.SortMode?.ToLowerInvariant() switch
                {
                    "name" or "alphabetical" => "name",
                    "type" or "extension" => "type",
                    "name-desc" => "name-desc",
                    "type-desc" => "type-desc",
                    _ => "manual"
                });
                if (c.Kind == Opsis.Containers.ContainerKind.Portal) c.Source = s.PortalFolder;
                else if (c.Kind == Opsis.Containers.ContainerKind.Note) c.Source = s.NoteText ?? "";
                else
                {
                    var top = (s.Items ?? new()).Concat((s.Paths ?? []).Select(p => new ContainerItem { Path = p }));
                    if (s.Tabs is { Count: > 1 })
                    {
                        c.TabsEnabled = true;
                        c.CurrentTab = Math.Clamp(s.ActiveTab, 0, s.Tabs.Count - 1);
                        for (int i = 0; i < s.Tabs.Count; i++)
                        {
                            var tab = s.Tabs[i];
                            var entries = i == c.CurrentTab ? tab.Items.Concat(top) : tab.Items;
                            c.Tabs.Add(new Opsis.Containers.ContainerTab { Name = string.IsNullOrWhiteSpace(tab.Name) ? $"Tab {i+1}" : tab.Name,
                                Items = NativeItems(entries) });
                        }
                    }
                    else c.Items = NativeItems(top.Concat(s.Tabs?.SelectMany(t => t.Items) ?? []));
                }
                document.Containers.Add(c);
            }
            // Translate known legacy auto-collection settings into the existing
            // reference-only native rules. Import disabled for explicit review:
            // no automatic desktop changes during migration.
            var rules = new List<MotionDesk.Containers.DesktopFileRule>();
            var defaults = new List<string>();
            var issues = new List<string>();
            for (int i = 0; i < states.Count; i++)
            {
                var old = states[i];
                var model = document.Containers[i];
                if (model.Kind != Opsis.Containers.ContainerKind.Data)
                {
                    if (old.PlaceNewIconsHereByDefault || !string.IsNullOrWhiteSpace(old.AutoCollectExtensions))
                        issues.Add("Unsupported legacy rule target: " + model.Title);
                    continue;
                }
                if (old.PlaceNewIconsHereByDefault) defaults.Add(model.Id);
                var extensions = (old.AutoCollectExtensions ?? "").Split(new[] { ',', ';', ' ', '\t', '\r', '\n' },
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(x => x.TrimStart('.')).ToArray();
                var valid = extensions.Where(x => x.Length is > 0 and <= 16 && x.All(char.IsAsciiLetterOrDigit))
                    .Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToArray();
                if (extensions.Length != valid.Length)
                    issues.Add("Review duplicate, unsupported or excessive legacy extensions: " + model.Title);
                if (valid.Length > 0)
                    rules.Add(new("Legacy · " + model.Title, model.Id,
                        [JsonSerializer.SerializeToElement(new { cond = "ext", value = valid })],
                        false, true, Native: true));
            }
            if (defaults.Count > 1) issues.Add("Multiple legacy default targets: choose one in Native rules.");
            if (rules.Count > 0 || defaults.Count > 0 || issues.Count > 0)
            {
                var package = new MotionDesk.Containers.DesktopOrganization(
                    [new("Legacy custom", document.Containers)], rules.ToArray(),
                    defaults.Count == 1 ? defaults[0] : null, true, issues.ToArray(),
                    RulesEnabled: false);
                (document.Extra ??= new())[MotionDesk.Containers.LayoutImport.PackageKey] =
                    JsonSerializer.SerializeToElement(package);
            }
            return document;
        }

        private static List<Opsis.Containers.ContainerItem> NativeItems(IEnumerable<ContainerItem> items)
        {
            var result = new List<Opsis.Containers.ContainerItem>();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Path)) continue;
                if (item.Path.StartsWith("::spacer::", StringComparison.Ordinal))
                {
                    if (paths.Add(item.Path)) result.Add(MotionDesk.Containers.ContainerWindow.NewSpacer());
                    continue;
                }
                if (!paths.Add(item.Path)) continue;
                result.Add(new Opsis.Containers.ContainerItem
                {
                    Id = Guid.NewGuid().ToString(), Path = item.Path,
                    DisplayName = Path.GetFileNameWithoutExtension(item.Path), IsFolder = Directory.Exists(item.Path)
                });
            }
            return result;
        }

        private static JsonArray ItemsOf(IEnumerable<ContainerItem>? items)
        {
            var arr = new JsonArray();
            int order = 0;
            foreach (var i in items ?? Enumerable.Empty<ContainerItem>())
            {
                if (string.IsNullOrWhiteSpace(i.Path)) continue;
                if (i.Path.StartsWith("::spacer::", StringComparison.Ordinal))      // blank spacer -> the engine's own spacer item
                {
                    arr.Add(new JsonObject { ["Filename"] = "INTERNAL_BLANK_EMPTY_" + Guid.NewGuid(), ["DisplayName"] = "", ["IsFolder"] = false, ["IsLink"] = false, ["IsNetwork"] = false, ["AlwaysRunAsAdmin"] = false, ["DisplayOrder"] = order++ });
                    continue;
                }
                string ext = Path.GetExtension(i.Path).ToLowerInvariant();
                arr.Add(new JsonObject
                {
                    ["Filename"] = i.Path,
                    ["IsFolder"] = Directory.Exists(i.Path),
                    ["IsLink"] = ext is ".lnk" or ".url",
                    ["IsNetwork"] = i.Path.StartsWith(@"\\", StringComparison.Ordinal),
                    ["DisplayName"] = Path.GetFileNameWithoutExtension(i.Path) is { Length: > 0 } n ? n : Path.GetFileName(i.Path),
                    ["AlwaysRunAsAdmin"] = false,
                    ["DisplayOrder"] = order++
                });
            }
            return arr;
        }
    }
}
