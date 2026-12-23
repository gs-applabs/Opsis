using System.Drawing;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.UI;
using MotionDesk.Widgets;

internal static class QuickSettingsEvidence
{
    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    private static void Pump(int milliseconds)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        do { Application.DoEvents(); Thread.Sleep(15); } while(clock.ElapsedMilliseconds<milliseconds);
    }

    internal static void Export(string root)
    {
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")
            throw new InvalidOperationException("Quick Settings review requires a disposable hosted VM.");
        root=Path.GetFullPath(root);
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())
            throw new InvalidOperationException("Review directory must be empty.");
        Directory.CreateDirectory(root);
        var profile=Path.Combine(Path.GetTempPath(),"opsis-quick-settings-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);
        Environment.SetEnvironmentVariable("OPSIS_APPDATA",profile);
        Exception? failure=null;
        var samples=new List<object>();
        var ui=new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                var settings=AppSettings.Load();
                settings.WidgetsThemeMode="Dark";
                settings.Save();
                using var owner=new WidgetWindow("quicksettings",40,40,420,500);
                owner.Show();
                Pump(350);
                var all=Descendants(owner).ToArray();
                var buttons=all.OfType<Button>().ToArray();
                var sliders=all.Where(c=>c.GetType().Name=="FlatSlider").ToArray();
                var plan=all.OfType<ComboBox>().Single();
                var scroll=all.OfType<Panel>().Single(p=>p.AutoScroll);
                if(owner.Handle==IntPtr.Zero || buttons.Length!=9 || sliders.Length!=2 ||
                    sliders.Any(c=>string.IsNullOrWhiteSpace(c.AccessibleName)) ||
                    buttons.Any(c=>string.IsNullOrWhiteSpace(c.AccessibleName)))
                    throw new InvalidOperationException("Native Quick Settings control inventory or accessible names invalid.");
                foreach(var mode in new[]{"Dark","Light"})
                {
                    settings=AppSettings.Load();
                    settings.WidgetsThemeMode=mode;
                    settings.Save();
                    ThemeManager.NotifyChanged();
                    Pump(100);
                    if(buttons.Any(b=>b.BackColor!=WidgetTheme.Surface||b.ForeColor!=WidgetTheme.TextPrimary) ||
                        plan.BackColor!=WidgetTheme.Surface||plan.ForeColor!=WidgetTheme.TextPrimary)
                        throw new InvalidOperationException("Quick Settings control colors did not follow widget theme.");
                    foreach(var size in new[]{new Size(300,220),new Size(420,500)})
                    {
                        owner.Size=size;
                        owner.PerformLayout();
                        Pump(120);
                        if(scroll.Width<=0||scroll.Height<=0||!scroll.AutoScroll ||
                            sliders.Any(c=>c.Width<32 || c.Height<=0))
                            throw new InvalidOperationException("Quick Settings scrolling region or slider geometry invalid.");
                        // All shortcuts must remain reachable by vertical scrolling, not
                        // disappear outside the scroll content in a compact widget.
                        foreach(var button in buttons)
                        {
                            scroll.ScrollControlIntoView(button);
                            owner.PerformLayout();
                            Pump(15);
                            var visible=scroll.RectangleToClient(button.RectangleToScreen(button.ClientRectangle));
                            if(!scroll.ClientRectangle.IntersectsWith(visible))
                                throw new InvalidOperationException("Quick Settings action outside scroll viewport: "+button.AccessibleName);
                        }
                        scroll.AutoScrollPosition=Point.Empty;
                        owner.PerformLayout();
                        var name=$"quick-settings-{mode.ToLowerInvariant()}-{owner.Width}x{owner.Height}.png";
                        var path=Path.Combine(root,name);
                        using(var image=new Bitmap(owner.Width,owner.Height))
                        {
                            owner.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
                            var colors=new HashSet<int>();
                            for(int y=0;y<image.Height;y+=8)
                            for(int x=0;x<image.Width;x+=8) colors.Add(image.GetPixel(x,y).ToArgb());
                            if(colors.Count<3)throw new InvalidOperationException("Quick Settings control capture appears blank.");
                            image.Save(path,ImageFormat.Png);
                        }
                        samples.Add(new{mode,width=owner.Width,height=owner.Height,dpi=owner.DeviceDpi,
                            path=name,sha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant(),
                            buttonCount=buttons.Length,sliderCount=sliders.Length,scrollEnabled=scroll.AutoScroll,
                            scrollWidth=scroll.Width,scrollHeight=scroll.Height,
                            audioEnabled=sliders[0].Enabled,brightnessEnabled=sliders[1].Enabled});
                    }
                }
                for(int i=0;i<3;i++)
                {
                    owner.Hide();Pump(60);
                    if(sliders.Any(c=>c.Enabled))throw new InvalidOperationException("Inactive Quick Settings controls not retired.");
                    owner.Show();Pump(160);
                    if(!owner.Visible)throw new InvalidOperationException("Quick Settings reactivation failed.");
                }
                owner.Dispose();
                if(!owner.IsDisposed||!owner.ResourcesReleased)
                    throw new InvalidOperationException("Quick Settings native owners retained on disposal.");
            }
            catch(Exception ex){failure=ex;}
        }){IsBackground=true};
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        if(!ui.Join(TimeSpan.FromSeconds(30)))throw new TimeoutException("Quick Settings native review timed out.");
        if(failure!=null)throw new InvalidOperationException("Quick Settings native review failed.",failure);
        File.WriteAllText(Path.Combine(root,"manifest.json"),JsonSerializer.Serialize(new{
            sourceCommit=Environment.GetEnvironmentVariable("GITHUB_SHA"),capture="WinForms DrawToBitmap (not DWM screenshot)",
            actualControlTree=true,hardwareWrites=false,physicalDpiCertification=false,physicalBrightnessCertification=false,
            physicalAudioCertification=false,activationCycles=3,disposed=true,visualAcceptance="Not reviewed",samples
        },new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine("PASS native Quick Settings control inventory, theme, layout, 3 activation cycles and disposal; 4 review captures.");
    }
}
