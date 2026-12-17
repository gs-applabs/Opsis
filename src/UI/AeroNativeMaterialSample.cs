using System.Runtime.InteropServices;
using MotionDesk.Services;

namespace MotionDesk.UI;

// On-demand, ordinary own-process window. No capture, foreign window
// mutation or long-running rendering. HRESULT is not visual certification.
internal sealed class AeroNativeMaterialSample : Form
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Margins {public int Left,Right,Top,Bottom;}
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr h,ref Margins margins);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
    private readonly Label _status;
    private readonly Panel _body;
    internal AeroNativeMaterialSample()
    {
        Text=WindowsAeroEffects.Brand+" — DWM Acrylic";
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(500,260);
        MinimumSize=new Size(360,220);ShowInTaskbar=false;
        BackColor=Color.Black;
        _body=new Panel{Dock=DockStyle.Fill,BackColor=UiTheme.Surface,Padding=new Padding(16)};
        var body=_body;
        _status=new Label{Dock=DockStyle.Fill,ForeColor=UiTheme.TextPrimary,Text="DWM material request pending."};
        var close=new Button{Dock=DockStyle.Bottom,Height=35,Text="Close / Κλείσιμο",DialogResult=DialogResult.OK};
        body.Controls.Add(_status);body.Controls.Add(close);
        Padding=new Padding(0,68,0,0);Controls.Add(body);AcceptButton=close;CancelButton=close;
        Tag="opsis-skip"; // no second styling/backdrop owner
        Shown+=(_,_)=>RequestMaterial();
        DpiChanged+=(_,_)=>{if(IsHandleCreated&&!IsDisposed)RequestMaterial();};
    }
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);if(Visible&&_status!=null)RequestMaterial();}
    protected override void OnSystemColorsChanged(EventArgs e){base.OnSystemColorsChanged(e);if(IsHandleCreated&&_status!=null)RequestMaterial();}
    private void RequestMaterial()
    {
        bool accepted=false;
        if(WindowsAeroEffects.MaterialPermitted)
        {
            try
            {
                var m=new Margins{Top=Math.Max(0,Padding.Top)};
                accepted=GlassBlur.TryApplySystemBackdrop(Handle,3)&&DwmExtendFrameIntoClientArea(Handle,ref m)>=0&&
                    DwmGetWindowAttribute(Handle,38,out int material,4)>=0&&material==3;
            }
            catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        }
        if(!accepted)
        {
            try{var empty=new Margins();DwmExtendFrameIntoClientArea(Handle,ref empty);GlassBlur.TryApplySystemBackdrop(Handle,1);}
            catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        }
        bool high=SystemInformation.HighContrast;
        _body.BackColor=high?SystemColors.Window:UiTheme.Surface;
        _status.ForeColor=high?SystemColors.WindowText:UiTheme.TextPrimary;
        BackColor=accepted?Color.Black:_body.BackColor;
        _status.Text=accepted?"DWM accepted Acrylic and frame extension. Actual appearance depends on Windows composition and client rendering. / Το DWM αποδέχτηκε το αίτημα Acrylic· η εμφάνιση εξαρτάται από τη σύνθεση των Windows.":
            "Native material unavailable or suspended. / Το εγγενές υλικό δεν είναι διαθέσιμο ή έχει ανασταλεί.";
    }
}
