using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;

namespace MotionDesk.Services;

public static partial class OpsisRecoveryHub
{
    private const string LegacyRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const int LegacyRegistryBackupLimit = 64 * 1024;
    private static readonly string[] LegacyStartupAliases = ["MotionDesk Studio", "Opsis - Desktop Customization"];

    // Scope deliberately restricted to redundant aliases of the live canonical
    // startup command. A missing executable, name match or foreign path alone
    // is not ownership evidence. No HKLM, subtree or shell registration writes.
    private static UpgradeRegistryAddress CanonicalStartup(string key) => new(key, "Opsis");
    private static string CanonicalStartupCommand(string exe) => "\"" + exe + "\" --background";
    private static bool IsCanonicalStartup(UpgradeRegistryValue entry, string exe) =>
        entry.Kind == RegistryValueKind.String &&
        string.Equals(JsonSerializer.Deserialize<string>(entry.Payload!), CanonicalStartupCommand(exe),
            StringComparison.OrdinalIgnoreCase);

    // Historical aliases may launch the same installed binary without arguments.
    // Accept only exact quoted executable forms; never parse or execute arbitrary
    // command lines, expand variables, resolve aliases, or admit extra arguments.
    private static bool IsOwnedLegacyStartup(UpgradeRegistryValue entry, string exe)
    {
        if (entry.Kind != RegistryValueKind.String || entry.Payload == null) return false;
        var command = JsonSerializer.Deserialize<string>(entry.Payload);
        return string.Equals(command, CanonicalStartupCommand(exe), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(command, "\"" + exe + "\"", StringComparison.OrdinalIgnoreCase);
    }

    // StartupApproved is read-only. Missing approval data is the normal default;
    // a known enabled 12-byte record is accepted, everything else fails closed.
    internal static bool LegacyCanonicalStartupAllowed(RegistryKey hive, params string[] approvalKeys)
    {
        foreach (var address in approvalKeys)
        {
            using var key = hive.OpenSubKey(address);
            if (key == null || !key.GetValueNames().Contains("Opsis", StringComparer.OrdinalIgnoreCase)) continue;
            if (key.GetValueKind("Opsis") != RegistryValueKind.Binary ||
                key.GetValue("Opsis") is not byte[] data || data.Length != 12 ||
                data[0] != 2 || data.Skip(1).Any(b => b != 0)) return false;
        }
        return true;
    }

    private static void RequireLegacyCanonicalStartupAllowed(RegistryKey hive)
    {
        if (!LegacyCanonicalStartupAllowed(hive,
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run",
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32"))
            throw new InvalidDataException("Canonical Opsis startup is disabled or its approval state is unknown.");
    }

    internal static UpgradeRegistrySnapshot PlanLegacyRegistryCleanup(RegistryKey hive, string sid, string key, string exe)
    {
        var canonical = ReadUpgradeRegistry(hive, CanonicalStartup(key));
        var selected = new List<UpgradeRegistryValue> { canonical };
        if (IsCanonicalStartup(canonical, exe))
            foreach (var alias in LegacyStartupAliases)
            {
                var value = ReadUpgradeRegistry(hive, new(key, alias));
                if (IsOwnedLegacyStartup(value, exe))
                    selected.Add(value);
            }
        return new(sid, selected.ToArray());
    }

    private static UpgradeRegistryAddress[] ValidateLegacyRegistryPlan(RegistryKey hive, string sid, string key,
        string exe, UpgradeRegistrySnapshot plan)
    {
        if (plan.UserSid != sid || plan.Values is not { Length: >= 2 and <= 3 } ||
            plan.Values.Any(v => v == null || v.Address == null) ||
            plan.Values[0].Address != CanonicalStartup(key) ||
            !IsCanonicalStartup(plan.Values[0], exe) ||
            ReadUpgradeRegistry(hive, CanonicalStartup(key)) != plan.Values[0])
            throw new InvalidDataException("Canonical startup or original user no longer matches.");
        var aliases = plan.Values.Skip(1).ToArray();
        if (aliases.Any(v => v.Address.Key != key || !LegacyStartupAliases.Contains(v.Address.Name, StringComparer.Ordinal) ||
                !IsOwnedLegacyStartup(v, exe)) ||
            aliases.Select(v => v.Address).Distinct().Count() != aliases.Length)
            throw new InvalidDataException("Unapproved legacy startup alias.");
        return aliases.Select(v => v.Address).ToArray();
    }

    private static UpgradeRegistrySnapshot LegacyAbsent(string sid, UpgradeRegistryAddress[] scope) =>
        new(sid, scope.Select(a => new UpgradeRegistryValue(a, null, null)).ToArray());

    // Caller must publish the durable, hash-bound backup before invoking this
    // internal transaction. Reuses RecoveryHub's typed compare/write/readback
    // and reverse-on-failure mechanism; the canonical value is never written.
    internal static void ApplyLegacyRegistryCleanup(RegistryKey hive, string sid, string key, string exe,
        UpgradeRegistrySnapshot plan, Action? checkApproval = null)
    {
        var scope = ValidateLegacyRegistryPlan(hive, sid, key, exe, plan);
        var original = new UpgradeRegistrySnapshot(sid, plan.Values.Skip(1).ToArray());
        if (!CaptureUpgradeRegistry(hive, sid, scope).Values.SequenceEqual(original.Values))
            throw new InvalidDataException("Legacy registry changed after preview.");
        RollbackUpgradeRegistryCore(hive, sid, LegacyAbsent(sid, scope), original, scope,
            validateOnly: false, additionalGuard: () =>
            {
                checkApproval?.Invoke();
                _ = ValidateLegacyRegistryPlan(hive, sid, key, exe, plan);
            });
    }

    internal static void RestoreLegacyRegistryCleanup(RegistryKey hive, string sid, string key, string exe,
        UpgradeRegistrySnapshot plan)
    {
        var scope = ValidateLegacyRegistryPlan(hive, sid, key, exe, plan);
        var original = new UpgradeRegistrySnapshot(sid, plan.Values.Skip(1).ToArray());
        RollbackUpgradeRegistryCore(hive, sid, original, LegacyAbsent(sid, scope), scope,
            validateOnly: false, additionalGuard: () => ValidateLegacyRegistryPlan(hive, sid, key, exe, plan));
    }

    private static string LegacyRegistryBackupRoot => Path.Combine(Root, "LegacyRegistry");
    private static string LegacyCleanupIdentity()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPSIS_APPDATA")))
            throw new InvalidOperationException("Normal original-user profile required.");
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("Run without elevation as the original desktop user.");
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Executable identity unavailable.");
        if (!Path.GetFileName(exe).Equals("Opsis.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Run the installed Opsis executable.");
        RejectUpgradeLinks(exe);
        return exe;
    }

    private static string LegacyRegistryDigest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static void RequireLegacyDigest(byte[] bytes, string digest)
    {
        if (digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit) ||
            !string.Equals(LegacyRegistryDigest(bytes), digest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Legacy registry preview/backup digest mismatch.");
    }

    public sealed record LegacyRegistryPreview(string[] Names, string? ApprovalDigest);

    public static LegacyRegistryPreview InspectLegacyRegistryCleanup()
    {
        lock (Sync)
        {
            var exe = LegacyCleanupIdentity();
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            RequireLegacyCanonicalStartupAllowed(hive);
            var plan = PlanLegacyRegistryCleanup(hive, CurrentUserSid(), LegacyRunKey, exe);
            if (plan.Values.Length == 1) return new([], null);
            return new(plan.Values.Skip(1).Select(v => v.Address.Name).ToArray(),
                LegacyRegistryDigest(JsonSerializer.SerializeToUtf8Bytes(plan)));
        }
    }

    public static void PreviewLegacyRegistryCleanup()
    {
        var preview = InspectLegacyRegistryCleanup();
        if (preview.ApprovalDigest == null) { Console.WriteLine("No provably redundant startup aliases. No changes."); return; }
        foreach (var name in preview.Names) Console.WriteLine("Redundant HKCU Run value: " + name);
        Console.WriteLine("Preview only. Canonical Opsis startup remains unchanged.");
        Console.WriteLine("Approval SHA256: " + preview.ApprovalDigest);
    }

    public static void CommitLegacyRegistryCleanup(string approvalDigest, Action<string, string>? backupReady = null)
    {
        lock (Sync)
        {
            var exe = LegacyCleanupIdentity();
            var sid = CurrentUserSid();
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            RequireLegacyCanonicalStartupAllowed(hive);
            var plan = PlanLegacyRegistryCleanup(hive, sid, LegacyRunKey, exe);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(plan);
            RequireLegacyDigest(bytes, approvalDigest);
            _ = ValidateLegacyRegistryPlan(hive, sid, LegacyRunKey, exe, plan);
            if (bytes.Length > LegacyRegistryBackupLimit) throw new InvalidDataException("Backup exceeds limit.");
            var root = LegacyRegistryBackupRoot;
            RejectUpgradeLinks(root);
            Directory.CreateDirectory(root);
            RejectUpgradeLinks(root);
            string id = Guid.NewGuid().ToString("N");
            string backup = Path.Combine(root, id + ".json");
            string pending = backup + ".pending";
            using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(pending, backup);
            Console.WriteLine("Recovery backup ID: " + id);
            Console.WriteLine("Recovery SHA256: " + LegacyRegistryDigest(bytes));
            Console.Out.Flush();
            backupReady?.Invoke(id, LegacyRegistryDigest(bytes));
            RequireLegacyCanonicalStartupAllowed(hive);
            ApplyLegacyRegistryCleanup(hive, sid, LegacyRunKey, exe, plan, () => RequireLegacyCanonicalStartupAllowed(hive));
            Console.WriteLine("Redundant startup aliases removed. Canonical startup preserved.");
        }
    }

    public static void RollbackLegacyRegistryCleanup(string backupId, string digest)
    {
        lock (Sync)
        {
            var exe = LegacyCleanupIdentity();
            if (!Guid.TryParseExact(backupId, "N", out _)) throw new InvalidDataException("Invalid backup ID.");
            var path = Path.Combine(LegacyRegistryBackupRoot, backupId + ".json");
            RejectUpgradeLinks(path);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length is <= 0 or > LegacyRegistryBackupLimit)
                throw new InvalidDataException("Invalid backup size.");
            var bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            RequireLegacyDigest(bytes, digest);
            using var doc = JsonDocument.Parse(bytes);
            PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
            var plan = doc.RootElement.Deserialize<UpgradeRegistrySnapshot>() ??
                throw new InvalidDataException("Invalid backup.");
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            RestoreLegacyRegistryCleanup(hive, CurrentUserSid(), LegacyRunKey, exe, plan);
            Console.WriteLine("Scoped aliases restored; no unrelated registry values changed.");
        }
    }
}
