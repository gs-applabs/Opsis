using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using MotionDesk.Widgets;

namespace MotionDesk.UI;

// Reads a live window icon with bounded timeout and validates HWND identity.
// Never destroys a borrowed HICON. Extracts only local pinned file icons.
internal static class HistoricalTaskIcon
{
    internal static Bitmap? TryLoad(string? path,IntPtr hwnd,uint pid,uint thread,int side)
    {
        try
        {
            if(hwnd!=IntPtr.Zero)
            {
                if(!TaskbarWindowPreview.MatchesWindow(hwnd,pid,thread))return null;
                foreach(int kind in new[]{0,1})
                {
                    if(SendMessageTimeout(hwnd,0x007F,(IntPtr)kind,IntPtr.Zero,2,40,out var handle)==IntPtr.Zero||handle==IntPtr.Zero)continue;
                    if(!TaskbarWindowPreview.MatchesWindow(hwnd,pid,thread))return null;
                    using var borrowed=Icon.FromHandle(handle);
                    using var copy=(Icon)borrowed.Clone();
                    using var bitmap=copy.ToBitmap();
                    return new Bitmap(bitmap,side,side);
                }
                return null;
            }
            if(string.IsNullOrWhiteSpace(path)||!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\",StringComparison.Ordinal))return null;
            var root=Path.GetPathRoot(path);
            // Reject mapped or non-fixed drives before filesystem access.
            if(string.IsNullOrEmpty(root)||new DriveInfo(root).DriveType!=DriveType.Fixed||!File.Exists(path))return null;
            using var icon=Icon.ExtractAssociatedIcon(path);
            if(icon==null)return null;
            using var source=icon.ToBitmap();
            return new Bitmap(source,side,side);
        }
        catch(ArgumentException){return null;}
        catch(IOException){return null;}
        catch(UnauthorizedAccessException){return null;}
        catch(System.ComponentModel.Win32Exception){return null;}
        catch(ExternalException){return null;}
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint msg,IntPtr wp,IntPtr lp,uint flags,uint timeout,out IntPtr result);
}
