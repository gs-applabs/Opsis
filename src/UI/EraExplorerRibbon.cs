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
    private readonly Dictionary<string,GroupBox> _frames=new(StringComparer.Ordinal);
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
                var frame=new GroupBox{Text=group,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(5),Margin=new Padding(3)};
                var commands=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=false,Margin=Padding.Empty};
                frame.Controls.Add(commands);
                commands.Location=new Point(5,18);
                _groups[group]=commands;_frames[group]=frame;row.Controls.Add(frame);
            }
            page.Controls.Add(row);_pages.TabPages.Add(page);
        }
        _pages.SelectedIndex=1;
        _groups["Utility"]=_utility;
        _fold.Click+=(_,_)=>SetCollapsed(!_collapsed);
        _quick.Controls.Add(_fold);
        Controls.Add(_pages);Controls.Add(_utility);Controls.Add(_quick);_quick.BringToFront();_utility.BringToFront();
        SetCollapsed(false);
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
        Color face=high?SystemColors.Control:era=="8"?Color.FromArgb(245,248,250):Color.FromArgb(250,250,250);
        Color ink=high?SystemColors.ControlText:Color.FromArgb(32,32,32);
        BackColor=face;ForeColor=ink;_utility.BackColor=face;_quick.BackColor=face;
        foreach(Control item in _quick.Controls)if(item is Button b)EraExplorerControls.Apply(b,era,high);
        _quick.Height=Math.Max(30,30*DeviceDpi/96);_utility.Height=Math.Max(35,35*DeviceDpi/96);
        SetCollapsed(_collapsed);
        foreach(TabPage page in _pages.TabPages){page.BackColor=face;page.ForeColor=ink;page.UseVisualStyleBackColor=false;}
        foreach(var frame in _frames.Values){frame.BackColor=face;frame.ForeColor=ink;}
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
