using System;
using System.Drawing;
using System.Windows.Forms;
using UiTheme = MotionDesk.UI.WidgetTheme;

namespace MotionDesk.Widgets;

// Actual native notification card; no listener or OS action is created here.
internal sealed class NotificationCard : Panel
{
    private readonly Label _title, _body, _time;
    private readonly Button _dismiss;
    private bool _arranging;
    internal NotificationCard(string app, string body, string time, Font titleFont, Font bodyFont, string dismissLabel, Action dismiss)
    {
        Name = "notification-card";
        Margin = new Padding(0,0,0,6);
        DoubleBuffered = true;
        _title = new Label { Name="notification-title", Text=app, AutoEllipsis=true, Font=titleFont, UseMnemonic=false, TextAlign=ContentAlignment.MiddleLeft };
        _body = new Label { Name="notification-body", Text=body, AutoEllipsis=true, Font=bodyFont, UseMnemonic=false };
        _time = new Label { Name="notification-time", Text=time, AutoEllipsis=true, Font=bodyFont, UseMnemonic=false };
        _dismiss = new Button { Name="notification-dismiss", Text="×", AccessibleName=dismissLabel, Font=titleFont,
            FlatStyle=FlatStyle.Flat, UseVisualStyleBackColor=false, TabStop=true, UseMnemonic=false };
        _dismiss.Click += (_,_)=>dismiss();
        Controls.AddRange(new Control[]{_title,_body,_time,_dismiss});
        SizeChanged += (_,_)=>Arrange();
        DpiChangedAfterParent += (_,_)=>Arrange();
        ApplyTheme();
        Arrange();
    }
    internal void ApplyTheme()
    {
        BackColor=UiTheme.Surface;
        _title.ForeColor=UiTheme.TextPrimary;
        _body.ForeColor=UiTheme.TextPrimary;
        _time.ForeColor=UiTheme.TextSecondary;
        _dismiss.BackColor=UiTheme.Surface;
        _dismiss.ForeColor=UiTheme.TextPrimary;
        _dismiss.FlatAppearance.BorderColor=UiTheme.Border;
        _dismiss.FlatAppearance.MouseOverBackColor=UiTheme.SurfaceHover;
        Invalidate(true);
    }
    private void Arrange()
    {
        if(_arranging||IsDisposed)return;
        _arranging=true;
        try
        {
            int pad=LogicalToDeviceUnits(8), button=LogicalToDeviceUnits(28);
            int header=Math.Max(button,_title.Font.Height+4);
            int w=Math.Max(1,ClientSize.Width-2*pad);
            _dismiss.Bounds=new Rectangle(Math.Max(pad,ClientSize.Width-pad-button),pad,button,button);
            _title.Bounds=new Rectangle(pad,pad,Math.Max(1,w-button-pad),header);
            int lines=Math.Max(1,_body.Font.Height);
            int measured=TextRenderer.MeasureText(_body.Text,_body.Font,new Size(w,lines*4),
                TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding).Height;
            int bodyHeight=Math.Clamp(measured+4,lines+4,lines*4+4);
            _body.Bounds=new Rectangle(pad,pad+header+4,w,bodyHeight);
            _time.Bounds=new Rectangle(pad,_body.Bottom+4,w,_time.Font.Height+4);
            int height=_time.Bottom+pad;
            if(Height!=height)Height=height;
        }
        finally{_arranging=false;}
    }
}
