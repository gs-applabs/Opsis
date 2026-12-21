using System.Drawing.Drawing2D;
using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>Read-only projection of the existing foreground window placement policy.</summary>
internal sealed class WindowRulePlacementDiagram : Control
{
    private IReadOnlyList<MonitorTopologyService.Display> _screens=Array.Empty<MonitorTopologyService.Display>();
    private Rectangle _requested,_resolved;
    private bool _move;
    internal static Rectangle Resolve(WindowRulesEngine.Rule rule,IReadOnlyList<MonitorTopologyService.Display> displays) =>
        rule.MoveAndResize?WindowRulesEngine.FitRulePlacement(new Rectangle(rule.X,rule.Y,rule.Width,rule.Height),
            displays.Select(d=>(d.Bounds,d.WorkingArea)).ToArray()):Rectangle.Empty;
    internal WindowRulePlacementDiagram()
    {
        Name="window-rule-placement";DoubleBuffered=true;ResizeRedraw=true;TabStop=false;
        AccessibleName=MainWindow.StudioText("Window placement diagram","Διάγραμμα τοποθέτησης παραθύρου");
    }
    internal void UpdateDraft(WindowRulesEngine.Rule rule,IReadOnlyList<MonitorTopologyService.Display> displays)
    {
        _screens=displays;_move=rule.MoveAndResize;_requested=new(rule.X,rule.Y,rule.Width,rule.Height);
        _resolved=Resolve(rule,displays);
        AccessibleDescription=!_move?MainWindow.StudioText("Position unchanged","Η θέση δεν αλλάζει"):
            _resolved.IsEmpty?MainWindow.StudioText("No matching usable monitor; runtime waits","Χωρίς κατάλληλη οθόνη· αναμονή κατά την εκτέλεση"):
            (_requested==_resolved?MainWindow.StudioText("Fits requested work area","Χωρά στην περιοχή εργασίας"):
                MainWindow.StudioText("Fitted to available work area","Προσαρμογή στην περιοχή εργασίας"))+
            $" · {_resolved.X}, {_resolved.Y} · {_resolved.Width} × {_resolved.Height}";
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);bool hc=SystemInformation.HighContrast;
        var bg=hc?SystemColors.Window:UiTheme.PageBackground;
        var fg=hc?SystemColors.WindowText:UiTheme.TextPrimary;
        var surface=hc?SystemColors.Window:UiTheme.Surface;
        var ac=hc?SystemColors.Highlight:UiTheme.AccentCyan;
        var g=e.Graphics;g.Clear(bg);
        if(_screens.Count==0)return;
        var union=_screens.Select(x=>x.Bounds).Aggregate(Rectangle.Union);
        if(union.Width<=0||union.Height<=0)return;
        var box=new Rectangle(10,8,Math.Max(1,Width-20),Math.Max(1,Height-16));
        float scale=Math.Min(box.Width/(float)union.Width,box.Height/(float)union.Height);
        var origin=new PointF(box.X+(box.Width-union.Width*scale)/2,box.Y+(box.Height-union.Height*scale)/2);
        RectangleF Map(Rectangle r)=>new(origin.X+(r.X-union.X)*scale,origin.Y+(r.Y-union.Y)*scale,r.Width*scale,r.Height*scale);
        using var fill=new SolidBrush(surface);using var border=new Pen(fg);using var dotted=new Pen(fg){DashStyle=DashStyle.Dot};
        void Outline(RectangleF r,Pen p){if(r.Width>0&&r.Height>0)g.DrawRectangle(p,r.X,r.Y,r.Width,r.Height);}
        foreach(var display in _screens)
        {
            var screen=Map(display.Bounds);g.FillRectangle(fill,screen);Outline(screen,border);
            Outline(Map(Rectangle.Intersect(display.Bounds,display.WorkingArea)),dotted);
            TextRenderer.DrawText(g,display.DeviceName+" · "+display.Dpi+" DPI",UiTheme.FontBody,
                Rectangle.Round(screen),fg,TextFormatFlags.Top|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }
        if(!_move)return;
        var state=g.Save();g.SetClip(box);
        if(!_resolved.IsEmpty)
        {
            using var shade=new SolidBrush(Color.FromArgb(95,ac));using var line=new Pen(ac,2);
            var r=Map(_resolved);g.FillRectangle(shade,r);Outline(r,line);
        }
        using(var request=new Pen(fg,2){DashStyle=DashStyle.Dash})Outline(Map(_requested),request);
        g.Restore(state);
    }
}

