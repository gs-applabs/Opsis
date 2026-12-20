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
public static partial class NativeShellThemeBridge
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

    // Do not infer CLI support from presence of a Windhawk process or a mod.
    internal static bool ReviewedCliFamily(int major,int minor)=>major==2&&minor==0;
    private static string? FindInstalledHost()
    {
        var candidates=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var special in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var root=Environment.GetFolderPath(special);
            if(string.IsNullOrEmpty(root))continue;
            var directory=Path.Combine(root,"Windhawk");
            var host=Path.Combine(directory,"windhawk.exe");
            try
            {
                MotionDesk.Containers.NativeMigration.RejectReparsePath(host);
                MotionDesk.Containers.NativeMigration.RejectReparsePath(Path.Combine(directory,"windhawk.ini"));
                if(File.Exists(host)&&File.Exists(Path.Combine(directory,"windhawk.ini")))candidates.Add(host);
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
        }
        // More than one standard installation is ambiguous, not a preference.
        return candidates.Count==1?candidates.Single():null;
    }
    public static string? FindCli()
    {
        var host=FindInstalledHost();
        if(host==null)return null;
        var path=Path.Combine(Path.GetDirectoryName(host)!,"windhawk-cli.exe");
        try
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
            return File.Exists(path)?path:null;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){return null;}
    }
    private static string RequireReviewedCliFamily(string host)
    {
        var version=FileVersionInfo.GetVersionInfo(host);
        if(!ReviewedCliFamily(version.ProductMajorPart,version.ProductMinorPart))
            throw new NotSupportedException("Windhawk 2.0 CLI family not verified. Windhawk 1.x and unreviewed versions use their own interface.");
        return version.ProductVersion??"2.0";
    }

    internal static bool ConflictsWithOpsisOwner(string id, bool companion, bool nativeTaskbar,
        bool nativeGestures, bool nativeStart, bool classicStart)
    {
        if (!KnownId(id)) return true;
        if (id == "windows-11-start-menu-styler") return companion || nativeStart || classicStart;
        if (id == "windows-11-taskbar-styler" || id.StartsWith("taskbar-", StringComparison.Ordinal))
            return companion || nativeTaskbar || nativeGestures;
        return false;
    }

    private static void RequireOpsisOwnerAvailable(string id)
    {
        if (RuntimeSessionPolicy.IsTerminating)
            throw new InvalidOperationException("OPSIS is shutting down.");
        // Only read classic Start preferences for the Start target.
        bool classic = id == "windows-11-start-menu-styler" && StartStudioPreferences.Read().MenuStyle != "Off";
        if (ConflictsWithOpsisOwner(id, AppSettings.Peek().ReplaceWindowsTaskbar,
            ShellEngine.TaskbarConfigured, TaskbarMouse.WheelVolume || TaskbarMouse.MiddleClickClose,
            ShellStartEngine.StartConfigured, classic))
            throw new InvalidOperationException("An OPSIS shell owner is configured. Restore that surface before changing the external provider.");
    }

    internal sealed record ProviderStatus(string Version,string TargetState,bool CanRead,bool CanWrite,string Detail,bool CanReviewOriginal=false);
    internal static ProviderStatus InspectTarget(string id)
    {
        if(!KnownId(id))throw new ArgumentOutOfRangeException(nameof(id));
        if(MotionDesk.Appearance.AppearanceService.IsolatedRun||RuntimeSessionPolicy.IsTerminating)
            return new("Unknown","Unavailable",false,false,"Isolated or closing session.");
        var installed=FindInstalledHost();
        if(installed==null)return new("Unknown","Unavailable",false,false,"One standard installation could not be established; use Windhawk directly.");
        string version="Unknown";
        try{version=FileVersionInfo.GetVersionInfo(installed).ProductVersion??"Unknown";}
        catch(Exception ex){return new(version,"Unavailable",false,false,ex.Message);}
        var cli=FindCli();
        if(cli==null)return new(version,"Inventory only",false,false,"No compatible CLI. Windhawk 1.7.3 is supported for passive coexistence review, not direct setting writes.");
        try
        {
            string host=Path.Combine(Path.GetDirectoryName(cli)!,"windhawk.exe");
            RequireSignedCliPair(cli,host);
            version=RequireReviewedCliFamily(host);
        }
        catch(Exception ex){return new(version,"Unavailable",false,false,ex.Message);}
        try
        {
            var inventory=OpsisModCompatibility.ScanInventory();
            var entry=inventory.Windhawk.FirstOrDefault(x=>x.Id.Equals(id,StringComparison.OrdinalIgnoreCase));
            string state=entry?.State??"Not detected";
            if(!OpsisModCompatibility.IsWindhawkUnambiguouslyEnabled(id))
                return new(version,state,false,false,"Target is absent, disabled or ambiguous; review installed provider.");
            try{OpsisModCompatibility.RequireGlobalWindhawkScope(id,hostPath:installed);}
            catch(Exception ex){return new(version,state,true,false,ex.Message);}
            if(!WindowsPlatformCapabilities.IsSupportedHost||SafeModeService.IsSafeMode||WindowsUpdateGuard.RequiresReview||WindowsUpdateGuard.RuntimeHold)
                return new(version,state,true,false,"Compatibility review or safe mode prevents writes.",true);
            try{RequireOpsisOwnerAvailable(id);}
            catch(Exception ex){return new(version,state,true,false,ex.Message,true);}
            if(OpsisModCompatibility.Scan().Any(x=>OpsisModCompatibility.BlocksNativeTheme(id,x)))
                return new(version,state,true,false,"Competing or unreviewed customization detected.",true);
            return new(version,state,true,true,"Configured enabled; CLI schema and runtime behavior are not verified until readback.",true);
        }
        catch(Exception ex){return new(version,"Unknown",false,false,ex.Message);}
    }

    private static async Task EnsureWritable(string id)
    {
        if (!KnownId(id)) throw new ArgumentOutOfRangeException(nameof(id));
        if (MotionDesk.Appearance.AppearanceService.IsolatedRun || !WindowsPlatformCapabilities.IsSupportedHost || SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold)
            throw new InvalidOperationException("Windows 11 compatibility review is required.");
        RequireOpsisOwnerAvailable(id);
        OpsisModCompatibility.RequireGlobalWindhawkScope(id,FindInstalledHost()??throw new IOException("Provider installation changed."));
        // A fresh inventory at the explicit write boundary, not a stale
        // cached UI diagnostic or a new background polling service.
        if(!await Task.Run(()=>OpsisModCompatibility.IsWindhawkUnambiguouslyEnabled(id)))
            throw new InvalidOperationException("Windhawk mod is not unambiguously configured enabled.");
        var findings = await Task.Run(OpsisModCompatibility.Scan);
        if (findings.Any(x => OpsisModCompatibility.BlocksNativeTheme(id, x)))
            throw new InvalidOperationException("A competing or unreviewed shell modification is present. Resolve it in the external provider first.");
        await Task.Run(WindowsUpdateGuard.RequireNativeWrite);
        RequireOpsisOwnerAvailable(id);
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
        return ReadScalar(data.GetProperty("value"), id);
    }

    private static string ReadScalar(JsonElement value, string id)
    {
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

    // Beta CLI reports the previous and requested value. This is post-write
    // evidence, not a compare-and-swap lock on the external provider.
    internal static void RequireWriteReceipt(string json, string id, string previous, string requested)
    {
        if (!KnownId(id) || json.Length > OutputLimit) throw new InvalidDataException("Invalid CLI write receipt.");
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        PluginCapabilityManifest.RequireUniqueFields(root);
        if (root.GetProperty("schemaVersion").GetInt32() != 1 || !root.GetProperty("success").GetBoolean())
            throw new InvalidDataException("Unsupported Windhawk write receipt. Re-read the actual setting.");
        var data = root.GetProperty("data");
        PluginCapabilityManifest.RequireUniqueFields(data);
        var changes = data.GetProperty("changes");
        if (data.GetProperty("id").GetString() != id || changes.ValueKind != JsonValueKind.Array || changes.GetArrayLength() != 1)
            throw new InvalidDataException("Unexpected Windhawk write receipt. Re-read the actual setting.");
        var change = changes[0];
        PluginCapabilityManifest.RequireUniqueFields(change);
        if (change.GetProperty("key").GetString() != KeyFor(id) ||
            ReadScalar(change.GetProperty("value"), id) != requested ||
            ReadScalar(change.GetProperty("previousValue"), id) != previous)
            throw new InvalidOperationException("Windhawk reported a different change or a concurrent edit. Re-read the actual setting; no automatic overwrite.");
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

    // Require both installed binaries to have verified Authenticode
    // signatures from the same certificate. A missing/unsigned CLI is not
    // a reason to run a downloaded or unverified replacement. Offline
    // verification does not establish revocation or a certified mod version.
    internal static void RequireSignedCliPair(string cli, string host)
    {
        const string verified = "Verified Authenticode signature (offline; revocation not checked)";
        MotionDesk.Containers.NativeMigration.RejectReparsePath(cli);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(host);
        if (AuthenticodeVerifier.VerifyOffline(cli) != verified || AuthenticodeVerifier.VerifyOffline(host) != verified)
            throw new InvalidOperationException("Windhawk executable signature could not be verified; use its own interface.");
        using var a = System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(cli);
        using var b = System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(host);
        if (!a.GetRawCertData().AsSpan().SequenceEqual(b.GetRawCertData()))
            throw new InvalidOperationException("Windhawk executable signer mismatch; use its own interface.");
    }

    private enum QueryKind { Selected, All, Defaults, Options }
    private static async Task<string> Run(string id, string? theme = null,QueryKind query=QueryKind.Selected,string? reviewedKey=null,Action? beforeLaunch=null)
    {
        if (!KnownId(id) || (theme != null && (!SafeStoredTheme(theme)||query!=QueryKind.Selected)) ||
            (reviewedKey!=null&&(query!=QueryKind.Selected||!ReviewedSettings.Any(x=>x.Id==id&&x.Key==reviewedKey)))) throw new ArgumentException("Invalid reviewed setting request.");
        if(MotionDesk.Appearance.AppearanceService.IsolatedRun||RuntimeSessionPolicy.IsTerminating)
            throw new InvalidOperationException("External provider is unavailable in this session.");
        if(!await Task.Run(()=>OpsisModCompatibility.IsWindhawkUnambiguouslyEnabled(id)))
            throw new InvalidOperationException("Target mod configuration is absent, disabled or ambiguous.");
        var cli = FindCli() ?? throw new FileNotFoundException("Compatible windhawk-cli.exe was not found in the installed Windhawk folder.");
        string host = Path.Combine(Path.GetDirectoryName(cli)!, "windhawk.exe");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(host);
        // Keep the exact two installed executable files locked against
        // replacement until process creation. No elevation or auto-install.
        using var cliLock = new FileStream(cli, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var hostLock = new FileStream(host, FileMode.Open, FileAccess.Read, FileShare.Read);
        RequireSignedCliPair(cli, host);
        RequireReviewedCliFamily(host);
        if (theme != null)
        {
            await Task.Run(WindowsUpdateGuard.RequireNativeWrite);
            RequireOpsisOwnerAvailable(id);
        }
        var info = new ProcessStartInfo(cli) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(cli)! };
        string command=theme!=null?"set":query==QueryKind.Defaults?"defaults":query==QueryKind.Options?"options":"get";
        foreach (var token in new[] { "--json", "--quiet", "mod", "settings", command, id })
            info.ArgumentList.Add(token);
        if(query==QueryKind.Selected)
        {
            var key=reviewedKey??KeyFor(id);info.ArgumentList.Add(theme==null?key:key+"="+theme);
        }
        // Check fresh ownership/inventory while holding the signed binaries.
        // The external provider can still race us; the receipt and readback
        // remain mandatory and no automatic retry is allowed.
        if (theme != null)
            await EnsureWritable(id);
        if (!string.Equals(FindCli(),cli,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Provider installation changed; read again.");
        // Bind the editor's profile and backup at the actual launch boundary.
        beforeLaunch?.Invoke();
        if(theme!=null)OpsisModCompatibility.RequireGlobalWindhawkScope(id,host);
        if(theme!=null)RequireOpsisOwnerAvailable(id);
        if(MotionDesk.Appearance.AppearanceService.IsolatedRun||RuntimeSessionPolicy.IsTerminating)
            throw new InvalidOperationException("External provider is unavailable in this session.");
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

    internal sealed record DynamicChoice(string Key,string Value,string Label);
    internal static IReadOnlyList<DynamicChoice> ParseDynamicChoices(string json,string id)
    {
        if(!KnownId(id)||json.Length>OutputLimit)throw new InvalidDataException("Invalid options response.");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=20});
        var root=doc.RootElement;PluginCapabilityManifest.RequireUniqueFields(root);
        if(root.GetProperty("schemaVersion").GetInt32()!=1||!root.GetProperty("success").GetBoolean())
            throw new InvalidDataException("Unsupported options response.");
        var data=root.GetProperty("data");PluginCapabilityManifest.RequireUniqueFields(data);
        if(data.GetProperty("id").GetString()!=id)throw new InvalidDataException("Unexpected mod identity.");
        var options=data.GetProperty("options");PluginCapabilityManifest.RequireUniqueFields(options);
        var list=new List<DynamicChoice>();
        int paths=0;
        foreach(var property in options.EnumerateObject())
        {
            // Empty option arrays also consume a path slot.
            if(++paths>512||property.Name.Length is <1 or >256||property.Name.Any(char.IsControl)||property.Value.ValueKind!=JsonValueKind.Array)
                throw new InvalidDataException("Invalid dynamic setting path.");
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var entry in property.Value.EnumerateArray())
            {
                PluginCapabilityManifest.RequireUniqueFields(entry);
                var value=entry.GetProperty("value").GetString();var label=entry.GetProperty("label").GetString();
                if(list.Count>=1024||value==null||label==null||value.Length>512||label.Length>512||
                    value.Any(char.IsControl)||label.Any(char.IsControl)||!seen.Add(value))
                    throw new InvalidDataException("Invalid or ambiguous dynamic choice.");
                list.Add(new(property.Name,value,label));
            }
        }
        return list;
    }
    internal static async Task<IReadOnlyList<DynamicChoice>> ReadDynamicChoices(string id)
    {
        if(!await Gate.WaitAsync(0))throw new InvalidOperationException("Another native shell operation is running.");
        try{return ParseDynamicChoices(await Run(id,query:QueryKind.Options),id);}
        finally{Gate.Release();}
    }

    internal sealed record SettingScalar(string Kind,string Display,string Raw);
    internal sealed record SettingReview(string Key,string Type,string Current,string Default,bool Differs,bool Editable);
    // CLI get/defaults return flat maps of scalar values. Only the known
    // target key may be edited by our existing guarded single-setting writer.
    // Unknown arrays/objects remain display-only and are never interpreted.
    internal static IReadOnlyDictionary<string,SettingScalar> ParseSettingMap(string json,string id)
    {
        if(!KnownId(id)||json.Length>OutputLimit)throw new InvalidDataException("Invalid settings response.");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=20});
        var root=doc.RootElement;PluginCapabilityManifest.RequireUniqueFields(root);
        if(root.GetProperty("schemaVersion").GetInt32()!=1||!root.GetProperty("success").GetBoolean())
            throw new InvalidDataException("Unsupported Windhawk settings response.");
        var data=root.GetProperty("data");PluginCapabilityManifest.RequireUniqueFields(data);
        if(data.GetProperty("id").GetString()!=id)throw new InvalidDataException("Unexpected mod identity.");
        var settings=data.GetProperty("settings");PluginCapabilityManifest.RequireUniqueFields(settings);
        var map=new Dictionary<string,SettingScalar>(StringComparer.Ordinal);
        foreach(var entry in settings.EnumerateObject())
        {
            if(map.Count>=512||entry.Name.Length is <1 or >256||entry.Name.Any(char.IsControl))
                throw new InvalidDataException("Settings map exceeds reviewed bounds.");
            var value=entry.Value;
            string kind=value.ValueKind switch
            {
                JsonValueKind.String=>"Text",JsonValueKind.True or JsonValueKind.False=>"Boolean",
                JsonValueKind.Number when value.TryGetInt64(out _)=>"Integer",
                JsonValueKind.Null=>"Unset",_=>"Unsupported"
            };
            string raw=value.GetRawText();
            string display=kind=="Text"?value.GetString()??"":kind=="Unsupported"?"[Unsupported value]":raw;
            display=new string(display.Take(256).Select(c=>char.IsControl(c)?' ':c).ToArray())+(display.Length>256?"…":"");
            map.Add(entry.Name,new(kind,display,raw));
        }
        return map;
    }
    internal static async Task<IReadOnlyList<SettingReview>> ReadSettingReview(string id)
    {
        if(!await Gate.WaitAsync(0))throw new InvalidOperationException("Another native shell operation is running.");
        try
        {
            var current=ParseSettingMap(await Run(id,query:QueryKind.All),id);
            var defaults=ParseSettingMap(await Run(id,query:QueryKind.Defaults),id);
            // Reject a moving configuration rather than presenting a stale comparison.
            var again=ParseSettingMap(await Run(id,query:QueryKind.All),id);
            if(current.Count!=again.Count||current.Any(p=>!again.TryGetValue(p.Key,out var value)||value.Raw!=p.Value.Raw))
                throw new IOException("Windhawk settings changed during inspection; refresh.");
            return current.Keys.Concat(defaults.Keys).Distinct(StringComparer.Ordinal).OrderBy(k=>k,StringComparer.Ordinal)
                .Select(k=>{
                    current.TryGetValue(k,out var a);defaults.TryGetValue(k,out var b);
                    // Compare decoded scalar strings rather than JSON escape spelling.
                    // Unsupported structures remain a raw diagnostic comparison.
                    bool same=a==null||b==null?a==b:
                        a.Kind==b.Kind&&(a.Kind=="Text"
                            ? JsonSerializer.Deserialize<string>(a.Raw)==JsonSerializer.Deserialize<string>(b.Raw)
                            : a.Raw==b.Raw);
                    return new SettingReview(k,a?.Kind??b?.Kind??"Unset",a?.Display??"[Unset]",b?.Display??"[Unset]",
                        !same,a!=null&&((k==KeyFor(id)&&(a.Kind=="Text"||a.Kind=="Boolean"&&KeyFor(id)=="showSettingsItem"))||
                            ReviewedSettings.Any(s=>s.Id==id&&s.Key==k&&((s.Kind=="Choice"&&a.Kind=="Text")||s.Kind==a.Kind))));
                }).ToArray();
        }
        finally{Gate.Release();}
    }

    private static async Task<string> ReadThemeCore(string id) => ParseTheme(await Run(id), id);
    public static async Task<string> ReadTheme(string id)
    {
        if (!await Gate.WaitAsync(0)) throw new InvalidOperationException("Another native shell operation is running.");
        try { return await ReadThemeCore(id); }
        finally { Gate.Release(); }
    }

    private static Dictionary<string, string> ReadBackups(string? path=null)
    {
        path ??= BackupFile;
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        FileStream input;
        try { input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read); }
        catch(FileNotFoundException){return new();}
        catch(DirectoryNotFoundException){return new();}
        using var stream=input;
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        if (stream.Length is <= 0 or > 8192) throw new InvalidDataException("Native shell theme backup oversized or empty.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Native shell theme backup changed.");
        // Do not silently restore executable-provider settings from .bak.
        ReadOnlyMemory<byte> json = bytes;
        if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf) json = json.Slice(3);
        using var doc = JsonDocument.Parse(json);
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

    internal static async Task<(string Current,string? Original,string Profile)> ReadThemeReview(string id)
    {
        if(!KnownId(id))throw new ArgumentOutOfRangeException(nameof(id));
        if(!await Gate.WaitAsync(0))throw new InvalidOperationException("Another native shell operation is running.");
        try
        {
            string path=BackupFile;
            var host=FindInstalledHost()??throw new IOException("Provider installation changed.");
            OpsisModCompatibility.RequireGlobalWindhawkScope(id,host);
            var current=await ReadThemeCore(id);
            OpsisModCompatibility.RequireGlobalWindhawkScope(id,host);
            if(!ReviewedSettingConsent.SameProfile(path,BackupFile))throw new IOException("Settings profile changed; read again.");
            ReadBackups(path).TryGetValue(id,out var original);
            if(!ReviewedSettingConsent.SameProfile(path,BackupFile))throw new IOException("Settings profile changed; read again.");
            return(current,original,path);
        }
        finally{Gate.Release();}
    }

    public static Task<string> Apply(string id, string theme) => Apply(id, theme, null);
    public static async Task<string> Apply(string id, string theme, string? expected)
    {
        var review=await ReadThemeReview(id);
        RequireObservedTheme(expected,review.Current);
        return await WriteReviewedTheme(id,theme,review.Current,review.Original,review.Profile,false);
    }

    public static Task<string> Restore(string id) => Restore(id, null);
    public static async Task<string> Restore(string id, string? expected)
    {
        var review=await ReadThemeReview(id);
        RequireObservedTheme(expected,review.Current);
        return await WriteReviewedTheme(id,null,review.Current,review.Original,review.Profile,true);
    }

    internal static async Task<string> WriteReviewedTheme(string id,string? requested,string expected,string? expectedOriginal,string expectedProfile,bool restore)
    {
        if(!KnownId(id)||(!restore&&(requested==null||!IsKnownTheme(id,requested))))throw new ArgumentOutOfRangeException(nameof(requested));
        if(!await Gate.WaitAsync(0))throw new InvalidOperationException("Another native shell operation is running.");
        try
        {
            string path=BackupFile;
            void RequireProfile()
            {
                if(!ReviewedSettingConsent.SameProfile(expectedProfile,path)||!ReviewedSettingConsent.SameProfile(path,BackupFile))
                    throw new IOException("Settings profile changed; read again.");
            }
            RequireProfile();
            await EnsureWritable(id);RequireProfile();
            var current=await ReadThemeCore(id);RequireProfile();RequireObservedTheme(expected,current);
            var before=ReadBackups(path);
            before.TryGetValue(id,out var original);
            if(!string.Equals(original,expectedOriginal,StringComparison.Ordinal))
                throw new IOException("Original theme backup changed; read again.");
            var backups=new Dictionary<string,string>(before,StringComparer.Ordinal);
            void RequireBackup(IReadOnlyDictionary<string,string> reviewed)
            {
                RequireProfile();
                if(!ReviewedSettingConsent.SameBackups(reviewed,ReadBackups(path)))
                    throw new IOException("Original theme backup changed; read again.");
            }
            if(restore)
            {
                if(original==null)throw new InvalidOperationException("No original theme backup for this mod.");
                requested=original;
            }
            if(!SafeStoredTheme(requested))throw new InvalidDataException("Invalid stored theme value.");
            if(current==requested)return current;
            if(!backups.ContainsKey(id))
            {
                backups.Add(id,current);
                MotionDesk.Containers.NativeMigration.RejectReparsePath(path+".bak");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                AtomicFile.WriteRecoveryBytes(path,JsonSerializer.SerializeToUtf8Bytes(backups),()=>RequireBackup(before));
                RequireBackup(backups);
            }
            await EnsureWritable(id);RequireProfile();
            RequireObservedTheme(current,await ReadThemeCore(id));
            RequireBackup(backups);
            string receipt=await Run(id,requested,beforeLaunch:()=>RequireBackup(backups));
            var actual=await ReadThemeCore(id);RequireBackup(backups);
            RequireWriteReceipt(receipt,id,current,requested!);
            if(actual!=requested)throw new InvalidOperationException("Theme readback differs; read again before changing any setting.");
            return actual;
        }
        finally{Gate.Release();}
    }
}
