using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>Read-only snapshot selection and verified restore preview; the
/// existing Recovery Hub owns every write after explicit confirmation.</summary>
internal sealed class RecoverySnapshotReviewDialog : AppDialog
{
    internal OpsisRecoveryHub.RestoreReview? SelectedReview {get;private set;}
    private static string T(string en,string el)=>MainWindow.StudioText(en,el);
    internal RecoverySnapshotReviewDialog(IReadOnlyList<OpsisRecoveryHub.SnapshotManifest> snapshots)
    {
        Name="recovery-snapshot-review";
        Text=T("Review settings restore","Έλεγχος επαναφοράς ρυθμίσεων");
        StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(880,620);MinimumSize=new Size(630,490);
        AutoScaleMode=AutoScaleMode.Dpi;ShowInTaskbar=false;MinimizeBox=false;MaximizeBox=false;
        Font=UiTheme.FontBody;
        bool hc=SystemInformation.HighContrast;
        BackColor=hc?SystemColors.Window:UiTheme.PageBackground;
        ForeColor=hc?SystemColors.WindowText:UiTheme.TextPrimary;
        var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=8,Padding=new Padding(16)};
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.Percent,39));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.Percent,61));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var title=new Label{AutoSize=true,Font=UiTheme.FontHeading,Text=T("Choose a snapshot, then verify its files","Επίλεξε αντίγραφο και έλεγξε τα αρχεία του")};
        var note=new Label{AutoSize=true,MaximumSize=new Size(830,0),Text=T(
            "Preview only until Restore is pressed. Changed Opsis-owned files are backed up first; unrelated files and Windows system files are not replaced. Restart after restore.",
            "Μόνο προεπισκόπηση μέχρι την Επαναφορά. Δημιουργείται αντίγραφο των αλλαγμένων αρχείων Opsis· τα υπόλοιπα αρχεία και τα αρχεία συστήματος Windows δεν αντικαθίστανται. Απαιτείται επανεκκίνηση.")};
        ListView Table(string name,string accessible)=>new(){Name=name,Dock=DockStyle.Fill,View=View.Details,
            FullRowSelect=true,MultiSelect=false,HideSelection=false,ShowItemToolTips=true,HeaderStyle=ColumnHeaderStyle.Nonclickable,
            BackColor=hc?SystemColors.Window:UiTheme.Surface,ForeColor=ForeColor,AccessibleName=accessible};
        var list=Table("recovery-snapshots",T("Saved snapshots","Αποθηκευμένα αντίγραφα"));
        list.Columns.Add(T("Created (local)","Δημιουργία (τοπική)"),155);
        list.Columns.Add(T("Reason","Αιτία"),285);
        list.Columns.Add(T("Files","Αρχεία"),60);
        list.Columns.Add("ID",255);
        foreach(var snapshot in snapshots)
            list.Items.Add(new ListViewItem(new[]{snapshot.CreatedUtc.ToLocalTime().ToString("g"),snapshot.Reason,snapshot.Files.Count.ToString(),snapshot.Id})
            {Tag=snapshot.Id,ToolTipText=snapshot.Id+Environment.NewLine+snapshot.Reason});
        var identity=new Label{Name="recovery-identity",AutoSize=true,MaximumSize=new Size(830,0),UseMnemonic=false,
            Text=T("No snapshot selected.","Δεν έχει επιλεγεί αντίγραφο.")};
        identity.AccessibleName=T("Selected snapshot identity","Ταυτότητα επιλεγμένου αντιγράφου");
        var preview=new Button{Name="recovery-verify",Text=T("Verify selected snapshot","Έλεγχος επιλεγμένου αντιγράφου"),AutoSize=true,Enabled=false};
        var files=Table("recovery-files",T("Verified files and restore effects","Ελεγμένα αρχεία και ενέργειες επαναφοράς"));
        files.Columns.Add(T("Opsis-owned file","Αρχείο Opsis"),490);
        files.Columns.Add(T("Action","Ενέργεια"),230);
        // Keep columns proportionate to the actual viewport at narrow widths.
        // Full names and identities remain available through tooltips and the
        // selected snapshot's separate identity line.
        void FitColumns(ListView table,int[] weights)
        {
            int width=Math.Max(weights.Length,table.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-4);
            int remaining=width;
            for(int n=0;n<weights.Length;n++)
            {
                int next=n==weights.Length-1?remaining:Math.Max(1,width*weights[n]/100);
                if(table.Columns[n].Width!=next)table.Columns[n].Width=next;
                remaining-=next;
            }
        }
        void FitTables(){FitColumns(list,new[]{23,35,10,32});FitColumns(files,new[]{57,43});}
        list.ClientSizeChanged+=(_,_)=>FitTables();
        files.ClientSizeChanged+=(_,_)=>FitTables();
        var status=new Label{Name="recovery-status",AutoSize=true,MaximumSize=new Size(830,0),
            Text=T("Select a snapshot to inspect its integrity and effects.","Επίλεξε αντίγραφο για έλεγχο ακεραιότητας και αλλαγών.")};
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,FlowDirection=FlowDirection.RightToLeft,WrapContents=true};
        var cancel=new Button{Name="recovery-cancel",Text=T("Cancel","Ακύρωση"),AutoSize=true,DialogResult=DialogResult.Cancel};
        var restore=new Button{Name="recovery-restore",Text=T("Restore reviewed files","Επαναφορά ελεγμένων αρχείων"),AutoSize=true,Enabled=false};
        buttons.Controls.AddRange([cancel,restore]);
        OpsisRecoveryHub.RestoreReview? current=null;
        void Reset()
        {
            current=null;SelectedReview=null;files.Items.Clear();restore.Enabled=false;
            preview.Enabled=list.SelectedItems.Count==1;
            identity.Text=preview.Enabled
                ?T("Selected ID: ","Επιλεγμένο ID: ")+(list.SelectedItems[0].Tag as string??"")
                :T("No snapshot selected.","Δεν έχει επιλεγεί αντίγραφο.");
            identity.AccessibleDescription=identity.Text;
            status.Text=T("Verify the selected snapshot before restoring.","Έλεγξε το επιλεγμένο αντίγραφο πριν την επαναφορά.");
        }
        list.SelectedIndexChanged+=(_,_)=>Reset();
        preview.Click+=(_,_) =>
        {
            Reset();
            if(list.SelectedItems.Count!=1||list.SelectedItems[0].Tag is not string id)return;
            try
            {
                current=OpsisRecoveryHub.ReviewOwnedSettings(id);
                foreach(var row in current.Rows)
                {
                    string action=row.State switch
                    {
                        "Create"=>T("Create missing file","Δημιουργία αρχείου"),
                        "Replace"=>T("Replace after backup","Αντικατάσταση μετά από backup"),
                        _=>T("Identical · keep","Ίδιο · διατήρηση")
                    };
                    files.Items.Add(new ListViewItem(new[]{row.RelativePath,action}){ToolTipText=row.RelativePath+Environment.NewLine+action});
                }
                int create=current.Rows.Count(x=>x.State=="Create");
                int replace=current.Rows.Count(x=>x.State=="Replace");
                int keep=current.Rows.Count(x=>x.State=="Identical");
                identity.Text=T("Selected ID: ","Επιλεγμένο ID: ")+current.Id+
                    Environment.NewLine+T("Windows build recorded in backup (informational): ","Καταγεγραμμένο build Windows (ενημερωτικό): ")+current.WindowsBuild;
                identity.AccessibleDescription=identity.Text;
                status.Text=T("Verified: ","Ελέγχθηκαν: ")+current.Rows.Length+
                    T(" · Create: "," · Δημιουργία: ")+create+
                    T(" · Replace: "," · Αντικατάσταση: ")+replace+
                    T(" · Keep: "," · Διατήρηση: ")+keep+
                    (current.Changes==0?T(" · Nothing to restore."," · Καμία αλλαγή."):T(" · Restart required."," · Απαιτείται επανεκκίνηση."));
                restore.Enabled=current.Changes>0;
            }
            catch(Exception)
            {
                current=null;restore.Enabled=false;files.Items.Clear();
                status.Text=T("Verification failed. No settings changed. Choose another snapshot or retry.",
                    "Ο έλεγχος απέτυχε. Δεν άλλαξαν ρυθμίσεις. Επίλεξε άλλο αντίγραφο ή δοκίμασε ξανά.");
            }
        };
        restore.Click+=(_,_) =>
        {
            if(!restore.Enabled||current==null||list.SelectedItems.Count!=1||
                !string.Equals(current.Id,list.SelectedItems[0].Tag as string,StringComparison.Ordinal))return;
            SelectedReview=current;DialogResult=DialogResult.OK;
        };
        body.ClientSizeChanged+=(_,_)=>note.MaximumSize=status.MaximumSize=identity.MaximumSize=new Size(Math.Max(180,body.ClientSize.Width-body.Padding.Horizontal),0);
        body.Controls.Add(title,0,0);body.Controls.Add(note,0,1);body.Controls.Add(list,0,2);
        body.Controls.Add(identity,0,3);body.Controls.Add(preview,0,4);body.Controls.Add(files,0,5);body.Controls.Add(status,0,6);body.Controls.Add(buttons,0,7);
        Controls.Add(body);CancelButton=cancel;
        Shown+=(_,_)=>FitTables();
    }
}
