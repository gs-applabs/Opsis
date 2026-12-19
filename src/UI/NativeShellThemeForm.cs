using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

internal sealed class NativeShellThemeForm : Form
{
    private readonly ComboBox _target = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 };
    private readonly ComboBox _theme = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360 };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(460,0),AccessibleName="Current value and original backup / Τρέχουσα τιμή και αντίγραφο" };
    private readonly Button _read = new() { AutoSize = true, Text = "Read current / Ανάγνωση" };
    private readonly Button _apply = new() { AutoSize = true, Text = "Apply / Εφαρμογή" };
    private readonly Button _restore = new() { AutoSize = true, Text = "Restore original / Επαναφορά" };
    private string? _observed,_original,_reviewedProfile;
    private readonly CheckBox _replaceUnknown=new(){AutoSize=true,Text="Explicitly replace unlisted value / Ρητή αντικατάσταση άγνωστης τιμής"};
    private NativeShellThemeBridge.ProviderStatus? _provider;
    private readonly Label _providerStatus=new(){AutoSize=true,MaximumSize=new Size(480,0),AccessibleName="Provider status / Κατάσταση παρόχου"};
    private readonly Button _inspect=new(){AutoSize=true,Text="Inspect provider / Έλεγχος παρόχου"};
    private readonly Button _review=new(){AutoSize=true,Text="Current / default settings · Τρέχουσες / προεπιλεγμένες"};
    private readonly Button _options=new(){AutoSize=true,Enabled=false,Text="Dynamic choices / Δυναμικές επιλογές"};
    private readonly Button _typed=new(){AutoSize=true,Enabled=false,Text="Reviewed settings / Ελεγμένες ρυθμίσεις"};
    private bool _working;
    private NativeShellThemeBridge.Target Selected => NativeShellThemeBridge.Targets[_target.SelectedIndex];

    public NativeShellThemeForm()
    {
        Text = "Opsis — Native Shell settings (optional Windhawk provider)";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(640, 520);
        AutoScaleMode=AutoScaleMode.Dpi;Font=UiTheme.FontBody;
        MinimumSize = new Size(500, 350);
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(12) };
        Controls.Add(panel);
        panel.Controls.Add(new Label { AutoSize = true, MaximumSize=new Size(460,0),
            Text = "Experimental external-provider adapter. Requires compatible Windhawk CLI and the corresponding installed, enabled mod. No mod is installed or enabled automatically. Native appearance changes are performed by Windhawk, not an Opsis hook." });
        _target.Items.AddRange(NativeShellThemeBridge.Targets.Select(x => (object)x.Label).ToArray());
        _target.AccessibleName="Reviewed mod / Ελεγμένο mod";_theme.AccessibleName="Replacement theme / Νέα εμφάνιση";
        panel.Controls.Add(_target); panel.Controls.Add(_theme);panel.Controls.Add(_replaceUnknown);panel.Controls.Add(_inspect);panel.Controls.Add(_providerStatus);
        var buttons = new FlowLayoutPanel { AutoSize = true, Width = 460, WrapContents = true };
        buttons.Controls.Add(_read); buttons.Controls.Add(_apply); buttons.Controls.Add(_restore);buttons.Controls.Add(_review);buttons.Controls.Add(_options);buttons.Controls.Add(_typed); panel.Controls.Add(buttons);
        panel.Controls.Add(_status);
        void FitRows()
        {
            int room=Math.Max(1,panel.ClientSize.Width-panel.Padding.Horizontal-SystemInformation.VerticalScrollBarWidth-10);
            _target.Width=Math.Min(room,Math.Max(1,420*DeviceDpi/96));
            _theme.Width=Math.Min(room,Math.Max(1,360*DeviceDpi/96));
            buttons.MaximumSize=new Size(room,0);
            foreach(Control item in panel.Controls)
                if(item is Label or CheckBox)item.MaximumSize=new Size(room,0);
        }
        panel.ClientSizeChanged+=(_,_)=>FitRows();DpiChanged+=(_,_)=>FitRows();FitRows();
        _target.SelectedIndexChanged += async (_, _) =>
        {
            _observed=_original=_reviewedProfile=null;_provider=null;_replaceUnknown.Checked=false;
            _read.Enabled=_review.Enabled=_apply.Enabled = _restore.Enabled = false;
            _providerStatus.Text="Provider status not inspected. Setting key: "+Selected.Key;
            _theme.Items.Clear();
            foreach (var item in Selected.Themes) _theme.Items.Add(item == "" ? "(None)" : item);
            _theme.SelectedIndex = -1;
            _status.Text = "Read the currently installed theme before applying.";
            if(Visible)await Inspect();
        };
        _theme.SelectedIndexChanged+=(_,_)=>{if(_target.SelectedIndex>=0)UpdateAdmission();};
        _replaceUnknown.CheckedChanged+=(_,_)=>{if(_target.SelectedIndex>=0)UpdateAdmission();};
        _target.SelectedIndex = 0;UpdateAdmission();
        _inspect.Click+=async (_,_)=>await Inspect();
        _review.Click+=async (_,_)=>await ReviewSettings();
        _options.Click+=async (_,_)=>await ReviewChoices();
        _typed.Click+=(_,_)=>{using var f=new WindhawkReviewedSettingsForm(Selected.Id);f.ShowDialog(this);_observed=_original=_reviewedProfile=null;_replaceUnknown.Checked=false;UpdateAdmission();};
        Shown+=async (_,_)=>await Inspect();
        FormClosing += (_, e) => { if (!_target.Enabled && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
        _read.Click += async (_, _) => await Run();
        _apply.Click += async (_, _) =>
        {
            if(!_apply.Enabled||_theme.SelectedIndex<0||_observed==null||_reviewedProfile==null)return;
            var target = Selected; var theme = target.Themes[_theme.SelectedIndex];
            var expected = _observed;var original=_original;var profile=_reviewedProfile;
            if (MessageBox.Show(this, "Change only the selected setting in the existing Windhawk mod?"+Environment.NewLine+expected+" → "+theme+Environment.NewLine+"Its original value is backed up; all other settings are preserved.", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            await Run(()=>NativeShellThemeBridge.WriteReviewedTheme(target.Id,theme,expected,original,profile,false));
        };
        _restore.Click += async (_, _) =>
        {
            if(!_restore.Enabled||_observed==null||_original==null||_reviewedProfile==null)return;
            var target=Selected;var expected=_observed;var original=_original;var profile=_reviewedProfile;
            if(MessageBox.Show(this,"Restore the reviewed original value?"+Environment.NewLine+expected+" → "+original,Text,MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
                await Run(()=>NativeShellThemeBridge.WriteReviewedTheme(target.Id,null,expected,original,profile,true));
        };
        if (NativeShellThemeBridge.FindCli() == null)
        {
            _status.Text = "Compatible installed CLI not detected. Native style adapter is unavailable.";
            _read.Enabled = _review.Enabled = _apply.Enabled = _restore.Enabled = false;
        }
    }

    private void UpdateAdmission()
    {
        _inspect.Enabled=_target.Enabled=!_working;
        bool reviewed=_observed!=null&&_reviewedProfile!=null;
        bool unknown=reviewed&&!Selected.Themes.Contains(_observed!,StringComparer.Ordinal);
        _replaceUnknown.Visible=unknown;
        _replaceUnknown.Enabled=unknown&&!_working&&_provider?.CanWrite==true;
        _theme.Enabled=!_working&&reviewed&&_provider?.CanWrite==true&&(!unknown||_replaceUnknown.Checked);
        _review.Enabled=_options.Enabled=!_working&&_provider?.CanRead==true;
        _read.Enabled=!_working&&_provider?.CanReviewOriginal==true;
        _typed.Enabled=!_working&&_provider?.CanReviewOriginal==true&&NativeShellThemeBridge.ReviewedSettings.Any(s=>s.Id==Selected.Id);
        _apply.Enabled=_theme.Enabled&&_theme.SelectedIndex>=0&&Selected.Themes[_theme.SelectedIndex]!=_observed;
        _restore.Enabled=!_working&&_provider?.CanWrite==true&&reviewed&&_original!=null&&_original!=_observed;
    }

    private async Task Inspect()
    {
        if(_working||IsDisposed)return;
        _working=true;_provider=null;_observed=_original=_reviewedProfile=null;_replaceUnknown.Checked=false;UpdateAdmission();
        string id=Selected.Id;
        try
        {
            _providerStatus.Text="Inspecting installed provider…";
            var result=await Task.Run(()=>NativeShellThemeBridge.InspectTarget(id));
            if(IsDisposed)return;
            _provider=result;
            string access=result.CanWrite?"Reviewed edits available / Ελεγμένες αλλαγές":result.CanRead?"Read-only / Μόνο ανάγνωση":"Inventory only / Μόνο απογραφή";
            _providerStatus.Text="Windhawk "+result.Version+" · "+result.TargetState+"\n"+access+"\nSetting: "+Selected.Key+"\n"+result.Detail;
        }
        catch(Exception ex){if(!IsDisposed)_providerStatus.Text=ex.Message;}
        finally{_working=false;if(!IsDisposed)UpdateAdmission();}
    }

    private async Task ReviewChoices()
    {
        if(_working||IsDisposed||_provider?.CanRead!=true)return;
        _working=true;UpdateAdmission();
        string id=Selected.Id;
        try
        {
            var choices=await NativeShellThemeBridge.ReadDynamicChoices(id);
            if(IsDisposed)return;
            using var dialog=new Form{Text="Windhawk — Dynamic choices / Δυναμικές επιλογές",StartPosition=FormStartPosition.CenterParent,
                ClientSize=new Size(780,450),MinimumSize=new Size(500,300),Font=UiTheme.FontBody};
            var grid=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
                AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,RowHeadersVisible=false};
            foreach(var c in new[]{"Setting path","Value","Label"})grid.Columns.Add(c,c);
            foreach(var choice in choices)grid.Rows.Add(choice.Key,choice.Value,choice.Label);
            var info=new Label{Dock=DockStyle.Top,Height=48,Text=choices.Count==0?
                "No dynamic choices reported by the selected mod. / Δεν αναφέρθηκαν δυναμικές επιλογές.":
                "Provider-reported choices (read only). Review dependent settings in Windhawk before making changes."};
            var close=new Button{Dock=DockStyle.Bottom,Height=35,Text="Close / Κλείσιμο",DialogResult=DialogResult.OK};
            dialog.Controls.Add(grid);dialog.Controls.Add(info);dialog.Controls.Add(close);dialog.AcceptButton=close;
            dialog.ShowDialog(this);
        }
        catch(Exception ex){if(!IsDisposed)_status.Text=ex.Message;}
        finally{_working=false;if(!IsDisposed)UpdateAdmission();}
    }

    private async Task ReviewSettings()
    {
        if(_working||IsDisposed||_provider?.CanRead!=true)return;
        _working=true;UpdateAdmission();
        string id=Selected.Id;
        try
        {
            var entries=await NativeShellThemeBridge.ReadSettingReview(id);
            if(IsDisposed)return;
            using var dialog=new Form{Text="Windhawk — settings review / Έλεγχος ρυθμίσεων",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(850,460),MinimumSize=new Size(550,300),Font=UiTheme.FontBody};
            var grid=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
                AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,RowHeadersVisible=false,MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,
                AccessibleName="Current and default Windhawk settings / Τρέχουσες και προεπιλεγμένες ρυθμίσεις"};
            foreach(var column in new[]{"Key","Type","Current","Default","State"})grid.Columns.Add(column,column);
            foreach(var value in entries)
            {
                int row=grid.Rows.Add(value.Key,value.Type,value.Current,value.Default,
                    (value.Differs?"Changed":"Default")+(value.Editable&&_provider?.CanReviewOriginal==true?" · Reviewed key":" · Read only"));
                // The row may move when the user sorts a column. Never map a
                // visible row index back to the original unsorted array.
                grid.Rows[row].Tag=value.Key;
            }
            void OpenReviewedRow(int row)
            {
                if(row<0||row>=grid.Rows.Count||grid.Rows[row].Tag is not string key)return;
                var entry=entries.SingleOrDefault(x=>x.Key==key);
                if(_provider?.CanReviewOriginal!=true||entry==null||!entry.Editable||!NativeShellThemeBridge.ReviewedSettings.Any(s=>s.Id==id&&s.Key==key))return;
                using var reviewed=new WindhawkReviewedSettingsForm(id,key);
                reviewed.ShowDialog(dialog);
                dialog.DialogResult=DialogResult.Retry;
                dialog.Close();
            }
            grid.CellDoubleClick+=(_,e)=>OpenReviewedRow(e.RowIndex);
            grid.KeyDown+=(_,e)=>{
                if(e.Modifiers!=Keys.None||e.KeyCode!=Keys.Enter||grid.CurrentRow==null)return;
                e.Handled=true;e.SuppressKeyPress=true;OpenReviewedRow(grid.CurrentRow.Index);
            };
            var info=new Label{Dock=DockStyle.Top,Height=64,Text="Read-only comparison. Double-click or press Enter on a reviewed scalar to open its guarded editor, then read the live value. Theme keys use the main editor. Other settings remain in Windhawk."};
            var close=new Button{Dock=DockStyle.Bottom,Height=35,Text="Close / Κλείσιμο",DialogResult=DialogResult.OK};
            dialog.Controls.Add(grid);dialog.Controls.Add(info);dialog.Controls.Add(close);dialog.AcceptButton=close;
            if(dialog.ShowDialog(this)==DialogResult.Retry)
            {
                _observed=_original=_reviewedProfile=null;_replaceUnknown.Checked=false;
                _status.Text="Settings comparison may have changed. Read again before editing.";
            }
        }
        catch(Exception ex){if(!IsDisposed)_status.Text=ex.Message;}
        finally{_working=false;if(!IsDisposed)UpdateAdmission();}
    }

    private async Task Run(Func<Task<string>>? operation=null)
    {
        if(_working||IsDisposed)return;
        _working=true;UpdateAdmission();
        try
        {
            if(operation!=null)await operation();
            var admission=await Task.Run(()=>NativeShellThemeBridge.InspectTarget(Selected.Id));
            if(IsDisposed)return;
            _provider=admission;
            if(!admission.CanReviewOriginal)throw new InvalidOperationException(admission.Detail);
            var review=await NativeShellThemeBridge.ReadThemeReview(Selected.Id);
            if(IsDisposed)return;
            _observed=review.Current;_original=review.Original;_reviewedProfile=review.Profile;
            _replaceUnknown.Checked=false;
            _theme.SelectedIndex=Array.IndexOf(Selected.Themes,review.Current);
            _status.Text="Current / Τρέχουσα: "+(review.Current==""?"(None)":review.Current)+Environment.NewLine+
                "Original backup / Αντίγραφο: "+(review.Original==null?"not yet saved":review.Original==""?"(None)":review.Original)+
                (_theme.SelectedIndex<0?Environment.NewLine+"Unlisted value preserved; explicit replacement required.":"");
        }
        catch(Exception ex){_observed=_original=_reviewedProfile=null;if(!IsDisposed){_replaceUnknown.Checked=false;_status.Text=ex.Message;}}
        finally
        {
            if (!IsDisposed)
            {
                _working=false;UpdateAdmission();
            }
        }
    }
}
