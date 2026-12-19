using System.Globalization;
using MotionDesk.Services;

namespace MotionDesk.UI;

internal sealed class WindhawkReviewedSettingsForm:Form
{
    private readonly NativeShellThemeBridge.ReviewedSetting[] _specs;
    private readonly ComboBox _key=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=420,AccessibleName="Reviewed setting"};
    private readonly ComboBox _choice=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=360,AccessibleName="Replacement value"};
    private readonly NumericUpDown _number=new(){Width=130,AccessibleName="Replacement integer"};
    private readonly CheckBox _replaceUnsupported=new(){AutoSize=true,Text="Explicitly replace unsupported current value / Ρητή αντικατάσταση μη υποστηριζόμενης τιμής"};
    private readonly Label _status=new(){AutoSize=true,MaximumSize=new Size(620,0),AccessibleName="Provider value and backup"};
    private readonly Label _validation=new(){AutoSize=true,MaximumSize=new Size(620,0),AccessibleName="Replacement validation"};
    private readonly ProgressBar _activity=new(){Width=420,Height=7,Visible=false,Style=ProgressBarStyle.Blocks,AccessibleName="Provider operation / Εργασία παρόχου"};
    private readonly Button _read=new(){AutoSize=true,Text="Read / Ανάγνωση"};
    private readonly Button _apply=new(){AutoSize=true,Text="Apply / Εφαρμογή"};
    private readonly Button _restore=new(){AutoSize=true,Text="Restore original / Επαναφορά"};
    private string? _observed,_original,_reviewedProfile;
    private bool _busy,_initializing,_supported,_canWrite;
    private NativeShellThemeBridge.ReviewedSetting Spec=>_specs[_key.SelectedIndex];

    internal WindhawkReviewedSettingsForm(string id,string? selectedKey=null)
    {
        _specs=NativeShellThemeBridge.ReviewedSettings.Where(x=>x.Id==id).ToArray();
        if(_specs.Length==0)throw new ArgumentException("No reviewed settings.");
        Text="Windhawk — Reviewed settings / Ελεγμένες ρυθμίσεις";
        ClientSize=new Size(680,390);MinimumSize=new Size(540,330);
        StartPosition=FormStartPosition.CenterParent;AutoScaleMode=AutoScaleMode.Dpi;Font=UiTheme.FontBody;
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(12),AutoScroll=true};
        panel.Controls.Add(new Label{AutoSize=true,MaximumSize=new Size(620,0),Text="Only reviewed keys / Μόνο ελεγμένα κλειδιά. The installed provider must report the expected scalar type. Read the actual value before changing it."});
        _key.Items.AddRange(_specs.Select(s=>(object)(s.Label+"  ["+s.Key+"]")).ToArray());
        panel.Controls.Add(_key);panel.Controls.Add(_choice);panel.Controls.Add(_number);
        panel.Controls.Add(_replaceUnsupported);panel.Controls.Add(_validation);
        var actions=new FlowLayoutPanel{AutoSize=true,WrapContents=true};actions.Controls.Add(_read);actions.Controls.Add(_apply);actions.Controls.Add(_restore);
        panel.Controls.Add(actions);panel.Controls.Add(_activity);panel.Controls.Add(_status);Controls.Add(panel);
        void FitRows()
        {
            int room=Math.Max(1,panel.ClientSize.Width-panel.Padding.Horizontal-SystemInformation.VerticalScrollBarWidth-10);
            _key.Width=Math.Min(room,Math.Max(1,420*DeviceDpi/96));
            _choice.Width=Math.Min(room,Math.Max(1,360*DeviceDpi/96));
            _activity.Width=_key.Width;
            actions.MaximumSize=new Size(room,0);
            foreach(Control item in panel.Controls)
                if(item is Label or CheckBox)item.MaximumSize=new Size(room,0);
        }
        panel.ClientSizeChanged+=(_,_)=>FitRows();DpiChanged+=(_,_)=>FitRows();FitRows();
        _key.SelectedIndexChanged+=(_,_)=>SelectKey();
        _choice.SelectedIndexChanged+=(_,_)=>UpdateButtons();
        _number.ValueChanged+=(_,_)=>UpdateButtons();
        _replaceUnsupported.CheckedChanged+=(_,_)=>UpdateButtons();
        _read.Click+=async (_,_)=>await Read();
        _apply.Click+=async (_,_)=>await Write(false);_restore.Click+=async (_,_)=>await Write(true);
        FormClosing+=(_,e)=>{if(_busy&&e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        _key.SelectedIndex=Math.Max(0,Array.FindIndex(_specs,s=>s.Key==selectedKey));
    }

    private void SelectKey()
    {
        _initializing=true;
        try
        {
            _observed=_original=_reviewedProfile=null;_supported=_canWrite=false;_replaceUnsupported.Checked=false;
            _status.Text="Read current setting / Ανάγνωση ρύθμισης";
            var s=Spec;_number.Visible=s.Kind=="Integer";_choice.Visible=!_number.Visible;
            if(_number.Visible)
            {
                _number.Minimum=s.Min;_number.Maximum=s.Max;
                _number.Increment=s.Key=="volumeChangeStep"?2:1;_number.Value=s.Min;
            }
            else
            {
                _choice.Items.Clear();_choice.Items.AddRange(s.Choices.Cast<object>().ToArray());
                _choice.SelectedIndex=-1;
            }
        }
        finally{_initializing=false;UpdateButtons();}
    }

    private string? RequestedValue()=>Spec.Kind=="Integer"
        ?decimal.ToInt32(_number.Value).ToString(CultureInfo.InvariantCulture)
        :_choice.SelectedItem as string;

    private bool CanEdit=>!_busy&&_canWrite&&_observed!=null&&(_supported||_replaceUnsupported.Checked);

    private void UpdateButtons()
    {
        if(_initializing||IsDisposed||_key.SelectedIndex<0)return;
        _key.Enabled=_read.Enabled=!_busy;
        bool animate=_busy&&SystemInformation.IsMenuAnimationEnabled&&!SystemInformation.HighContrast;
        _activity.Style=animate?ProgressBarStyle.Marquee:ProgressBarStyle.Blocks;
        _activity.MarqueeAnimationSpeed=animate?35:0;
        _activity.Visible=_busy;
        // Reduced motion still gets an explicit busy indicator without animation.
        if(!animate)_activity.Value=_busy?100:0;
        _replaceUnsupported.Visible=_observed!=null&&!_supported;
        _replaceUnsupported.Enabled=!_busy&&_canWrite&&_replaceUnsupported.Visible;
        _number.Enabled=_choice.Enabled=CanEdit;
        string? value=RequestedValue();
        bool valid=value!=null&&NativeShellThemeBridge.IsReviewedReplacement(Spec.Id,Spec.Key,value);
        _apply.Enabled=CanEdit&&valid&&value!=_observed;
        _restore.Enabled=!_busy&&_canWrite&&_observed!=null&&_original!=null&&_original!=_observed;
        _validation.Text=_observed==null?"Read before editing / Διαβάστε πριν την αλλαγή":
            !_supported&&!_replaceUnsupported.Checked?"Current value is outside reviewed bounds. It will not be replaced automatically.":
            !valid?"Choose a valid reviewed replacement / Επιλέξτε έγκυρη τιμή":
            value==_observed?"No change / Καμία αλλαγή":
            "New value / Νέα τιμή: "+value;
    }

    private async Task Read()
    {
        if(_busy||IsDisposed)return;
        _busy=true;_observed=_original=_reviewedProfile=null;_supported=_canWrite=false;_replaceUnsupported.Checked=false;
        _status.Text="Reading provider / Ανάγνωση παρόχου…";UpdateButtons();
        try
        {
            var s=Spec;var admission=await Task.Run(()=>NativeShellThemeBridge.InspectTarget(s.Id));
            if(IsDisposed)return;
            if(!admission.CanReviewOriginal)throw new InvalidOperationException(admission.Detail);
            var v=await NativeShellThemeBridge.ReadReviewedSetting(s.Id,s.Key);
            if(IsDisposed)return;
            _initializing=true;
            try
            {
                _observed=v.Current;_original=v.Original;_reviewedProfile=v.Profile;_canWrite=admission.CanWrite;
                _supported=NativeShellThemeBridge.IsReviewedReplacement(s.Id,s.Key,v.Current);
                if(s.Kind=="Integer")
                    _number.Value=_supported?int.Parse(v.Current,CultureInfo.InvariantCulture):s.Min;
                else _choice.SelectedIndex=_supported?Array.IndexOf(s.Choices,v.Current):-1;
            }
            finally{_initializing=false;}
            _status.Text="Current / Τρέχουσα: "+v.Current+" · Original backup / Αντίγραφο: "+(v.Original??"not yet saved");
            if(!_supported)_status.Text+=Environment.NewLine+"Outside the reviewed editing range; the provider value is preserved.";
            if(!_canWrite)_status.Text+=Environment.NewLine+"Read-only / Μόνο ανάγνωση: "+admission.Detail;
        }
        catch(Exception ex){if(!IsDisposed){_observed=_original=_reviewedProfile=null;_supported=false;_status.Text=ex.Message;}}
        finally{_busy=false;if(!IsDisposed)UpdateButtons();}
    }

    private async Task Write(bool restore)
    {
        if(_busy||!_canWrite||_observed==null||_reviewedProfile==null||IsDisposed)return;
        var s=Spec;string? requested=restore?null:RequestedValue();
        if(restore)
        {
            if(_original==null||_original==_observed)return;
        }
        else if(!CanEdit||requested==null||requested==_observed||
            !NativeShellThemeBridge.IsReviewedReplacement(s.Id,s.Key,requested))return;
        string expected=_observed,target=restore?_original!:requested!;
        string? original=_original,profile=_reviewedProfile;
        if(MessageBox.Show(this,(restore?"Restore backed-up original / Επαναφορά: ":"Change / Αλλαγή: ")+
            s.Key+Environment.NewLine+_observed+" → "+target,Text,MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        _busy=true;_status.Text=restore?"Restoring backup / Επαναφορά αντιγράφου…":"Applying reviewed value / Εφαρμογή ελεγμένης τιμής…";UpdateButtons();
        try
        {
            await NativeShellThemeBridge.WriteReviewedSetting(s.Id,s.Key,expected,requested,restore,original,profile);
            _busy=false;await Read();
        }
        catch(Exception ex){_observed=_original=_reviewedProfile=null;_supported=false;if(!IsDisposed){_replaceUnsupported.Checked=false;_status.Text=ex.Message+Environment.NewLine+"Read again before changing any value.";}}
        finally{_busy=false;if(!IsDisposed)UpdateButtons();}
    }
}
