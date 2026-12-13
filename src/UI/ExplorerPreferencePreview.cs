using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MotionDesk.UI;

// Deterministic before/after presentation of all seven admitted HKCU preferences.
public static class ExplorerPreferencePreview
{
    public static string Label(string key) => key switch
    {
        "HideFileExt"=>"File extensions / Επεκτάσεις",
        "Hidden"=>"Hidden items / Κρυφά",
        "UseCompactMode"=>"Compact spacing / Απόσταση",
        "LaunchTo"=>"Startup / Εκκίνηση",
        "ShowStatusBar"=>"Status bar / Κατάσταση",
        "ShowSyncProviderNotifications"=>"Sync notifications / Συγχρονισμός",
        "ShowPreviewHandlers"=>"Preview handlers / Προεπισκόπηση",
        _=>key
    };
    public static string Value(string key,int value) => key switch
    {
        "HideFileExt" => value==0 ? "Shown / Ορατές" : "Hidden / Κρυφές",
        "Hidden" => value==1 ? "Shown / Ορατά" : "Hidden / Κρυφά",
        "UseCompactMode" => value==1 ? "Compact / Συμπαγής" : "Regular / Κανονική",
        "LaunchTo" => value==1 ? "This PC" : "Home",
        _=>value==1 ? "On / Ναι" : "Off / Όχι"
    };
    public static void Draw(Graphics g,Rectangle bounds,IReadOnlyDictionary<string,int> options,string caption)
    {
        if(bounds.Width<100||bounds.Height<80)return;
        var state=g.Save();
        try
        {
            g.SetClip(bounds);g.TranslateTransform(bounds.X,bounds.Y);
            g.ScaleTransform(bounds.Width/300f,bounds.Height/165f);
            var bg=SystemInformation.HighContrast?SystemColors.Window:UiTheme.PageBackground;
            var fg=SystemInformation.HighContrast?SystemColors.WindowText:UiTheme.TextPrimary;
            var ac=SystemInformation.HighContrast?SystemColors.Highlight:UiTheme.AccentCyan;
            using var back=new SolidBrush(bg);using var text=new SolidBrush(fg);
            using var accent=new SolidBrush(ac);using var pen=new Pen(fg);
            using var font=new Font("Segoe UI",11,GraphicsUnit.Pixel);
            using var title=new Font("Segoe UI",12,FontStyle.Bold,GraphicsUnit.Pixel);
            g.FillRectangle(back,0,0,300,165);g.DrawRectangle(pen,0,0,299,164);
            void LabelAt(string s,int x,int y,int width,bool bold=false) =>
                g.DrawString(s,bold?title:font,text,new RectangleF(x,y,width,17));
            LabelAt(caption,7,3,287,true);
            g.DrawLine(pen,0,21,300,21);
            LabelAt(options["LaunchTo"]==1?"This PC":"Home",8,25,225);
            bool compact=options["UseCompactMode"]==1;
            int row=compact?15:23;
            int y=47;
            LabelAt(options["HideFileExt"]==0?"report.pdf":"report",12,y,150);y+=row;
            LabelAt("Photos",12,y,150);y+=row;
            if(options["Hidden"]==1)LabelAt(options["HideFileExt"]==0?"[hidden] settings.ini":"[hidden] settings",12,y,150);
            if(options["ShowPreviewHandlers"]==1){g.DrawRectangle(pen,179,46,110,66);g.FillRectangle(accent,188,55,92,20);LabelAt("Preview",189,82,94);}
            else LabelAt("Preview off",182,68,108);
            LabelAt(options["ShowSyncProviderNotifications"]==1?"Sync notices on":"Sync notices off",12,122,270);
            if(options["ShowStatusBar"]==1){g.DrawLine(pen,0,143,300,143);LabelAt("2–3 items",8,146,280);}
        }
        finally{g.Restore(state);}
    }
}
