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
            bool signature=recipe.Menu=="Opsis"&&!hc;
            var spectrum=SpectrumShellStyle.Current;
            bool dark=recipe.Menu is "8" or "10" or "Opsis";
            Color paper=hc?SystemColors.Window:dark?Color.FromArgb(40,44,51):Color.FromArgb(245,248,252);
            Color ink=hc?SystemColors.WindowText:dark?Color.White:Color.FromArgb(25,34,48);
            Color edge=hc?SystemColors.WindowText:Color.FromArgb(115,155,190);
            if(signature){paper=spectrum.Base;ink=spectrum.Ink;edge=spectrum.Edge;bar=spectrum.Base;}
            if(hc){desk=SystemColors.Desktop;bar=SystemColors.Control;}
            using var font=EraShellTypography.Create(recipe.Chrome,recipe.Chrome=="XP"?7.5f:8f,FontStyle.Regular,GraphicsUnit.Pixel);
            using var strong=EraShellTypography.Create(recipe.Chrome,9f,FontStyle.Bold,GraphicsUnit.Pixel);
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
            int right=window.Right-2;
            for(int button=2;button>=0;button--)
            {
                var action=(EraChromeWindow.CaptionAction)button;
                var m=EraChromeWindow.CaptionMetricsFor(recipe.Chrome,action);
                int w=Math.Max(10,(int)Math.Round(m.Width*.5)),h=Math.Max(7,(int)Math.Round(m.Height*.5));
                EraChromeWindow.DrawCaptionButton(g,new Rectangle(right-w,window.Y+2+(int)Math.Round(m.Top*.5),w,h),palette,recipe.Chrome,action,true,radius:2);
                right-=w+(int)Math.Round(m.Gap*.5);
            }
            Color explorerInk=hc?SystemColors.WindowText:Color.FromArgb(45,54,67);
            string era=recipe.Chrome;
            // The live browser already owns era-specific header ordering.
            // Reuse it here rather than presenting one modern header for all eras.
            var header=EraExplorerLayout.For(era);
            Color field=hc?SystemColors.Window:Color.White;
            Color band=hc?SystemColors.Control:era=="XP"?Color.FromArgb(236,233,216):
                era is "Vista" or "7"?Color.FromArgb(224,235,245):Color.FromArgb(239,242,246);
            int rowY=title.Bottom+1;
            foreach(string row in header.Rows)
            {
                int height=row=="commands"&&era is ("8" or "10")?24:13;
                var r=new Rectangle(window.X+2,rowY,window.Width-4,height);
                Fill(r,band);Border(r,edge);
                if(row=="commands")
                {
                    if(era is "8" or "10")
                    {
                        Text("File     Home     View",r.X+4,r.Y+1,r.Width-8,explorerInk,true);
                        Text("New     Copy     Paste     Layout",r.X+4,r.Y+12,r.Width-8,explorerInk);
                    }
                    else if(era=="XP")
                    {
                        int x=r.X+4;
                        foreach(string role in new[]{"back","forward","up","refresh"})
                        {
                            if(!hc){using var icon=EraShellIconArt.Render(era,role,11);if(icon!=null)g.DrawImage(icon,x,r.Y+1,11,11);}
                            x+=17;
                        }
                        Text("Folders    View",x,r.Y+1,r.Right-x-2,explorerInk);
                    }
                    else Text(era is "Vista" or "7"?"Organize     Views     New folder":"New     Copy     Paste     View",r.X+4,r.Y+1,r.Width-8,explorerInk);
                }
                else if(row=="address")
                {
                    int left=r.X+3;
                    if(header.NavigationAtAddress)
                    {
                        foreach(string role in header.UpAtAddress?new[]{"back","forward","up"}:new[]{"back","forward"})
                        {
                            if(!hc){using var icon=EraShellIconArt.Render(era,role,11);if(icon!=null)g.DrawImage(icon,left,r.Y+1,11,11);}
                            left+=13;
                        }
                    }
                    int search=header.SearchAtAddress?54:0;
                    var address=new Rectangle(left,r.Y+2,Math.Max(1,r.Right-left-search-4),9);
                    Fill(address,field);
                    Text(era=="XP"?"My Computer":"Computer › Documents",address.X+2,address.Y-1,address.Width-3,explorerInk);
                    if(search>0){Fill(new Rectangle(r.Right-search,r.Y+2,search-3,9),field);Text("Search",r.Right-search+3,r.Y+1,search-5,explorerInk);}
                }
                else if(row=="search")Text("Search (OPSIS)",r.X+4,r.Y+1,r.Width-8,explorerInk);
                else Text(era=="11"?"Documents     +":"Documents     +  (OPSIS tabs)",r.X+4,r.Y+1,r.Width-8,explorerInk);
                rowY+=height;
            }
            int i=0;
            foreach(string role in new[]{"documents","pictures","folder","drive"})
            {
                int px=window.X+14+i*49,py=rowY+7;
                if(!hc){using var icon=EraShellIconArt.Render(era,role,23);if(icon!=null)g.DrawImage(icon,px,py,23,23);}
                Text(role,px-4,py+27,48,explorerInk);
                i++;
            }
            // Render a menu schematic, not a purported native screenshot.
            bool modern=recipe.Menu is "11" or "Opsis" or "8" or "10";
            // Draw the same selected recipe's relative taskbar thickness,
            // alignment, button widths, and Task View choice.
            int barHeight=Math.Clamp((int)Math.Round(recipe.Thickness*.66),24,34);
            int barTop=240-barHeight;
            int mw=recipe.Menu=="8"?420:recipe.Menu=="10"?246:modern?176:recipe.Menu=="XP"?168:164;
            int mh=recipe.Menu=="8"?barTop:modern?165:152;
            int mx=recipe.Menu=="8"?0:recipe.Alignment=="Center"?(420-mw)/2:7;
            int my=recipe.Menu=="8"?0:barTop-3-mh;
            if(recipe.Menu=="8"&&!hc){paper=Color.FromArgb(37,0,95);edge=paper;}
            var menu=new Rectangle(mx,my,mw,mh);
            Fill(menu,paper);Border(menu,edge);
            if(recipe.Menu=="XP"&&!hc)Fill(new Rectangle(mx+1,my+1,mw-2,19),Color.FromArgb(38,99,198));
            Text(recipe.Menu=="11"?"Pinned / All apps":recipe.Menu=="Opsis"?"Spectrum": "Start · "+recipe.Menu,mx+8,my+6,mw-16,
                recipe.Menu=="XP"&&!hc?Color.White:ink,true);
            if(signature)
            {
                SpectrumShellStyle.Ribbon(g,new Rectangle(mx+1,my+18,mw-2,2),spectrum);
                Fill(new Rectangle(mx+8,my+26,mw-16,14),spectrum.Surface);
                Text("Search",mx+12,my+27,mw-24,ink);
                int rail=60;
                Fill(new Rectangle(mx+mw-rail-5,my+45,rail,mh-64),spectrum.Surface);
                Text("Quick access",mx+mw-rail-2,my+48,rail-3,ink,true);
                for(int n=0;n<4;n++)
                {
                    int y=my+62+n*20;
                    using var icon=EraShellIconArt.Render(era,new[]{"folder","computer","settings","desktop"}[n],13);
                    if(icon!=null)g.DrawImage(icon,mx+mw-rail-2,y,13,13);
                    Text(new[]{"Explorer","Computer","Settings","Tasks"}[n],mx+mw-rail+13,y,rail-15,ink);
                    Fill(new Rectangle(mx+8,y,mw-rail-22,16),spectrum.Surface);
                    Text(new[]{"Pinned app","Files","Media","All apps"}[n],mx+12,y+1,mw-rail-26,ink);
                }
            }
            else if(modern)
            {
                // 8.1-inspired work-area screen; 10 combines rail/list/tiles;
                // 11 retains a separate search and pins surface without live tiles.
                int tileX=mx+10,tileWidth=mw-20,tileY=my+43;
                if(recipe.Menu=="8")
                {
                    Text("User     Search",mx+mw-102,my+6,96,ink);
                    tileX=mx+34;tileWidth=mw-68;tileY=my+37;
                    Text("All apps",mx+34,my+mh-20,80,ink);
                }
                else if(recipe.Menu=="10")
                {
                    Fill(new Rectangle(mx+1,my+19,19,mh-20),hc?SystemColors.Control:Color.FromArgb(43,43,43));
                    Text("≡",mx+5,my+24,14,ink,true);
                    Text("A",mx+28,my+25,64,ink,true);
                    for(int n=0;n<5;n++)Text(new[]{"Apps","Documents","Explorer","Music","Settings"}[n],mx+29,my+38+n*18,78,ink);
                    tileX=mx+109;tileWidth=mw-117;tileY=my+37;
                    Text("Pinned",tileX,my+22,tileWidth,ink,true);
                }
                else
                {
                    Fill(new Rectangle(mx+8,my+22,mw-16,12),hc?SystemColors.Control:Color.FromArgb(226,233,242));
                    Text("Search",mx+12,my+24,mw-24,ink);
                }
                int cols=recipe.Menu=="8"?6:recipe.Menu=="10"?3:4,cell=tileWidth/cols;
                int count=recipe.Menu=="10"?9:12;
                for(int n=0;n<count;n++)
                {
                    int tx=tileX+n%cols*cell,ty=tileY+n/cols*31;
                    if(recipe.Menu is "8" or "10")Fill(new Rectangle(tx,ty,cell-4,27),hc?SystemColors.Control:Color.FromArgb(38,113,179));
                    if(!hc){using var icon=EraShellIconArt.Render(era,new[]{"folder","pictures","music","settings"}[n%4],17);if(icon!=null)g.DrawImage(icon,tx+(cell-21)/2,ty+3,17,17);}
                }
            }
            else
            {
                // XP Luna and the two Aero releases use separate program and
                // places columns, but only Aero has a dark glass places area.
                bool xp=recipe.Menu=="XP",seven=recipe.Menu=="7";
                int side=mx+mw*58/100;
                Color sideInk=hc?SystemColors.ControlText:xp?Color.FromArgb(32,54,78):Color.White;
                Color sideColor=hc?SystemColors.Control:xp?Color.FromArgb(211,228,250):
                    seven?Color.FromArgb(48,85,130):Color.FromArgb(30,39,47);
                Fill(new Rectangle(mx+1,my+22,side-mx-1,mh-38),hc?SystemColors.Window:Color.White);
                Fill(new Rectangle(side,my+22,mx+mw-side-1,mh-38),sideColor);
                for(int n=0;n<3;n++)
                {
                    int y=my+26+n*21;
                    if(!hc){using var icon=EraShellIconArt.Render(era,new[]{"folder","documents","music"}[n],13);if(icon!=null)g.DrawImage(icon,mx+7,y,13,13);}
                    Text(new[]{"Programs","Documents","Music"}[n],mx+24,y+3,side-mx-25,ink);
                }
                Text("All programs",mx+7,my+90,side-mx-9,ink,true);
                if(!xp)
                {
                    Fill(new Rectangle(mx+5,my+mh-29,side-mx-10,11),field);
                    Text(seven?"Search programs":"Start Search",mx+8,my+mh-29,side-mx-14,explorerInk);
                    Fill(new Rectangle(side+22,my+26,22,22),hc?SystemColors.Window:Color.FromArgb(170,195,222));
                    Text("User",side+7,my+49,mx+mw-side-10,sideInk);
                }
                int placesY=xp?my+30:my+63;
                for(int n=0;n<3;n++)Text(new[]{"Pictures","Computer","Control panel"}[n],side+5,placesY+n*14,mx+mw-side-7,sideInk);
                if(xp)
                {
                    Fill(new Rectangle(mx+1,my+mh-16,mw-2,15),hc?SystemColors.Control:Color.FromArgb(38,99,198));
                    Text("Log off     Turn off",mx+mw-100,my+mh-15,97,hc?SystemColors.ControlText:Color.White);
                }
                else
                {
                    Fill(new Rectangle(side+3,my+mh-17,mx+mw-side-6,14),sideColor);
                    Text(seven?"Shut down ›":"Power  Lock ›",side+5,my+mh-15,mx+mw-side-8,sideInk);
                }
            }
            if(modern)Text("Power",mx+mw-38,my+mh-13,35,ink);
            var historicalBar=EraTaskbarArt.For(recipe.Chrome);
            if(!hc&&historicalBar!=null)bar=historicalBar.Bar;
            Fill(new Rectangle(0,barTop,420,barHeight),bar);
            bool labeled=recipe.Chrome is "XP" or "Vista";
            int buttonWidth=labeled?90:Math.Clamp(recipe.Width/3,23,48);
            int taskCount=labeled?2:4;
            int startWidth=recipe.Chrome=="XP"?44:34;
            int gap=4,taskViewWidth=recipe.TaskView?22:0;
            int groupWidth=startWidth+gap+taskViewWidth+taskCount*(buttonWidth+gap);
            // Keep representative tasks clear of the separate notification area.
            int taskEnd=historicalBar!=null?318:380;
            int bx=recipe.Alignment=="Center"?(420-groupWidth)/2:4;
            if(recipe.Alignment=="Center")bx=Math.Max(4,Math.Min(bx,taskEnd-groupWidth));
            if(!hc)OpsisStartButtonArt.Draw(g,new Rectangle(bx,barTop+1,startWidth,barHeight-2),recipe.Button);
            else Text("Start",bx,barTop+6,startWidth,SystemColors.ControlText,true);
            int first=bx+startWidth+gap;
            if(recipe.TaskView)
            {
                int y=barTop+(barHeight-12)/2;
                Border(new Rectangle(first,y,12,9),hc?SystemColors.ControlText:recipe.Chrome=="11"?Color.Black:Color.White);
                Border(new Rectangle(first+3,y+3,12,9),hc?SystemColors.ControlText:recipe.Chrome=="11"?Color.Black:Color.White);
                first+=taskViewWidth;
            }
            for(int n=0;n<taskCount;n++)
            {
                int ix=first+n*(buttonWidth+gap),iy=barTop+(barHeight-18)/2;
                Fill(new Rectangle(ix,iy,buttonWidth,18),hc?SystemColors.Window:signature?(n==1?spectrum.Selected:spectrum.Surface):historicalBar!=null?(n==1?historicalBar.Active:historicalBar.Button):Color.FromArgb(100,Color.White));
                if(signature&&n==1)SpectrumShellStyle.ActiveMark(g,new Rectangle(ix,iy,buttonWidth,18),spectrum,false);
                if(!hc&&historicalBar?.Raised==true)Border(new Rectangle(ix,iy,buttonWidth,18),historicalBar.Edge);
                if(!hc&&n==1&&EraTaskbarArt.IconOnly(recipe.Chrome))EraTaskbarArt.DrawActiveIndicator(g,new Rectangle(ix,iy,buttonWidth,18),recipe.Chrome);
                if(!hc){using var icon=EraShellIconArt.Render(era,new[]{"folder","computer","pictures","settings"}[n],14);if(icon!=null)g.DrawImage(icon,labeled?ix+4:ix+(buttonWidth-14)/2,iy+2,14,14);}
                if(labeled)Text(n==0?"Documents":"Computer",ix+21,iy+4,buttonWidth-24,hc?SystemColors.ControlText:historicalBar?.Ink??Color.White);
            }
            var trayInk=hc?SystemColors.ControlText:signature?spectrum.Ink:historicalBar?.Ink??Color.White;
            if(historicalBar!=null)
            {
                if(!hc&&recipe.Chrome=="XP")Fill(new Rectangle(318,barTop,102,barHeight),EraTaskbarArt.TrayBackground("XP"));
                Text(EraTaskbarArt.TrayGlyph(recipe.Chrome),366,barTop+(barHeight-10)/2,15,trayInk);
                EraTaskbarArt.DrawTraySymbol(g,new Rectangle(344,barTop,18,barHeight),recipe.Chrome,"sound",trayInk,hc,70,false);
                EraTaskbarArt.DrawTraySymbol(g,new Rectangle(324,barTop,18,barHeight),recipe.Chrome,"network",trayInk,hc,link:HistoricalTrayStatus.LinkKind.Wireless);
            }
            Text("12:00",383,barTop+(barHeight-10)/2,35,trayInk);
        }
        finally {g.Restore(state);}
    }
}
