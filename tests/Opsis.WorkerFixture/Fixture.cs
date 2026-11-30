using OpsisNewsCrawler.Plugin.Abstractions;
public sealed class Fixture : IOpsisNewsCrawlerPlugin
{
    private string Folder => Path.GetDirectoryName(typeof(Fixture).Assembly.Location)!;
    public string Id=>"fixture.sdk2";
    public string Name=>"SDK2 VM fixture";
    public string Version=>"1.0.0";
    public event Action<string>? NavigationRequested { add{} remove{} }
    public void Start()
    {
        if(File.ReadAllText(Path.Combine(Folder,"mode.txt"))=="slow-start") Thread.Sleep(1500);
        File.WriteAllText(Path.Combine(Folder,"started.txt"),Environment.ProcessId.ToString());
    }
    public void Stop()=>File.WriteAllText(Path.Combine(Folder,"stopped.txt"),"stop");
    public void Pause(){}
    public void Resume(){}
    public void Refresh()
    {
        string mode=File.ReadAllText(Path.Combine(Folder,"mode.txt"));
        if(mode=="crash") Environment.Exit(91);
        if(mode=="hang")
        {
            File.WriteAllText(Path.Combine(Folder,"hung.txt"),"entered");
            Thread.Sleep(Timeout.Infinite);
        }
    }
    public void SetMode(string mode){}
    public void SetPosition(string position){}
    public void SetLanguage(string code){}
    public void SetTheme(bool dark,int background,int surface,int border,int text,int textMuted,int accent,double opacity){}
    public PluginAboutInfo GetAboutInfo()=>throw new NotSupportedException();
    public IReadOnlyList<PluginMenuItem> GetTrayMenuItems()=>Array.Empty<PluginMenuItem>();
    public IReadOnlyList<PluginNavigationItem> GetNavigationItems()=>Array.Empty<PluginNavigationItem>();
}