using System;
using System.Collections.Generic;
using System.IO;

namespace MotionDesk.UI;

// Pure path-to-segments mapping. Navigation still goes through the existing
// local-folder validation and reparse rejection in OpsisFileBrowser.Navigate.
internal static class EraExplorerBreadcrumbs
{
    internal sealed record Segment(string Label,string Path);
    internal static bool Supports(string era)=>era is "Vista" or "7" or "8" or "10" or "11" or "Opsis";
    internal static Segment[] Split(string path)
    {
        if(string.IsNullOrWhiteSpace(path)||!Path.IsPathFullyQualified(path))return Array.Empty<Segment>();
        var root=Path.GetPathRoot(path);
        if(string.IsNullOrEmpty(root)||root.StartsWith(@"\\",StringComparison.Ordinal))return Array.Empty<Segment>();
        var parts=new List<Segment>{new(root,root)};
        string current=root;
        foreach(string name in path.Substring(root.Length).Split(new[]{Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar},StringSplitOptions.RemoveEmptyEntries))
        {
            if(name is "." or "..")return Array.Empty<Segment>();
            current=Path.Combine(current,name);parts.Add(new(name,current));
        }
        return parts.ToArray();
    }
}
