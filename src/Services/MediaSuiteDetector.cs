using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace MotionDesk.Services
{
    /// <summary>Is Opsis Media Suite (the former Waveframe) installed? "Audio management" is offered as an extra feature only then. Looks at the usual folders and the uninstall registry.</summary>
    public static class MediaSuiteDetector
    {
        public static readonly string[] DisplayNames = { "Opsis Media Suite", "Waveframe" };

        public static IEnumerable<string> CandidatePaths()
        {
            string local = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
            string pf = Environment.GetEnvironmentVariable("ProgramFiles") ?? "";
            string pf86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? "";
            foreach (var root in new[] { string.IsNullOrWhiteSpace(local) ? "" : Path.Combine(local, "Programs"), pf, pf86 })
            {
                if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) continue;
                foreach (var name in new[] { "Opsis Media Suite", "waveframe", "Waveframe" })
                    yield return Path.Combine(root, name);
            }
        }

        // Existing Windows MediaSession provider identities from Media Suite's
        // packaged appId and its development BrowserWindow app details.
        // Installation alone is not a live provider. No heuristic name matching.
        internal static bool IsSessionSource(string? source) =>
            string.Equals(source, "com.example.waveframe", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(source, "gs-applabs.opsis-media-suite.dev", StringComparison.OrdinalIgnoreCase);

        internal static T? PreferredSession<T>(T? current, IEnumerable<T> sessions, Func<T,string> source) where T : class
        {
            if (current != null && IsSessionSource(source(current))) return current;
            return sessions.FirstOrDefault(session => IsSessionSource(source(session)));
        }

        private static readonly string[] ExecutableNames = { "Opsis Media Suite.exe", "Waveframe.exe" };

        // A stale uninstall entry, updater, or uninstaller alone is not proof
        // of a usable player. This probe does not launch anything.
        internal static bool HasPlayer(string folder)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder) ||
                    folder.StartsWith(@"\\", StringComparison.Ordinal) || !Directory.Exists(folder)) return false;
                MotionDesk.Containers.NativeMigration.RejectReparsePath(folder);
                foreach (var name in ExecutableNames)
                {
                    var path = Path.Combine(folder, name);
                    if (!File.Exists(path)) continue;
                    MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
                    if (new FileInfo(path).Length > 0) return true;
                }
                return false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
        }

        public static bool Decide(IEnumerable<string> existingFolders, IEnumerable<string> uninstallDisplayNames) =>
            existingFolders.Any(HasPlayer);

        private static readonly object CacheGate = new();
        private static bool? _cached;
        private static long _checkedAt;
        private const long CacheMs = 30_000;

        public static bool IsInstalled(bool refresh = false)
        {
            lock (CacheGate)
            {
            long now = Environment.TickCount64;
            if (_cached.HasValue && !refresh && now - _checkedAt < CacheMs) return _cached.Value;
            var folders = new List<string>(CandidatePaths());
            foreach (var (hive, view, sub) in new[]
            {
                (RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                (RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                (RegistryHive.CurrentUser, RegistryView.Default, @"Software\Microsoft\Windows\CurrentVersion\Uninstall"),
            })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var k = baseKey.OpenSubKey(sub);
                    if (k == null) continue;
                    foreach (var n in k.GetSubKeyNames())
                    {
                        using var entry = k.OpenSubKey(n);
                        if (entry?.GetValue("DisplayName") is not string dn ||
                            !DisplayNames.Any(d => dn.Equals(d, StringComparison.OrdinalIgnoreCase) ||
                                dn.StartsWith(d + " ", StringComparison.OrdinalIgnoreCase))) continue;
                        if (entry.GetValue("InstallLocation") is string loc)
                        {
                            loc = Environment.ExpandEnvironmentVariables(loc.Trim('"', ' '));
                            if (Path.IsPathFullyQualified(loc) && !loc.StartsWith(@"\\", StringComparison.Ordinal))
                                folders.Add(loc);
                        }
                    }
                }
                catch (Exception) { }
            }
            _checkedAt = now;
            return (_cached = folders.Distinct(StringComparer.OrdinalIgnoreCase).Any(HasPlayer)).Value;
            }
        }
    }
}
