using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MotionDesk.Services;

// Pure, dependency-first planning over the existing OpsisModCore catalog.
// No Windows APIs, settings I/O, UI, timers, or runtime service instances.
internal static class ModuleDependencyGraph
{
    internal static string[] Order(IEnumerable<(string Id, string[] Requires)> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        var edges = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, requires) in modules)
        {
            if (string.IsNullOrWhiteSpace(id) || requires == null ||
                !edges.TryAdd(id, requires.ToArray()))
                throw new InvalidDataException("Invalid or duplicate module identity: " + id);
        }

        var degree = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var dependents = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in edges.Keys)
        {
            degree.Add(id, 0);
            dependents.Add(id, new List<string>());
        }
        foreach (var (id, requires) in edges)
        {
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var required in requires)
            {
                if (string.IsNullOrWhiteSpace(required) || !edges.ContainsKey(required) ||
                    !unique.Add(required))
                    throw new InvalidDataException("Invalid, unknown or duplicate requirement for " + id + ": " + required);
                if (StringComparer.OrdinalIgnoreCase.Equals(id, required))
                    throw new InvalidDataException("Self dependency: " + id);
                degree[id]++;
                dependents[required].Add(id);
            }
        }

        // Stable result even when declarations are shuffled. Preserve canonical IDs.
        var ready = new SortedSet<string>(degree.Where(p => p.Value == 0)
            .Select(p => p.Key), StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(edges.Count);
        while (ready.Count != 0)
        {
            string id = ready.Min!;
            ready.Remove(id);
            result.Add(id);
            foreach (var dependent in dependents[id])
                if (--degree[dependent] == 0) ready.Add(dependent);
        }
        if (result.Count != edges.Count)
            throw new InvalidDataException("Module dependency cycle or blocked dependent: " +
                string.Join(", ", degree.Where(p => p.Value > 0).Select(p => p.Key)
                    .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)));
        return result.ToArray();
    }
}
