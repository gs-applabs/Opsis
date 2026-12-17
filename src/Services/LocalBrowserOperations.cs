namespace MotionDesk.Services;

// Explicit single-item operations only. No overwrite, recursive copying,
// deletion, elevation, shell execution or network/reparse paths.
internal static class LocalBrowserOperations
{
    private static string LocalFolder(string path)
    {
        if(!ExplorerSessionStore.IsLocalFolderPath(path))throw new InvalidOperationException("Choose a local fixed or removable folder.");
        path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        if(!Directory.Exists(path))throw new DirectoryNotFoundException(path);
        return path;
    }
    private static string Child(string parent,string name)
    {
        if(string.IsNullOrWhiteSpace(name)||name.Length>255||name!=name.Trim()||name.EndsWith('.')||
            name is "." or ".."||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
            throw new ArgumentException("Invalid Windows file/folder name.");
        string stem=name.Split('.')[0].TrimEnd().ToUpperInvariant();
        if(stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"||
            (stem.Length==4&&(stem.StartsWith("COM")||stem.StartsWith("LPT"))&&"123456789¹²³".Contains(stem[3])))
            throw new ArgumentException("Reserved Windows device name.");
        string path=Path.GetFullPath(Path.Combine(parent,name));
        if(!string.Equals(Path.GetDirectoryName(path),parent,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid child path.");
        return path;
    }
    private static void RequireMissing(string path)
    {
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        try{_ = File.GetAttributes(path);}
        catch(FileNotFoundException){return;}
        catch(DirectoryNotFoundException){return;}
        throw new IOException("Destination already exists; no overwrite.");
    }
    private static string Source(string parent,string path,bool folder,long? bytes,DateTime modified)
    {
        parent=LocalFolder(parent);path=Path.GetFullPath(path);
        if(!string.Equals(Path.GetDirectoryName(path),parent,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Selection is not a direct child of the reviewed folder.");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        var attributes=File.GetAttributes(path);
        if((attributes&FileAttributes.ReparsePoint)!=0||((attributes&FileAttributes.Directory)!=0)!=folder)
            throw new IOException("Selected item changed.");
        FileSystemInfo info=folder?new DirectoryInfo(path):new FileInfo(path);
        info.Refresh();
        if(!info.Exists||info.LastWriteTime!=modified||(!folder&&((FileInfo)info).Length!=bytes))
            throw new IOException("Selected item changed; refresh the folder first.");
        return path;
    }
    internal static void CreateFolder(string parent,string name,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        parent=LocalFolder(parent);string target=Child(parent,name);
        RequireMissing(target);token.ThrowIfCancellationRequested();LocalFolder(parent);
        // Directory creation is non-destructive; a concurrent creator can win.
        Directory.CreateDirectory(target);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(target);
    }
    internal static void Rename(string parent,string path,bool folder,long? bytes,DateTime modified,string name,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        parent=LocalFolder(parent);string source=Source(parent,path,folder,bytes,modified),target=Child(parent,name);
        // Case-only rename is deliberately left to native Explorer.
        if(string.Equals(source,target,StringComparison.OrdinalIgnoreCase))throw new IOException("Use Windows Explorer for case-only renames.");
        RequireMissing(target);token.ThrowIfCancellationRequested();
        Source(parent,source,folder,bytes,modified);LocalFolder(parent);
        if(folder)Directory.Move(source,target);else File.Move(source,target,false);
    }
    internal static void Transfer(string parent,string path,bool folder,long? bytes,DateTime modified,string destination,bool move,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        parent=LocalFolder(parent);destination=LocalFolder(destination);
        string source=Source(parent,path,folder,bytes,modified),target=Child(destination,Path.GetFileName(source));
        if(folder&&(destination.Equals(source,StringComparison.OrdinalIgnoreCase)||
            destination.StartsWith(source.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Cannot move a folder into itself.");
        RequireMissing(target);
        if(move)
        {
            if(!string.Equals(Path.GetPathRoot(source),Path.GetPathRoot(target),StringComparison.OrdinalIgnoreCase))
                throw new IOException("Use native Explorer for cross-volume moves.");
            token.ThrowIfCancellationRequested();Source(parent,source,folder,bytes,modified);LocalFolder(destination);
            if(folder)Directory.Move(source,target);else File.Move(source,target,false);
            return;
        }
        if(folder)throw new NotSupportedException("Recursive folder copies use Windows Explorer.");
        // Stage a single copy, flush, and publish without overwrite. Cleanup
        // only the staging file created by this invocation.
        string temp=Child(destination,".opsis-copy-"+Guid.NewGuid().ToString("N")+".tmp");
        bool created=false;
        try
        {
            using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                created=true;var buffer=new byte[128*1024];int n;
                while((n=input.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();output.Write(buffer,0,n);}
                output.Flush(true);
                if(output.Length!=bytes)throw new IOException("Source length changed.");
            }
            token.ThrowIfCancellationRequested();Source(parent,source,false,bytes,modified);LocalFolder(destination);
            RequireMissing(target);File.Move(temp,target,false);created=false;
        }
        finally
        {
            if(created){try{MotionDesk.Containers.NativeMigration.RejectReparsePath(temp);File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
    }
}
