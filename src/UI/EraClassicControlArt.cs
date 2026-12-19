using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MotionDesk.UI;

// Authored geometry based on the 2001 XP visual guide and Win7 UX guide.
// Source and uncertainty notes: docs/R41-HISTORICAL-CONTROL-REFERENCES.md.
internal static class EraClassicControlArt
{
    internal enum State { Normal, Hover, Pressed, Disabled, Default }
    internal static bool Supports(string era)=>era is "XP" or "Vista" or "7";
    private static Color C(int rgb)=>Color.FromArgb((rgb>>16)&255,(rgb>>8)&255,rgb&255);
    private static GraphicsPath Rounded(RectangleF r,float radius)
    {
        var p=new GraphicsPath();
        float d=Math.Min(Math.Min(r.Width,r.Height),radius*2);
        if(d<=1){p.AddRectangle(r);return p;}
        p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
    }
    internal static void DrawButton(Graphics g,Rectangle bounds,string era,State state,bool toolbar,float scale)
    {
        if(bounds.Width<4||bounds.Height<4)return;
        bool xp=era=="XP";
        var saved=g.Save();
        try
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            if(toolbar&&state is State.Normal or State.Disabled)return;
            var r=new RectangleF(bounds.X+.5f,bounds.Y+.5f,bounds.Width-1,bounds.Height-1);
            using var outer=Rounded(r,(xp?1.5f:2.75f)*scale);
            int[] stops;
            Color border;
            if(xp)
            {
                stops=state switch
                {
                    State.Pressed=>new[]{0xC9C8BC,0xE2E0D7,0xE2E0D7,0xECEAE2},
                    State.Disabled=>new[]{0xF5F4EB,0xF2F1E8,0xF2F1E8,0xEBE9DF},
                    _=>new[]{0xFFFFFF,0xF5F4F0,0xEBE9DF,0xD6D3C8}
                };
                border=C(state==State.Disabled?0xC9C7BA:0x003C74);
            }
            else
            {
                stops=state switch
                {
                    State.Hover=>new[]{0xEAF6FD,0xD9F0FC,0xBEE6FD,0xA7D9F5},
                    State.Pressed=>new[]{0xC2E4F6,0xC2E4F6,0xABDAF3,0x90CBEB},
                    State.Disabled=>new[]{0xF4F4F4,0xF4F4F4,0xF4F4F4,0xF4F4F4},
                    _=>new[]{0xF3F3F3,0xEBEBEB,0xDDDDDD,0xCDCDCD}
                };
                border=C(state switch {State.Hover=>0x3C7FB1,State.Pressed=>0x2C628B,State.Disabled=>0xADB2B5,_=>0x707070});
            }
            using(var face=new LinearGradientBrush(r,C(stops[0]),C(stops[3]),90f))
            {
                face.InterpolationColors=new ColorBlend{Colors=Array.ConvertAll(stops,C),Positions=new[]{0f,.49f,.50f,1f}};
                g.FillPath(face,outer);
            }
            using(var stroke=new Pen(border,Math.Max(1f,scale)))g.DrawPath(stroke,outer);
            if(state!=State.Pressed&&r.Width>6*scale&&r.Height>6*scale)
            {
                var inset=r;inset.Inflate(-1.6f*scale,-1.6f*scale);
                using var ring=Rounded(inset,(xp?1f:1.75f)*scale);
                Color rim=xp&&state==State.Hover?C(0xFFB32A):state==State.Default?C(xp?0x78A9F5:0x04CCFF):Color.FromArgb(180,Color.White);
                using var pen=new Pen(rim,(state==State.Default||xp&&state==State.Hover?1.7f:1f)*scale);
                g.DrawPath(pen,ring);
            }
        }
        finally{g.Restore(saved);}
    }
    internal static void DrawCheck(Graphics g,Rectangle bounds,string era,State state,CheckState check)
    {
        if(bounds.Width<6||bounds.Height<6)return;
        bool xp=era=="XP";
        Color border=C(xp?(state==State.Disabled?0xC5C3B6:0x003C74):state switch{State.Hover=>0x3C7FB1,State.Pressed=>0x2C628B,State.Disabled=>0xADB2B5,_=>0x8E8F8F});
        Color fill=C(state==State.Disabled?0xF1F0E9:state==State.Pressed?(xp?0xDAD9CB:0xC2E4F6):state==State.Hover&&!xp?0xDEF9FA:0xFFFFFF);
        using var well=new SolidBrush(fill);g.FillRectangle(well,bounds);
        using var edge=new Pen(border);g.DrawRectangle(edge,bounds.X,bounds.Y,bounds.Width-1,bounds.Height-1);
        var inner=Rectangle.Inflate(bounds,-2,-2);
        if(state==State.Hover&&xp&&inner.Width>0&&inner.Height>0){using var hot=new Pen(C(0xFFB32A));g.DrawRectangle(hot,inner.X-1,inner.Y-1,inner.Width+1,inner.Height+1);}
        Color mark=C(state==State.Disabled?0xA1A192:xp?0x159A14:0x31347C);
        if(check==CheckState.Indeterminate&&inner.Width>0&&inner.Height>0){using var mixed=new SolidBrush(xp?mark:C(0x258BC4));g.FillRectangle(mixed,inner);}
        if(check==CheckState.Checked)
        {
            using var tick=new Pen(mark,Math.Max(1.5f,bounds.Width*.12f)){LineJoin=LineJoin.Round};
            g.DrawLines(tick,new PointF[]{new(bounds.X+bounds.Width*.23f,bounds.Y+bounds.Height*.50f),new(bounds.X+bounds.Width*.43f,bounds.Y+bounds.Height*.70f),new(bounds.X+bounds.Width*.80f,bounds.Y+bounds.Height*.25f)});
        }
    }
}

