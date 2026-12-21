using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>Staged edits only; StartStudioPreferences remains the sole persistence owner.</summary>
internal sealed class StartPinReviewDialog : AppDialog
{
    private readonly string[] _original;
    private readonly List<string> _staged;
    private readonly Dictionary<string,StartStudioPreferences.Shortcut> _indexed;
    internal string[] RequestedOrder => _staged.ToArray();
    private static string T(string en,string el)=>MainWindow.StudioText(en,el);

    internal StartPinReviewDialog(string[] expected,IEnumerable<StartStudioPreferences.Shortcut> indexed)
    {
        _original=expected.ToArray();_staged=expected.ToList();
        _indexed=indexed.GroupBy(x=>x.Path,StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
        Name="start-pin-review";Text=T("Organize Start pins","Οργάνωση καρφιτσωμένων");
        StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(780,500);MinimumSize=new Size(560,400);
        AutoScaleMode=AutoScaleMode.Dpi;ShowInTaskbar=false;MinimizeBox=false;MaximizeBox=false;
        Font=UiTheme.FontBody;BackColor=SystemInformation.HighContrast?SystemColors.Window:UiTheme.PageBackground;
        ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:UiTheme.TextPrimary;
        var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Padding=new Padding(16)};
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for(int i=0;i<6;i++)body.RowStyles.Add(new RowStyle(i==2?SizeType.Percent:SizeType.AutoSize,i==2?100:0));
        var heading=new Label{AutoSize=true,Text=T("Pinned shortcuts","Καρφιτσωμένες συντομεύσεις"),Font=UiTheme.FontHeading};
        var note=new Label{AutoSize=true,MaximumSize=new Size(720,0),Text=T(
            "Review the complete saved order, including shortcuts absent from the current index. Changes apply only when saved.",
            "Έλεγξε ολόκληρη την αποθηκευμένη σειρά, μαζί με συντομεύσεις εκτός ευρετηρίου. Οι αλλαγές εφαρμόζονται μόνο με αποθήκευση.")};
        var list=new ListView{Name="start-pin-list",Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,
            HeaderStyle=ColumnHeaderStyle.Nonclickable,BackColor=SystemInformation.HighContrast?SystemColors.Window:UiTheme.Surface,
            ForeColor=ForeColor,AccessibleName=T("Saved pin order","Αποθηκευμένη σειρά καρφιτσωμένων")};
        list.Columns.Add("#",48);list.Columns.Add(T("Application","Εφαρμογή"),245);list.Columns.Add(T("Group","Ομάδα"),150);
        list.Columns.Add(T("Index status","Κατάσταση ευρετηρίου"),155);
        var detail=new TextBox{Name="start-pin-path",ReadOnly=true,Dock=DockStyle.Fill,AccessibleName=T("Selected shortcut path","Διαδρομή επιλεγμένης συντόμευσης")};
        var summary=new Label{Name="start-pin-summary",AutoSize=true};
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,WrapContents=true};
        Button Btn(string id,string label)=>new(){Name=id,Text=label,AutoSize=true};
        var up=Btn("start-pin-up",T("↑ Move up","↑ Πάνω"));
        var down=Btn("start-pin-down",T("↓ Move down","↓ Κάτω"));
        var remove=Btn("start-pin-remove",T("Unpin","Ξεκαρφίτσωμα"));
        var reset=Btn("start-pin-reset",T("Undo all changes","Αναίρεση αλλαγών"));
        var save=Btn("start-pin-save",T("Save","Αποθήκευση"));
        var cancel=Btn("start-pin-cancel",T("Cancel","Ακύρωση"));cancel.DialogResult=DialogResult.Cancel;
        buttons.Controls.AddRange([up,down,remove,reset,save,cancel]);
        int Selection()=>list.SelectedIndices.Count==1?list.SelectedIndices[0]:-1;
        void UpdateActions()
        {
            int index=Selection();bool changed=!_original.SequenceEqual(_staged,StringComparer.OrdinalIgnoreCase);
            up.Enabled=index>0;down.Enabled=index>=0&&index<_staged.Count-1;remove.Enabled=index>=0;
            reset.Enabled=save.Enabled=changed;
            detail.Text=index>=0&&index<_staged.Count?_staged[index]:"";
            int missing=_staged.Count(x=>!_indexed.ContainsKey(x));
            summary.Text=T("Pins: ","Καρφιτσωμένα: ")+_staged.Count+
                T("   ·   Not indexed: ","   ·   Εκτός ευρετηρίου: ")+missing+
                T("   ·   Removed: ","   ·   Αφαιρέθηκαν: ")+(_original.Length-_staged.Count)+
                (changed?T("   ·   Unsaved changes","   ·   Μη αποθηκευμένες αλλαγές"):T("   ·   No changes","   ·   Χωρίς αλλαγές"));
        }
        void Rebuild(int selected)
        {
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                for(int i=0;i<_staged.Count;i++)
                {
                    string path=_staged[i];_indexed.TryGetValue(path,out var entry);
                    list.Items.Add(new ListViewItem(new[]{(i+1).ToString(),entry?.Name??Path.GetFileNameWithoutExtension(path),
                        entry?.Group??"—",entry==null?T("Not indexed","Εκτός ευρετηρίου"):T("Indexed","Στο ευρετήριο")}));
                }
                if(selected>=0 && list.Items.Count>0)
                {
                    var item=list.Items[Math.Min(selected,list.Items.Count-1)];item.Selected=true;item.Focused=true;item.EnsureVisible();
                }
            }
            finally{list.EndUpdate();}
            UpdateActions();
        }
        void Move(int offset)
        {
            int index=Selection();if(index<0)return;
            if(StartStudioPreferences.MovePin(_staged,_staged[index],offset))Rebuild(index+offset);
        }
        up.Click+=(_,_)=>Move(-1);down.Click+=(_,_)=>Move(1);
        remove.Click+=(_,_)=>{int index=Selection();if(index>=0){_staged.RemoveAt(index);Rebuild(index);}};
        reset.Click+=(_,_)=>{_staged.Clear();_staged.AddRange(_original);Rebuild(0);};
        save.Click+=(_,_)=>{
            if(!save.Enabled)return;
            StartStudioPreferences.ReviewPinOrder(_original,_original,_staged);
            DialogResult=DialogResult.OK;
        };
        list.SelectedIndexChanged+=(_,_)=>UpdateActions();
        list.KeyDown+=(_,e)=>{if(e.Control && e.KeyCode is Keys.Up or Keys.Down){Move(e.KeyCode==Keys.Up?-1:1);e.SuppressKeyPress=true;}};
        list.ClientSizeChanged+=(_,_)=>{
            int width=Math.Max(530,list.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-4);
            list.Columns[1].Width=width*42/100;list.Columns[2].Width=width*23/100;
            list.Columns[3].Width=Math.Max(125,width-list.Columns[0].Width-list.Columns[1].Width-list.Columns[2].Width);
        };
        body.ClientSizeChanged+=(_,_)=>note.MaximumSize=new Size(Math.Max(180,body.ClientSize.Width-body.Padding.Horizontal),0);
        body.Controls.Add(heading,0,0);body.Controls.Add(note,0,1);body.Controls.Add(list,0,2);
        body.Controls.Add(detail,0,3);body.Controls.Add(summary,0,4);body.Controls.Add(buttons,0,5);
        Controls.Add(body);CancelButton=cancel;Shown+=(_,_)=>{Rebuild(0);list.Focus();};Rebuild(-1);
    }
}
