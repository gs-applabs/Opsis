using System.Runtime.InteropServices;

namespace MotionDesk.Services;

// Documented IFileOperation ABI. Execute only from the browser's STA thread.
// Native confirmation/progress remains enabled; do not suppress permanent
// deletion warnings, silently retry with DeleteFile, or request elevation.
internal static class NativeExplorerFileOperation
{
    private static readonly Guid FileOperationClass=new("3AD05575-8857-4850-9277-11B85BDB8E09");
    private static readonly Guid ShellItemId=new("43826D1E-E718-42EE-BC55-A1E261C37BFE");
    private const uint AllowUndo=0x40,NoConnectedElements=0x2000,WantNukeWarning=0x4000,RecycleOnDelete=0x80000,AddUndoRecord=0x20000000;
    [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        [PreserveSig] int Advise(IntPtr sink,out uint cookie);
        [PreserveSig] int Unadvise(uint cookie);
        [PreserveSig] int SetOperationFlags(uint flags);
        [PreserveSig] int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)]string message);
        [PreserveSig] int SetProgressDialog(IntPtr dialog);
        [PreserveSig] int SetProperties(IntPtr properties);
        [PreserveSig] int SetOwnerWindow(IntPtr owner);
        [PreserveSig] int ApplyPropertiesToItem(IntPtr item);
        [PreserveSig] int ApplyPropertiesToItems(IntPtr items);
        [PreserveSig] int RenameItem(IntPtr item,[MarshalAs(UnmanagedType.LPWStr)]string name,IntPtr sink);
        [PreserveSig] int RenameItems(IntPtr items,[MarshalAs(UnmanagedType.LPWStr)]string name);
        [PreserveSig] int MoveItem(IntPtr item,IntPtr folder,[MarshalAs(UnmanagedType.LPWStr)]string? name,IntPtr sink);
        [PreserveSig] int MoveItems(IntPtr items,IntPtr folder);
        [PreserveSig] int CopyItem(IntPtr item,IntPtr folder,[MarshalAs(UnmanagedType.LPWStr)]string? name,IntPtr sink);
        [PreserveSig] int CopyItems(IntPtr items,IntPtr folder);
        [PreserveSig] int DeleteItem(IntPtr item,IntPtr sink);
        [PreserveSig] int DeleteItems(IntPtr items);
        [PreserveSig] int NewItem(IntPtr folder,uint attributes,[MarshalAs(UnmanagedType.LPWStr)]string name,[MarshalAs(UnmanagedType.LPWStr)]string? template,IntPtr sink);
        [PreserveSig] int PerformOperations();
        [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern int SHCreateItemFromParsingName([MarshalAs(UnmanagedType.LPWStr)]string path,IntPtr bind,ref Guid iid,out IntPtr item);
    private static void Check(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr);}
    private static IntPtr Bind(string path)
    {
        Guid iid=ShellItemId;
        Check(SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out var ptr));
        if(ptr==IntPtr.Zero)throw new IOException("Shell item unavailable.");
        return ptr;
    }
    internal static bool Execute(string source,string? destination,IntPtr owner)
    {
        if(Thread.CurrentThread.GetApartmentState()!=ApartmentState.STA)throw new InvalidOperationException("Native shell command requires STA.");
        object? instance=null;IntPtr item=IntPtr.Zero,folder=IntPtr.Zero;
        try
        {
            var type=Type.GetTypeFromCLSID(FileOperationClass,true)!;
            instance=Activator.CreateInstance(type)??throw new IOException("Windows file operation unavailable.");
            var operation=(IFileOperation)instance;
            Check(operation.SetOwnerWindow(owner));
            Check(operation.SetOperationFlags(AllowUndo|AddUndoRecord|NoConnectedElements|(destination==null?RecycleOnDelete|WantNukeWarning:0u)));
            item=Bind(source);
            if(destination==null)Check(operation.DeleteItem(item,IntPtr.Zero));
            else {folder=Bind(destination);Check(operation.MoveItem(item,folder,null,IntPtr.Zero));}
            int hr=operation.PerformOperations();
            int abortedHr=operation.GetAnyOperationsAborted(out bool aborted);
            Check(hr);Check(abortedHr);
            return !aborted;
        }
        finally
        {
            if(folder!=IntPtr.Zero)Marshal.Release(folder);
            if(item!=IntPtr.Zero)Marshal.Release(item);
            if(instance!=null&&Marshal.IsComObject(instance))Marshal.ReleaseComObject(instance);
        }
    }
}
