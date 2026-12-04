using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MotionDesk.Services;

/// <summary>Optional adapter to an already installed, compatible Windhawk CLI.
/// No bundled mods, installs, updates, elevation, injection, arbitrary commands,
/// XAML/JS evaluation, or direct writes to another product's storage.</summary>
public static class NativeShellThemeBridge
{
    public sealed record Target(string Id, string Label, string[] Themes, string Key = "theme");
    public static IReadOnlyList<Target> Targets { get; } = Array.AsReadOnly(new[]
    {
        new Target("windows-11-start-menu-styler", "Start Menu", new[] { "", "TranslucentStartMenu", "NoRecommendedSection", "SideBySide", "Windows10", "WindowGlass", "LayerMicaUI", "Borderless", "FullScreen" }),
        new Target("windows-11-file-explorer-styler", "File Explorer", new[] { "", "Translucent Explorer11", "MicaBar", "NoCommandBar", "Minimal Explorer11", "Tabless", "WindowGlass", "AddressSearchOnly", "TintedGlass", "LiquidGlass" }),
        new Target("windows-11-taskbar-styler", "Taskbar", new[] { "", "TranslucentTaskbar", "DockLike", "SimplyTransparent", "Squircle", "WinXP", "WinVista", "CleanSlate", "TaskbarXII" }),
        new Target("windows-11-notification-center-styler", "Notification Center + Quick Settings", new[] { "", "TranslucentShell", "Matter", "Unified", "WindowGlass", "TintedGlass", "Fluid", "LiquidGlass", "BetterControl11", "LayerMicaUI", "Borderless", "Densy", "FrostyGlass" }),
        new Target("confirm-closing-multiple-explorer-tabs", "Explorer tabs — default close confirmation", new[] { "cancel", "closeTabs" }, "defaultButton"),
        new Target("explorer-command-bar", "Explorer command bar — settings button", new[] { "true", "false" }, "showSettingsItem"),
        new Target("taskbar-volume-control", "Native volume indicator", new[] { "win11", "modern", "classic", "none" }, "volumeIndicator"),
        new Target("taskbar-tray-system-icon-tweaks", "Native tray — notification bell", new[] { "never", "whenInactive", "whenInactiveAndNoDnd", "always" }, "hideBellIcon")
    });

    private static string BackupFile => Path.Combine(AppPaths.AppDataFolder, "native-shell-theme-backups.json");
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static bool IsKnownTheme(string id, string theme) =>
        Targets.Any(x => x.Id == id && x.Themes.Contains(theme, StringComparer.Ordinal));
    private static bool KnownId(string id) => Targets.Any(x => x.Id == id);
    private static string KeyFor(string id) => Targets.Single(x => x.Id == id).Key;
    private static bool SafeStoredTheme(string? theme) => theme != null && theme.Length <= 128 && !theme.Any(char.IsControl);

    public static string? FindCli()
    {
        foreach (var special in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var root = Environment.GetFolderPath(special);
            if (string.IsNullOrEmpty(root)) continue;
            var directory = Path.Combine(root, "Windhawk");
            var path = Path.Combine(directory, "windhawk-cli.exe");
            if (File.Exists(path) && File.Exists(Path.Combine(directory, "windhawk.ini")) &&
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 &&
                (File.GetAttributes(directory) & FileAttributes.ReparsePoint) == 0)
                return path;
        }
        return null;
    }

