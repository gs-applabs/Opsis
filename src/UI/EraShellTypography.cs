using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MotionDesk.UI;

/// <summary>Uses installed host fonts only; no global font changes or redistribution.</summary>
internal static class EraShellTypography
{
    private static readonly object Gate=new();
    private static readonly Dictionary<string,string> Families=new(StringComparer.Ordinal);
    // Shared for the process lifetime; controls must not dispose these fonts.
    private static readonly Dictionary<string,Font> BodyFonts=new(StringComparer.Ordinal);
    internal static string PreferredFamily(string era)=>era switch
    {
        "XP"=>"Tahoma",
        "11"=>"Segoe UI Variable Text",
        _=>"Segoe UI"
    };
    internal static float BodyPoints(string era)=>era=="XP"?8f:9f;
    private static string ResolveFamily(string era)
    {
        lock(Gate)
        {
            if(Families.TryGetValue(era,out var family))return family;
            var choices=era=="11"?new[]{"Segoe UI Variable Text","Segoe UI Variable","Segoe UI","Tahoma"}:
                era=="XP"?new[]{"Tahoma","Segoe UI"}:new[]{"Segoe UI","Tahoma"};
            foreach(string choice in choices)
            {
                try
                {
                    using var probe=new Font(choice,9f);
                    if(string.Equals(probe.Name,choice,StringComparison.OrdinalIgnoreCase))
                        return Families[era]=probe.Name;
                }
                catch(ArgumentException) { }
            }
            return Families[era]=SystemFonts.MessageBoxFont.Name;
        }
    }
    // Caller owns the returned font.
    internal static Font Create(string era,float size,FontStyle style=FontStyle.Regular,GraphicsUnit unit=GraphicsUnit.Point)
    {
        string family=SystemInformation.HighContrast?SystemFonts.MessageBoxFont.Name:ResolveFamily(era);
        try { return new Font(family,size,style,unit); }
        catch(ArgumentException) { return new Font(SystemFonts.MessageBoxFont.FontFamily,size,FontStyle.Regular,unit); }
    }
    internal static Font Body(string era)
    {
        if(SystemInformation.HighContrast)return SystemFonts.MessageBoxFont;
        if(era is not ("XP" or "Vista" or "7" or "8" or "10" or "11"))return UiTheme.FontBody;
        lock(Gate)
        {
            if(!BodyFonts.TryGetValue(era,out var font))
                BodyFonts[era]=font=Create(era,BodyPoints(era));
            return font;
        }
    }
}
