using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>Read-only snapshot selection and verified restore preview; the
/// existing Recovery Hub owns every write after explicit confirmation.</summary>
internal sealed class RecoverySnapshotReviewDialog : AppDialog
{
    internal OpsisRecoveryHub.RestoreReview? SelectedReview {get;private set;}
    private static string T(string en,string el)=>MainWindow.StudioText(en,el);

    // Allocate the rounding remainder to the last *visible* column. A
    // hidden zero-weight column must stay exactly zero, even on odd widths.
    internal static int[] AllocateColumns(int available,int[] weights)
    {
        if(weights.Length==0||weights.Any(w=>w<0)||weights.Sum()!=100)
            throw new ArgumentException("Expected percentage column weights.");
        int visible=weights.Count(w=>w>0);
        int width=Math.Max(visible,available);
        int remaining=width;
        int last=Array.FindLastIndex(weights,w=>w>0);
        var result=new int[weights.Length];
        for(int n=0;n<weights.Length;n++)
        {
            if(weights[n]==0)continue;
            int reserve=weights.Skip(n+1).Count(w=>w>0);
            result[n]=n==last?remaining:Math.Clamp((int)((long)width*weights[n]/100),1,remaining-reserve);
            remaining-=result[n];
        }
        return result;
    }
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
        var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,Padding=new Padding(12)};
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.Percent,42));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.Percent,58));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var title=new Label{AutoSize=true,Font=UiTheme.FontHeading,Text=T("Review backup before restore","Έλεγχος πριν την επαναφορά")};
        var note=new Label{AutoSize=true,MaximumSize=new Size(830,0),Text=T(
            "Preview only. Changed Opsis files are backed up first. Other files and Windows system files stay unchanged. Restart after restore.",
            "Μόνο προεπισκόπηση. Πρώτα δημιουργείται backup των αλλαγμένων αρχείων Opsis. Τα υπόλοιπα αρχεία και τα αρχεία συστήματος Windows διατηρούνται. Απαιτείται επανεκκίνηση.")};
        ListView Table(string name,string accessible)=>new(){Name=name,Dock=DockStyle.Fill,View=View.Details,
            FullRowSelect=true,MultiSelect=false,HideSelection=false,ShowItemToolTips=true,HeaderStyle=ColumnHeaderStyle.Nonclickable,
            BackColor=hc?SystemColors.Window:UiTheme.Surface,ForeColor=ForeColor,AccessibleName=accessible};
        var list=Table("recovery-snapshots",T("Saved snapshots","Αποθηκευμένα αντίγραφα"));
        list.Columns.Add(T("Created","Δημιουργία"),155);
        list.Columns.Add(T("Reason","Αιτία"),285);
        list.Columns.Add(T("Files","Αρχεία"),60);
        list.Columns.Add("ID",255);
        foreach(var snapshot in snapshots)
            list.Items.Add(new ListViewItem(new[]{snapshot.CreatedUtc.ToLocalTime().ToString("g"),snapshot.Reason,snapshot.Files.Count.ToString(),snapshot.Id})
            {Tag=snapshot.Id,ToolTipText=snapshot.Id+Environment.NewLine+snapshot.Reason});
        var identity=new Label{Name="recovery-identity",AutoSize=false,Dock=DockStyle.Fill,UseMnemonic=false,
            TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Height=48,
            Text=T("No snapshot selected.","Δεν έχει επιλεγεί αντίγραφο.")};
        identity.AccessibleName=T("Selected snapshot identity","Ταυτότητα επιλεγμένου αντιγράφου");
        var preview=new Button{Name="recovery-verify",Text=T("Verify snapshot","Έλεγχος αντιγράφου"),AutoSize=true,Enabled=false,Anchor=AnchorStyles.Right};
        var selectedRow=new TableLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        selectedRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        selectedRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        selectedRow.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
        selectedRow.Controls.Add(identity,0,0);selectedRow.Controls.Add(preview,1,0);
        var identityTip=new ToolTip();
        Disposed+=(_,_)=>identityTip.Dispose();
        var files=Table("recovery-files",T("Verified files and restore effects","Ελεγμένα αρχεία και ενέργειες επαναφοράς"));
        files.Columns.Add(T("Opsis-owned file","Αρχείο Opsis"),490);
        files.Columns.Add(T("Action","Ενέργεια"),230);
        // Keep columns proportionate to the actual viewport at narrow widths.
        // Full names and identities remain available through tooltips and the
        // selected snapshot's separate identity line.
        void FitColumns(ListView table,int[] weights)
        {
            int width=table.ClientSize.Width-SystemInformation.VerticalScrollBarWidth*2-8;
            var widths=AllocateColumns(width,weights);
            for(int n=0;n<widths.Length;n++)
                if(table.Columns[n].Width!=widths[n])table.Columns[n].Width=widths[n];
        }
        void FitTables()
        {
            // At narrow widths the separate selected identity line retains
            // the complete ID; do not force a redundant ID column to scroll.
            FitColumns(list,list.ClientSize.Width<700?new[]{36,49,15,0}:new[]{23,35,10,32});
            FitColumns(files,new[]{57,43});
        }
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
            identityTip.SetToolTip(identity,identity.Text);
            status.Text=T("Verify the selected snapshot before restoring.","Έλεγξε το επιλεγμένο αντίγραφο πριν την επαναφορά.");
            status.AccessibleDescription=status.Text;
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
                string unknown=T("Unknown","Άγνωστη");
                string fullIdentity=T("Selected ID: ","Επιλεγμένο ID: ")+current.Id+
                    Environment.NewLine+T("Recorded Windows build (informational): ","Build Windows του backup (ενημερωτικό): ")+current.WindowsBuild+
                    Environment.NewLine+T("Current Windows build: ","Τρέχον build Windows: ")+(current.CurrentWindowsBuild??unknown)+
                    Environment.NewLine+T("Backup Opsis version: ","Έκδοση Opsis του backup: ")+(current.SourceAppVersion??unknown)+
                    Environment.NewLine+T("Current Opsis version: ","Τρέχουσα έκδοση Opsis: ")+current.CurrentAppVersion+
                    Environment.NewLine+T("Version comparison is informational; integrity does not certify schema migration or compatibility.",
                        "Η σύγκριση εκδόσεων είναι ενημερωτική· η ακεραιότητα δεν πιστοποιεί τη μεταφορά σχήματος ή τη συμβατότητα.");
                string buildSummary=string.Join(";",current.WindowsBuild.Split(';').Where(x=>
                    x.StartsWith("Build=",StringComparison.Ordinal)||x.StartsWith("UBR=",StringComparison.Ordinal)||
                    x.StartsWith("Display=",StringComparison.Ordinal)));
                identity.Text=T("ID: ","ID: ")+current.Id+Environment.NewLine+
                    T("Recorded build: ","Build backup: ")+(string.IsNullOrEmpty(buildSummary)?"—":buildSummary);
                identity.AccessibleDescription=fullIdentity;
                identityTip.SetToolTip(identity,fullIdentity);
                status.Text=T("Verified: ","Ελέγχθηκαν: ")+current.Rows.Length+
                    T(" · Create: "," · Δημιουργία: ")+create+
                    T(" · Replace: "," · Αντικατάσταση: ")+replace+
                    T(" · Keep: "," · Διατήρηση: ")+keep+
                    (current.Changes==0?T(" · Nothing to restore."," · Καμία αλλαγή."):T(" · Restart required."," · Απαιτείται επανεκκίνηση."));
                if(current.AppVersionRelation!="Same"||current.WindowsBuildRelation!="Same")
                {
                    status.Text+=Environment.NewLine+T("Version/build differs or is unknown. Migration compatibility is not verified.",
                        "Η έκδοση/build διαφέρει ή είναι άγνωστη. Η συμβατότητα μεταφοράς δεν έχει επαληθευτεί.");
                }
                status.AccessibleDescription=status.Text+Environment.NewLine+fullIdentity;
                restore.Enabled=current.Changes>0;
            }
            catch(Exception)
            {
                current=null;restore.Enabled=false;files.Items.Clear();
                status.Text=T("Verification failed. No settings changed. Choose another snapshot or retry.",
                    "Ο έλεγχος απέτυχε. Δεν άλλαξαν ρυθμίσεις. Επίλεξε άλλο αντίγραφο ή δοκίμασε ξανά.");
                status.AccessibleDescription=status.Text;
            }
        };
        restore.Click+=(_,_) =>
        {
            if(!restore.Enabled||current==null||list.SelectedItems.Count!=1||
                !string.Equals(current.Id,list.SelectedItems[0].Tag as string,StringComparison.Ordinal))return;
            SelectedReview=current;DialogResult=DialogResult.OK;
        };
        body.ClientSizeChanged+=(_,_)=>note.MaximumSize=status.MaximumSize=new Size(Math.Max(180,body.ClientSize.Width-body.Padding.Horizontal),0);
        body.Controls.Add(title,0,0);body.Controls.Add(note,0,1);body.Controls.Add(list,0,2);
        body.Controls.Add(selectedRow,0,3);body.Controls.Add(files,0,4);body.Controls.Add(status,0,5);body.Controls.Add(buttons,0,6);
        Controls.Add(body);CancelButton=cancel;
        Shown+=(_,_)=>FitTables();
    }
}
