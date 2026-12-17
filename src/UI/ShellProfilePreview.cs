using System.Drawing.Drawing2D;
using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>Side-effect-free schematic of the selected companion appearance.
/// Uses the same Start-button and era-icon artwork as the live controls.
/// No screenshots, native Explorer mutations or invocation of shell owners.</summary>
internal sealed class ShellProfilePreview : Control
{
    private string? _selection;
    internal ShellProfilePreview()
    {
        DoubleBuffered=true;
        ResizeRedraw=true;
        AccessibleName="Shell appearance schematic / Σχηματική προεπισκόπηση Shell";
        MinimumSize=new Size(180,120);
    }

    internal string? Selection
    {
        get=>_selection;
        set { _selection=value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g=e.Graphics;
        g.Clear(SystemInformation.HighContrast?SystemColors.Window:UiTheme.PageBackground);
        if(Width<100||Height<100)return;
        if(_selection==null||_selection==ShellPicker.Names[0])
        {
            TextRenderer.DrawText(g,_selection==null?"Select a profile / Επιλέξτε προφίλ":"Native Windows / Εγγενή Windows",
                Font,ClientRectangle,SystemInformation.HighContrast?SystemColors.WindowText:UiTheme.TextPrimary,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);
            return;
        }
        var recipe=ShellPicker.For(_selection);
        var state=g.Save();
        try
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float scale=Math.Min((Width-8)/420f,(Height-8)/240f);
            g.TranslateTransform((Width-420*scale)/2,(Height-240*scale)/2);
            g.ScaleTransform(scale,scale);
            g.SetClip(new Rectangle(0,0,420,240));
            bool hc=SystemInformation.HighContrast;
            Color desk=recipe.Chrome switch
            {
                "XP"=>Color.FromArgb(64,142,201),"Vista"=>Color.FromArgb(25,92,106),
                "7"=>Color.FromArgb(49,121,178),"8"=>Color.FromArgb(30,124,145),
                "10"=>Color.FromArgb(27,65,112),"11"=>Color.FromArgb(76,123,192),
                _=>Color.FromArgb(35,51,83)
            };
            Color bar=recipe.Chrome switch
            {
                "XP"=>Color.FromArgb(33,91,209),"Vista"=>Color.FromArgb(35,50,59),
                "7"=>Color.FromArgb(78,123,157),"8"=>Color.FromArgb(29,91,108),
                "10"=>Color.FromArgb(25,25,29),"11"=>Color.FromArgb(225,234,244),
                _=>Color.FromArgb(39,53,81)
            };
            bool dark=recipe.Menu is "8" or "10" or "Opsis";
            Color paper=hc?SystemColors.Window:dark?Color.FromArgb(40,44,51):Color.FromArgb(245,248,252);
            Color ink=hc?SystemColors.WindowText:dark?Color.White:Color.FromArgb(25,34,48);
            Color edge=hc?SystemColors.WindowText:Color.FromArgb(115,155,190);
            if(hc){desk=SystemColors.Desktop;bar=SystemColors.Control;}
            using var font=new Font("Segoe UI",8,GraphicsUnit.Pixel);
            using var strong=new Font("Segoe UI",9,FontStyle.Bold,GraphicsUnit.Pixel);
            void Fill(Rectangle rect,Color color){using var brush=new SolidBrush(color);g.FillRectangle(brush,rect);}
            void Border(Rectangle rect,Color color){using var pen=new Pen(color);g.DrawRectangle(pen,rect);}
            void Text(string text,int x,int y,int w,Color color,bool bold=false)
            {using var brush=new SolidBrush(color);g.DrawString(text,bold?strong:font,brush,new RectangleF(x,y,w,16));}
            Fill(new Rectangle(0,0,420,240),desk);
            // Representative Explorer window with the selected era's role icons.
            var window=new Rectangle(190,18,216,150);
            Fill(window,hc?SystemColors.Window:Color.FromArgb(250,250,252));Border(window,edge);
            var palette=EraChromeWindow.PreviewPalette(recipe.Chrome,true,null);
            var title=new Rectangle(window.X+1,window.Y+1,window.Width-2,21);
            using(var gradient=new LinearGradientBrush(title,palette.Top,palette.Bottom,90f))g.FillRectangle(gradient,title);
            Text("Explorer",window.X+8,window.Y+6,100,palette.Ink,true);
            int bw=Math.Max(16,palette.ButtonWidth/2),right=window.Right-2;
            for(int button=2;button>=0;button--)
            {
                int w=bw+(button==2&&(recipe.Chrome is "Vista" or "7")?7:0);
                EraChromeWindow.DrawCaptionButton(g,new Rectangle(right-w,window.Y+2,w,18),palette,recipe.Chrome,(EraChromeWindow.CaptionAction)button,true,radius:2);
                right-=w;
            }
            Color explorerInk=hc?SystemColors.WindowText:Color.FromArgb(45,54,67);
            string era=recipe.Chrome=="Opsis"?"11":recipe.Chrome;
            int x=window.X+8;
            foreach(string role in new[]{"back","forward","up","refresh"})
            {
                if(!hc){using var icon=EraShellIconArt.Render(era,role,14);if(icon!=null)g.DrawImage(icon,x,window.Y+29,14,14);}
                x+=20;
            }
            Text("This PC",window.X+91,window.Y+31,110,explorerInk);
            int i=0;
            foreach(string role in new[]{"documents","pictures","folder","drive"})
            {
                int px=window.X+14+i*49,py=window.Y+57;
                if(!hc){using var icon=EraShellIconArt.Render(era,role,23);if(icon!=null)g.DrawImage(icon,px,py,23,23);}
                Text(role,px-4,py+27,48,explorerInk);
                i++;
            }
            // Render a menu schematic, not a purported native screenshot.
            bool modern=recipe.Menu is "11" or "Opsis" or "8" or "10";
            int mw=modern?176:151,mh=modern?165:152;
            int mx=recipe.Alignment=="Center"?(420-mw)/2:7,my=207-mh;
            var menu=new Rectangle(mx,my,mw,mh);
            Fill(menu,paper);Border(menu,edge);
            Text(recipe.Menu=="11"?"Pinned / All apps":recipe.Menu=="Opsis"?"Spectrum": "Start · "+recipe.Menu,mx+8,my+6,mw-16,ink,true);
            if(modern)
            {
                Fill(new Rectangle(mx+8,my+22,mw-16,12),hc?SystemColors.Control:dark?Color.FromArgb(68,76,88):Color.FromArgb(226,233,242));
                Text("Search",mx+12,my+24,mw-24,ink);
                int cols=recipe.Menu=="10"?3:4,cell=(mw-20)/cols;
                for(int n=0;n<12;n++)
                {
                    int tx=mx+10+n%cols*cell,ty=my+43+n/cols*31;
                    if(recipe.Menu is "8" or "10")Fill(new Rectangle(tx,ty,cell-4,27),hc?SystemColors.Control:Color.FromArgb(38,113,179));
                    if(!hc){using var icon=EraShellIconArt.Render(era,new[]{"folder","pictures","music","settings"}[n%4],17);if(icon!=null)g.DrawImage(icon,tx+(cell-21)/2,ty+3,17,17);}
                }
            }
            else
            {
                for(int n=0;n<6;n++)
                {
                    int y=my+24+n*18;
                    if(!hc){using var icon=EraShellIconArt.Render(era,new[]{"folder","documents","pictures","music","computer","settings"}[n],13);if(icon!=null)g.DrawImage(icon,mx+7,y,13,13);}
                    Text(new[]{"Programs","Documents","Pictures","Music","Computer","Settings"}[n],mx+25,y+3,mw-28,ink);
                }
            }
            Text("Power",mx+mw-38,my+mh-13,35,ink);
            Fill(new Rectangle(0,210,420,30),bar);
            int bx=recipe.Alignment=="Center"?156:4;
            if(!hc)OpsisStartButtonArt.Draw(g,new Rectangle(bx,211,38,28),recipe.Button);
            else Text("Start",bx,218,40,SystemColors.ControlText,true);
            for(int n=0;n<4;n++)
            {
                int ix=bx+43+n*30;
                Fill(new Rectangle(ix,216,25,18),hc?SystemColors.Window:Color.FromArgb(100,Color.White));
                if(!hc){using var icon=EraShellIconArt.Render(era,new[]{"folder","computer","pictures","settings"}[n],14);if(icon!=null)g.DrawImage(icon,ix+5,218,14,14);}
            }
            Text("12:00",383,220,35,hc?SystemColors.ControlText:recipe.Chrome=="11"?Color.Black:Color.White);
        }
        finally {g.Restore(state);}
    }
}
