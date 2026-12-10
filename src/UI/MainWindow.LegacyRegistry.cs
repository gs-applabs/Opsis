using System;
using System.Drawing;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

public sealed partial class MainWindow
{
    private void ShowLegacyRegistryCleanup()
    {
        string receipt = "";
        try
        {
            var preview = OpsisRecoveryHub.InspectLegacyRegistryCleanup();
            if (preview.ApprovalDigest == null)
            {
                MessageBox.Show(this, StudioText("No provably redundant startup aliases. Nothing changed.",
                    "Δεν βρέθηκαν επιβεβαιωμένες διπλές καταχωρίσεις εκκίνησης. Δεν έγινε καμία αλλαγή."),
                    "Opsis Recovery Hub", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string prompt = StudioText("Remove only these redundant startup values? The active Opsis startup remains.",
                "Να αφαιρεθούν μόνο οι παρακάτω διπλές καταχωρίσεις εκκίνησης; Η ενεργή εκκίνηση Opsis διατηρείται.")
                + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, preview.Names);
            if (MessageBox.Show(this, prompt, "Legacy Registry Cleanup", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            OpsisRecoveryHub.CommitLegacyRegistryCleanup(preview.ApprovalDigest,
                (id, digest) => receipt = "Backup ID: " + id + Environment.NewLine + "SHA256: " + digest);
            MessageBox.Show(this, StudioText("Cleanup completed. Save these rollback details:",
                "Ο καθαρισμός ολοκληρώθηκε. Κρατήστε τα στοιχεία επαναφοράς:") + Environment.NewLine + receipt,
                "Opsis Recovery Hub", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message + Environment.NewLine + receipt, "Opsis Recovery Hub",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ShowLegacyRegistryRollback()
    {
        using var dialog = new Form
        {
            Text = StudioText("Rollback legacy registry cleanup", "Επαναφορά παλαιών καταχωρίσεων"),
            StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(620, 280),
            MinimumSize = new Size(480, 300), ShowInTaskbar = false
        };
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Padding = new Padding(12), AutoScroll = true };
        var id = new TextBox { Width = 560, MaxLength = 32, AccessibleName = "Backup ID" };
        var digest = new TextBox { Width = 560, MaxLength = 64, AccessibleName = "SHA256" };
        var restore = new Button { AutoSize = true, Text = StudioText("Restore selected backup", "Επαναφορά αντιγράφου") };
        var cancel = new Button { AutoSize = true, Text = StudioText("Cancel", "Ακύρωση"), DialogResult = DialogResult.Cancel };
        body.Controls.Add(new Label { AutoSize = true, Text = "Backup ID" });
        body.Controls.Add(id);
        body.Controls.Add(new Label { AutoSize = true, Text = "SHA256" });
        body.Controls.Add(digest);
        body.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(560, 0), Text = StudioText(
            "Use the ID and SHA256 recorded when cleanup ran. A changed canonical startup or overwritten alias blocks restore.",
            "Χρησιμοποιήστε το ID και SHA256 από τον καθαρισμό. Αλλαγή της ενεργής εκκίνησης ή άλλης τιμής εμποδίζει την επαναφορά.") });
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        buttons.Controls.Add(restore); buttons.Controls.Add(cancel); body.Controls.Add(buttons);
        restore.Click += (_, _) =>
        {
            if (MessageBox.Show(dialog, StudioText("Restore only the recorded startup aliases?", "Επαναφορά μόνο των καταγεγραμμένων τιμών;"),
                "Opsis Recovery Hub", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                OpsisRecoveryHub.RollbackLegacyRegistryCleanup(id.Text.Trim(), digest.Text.Trim());
                MessageBox.Show(dialog, StudioText("Scoped registry rollback completed.", "Η στοχευμένη επαναφορά ολοκληρώθηκε."),
                    "Opsis Recovery Hub", MessageBoxButtons.OK, MessageBoxIcon.Information);
                dialog.Close();
            }
            catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Opsis Recovery Hub", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
        dialog.CancelButton = cancel;
        dialog.Controls.Add(body);
        StyleStudioDialog(dialog);
        dialog.ShowDialog(this);
    }
}
