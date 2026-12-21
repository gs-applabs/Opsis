using System.Drawing.Drawing2D;
using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>Geometry diagram, not a screenshot or a second taskbar renderer.</summary>
internal sealed class TaskbarPlacementPreview : Control
{
    internal sealed record Context(string Caption,Rectangle Screen,Rectangle Work,Rectangle Native,bool Primary,Rectangle[] Reservations);
    internal sealed record Placement(Context Input,Rectangle Requested,Rectangle Resolved,string State,int Items);
    private Placement? _placement;
    private static string T(string en,string el)=>MainWindow.StudioText(en,el);

    internal TaskbarPlacementPreview()
    {
        DoubleBuffered=true;ResizeRedraw=true;TabStop=false;
        AccessibleName=T("Taskbar placement diagram","Διάγραμμα τοποθέτησης γραμμής εργασιών");
        Name="taskbar-placement-preview";
    }
    internal static Placement Calculate(OpsisTaskbarDesigner.Profile profile,Context input,int items)
    {
        items=Math.Clamp(items,0,100);
        if(input.Screen.Width<=0 || input.Screen.Height<=0)
            return new(input,Rectangle.Empty,Rectangle.Empty,"Unavailable",items);
        if(input.Native.IsEmpty && !input.Primary && !OpsisTaskbarDesigner.IsDetached(profile))
            return new(input,Rectangle.Empty,Rectangle.Empty,"NoNative",items);
        var desired=OpsisTaskbarDesigner.CalculateBounds(profile,input.Screen,input.Work,input.Native,items);
        var resolved=ShellAuthorityManager.ResolveOverlay(profile,desired,input.Work,input.Reservations);
        if(resolved.Width<24||resolved.Height<24)resolved=Rectangle.Empty;
        string state=resolved.IsEmpty?"Suppressed":resolved==desired?"Fits":"Shifted";
        return new(input,desired,resolved,state,items);
    }
    internal static string Describe(Placement value)
    {
        string state=value.State switch
        {
            "Fits"=>T("Fits at requested position","Χωρά στην επιλεγμένη θέση"),
            "Shifted"=>T("Shifted to avoid DeskStrip","Μετατόπιση λόγω DeskStrip"),
            "Suppressed"=>T("No safe placement","Δεν υπάρχει ασφαλής θέση"),
            "NoNative"=>T("No native taskbar observed on this monitor","Δεν εντοπίστηκε εγγενής γραμμή στην οθόνη"),
            _=>T("Monitor unavailable; refresh context","Μη διαθέσιμη οθόνη· ανανέωσε τα στοιχεία")
        };
        return value.Input.Caption+" · "+state+" · "+T("Sample items: ","Ενδεικτικά στοιχεία: ")+value.Items+
            (value.Resolved.IsEmpty?"":$" · {value.Resolved.Width} × {value.Resolved.Height} px")+
            (value.Input.Native.IsEmpty?" · "+T("Native bounds unobserved","Άγνωστα όρια εγγενούς γραμμής"):"");
    }
    internal void SetPlacement(Placement? value)
    {
        _placement=value;
        AccessibleDescription=value==null?T("No monitor snapshot","Χωρίς στιγμιότυπο οθόνης"):Describe(value);
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g=e.Graphics;bool hc=SystemInformation.HighContrast;
        var bg=hc?SystemColors.Window:UiTheme.PageBackground;
        var text=hc?SystemColors.WindowText:UiTheme.TextPrimary;
        var surface=hc?SystemColors.Window:UiTheme.Surface;
        var outline=hc?SystemColors.WindowText:UiTheme.Border;
        var accent=hc?SystemColors.Highlight:UiTheme.AccentCyan;
        g.Clear(bg);
        if(_placement is not { } p||p.Input.Screen.Width<=0||p.Input.Screen.Height<=0)
        {
            TextRenderer.DrawText(g,AccessibleDescription??"",UiTheme.FontBody,ClientRectangle,text,TextFormatFlags.WordBreak);return;
        }
        var flags=TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter;
        TextRenderer.DrawText(g,Describe(p),UiTheme.FontBody,new Rectangle(8,3,Math.Max(1,Width-16),24),text,flags);
        var viewport=new Rectangle(10,32,Math.Max(1,Width-20),Math.Max(1,Height-66));
        var screen=p.Input.Screen;
        float scale=Math.Min(viewport.Width/(float)screen.Width,viewport.Height/(float)screen.Height);
        var frame=new RectangleF(viewport.X+(viewport.Width-screen.Width*scale)/2,
            viewport.Y+(viewport.Height-screen.Height*scale)/2,screen.Width*scale,screen.Height*scale);
        RectangleF Map(Rectangle r)=>new(frame.X+(r.X-screen.X)*scale,frame.Y+(r.Y-screen.Y)*scale,r.Width*scale,r.Height*scale);
        void Stroke(RectangleF r,Color color,DashStyle dash=DashStyle.Solid,float width=1)
        {
            if(r.Width<=0||r.Height<=0)return;
            using var pen=new Pen(color,width){DashStyle=dash};g.DrawRectangle(pen,r.X,r.Y,r.Width,r.Height);
        }
        void Fill(Rectangle r,Brush brush)
        {
            var clipped=Rectangle.Intersect(r,screen);if(clipped.Width>0&&clipped.Height>0)g.FillRectangle(brush,Map(clipped));
        }
        using(var fill=new SolidBrush(surface))g.FillRectangle(fill,frame);
        var old=g.Save();g.SetClip(frame);
        Stroke(Map(Rectangle.Intersect(p.Input.Work,screen)),text,DashStyle.Dot);
        using(var native=new HatchBrush(HatchStyle.ForwardDiagonal,outline,surface))Fill(p.Input.Native,native);
        using(var dock=new HatchBrush(HatchStyle.Cross,hc?SystemColors.WindowText:Color.Peru,surface))
            foreach(var r in p.Input.Reservations)Fill(r,dock);
        if(!p.Resolved.IsEmpty)
        {
            using var active=new SolidBrush(accent);Fill(p.Resolved,active);
            Stroke(Map(p.Resolved),text);
        }
        if(!p.Requested.IsEmpty && p.Requested!=p.Resolved)Stroke(Map(p.Requested),text,DashStyle.Dash,2);
        g.Restore(old);Stroke(frame,outline);
        TextRenderer.DrawText(g,T("Dotted: work area   /: Windows   ×: DeskStrip   Dashed: request   Solid: resolved",
            "Τελείες: περιοχή εργασίας   /: Windows   ×: DeskStrip   Διακεκομμένο: αίτημα   Συμπαγές: αποτέλεσμα"),
            UiTheme.FontBody,new Rectangle(8,Height-28,Math.Max(1,Width-16),25),text,flags);
    }
}
