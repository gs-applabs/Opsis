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
            }
            sheet.Save(Path.Combine(root,$"spectrum-{size}.png"),ImageFormat.Png);
        }
        File.WriteAllText(Path.Combine(root,"manifest.json"),JsonSerializer.Serialize(new{sourceCommit=Environment.GetEnvironmentVariable("GITHUB_SHA"),count=samples.Count,visualAcceptance="Not reviewed",samples},new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine($"Spectrum component art: {samples.Count} checked samples; visual review pending");
    }
}
