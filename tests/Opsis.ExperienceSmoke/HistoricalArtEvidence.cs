using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Forms;
using MotionDesk.UI;
using State=MotionDesk.UI.EraClassicControlArt.State;

// Headless production-art rendering, explicitly not a physical screenshot.
// No desktop changes, OS theme writes or reference assets are downloaded.
internal static class HistoricalArtEvidence
{
    private static readonly string[] Eras={"XP","Vista","7","8","10","11"};
    private static readonly int[] Sizes={16,24,32,48,96,256};
    private sealed record Sample(string Era,string Role,int Size,string Path,string Sha256);
    internal static void Export(string path)
    {
        string root=Path.GetFullPath(path);
        SpectrumArtEvidence.Export(Path.Combine(Path.GetDirectoryName(root)!, "spectrum-art"));
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())
            throw new InvalidOperationException("Historical art evidence requires an empty output directory.");
        Directory.CreateDirectory(root);
        if(!OpsisFileBrowser.HistoryMenuIndices(5,2).SequenceEqual(new[]{4,3,2,1,0})||
            OpsisFileBrowser.HistoryMenuIndices(64,32).Length!=17||
            OpsisFileBrowser.HistoryMenuIndices(65,32).Length!=0||OpsisFileBrowser.HistoryMenuIndices(5,-1).Length!=0)
            throw new InvalidOperationException("Historical location history bounds");
        var samples=new List<Sample>();
        // Ribbon tab comparisons use the same artist as the live WinForms tab strip.
        using(var tabs=new Bitmap(360,108))
        {
            using var tg=Graphics.FromImage(tabs);tg.Clear(Color.White);using var tf=new Font("Segoe UI",9f);
            int row=0;foreach(string era in new[]{"8","10"})
            {
                tg.DrawString(era,tf,Brushes.Black,4,row*54+12);
                string[] labels={"File","Home","View"};
                for(int i=0;i<labels.Length;i++)EraExplorerRibbon.DrawTab(tg,new Rectangle(40+i*100,row*54+8,100,30),labels[i],i==1,era,tf);
                row++;
            }
            tabs.Save(Path.Combine(root,"win8-win10-ribbon-tabs.png"),ImageFormat.Png);
        }
        // Separate command glyph evidence; leave historical file icon manifest schema unchanged.
        using(var sheet=new Bitmap(9*90,80))
        {
            using var cg=Graphics.FromImage(sheet);cg.Clear(Color.FromArgb(249,250,252));
            using var cf=new Font("Segoe UI",9f);var unique=new HashSet<string>();
            int i=0;
            foreach(var role in OpsisFileBrowser.ModernCommandRoles())
            {
                using var glyph=EraModernCommandArt.Render(role,24);using var stream=new MemoryStream();glyph.Save(stream,ImageFormat.Png);
                if(!unique.Add(Convert.ToHexString(SHA256.HashData(stream.ToArray()))))throw new InvalidOperationException("Duplicate command glyph");
                cg.DrawImageUnscaled(glyph,i*90+33,8);cg.DrawString(role,cf,Brushes.Black,i*90+5,38);i++;
            }
            sheet.Save(Path.Combine(root,"win11-command-glyphs.png"),ImageFormat.Png);
        }
        using var font=new Font("Segoe UI",10f);
        using var ink=new SolidBrush(Color.FromArgb(32,32,32));
        foreach(string era in Eras)
        foreach(int size in Sizes)
        {
            string relative=$"icons/{era}/{size}";
            Directory.CreateDirectory(Path.Combine(root,relative));
            int cell=Math.Max(120,size+16),height=Math.Max(70,size+30),columns=6;
            int rows=(EraShellIconArt.Roles.Length+columns-1)/columns;
            using var sheet=new Bitmap(cell*columns,height*rows,PixelFormat.Format32bppArgb);
            using var g=Graphics.FromImage(sheet);g.Clear(Color.White);
            for(int i=0;i<EraShellIconArt.Roles.Length;i++)
            {
                string role=EraShellIconArt.Roles[i];
                using var art=EraShellIconArt.Render(era,role,size)??throw new InvalidOperationException($"Missing artwork: {era}/{role}/{size}");
                if(art.Size!=new Size(size,size))throw new InvalidOperationException("Wrong icon size");
                string file=$"{relative}/{role}.png";
                string absolute=Path.Combine(root,file);
                art.Save(absolute,ImageFormat.Png);
                samples.Add(new(era,role,size,file,Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(absolute))).ToLowerInvariant()));
                int x=(i%columns)*cell,y=(i/columns)*height;
                g.DrawImageUnscaled(art,x+(cell-size)/2,y+4);
                g.DrawString(role,font,ink,new RectangleF(x+4,y+size+7,cell-8,20));
            }
            sheet.Save(Path.Combine(root,$"icons-{era}-{size}.png"),ImageFormat.Png);
        }
        // Role-first sheets: same physical pixel size and background for
        // all eras. They are assembled from the saved production PNGs.
        string comparisons=Path.Combine(root,"compare");
        Directory.CreateDirectory(comparisons);
        var roleSheets=new List<string>();
        var sameArt=new List<object>();
        foreach(string role in EraShellIconArt.Roles)
        {
            const int cell=276,left=72,top=48;
            int[] heights=Sizes.Select(side=>Math.Max(36,side+20)).ToArray();
            using var sheet=new Bitmap(left+cell*Eras.Length,top+heights.Sum()+10,PixelFormat.Format32bppArgb);
            using var g=Graphics.FromImage(sheet);g.Clear(Color.White);
            g.DrawString(role+" — OPSIS artwork only, historical comparison pending",font,ink,8,7);
            for(int col=0;col<Eras.Length;col++)g.DrawString(Eras[col],font,ink,left+col*cell+8,28);
            int y=top;
            for(int row=0;row<Sizes.Length;row++)
            {
                int side=Sizes[row],height=heights[row];
                g.DrawString(side+" px",font,ink,5,y+7);
                for(int col=0;col<Eras.Length;col++)
                {
                    int x=left+col*cell;
                    using var field=new SolidBrush(Color.FromArgb(244,247,250));
                    g.FillRectangle(field,x+2,y+2,cell-4,height-4);
                    string file=Path.Combine(root,"icons",Eras[col],side.ToString(),role+".png");
                    using var image=new Bitmap(file);
                    g.DrawImageUnscaled(image,x+(cell-side)/2,y+(height-side)/2);
                }
                // Shared artwork is factual evidence, not an automatic fail.
                foreach(var group in samples.Where(s=>s.Role==role&&s.Size==side).GroupBy(s=>s.Sha256).Where(group=>group.Count()>1))
                    sameArt.Add(new{role,size=side,eras=group.Select(s=>s.Era).ToArray(),sha256=group.Key});
                y+=height;
            }
            string relative="compare/"+role+".png";
            sheet.Save(Path.Combine(root,relative),ImageFormat.Png);
            roleSheets.Add(relative);
        }
        foreach(string era in Eras)
        {
            bool modern=EraModernControlArt.Supports(era);
            var states=Enum.GetValues<State>();
            using var sheet=new Bitmap(620,370);
            using var g=Graphics.FromImage(sheet);g.Clear(Color.White);
            g.DrawString($"OPSIS authored controls — {era} — 96 logical DPI",font,ink,8,7);
            for(int i=0;i<states.Length;i++)
            {
                var state=states[i];int x=8+i*122;
                g.DrawString(state.ToString(),font,ink,x,30);
                var button=new Rectangle(x,55,105,30);
                if(modern)EraModernControlArt.Button(g,button,era,state,false,1f);
                else EraClassicControlArt.DrawButton(g,button,era,state,false,1f);
                g.DrawString("OK",font,ink,x+39,61);
                var check=new Rectangle(x+10,100,20,20);
                var radio=new Rectangle(x+52,100,20,20);
                if(modern)
                {
                    EraModernControlArt.Check(g,check,era,state,CheckState.Checked);
                    EraModernControlArt.Radio(g,radio,era,true,state);
                    EraVolumeTrackBar.DrawModernChannel(g,new Rectangle(x+4,147,90,6),era,.5f,state!=State.Disabled);
                    EraVolumeTrackBar.DrawThumb(g,new Rectangle(x+35,137,18,24),era,state==State.Disabled,state==State.Pressed,state==State.Hover);
                }
                else
                {
                    EraClassicControlArt.DrawCheck(g,check,era,state,CheckState.Checked);
                    EraRadioButton.DrawGlyph(g,radio,era,true,state);
                    EraVolumeTrackBar.DrawChannel(g,new Rectangle(x+4,147,90,6),era);
                    EraVolumeTrackBar.DrawThumb(g,new Rectangle(x+35,137,18,24),era,state==State.Disabled,state==State.Pressed,state==State.Hover);
                }
            }
            g.DrawString("Determinate progress: 0 / 25 / 50 / 75 / 100%",font,ink,8,187);
            for(int i=0;i<=4;i++)EraBatchProgress.Draw(g,new Rectangle(8+i*122,214,105,20),era,i,4,1f,false);
            g.DrawString("Scroll bar states (native geometry fixture)",font,ink,8,248);
            for(int i=0;i<states.Length;i++)
                EraScrollBarArt.Draw(g,new Rectangle(8+i*122,276,105,17),false,era,17,27,60,states[i],states[i],states[i],new Point(-1,-1));
            g.DrawString("Component art only. Native host and physical DPI screenshots are separate.",font,ink,8,333);
            sheet.Save(Path.Combine(root,$"controls-{era}.png"),ImageFormat.Png);
        }
        // Render shared production reflection art on a fixed authored
        // swatch. This is not a DWM desktop photograph.
        using(var reflection=new Bitmap(620,220))
        {
            using var g=Graphics.FromImage(reflection);g.Clear(Color.White);
            for(int i=0;i<2;i++)
            for(int j=0;j<3;j++)
            {
                string era=i==0?"Vista":"7";
                var r=new Rectangle(8+j*202,30+i*92,194,44);
                var palette=EraChromeWindow.PreviewPalette(era,true,new WindowsAeroEffects.Appearance(Color.FromArgb(124,181,222),35,j*50));
                using var fill=new System.Drawing.Drawing2D.LinearGradientBrush(r,palette.Top,palette.Bottom,90f);
                g.FillRectangle(fill,r);
                AeroReflectionArt.Draw(g,r,era,j*50,true,true,false);
                g.DrawString(era+" / "+j*50+"%",font,ink,r.X,r.Bottom+3);
            }
            reflection.Save(Path.Combine(root,"aero-reflection-swatches.png"),ImageFormat.Png);
        }
        int expected=Eras.Length*EraShellIconArt.Roles.Length*Sizes.Length;
        if(samples.Count!=expected||samples.Select(s=>s.Path).Distinct(StringComparer.Ordinal).Count()!=expected)
            throw new InvalidOperationException("Incomplete historical art matrix");
        File.WriteAllText(Path.Combine(root,"manifest.json"),JsonSerializer.Serialize(new{
            schema=3,commandSheets=new[]{"win11-command-glyphs.png","win8-win10-ribbon-tabs.png"}.OrderBy(x=>x,StringComparer.Ordinal).ToArray(),sourceCommit=Environment.GetEnvironmentVariable("GITHUB_SHA"),run=Environment.GetEnvironmentVariable("GITHUB_RUN_ID"),
            scope="Production component art on hosted Windows; not reference matching, full window screenshots or physical acceptance",
            count=samples.Count,eras=Eras,sizes=Sizes,roles=EraShellIconArt.Roles,controlSheets=Eras.Select(e=>$"controls-{e}.png"),
            roleSheets,sameArt,visualAcceptance="Not reviewed",samples
        },new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine($"COMPLETE {samples.Count} icon files, {Eras.Length*Sizes.Length} era-size sheets, {roleSheets.Count} role comparison sheets, {Eras.Length} control sheets; visual acceptance pending");
    }
}
