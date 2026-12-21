using MotionDesk.Containers;
using Opsis.Containers;

namespace MotionDesk.UI;

/// <summary>Review metadata and references only; the existing ContainerHost performs the actual transaction.</summary>
internal sealed class ContainerWorkspaceSelectionDialog : AppDialog
{
    internal string[] SelectedIds { get; private set; } = [];
    internal string WorkspaceName { get; private set; } = "";
    internal string? ReviewDigest { get; private set; }
    private static string T(string en,string el)=>MainWindow.StudioText(en,el);
    internal ContainerWorkspaceSelectionDialog(IReadOnlyList<Container> candidates,string? selectedId)
    {
        Name="container-workspace-selection";Text=T("New workspace from containers","Νέα διάταξη από containers");
        StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(740,480);
        MinimumSize=new Size(520,360);AutoScaleMode=AutoScaleMode.Dpi;ShowInTaskbar=false;
        MinimizeBox=false;MaximizeBox=false;Font=UiTheme.FontBody;
        BackColor=SystemInformation.HighContrast?SystemColors.Window:UiTheme.PageBackground;
        ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:UiTheme.TextPrimary;
        var body=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Padding=new Padding(16) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for(int i=0;i<6;i++)body.RowStyles.Add(new RowStyle(i==3?SizeType.Percent:SizeType.AutoSize,i==3?100:0));
        var heading=new Label { AutoSize=true,Font=UiTheme.FontHeading,Text=T("Select containers","Επιλογή containers") };
        var note=new Label { AutoSize=true,MaximumSize=new Size(680,0),Text=T(
            "Create a saved layout from container metadata and file references. No files are moved or copied. The active layout stays unchanged.",
            "Δημιουργία αποθηκευμένης διάταξης από στοιχεία containers και αναφορές αρχείων. Δεν μετακινούνται ούτε αντιγράφονται αρχεία. Η ενεργή διάταξη παραμένει ίδια.") };
        var name=new TextBox { Name="container-workspace-name",Dock=DockStyle.Fill,MaxLength=80,
            PlaceholderText=T("New workspace name","Όνομα νέας διάταξης"),AccessibleName=T("Workspace name","Όνομα διάταξης") };
        var list=new ListView { Name="container-workspace-items",Dock=DockStyle.Fill,View=System.Windows.Forms.View.Details,
            CheckBoxes=true,FullRowSelect=true,HideSelection=false,MultiSelect=false,
            AccessibleName=T("Containers to include","Containers προς συμπερίληψη"),
            BackColor=SystemInformation.HighContrast?SystemColors.Window:UiTheme.Surface,ForeColor=ForeColor };
        list.Columns.Add(T("Container","Container"),270);list.Columns.Add(T("References","Αναφορές"),120);list.Columns.Add(T("State","Κατάσταση"),170);
        foreach(var candidate in candidates)
        {
            int count=candidate.Items.Count+candidate.Tabs.Sum(t=>t.Items.Count);
            var row=new ListViewItem(new[]{string.IsNullOrWhiteSpace(candidate.Title)?"Container":candidate.Title,
                count.ToString(),candidate.Hidden?T("Hidden","Κρυμμένο"):T("Visible","Ορατό")}){Tag=candidate,Checked=candidate.Id==selectedId};
            list.Items.Add(row);
        }
        var summary=new Label { Name="container-workspace-summary",AutoSize=true,AccessibleName=T("Selection summary","Σύνοψη επιλογής") };
        var actions=new FlowLayoutPanel { Dock=DockStyle.Fill,AutoSize=true,WrapContents=true,FlowDirection=FlowDirection.RightToLeft };
        var cancel=new Button { Name="container-workspace-cancel",Text=T("Cancel","Ακύρωση"),AutoSize=true,DialogResult=DialogResult.Cancel };
        var create=new Button { Name="container-workspace-create",Text=T("Create workspace","Δημιουργία διάταξης"),AutoSize=true };
        var all=new Button { Text=T("All","Όλα"),AutoSize=true };
        var none=new Button { Text=T("None","Κανένα"),AutoSize=true };
        actions.Controls.AddRange([cancel,create,none,all]);
        Container[] Selection()=>list.Items.Cast<ListViewItem>().Where(x=>x.Checked).Select(x=>(Container)x.Tag!).ToArray();
        void RefreshSummary()
        {
            var chosen=Selection();
            int references=chosen.Sum(c=>c.Items.Count+c.Tabs.Sum(t=>t.Items.Count));
            summary.Text=T("Selected: ","Επιλεγμένα: ")+chosen.Length+"/"+candidates.Count+
                T("   ·   Saved references: ","   ·   Αποθηκευμένες αναφορές: ")+references;
            create.Enabled=chosen.Length is >0 and <=300 && !string.IsNullOrWhiteSpace(name.Text);
        }
        list.ItemChecked+=(_,_)=>RefreshSummary();
        name.TextChanged+=(_,_)=>RefreshSummary();
        all.Click+=(_,_)=>{list.BeginUpdate();try{foreach(ListViewItem row in list.Items)row.Checked=true;}finally{list.EndUpdate();}RefreshSummary();};
        none.Click+=(_,_)=>{list.BeginUpdate();try{foreach(ListViewItem row in list.Items)row.Checked=false;}finally{list.EndUpdate();}RefreshSummary();};
        create.Click+=(_,_)=>{
            if(!create.Enabled)return;
            var ids=Selection().Select(c=>c.Id).ToArray();
            var digest=ContainerHost.WorkspaceCopyDigest(candidates,ids);
            if(digest==null)return;
            SelectedIds=ids;WorkspaceName=name.Text.Trim();ReviewDigest=digest;DialogResult=DialogResult.OK;
        };
        body.Controls.Add(heading,0,0);body.Controls.Add(note,0,1);body.Controls.Add(name,0,2);
        body.Controls.Add(list,0,3);body.Controls.Add(summary,0,4);body.Controls.Add(actions,0,5);
        body.ClientSizeChanged+=(_,_)=>note.MaximumSize=new Size(Math.Max(180,body.ClientSize.Width-body.Padding.Horizontal),0);
        Controls.Add(body);CancelButton=cancel;Shown+=(_,_)=>name.Focus();RefreshSummary();
    }
}
