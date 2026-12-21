using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>Review an imported metadata library without opening folders or replacing sessions.</summary>
internal sealed class ExplorerLibraryReviewDialog : AppDialog
{
    internal ExplorerSessionStore.PortableSession[] SelectedSessions {get;private set;}=[];
    private static string T(string en,string el)=>MainWindow.StudioText(en,el);
    private static string State(string value)=>value switch
    {
        "New"=>T("New","Νέα"),"Identical"=>T("Identical • keep","Ίδια • διατήρηση"),
        _=>T("Conflict • keep saved","Σύγκρουση • διατήρηση")
    };
    internal ExplorerLibraryReviewDialog(ExplorerSessionStore.LibraryReview review)
    {
        Name="explorer-library-review";Text=T("Review Explorer session library","Έλεγχος βιβλιοθήκης συνεδριών Explorer");
        StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(850,560);MinimumSize=new Size(620,450);
        AutoScaleMode=AutoScaleMode.Dpi;ShowInTaskbar=false;MinimizeBox=false;MaximizeBox=false;
        Font=UiTheme.FontBody;
        var contrast=SystemInformation.HighContrast;
        BackColor=contrast?SystemColors.Window:UiTheme.PageBackground;
        ForeColor=contrast?SystemColors.WindowText:UiTheme.TextPrimary;
        var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Padding=new Padding(16)};
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.Percent,60));body.RowStyles.Add(new RowStyle(SizeType.Percent,40));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var heading=new Label{AutoSize=true,Font=UiTheme.FontHeading,Text=T("Review before importing","Έλεγχος πριν από την εισαγωγή")};
        var note=new Label{AutoSize=true,MaximumSize=new Size(790,0),Text=T(
            "Only new selected sessions are added. Existing sessions and actual folders remain unchanged. Select a row to compare its ordered paths.",
            "Προστίθενται μόνο οι επιλεγμένες νέες συνεδρίες. Οι υπάρχουσες συνεδρίες και οι πραγματικοί φάκελοι δεν αλλάζουν. Επίλεξε γραμμή για σύγκριση διαδρομών.")};
        var table=new ListView{Name="explorer-library-items",Dock=DockStyle.Fill,View=View.Details,
            CheckBoxes=true,FullRowSelect=true,MultiSelect=false,HideSelection=false,HeaderStyle=ColumnHeaderStyle.Nonclickable,
            BackColor=contrast?SystemColors.Window:UiTheme.Surface,ForeColor=ForeColor,TabIndex=0,
            AccessibleName=T("Imported session candidates","Υποψήφιες συνεδρίες εισαγωγής")};
        table.Columns.Add(T("Session","Συνεδρία"),270);table.Columns.Add(T("Folders","Φάκελοι"),85);
        table.Columns.Add(T("Outcome","Αποτέλεσμα"),300);
        foreach(var row in review.Rows)
            table.Items.Add(new ListViewItem(new[]{row.Session.Name,row.Session.Folders.Length.ToString(),State(row.State)})
            {Tag=row,Checked=row.State=="New"});
        var detail=new TextBox{Name="explorer-library-details",Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,WordWrap=false,
            ScrollBars=ScrollBars.Both,BackColor=contrast?SystemColors.Window:UiTheme.Surface,ForeColor=ForeColor,
            TabIndex=1,AccessibleName=T("Ordered folder paths","Διαδρομές φακέλων σε σειρά")};
        var summary=new Label{Name="explorer-library-summary",AutoSize=true,MaximumSize=new Size(790,0)};
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,WrapContents=true,FlowDirection=FlowDirection.RightToLeft,TabIndex=2};
        var cancel=new Button{Name="explorer-library-cancel",Text=T("Cancel","Ακύρωση"),AutoSize=true,DialogResult=DialogResult.Cancel};
        var apply=new Button{Name="explorer-library-apply",Text=T("Import selected","Εισαγωγή επιλεγμένων"),AutoSize=true};
        var all=new Button{Name="explorer-library-new",Text=T("Select new","Επιλογή νέων"),AutoSize=true};
        var none=new Button{Name="explorer-library-none",Text=T("Clear selection","Αποεπιλογή"),AutoSize=true};
        buttons.Controls.AddRange([cancel,apply,none,all]);
        ExplorerSessionStore.LibraryReviewRow[] Selected()=>table.CheckedItems.Cast<ListViewItem>()
            .Select(x=>(ExplorerSessionStore.LibraryReviewRow)x.Tag!).ToArray();
        void RefreshSummary()
        {
            var selected=Selected();int additions=selected.Count(x=>x.State=="New");
            bool fits=ExplorerSessionStore.FitsLibraryCapacity(review.ExistingCount,additions);
            apply.Enabled=additions>0&&fits;
            summary.Text=T("New selected: ","Νέες επιλεγμένες: ")+additions+
                T(" · Existing retained: "," · Υπάρχουσες διατηρούνται: ")+selected.Count(x=>x.State=="Identical")+
                T(" · Conflicts skipped: "," · Συγκρούσεις παραλείπονται: ")+selected.Count(x=>x.State=="Conflict")+
                T(" · Capacity: "," · Χωρητικότητα: ")+(review.ExistingCount+additions)+"/"+ExplorerSessionStore.MaximumNamedSessions+
                (fits?"":Environment.NewLine+T("Select fewer new sessions.","Επίλεξε λιγότερες νέες συνεδρίες."));
        }
        void ShowDetails()
        {
            if(table.SelectedItems.Count!=1){detail.Clear();return;}
            var row=(ExplorerSessionStore.LibraryReviewRow)table.SelectedItems[0].Tag!;
            detail.Text=State(row.State)+Environment.NewLine+T("Incoming:","Εισερχόμενοι:")+Environment.NewLine+
                string.Join(Environment.NewLine,row.Session.Folders.Select((p,i)=>(i+1)+". "+p))+
                Environment.NewLine+T("Saved:","Αποθηκευμένοι:")+Environment.NewLine+
                (row.SavedFolders.Length==0?"—":string.Join(Environment.NewLine,row.SavedFolders.Select((p,i)=>(i+1)+". "+p)));
        }
        table.ItemChecked+=(_,_)=>RefreshSummary();
        table.SelectedIndexChanged+=(_,_)=>ShowDetails();
        void SelectNew(bool choose)
        {
            table.BeginUpdate();try{foreach(ListViewItem item in table.Items)
                item.Checked=choose&&((ExplorerSessionStore.LibraryReviewRow)item.Tag!).State=="New";}
            finally{table.EndUpdate();}RefreshSummary();
        }
        all.Click+=(_,_)=>SelectNew(true);none.Click+=(_,_)=>SelectNew(false);
        apply.Click+=(_,_)=>{if(!apply.Enabled)return;SelectedSessions=Selected().Select(x=>x.Session).ToArray();DialogResult=DialogResult.OK;};
        body.ClientSizeChanged+=(_,_)=>{int width=Math.Max(180,body.ClientSize.Width-body.Padding.Horizontal);note.MaximumSize=summary.MaximumSize=new Size(width,0);};
        body.Controls.Add(heading,0,0);body.Controls.Add(note,0,1);body.Controls.Add(table,0,2);
        body.Controls.Add(detail,0,3);body.Controls.Add(summary,0,4);body.Controls.Add(buttons,0,5);
        Controls.Add(body);CancelButton=cancel;
        Shown+=(_,_)=>{if(table.Items.Count>0)table.Items[0].Selected=true;table.Focus();};
        RefreshSummary();
    }
}
