using System.Runtime.InteropServices;

namespace MotionDesk.Widgets
{
    /// <summary>The process itself and all its descendants (Opsis and its WebView2 processes).</summary>
    internal static class ProcessTree
    {
        public static List<int> Of(int rootPid)
        {
            var parents = new Dictionary<int, List<int>>();
            IntPtr snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
            if (snap != IntPtr.Zero && snap != (IntPtr)(-1))
            {
                try
                {
                    var e = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
                    for (bool ok = Process32First(snap, ref e); ok; ok = Process32Next(snap, ref e))
                    {
                        int parent = (int)e.th32ParentProcessID;
                        if (!parents.TryGetValue(parent, out var l)) parents[parent] = l = new List<int>();
                        l.Add((int)e.th32ProcessID);
                    }
                }
                finally { CloseHandle(snap); }
            }
            var result = new List<int> { rootPid };
            for (int i = 0; i < result.Count; i++)
                if (parents.TryGetValue(result[i], out var kids)) foreach (int k in kids) if (!result.Contains(k)) result.Add(k);
            return result;
        }

        private const uint TH32CS_SNAPPROCESS = 2;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PROCESSENTRY32
        {
            public uint dwSize, cntUsage, th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID, cntThreads, th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
        }

        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32First(IntPtr snap, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32Next(IntPtr snap, ref PROCESSENTRY32 e);
    }
}
