using MotionDesk.Services;

namespace MotionDesk.UI;

public sealed partial class MainWindow
{
    private void AddWindowsAeroCard(Control panel)
    {
        var card=AddCardSection(panel,StudioText("Restore Windows Aero features","Επαναφορά δυνατοτήτων Windows Aero"));
        AddText(card,StudioText(
            "Independent window effects, not a shell or skin. Requests modern DWM glass/acrylic for supported OPSIS windows; Windows transparency, accessibility and safe mode take precedence. Not the original Vista/7 compositor.",
            "Ανεξάρτητα εφέ παραθύρων, όχι shell ή skin. Χρήση σύγχρονου DWM glass/acrylic στα συμβατά παράθυρα OPSIS, με προτεραιότητα στη διαφάνεια των Windows, την προσβασιμότητα και την ασφαλή λειτουργία. Δεν είναι ο αυθεντικός compositor Vista/7."));
        var toggle=new CheckBox { AutoSize=true,Text=StudioText("Restore Aero glass effects","Ενεργοποίηση εφέ Aero Glass"),
            Checked=WindowsAeroEffects.Requested,Name="RestoreWindowsAero" };
        var status=new Label { AutoSize=true };
        bool updating=false;
        void Status() => status.Text=WindowsAeroEffects.Requested ?
            (WindowsAeroEffects.MaterialPermitted ? StudioText("Requested — actual visibility depends on the window and DWM.","Ενεργό αίτημα — η εμφάνιση εξαρτάται από το παράθυρο και το DWM.") :
             StudioText("Saved; suspended by system policy.","Αποθηκεύτηκε· προσωρινά ανενεργό λόγω ρυθμίσεων συστήματος.")) :
            StudioText("Disabled — selected shell and theme remain unchanged.","Ανενεργό — το επιλεγμένο shell και θέμα παραμένουν αμετάβλητα.");
        toggle.CheckedChanged+=(_,_) =>
        {
            if(updating)return;
            try
            {
                StartStudioPreferences.SetWindowsAero(toggle.Checked);
                RefreshMainWindowBackdrop();
                EraChromeWindow.RefreshSavedChrome();
            }
            catch(Exception ex)
            {
                updating=true; toggle.Checked=WindowsAeroEffects.Requested; updating=false;
                MessageBox.Show(this,ex.Message,"Windows Aero",MessageBoxButtons.OK,MessageBoxIcon.Error);
            }
            Status();
        };
        card.Controls.Add(toggle); card.Controls.Add(status); Status();
    }
}
