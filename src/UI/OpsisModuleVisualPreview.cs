using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

// Deterministic, non-interactive diagrams, never a live Windows screenshot.
// The taskbar uses its production geometry and Start uses its production artwork.
public static class OpsisModuleVisualPreview
{
    public static string Kind(string id) => id switch
    {
        "start.launcher" or "start.native-preferences" or "start.shell-replacement" => "start",
        "taskbar.native" or "taskbar.opsis-replacement" or "taskbar.designer" or "taskbar.animation" => "taskbar",
        "explorer.native" or "explorer.advanced" => "explorer",
        "explorer.context-menu" => "context",
        "windows.hot-corners" => "corners",
        "windows.window-rules" or "desktop.snap-layouts" => "zones",
        "desktop.window-switcher" => "switcher",
        "desktop.spaces" or "desktop.multi-monitor" => "monitors",
        "desktop.command-palette" => "palette",
        "desktop.lock-screen" or "screensaver.native" or "screensaver.creator" or "screensaver.preview" => "clock",
        "cursor.trails" or "cursor.effects" => "cursor",
        "theme.appearance-presets" or "theme.dynamic-accent" or "theme.pack-export" => "theme",
        "theme.icon-atlas" => "icons",
        "theme.gallery-marketplace" or "plugin.gallery" => "gallery",
        "wallpaper.weather" or "wallpaper.scene-composer" or "wallpaper.scene-rules" or "wallpaper.scene-3d" => "weather",
        "wallpaper.performance" or "wallpaper.gpu-manager" or "system.diagnostics" => "metrics",
        "widgets.opsis" or "widgets.rainmeter-bridge" or "widgets.rainmeter-ini-import" or "widgets.designer" or "widgets.layout-studio" or "widgets.data-sources" => "widget",
        "automation.studio" or "automation.profile-scheduler" => "schedule",
        "safety.compat-guard" or "safety.recovery-hub" or "plugin.sdk" or "control.opsis-center" => "workflow",
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    // A read-only view of the existing Start owner, with no executable lookup
    // and no launch or modification of the saved shortcut order.
    internal static void DrawStartSnapshot(Graphics g, Rectangle area, StartStudioPreferences.Data? launcher,
        System.Collections.Generic.IReadOnlyDictionary<string,int?>? native, bool greek)
    {
        if(area.Width<60||area.Height<40)return;
        var state=g.Save();
        try
        {
            g.SetClip(area,CombineMode.Intersect);
            g.TranslateTransform(area.X,area.Y);
            g.ScaleTransform(area.Width/600f,area.Height/200f);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            bool hc=SystemInformation.HighContrast;
            Color bg=hc?SystemColors.Window:UiTheme.PageBackground;
            Color fg=hc?SystemColors.WindowText:UiTheme.TextPrimary;
            Color accent=hc?SystemColors.WindowText:UiTheme.AccentCyan;
            using var back=new SolidBrush(bg);using var ink=new SolidBrush(fg);
            using var surface=new SolidBrush(hc?SystemColors.Window:UiTheme.Surface);
            using var edge=new Pen(accent);
            using var font=new Font("Segoe UI",13,GraphicsUnit.Pixel);
            using var title=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel);
            using var fmt=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap};
            string T(string en,string el)=>greek?el:en;
            void Text(string value,int x,int y,int w,bool bold=false)=>
                g.DrawString(value,bold?title:font,ink,new RectangleF(x,y,w,22),fmt);
            g.FillRectangle(back,0,0,600,200);
            if(launcher!=null)
            {
                g.FillRectangle(surface,8,8,360,182);g.DrawRectangle(edge,8,8,360,182);
                Text(T("Saved pins","Αποθηκευμένα pins")+" · "+launcher.PinnedShortcuts.Count,18,14,340,true);
                var pins=launcher.PinnedShortcuts.Take(6).ToArray();
                if(pins.Length==0)Text(T("No pinned shortcuts","Δεν υπάρχουν καρφιτσωμένες συντομεύσεις"),18,58,340);
                for(int n=0;n<pins.Length;n++)
                {
                    string name=System.IO.Path.GetFileNameWithoutExtension(pins[n]);
                    int x=launcher.DisplayStyle=="Tiles"?18+(n%2)*172:18;
                    int y=launcher.DisplayStyle=="Tiles"?42+(n/2)*45:42+n*23;
                    int w=launcher.DisplayStyle=="Tiles"?162:340;
                    g.DrawRectangle(edge,x,y,w,launcher.DisplayStyle=="Tiles"?36:20);
                    Text((n+1)+". "+name,x+5,y+2,w-10);
                }
                OpsisStartButtonArt.Draw(g,new Rectangle(389,14,48,48),launcher.StartButtonStyle);
                Text(launcher.StartButtonStyle,445,29,148);
                Text(T("View: ","Προβολή: ")+launcher.DisplayStyle,383,80,209);
                Text(T("Menu: ","Μενού: ")+launcher.CompanionMenuStyle,383,104,209);
                Text(T("Grouping: ","Ομαδοποίηση: ")+(launcher.GroupByFolder?T("On","Ναι"):T("Off","Όχι")),383,128,209);
                Text(T("Power actions: ","Ενέργειες: ")+launcher.PowerActions.Length,383,152,209);
                if(launcher.PinnedShortcuts.Count>6)Text(T("First 6 shown","Εμφάνιση πρώτων 6"),383,175,209);
            }
            else if(native!=null)
            {
                Text(T("Current-user Windows preferences","Ρυθμίσεις Windows τρέχοντος χρήστη"),12,9,575,true);
                string Value(string key)
                {
                    if(!native.TryGetValue(key,out var v)||v==null)return T("Not set","Δεν έχει οριστεί");
                    if(key=="Start_Layout")return v switch{0=>T("Default","Προεπιλογή"),1=>T("More pins","Περισσότερα pins"),2=>T("More recommendations","Περισσότερες προτάσεις"),_=>T("Unknown","Άγνωστο")};
                    return v==1?T("On","Ναι"):T("Off","Όχι");
                }
                var rows=new[]{("Start_Layout",T("Layout","Διάταξη")),("ShowAllPinsList",T("Show all pins","Όλα τα pins")),
                    ("Start_IrisRecommendations",T("Recommendations","Προτάσεις")),("ShowRecentList",T("Recently installed","Πρόσφατες εφαρμογές")),
                    ("Start_TrackDocs",T("Recent files","Πρόσφατα αρχεία"))};
                for(int n=0;n<rows.Length;n++)
                {
                    int y=39+n*26;g.FillRectangle(surface,10,y,580,24);
                    Text(rows[n].Item2,18,y+3,270);Text(Value(rows[n].Item1),300,y+3,280);
                }
                Text(T("Windows build or policy can override these preferences.","Η έκδοση ή πολιτική Windows μπορεί να παρακάμψει τις ρυθμίσεις."),12,175,575);
            }
        }
        finally{g.Restore(state);}
    }

    public static void Draw(Graphics g, Rectangle area, string id, bool greek, string style = "Spectrum Original",
        OpsisTaskbarDesigner.Profile? profile = null)
    {
        if (area.Width < 30 || area.Height < 30) return;
        string kind = Kind(id);
        var saved = g.Save();
        try
        {
            g.SetClip(area, CombineMode.Intersect);
            g.TranslateTransform(area.X, area.Y);
            g.ScaleTransform(area.Width / 600f, area.Height / 200f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = SystemInformation.HighContrast ? SystemColors.Window : UiTheme.PageBackground;
            Color fg = SystemInformation.HighContrast ? SystemColors.WindowText : UiTheme.TextPrimary;
            Color surface = SystemInformation.HighContrast ? SystemColors.Window : UiTheme.Surface;
            Color accent = SystemInformation.HighContrast ? SystemColors.Highlight : UiTheme.AccentCyan;
            using var back = new SolidBrush(bg);
            using var face = new SolidBrush(surface);
            using var ink = new SolidBrush(fg);
            using var emphasis = new SolidBrush(accent);
            using var border = new Pen(fg, 1);
            using var line = new Pen(accent, 2);
            using var font = new Font("Segoe UI", 13, GraphicsUnit.Pixel);
            using var title = new Font("Segoe UI", 16, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            string T(string en, string el) => greek ? el : en;
            void Text(string s, float x, float y, float width = 200, bool bold = false) =>
                g.DrawString(s, bold ? title : font, ink, new RectangleF(x,y,width,23),sf);
            void Box(float x,float y,float w,float h,bool active=false)
            { g.FillRectangle(face,x,y,w,h);g.DrawRectangle(active?line:border,x,y,w,h); }
            void Bar(float x,float y,float width) => g.FillRectangle(emphasis,x,y,width,7);
            void Window(float x,float y,float w,float h,string caption)
            { Box(x,y,w,h); Text(caption,x+7,y+3,w-14);g.DrawLine(border,x,y+25,x+w,y+25); }
            void Arrow(float x,float y,float end)
            { g.DrawLine(line,x,y,end,y);g.DrawLine(line,end-7,y-5,end,y);g.DrawLine(line,end-7,y+5,end,y); }
            g.FillRectangle(back,0,0,600,200);
            switch(kind)
            {
                case "start":
                    Window(18,9,260,164,T("Start","Έναρξη")); Box(30,40,232,25);Text(T("Search applications","Αναζήτηση εφαρμογών"),36,44,220);
                    for(int i=0;i<6;i++) { Box(32+(i%3)*78,75+(i/3)*40,68,31,i==0); Bar(40+(i%3)*78,85+(i/3)*40,42); }
                    OpsisStartButtonArt.Draw(g,new Rectangle(24,166,32,32),style);
                    Text(id=="start.native-preferences"?T("Windows preferences","Ρυθμίσεις Windows"):T("Opsis launcher","Έναρξη Opsis"),306,45,282,true);
                    Text(T("Pins · folders · power","Pins · φάκελοι · τροφοδοσία"),306,82,282);
                    Text(T("Native fallback available","Διαθέσιμη εγγενής επιστροφή"),306,112,282); break;
                case "taskbar":
                    var p=profile??OpsisTaskbarDesigner.CreatePreset("Floating Glass");
                    var model=new Rectangle(0,0,1920,1080);
                    var bounds=OpsisTaskbarDesigner.CalculateBounds(p,model,new Rectangle(0,0,1920,1032),new Rectangle(0,1032,1920,48),5);
                    Box(15,9,350,181);
                    var fit=new Rectangle(15+bounds.X*350/1920,9+bounds.Y*181/1080,Math.Max(3,bounds.Width*350/1920),Math.Max(3,bounds.Height*181/1080));
                    g.FillRectangle(emphasis,fit);
                    Text(p.Edge+" · "+p.Style,385,22,207,true);
                    Text(p.Floating?T("Floating","Πλωτή"):T("Fixed edge","Σταθερή πλευρά"),385,52,207);
                    Text(p.Segmented?T("Segmented","Τμηματική"):T("Continuous","Συνεχής"),385,78,207);
                    OpsisStartButtonArt.Draw(g,new Rectangle(385,108,58,58),style);
                    if(id=="taskbar.animation") {Box(465,115,98,36,true);Text(T("Active app","Ενεργή εφαρμογή"),470,124,91);}
                    break;
                case "explorer": case "context":
                    Window(16,12,365,176,"Explorer");Box(24,42,110,139);Text(T("Folders","Φάκελοι"),32,48,96);Text("Documents",32,76,96);Text("Downloads",32,101,96);
                    Box(142,43,229,26,true);Text(T("View · Sort · Tabs","Προβολή · Ταξινόμηση · Tabs"),148,47,218);
                    for(int i=0;i<3;i++){Bar(153,81+i*29,12);Text(new[]{"report.pdf","settings.ini","Photos"}[i],174,74+i*29,181);}
                    if(kind=="context"){Box(306,63,275,116,true);Text(T("Opsis context menu","Μενού Opsis"),316,69,250,true);Text(T("Owned entries only","Μόνο επιλογές Opsis"),316,104,250);}
                    else { Text(T("Supported views and tabs","Υποστηριζόμενες προβολές"),396,35,195);Text(T("Review before applying","Έλεγχος πριν την εφαρμογή"),396,68,195); }
                    break;
                case "corners": case "zones": case "switcher": case "monitors":
                    Box(16,12,365,176);
                    if(kind=="corners"){ foreach(var x in new[]{24,344})foreach(var y in new[]{20,151}) {g.FillEllipse(emphasis,x,y,28,28);} }
                    else if(kind=="zones"){Box(25,21,169,157,true);Box(203,21,169,74,true);Box(203,104,169,74,true);}
                    else if(kind=="switcher"){for(int i=0;i<3;i++)Window(30+i*111,60,101,79,T("App","Εφαρμογή")+" "+(i+1));}
                    else {Box(26,42,163,105,true);Box(202,42,163,105);Text("1",94,83,30,true);Text("2",270,83,30,true);}
                    Text(kind switch{"corners"=>T("Corner trigger","Ενεργοποίηση γωνίας"),"zones"=>T("Window placement","Τοποθέτηση παραθύρων"),"switcher"=>T("Window selection","Επιλογή παραθύρων"),_=>T("Display profiles","Προφίλ οθονών")},397,45,190,true);
                    break;
                case "palette":
                    Window(65,20,470,160,T("Command Palette","Παλέτα εντολών"));Box(80,52,440,28,true);Text("Opsis …",90,57,425);
                    for(int i=0;i<3;i++){Box(80,86+i*27,440,24,i==0);Text(new[]{"Explorer","DeskZones","Widgets"}[i],90,88+i*27,425);}break;
                case "clock":
                    Box(80,10,440,180);Text("14:30",247,53,140,true);Text(T("Clock / scene preview","Ρολόι / σκηνή"),190,94,260);Bar(210,144,180);break;
                case "cursor":
                    Box(16,12,365,176);
                    if(id=="cursor.trails"){for(int i=0;i<5;i++)g.DrawEllipse(line,48+43*i,133-i*19,12,12);}
                    else {for(int i=0;i<3;i++)g.DrawEllipse(line,190-i*16,80-i*16,22+i*32,22+i*32);}
                    g.FillPolygon(ink,new PointF[]{new(204,88),new(204,125),new(214,115),new(224,134),new(231,130),new(220,111),new(235,110)});
                    Text(id=="cursor.trails"?T("Pointer trail","Ίχνος δείκτη"):T("Halo / ripple","Halo / ripple"),400,65,188,true);break;
                case "theme": case "icons": case "gallery":
                    for(int i=0;i<3;i++){Box(18+i*190,25,176,145,i==1);g.FillRectangle(emphasis,30+i*190,38,152,35);
                        if(kind=="icons"){for(int j=0;j<3;j++)Box(34+i*190+j*45,85,36,32);}
                        else {Box(30+i*190,82,152,38);Bar(40+i*190,133,90);}
                        Text(new[]{T("Preview","Προεπισκόπηση"),T("Selected","Επιλεγμένο"),T("Review","Έλεγχος")}[i],28+i*190,148,158);}
                    break;
                case "weather":
                    Box(18,10,362,180);g.FillEllipse(emphasis,263,27,60,60);
                    g.FillPolygon(face,new PointF[]{new(25,180),new(130,58),new(220,154),new(280,95),new(374,180)});
                    for(int i=0;i<6;i++)g.DrawLine(line,40+i*44,18,24+i*44,50);
                    Text(T("Scene settings","Ρυθμίσεις σκηνής"),400,32,188,true);Text(T("Weather · time · wind","Καιρός · ώρα · άνεμος"),400,65,188);Text(T("Illustrative only","Ενδεικτική απεικόνιση"),400,98,188);break;
                case "metrics":
                    for(int i=0;i<3;i++){Text(new[]{"CPU","RAM","GPU"}[i],25,25+i*53,85,true);Box(110,24+i*53,440,25);Bar(118,33+i*53,new[]{145,230,100}[i]);}break;
                case "widget":
                    Box(30,27,540,146,true);Text("14:30",48,44,180,true);Text("CPU 42%",48,83,140);Box(200,81,335,20);Bar(206,88,135);
                    Text("RAM 58%",48,122,140);Box(200,120,335,20);Bar(206,127,185);break;
                case "schedule": case "workflow":
                    Box(20,57,155,80);Box(222,57,155,80,true);Box(424,57,155,80);
                    Text(kind=="schedule"?T("Trigger","Έναυσμα"):T("Inspect","Έλεγχος"),30,86,137,true);Text(T("Review","Επιβεβαίωση"),232,86,137,true);Text(T("Existing owner","Υπηρεσία"),434,86,137,true);Arrow(180,97,217);Arrow(382,97,419);break;
            }
        }
        finally {g.Restore(saved);}
    }
}
