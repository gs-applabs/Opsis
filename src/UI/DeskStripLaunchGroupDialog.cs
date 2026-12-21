namespace MotionDesk.UI;

/// <summary>Staged ordered metadata. The DeskStrip owner still saves and launches groups.</summary>
internal sealed class DeskStripLaunchGroupDialog : AppDialog
{
    private static string T(string en,string el)=>MainWindow.StudioText(en,el);
    internal string RequestedName {get;private set;}="";
    internal string[] RequestedPaths {get;private set;}=[];
    internal static bool ValidSelection(string? existing,string name,int count,IEnumerable<string> groupNames)
    {
        var names=groupNames.ToArray();
        return name.Length is >=1 and <=80 && name==name.Trim() && !name.Any(char.IsControl) &&
            count is >=1 and <=50 && (existing!=null||names.Length<60) &&
            !names.Any(key=>key.Equals(name,StringComparison.OrdinalIgnoreCase)&&!key.Equals(existing,StringComparison.OrdinalIgnoreCase));
    }
    internal DeskStripLaunchGroupDialog(string? existing,IEnumerable<string> initial,IEnumerable<string> candidates,IReadOnlyList<string> groupNames)
    {
        var original=initial.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var pinned=candidates.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var pinnedSet=pinned.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ordered=original.Concat(pinned).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        Name="deskstrip-group-review";Text=T("Edit launch group","Επεξεργασία ομάδας εκκίνησης");
        StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(800,535);MinimumSize=new Size(590,420);
        AutoScaleMode=AutoScaleMode.Dpi;ShowInTaskbar=false;MinimizeBox=false;MaximizeBox=false;
        Font=UiTheme.FontBody;BackColor=SystemInformation.HighContrast?SystemColors.Window:UiTheme.PageBackground;
        ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:UiTheme.TextPrimary;
        var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,Padding=new Padding(16)};
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for(int i=0;i<7;i++)body.RowStyles.Add(new RowStyle(i==3?SizeType.Percent:SizeType.AutoSize,i==3?100:0));
        var heading=new Label{AutoSize=true,Font=UiTheme.FontHeading,Text=T("Launch order","Σειρά εκκίνησης")};
        var note=new Label{AutoSize=true,MaximumSize=new Size(740,0),Text=T(
            "Choose applications in launch order. Saved paths outside the current pin list are retained; availability is checked only by the existing launch action. Saving does not launch anything.",
            "Επίλεξε εφαρμογές στη σειρά εκκίνησης. Διατηρούνται αποθηκευμένες διαδρομές εκτός καρφιτσωμένων· η διαθεσιμότητα ελέγχεται κατά την υπάρχουσα εκκίνηση. Η αποθήκευση δεν εκκινεί τίποτα.")};
        var name=new TextBox{Name="deskstrip-group-name",Text=existing??"",MaxLength=80,Dock=DockStyle.Fill,PlaceholderText=T("Group name","Όνομα ομάδας"),AccessibleName=T("Group name","Όνομα ομάδας")};
        var list=new ListView{Name="deskstrip-group-items",Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,MultiSelect=false,CheckBoxes=true,HideSelection=false,
            BackColor=SystemInformation.HighContrast?SystemColors.Window:UiTheme.Surface,ForeColor=ForeColor,
            AccessibleName=T("Applications and launch order","Εφαρμογές και σειρά εκκίνησης")};
        list.Columns.Add("#",55);list.Columns.Add(T("Application","Εφαρμογή"),300);list.Columns.Add(T("Source","Προέλευση"),250);
        var detail=new TextBox{Name="deskstrip-group-path",Dock=DockStyle.Fill,ReadOnly=true,AccessibleName=T("Selected executable path","Διαδρομή επιλεγμένης εφαρμογής")};
        var summary=new Label{Name="deskstrip-group-summary",AutoSize=true,MaximumSize=new Size(740,0)};
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,WrapContents=true};
        Button Btn(string id,string label)=>new(){Name=id,Text=label,AutoSize=true};
        var up=Btn("deskstrip-group-up",T("↑ Move up","↑ Πάνω"));var down=Btn("deskstrip-group-down",T("↓ Move down","↓ Κάτω"));
        var reset=Btn("deskstrip-group-reset",T("Reset draft","Επαναφορά"));
        var save=Btn("deskstrip-group-save",T("Save group","Αποθήκευση ομάδας"));var cancel=Btn("deskstrip-group-cancel",T("Cancel","Ακύρωση"));cancel.DialogResult=DialogResult.Cancel;
        actions.Controls.AddRange([up,down,reset,save,cancel]);
        string[] Chosen()=>list.Items.Cast<ListViewItem>().Where(i=>i.Checked).Select(i=>(string)i.Tag!).ToArray();
        int Selected()=>list.SelectedIndices.Count==1?list.SelectedIndices[0]:-1;
        bool mutating=false,updating=false,refreshQueued=false;
        void UpdateState()
        {
            if(mutating||updating||IsDisposed||Disposing)return;
            updating=true;
            try
            {
            int order=0;
            foreach(ListViewItem item in list.Items)
            {
                string number=item.Checked?(++order).ToString():"—";
                if(item.Text!=number)item.Text=number;
            }
            int index=Selected();up.Enabled=index>0;down.Enabled=index>=0&&index<list.Items.Count-1;
            detail.Text=index>=0?(string)list.Items[index].Tag!:"";
            var count=Chosen().Length;save.Enabled=ValidSelection(existing,name.Text.Trim(),count,groupNames);
            summary.Text=T("Selected: ","Επιλεγμένες: ")+count+"/50 · "+
                T("Groups: ","Ομάδες: ")+groupNames.Count+"/60"+
                (save.Enabled?"":Environment.NewLine+T("Enter a unique name and select 1–50 applications within capacity.","Δώσε μοναδικό όνομα και επίλεξε 1–50 εφαρμογές εντός χωρητικότητας."));
            }
            finally{updating=false;}
        }
        // Native checkbox notifications may occur during item insertion and HWND
        // creation. Never enumerate or rewrite the native list in that callback.
        void QueueRefresh()
        {
            if(mutating||updating||refreshQueued||!IsHandleCreated||IsDisposed||Disposing)return;
            refreshQueued=true;
            try{BeginInvoke((Action)(()=>{refreshQueued=false;UpdateState();}));}
            catch(InvalidOperationException){refreshQueued=false;}
        }
        void Rebuild()
        {
            var selected=original.ToHashSet(StringComparer.OrdinalIgnoreCase);
            mutating=true;list.BeginUpdate();try
            {
                list.Items.Clear();int number=0;
                foreach(var path in ordered)
                {
                    bool isChecked=selected.Contains(path);
                    list.Items.Add(new ListViewItem(new[]{isChecked?(++number).ToString():"—",Path.GetFileNameWithoutExtension(path),
                        pinnedSet.Contains(path)?T("Pinned candidate","Καρφιτσωμένη"):T("Saved path","Αποθηκευμένη διαδρομή")})
                        {Tag=path,Checked=isChecked});
                }
            }finally{list.EndUpdate();mutating=false;}
            if(IsHandleCreated)QueueRefresh();else UpdateState();
        }
        void Move(int delta)
        {
            int from=Selected(),to=from+delta;if(from<0||to<0||to>=list.Items.Count)return;
            var item=list.Items[from];bool wasChecked=item.Checked;mutating=true;list.BeginUpdate();
            try{list.Items.RemoveAt(from);list.Items.Insert(to,item);item.Checked=wasChecked;item.Selected=true;item.Focused=true;item.EnsureVisible();}
            finally{list.EndUpdate();mutating=false;}UpdateState();
        }
        up.Click+=(_,_)=>Move(-1);down.Click+=(_,_)=>Move(1);
        reset.Click+=(_,_)=>{name.Text=existing??"";Rebuild();};
        name.TextChanged+=(_,_)=>UpdateState();list.ItemChecked+=(_,_)=>QueueRefresh();list.SelectedIndexChanged+=(_,_)=>QueueRefresh();
        save.Click+=(_,_)=>{UpdateState();if(!save.Enabled)return;RequestedName=name.Text.Trim();RequestedPaths=Chosen();DialogResult=DialogResult.OK;};
        body.ClientSizeChanged+=(_,_)=>note.MaximumSize=summary.MaximumSize=new Size(Math.Max(180,body.ClientSize.Width-body.Padding.Horizontal),0);
        body.Controls.Add(heading,0,0);body.Controls.Add(note,0,1);body.Controls.Add(name,0,2);body.Controls.Add(list,0,3);
        body.Controls.Add(detail,0,4);body.Controls.Add(summary,0,5);body.Controls.Add(actions,0,6);
        Controls.Add(body);CancelButton=cancel;Shown+=(_,_)=>{name.Focus();QueueRefresh();};Rebuild();
    }
}
