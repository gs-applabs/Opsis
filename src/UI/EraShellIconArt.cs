using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MotionDesk.UI;

/// <summary>Original era-inspired shell role drawings, for OPSIS-owned controls only.
/// The IconAtlas/ShellAssetPack remains the owner of actual desktop icon changes.</summary>
internal static class EraShellIconArt
{
    internal static readonly string[] Roles = { "documents", "pictures", "music", "downloads", "recent",
        "computer", "network", "control", "devices", "defaults", "settings", "search", "run", "opsis",
        "folder", "folder-open", "drive", "recycle-empty", "recycle-full", "desktop", "back", "forward", "up", "refresh", "new-folder", "rename", "copy", "paste", "move", "file", "file-image", "file-audio", "file-video", "file-archive", "file-app", "file-text", "file-link" };

    internal static Bitmap? Render(string era, string role, int size)
    {
        if (size < 8 || size > 256 || Array.IndexOf(Roles, role) < 0 ||
            era is not ("XP" or "Vista" or "7" or "8" or "10" or "11")) return null;
        var image = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            using var g = Graphics.FromImage(image);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (role == "opsis")
            {
                OpsisStartButtonArt.Draw(g, new Rectangle(0,0,size,size), OpsisStartButtonArt.DefaultStyle);
                return image;
            }
            g.ScaleTransform(size / 32f, size / 32f);
            bool xp = era == "XP";
            bool flat = era is "8" or "10" or "11";
            Color edge = flat ? Color.FromArgb(34, 86, 128) : xp ? Color.FromArgb(83, 91, 94) : Color.FromArgb(62, 95, 119);
            Color blue = era switch
            {
                "XP" => Color.FromArgb(42, 127, 220), "Vista" => Color.FromArgb(40, 112, 166),
                "7" => Color.FromArgb(51, 142, 194), "8" => Color.FromArgb(15, 157, 213),
                "11" => Color.FromArgb(64, 139, 221),
                _ => Color.FromArgb(38, 117, 184)
            };
            Color light = flat ? blue : era == "Vista" ? Color.FromArgb(169, 210, 235) : Color.FromArgb(200, 237, 253);
            Color gold = era switch { "XP" => Color.FromArgb(255, 201, 77),
                "Vista" => Color.FromArgb(216, 171, 83), "7" => Color.FromArgb(238, 191, 86),
                "8" => Color.FromArgb(245, 198, 83), "11" => Color.FromArgb(250, 198, 80), _ => Color.FromArgb(241, 185, 71) };
            using var outline = new Pen(edge, 1.15f) { LineJoin = LineJoin.Round };
            using var ink = new SolidBrush(edge);
            void Panel(RectangleF r, Color top, Color bottom)
            {
                using var fill = new LinearGradientBrush(r, flat ? bottom : top, bottom, 90f);
                g.FillRectangle(fill, r); g.DrawRectangle(outline,r.X,r.Y,r.Width,r.Height);
            }
            void Poly(PointF[] points, Color top, Color bottom)
            {
                using var path = new GraphicsPath(); path.AddPolygon(points);
                using var fill = new LinearGradientBrush(path.GetBounds(), flat ? bottom : top, bottom, 90f);
                g.FillPath(fill,path); g.DrawPath(outline,path);
            }
            void Line(float x,float y,float a,float b) => g.DrawLine(outline,x,y,a,b);
            void Folder(bool open=false)
            {
                // Separate silhouettes, not merely one recoloured folder.
                if(era=="11")
                {
                    using var back=new SolidBrush(Color.FromArgb(216,143,32));
                    using var rear=new GraphicsPath();
                    rear.AddPolygon(new PointF[]{new(3,7),new(13,7),new(16,10),new(29,10),new(29,25),new(3,25)});
                    g.FillPath(back,rear);
                    using var front=new GraphicsPath();
                    front.AddArc(2,12,5,5,180,90);front.AddArc(25,12,5,5,270,90);
                    front.AddArc(25,23,5,5,0,90);front.AddArc(2,23,5,5,90,90);front.CloseFigure();
                    using var fill=new LinearGradientBrush(new RectangleF(2,12,28,16),Color.FromArgb(255,222,135),gold,90f);
                    g.FillPath(fill,front);return;
                }
                // Retail Vista through Windows 10 use upright folders.
                if(era is "Vista" or "7" or "8" or "10")
                {
                    bool vista=era=="Vista", seven=era=="7", eight=era=="8";
                    bool personal=role is "documents" or "pictures" or "music" or "downloads";
                    Color top=vista&&personal?Color.FromArgb(184,221,213):
                        vista?Color.FromArgb(255,244,184):seven?Color.FromArgb(255,247,197):
                        eight?Color.FromArgb(255,239,164):Color.FromArgb(255,235,153);
                    Color shade=vista&&personal?Color.FromArgb(62,133,132):
                        vista?Color.FromArgb(197,152,55):seven?Color.FromArgb(222,181,70):
                        eight?Color.FromArgb(218,169,48):Color.FromArgb(220,158,43);
                    Color faceColor=vista&&personal?Color.FromArgb(121,185,173):
                        vista?Color.FromArgb(247,220,117):seven?Color.FromArgb(255,226,123):
                        eight?Color.FromArgb(253,219,114):Color.FromArgb(252,207,96);
                    float spine=vista?5:seven?4:eight?4.5f:5.5f;
                    float lip=vista?12:seven?11:eight?10:12;
                    float right=vista?24:seven?25:eight?26:27;
                    void Plane(PointF[] points,Color a,Color b,float angle)
                    {
                        using var path=new GraphicsPath();path.AddPolygon(points);
                        using var brush=new LinearGradientBrush(path.GetBounds(),a,b,angle);
                        using var pen=new Pen(Color.FromArgb(175,shade),.65f){LineJoin=LineJoin.Round};
                        g.FillPath(brush,path);g.DrawPath(pen,path);
                    }
                    if(vista||seven)
                    {
                        using var shadow=new SolidBrush(Color.FromArgb(vista?42:30,66,55,33));
                        g.FillEllipse(shadow,8,26,23,4);
                    }
                    Plane(new PointF[]{new(spine,2),new(lip,2.7f),new(lip+2,4.7f),new(right,5.5f),
                        new(right,26),new(spine,24)},top,shade,8f);
                    if(open||personal)
                    {
                        Plane(new PointF[]{new(10,6),new(right+3,8.5f),new(right+3,27),new(10,24.5f)},
                            Color.White,Color.FromArgb(218,224,220),90f);
                        using var rule=new Pen(Color.FromArgb(164,173,170),.55f);
                        for(int y=12;y<=21;y+=3)g.DrawLine(rule,18,y,right+1,y+1);
                    }
                    float face=open||personal?(vista?13:14):right-2;
                    Plane(new PointF[]{new(spine,2),new(face,7),new(face,30),new(spine,24)},
                        top,faceColor,5f);
                    using var highlight=new Pen(Color.FromArgb(210,255,255,239),.8f);
                    g.DrawLine(highlight,spine+.8f,3.8f,face-.6f,7.8f);
                    g.DrawLine(highlight,spine+.8f,4,spine+.8f,23.5f);
                    return;
                }
                if(era=="XP")
                {
                    Poly(new PointF[]{new(4,7),new(13,7),new(16,11),new(28,11),new(28,26),new(4,26)},Color.FromArgb(255,239,154),gold);
                    Poly(new PointF[]{new(2,14),new(30,14),new(26,28),new(5,28)},Color.FromArgb(255,244,183),gold);
                    return;
                }
                // Validated era list exhausted above.
            }
            void Document(bool text=false)
            {
                // Authored paper forms: folded XP sheet, dimensional
                // Vista/7 sheets, flat 8/10 and rounded Fluent 11.
                if(era=="11")
                {
                    using var shape=new GraphicsPath();
                    shape.AddArc(6,3,5,5,180,90);shape.AddLine(8.5f,3,21,3);
                    shape.AddLine(21,3,27,9);shape.AddLine(27,9,27,26);
                    shape.AddArc(22,24,5,5,0,90);shape.AddArc(6,24,5,5,90,90);shape.CloseFigure();
                    using var fill=new LinearGradientBrush(new RectangleF(6,3,21,26),Color.White,Color.FromArgb(218,231,247),90f);
                    g.FillPath(fill,shape);
                    using var fold=new SolidBrush(Color.FromArgb(172,201,232));
                    g.FillPolygon(fold,new PointF[]{new(21,3),new(21,9),new(27,9)});
                }
                else if(era is "8" or "10")
                {
                    using var paper=new SolidBrush(era=="8"?Color.FromArgb(247,248,249):Color.FromArgb(239,244,249));
                    using var fold=new SolidBrush(era=="8"?Color.FromArgb(175,184,192):Color.FromArgb(181,200,222));
                    float left=era=="8"?7:5,corner=era=="8"?20:21;
                    g.FillPolygon(paper,new PointF[]{new(left,3),new(corner,3),new(27,10),new(27,29),new(left,29)});
                    g.FillPolygon(fold,new PointF[]{new(corner,3),new(corner,10),new(27,10)});
                    using var edgePen=new Pen(era=="8"?Color.FromArgb(115,125,133):Color.FromArgb(130,152,174));
                    g.DrawLines(edgePen,new PointF[]{new(left,3),new(corner,3),new(27,10),new(27,29),new(left,29),new(left,3)});
                }
                else
                {
                    if(era!="XP")
                    {
                        using var shadow=new SolidBrush(Color.FromArgb(65,35,59,80));
                        g.FillRectangle(shadow,8,6,20,24);
                    }
                    float left=era=="XP"?8:era=="Vista"?6:7,foldX=era=="XP"?20:era=="Vista"?19:21;
                    Poly(new PointF[]{new(left,3),new(foldX,3),new(27,10),new(27,28),new(left,28)},Color.White,Color.FromArgb(221,235,246));
                    Poly(new PointF[]{new(foldX,3),new(foldX,10),new(27,10)},Color.White,Color.FromArgb(170,199,220));
                }
                if(text)
                {
                    using var strokes=new Pen(flat?Color.FromArgb(105,126,150):edge,era=="11"?1.1f:1.35f);
                    for(int y=13;y<=24;y+=4)g.DrawLine(strokes,10,y,y==21?20:23,y);
                }
            }
            void Monitor(RectangleF r)
            {
                bool crt=era=="XP",glass=era is "Vista" or "7";
                float unit=Math.Min(r.Width,r.Height)/20f;
                if(crt)
                {
                    Panel(r,Color.FromArgb(241,237,221),Color.FromArgb(153,154,144));
                    Panel(RectangleF.Inflate(r,-3*unit,-3*unit),light,blue);
                }
                else if(glass)
                {
                    Panel(r,era=="Vista"?Color.FromArgb(99,111,118):Color.FromArgb(214,225,237),Color.FromArgb(35,51,67));
                    Panel(RectangleF.Inflate(r,-2*unit,-2*unit),light,blue);
                }
                else
                {
                    using var bezel=new SolidBrush(era=="11"?Color.FromArgb(79,98,124):Color.FromArgb(47,64,80));
                    if(era=="11")
                    {
                        using var path=new GraphicsPath();
                        float d=Math.Max(1,unit*3);
                        path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
                        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);path.CloseFigure();
                        g.FillPath(bezel,path);
                    }
                    else g.FillRectangle(bezel,r);
                    var screen=RectangleF.Inflate(r,-unit*1.6f,-unit*1.6f);
                    using var display=new LinearGradientBrush(screen,era=="11"?Color.FromArgb(125,194,249):blue,blue,90f);
                    g.FillRectangle(display,screen);
                }
                float middle=r.X+r.Width/2;
                using var stand=new Pen(crt?Color.FromArgb(139,139,125):edge,Math.Max(1,unit*1.8f));
                g.DrawLine(stand,middle,r.Bottom,middle,r.Bottom+2*unit);
                g.DrawLine(stand,r.X+r.Width/4,r.Bottom+3*unit,r.X+r.Width*3/4,r.Bottom+3*unit);
            }
            // The desktop Computer role is distinct from the display/desktop role.
            // XP includes a CRT and system unit; later profiles retain the
            // monitor metaphor with their own bezel and stand treatment.
            void Computer()
            {
                if(xp)
                {
                    if(size>16)
                    {
                        using var shadow=new SolidBrush(Color.FromArgb(45,34,40,44));
                        g.FillEllipse(shadow,3,26,27,4);
                        Poly(new PointF[]{new(21,5),new(27,3),new(30,6),new(30,28),new(22,29),new(21,5)},
                            Color.FromArgb(245,240,221),Color.FromArgb(147,154,148));
                        Panel(new RectangleF(22,7,5,20),Color.FromArgb(242,239,222),Color.FromArgb(178,184,171));
                        Line(23,11,26,11);Line(23,14,26,14);
                        using var power=new SolidBrush(Color.FromArgb(72,174,78));g.FillEllipse(power,23,22,2,2);
                    }
                    Monitor(size<=16?new RectangleF(2,4,27,21):new RectangleF(2,7,21,17));
                }
                else
                {
                    var screen=era=="11"?new RectangleF(2,5,28,20):era=="8"?new RectangleF(2,4,28,21):new RectangleF(3,4,26,20);
                    Monitor(screen);
                    if((era is "Vista" or "7")&&size>16)
                    {
                        using var shine=new Pen(Color.FromArgb(140,255,255,255),.8f);
                        g.DrawLine(shine,6,7,23,7);
                    }
                }
            }
            void Globe(RectangleF r)
            {
                using var sphere=new LinearGradientBrush(r,flat?Color.FromArgb(104,181,225):Color.FromArgb(212,242,255),blue,50f);
                g.FillEllipse(sphere,r);
                using var edgePen=new Pen(edge,.85f);g.DrawEllipse(edgePen,r);
                var state=g.Save();
                using(var clip=new GraphicsPath())
                {
                    clip.AddEllipse(r);g.SetClip(clip,CombineMode.Intersect);
                    using var land=new SolidBrush(xp?Color.FromArgb(113,183,85):Color.FromArgb(104,177,147));
                    PointF Pt(float x,float y)=>new(r.X+x*r.Width,r.Y+y*r.Height);
                    g.FillPolygon(land,new[]{Pt(.03f,.35f),Pt(.23f,.13f),Pt(.43f,.24f),Pt(.39f,.39f),Pt(.27f,.47f),Pt(.34f,.65f),Pt(.20f,.75f),Pt(.08f,.51f)});
                    g.FillPolygon(land,new[]{Pt(.55f,.15f),Pt(.88f,.18f),Pt(.97f,.4f),Pt(.76f,.48f),Pt(.69f,.70f),Pt(.55f,.62f),Pt(.5f,.39f)});
                    if(size>16)
                    {
                        using var grid=new Pen(Color.FromArgb(105,255,255,255),.6f);
                        g.DrawEllipse(grid,r.X+r.Width*.25f,r.Y,r.Width*.5f,r.Height);
                        g.DrawEllipse(grid,r.X,r.Y+r.Height*.3f,r.Width,r.Height*.4f);
                    }
                }
                g.Restore(state);
            }
            void Network()
            {
                if(xp)
                {
                    // My Network Places: globe and monitor, not the separate
                    // two-monitor notification-area activity indicator.
                    Globe(new RectangleF(11,2,19,19));
                    Monitor(new RectangleF(2,12,22,15));
                    return;
                }
                if(era is "Vista" or "7")
                {
                    Globe(new RectangleF(3,2,25,25));
                    Monitor(new RectangleF(13,15,17,12));
                    return;
                }
                // Later network namespace artwork: paired display metaphor.
                // This is an authored desktop approximation, not the Wi-Fi glyph.
                if(size<=16)
                {
                    Monitor(new RectangleF(3,3,22,15));
                    using var connector=new Pen(blue,2f);
                    g.DrawLines(connector,new PointF[]{new(14,22),new(14,27),new(28,27)});
                    return;
                }
                Monitor(new RectangleF(2,3,17,13));Monitor(new RectangleF(13,15,17,13));
                Line(8,19,8,25);Line(8,25,13,25);
            }
            void Devices()
            {
                // Printers/Faxes or Devices and Printers role. Device-specific
                // Windows icons can vary by hardware and release.
                if(xp)
                {
                    Poly(new PointF[]{new(7,11),new(23,11),new(29,15),new(29,23),new(4,23),new(4,15)},
                        Color.FromArgb(247,243,229),Color.FromArgb(157,171,165));
                    Panel(new RectangleF(9,3,14,10),Color.White,Color.FromArgb(209,224,234));
                    Panel(new RectangleF(8,20,17,10),Color.White,Color.FromArgb(214,227,233));
                    Line(11,23,21,23);Line(11,26,19,26);
                }
                else
                {
                    if(size>16&&(era is "Vista" or "7"))
                    {
                        using var shadow=new SolidBrush(Color.FromArgb(40,26,43,56));g.FillEllipse(shadow,4,26,24,4);
                    }
                    var bodyColor=era=="11"?Color.FromArgb(139,166,190):Color.FromArgb(139,153,163);
                    Panel(new RectangleF(9,2,15,14),Color.White,Color.Gainsboro);
                    Panel(new RectangleF(3,12,26,11),Color.White,bodyColor);
                    Panel(new RectangleF(8,20,16,9),Color.White,Color.FromArgb(226,233,238));
                    Line(12,24,20,24);
                }
                using var ready=new SolidBrush(Color.FromArgb(62,173,85));g.FillEllipse(ready,23,16,2.7f,2.7f);
            }
            void Recycle(bool full)
            {
                // XP's opaque wastebasket, the Vista/7 glass lineage, and
                // the later flat/front-facing design are not one recolored asset.
                bool legacyGlass=era is "Vista" or "7" or "8";
                bool front=size<=16||era=="11";
                Color bodyTop=xp?Color.FromArgb(238,242,235):legacyGlass?Color.FromArgb(239,251,255):Color.FromArgb(248,250,252);
                Color bodyBottom=xp?Color.FromArgb(148,173,165):legacyGlass?Color.FromArgb(145,198,217):Color.FromArgb(204,217,228);
                if(legacyGlass&&!front)
                {
                    using var shadow=new SolidBrush(Color.FromArgb(38,30,53,63));
                    g.FillEllipse(shadow,6,26,24,4);
                }
                if(full)
                {
                    Poly(new PointF[]{new(6,10),new(9,3),new(15,4),new(18,10)},Color.White,Color.FromArgb(210,222,230));
                    Poly(new PointF[]{new(15,8),new(22,2),new(27,6),new(25,11)},Color.White,Color.FromArgb(193,211,222));
                    if(size>16)Poly(new PointF[]{new(12,9),new(18,5),new(23,9),new(18,13)},Color.White,Color.FromArgb(222,229,234));
                }
                var silhouette=front?new PointF[]{new(5,8),new(27,8),new(25,29),new(7,29)}:
                    xp?new PointF[]{new(4,9),new(26,7),new(24,28),new(9,29)}:
                    new PointF[]{new(4,8),new(27,10),new(23,29),new(9,27)};
                using(var path=new GraphicsPath())
                {
                    path.AddPolygon(silhouette);
                    using var face=new LinearGradientBrush(path.GetBounds(),bodyTop,bodyBottom,0f);
                    g.FillPath(face,path);
                    using var edgePen=new Pen(legacyGlass?Color.FromArgb(109,158,179):Color.FromArgb(126,149,162),1f);
                    g.DrawPath(edgePen,path);
                }
                using(var rim=new SolidBrush(legacyGlass?Color.FromArgb(195,225,238):Color.FromArgb(232,239,243)))
                {
                    if(front){g.FillRectangle(rim,4,7,24,3);g.DrawRectangle(outline,4,7,24,3);}
                    else {g.FillEllipse(rim,4,5,24,7);g.DrawEllipse(outline,4,5,24,7);}
                }
                if(legacyGlass&&size>16)
                {
                    using var gleam=new Pen(Color.FromArgb(180,Color.White),1.3f);
                    g.DrawLine(gleam,7,12,11,25);g.DrawLine(gleam,25,13,22,25);
                }
                Color mark=xp?Color.FromArgb(51,143,65):legacyGlass?Color.FromArgb(56,143,87):Color.FromArgb(58,133,173);
                using var arrows=new Pen(mark,size<=16?2.3f:1.75f){LineJoin=LineJoin.Round};
                using var tip=new SolidBrush(mark);
                var segments=new[]{new PointF[]{new(11,19),new(15,13),new(18,13)},new PointF[]{new(20,14),new(23,20),new(21,23)},new PointF[]{new(19,24),new(12,24),new(10,21)}};
                foreach(var line in segments)g.DrawLines(arrows,line);
                g.FillPolygon(tip,new PointF[]{new(18,11),new(21,13),new(18,16)});
                g.FillPolygon(tip,new PointF[]{new(19,21),new(20,25),new(24,23)});
                g.FillPolygon(tip,new PointF[]{new(8,21),new(10,17),new(13,20)});
            }
            void Drive()
            {
                bool front=size<=16||era=="11";
                bool aero=era is "Vista" or "7" or "8" or "10";
                Color top=xp?Color.FromArgb(231,233,226):Color.FromArgb(243,246,249);
                Color side=xp?Color.FromArgb(132,144,139):Color.FromArgb(140,160,174);
                if(front)
                {
                    using var face=new SolidBrush(era=="11"?Color.FromArgb(188,204,217):top);
                    g.FillRectangle(face,3,11,26,13);
                    g.DrawRectangle(outline,3,11,26,13);
                    using var lip=new SolidBrush(side);g.FillRectangle(lip,4,20,24,4);
                }
                else
                {
                    // Angled case, with distinct front lip; Aero external-drive
                    // metaphor survives into the pre-Fluent desktop generation.
                    Poly(new PointF[]{new(3,13),new(8,5),new(24,5),new(29,13),new(29,23),new(3,23)},top,side);
                    Panel(new RectangleF(3,18,26,6),Color.FromArgb(235,240,244),side);
                    if(aero)
                    {
                        using var seam=new Pen(Color.FromArgb(175,Color.White),.8f);g.DrawLine(seam,8,7,23,7);
                        g.DrawLine(seam,5,16,27,16);
                    }
                    else
                    {
                        using var plate=new SolidBrush(Color.FromArgb(197,201,192));g.FillEllipse(plate,11,7,10,5);
                    }
                }
                using(var led=new SolidBrush(xp?Color.FromArgb(53,187,78):Color.FromArgb(70,174,225)))g.FillEllipse(led,23,20,3,3);
                using var slot=new Pen(Color.FromArgb(74,89,101),1.15f);g.DrawLine(slot,7,21,17,21);
            }
            void Navigation(string direction)
            {
                if (!flat)
                {
                    Color nav= xp?Color.FromArgb(61,155,56):blue;
                    using var fill = new LinearGradientBrush(new RectangleF(2,2,28,28),xp?Color.FromArgb(180,232,140):light,nav,90f);
                    g.FillEllipse(fill,2,2,28,28);g.DrawEllipse(outline,2,2,28,28);
                }
                float weight=era=="11"?1.8f:era is "8" or "10"?2.2f:3f;
                bool round=era=="11"||!flat;
                using var stroke = new Pen(flat ? blue : Color.White,weight) { StartCap = round?LineCap.Round:LineCap.Flat, EndCap = round?LineCap.Round:LineCap.Flat, LineJoin = round?LineJoin.Round:LineJoin.Miter };
                if (direction == "refresh")
                {
                    g.DrawArc(stroke,8,8,16,16,40,275);
                    g.DrawLines(stroke,new PointF[]{new(24,7),new(24,15),new(16,15)});
                }
                else if (direction == "up")
                {
                    g.DrawLine(stroke,16,24,16,9);g.DrawLines(stroke,new PointF[]{new(9,16),new(16,9),new(23,16)});
                }
                else
                {
                    bool back = direction == "back";
                    float tip = back ? 9 : 23, tail = back ? 23 : 9, bend = back ? 16 : 16;
                    g.DrawLine(stroke,tail,16,tip,16);
                    g.DrawLines(stroke,new PointF[]{new(bend,9),new(tip,16),new(bend,23)});
                }
            }
            switch(role)
            {
                case "folder": Folder(); break;
                case "new-folder":
                    Folder();using(var plus=new Pen(Color.FromArgb(37,148,72),3)){g.DrawLine(plus,23,3,23,15);g.DrawLine(plus,17,9,29,9);}break;
                case "rename":
                    Document();using(var pencil=new Pen(blue,4){StartCap=LineCap.Round})g.DrawLine(pencil,12,25,26,11);
                    Poly(new PointF[]{new(9,28),new(11,21),new(16,26)},Color.White,gold);break;
                case "copy":
                    Panel(new RectangleF(3,4,17,23),Color.White,Color.FromArgb(190,218,237));Document();break;
                case "paste":
                    Panel(new RectangleF(3,6,23,23),Color.FromArgb(248,226,169),gold);
                    Panel(new RectangleF(9,3,13,7),Color.FromArgb(226,235,240),light);
                    Document();break;
                case "move":
                    Folder();Poly(new PointF[]{new(9,8),new(20,8),new(20,3),new(30,12),new(20,21),new(20,16),new(9,16)},light,blue);break;
                case "folder-open":
                    Folder(true);
                    if(era is "Vista" or "7" or "8" or "10") break;
                    if(flat)
                    {
                        using var front=new SolidBrush(era=="11"?Color.FromArgb(255,220,128):Color.FromArgb(255,226,145));
                        g.FillPolygon(front,era=="11"?new PointF[]{new(2,15),new(30,13),new(27,27),new(4,28)}:
                            new PointF[]{new(2,16),new(30,16),new(26,28),new(4,28)});
                    }
                    else Poly(new PointF[]{new(4,17),new(30,14),new(25,28),new(3,28)},Color.FromArgb(255,245,191),gold);
                    break;
                case "drive": Drive();break;
                case "recycle-empty": Recycle(false);break;
                case "recycle-full": Recycle(true);break;
                case "desktop":
                    Monitor(new RectangleF(2,3,28,23));
                    using(var sun = new SolidBrush(Color.FromArgb(255,226,98)))g.FillEllipse(sun,20,7,5,5);
                    Poly(new PointF[]{new(5,23),new(13,13),new(20,20),new(27,16),new(27,23)},Color.FromArgb(164,217,117),Color.FromArgb(53,139,65));break;
                case "back": case "forward": case "up": case "refresh": Navigation(role);break;
                case "file": Document();break;
                case "file-text": Document(true);break;
                case "file-image":
                    Document();Panel(new RectangleF(10,12,15,12),Color.White,light);
                    Poly(new PointF[]{new(11,23),new(16,16),new(20,21),new(24,17),new(24,23)},Color.FromArgb(153,213,94),Color.FromArgb(54,128,64));break;
                case "file-audio":
                    Document();using(var note=new SolidBrush(blue)){g.FillEllipse(note,11,20,7,5);g.FillEllipse(note,20,18,6,5);g.FillRectangle(note,16,11,2,12);g.FillRectangle(note,24,9,2,12);g.FillPolygon(note,new PointF[]{new(16,11),new(26,9),new(26,13),new(16,15)});}break;
                case "file-video":
                    Document();Panel(new RectangleF(10,12,15,12),Color.FromArgb(103,125,151),Color.FromArgb(39,62,86));
                    Poly(new PointF[]{new(15,14),new(22,18),new(15,22)},Color.White,Color.FromArgb(211,231,247));break;
                case "file-archive":
                    Document();using(var zipper=new Pen(Color.FromArgb(180,126,40),2)){g.DrawLine(zipper,17,5,17,24);for(int y=7;y<22;y+=3)g.DrawLine(zipper,15,y,20,y);}break;
                case "file-app":
                    Document();Panel(new RectangleF(10,11,15,12),Color.White,light);using(var title=new SolidBrush(blue))g.FillRectangle(title,10,11,15,3);break;
                case "file-link":
                    Document();Panel(new RectangleF(4,20,13,11),Color.White,light);using(var arrow=new Pen(blue,2)){g.DrawLine(arrow,7,28,14,22);g.DrawLines(arrow,new PointF[]{new(8,22),new(14,22),new(14,28)});}break;
                case "documents":
                    Folder();
                    if(era is "Vista" or "7" or "8" or "10")
                    {
                        var saved=g.Save();g.TranslateTransform(9,8);g.ScaleTransform(.67f,.67f);
                        Document(true);g.Restore(saved);
                    }
                    else Document(true);
                    break;
                case "pictures":
                    Folder(); Panel(new RectangleF(11,5,18,16),Color.White,Color.FromArgb(195,225,246));
                    Poly(new PointF[] { new(13,19),new(19,10),new(23,16),new(26,13),new(28,19) },Color.FromArgb(150,205,98),Color.FromArgb(59,136,68)); break;
                case "music":
                    Folder(); using(var note=new SolidBrush(blue)) { g.FillEllipse(note,12,19,7,5);g.FillEllipse(note,23,16,6,5);g.FillRectangle(note,18,7,2,14);g.FillRectangle(note,27,5,2,13);g.FillPolygon(note,new PointF[]{new(18,7),new(29,4),new(29,8),new(18,11)}); } break;
                case "downloads":
                    Folder(); Poly(new PointF[]{new(14,3),new(20,3),new(20,15),new(25,15),new(17,24),new(9,15),new(14,15)},light,blue);break;
                case "recent": Document(); using(var face=new SolidBrush(Color.White))g.FillEllipse(face,15,16,14,14);g.DrawEllipse(outline,15,16,14,14);Line(22,18,22,23);Line(22,23,26,23);break;
                case "computer": Computer();break;
                case "network": Network();break;
                case "devices": Devices();break;
                case "control":
                    // Control Panel is a panel, not the modern Settings gear.
                    Panel(new RectangleF(3,4,26,24),Color.White,Color.FromArgb(192,219,238));
                    for(int i=0;i<3;i++){float y=10+6*i;Line(7,y,25,y);using var knob=new SolidBrush(blue);g.FillEllipse(knob,9+5*(i%3),y-2,5,4);}break;
                case "settings":
                    {
                        using var gear=new GraphicsPath();
                        var points=new PointF[40];
                        for(int i=0;i<points.Length;i++)
                        {
                            double angle=-Math.PI/2+i*Math.PI*2/points.Length;
                            float r=(i%5 is 1 or 2 or 3)?13.5f:10.4f;
                            points[i]=new PointF(16+(float)Math.Cos(angle)*r,16+(float)Math.Sin(angle)*r);
                        }
                        gear.AddPolygon(points);gear.AddEllipse(10.5f,10.5f,11,11);
                        using var fill=new LinearGradientBrush(new RectangleF(2,2,28,28),
                            flat?Color.FromArgb(111,135,156):Color.FromArgb(233,242,249),
                            era=="11"?Color.FromArgb(65,111,157):Color.FromArgb(78,100,122),90f);
                        g.FillPath(fill,gear);if(!flat)g.DrawPath(outline,gear);
                        break;
                    }
                case "defaults":
                    Document();using(var tick=new Pen(Color.FromArgb(50,150,79),3f){LineJoin=LineJoin.Round})
                        g.DrawLines(tick,new PointF[]{new(12,19),new(17,24),new(27,13)});break;
                case "search":
                    using(var glass=new LinearGradientBrush(new RectangleF(3,3,19,19),light,Color.FromArgb(170,213,241),90f))g.FillEllipse(glass,3,3,19,19);
                    using(var rim=new Pen(edge,2))g.DrawEllipse(rim,3,3,19,19);
                    using(var handle=new Pen(edge,5){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(handle,20,20,28,28);break;
                case "run": Panel(new RectangleF(3,6,26,21),Color.White,Color.FromArgb(207,227,243));Poly(new PointF[]{new(11,11),new(23,16),new(11,23)},light,blue);break;
            }
            return image;
        }
        catch { image.Dispose(); throw; }
    }
}
