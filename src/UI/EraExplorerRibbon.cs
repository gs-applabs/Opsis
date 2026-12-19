using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MotionDesk.UI;

// Historical 8/10 command organization. This is a companion subset, not
// the native Microsoft Ribbon framework or a claim of pixel fidelity.
internal sealed class EraExplorerRibbon : Panel
{
    private readonly TabControl _pages=new(){Dock=DockStyle.Fill,AccessibleName="Explorer commands / Εντολές Explorer"};
    private readonly FlowLayoutPanel _utility=new(){Dock=DockStyle.Bottom,Height=35,WrapContents=false,AutoScroll=true};
    private readonly FlowLayoutPanel _quick=new(){Dock=DockStyle.Top,Height=30,WrapContents=false,AutoScroll=true};
    private readonly Button _fold=new(){Text="Collapse / Σύμπτυξη",AutoSize=true,AccessibleName="Collapse ribbon"};
    private bool _collapsed;
    private readonly Dictionary<string,FlowLayoutPanel> _groups=new(StringComparer.Ordinal);
    private readonly Dictionary<string,TableLayoutPanel> _frames=new(StringComparer.Ordinal);
    private readonly Dictionary<string,Label> _captions=new(StringComparer.Ordinal);
    private string _era="8";
    private bool _high;
    internal static bool Supports(string era)=>era is "8" or "10";
    internal static string[] Groups(string page)=>page switch
    {
        "File"=>new[]{"Session","File tools"},
        "Home"=>new[]{"Clipboard","Organize","New","Open","Select"},
        "View"=>new[]{"Layout","Show/hide"},
        _=>Array.Empty<string>()
    };
    internal EraExplorerRibbon()
    {
        Dock=DockStyle.Fill;Height=150;MinimumSize=new Size(0,150);
        AccessibleName="Explorer Ribbon / Κορδέλα εντολών";
        foreach(string name in new[]{"File","Home","View"})
        {
            var page=new TabPage(name);
            var row=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true,WrapContents=false,Padding=new Padding(3),Margin=Padding.Empty};
            foreach(string group in Groups(name))
            {
                // Both retail Ribbon generations place group captions below the commands.
                var frame=new TableLayoutPanel{ColumnCount=1,RowCount=2,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(4,2,6,2),Margin=new Padding(2),AccessibleName=group};
                frame.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                frame.RowStyles.Add(new RowStyle(SizeType.AutoSize));frame.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var commands=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=false,Margin=Padding.Empty,Dock=DockStyle.Fill};
                var caption=new Label{Text=group,AutoSize=false,Height=20,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Margin=Padding.Empty};
                frame.Controls.Add(commands,0,0);frame.Controls.Add(caption,0,1);
                frame.Paint+=(_,e)=>{if(_high)return;using var pen=new Pen(Separator(_era));e.Graphics.DrawLine(pen,frame.Width-1,4,frame.Width-1,Math.Max(4,frame.Height-4));};
                _groups[group]=commands;_frames[group]=frame;_captions[group]=caption;row.Controls.Add(frame);
            }
            page.Controls.Add(row);_pages.TabPages.Add(page);
        }
        _pages.SelectedIndex=1;
        _pages.DrawItem+=(_,e)=>{
            if(e.Index<0||e.Index>=_pages.TabCount)return;
            DrawTab(e.Graphics,e.Bounds,_pages.TabPages[e.Index].Text,e.Index==_pages.SelectedIndex,_era,_pages.Font,_high);
            if((e.State&DrawItemState.Focus)!=0)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(e.Bounds,-3,-3));
        };
        _groups["Utility"]=_utility;
        _fold.Click+=(_,_)=>SetCollapsed(!_collapsed);
        _quick.Controls.Add(_fold);
        Controls.Add(_pages);Controls.Add(_utility);Controls.Add(_quick);_quick.BringToFront();_utility.BringToFront();
        SetCollapsed(false);
    }
    private static Color Separator(string era)=>era=="8"?Color.FromArgb(180,198,211):Color.FromArgb(211,211,211);
    internal static Color FileTabColor(string era)=>era=="8"?Color.FromArgb(0,114,198):Color.FromArgb(0,102,184);
    internal static void DrawTab(Graphics g,Rectangle bounds,string label,bool selected,string era,Font font,bool high=false)
    {
        if(bounds.Width<2||bounds.Height<2)return;
        bool file=label=="File";
        Color fill=high?(selected?SystemColors.Highlight:SystemColors.Control):file?FileTabColor(era):selected?Color.White:era=="8"?Color.FromArgb(241,246,250):Color.FromArgb(248,248,248);
        Color ink=high?(selected?SystemColors.HighlightText:SystemColors.ControlText):file?Color.White:Color.FromArgb(32,32,32);
        using(var brush=new SolidBrush(fill))g.FillRectangle(brush,bounds);
        if(selected&&!file&&!high){using var pen=new Pen(Separator(era));g.DrawLines(pen,new[]{new Point(bounds.Left,bounds.Bottom-1),new Point(bounds.Left,bounds.Top),new Point(bounds.Right-1,bounds.Top),new Point(bounds.Right-1,bounds.Bottom-1)});}
        TextRenderer.DrawText(g,label,font,Rectangle.Inflate(bounds,-3,0),ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
    }
    internal static int LayoutHeight(bool collapsed,int dpi)=>Math.Max(1,(collapsed?68:180)*dpi/96);
    internal void SetCollapsed(bool collapsed)
    {
        _collapsed=collapsed;
        _pages.Visible=!collapsed;
        _fold.Text=collapsed?"Expand / Ανάπτυξη":"Collapse / Σύμπτυξη";
        _fold.AccessibleName=_fold.Text;
        MinimumSize=new Size(0,LayoutHeight(collapsed,DeviceDpi));
        Height=MinimumSize.Height;
        Parent?.PerformLayout();
    }
    internal Button AddQuick(string text,Action invoke)
    {
        var b=new Button{Text=text,AutoSize=true,AccessibleName=text};
        b.Click+=(_,_)=>invoke();
        _quick.Controls.Add(b);return b;
    }
    internal void Attach(string group,params Control[] controls)
    {
        var target=_groups[group];
        foreach(var control in controls)target.Controls.Add(control);
    }
    internal void SetSelectionAvailable(bool available)
    {
        foreach(Control item in _groups["Select"].Controls)item.Enabled=available;
    }
    internal void SetProfile(string era,bool high)
    {
        _era=era;_high=high;
        _pages.DrawMode=high?TabDrawMode.Normal:TabDrawMode.OwnerDrawFixed;
        _pages.Font=EraShellTypography.Body(era);
        Color face=high?SystemColors.Control:era=="8"?Color.FromArgb(245,248,250):Color.FromArgb(250,250,250);
        Color ink=high?SystemColors.ControlText:Color.FromArgb(32,32,32);
        BackColor=face;ForeColor=ink;_utility.BackColor=face;_quick.BackColor=face;
        foreach(Control item in _quick.Controls)if(item is Button b)EraExplorerControls.Apply(b,era,high);
        _quick.Height=Math.Max(30,30*DeviceDpi/96);_utility.Height=Math.Max(35,35*DeviceDpi/96);
        SetCollapsed(_collapsed);
        foreach(TabPage page in _pages.TabPages){page.BackColor=face;page.ForeColor=ink;page.UseVisualStyleBackColor=false;}
        foreach(var frame in _frames.Values){frame.BackColor=face;frame.ForeColor=ink;}
        foreach(var caption in _captions.Values){caption.BackColor=face;caption.ForeColor=ink;caption.Height=Math.Max(20,20*DeviceDpi/96);caption.Font=EraShellTypography.Body(era);}
        foreach(var panel in _groups.Values)
        {
            panel.BackColor=face;
            foreach(Control item in panel.Controls)
            {
                if(item is Button button)EraExplorerControls.Apply(button,era,high);
            }
        }
        Invalidate(true);
    }
}
