using System;
using System.Drawing;
using System.Globalization;

namespace MotionDesk.UI;

/// <summary>Original approximations of retail default taskbar palettes.
/// Shared by the actual companion bar and profile preview; no native hooks.</summary>
internal static class EraTaskbarArt
{
    internal sealed record Palette(Color Bar,Color Button,Color Active,Color Hover,Color Ink,Color Edge,bool Raised);
    private static Color C(int rgb)=>Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255);
    internal static Palette? For(string era)=>era switch
    {
        "XP"=>new(C(0x245EDB),C(0x3C81E5),C(0x1944A3),C(0x5395F4),Color.White,C(0x1644AD),true),
        "Vista"=>new(C(0x25363C),C(0x41565D),C(0x527581),C(0x68858C),Color.White,C(0x7695A1),true),
        "7"=>new(C(0x436980),C(0x577C94),C(0x759EB7),C(0x6E98B0),Color.White,C(0xA6C6DA),true),
        "8"=>new(C(0x185D78),C(0x236D88),C(0x368BAA),C(0x448CA4),Color.White,C(0x9CC8D8),false),
        "10"=>new(C(0x202020),C(0x282828),C(0x454545),C(0x3B3B3B),Color.White,C(0x69B6E9),false),
        "11"=>new(C(0xE4ECF5),C(0xE4ECF5),C(0xC9DDED),C(0xD5E3F0),C(0x202020),C(0x0067C0),false),
        _=>null
    };
    internal static string TrayGlyph(string era)=>era is "XP" or "Vista"?"‹":"⌃";
    internal static string ClockText(string era,DateTime time,bool vertical)
    {
        if(vertical||era is "XP" or "Vista")return time.ToString("t",CultureInfo.CurrentCulture);
        if(For(era)!=null)return time.ToString("t",CultureInfo.CurrentCulture)+"\n"+time.ToString("d",CultureInfo.CurrentCulture);
        return time.ToString("ddd  HH:mm",CultureInfo.CurrentCulture);
    }
}
