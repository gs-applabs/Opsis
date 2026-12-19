using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using MotionDesk.UI;

internal static class SpectrumArtEvidence
{
    internal static void Export(string root)
    {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())
            throw new InvalidOperationException("Spectrum evidence requires an empty directory.");
        Directory.CreateDirectory(root);
        var samples=new List<object>();
        foreach(int size in new[]{16,24,32,48,96,256})
        {
            string dir=Path.Combine(root,size.ToString());Directory.CreateDirectory(dir);
            int cell=Math.Max(120,size+16),height=Math.Max(70,size+30),cols=6;
            using var sheet=new Bitmap(cell*cols,height*((EraShellIconArt.Roles.Length+cols-1)/cols));
            using var g=Graphics.FromImage(sheet);g.Clear(Color.White);
            using var darkSheet=new Bitmap(sheet.Width,sheet.Height);
            using var dg=Graphics.FromImage(darkSheet);dg.Clear(Color.FromArgb(21,29,48));
            using var font=new Font("Segoe UI",10f);
            for(int i=0;i<EraShellIconArt.Roles.Length;i++)
            {
                string role=EraShellIconArt.Roles[i];
                using var art=EraShellIconArt.Render("Opsis",role,size)??throw new InvalidOperationException(role);
                if(art.Size!=new Size(size,size))throw new InvalidOperationException("Wrong icon size");
                bool visible=false;
                for(int y=0;y<size&&!visible;y++)for(int x=0;x<size;x++)if(art.GetPixel(x,y).A>0){visible=true;break;}
                if(!visible)throw new InvalidOperationException("Empty Spectrum art: "+role);
                using var native=EraShellIconArt.Render("11",role,size)!;
                using var a=new MemoryStream();using var b=new MemoryStream();
                art.Save(a,ImageFormat.Png);native.Save(b,ImageFormat.Png);
                byte[] bytes=a.ToArray();
                if(role!="opsis"&&Convert.ToHexString(SHA256.HashData(bytes))==Convert.ToHexString(SHA256.HashData(b.ToArray())))
                    throw new InvalidOperationException("Windows 11 artwork reused: "+role);
                File.WriteAllBytes(Path.Combine(dir,role+".png"),bytes);
                samples.Add(new{role,size,path=$"{size}/{role}.png",sha256=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()});
                int x0=i%cols*cell,y0=i/cols*height;
                g.DrawImageUnscaled(art,x0+(cell-size)/2,y0+4);
                g.DrawString(role,font,Brushes.Black,x0+4,y0+size+8);
                dg.DrawImageUnscaled(art,x0+(cell-size)/2,y0+4);
                dg.DrawString(role,font,Brushes.White,x0+4,y0+size+8);
            }
            sheet.Save(Path.Combine(root,$"spectrum-{size}.png"),ImageFormat.Png);
            darkSheet.Save(Path.Combine(root,$"spectrum-dark-{size}.png"),ImageFormat.Png);
        }
        int states=ExportSurfaces(root);
        File.WriteAllText(Path.Combine(root,"manifest.json"),JsonSerializer.Serialize(new{sourceCommit=Environment.GetEnvironmentVariable("GITHUB_SHA"),count=samples.Count,iconSheets=12,surfaceSamples=states,visualAcceptance="Not reviewed",samples},new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine($"Spectrum component art: {samples.Count} checked samples; visual review pending");
    }
    private static int ExportSurfaces(string root)
    {
        int samples=0;
        foreach(bool dark in new[]{false,true})
        {
            var p=SpectrumShellStyle.For(dark);
            foreach(var bg in new[]{p.Base,p.Surface,p.Hover,p.Selected})
                if(MotionDesk.Services.TextContrast.Ratio(p.Ink,bg)<4.5)
                    throw new InvalidOperationException("Spectrum text contrast");
            if(MotionDesk.Services.TextContrast.Ratio(p.Cyan,p.Selected)<3)
                throw new InvalidOperationException("Spectrum active marker contrast");
            foreach(int dpi in new[]{96,144,192})
            {
                if(SpectrumShellStyle.RailWidth(300,dpi)<110)throw new InvalidOperationException("Rail width");
                var caption=EraChromeWindow.SpectrumCaptionPalette(p,true);
                using(var swatch=new Bitmap(44,34))
                {
                    using(var sg=Graphics.FromImage(swatch))
                        EraChromeWindow.DrawCaptionButton(sg,new Rectangle(0,0,44,34),caption,"Opsis",EraChromeWindow.CaptionAction.Minimize,true,spectrumPalette:p);
                    if(swatch.GetPixel(0,0).ToArgb()!=p.Base.ToArgb()||swatch.GetPixel(8,8).ToArgb()!=p.Surface.ToArgb())
                        throw new InvalidOperationException("Spectrum caption palette mismatch");
                }
                using var image=new Bitmap(360*dpi/96,140*dpi/96);
                using var g=Graphics.FromImage(image);g.Clear(p.Base);g.ScaleTransform(dpi/96f,dpi/96f);
                SpectrumShellStyle.Ribbon(g,new Rectangle(8,8,344,4),p);
                using var font=new Font("Segoe UI",10f);
                using var ink=new SolidBrush(p.Ink);
                for(int i=0;i<3;i++)
                {
                    var r=new Rectangle(8+i*116,24,106,38);
                    using var brush=new SolidBrush(i==0?p.Surface:i==1?p.Hover:p.Selected);
                    g.FillRectangle(brush,r);
                    if(i==2)SpectrumShellStyle.ActiveMark(g,r,p,false);
                    g.DrawString(new[]{"Normal","Hover","Active"}[i],font,ink,r.X+8,r.Y+8);
                }
                var palette=caption;
                for(int i=0;i<3;i++)
                for(int state=0;state<3;state++)
                {
                    var action=(EraChromeWindow.CaptionAction)i;
                    EraChromeWindow.DrawCaptionButton(g,new Rectangle(8+state*116+i*35,78,32,28),palette,"Opsis",action,true,hover:state==1,pressed:state==2,spectrumPalette:p);
                }
                image.Save(Path.Combine(root,$"surfaces-{(dark?"dark":"light")}-{dpi}.png"),ImageFormat.Png);
                samples++;
            }
        }
        return samples;
    }
}
