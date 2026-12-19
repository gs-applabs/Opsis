using MotionDesk.Services;

namespace MotionDesk.UI;

// On-demand, ordinary own-process window. No capture, foreign window
// mutation or long-running rendering. HRESULT is not visual certification.
internal sealed class AeroNativeMaterialSample : Form
{
    private readonly Label _status;
    private readonly ComboBox _material=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=145};
    private readonly NumericUpDown _extent=new(){Minimum=24,Maximum=120,Value=68,Width=70};
    private readonly Panel _body;
    private bool _refreshing;
    internal AeroNativeMaterialSample()
    {
        Text=WindowsAeroEffects.Brand+" — DWM material";
        StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(560,330);
        MinimumSize=new Size(420,300);ShowInTaskbar=false;AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        BackColor=Color.Black;
        _body=new Panel{Dock=DockStyle.Fill,BackColor=UiTheme.Surface,Padding=new Padding(16)};
        _material.Items.AddRange(new object[]{"Acrylic","Mica","Solid"});_material.SelectedIndex=0;
        var controls=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true};
        controls.Controls.Add(new Label{AutoSize=true,Text="Material / Υλικό"});controls.Controls.Add(_material);
        controls.Controls.Add(new Label{AutoSize=true,Text="Frame / Πλαίσιο (DIP)"});controls.Controls.Add(_extent);
        _status=new Label{Dock=DockStyle.Fill,ForeColor=UiTheme.TextPrimary,Text="DWM material request pending."};
        var close=new Button{Dock=DockStyle.Bottom,Height=35,Text="Close / Κλείσιμο",DialogResult=DialogResult.OK};
        _body.Controls.Add(_status);_body.Controls.Add(controls);_body.Controls.Add(close);
        Controls.Add(_body);AcceptButton=close;CancelButton=close;
        Tag="opsis-skip";
        _material.SelectedIndexChanged+=(_,_)=>RequestMaterial();
        _extent.ValueChanged+=(_,_)=>RequestMaterial();
        DpiChanged+=(_,_)=>RequestMaterial();
        Shown+=(_,_)=>RequestMaterial();
        Activated+=(_,_)=>RequestMaterial();
    }
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);if(Visible&&_status!=null)RequestMaterial();}
    protected override void OnSystemColorsChanged(EventArgs e){base.OnSystemColorsChanged(e);if(IsHandleCreated&&_status!=null)RequestMaterial();}
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // Composition, theme and user policy can change while the sample is open.
        if(m.Msg is 0x031E or 0x031A or 0x001A && _status!=null&&IsHandleCreated&&!IsDisposed&&!Disposing)RequestMaterial();
    }
    private void RequestMaterial()
    {
        if(!IsHandleCreated||IsDisposed||Disposing||_refreshing||_status==null)return;
        _refreshing=true;
        try
        {
        int top=Math.Max(1,(int)Math.Round((double)_extent.Value*DeviceDpi/96));
        Padding=new Padding(0,top,0,0);
        WindowsAeroEffects.FrameResult result;
        if(_material.SelectedIndex==2)
        {
            WindowsAeroEffects.TryExtendFrame(Handle,0);GlassBlur.TryApplySystemBackdrop(Handle,1);
            result=new(false,"Solid comparison selected / Συμπαγής εμφάνιση");
        }
        else result=WindowsAeroEffects.RequestOwnFrame(Handle,_material.SelectedIndex==0?3:2,top);
        BackColor=result.Accepted?Color.Black:SystemInformation.HighContrast?SystemColors.Control:UiTheme.Surface;
        _body.BackColor=SystemInformation.HighContrast?SystemColors.Window:UiTheme.Surface;
        _status.ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:UiTheme.TextPrimary;
        var host=WindowsAeroEffects.ObserveHost();
        string composition=host.Composition switch{true=>"On",false=>"Off",_=>"Unknown"};
        string color=host.Colorization is Color observed?$"#{observed.ToArgb():X8}":"Unknown";
        _status.Text=result.Detail+"\nWindows build "+host.Build+" · DWM "+composition+" · Color "+color+"\n\n"+(result.Accepted?
            "Compare the exposed top frame against the actual desktop. DWM readback is not proof of visual translucency. / Συγκρίνετε το πραγματικό πλαίσιο· η ανάγνωση DWM δεν πιστοποιεί τη διαφάνεια.":
            "Solid fallback; no original Vista/7 compositor is emulated. / Συμπαγής εναλλακτική εμφάνιση.");
        Invalidate(true);
        }
        finally{_refreshing=false;}
    }
}
