using MotionDesk.Services;
using MotionDesk.Appearance;
using MotionDesk.Widgets;

namespace MotionDesk.UI;

public sealed partial class MainWindow
{
    private void AddWindowsAeroCard(Control panel)
    {
        var card=AddCardSection(panel,StudioText("Restore Windows Aero features","Επαναφορά δυνατοτήτων Windows Aero"));
        AddText(card,StudioText(
            "Independent window effects, not a shell or skin. Modern DWM glass/acrylic with a painted caption fallback. Not the original Vista/7 compositor.",
            "Ανεξάρτητα εφέ παραθύρων, όχι shell ή skin. Σύγχρονο DWM glass/acrylic με σχεδιασμένη εναλλακτική γραμμή τίτλου. Δεν είναι ο αυθεντικός compositor Vista/7."));
        var toggle=new CheckBox { AutoSize=true,Text=StudioText("Restore Aero glass effects","Ενεργοποίηση εφέ Aero Glass"),
            Checked=WindowsAeroEffects.Requested,Name="RestoreWindowsAero" };
        var status=new Label { AutoSize=true };
        bool updating=false;
        var appearance=WindowsAeroEffects.ReadAppearance();
        Color tint=appearance.Tint;
        var preview=new Panel { Width=300,Height=54,AccessibleName="Aero caption colour preview" };
        var strength=new NumericUpDown { Minimum=0,Maximum=100,Value=appearance.Strength,Width=75 };
        var shine=new NumericUpDown { Minimum=0,Maximum=100,Value=appearance.Shine,Width=75 };
        var tintButton=new Button { AutoSize=true,Text=StudioText("Glass tint","Χρώμα γυαλιού") };
        var save=new Button { AutoSize=true,Text=StudioText("Apply appearance","Εφαρμογή εμφάνισης") };
        var reset=new Button { AutoSize=true,Text=StudioText("Default","Προεπιλογή") };
        var controls=new FlowLayoutPanel { AutoSize=true,WrapContents=true,Width=580 };
        controls.Controls.Add(tintButton);
        controls.Controls.Add(new Label { AutoSize=true,Text=StudioText("Tint %","Χρώμα %"),Margin=new Padding(8,7,0,0) });
        controls.Controls.Add(strength);
        controls.Controls.Add(new Label { AutoSize=true,Text=StudioText("Reflection %","Αντανάκλαση %"),Margin=new Padding(8,7,0,0) });
        controls.Controls.Add(shine); controls.Controls.Add(save); controls.Controls.Add(reset);
        preview.Paint+=(_,e)=>
        {
            var rect=preview.ClientRectangle;
            if(rect.Width<2||rect.Height<2)return;
            var top=WindowsAeroEffects.Blend(Color.FromArgb(222,239,250),tint,(int)strength.Value/2);
            var bottom=WindowsAeroEffects.Blend(Color.FromArgb(115,159,195),tint,(int)strength.Value);
            using var fill=new System.Drawing.Drawing2D.LinearGradientBrush(rect,top,bottom,90f);
            e.Graphics.FillRectangle(fill,rect);
            var half=new Rectangle(0,0,rect.Width,rect.Height/2);
            using var reflection=new System.Drawing.Drawing2D.LinearGradientBrush(half,Color.FromArgb((int)shine.Value*2,Color.White),Color.Transparent,90f);
            e.Graphics.FillRectangle(reflection,half);
            TextRenderer.DrawText(e.Graphics,"Windows Aero",UiTheme.FontBody,rect,Services.TextContrast.Readable(Color.Black,bottom),
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        };
        strength.ValueChanged+=(_,_)=>preview.Invalidate(); shine.ValueChanged+=(_,_)=>preview.Invalidate();
        tintButton.Click+=(_,_)=>{using var picker=new ColorDialog { Color=tint,FullOpen=true };if(picker.ShowDialog(this)==DialogResult.OK){tint=picker.Color;preview.Invalidate();}};
        reset.Click+=(_,_)=>{tint=Color.FromArgb(124,181,222);strength.Value=35;shine.Value=55;preview.Invalidate();};
        void RefreshAero() { RefreshMainWindowBackdrop(); EraChromeWindow.RefreshSavedChrome(); }
        void Status() => status.Text=WindowsAeroEffects.Requested ?
            (WindowsAeroEffects.MaterialPermitted ? StudioText("Requested — actual visibility depends on the window and DWM.","Ενεργό αίτημα — η εμφάνιση εξαρτάται από το παράθυρο και το DWM.") :
             StudioText("Saved; suspended by system policy.","Αποθηκεύτηκε· προσωρινά ανενεργό λόγω ρυθμίσεων συστήματος.")) :
            StudioText("Disabled — selected shell and theme remain unchanged.","Ανενεργό — το επιλεγμένο shell και θέμα παραμένουν αμετάβλητα.");
        toggle.CheckedChanged+=(_,_) =>
        {
            if(updating)return;
            try { StartStudioPreferences.SetWindowsAero(toggle.Checked); RefreshAero(); }
            catch(Exception ex)
            {
                updating=true; toggle.Checked=WindowsAeroEffects.Requested; updating=false;
                MessageBox.Show(this,ex.Message,"Windows Aero",MessageBoxButtons.OK,MessageBoxIcon.Error);
            }
            Status();
        };
        save.Click+=(_,_)=>{
            try { StartStudioPreferences.SetWindowsAeroAppearance(tint.ToArgb()&0xFFFFFF,(int)strength.Value,(int)shine.Value); RefreshAero(); }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,"Windows Aero"); }
        };
        card.Controls.Add(toggle); card.Controls.Add(status); card.Controls.Add(preview); card.Controls.Add(controls); Status();
        AddText(card,StudioText("Tint and reflection adjust the painted OPSIS caption, not system-wide DWM transparency.",
            "Το χρώμα και η αντανάκλαση αφορούν τη σχεδιασμένη γραμμή τίτλου OPSIS, όχι την καθολική διαφάνεια DWM."));
        var svc=AppearanceService.Instance;
        var explorer=new CheckBox { AutoSize=true,Text=StudioText("Explorer acrylic backdrop (existing window effects)","Φόντο Acrylic στον Explorer (υφιστάμενα εφέ)"),
            Checked=svc.Settings.Effects.ExplorerGlass,Enabled=svc.EngineActive&&WindowsAeroEffects.MaterialPermitted };
        explorer.CheckedChanged+=(_,_)=>{
            if(updating)return;
            bool before=svc.Settings.Effects.ExplorerGlass;
            try { svc.Backup(); svc.Settings.Effects.ExplorerGlass=explorer.Checked; svc.Store.Save(svc.Settings); svc.ApplyEffects(); }
            catch(Exception ex) {
                svc.Settings.Effects.ExplorerGlass=before;
                updating=true;explorer.Checked=before;updating=false;
                MessageBox.Show(this,ex.Message,"Windows Aero");
            }
        };
        card.Controls.Add(explorer);
        AddButtonGrid(card,(StudioText("Aero Flip 3D","Aero Flip 3D"),(_,_)=>{
            try { if(!DeskFlipEngine.CanOpen()) throw new InvalidOperationException("Window switcher unavailable in this session."); DeskFlipEngine.ShowAeroFlip(); }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,"Windows Aero"); }
        }),(StudioText("Windows Snap & Shake settings","Ρυθμίσεις Snap & Shake των Windows"),(_,_)=>{
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:multitasking"){UseShellExecute=true}); }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,"Windows Aero"); }
        }),(StudioText("Windows visual effects settings","Ρυθμίσεις οπτικών εφέ Windows"),(_,_)=>{
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:easeofaccess-visualeffects"){UseShellExecute=true}); }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,"Windows Aero"); }
        }));
    }
}