// Button interaction remains owned by WinForms. Only painting is replaced.
internal sealed class EraCommandButton : Button
{
    private string _era="Opsis";
    private bool _keyboardDown;
    internal bool ToolbarCommand {get;set;}
    internal void SetProfile(string era,bool high){_era=high?"Native":era;Invalidate();}
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);Invalidate();}
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);Invalidate();}
    protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Space){_keyboardDown=true;Invalidate();}}
    protected override void OnKeyUp(KeyEventArgs e){base.OnKeyUp(e);_keyboardDown=false;Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);_keyboardDown=false;Invalidate();}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        if(!EraModernControlArt.Any(_era)||SystemInformation.HighContrast){base.OnPaint(e);return;}
        bool hot=ClientRectangle.Contains(PointToClient(Cursor.Position));
        var state=!Enabled?EraClassicControlArt.State.Disabled:_keyboardDown||hot&&Capture&&(MouseButtons&MouseButtons.Left)!=0?EraClassicControlArt.State.Pressed:
            hot?EraClassicControlArt.State.Hover:FindForm()?.AcceptButton==this?EraClassicControlArt.State.Default:EraClassicControlArt.State.Normal;
        e.Graphics.Clear(Parent?.BackColor??BackColor);
        if(EraModernControlArt.Supports(_era))EraModernControlArt.Button(e.Graphics,ClientRectangle,_era,state,ToolbarCommand,DeviceDpi/96f);
        else EraClassicControlArt.DrawButton(e.Graphics,ClientRectangle,_era,state,ToolbarCommand,DeviceDpi/96f);
        var area=Rectangle.Inflate(ClientRectangle,-Math.Max(4,Padding.Horizontal/2),-2);
        if(area.Width<=0||area.Height<=0)return;
        if(Image!=null)
        {
            int side=Math.Min(area.Height,Math.Min(area.Width,Image.Width));
            var imageRect=new Rectangle(area.X,area.Y+(area.Height-side)/2,side,side);
            if(Enabled)e.Graphics.DrawImage(Image,imageRect);
            else {using var resized=new Bitmap(Image,side,side);ControlPaint.DrawImageDisabled(e.Graphics,resized,imageRect.X,imageRect.Y,BackColor);}
            int advance=side+4;area.X+=advance;area.Width-=advance;
        }
        Color ink=Enabled?Color.Black:Color.FromArgb(_era=="XP"?161:173,_era=="XP"?161:173,_era=="XP"?146:173);
        if(area.Width>0)TextRenderer.DrawText(e.Graphics,Text,Font,area,ink,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.HorizontalCenter|(UseMnemonic?TextFormatFlags.Default:TextFormatFlags.NoPrefix));
        if(Focused&&ShowFocusCues&&Width>8&&Height>8)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-4,-4));
    }
}

internal sealed class EraCheckBox : CheckBox
{
    private string _era="Opsis";
    internal void SetProfile(string era,bool high){_era=high?"Native":era;Invalidate();}
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);Invalidate();}
    protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
    protected override void OnCheckStateChanged(EventArgs e){base.OnCheckStateChanged(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        if(!EraModernControlArt.Any(_era)||SystemInformation.HighContrast){base.OnPaint(e);return;}
        bool hot=ClientRectangle.Contains(PointToClient(Cursor.Position));
        var state=!Enabled?EraClassicControlArt.State.Disabled:hot&&Capture&&(MouseButtons&MouseButtons.Left)!=0?EraClassicControlArt.State.Pressed:hot?EraClassicControlArt.State.Hover:EraClassicControlArt.State.Normal;
        e.Graphics.Clear(Parent?.BackColor??BackColor);
        int logicalSide=_era=="11"?20:_era=="XP"?16:13;
        int side=Math.Min(Height-2,Math.Max(logicalSide,logicalSide*DeviceDpi/96));
        if(side<=0)return;
        var glyph=new Rectangle(1,(Height-side)/2,side,side);
        if(EraModernControlArt.Supports(_era))EraModernControlArt.Check(e.Graphics,glyph,_era,state,CheckState);
        else EraClassicControlArt.DrawCheck(e.Graphics,glyph,_era,state,CheckState);
        var label=new Rectangle(glyph.Right+4,0,Math.Max(1,Width-glyph.Right-4),Height);
        TextRenderer.DrawText(e.Graphics,Text,Font,label,Enabled?Color.Black:Color.Gray,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        if(Focused&&ShowFocusCues&&label.Width>4)ControlPaint.DrawFocusRectangle(e.Graphics,label);
    }
}
