using OpsisNewsCrawler.Plugin.Abstractions;
public sealed class Fixture : IOpsisNewsCrawlerPlugin, IPluginProfileAware
{
    private string _language = "unset";
    private string Folder => Path.GetDirectoryName(typeof(Fixture).Assembly.Location)!;
    public string Id=>"fixture.sdk2";
    public string Name=>"SDK2 VM fixture";
    public string Version=>"1.0.0";
    public event Action<string>? NavigationRequested { add{} remove{} }
    public void Start()
    {
        if(File.ReadAllText(Path.Combine(Folder,"mode.txt"))=="slow-start") Thread.Sleep(1500);
        if(File.ReadAllText(Path.Combine(Folder,"mode.txt"))=="dependency") WriteDependencyProof();
        File.WriteAllText(Path.Combine(Folder,"started.txt"),Environment.ProcessId.ToString());
        if(File.ReadAllText(Path.Combine(Folder,"mode.txt"))=="roundtrip")
            PluginFeeds.Register(new PluginFeed("fixture.news","Δοκιμή","Fixture",()=>new PluginFeedItem[]
            {
                new("language:"+_language)
            }));
        if(File.ReadAllText(Path.Combine(Folder,"mode.txt"))=="feed")
            PluginFeeds.Register(new PluginFeed("fixture.news","Δοκιμή","Fixture",()=>new PluginFeedItem[]
            {
                new("First item","https://example.com/news"),
                new("Unsafe link","file:///C:/Windows/win.ini"),
                new("Second item"),
                new(new string('x',513))
            }));
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void WriteDependencyProof() => File.WriteAllText(Path.Combine(Folder,"dependency-proof.txt"),
        Opsis.WorkerFixtureDependency.Proof.Read());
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
    public void SetLanguage(string code)
    {
        _language=code;
        File.AppendAllText(Path.Combine(Folder,"events.txt"),"language:"+code+Environment.NewLine);
    }
    public void SetHardwareProfile(string tier)=>File.AppendAllText(Path.Combine(Folder,"events.txt"),"hardware:"+tier+Environment.NewLine);
    public void SetTheme(bool dark,int background,int surface,int border,int text,int textMuted,int accent,double opacity)=>
        File.AppendAllText(Path.Combine(Folder,"events.txt"),"theme:"+dark+":"+accent+Environment.NewLine);
    public PluginAboutInfo GetAboutInfo()=>throw new NotSupportedException();
    public IReadOnlyList<PluginMenuItem> GetTrayMenuItems()=>Array.Empty<PluginMenuItem>();
    public IReadOnlyList<PluginNavigationItem> GetNavigationItems()=>Array.Empty<PluginNavigationItem>();
}