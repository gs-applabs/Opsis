namespace MotionDesk.Services;
internal static class ReviewedSettingConsent
{
    internal static bool SameBackups(IReadOnlyDictionary<string,string> expected,IReadOnlyDictionary<string,string> current)=>
        expected.Count==current.Count&&expected.All(x=>current.TryGetValue(x.Key,out var value)&&string.Equals(x.Value,value,StringComparison.Ordinal));
    internal static bool SameProfile(string? reviewed,string? actual)=>
        !string.IsNullOrEmpty(reviewed)&&string.Equals(reviewed,actual,StringComparison.Ordinal);
    internal static bool RestoreMatches(string? reviewed,string? actual)=>
        reviewed!=null&&actual!=null&&string.Equals(reviewed,actual,StringComparison.Ordinal);
}
internal static class ShellTransitionAdmission
{
    internal static bool AllowsActive(string activePath,int activeThread,string currentPath,int currentThread)=>
        activeThread!=0&&activeThread==currentThread&&string.Equals(activePath,currentPath,StringComparison.Ordinal);
    internal static bool CanSelect(bool native,bool journalClear,bool active)=>!active&&(native||journalClear);
    internal static string? Next(string phase)=>phase switch
    {
        "Preparing"=>"ApplyingFiles",
        "ApplyingFiles"=>"FilesCommitted",
        "FilesCommitted"=>"ActivatingOwner",
        "ActivatingOwner"=>"Completed",
        _=>null
    };
}
internal static class ExplorerBatchBudget
{
    internal const int MaximumEntries=10000;
    internal const long MaximumBytes=20L*1024*1024*1024;
    internal static bool Fits(long existingEntries,long existingBytes,long addedEntries,long addedBytes)=>
        existingEntries>=0&&existingBytes>=0&&addedEntries>=0&&addedBytes>=0&&
        existingEntries<=MaximumEntries&&existingBytes<=MaximumBytes&&
        addedEntries<=MaximumEntries-existingEntries&&addedBytes<=MaximumBytes-existingBytes;
}
