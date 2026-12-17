using MotionDesk.Services;

namespace MotionDesk.UI;

internal sealed class WindhawkReviewedSettingsForm:Form
{
    private readonly NativeShellThemeBridge.ReviewedSetting[] _specs;
    private readonly ComboBox _key=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=360};
    private readonly ComboBox _choice=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=280};
    private readonly NumericUpDown _number=new(){Width=100};
    private readonly Label _status=new(){AutoSize=true,MaximumSize=new Size(500,0)};
    private readonly Button _read=new(){AutoSize=true,Text="Read / Ανάγνωση"};
    private readonly Button _apply=new(){AutoSize=true,Text="Apply / Εφαρμογή"};
    private readonly Button _restore=new(){AutoSize=true,Text="Restore original / Επαναφορά"};
    private string? _observed,_original;
    private bool _busy;
    private NativeShellThemeBridge.ReviewedSetting Spec=>_specs[_key.SelectedIndex];
    internal WindhawkReviewedSettingsForm(string id)
    {
        _specs=NativeShellThemeBridge.ReviewedSettings.Where(x=>x.Id==id).ToArray();
        if(_specs.Length==0)throw new ArgumentException("No reviewed settings.");
        Text="Windhawk — Reviewed settings";ClientSize=new Size(560,320);StartPosition=FormStartPosition.CenterParent;
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(12),AutoScroll=true};
        panel.Controls.Add(new Label{AutoSize=true,MaximumSize=new Size(500,0),Text="Only reviewed keys. The installed provider must report the expected scalar type. Read the actual value before changing it."});
        _key.Items.AddRange(_specs.Select(s=>(object)s.Label).ToArray());panel.Controls.Add(_key);panel.Controls.Add(_choice);panel.Controls.Add(_number);
        var actions=new FlowLayoutPanel{AutoSize=true};actions.Controls.Add(_read);actions.Controls.Add(_apply);actions.Controls.Add(_restore);
        panel.Controls.Add(actions);panel.Controls.Add(_status);Controls.Add(panel);
        _key.SelectedIndexChanged+=(_,_)=>SelectKey();
        _read.Click+=async (_,_)=>await Read();
        _apply.Click+=async (_,_)=>await Write(false);_restore.Click+=async (_,_)=>await Write(true);
        FormClosing+=(_,e)=>{if(_busy&&e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        _key.SelectedIndex=0;
    }
    private void SelectKey()
    {
        _observed=_original=null;_status.Text="Read current setting / Ανάγνωση ρύθμισης";
        var s=Spec;_number.Visible=s.Kind=="Integer";_choice.Visible=!_number.Visible;
        if(_number.Visible){_number.Minimum=s.Min;_number.Maximum=s.Max;_number.Increment=s.Key=="volumeChangeStep"?2:1;_number.Value=s.Min;}
        else{_choice.Items.Clear();_choice.Items.AddRange(s.Choices.Cast<object>().ToArray());_choice.SelectedIndex=0;}
        UpdateButtons();
    }
    private void UpdateButtons()
    {
        _key.Enabled=_read.Enabled=!_busy;_number.Enabled=_choice.Enabled=!_busy&&_observed!=null;
        _apply.Enabled=!_busy&&_observed!=null;_restore.Enabled=!_busy&&_observed!=null&&_original!=null;
    }
    private async Task Read()
    {
        if(_busy)return;_busy=true;_observed=_original=null;UpdateButtons();
        try
        {
            var s=Spec;var v=await NativeShellThemeBridge.ReadReviewedSetting(s.Id,s.Key);
            if(IsDisposed)return;_observed=v.Current;_original=v.Original;
            if(s.Kind=="Integer"&&int.TryParse(v.Current,out int n)&&n>=s.Min&&n<=s.Max)_number.Value=n;
            else if(s.Kind!="Integer"&&s.Choices.Contains(v.Current))_choice.SelectedItem=v.Current;
            _status.Text="Current: "+v.Current+" · Original backup: "+(v.Original??"not yet saved");
        }
        catch(Exception ex){if(!IsDisposed)_status.Text=ex.Message;}
        finally{_busy=false;if(!IsDisposed)UpdateButtons();}
    }
    private async Task Write(bool restore)
    {
        if(_busy||_observed==null)return;
        var s=Spec;string? requested=restore?null:s.Kind=="Integer"?decimal.ToInt32(_number.Value).ToString(System.Globalization.CultureInfo.InvariantCulture):_choice.SelectedItem as string;
        if(MessageBox.Show(this,restore?"Restore the backed-up original setting?":"Change "+s.Key+" to "+requested+"?",Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        _busy=true;UpdateButtons();
        try
        {
            await NativeShellThemeBridge.WriteReviewedSetting(s.Id,s.Key,_observed,requested,restore);
            _busy=false;await Read();
        }
        catch(Exception ex){_observed=null;if(!IsDisposed)_status.Text=ex.Message;}
        finally{_busy=false;if(!IsDisposed)UpdateButtons();}
    }
}
