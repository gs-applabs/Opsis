using System;
using System.Windows.Forms;

namespace MotionDesk.Widgets;

// Legacy classification API retained for source compatibility. There is no
// native keyboard hook implementation or remap dispatch in this build.
internal sealed class DeskFlipReservedShortcuts : NativeWindow, IDisposable
{
    internal bool AltEnabled { get; set; }
    internal bool WinEnabled { get; set; }
    internal bool Installed=>false;
    internal DeskFlipReservedShortcuts(Action<bool,int> dispatch)
        =>throw new NotSupportedException("Windows/Microsoft 365 keyboard compatibility prohibits reserved remaps.");
    internal static int Classify(bool alt,bool win,bool ctrl,bool shift,bool altEnabled,bool winEnabled)
    {
        if(ctrl||alt==win)return 0;
        int family=alt&&altEnabled?1:win&&winEnabled?2:0;
        return shift?-family:family;
    }
    public void Dispose(){AltEnabled=WinEnabled=false;}
}
