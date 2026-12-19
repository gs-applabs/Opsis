using System.Globalization;
using System.Text.Json;

namespace MotionDesk.Services;

public static partial class NativeShellThemeBridge
{
    internal sealed record ReviewedSetting(string Id,string Key,string Label,string Kind,string[] Choices,int Min=0,int Max=0);
    // Reviewed scalar subset of the upstream mod setting annotations. These
    // are intentionally conservative UI bounds, not claimed provider limits.
    internal static readonly ReviewedSetting[] ReviewedSettings=
    {
        new("confirm-closing-multiple-explorer-tabs","tabCountThreshold","Confirm close from N tabs","Integer",Array.Empty<string>(),2,100),
        new("taskbar-volume-control","scrollArea","Scroll region","Choice",new[]{"taskbar","notification_area","taskbarWithoutNotificationArea","none"}),
        new("taskbar-volume-control","middleClickToMute","Middle click mutes volume","Boolean",new[]{"true","false"}),
        new("taskbar-volume-control","ctrlScrollVolumeChange","Require Ctrl for volume scrolling","Boolean",new[]{"true","false"}),
        new("taskbar-volume-control","noAutomaticMuteToggle","Keep mute state","Boolean",new[]{"true","false"}),
        new("taskbar-volume-control","volumeChangeStep","Volume step (even percent)","Integer",Array.Empty<string>(),2,20),
        // Upstream tray 1.3.2 and command-bar 1.3.0 source annotations reviewed.
        // Narrow presentation-only controls; no arbitrary commands, hotkeys,
        // hiding privacy indicators, scripts, or provider-defined arrays.
        new("taskbar-tray-system-icon-tweaks","grayscaleBatteryIcon","Grayscale battery icon","Boolean",new[]{"true","false"}),
        new("taskbar-tray-system-icon-tweaks","showDesktopButtonWidth","Show desktop size (visible)","Integer",Array.Empty<string>(),8,40),
        new("explorer-command-bar","settingsItemOrder","Settings item position (-1 = last)","Integer",Array.Empty<string>(),-1,20),
        new("explorer-command-bar","placeOnSecondaryBar","Custom commands on secondary bar","Boolean",new[]{"true","false"}),
        new("explorer-command-bar","disabledInsteadOfHidden","Show inactive commands disabled","Boolean",new[]{"true","false"}),
        new("explorer-command-bar","showMenuChevrons","Show dropdown chevrons","Boolean",new[]{"true","false"}),
        new("explorer-command-bar","menuHoverDelay","Menu hover delay (ms; if enabled in provider)","Integer",Array.Empty<string>(),200,1500)
    };
    private static string TypedBackupFile=>Path.Combine(AppPaths.AppDataFolder,"native-shell-typed-backups.json");
    private static string BackupKey(ReviewedSetting spec)=>spec.Id+"/"+spec.Key;
    private static ReviewedSetting RequireSpec(string id,string key)=>ReviewedSettings.SingleOrDefault(x=>x.Id==id&&x.Key==key)
        ??throw new ArgumentOutOfRangeException(nameof(key));
    private static string TypedScalar(ReviewedSetting spec,JsonElement value)
    {
        if(spec.Kind=="Integer"&&value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out int n))
            return n.ToString(CultureInfo.InvariantCulture);
        if(spec.Kind=="Boolean"&&value.ValueKind is JsonValueKind.True or JsonValueKind.False)return value.GetBoolean()?"true":"false";
        if(spec.Kind=="Choice"&&value.ValueKind==JsonValueKind.String&&SafeStoredTheme(value.GetString()))return value.GetString()!;
        throw new InvalidDataException("Installed setting type differs from reviewed schema.");
    }
    private static bool ValidTypedValue(ReviewedSetting spec,string value,bool restoring)
    {
        if(!SafeStoredTheme(value))return false;
        if(spec.Kind=="Integer")
            return int.TryParse(value,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int n)&&
                value==n.ToString(CultureInfo.InvariantCulture)&&(restoring||n>=spec.Min&&n<=spec.Max&&
                (spec.Key!="volumeChangeStep"||n%2==0));
        if(spec.Kind=="Boolean")return value is "true" or "false";
        return spec.Kind=="Choice"&&(restoring||spec.Choices.Contains(value,StringComparer.Ordinal));
    }
    // The form and the writer share exactly the same reviewed constraints.
    // Unknown current values remain observable and restorable, but cannot be
    // silently substituted by a default control value.
    internal static bool IsReviewedReplacement(string id,string key,string value)
        =>ValidTypedValue(RequireSpec(id,key),value,false);

    private static JsonElement ReadTypedData(JsonDocument doc,string id)
    {
        var root=doc.RootElement;PluginCapabilityManifest.RequireUniqueFields(root);
        if(root.GetProperty("schemaVersion").GetInt32()!=1||!root.GetProperty("success").GetBoolean())
            throw new InvalidDataException("Unsupported typed setting response.");
        var data=root.GetProperty("data");PluginCapabilityManifest.RequireUniqueFields(data);
        if(data.GetProperty("id").GetString()!=id)throw new InvalidDataException("Unexpected mod identity.");
        return data;
    }
    private static async Task<string> ReadTypedCore(ReviewedSetting spec)
    {
        using var doc=JsonDocument.Parse(await Run(spec.Id,reviewedKey:spec.Key));
        var data=ReadTypedData(doc,spec.Id);
        if(data.GetProperty("key").GetString()!=spec.Key)throw new InvalidDataException("Unexpected setting key.");
        return TypedScalar(spec,data.GetProperty("value"));
    }
    private static Dictionary<string,string> ReadTypedBackups(string? path=null)
    {
        path??=TypedBackupFile;
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        FileStream stream;
        try{stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);}
        catch(FileNotFoundException){return new();}
        catch(DirectoryNotFoundException){return new();}
        using var input=stream;
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        if(input.Length is <=0 or >8192)throw new InvalidDataException("Invalid typed backup size.");
        var bytes=new byte[(int)input.Length];
        input.ReadExactly(bytes);
        if(input.ReadByte()!=-1)throw new InvalidDataException("Typed backup changed during read.");
        ReadOnlyMemory<byte> json=bytes;
        if(bytes.Length>=3&&bytes[0]==0xef&&bytes[1]==0xbb&&bytes[2]==0xbf)json=json.Slice(3);
        using var doc=JsonDocument.Parse(json);PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        var map=doc.RootElement.Deserialize<Dictionary<string,string>>()??throw new InvalidDataException("Invalid typed backup.");
        foreach(var p in map)
        {
            var spec=ReviewedSettings.SingleOrDefault(s=>BackupKey(s)==p.Key);
            if(spec==null||!ValidTypedValue(spec,p.Value,true))throw new InvalidDataException("Invalid typed backup entry.");
        }
        return map;
    }
    internal static async Task<(string Current,string? Original,string Profile)> ReadReviewedSetting(string id,string key)
    {
        var spec=RequireSpec(id,key);
        if(!await Gate.WaitAsync(0))throw new InvalidOperationException("Another native shell operation is running.");
        try
        {
            string path=TypedBackupFile;
            var host=FindInstalledHost()??throw new IOException("Provider installation changed.");
            OpsisModCompatibility.RequireGlobalWindhawkScope(id,host);
            var current=await ReadTypedCore(spec);
            OpsisModCompatibility.RequireGlobalWindhawkScope(id,host);
            if(!ReviewedSettingConsent.SameProfile(path,TypedBackupFile))throw new IOException("Settings profile changed; read again.");
            ReadTypedBackups(path).TryGetValue(BackupKey(spec),out var original);
            if(!ReviewedSettingConsent.SameProfile(path,TypedBackupFile))throw new IOException("Settings profile changed; read again.");
            return(current,original,path);
        }
        finally{Gate.Release();}
    }
    internal static async Task<string> WriteReviewedSetting(string id,string key,string expected,string? requested,bool restore,string? expectedOriginal,string? expectedProfile)
    {
        var spec=RequireSpec(id,key);
        if(!await Gate.WaitAsync(0))throw new InvalidOperationException("Another native shell operation is running.");
        try
        {
            string path=TypedBackupFile;
            void RequireProfile(){if(!ReviewedSettingConsent.SameProfile(expectedProfile,path)||!ReviewedSettingConsent.SameProfile(path,TypedBackupFile))throw new IOException("Settings profile changed; read again.");}
            RequireProfile();
            await EnsureWritable(id);RequireProfile();
            var current=await ReadTypedCore(spec);RequireProfile();RequireObservedTheme(expected,current);
            var before=ReadTypedBackups(path);
            var backup=new Dictionary<string,string>(before,StringComparer.Ordinal);string backupKey=BackupKey(spec);
            before.TryGetValue(backupKey,out var original);
            if(!string.Equals(original,expectedOriginal,StringComparison.Ordinal))
                throw new IOException("Original typed setting backup changed; read again.");
            void RequireBackup(IReadOnlyDictionary<string,string> reviewed)
            {
                RequireProfile();
                if(!ReviewedSettingConsent.SameBackups(reviewed,ReadTypedBackups(path)))
                    throw new IOException("Original settings backup changed; read again.");
            }
            if(restore)
            {
                if(!backup.TryGetValue(backupKey,out requested))throw new InvalidOperationException("No original setting backup.");
                if(!ReviewedSettingConsent.RestoreMatches(expectedOriginal,requested))
                    throw new IOException("Original setting differs from reviewed restore value; read again.");
            }
            if(requested==null||!ValidTypedValue(spec,requested,restore))throw new ArgumentException("Value outside reviewed setting bounds.");
            if(current==requested)return current;
            if(!backup.ContainsKey(backupKey))
            {
                backup.Add(backupKey,current);
                MotionDesk.Containers.NativeMigration.RejectReparsePath(path+".bak");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                AtomicFile.WriteRecoveryBytes(path,JsonSerializer.SerializeToUtf8Bytes(backup),()=>RequireBackup(before));
                RequireBackup(backup);
            }
            await EnsureWritable(id);RequireObservedTheme(current,await ReadTypedCore(spec));
            RequireBackup(backup);
            string receipt=await Run(id,requested,reviewedKey:key,beforeLaunch:()=>RequireBackup(backup));
            var actual=await ReadTypedCore(spec);RequireBackup(backup);
            using var doc=JsonDocument.Parse(receipt);var data=ReadTypedData(doc,id);var changes=data.GetProperty("changes");
            if(changes.ValueKind!=JsonValueKind.Array||changes.GetArrayLength()!=1)throw new InvalidDataException("Unexpected write receipt.");
            var change=changes[0];PluginCapabilityManifest.RequireUniqueFields(change);
            if(change.GetProperty("key").GetString()!=key||TypedScalar(spec,change.GetProperty("previousValue"))!=current||
                TypedScalar(spec,change.GetProperty("value"))!=requested||actual!=requested)
                throw new IOException("Setting readback or receipt differs. Re-read before any further changes.");
            return actual;
        }
        finally{Gate.Release();}
    }
}
