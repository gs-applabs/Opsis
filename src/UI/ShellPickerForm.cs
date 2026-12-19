using MotionDesk.Services;

namespace MotionDesk.UI;

internal sealed class ShellPickerForm : Form
{
    internal static bool Open(Form owner)
    {
        using var form=new ShellPickerForm();
        return form.ShowDialog(owner)==DialogResult.OK;
    }

    internal ShellPickerForm()
    {
        Text="Shell Picker / Επιλογή Shell";
        StartPosition=FormStartPosition.CenterParent;
        Size=new Size(900,600); MinimumSize=new Size(700,470);
        AutoScaleMode=AutoScaleMode.Dpi; Font=UiTheme.FontBody;
        var layout=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=5, Padding=new Padding(16) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var current=new Label { AutoSize=true, MaximumSize=new Size(820,0),AccessibleName="Saved shell and service state / Κατάσταση Shell" };
        string UpdateStatus()
        {
            string saved;
            try
            {
                saved=ShellPicker.Current();
                var enabled=AppSettings.Load().ReplaceWindowsTaskbar;
                var state=!enabled?"Native requested / Ζητήθηκαν εγγενή Windows":
                    MotionDesk.Widgets.ReplacementTaskbar.ActivityDemand
                    ?"Companion service scheduled / Προγραμματισμένη υπηρεσία"
                    :"Companion requested, service stopped / Ζητήθηκε, υπηρεσία ανενεργή";
                current.Text="Saved / Αποθηκευμένο: "+saved+" · "+state+
                    (enabled?" · Start shortcut: "+MotionDesk.Widgets.ReplacementTaskbar.StartShortcutStatus:"");
                string recovery=ShellPickerRuntimeJournal.Describe();
                if(recovery.Length>0)current.Text+=Environment.NewLine+recovery;
            }
            catch(Exception ex){saved="Unavailable";current.Text="Unavailable / Μη διαθέσιμο: "+ex.Message;}
            return saved;
        }
        var saved=UpdateStatus();
        var detail=new Label { AutoSize=true, MaximumSize=new Size(560,0), Text="One choice coordinates the OPSIS Start menu, Start button, window and Explorer appearance, taskbar and all saved monitor visual profiles. Pins and placement are preserved. Native Windows stays available. / Μία επιλογή συντονίζει τις εμφανίσεις Start, κουμπιού Έναρξης, παραθύρων, Explorer και γραμμής εργασιών. Διατηρούνται καρφιτσώματα και θέση." };
        var list=new ListBox { Dock=DockStyle.Fill, AccessibleName="Shell profile / Προφίλ Shell" };
        list.Items.AddRange(ShellPicker.Names);
        list.SelectedItem=saved;
        var preview=new Label { AutoSize=true, MaximumSize=new Size(820,0),AccessibleName="Selected shell recipe / Επιλεγμένο προφίλ" };
        var picture=new ShellProfilePreview { Dock=DockStyle.Fill };
        var choices=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=2, RowCount=1, Margin=new Padding(0,8,0,8) };
        choices.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        choices.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,34)); choices.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,66));
        choices.Controls.Add(list,0,0); choices.Controls.Add(picture,1,0);
        var apply=new Button { AutoSize=true, Text="Apply shell / Εφαρμογή Shell", Enabled=false };
        var dependencies=new Button {AutoSize=true,Text="Review dependencies / Έλεγχος εξαρτήσεων"};
        var refreshRecovery=new Button{AutoSize=true,Text="Refresh recovery / Ανανέωση ανάκτησης",AccessibleName="Refresh shell recovery status"};
        dependencies.Click+=(_,_)=>{
            if(list.SelectedItem is not string name)return;
            try
            {
                var entries=ShellPicker.InspectDependencies(name);
                using var dialog=new Form{Text="Shell dependencies / Εξαρτήσεις",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(780,450),Font=UiTheme.FontBody};
                dialog.AutoScaleMode=AutoScaleMode.Dpi;dialog.MinimumSize=new Size(500,300);
                var grid=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,
                    AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells,
                    SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,AccessibleName="Shell dependency review / Έλεγχος εξαρτήσεων"};
                grid.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
                grid.Columns.Add("Surface","Surface");grid.Columns.Add("State","State");grid.Columns.Add("Advice","Required action");
                grid.Columns[2].FillWeight=230;
                foreach(var entry in entries)
                {
                    int row=grid.Rows.Add(entry.Surface,entry.State,entry.Advice);
                    if(entry.Blocking)grid.Rows[row].Cells[1].Value="⚠ "+entry.State;
                }
                var close=new Button{Dock=DockStyle.Bottom,Height=35,Text="Close / Κλείσιμο",DialogResult=DialogResult.OK};
                dialog.Controls.Add(grid);dialog.Controls.Add(close);dialog.AcceptButton=close;dialog.CancelButton=close;
                dialog.ShowDialog(this);
            }
            catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}
        };
        var cancel=new Button { AutoSize=true, Text="Cancel / Άκυρο", DialogResult=DialogResult.Cancel };
        var actions=new FlowLayoutPanel { AutoSize=true, AutoSizeMode=AutoSizeMode.GrowAndShrink, WrapContents=true, Dock=DockStyle.Fill };
        actions.Controls.Add(apply);actions.Controls.Add(dependencies);actions.Controls.Add(refreshRecovery);actions.Controls.Add(cancel);
        void Describe()
        {
            var recovery=ShellPickerRuntimeJournal.Inspect();
            dependencies.Enabled=list.SelectedItem is string;
            apply.Enabled=list.SelectedItem is string selected&&ShellTransitionAdmission.CanSelect(selected==ShellPicker.Names[0],recovery.Clear,recovery.Active);
            picture.Selection=list.SelectedItem as string;
            picture.AccessibleDescription=list.SelectedItem is string chosen
                ?"Schematic, not a live desktop / Σχηματική προεπισκόπηση: "+chosen
                :"Choose a profile / Επιλέξτε προφίλ";
            preview.Text=list.SelectedItem is not string name ? "Choose a profile / Επίλεξε προφίλ" :
                name==ShellPicker.Names[0] ? "Disable OPSIS companion taskbar; keep saved native settings and acknowledge an interrupted picker transition. / Επιστροφή στην εγγενή γραμμή Windows χωρίς αυτόματη επαναφορά αντιγράφων." :
                DescribeRecipe(ShellPicker.For(name));
            if(recovery.Detail.Length>0)preview.Text+=Environment.NewLine+recovery.Detail;
        }
        list.SelectedIndexChanged+=(_,_)=>Describe();
        refreshRecovery.Click+=(_,_)=>{UpdateStatus();Describe();};
        apply.Click+=(_,_) =>
        {
            if(list.SelectedItem is not string name) return;
            var recovery=ShellPickerRuntimeJournal.Inspect();
            if(!ShellTransitionAdmission.CanSelect(name==ShellPicker.Names[0],recovery.Clear,recovery.Active))
            {UpdateStatus();Describe();return;}
            if(MessageBox.Show(this,"Apply "+name+" to the shared shell settings? / Εφαρμογή του προφίλ σε όλες τις κοινές ρυθμίσεις Shell;",Text,
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            apply.Enabled=false;
            try
            {
                bool handoff=ShellPicker.CanResolveOwnedConflicts(name);
                if(handoff&&MessageBox.Show(this,
                    "The selected companion requires disabling the conflicting OPSIS native Start/Taskbar styling and gestures. A Recovery Hub backup will be saved. No external provider is changed. Continue?\n\nΗ μετάβαση απαιτεί απενεργοποίηση των ανταγωνιστικών εγγενών ρυθμίσεων OPSIS, με αντίγραφο ανάκτησης. Δεν αλλάζει κανένας εξωτερικός πάροχος.",
                    Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){Describe();return;}
                ShellPicker.Apply(name,handoff); DialogResult=DialogResult.OK; Close();
            }
            catch(Exception ex) { UpdateStatus(); MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Error); Describe(); }
        };
        layout.Controls.Add(current,0,0); layout.Controls.Add(detail,0,1); layout.Controls.Add(choices,0,2);
        layout.Controls.Add(preview,0,3); layout.Controls.Add(actions,0,4); Controls.Add(layout);
        // Use the real DPI-adjusted client width, not fixed 820px label limits.
        void FitText()
        {
            var width=Math.Max(1,layout.ClientSize.Width-layout.Padding.Horizontal-12);
            foreach(var label in new[]{current,detail,preview})
                if(label.MaximumSize.Width!=width)label.MaximumSize=new Size(width,0);
        }
        layout.SizeChanged+=(_,_)=>FitText();
        DpiChanged+=(_,_)=>FitText();
        FitText();
        AcceptButton=apply; CancelButton=cancel; Describe();
    }
    private static string DescribeRecipe(ShellPicker.Recipe r) =>
        "Start: "+r.Menu+" · Button: "+r.Button+" · Windows/Explorer: "+r.Chrome+" · Taskbar: "+r.BarStyle+" / "+r.Alignment+
        " · "+r.Thickness+" DIP · Task View: "+(r.TaskView?"On":"Off")+" · Thumbnails: "+r.Thumbnail+
        (r.Name=="Windows 8" ? " · Windows 8.1-inspired Start button and work-area tile screen / Εμφάνιση 8.1 (όχι το αυθεντικό Start 8.0)" :
            r.Name=="Windows 11" ? " · Windows 11 23H2-inspired companion (not native Start)" : "");
}
