namespace MotionDesk.UI;

// Shipping Explorer ordering, with OPSIS-only tabs retained as an explicit
// extension on releases that did not have tabs. This is not a native Ribbon.
internal static class EraExplorerLayout
{
    internal sealed record Profile(bool NavigationAtAddress,bool UpAtAddress,bool SearchAtAddress,string[] Rows);
    internal static Profile For(string era)=>era switch
    {
        "XP"=>new(false,false,false,new[]{"commands","address","search","tabs"}),
        "Vista" or "7"=>new(true,false,true,new[]{"address","commands","tabs"}),
        "8" or "10"=>new(true,true,true,new[]{"commands","address","tabs"}),
        // Windows 11 23H2 layout: tabs, address/search, command bar.
        "11"=>new(true,true,true,new[]{"tabs","address","commands"}),
        "Opsis"=>new(true,true,true,new[]{"address","commands","tabs"}),
        _=>new(false,false,false,new[]{"commands","address","search","tabs"})
    };
}
