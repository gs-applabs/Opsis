using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MotionDesk.UI;

// Selection painting only. Native radio grouping, keyboard navigation,
// accessibility and dropdown mechanics remain owned by WinForms.
internal sealed class EraRadioButton : RadioButton
{
    private string _era="Opsis";
    internal void SetProfile(string era,bool high)
    {
        _era=high?"Native":era;
        FlatStyle=FlatStyle.Standard;
        if(EraClassicControlArt.Supports(_era))Padding=new Padding(3,2,2,2);
        else Padding=Padding.Empty;
        Invalidate();
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);Invalidate();}
    protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
    protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    internal static void DrawGlyph(Graphics g,Rectangle bounds,string era,bool selected,EraClassicControlArt.State state)
    {
        if(bounds.Width<7||bounds.Height<7)return;
        var saved=g.Save();
        try
        {
            bool xp=era=="XP",disabled=state==EraClassicControlArt.State.Disabled;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var ring=new RectangleF(bounds.X+.5f,bounds.Y+.5f,bounds.Width-1,bounds.Height-1);
            Color edge=disabled?Color.FromArgb(173,178,181):xp?Color.FromArgb(0,60,116):state==EraClassicControlArt.State.Hover?Color.FromArgb(60,127,177):Color.FromArgb(128,140,151);
            Color fill=disabled?Color.FromArgb(238,237,229):state==EraClassicControlArt.State.Pressed?Color.FromArgb(199,224,237):Color.White;
            using(var face=new LinearGradientBrush(ring,fill,Color.FromArgb(255,Math.Max(0,fill.R-15),Math.Max(0,fill.G-12),Math.Max(0,fill.B-8)),90f))g.FillEllipse(face,ring);
            using(var border=new Pen(edge))g.DrawEllipse(border,ring);
            if(state==EraClassicControlArt.State.Hover&&xp)
            {
                var inner=ring;inner.Inflate(-1.6f,-1.6f);
                using var hot=new Pen(Color.FromArgb(255,179,42),1.2f);g.DrawEllipse(hot,inner);
            }
            if(selected)
            {
                var dot=ring;dot.Inflate(-ring.Width*.28f,-ring.Height*.28f);
                using var mark=new SolidBrush(disabled?Color.FromArgb(161,161,146):xp?Color.FromArgb(22,146,23):Color.FromArgb(46,102,159));
                g.FillEllipse(mark,dot);
            }
        }
        finally{g.Restore(saved);}
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(!EraClassicControlArt.Supports(_era)||SystemInformation.HighContrast){base.OnPaint(e);return;}
        bool hot=ClientRectangle.Contains(PointToClient(Cursor.Position));
        var state=!Enabled?EraClassicControlArt.State.Disabled:hot&&Capture&&(MouseButtons&MouseButtons.Left)!=0?EraClassicControlArt.State.Pressed:hot?EraClassicControlArt.State.Hover:EraClassicControlArt.State.Normal;
        e.Graphics.Clear(Parent?.BackColor??BackColor);
        int side=Math.Min(Height-2,(_era=="XP"?16:13)*DeviceDpi/96);
        if(side<=0)return;
        var glyph=new Rectangle(1,(Height-side)/2,side,side);
        DrawGlyph(e.Graphics,glyph,_era,Checked,state);
        var label=new Rectangle(glyph.Right+4,0,Math.Max(1,Width-glyph.Right-4),Height);
        TextRenderer.DrawText(e.Graphics,Text,Font,label,Enabled?Color.Black:Color.FromArgb(161,161,146),TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        if(Focused&&ShowFocusCues&&label.Width>4)ControlPaint.DrawFocusRectangle(e.Graphics,label);
    }
}

internal sealed class EraListComboBox : ComboBox
{
    private string _era="Opsis";
    internal void SetProfile(string era,bool high)
    {
        _era=high?"Native":era;
        bool historical=EraClassicControlArt.Supports(_era)&&DropDownStyle==ComboBoxStyle.DropDownList;
        DrawMode=historical?DrawMode.OwnerDrawFixed:DrawMode.Normal;
        if(historical)ItemHeight=Math.Max(16*DeviceDpi/96,Font.Height+4);
        Invalidate();
    }
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if(!EraClassicControlArt.Supports(_era)||SystemInformation.HighContrast||DrawMode!=DrawMode.OwnerDrawFixed)
        {base.OnDrawItem(e);return;}
        bool disabled=!Enabled||(e.State&DrawItemState.Disabled)!=0;
        bool selected=(e.State&DrawItemState.Selected)!=0;
        bool edit=(e.State&DrawItemState.ComboBoxEdit)!=0;
        Color back=disabled?Color.FromArgb(201,199,186):selected&&!edit?(_era=="XP"?Color.FromArgb(49,106,197):Color.FromArgb(204,232,255)):Color.White;
        Color ink=disabled?Color.FromArgb(161,161,146):selected&&!edit&&_era=="XP"?Color.White:Color.Black;
        using(var fill=new SolidBrush(back))e.Graphics.FillRectangle(fill,e.Bounds);
        if(e.Index>=0&&e.Index<Items.Count)
            TextRenderer.DrawText(e.Graphics,GetItemText(Items[e.Index]),Font,Rectangle.Inflate(e.Bounds,-2,0),ink,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
        if((e.State&DrawItemState.Focus)!=0)ControlPaint.DrawFocusRectangle(e.Graphics,e.Bounds,ink,back);
    }
}
