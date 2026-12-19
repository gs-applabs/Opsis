using System;
using System.Windows.Forms;

namespace MotionDesk.Widgets
{
    // Compatibility surface for legacy callers. Deliberately has no native
    // registration, probe, keyboard hook, callback dispatch or HWND allocation.
    public sealed class HotkeyManager : NativeWindow, IDisposable
    {
        internal static bool GlobalKeyboardEnabled => false;
        internal int LastRegistrationError { get; private set; }
        private bool _disposed;
        private bool Denied()
        {
            LastRegistrationError=50; // policy denial, not a conflicting registration
            return false;
        }
        public bool RegisterCtrlAlt(char key,Action onPressed)=>Denied();
        public bool RegisterCtrlAlt(Keys key,Action onPressed)=>Denied();
        public bool RegisterCtrlAltShift(Keys key,Action onPressed)=>Denied();
        public bool RegisterCtrlShift(Keys key,Action onPressed)=>Denied();
        public bool RegisterCtrl(Keys key,Action onPressed)=>Denied();
        internal bool RegisterStartShortcut(Keys key,bool alternate,Action onPressed)=>Denied();
        internal bool RegisterAltTab(bool reverse,Action onPressed)=>Denied();
        internal bool RegisterWinTab(bool reverse,Action onPressed)=>Denied();
        public static readonly System.Collections.Generic.List<string> FailedCombos=new();
        public static string[] GetConflictCatalog()=>Array.Empty<string>();
        public static (bool Available,int Win32Error) Probe(Keys key,bool ctrl,bool alt,bool shift)=>(false,50);
        public static string TakeFailureSummary()
        {
            lock(FailedCombos){FailedCombos.Clear();return "";}
        }
        public void Dispose()
        {
            if(_disposed)return;
            _disposed=true;
        }
    }
}