internal sealed class WindowRuleReviewDialog : AppDialog
{
    internal WindowRulesEngine.Rule? Result {get;private set;}
    private static string T(string en,string el)=>MainWindow.StudioText(en,el);
    internal WindowRuleReviewDialog(WindowRulesEngine.Rule initial,IReadOnlyList<WindowRulesEngine.Rule> others,
        IReadOnlyList<MonitorTopologyService.Display> displays)
    {
        Name="window-rule-review";Text=T("Review window rule","Έλεγχος κανόνα παραθύρου");
        ClientSize=new Size(780,570);MinimumSize=new Size(590,470);StartPosition=FormStartPosition.CenterParent;
        AutoScaleMode=AutoScaleMode.Dpi;ShowInTaskbar=false;MinimizeBox=false;MaximizeBox=false;
        Font=UiTheme.FontBody;BackColor=SystemInformation.HighContrast?SystemColors.Window:UiTheme.PageBackground;
        ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:UiTheme.TextPrimary;
        var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,Padding=new Padding(16)};
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for(int i=0;i<7;i++)body.RowStyles.Add(new RowStyle(i==4?SizeType.Percent:SizeType.AutoSize,i==4?100:0));
        var heading=new Label{AutoSize=true,Font=UiTheme.FontHeading,Text=T("Window rule draft","Προσχέδιο κανόνα παραθύρου")};
        var note=new Label{AutoSize=true,MaximumSize=new Size(715,0),Text=T(
            "Preview only; no window is moved here. A saved enabled rule runs only under the existing foreground policy. New rules are disabled by default.",
            "Μόνο προεπισκόπηση· δεν μετακινείται παράθυρο εδώ. Ενεργός κανόνας εκτελείται μόνο με την υπάρχουσα πολιτική ενεργού παραθύρου. Οι νέοι κανόνες είναι αρχικά ανενεργοί.")};
        var name=new TextBox{Name="window-rule-process",Text=initial.Process,MaxLength=60,Width=210,
            AccessibleName=T("Process name","Όνομα διεργασίας")};
        var enabled=new CheckBox{Name="window-rule-enabled",Text=T("Enabled","Ενεργός"),Checked=initial.Enabled,AutoSize=true};
        var move=new CheckBox{Name="window-rule-move",Text=T("Set position and size","Θέση και μέγεθος"),Checked=initial.MoveAndResize,AutoSize=true};
        var top=new CheckBox{Name="window-rule-top",Text=T("Always on top","Πάντα επάνω"),Checked=initial.AlwaysOnTop,AutoSize=true};
        var toggles=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,WrapContents=true};
        toggles.Controls.Add(new Label{AutoSize=true,Text=T("Process (.exe optional)","Διεργασία (προαιρετικό .exe)"),Margin=new Padding(0,7,0,0)});
        toggles.Controls.AddRange([name,enabled,move,top]);
        NumericUpDown Number(string id,int min,int max,int value)=>new(){Name=id,Minimum=min,Maximum=max,Value=Math.Clamp(value,min,max),Width=90,AccessibleName=id};
        var x=Number("window-rule-x",-20000,20000,initial.X);var y=Number("window-rule-y",-20000,20000,initial.Y);
        var w=Number("window-rule-width",300,10000,initial.Width);var h=Number("window-rule-height",240,10000,initial.Height);
        var geometry=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,WrapContents=true};
        foreach(var pair in new[]{("X",x),("Y",y),(T("Width","Πλάτος"),w),(T("Height","Ύψος"),h)})
        {
            geometry.Controls.Add(new Label{Text=pair.Item1,AutoSize=true,Margin=new Padding(0,7,0,0)});
            geometry.Controls.Add(pair.Item2);
        }
        var preview=new WindowRulePlacementDiagram{Dock=DockStyle.Fill};
        var status=new Label{Name="window-rule-status",AutoSize=true,MaximumSize=new Size(715,0),UseMnemonic=false};
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,WrapContents=true,FlowDirection=FlowDirection.RightToLeft};
        var cancel=new Button{Name="window-rule-cancel",Text=T("Cancel","Ακύρωση"),AutoSize=true,DialogResult=DialogResult.Cancel};
        var save=new Button{Name="window-rule-save",Text=T("Save rule","Αποθήκευση κανόνα"),AutoSize=true};
        buttons.Controls.AddRange([cancel,save]);
        WindowRulesEngine.Rule Draft()=>new(){Process=WindowRulesEngine.NormalizeProcess(name.Text.Trim()),Enabled=enabled.Checked,
            MoveAndResize=move.Checked,AlwaysOnTop=top.Checked,X=(int)x.Value,Y=(int)y.Value,Width=(int)w.Value,Height=(int)h.Value};
        void Refresh()
        {
            var draft=Draft();preview.UpdateDraft(draft,displays);
            foreach(var input in new[]{x,y,w,h})input.Enabled=move.Checked;
            try
            {
                WindowRulesEngine.ValidateDraft(others.Append(draft).ToArray());save.Enabled=true;
                status.Text=preview.AccessibleDescription+Environment.NewLine+T("Dashed: requested · solid: fitted. Monitor snapshot, not a live window.","Διακεκομμένο: αίτημα · συμπαγές: προσαρμογή. Στιγμιότυπο οθονών, όχι ζωντανό παράθυρο.");
            }
            catch(Exception ex){save.Enabled=false;status.Text=T("Invalid rule: ","Μη έγκυρος κανόνας: ")+ex.Message;}
        }
        name.TextChanged+=(_,_)=>Refresh();
        foreach(var cb in new[]{enabled,move,top})cb.CheckedChanged+=(_,_)=>Refresh();
        foreach(var input in new[]{x,y,w,h})input.ValueChanged+=(_,_)=>Refresh();
        save.Click+=(_,_)=>{Refresh();if(!save.Enabled)return;Result=Draft();DialogResult=DialogResult.OK;};
        body.ClientSizeChanged+=(_,_)=>note.MaximumSize=status.MaximumSize=new Size(Math.Max(180,body.ClientSize.Width-body.Padding.Horizontal),0);
        body.Controls.Add(heading,0,0);body.Controls.Add(note,0,1);body.Controls.Add(toggles,0,2);body.Controls.Add(geometry,0,3);
        body.Controls.Add(preview,0,4);body.Controls.Add(status,0,5);body.Controls.Add(buttons,0,6);
        Controls.Add(body);CancelButton=cancel;Shown+=(_,_)=>name.Focus();Refresh();
    }
}