    private static void EnsureWritable(string id)
    {
        if (!KnownId(id)) throw new ArgumentOutOfRangeException(nameof(id));
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold)
            throw new InvalidOperationException("Windows 11 compatibility review is required.");
        if ((id == "windows-11-taskbar-styler" || id.StartsWith("taskbar-", StringComparison.Ordinal)) && AppSettings.Peek().ReplaceWindowsTaskbar)
            throw new InvalidOperationException("Turn off the Opsis replacement taskbar before using native Taskbar Styler.");
        if (OpsisModCompatibility.ScanCached().Any(x => x.Risk == "High"))
            throw new InvalidOperationException("A competing shell replacement is installed. Resolve it first.");
    }

    // Parse only the official schema-1 CLI envelope, never execute or render it.
    public static string ParseTheme(string json, string id)
    {
        if (!KnownId(id) || json.Length > 65536) throw new InvalidDataException("Invalid CLI response.");
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        PluginCapabilityManifest.RequireUniqueFields(root);
        if (root.GetProperty("schemaVersion").GetInt32() != 1 || !root.GetProperty("success").GetBoolean())
            throw new InvalidDataException("Unsupported Windhawk CLI response.");
        var data = root.GetProperty("data");
        PluginCapabilityManifest.RequireUniqueFields(data);
        if (data.GetProperty("id").GetString() != id || data.GetProperty("key").GetString() != KeyFor(id))
            throw new InvalidDataException("Unexpected Windhawk theme response.");
        var value = data.GetProperty("value");
        string? result = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.True when KeyFor(id) == "showSettingsItem" => "true",
            JsonValueKind.False when KeyFor(id) == "showSettingsItem" => "false",
            _ => null
        };
        if (result == null) throw new InvalidDataException("Setting is not initialized. Configure it in Windhawk first.");
        if (!SafeStoredTheme(result)) throw new InvalidDataException("Unsupported theme value.");
        return result!;
    }

    private const int OutputLimit = 65536;
    internal static async Task<string> ReadBoundedAsync(TextReader reader, CancellationToken token)
    {
        var output = new System.Text.StringBuilder();
        var buffer = new char[4096];
        while (true)
        {
            int read = await reader.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false);
            if (read == 0) return output.ToString();
            if (read > OutputLimit - output.Length) throw new InvalidDataException("Windhawk CLI output exceeds quota.");
            output.Append(buffer, 0, read);
        }
    }

    private static async Task<string> Run(string id, string? theme = null)
    {
        if (!KnownId(id) || (theme != null && !SafeStoredTheme(theme))) throw new ArgumentException("Invalid theme request.");
        var cli = FindCli() ?? throw new FileNotFoundException("Compatible windhawk-cli.exe was not found in the installed Windhawk folder.");
        var info = new ProcessStartInfo(cli) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(cli)! };
        foreach (var token in new[] { "--json", "--quiet", "mod", "settings", theme == null ? "get" : "set", id })
            info.ArgumentList.Add(token);
        var key = KeyFor(id);
        info.ArgumentList.Add(theme == null ? key : key + "=" + theme);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Windhawk CLI could not start.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            var stdout = ReadBoundedAsync(process.StandardOutput, deadline.Token);
            var stderr = ReadBoundedAsync(process.StandardError, deadline.Token);
            await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(deadline.Token));
            var output = await stdout;
            var error = await stderr;
            if (process.ExitCode != 0 || output.Length > 65536 || error.Length > 65536)
                throw new InvalidOperationException("Windhawk CLI rejected the request (exit " + process.ExitCode + "). Confirm the compatible mod is installed.");
            return output;
        }
        catch (Exception ex)
        {
            try { if (!process.HasExited) process.Kill(); } catch { }
            if (ex is OperationCanceledException)
                throw new TimeoutException("Windhawk CLI timed out. Re-read the actual theme before retrying.");
            throw;
        }
    }

    private static async Task<string> ReadThemeCore(string id) => ParseTheme(await Run(id), id);
    public static async Task<string> ReadTheme(string id)
    {
        if (!await Gate.WaitAsync(0)) throw new InvalidOperationException("Another native shell operation is running.");
        try { return await ReadThemeCore(id); }
        finally { Gate.Release(); }
    }

    private static Dictionary<string, string> ReadBackups()
    {
        MotionDesk.Containers.NativeMigration.RejectReparsePath(BackupFile);
        if (!File.Exists(BackupFile)) return new();
        if (new FileInfo(BackupFile).Length > 8192) throw new InvalidDataException("Native shell theme backup oversized.");
        using var doc = JsonDocument.Parse(AtomicFile.ReadAllText(BackupFile));
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        var values = doc.RootElement.Deserialize<Dictionary<string, string>>()
            ?? throw new InvalidDataException("Invalid native theme backup.");
        if (values.Any(x => !KnownId(x.Key) || !SafeStoredTheme(x.Value))) throw new InvalidDataException("Invalid native theme backup entry.");
        return values;
    }

    internal static void RequireObservedTheme(string? expected, string actual)
    {
        if (expected != null && !string.Equals(expected, actual, StringComparison.Ordinal))
            throw new InvalidOperationException("Native shell setting changed; read it again before applying.");
    }

    public static Task<string> Apply(string id, string theme) => Apply(id, theme, null);

    public static async Task<string> Apply(string id, string theme, string? expected)
    {
        if (!IsKnownTheme(id, theme)) throw new ArgumentOutOfRangeException(nameof(theme));
        if (!await Gate.WaitAsync(0)) throw new InvalidOperationException("Another native shell operation is running.");
        try
        {
            EnsureWritable(id);
            var current = await ReadThemeCore(id);
            RequireObservedTheme(expected, current);
            if (current == theme) return current;
            var backups = ReadBackups();
            if (!backups.ContainsKey(id))
            {
                backups.Add(id, current);
                AtomicFile.WriteAllText(BackupFile, JsonSerializer.Serialize(backups));
            }
            EnsureWritable(id);
            RequireObservedTheme(current, await ReadThemeCore(id));
            await Run(id, theme);
            var actual = await ReadThemeCore(id);
            if (actual != theme) throw new InvalidOperationException("Theme readback differs; restore the original if necessary.");
            return actual;
        }
        finally { Gate.Release(); }
    }

    public static Task<string> Restore(string id) => Restore(id, null);

    public static async Task<string> Restore(string id, string? expected)
    {
        if (!await Gate.WaitAsync(0)) throw new InvalidOperationException("Another native shell operation is running.");
        try
        {
            EnsureWritable(id);
            if (!ReadBackups().TryGetValue(id, out var original)) throw new InvalidOperationException("No original theme backup for this mod.");
            var current = await ReadThemeCore(id);
            RequireObservedTheme(expected, current);
            if (current != original)
            {
                EnsureWritable(id);
                RequireObservedTheme(current, await ReadThemeCore(id));
                await Run(id, original);
            }
            var actual = await ReadThemeCore(id);
            if (actual != original) throw new InvalidOperationException("Theme restore readback differs.");
            return actual;
        }
        finally { Gate.Release(); }
    }
}
