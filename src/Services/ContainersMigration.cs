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
                        // Preserve root-only references in the first tab without
                        // duplicating items already stored in any existing tab.
                        var tabPaths = s.Tabs.SelectMany(t => t.Items ?? new()).Select(item => item.Path)
                            .ToHashSet(StringComparer.OrdinalIgnoreCase);
                        var rootOnly = (s.Items ?? new List<ContainerItem>())
                            .Concat((s.Paths ?? Array.Empty<string>()).Select(p => new ContainerItem { Path = p }))
                            .Where(item => !tabPaths.Contains(item.Path))
                            .DistinctBy(item => item.Path, StringComparer.OrdinalIgnoreCase).ToArray();
                        for (int i = 0; i < s.Tabs.Count; i++)
                        {
                            IEnumerable<ContainerItem> items = s.Tabs[i].Items ?? new();
                            if (i == 0) items = items.Concat(rootOnly);
                            tabs.Add(new JsonObject { ["TabName"] = string.IsNullOrWhiteSpace(s.Tabs[i].Name) ? (i == 0 ? (s.Title ?? "Main") : $"Tab {i + 1}") : s.Tabs[i].Name, ["Items"] = ItemsOf(items) });
                        }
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
