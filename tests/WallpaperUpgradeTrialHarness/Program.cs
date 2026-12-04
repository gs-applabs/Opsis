using System.Security.Cryptography;
using System.Text.Json;
using MotionDesk.Widgets;
using System.Runtime.InteropServices;

// A successful test must actually execute on the application runtime generation.
Console.WriteLine($"Runtime: {RuntimeInformation.FrameworkDescription}; {RuntimeInformation.ProcessArchitecture}");
if (Environment.Version.Major != 11)
    throw new InvalidOperationException("The OPSIS trial harness requires the .NET 11 runtime.");
if (OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture != Architecture.X64)
    throw new InvalidOperationException("The Windows OPSIS trial harness requires x64.");

string folder = Path.Combine(Path.GetTempPath(), "opsis-r90-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
try
{
    string original = Path.Combine(folder,"old.html");
    string candidate = Path.Combine(folder,"candidate.webm");
    string ticket = Path.Combine(folder,"sample-TRIAL.json");
    File.WriteAllText(original,"<canvas></canvas>");
    // Synthetic header only: tests admission and lease, NOT media validity.
    byte[] data = [0x1a,0x45,0xdf,0xa3,1,2,3,4];
    File.WriteAllBytes(candidate,data);
    string sha = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    var fields = new Dictionary<string,object>
    {
        ["schema"]=1, ["scope"]="desktop-session-trial-only", ["collection"]="add-on",
        ["wallpaperId"]="test", ["mode"]="Page", ["originalPath"]=original,
        ["originalFingerprint"]=new string('a',64), ["candidatePath"]=candidate,
        ["candidateSHA256"]=sha, ["candidateBytes"]=data.Length, ["profile"]=new[]{1280,720,30},
        ["bundleFingerprint"]=new string('b',64), ["productionEligible"]=false
    };
    void Write() => File.WriteAllText(ticket,JsonSerializer.Serialize(fields));
    void Check(bool ok,string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    void Reject(string name)
    {
        try { using var bad=WallpaperUpgradeTrial.Open(ticket); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or JsonException or InvalidOperationException or FormatException or ArgumentException)
        { Console.WriteLine("PASS "+name); return; }
        throw new Exception("Invalid ticket accepted: "+name);
    }
    Write();
    using (var trial = WallpaperUpgradeTrial.Open(ticket))
    {
        Check(trial.Matches("Page",original,false),"exact original");
        Check(!trial.Matches("Image",original,false),"wrong mode");
        Check(!trial.Matches("Page",candidate,false),"wrong original path");
        Check(trial.Uri==new Uri(candidate).AbsoluteUri,"candidate URI");
        if (OperatingSystem.IsWindows())
        {
            bool refused=false;
            try { using var writer=File.Open(candidate,FileMode.Open,FileAccess.Write,FileShare.ReadWrite); }
            catch (IOException) { refused=true; }
            Check(refused,"Windows write lease");
        }
    }
    using (File.Open(candidate,FileMode.Open,FileAccess.Write,FileShare.ReadWrite)) {}
    Check(true,"lease released");
    fields["mode"]="Video";Write();
    using (var trial = WallpaperUpgradeTrial.Open(ticket))
        Check(!trial.Matches("Video",original,true),"pinned monitor blocked");
    fields["mode"]="Page";fields["candidateSHA256"]=new string('0',64);Write();Reject("digest mismatch");
    fields["candidateSHA256"]=sha;fields["candidateBytes"]=data.Length+1;Write();Reject("size mismatch");
    fields["candidateBytes"]=data.Length;fields["productionEligible"]=true;Write();Reject("production flag");
    fields["productionEligible"]=false;fields["profile"]=new[]{1920,1080,59};Write();Reject("invalid profile");
    fields["profile"]=new[]{1280,720,30};fields["candidatePath"]=original;Write();Reject("original reused as candidate");
    fields["candidatePath"]=candidate;Write();File.WriteAllText(ticket,File.ReadAllText(ticket).Replace("\"schema\":1","\"schema\":1,\"schema\":1"));Reject("duplicate field");
    Check(File.ReadAllText(original)=="<canvas></canvas>","original unchanged");
    Console.WriteLine("All trial harness checks completed.");
}
finally { Directory.Delete(folder,true); }
