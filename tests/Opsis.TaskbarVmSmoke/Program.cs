using System.Drawing;
using System.Text.Json;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.Widgets;
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if(args.Length!=1) return 2;
        var report=Path.GetFullPath(args[0]);
        var root=Path.Combine(Path.GetTempPath(),"opsis-taskbar-vm-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("OPSIS_APPDATA",root);
        var results=new List<string>();
        void Check(bool condition,string name)
        {
            if(!condition) throw new InvalidOperationException(name);
            results.Add(name); Console.WriteLine("PASS "+name);
        }
        try
        {
            Application.EnableVisualStyles();
            Check(!WindowsUpdateGuard.EvaluateStartup(),"fresh compatibility baseline");
            var profile=OpsisTaskbarDesigner.Default;
            Check(!profile.HoverPreview,"hover off by default");
            profile.ThumbnailStyle="Compact"; profile.HoverPreview=true;
            OpsisTaskbarDesigner.Save(profile);
            Check(OpsisTaskbarDesigner.Read().HoverPreview,"global profile round trip");
            OpsisTaskbarDesigner.SaveMonitorProfile("vm-test",profile);
            Check(OpsisTaskbarDesigner.ReadMonitorProfiles().TryGetValue("vm-test",out var saved) && saved.HoverPreview,"monitor profile round trip");
            using var source=new Form { Text="OPSIS Taskbar VM source",Size=new Size(400,220),StartPosition=FormStartPosition.CenterScreen };
            source.Show(); Application.DoEvents();
            var hwnd=source.Handle; var identity=TaskbarWindowPreview.Identity(hwnd);
            Check(TaskbarWindowPreview.MatchesWindow(hwnd,identity.Pid,identity.Thread),"real HWND identity");
            var work=Screen.FromControl(source).WorkingArea;
            var anchor=new Rectangle(work.Left+10,work.Bottom-44,140,40);
            TaskbarWindowPreview.Open(hwnd,source.Text,anchor,"Compact",expectedPid:identity.Pid,expectedThread:identity.Thread+1);
            Check(TaskbarWindowPreview.CurrentForTest==null,"stale identity rejected");
            TaskbarWindowPreview.Open(hwnd,source.Text,anchor,"Compact",hover:true,expectedPid:identity.Pid,expectedThread:identity.Thread);
            Application.DoEvents();
            var preview=TaskbarWindowPreview.CurrentForTest ?? throw new Exception("Hover preview missing");
            Check(preview.Visible && preview.HoverMode && preview.ThumbnailAttached,"real DWM hover thumbnail");
            TaskbarWindowPreview.CloseHoverOutside(anchor.Location);
            Check(ReferenceEquals(preview,TaskbarWindowPreview.CurrentForTest),"hover remains inside anchor");
            TaskbarWindowPreview.CloseHoverOutside(new Point(work.Left-100,work.Top-100));
            Check(TaskbarWindowPreview.CurrentForTest==null && !preview.ThumbnailAttached,"hover closes and releases DWM handle");
            TaskbarWindowPreview.Open(hwnd,source.Text,anchor,"Large");
            Application.DoEvents();
            var explicitPreview=TaskbarWindowPreview.CurrentForTest ?? throw new Exception("Explicit preview missing");
            Check(explicitPreview.Visible && !explicitPreview.HoverMode && explicitPreview.ThumbnailAttached,"explicit large DWM preview");
            TaskbarWindowPreview.Open(hwnd,source.Text,anchor,"Compact",hover:true);
            Check(ReferenceEquals(explicitPreview,TaskbarWindowPreview.CurrentForTest),"hover preserves explicit preview");
            source.Close(); Application.DoEvents(); TaskbarWindowPreview.ValidateCurrent();
            Check(TaskbarWindowPreview.CurrentForTest==null && !explicitPreview.ThumbnailAttached,"destroyed source closes explicit preview");
            File.WriteAllText(report,JsonSerializer.Serialize(new{passed=true,results},new JsonSerializerOptions{WriteIndented=true}));
            return 0;
        }
        catch(Exception ex)
        {
            Console.Error.WriteLine(ex);
            File.WriteAllText(report,JsonSerializer.Serialize(new{passed=false,results,error=ex.ToString()}));
            return 1;
        }
        finally { TaskbarWindowPreview.CloseCurrent(); try { Directory.Delete(root,true); } catch {} }
    }
}