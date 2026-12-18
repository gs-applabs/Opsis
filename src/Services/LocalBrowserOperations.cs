namespace MotionDesk.Services;

// Explicit local operations only. No overwrite, permanent deletion,
// elevation, shell execution or network/reparse paths.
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
    private sealed record CopyEntry(string Relative,bool Folder,long Length,DateTime Modified,FileAttributes Attributes);
    // Enumerate without following reparse points. Limit both count and depth
    // and repeat the inventory before publishing; do not silently skip files.
    private static CopyEntry[] Inventory(string root,CancellationToken token)
    {
        var entries=new List<CopyEntry>();
        var pending=new Stack<(string Path,int Depth)>();pending.Push((root,0));
        long bytes=0;
        while(pending.Count>0)
        {
            token.ThrowIfCancellationRequested();
            var item=pending.Pop();
            LocalFolder(item.Path);
            if(item.Depth>64)throw new IOException("Folder nesting exceeds 64 levels; use Windows Explorer.");
            foreach(var info in new DirectoryInfo(item.Path).EnumerateFileSystemInfos())
            {
                token.ThrowIfCancellationRequested();
                if(entries.Count>=10000)throw new IOException("Copy exceeds 10,000 entries; use Windows Explorer.");
                var attrs=info.Attributes;
                if((attrs&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked item excluded from bounded folder copy: "+info.FullName);
                bool folder=(attrs&FileAttributes.Directory)!=0;
                long length=folder?0:((FileInfo)info).Length;
                bytes=checked(bytes+length);
                if(bytes>20L*1024*1024*1024)throw new IOException("Copy exceeds 20 GiB; use Windows Explorer.");
                entries.Add(new(Path.GetRelativePath(root,info.FullName),folder,length,info.LastWriteTimeUtc,attrs));
                if(folder)pending.Push((info.FullName,item.Depth+1));
            }
        }
        return entries.OrderBy(x=>x.Relative,StringComparer.Ordinal).ToArray();
    }
    private static void CopyFolder(string source,string destination,string target,CancellationToken token,CopyEntry[]? reviewed=null)
    {
        var plan=Inventory(source,token);
        if(reviewed!=null&&!plan.SequenceEqual(reviewed))throw new IOException("Reviewed folder contents changed; refresh and try again.");
        var stage=Child(destination,".opsis-folder-copy-"+Guid.NewGuid().ToString("N"));
        bool staged=false;
        try
        {
            token.ThrowIfCancellationRequested();LocalFolder(destination);RequireMissing(stage);Directory.CreateDirectory(stage);staged=true;
            foreach(var entry in plan.Where(e=>e.Folder).OrderBy(e=>e.Relative.Count(c=>c==Path.DirectorySeparatorChar)))
            {
                token.ThrowIfCancellationRequested();
                var path=Path.Combine(stage,entry.Relative);
                MotionDesk.Containers.NativeMigration.RejectReparsePath(path);Directory.CreateDirectory(path);
            }
            foreach(var entry in plan.Where(e=>!e.Folder))
            {
                token.ThrowIfCancellationRequested();
                var from=Path.Combine(source,entry.Relative);var to=Path.Combine(stage,entry.Relative);
                MotionDesk.Containers.NativeMigration.RejectReparsePath(from);MotionDesk.Containers.NativeMigration.RejectReparsePath(to);
                var info=new FileInfo(from);
                if(!info.Exists||info.Length!=entry.Length||info.LastWriteTimeUtc!=entry.Modified)throw new IOException("Source changed: "+entry.Relative);
                File.Copy(from,to,false);
                if(new FileInfo(to).Length!=entry.Length)throw new IOException("Copied length differs: "+entry.Relative);
            }
            foreach(var entry in plan.Where(e=>e.Folder).OrderByDescending(e=>e.Relative.Count(c=>c==Path.DirectorySeparatorChar)))
                Directory.SetLastWriteTimeUtc(Path.Combine(stage,entry.Relative),entry.Modified);
            token.ThrowIfCancellationRequested();
            if(!Inventory(source,token).SequenceEqual(plan))throw new IOException("Source folder changed during copy.");
            LocalFolder(destination);RequireMissing(target);MotionDesk.Containers.NativeMigration.RejectReparsePath(stage);
            Directory.Move(stage,target);staged=false;
        }
        catch(Exception ex) when(staged)
        {
            // Do not recursively delete a staging tree which may have received
            // unrelated changes. Expose its exact path for explicit review.
            throw new IOException("Folder copy not published. Review retained staging folder: "+stage,ex);
        }
    }
    // Native shell confirmation/progress and undo, with a bounded preflight
    // for folders. No automatic permanent delete or copy/delete fallback.
    private sealed record NativePlan(string Parent,string Source,bool Folder,long? Bytes,DateTime Modified,
        string? Destination,string? Target,CopyEntry[]? Entries);
    private static NativePlan ReviewNativePlan(string parent,string path,bool folder,long? bytes,DateTime modified,string? destination,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string source=Source(parent,path,folder,bytes,modified);
        string? target=null;
        if(destination==null)
        {
            if(new DriveInfo(Path.GetPathRoot(source)!).DriveType!=DriveType.Fixed)
                throw new IOException("Use Windows Explorer to review recycling on this volume.");
        }
        else
        {
            destination=LocalFolder(destination);
            if(folder&&(destination.Equals(source,StringComparison.OrdinalIgnoreCase)||
                destination.StartsWith(source.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Cannot move a folder into itself.");
            target=Child(destination,Path.GetFileName(source));RequireMissing(target);
        }
        var entries=folder?Inventory(source,token):null;
        return new(parent,source,folder,bytes,modified,destination,target,entries);
    }
    private static void RequireNativeSession()
    {
        if(MotionDesk.Appearance.AppearanceService.IsolatedRun||RuntimeSessionPolicy.IsTerminating)
            throw new InvalidOperationException("File operation unavailable in this session.");
    }
    internal static async Task<bool> NativeFileOperation(string parent,string path,bool folder,long? bytes,DateTime modified,string? destination,IntPtr owner,CancellationToken token)
    {
        RequireNativeSession();
        if(Thread.CurrentThread.GetApartmentState()!=ApartmentState.STA||SynchronizationContext.Current==null)
            throw new InvalidOperationException("Native shell command requires the browser UI thread.");
        var plan=await Task.Run(()=>ReviewNativePlan(parent,path,folder,bytes,modified,destination,token),token);
        RequireNativeSession();token.ThrowIfCancellationRequested();
        // Recheck the root selection and collision immediately before the shell
        // takes over. The native shell can still encounter concurrent changes.
        Source(plan.Parent,plan.Source,plan.Folder,plan.Bytes,plan.Modified);
        if(plan.Target!=null){LocalFolder(plan.Destination!);RequireMissing(plan.Target);}
        if(!NativeExplorerFileOperation.Execute(plan.Source,plan.Destination,owner))return false;
        // A successful HRESULT alone is not evidence that the file or folder
        // was transferred. Do not equate inaccessible paths with absence.
        return await Task.Run(()=>{
            if(!MissingNativeSource(plan.Source))return false;
            if(plan.Target==null)return true;
            MotionDesk.Containers.NativeMigration.RejectReparsePath(plan.Target);
            if(plan.Folder)
            {
                if(!Directory.Exists(plan.Target))throw new IOException("Native move destination folder is missing.");
                var actual=Inventory(plan.Target,CancellationToken.None);
                var expected=plan.Entries!;
                if(actual.Length!=expected.Length||!actual.Select(x=>(x.Relative,x.Folder,x.Length)).SequenceEqual(expected.Select(x=>(x.Relative,x.Folder,x.Length))))
                    throw new IOException("Native folder move inventory differs; inspect source and destination.");
            }
            else if(!File.Exists(plan.Target)||new FileInfo(plan.Target).Length!=plan.Bytes)
                throw new IOException("Native move result differs; inspect source and destination.");
            return true;
        });
    }
    private static bool MissingNativeSource(string path)
    {
        try{_ = File.GetAttributes(path);return false;}
        catch(FileNotFoundException){return true;}catch(DirectoryNotFoundException){return true;}
    }
    private sealed record ClipboardCopy(string Path,string Parent,bool Folder,long? Length,DateTime Modified,string Target);
    private static ClipboardCopy ReviewClipboardItem(string path,string destination,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(!Path.IsPathFullyQualified(path))throw new IOException("Clipboard path is not absolute.");
        // Check the local path syntax before any filesystem query.
        if(!ExplorerSessionStore.IsLocalFolderSyntax(path))throw new IOException("Clipboard source must be local.");
        path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string parent=Path.GetDirectoryName(path)??throw new IOException("Cannot copy a volume root.");
        parent=LocalFolder(parent);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        var attrs=File.GetAttributes(path);
        if((attrs&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked clipboard items are not supported.");
        bool folder=(attrs&FileAttributes.Directory)!=0;
        FileSystemInfo info=folder?new DirectoryInfo(path):new FileInfo(path);
        long? length=folder?null:((FileInfo)info).Length;
        var source=Source(parent,path,folder,length,info.LastWriteTime);
        var target=Child(destination,Path.GetFileName(source));
        RequireMissing(target);
        if(folder&&(destination.Equals(source,StringComparison.OrdinalIgnoreCase)||
            destination.StartsWith(source.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Cannot copy a folder into itself.");
        return new(source,parent,folder,length,info.LastWriteTime,target);
    }
    internal static void CopyClipboardItem(string path,string destination,CancellationToken token)
        =>CopyClipboardBatch(new[]{path},destination,token);
    internal static void CopyClipboardBatch(string[] paths,string destination,CancellationToken token)
        =>TransferClipboardBatch(paths,destination,false,token);
    internal static void TransferClipboardBatch(string[] paths,string destination,bool move,CancellationToken token,IProgress<(int Completed,int Total)>? progress=null)
    {
        if(paths.Length is <1 or >32||paths.Any(p=>!ExplorerSessionStore.IsLocalFolderSyntax(p)))
            throw new IOException("Only 1–32 local clipboard items are supported.");
        destination=LocalFolder(destination);
        var plan=paths.Select(p=>ReviewClipboardItem(p,destination,token)).ToArray();
        if(plan.Select(x=>x.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=plan.Length||
            plan.Select(x=>x.Target).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=plan.Length)
            throw new IOException("Duplicate source or destination in clipboard.");
        foreach(var item in plan.Where(p=>p.Folder))
            if(plan.Any(other=>other.Path.StartsWith(item.Path.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Clipboard contains overlapping folder and child selections.");
        // Review the entire batch before publishing anything, including copy folders.
        var inventories=new Dictionary<string,CopyEntry[]>(StringComparer.OrdinalIgnoreCase);
        if(move)RequireNativeSession();
        long entries=0,bytes=0;
        foreach(var item in plan)
        {
            token.ThrowIfCancellationRequested();
            if(move&&!ExplorerClipboardPolicy.SameVolume(Path.GetPathRoot(item.Path),Path.GetPathRoot(destination)))
                throw new IOException("Clipboard move is same-volume only. Use Windows Explorer for cross-volume cut/paste.");
            long addEntries=1,addBytes=item.Length??0;
            if(item.Folder)
            {
                var inventory=Inventory(item.Path,token);
                inventories[item.Path]=inventory;
                addEntries+=inventory.Length;addBytes+=inventory.Sum(e=>e.Length);
            }
            if(!ExplorerBatchBudget.Fits(entries,bytes,addEntries,addBytes))
                throw new IOException("Clipboard batch exceeds 10,000 entries or 20 GiB; use Windows Explorer.");
            entries+=addEntries;bytes+=addBytes;
        }
        int completed=0;
        try
        {
            foreach(var item in plan)
            {
                token.ThrowIfCancellationRequested();
                TransferReviewed(item.Parent,item.Path,item.Folder,item.Length,item.Modified,destination,move,token,
                    item.Folder?inventories[item.Path]:null);
                completed++;
                // Observation cannot change the filesystem transaction outcome.
                try{progress?.Report((completed,plan.Length));}catch(Exception){}
            }
        }
        catch(Exception ex)
        {
            // Previous successful publications are retained; do not silently
            // roll them back by deleting potentially changed destination data.
            throw new IOException($"{(move?"Move":"Copy")} stopped after {completed}/{plan.Length} completed item(s). {ex.Message}",ex);
        }
    }

    internal static void Transfer(string parent,string path,bool folder,long? bytes,DateTime modified,string destination,bool move,CancellationToken token)
        =>TransferReviewed(parent,path,folder,bytes,modified,destination,move,token,null);
    private static void TransferReviewed(string parent,string path,bool folder,long? bytes,DateTime modified,string destination,bool move,CancellationToken token,CopyEntry[]? reviewed)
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
            RequireNativeSession();
            if(!ExplorerClipboardPolicy.SameVolume(Path.GetPathRoot(source),Path.GetPathRoot(target)))
                throw new IOException("Use native Explorer for cross-volume moves.");
            // Direct Move and clipboard Move now use the same bounded folder
            // preflight; reject nested links even for a same-volume rename.
            if(folder)
            {
                var actual=Inventory(source,token);
                if(reviewed!=null&&!actual.SequenceEqual(reviewed))throw new IOException("Reviewed folder contents changed; refresh and try again.");
            }
            token.ThrowIfCancellationRequested();RequireNativeSession();
            Source(parent,source,folder,bytes,modified);LocalFolder(destination);RequireMissing(target);
            if(folder)Directory.Move(source,target);else File.Move(source,target,false);
            return;
        }
        if(folder){CopyFolder(source,destination,target,token,reviewed);return;}
        // Stage a native single-file copy and publish without overwrite. Cleanup
        // only the staging file created by this invocation.
        string temp=Child(destination,".opsis-copy-"+Guid.NewGuid().ToString("N")+".tmp");
        bool created=false;
        try
        {
            // Let Windows copy the file, including supported file metadata and
            // alternate streams. Do not silently downgrade to a byte-only copy.
            LocalFolder(destination);RequireMissing(temp);
            token.ThrowIfCancellationRequested();Source(parent,source,false,bytes,modified);
            File.Copy(source,temp,false);created=true;
            MotionDesk.Containers.NativeMigration.RejectReparsePath(temp);
            if(new FileInfo(temp).Length!=bytes)throw new IOException("Source length changed.");
            token.ThrowIfCancellationRequested();Source(parent,source,false,bytes,modified);LocalFolder(destination);
            RequireMissing(target);File.Move(temp,target,false);created=false;
        }
        finally
        {
            if(created){try{MotionDesk.Containers.NativeMigration.RejectReparsePath(temp);File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
    }
}
