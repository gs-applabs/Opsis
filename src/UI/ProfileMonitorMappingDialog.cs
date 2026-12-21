using MotionDesk.Services;

namespace MotionDesk.UI;

internal sealed class ProfileMonitorMappingDialog : Form
{
    internal Dictionary<string,string> Mapping { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal ProfileMonitorMappingDialog(WorkspaceProfileService.PortableReview review)
    {
        var imported=review.Monitors;
        Text = MainWindow.StudioText("Import profile — map monitors", "Εισαγωγή προφίλ — αντιστοίχιση οθονών");
        StartPosition = FormStartPosition.CenterParent; ClientSize=new Size(700, Math.Clamp(190+imported.Count*56,280,700));
        BackColor=UiTheme.PageBackground; ForeColor=UiTheme.TextPrimary;
        var connected=review.Displays;
        var layout=new TableLayoutPanel{ Dock=DockStyle.Fill,AutoScroll=true,ColumnCount=2,RowCount=0,Padding=new Padding(15) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        var choices=new List<(string Key,ComboBox Select)>();
        foreach (var source in imported)
        {
            var label=new Label { Text=$"{source.DeviceName}  ({source.Width}×{source.Height})",AutoSize=true,ForeColor=UiTheme.TextPrimary };
            var combo=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,Width=280 };
            foreach(var screen in connected) combo.Items.Add($"{screen.DeviceName}  {screen.Bounds.Width}×{screen.Bounds.Height}");
            // Exact stable identities may be suggested. An unknown monitor must
            // be explicitly chosen rather than guessed from resolution or ordinal.
            var matches=connected.Select((display,index)=>(display,index))
                .Where(x=>x.display.Id.Equals(source.Id,StringComparison.OrdinalIgnoreCase)).ToArray();
            combo.SelectedIndex=matches.Length==1?matches[0].index:-1;
            combo.AccessibleName=label.Text;
            layout.Controls.Add(label,0,layout.RowCount);layout.Controls.Add(combo,1,layout.RowCount);
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,52));layout.RowCount++;
            choices.Add((source.Id,combo));
        }
        var info=new Label { Text=MainWindow.StudioText("Choose every monitor. DeskZones layouts require distinct destinations. Only a copy is imported; the active workspace is unchanged.",
            "Επίλεξε κάθε οθόνη. Οι διατάξεις DeskZones απαιτούν διαφορετικούς προορισμούς. Εισάγεται μόνο αντίγραφο· η ενεργή διάταξη δεν αλλάζει."), AutoSize=true,MaximumSize=new Size(650,0) };
        layout.Controls.Add(info,0,layout.RowCount);layout.SetColumnSpan(info,2);
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));layout.RowCount++;
        var done=new Button { Text=MainWindow.StudioText("Import", "Εισαγωγή"),Width=120,Height=34 };
        var cancel=new Button { Text=MainWindow.StudioText("Cancel", "Ακύρωση"),Width=120,Height=34 };
        var buttons=new FlowLayoutPanel { Dock=DockStyle.Bottom,Height=52,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(8) };
        buttons.Controls.Add(done);buttons.Controls.Add(cancel);
        var error=new Label { AutoSize=true,MaximumSize=new Size(650,0),ForeColor=UiTheme.TextPrimary,
            AccessibleName=MainWindow.StudioText("Mapping status","Κατάσταση αντιστοίχισης") };
        layout.Controls.Add(error,0,layout.RowCount);layout.SetColumnSpan(error,2);
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));layout.RowCount++;
        bool CollectMapping()
        {
            Mapping.Clear();
            foreach(var (key,picker) in choices)
            {
                if(picker.SelectedIndex<0||picker.SelectedIndex>=connected.Count)return false;
                Mapping[key]=connected[picker.SelectedIndex].Id;
            }
            return WorkspaceProfileService.IsReviewedMappingValid(review,Mapping);
        }
        void RefreshAdmission()
        {
            done.Enabled=CollectMapping();
            error.Text=done.Enabled?MainWindow.StudioText("Mapping ready for review.","Η αντιστοίχιση είναι έτοιμη."):
                MainWindow.StudioText("Select valid, non-conflicting monitor destinations.","Επίλεξε έγκυρους προορισμούς χωρίς σύγκρουση.");
        }
        foreach(var choice in choices)choice.Select.SelectedIndexChanged+=(_,_)=>RefreshAdmission();
        RefreshAdmission();
        done.Click+=(_,_)=> { if(CollectMapping())DialogResult=DialogResult.OK;else RefreshAdmission(); };
        cancel.Click+=(_,_)=>DialogResult=DialogResult.Cancel;
        Controls.Add(layout); Controls.Add(buttons);AcceptButton=done;CancelButton=cancel;
    }
}
