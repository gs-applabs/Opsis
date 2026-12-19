using System.Drawing;

namespace MotionDesk.UI;

// Shipping 11 colored user-folder family, as opposed to retail 10's
// upright yellow folders. Values are authored approximations.
internal static class EraFolderColor
{
    internal sealed record Palette(Color Back,Color Top,Color Face);
    private static Color C(int rgb)=>Color.FromArgb((rgb>>16)&255,(rgb>>8)&255,rgb&255);
    internal static Palette For(string role)=>role switch
    {
        "documents"=>new(C(0x6482A9),C(0xA9C6EA),C(0x759AC7)),
        "pictures"=>new(C(0x2479A8),C(0x77C9EC),C(0x459BCB)),
        "music"=>new(C(0xA64236),C(0xF5AE92),C(0xD96B53)),
        "downloads"=>new(C(0x347D63),C(0x93D9AB),C(0x4FA77B)),
        _=>new(C(0xD88F20),C(0xFFDE87),C(0xFAC650))
    };
}
