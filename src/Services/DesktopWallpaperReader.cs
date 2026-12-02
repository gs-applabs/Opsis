using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace MotionDesk.Services
{
    // Reads the user's CURRENT Windows desktop wallpaper (static image, or the current slideshow frame) so the "Desktop" wallpaper mode
    // can show it and put the clock/date/temperature overlay on top — the overlay then also works over a normal static wallpaper.
    public static class DesktopWallpaperReader
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, StringBuilder pvParam, uint fWinIni);
        private const uint SPI_GETDESKWALLPAPER = 0x0073;

        public sealed record Info(string? Uri, string Style, string Color, long Stamp);

        // Official IDesktopWallpaper vtable prefix, through GetPosition.
        // No wallpaper source, Spotlight mode, slideshow or registry mutation.
        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface INativeDesktopWallpaper
        {
            void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
            void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] out string wallpaper);
            void GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string path);
            void GetMonitorDevicePathCount(out uint count);
            void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out NativeRect rect);
            void SetBackgroundColor(uint color);
            void GetBackgroundColor(out uint color);
            void SetPosition(int position);
            void GetPosition(out int position);
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }
        private static readonly Guid DesktopWallpaperClass = new("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD");
        private static readonly object PositionGate = new();
        public static bool ValidPosition(int position) => position is >= 0 and <= 5;

        private static T WithNativeWallpaper<T>(Func<INativeDesktopWallpaper,T> operation)
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(6,2))
                throw new PlatformNotSupportedException("Windows native desktop wallpaper API unavailable.");
            object? instance = null;
            try
            {
                var type = Type.GetTypeFromCLSID(DesktopWallpaperClass,true)!;
                instance = Activator.CreateInstance(type) ?? throw new InvalidOperationException("Native desktop wallpaper unavailable.");
                return operation((INativeDesktopWallpaper)instance);
            }
            finally { if (instance != null && Marshal.IsComObject(instance)) Marshal.ReleaseComObject(instance); }
        }
        private static int ReadPosition(INativeDesktopWallpaper wallpaper)
        {
            wallpaper.GetPosition(out int position);
            if (!ValidPosition(position)) throw new InvalidOperationException("Unsupported native wallpaper position.");
            return position;
        }
        public static int ReadNativePosition()
        {
            lock (PositionGate) return WithNativeWallpaper(ReadPosition);
        }
        private static void CheckPositionWritable()
        {
            if (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold)
                throw new InvalidOperationException("Windows compatibility review required.");
        }
        internal static int ChangePosition(int expected, int requested, Func<int> read, Action<int> write, Action check)
        {
            if (!ValidPosition(expected) || !ValidPosition(requested)) throw new ArgumentOutOfRangeException(nameof(requested));
            check();
            if (read() != expected) throw new InvalidOperationException("Native wallpaper position changed; refresh first.");
            ShellPreferenceTransaction.Apply(new Dictionary<string,int> { ["position"] = expected },
                new Dictionary<string,int> { ["position"] = requested }, _ => read(), (_, value) => write(value), check);
            return read();
        }
        public static int ApplyNativePosition(int expected, int requested)
        {
            if (!ValidPosition(expected) || !ValidPosition(requested)) throw new ArgumentOutOfRangeException(nameof(requested));
            lock (PositionGate)
                return WithNativeWallpaper(wallpaper => ChangePosition(expected,requested,
                    () => ReadPosition(wallpaper),wallpaper.SetPosition,CheckPositionWritable));
        }

        // COLORREF is 0x00BBGGRR, unlike the UI's RGB hex representation.
        public static bool ValidNativeColor(uint color) => color <= 0x00FFFFFFu;
        public static uint PackNativeColor(byte red, byte green, byte blue) =>
            (uint)(red | (green << 8) | (blue << 16));
        public static System.Drawing.Color UnpackNativeColor(uint color)
        {
            if (!ValidNativeColor(color)) throw new ArgumentOutOfRangeException(nameof(color));
            return System.Drawing.Color.FromArgb((int)(color & 255), (int)((color >> 8) & 255), (int)((color >> 16) & 255));
        }
        private static uint ReadColor(INativeDesktopWallpaper wallpaper)
        {
            wallpaper.GetBackgroundColor(out uint color);
            if (!ValidNativeColor(color)) throw new InvalidOperationException("Unsupported native desktop color.");
            return color;
        }
        public static uint ReadNativeColor()
        {
            lock (PositionGate) return WithNativeWallpaper(ReadColor);
        }
        internal static uint ChangeNativeColor(uint expected, uint requested, Func<uint> read, Action<uint> write, Action check)
        {
            if (!ValidNativeColor(expected) || !ValidNativeColor(requested)) throw new ArgumentOutOfRangeException(nameof(requested));
            check();
            if (read() != expected) throw new InvalidOperationException("Native desktop color changed; refresh first.");
            ShellPreferenceTransaction.Apply(new Dictionary<string,uint> { ["color"] = expected },
                new Dictionary<string,uint> { ["color"] = requested }, _ => read(), (_, value) => write(value), check);
            return read();
        }
        public static uint ApplyNativeColor(uint expected, uint requested)
        {
            if (!ValidNativeColor(expected) || !ValidNativeColor(requested)) throw new ArgumentOutOfRangeException(nameof(requested));
            lock (PositionGate)
                return WithNativeWallpaper(wallpaper => ChangeNativeColor(expected,requested,
                    () => ReadColor(wallpaper),wallpaper.SetBackgroundColor,CheckPositionWritable));
        }

        public static Info Read()
        {
            string? uri = null; long stamp = 0;
            try
            {
                var sb = new StringBuilder(520);
                if (SystemParametersInfo(SPI_GETDESKWALLPAPER, (uint)sb.Capacity, sb, 0))
                {
                    var path = sb.ToString();
                    // Slideshow / Spotlight: the API can return an empty path — Windows keeps the current frame in TranscodedWallpaper
                    if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    {
                        var transcoded = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
                        if (File.Exists(transcoded)) path = transcoded;
                    }
                    if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    {
                        stamp = File.GetLastWriteTimeUtc(path).Ticks;
                        uri = new Uri(path).AbsoluteUri + "?v=" + stamp;     // the stamp busts the cache when a slideshow changes the file
                    }
                }
            }
            catch (Exception) { /* no wallpaper / access problem -> solid colour below */ }

            string style = "Fill";
            try
            {
                using var desktop = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
                var ws = desktop?.GetValue("WallpaperStyle")?.ToString() ?? "10";
                var tile = desktop?.GetValue("TileWallpaper")?.ToString() ?? "0";
                style = ws switch { "10" => "Fill", "6" => "Fit", "2" => "Stretch", "22" => "Span", _ => tile == "1" ? "Tile" : "Center" };
            }
            catch (Exception) { }

            string color = "#101418";
            try
            {
                using var colors = Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors");
                var parts = (colors?.GetValue("Background")?.ToString() ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 3 && int.TryParse(parts[0], out var r) && int.TryParse(parts[1], out var g) && int.TryParse(parts[2], out var b))
                    color = $"#{Math.Clamp(r, 0, 255):x2}{Math.Clamp(g, 0, 255):x2}{Math.Clamp(b, 0, 255):x2}";
            }
            catch (Exception) { }

            return new Info(uri, style, color, stamp);
        }
    }
}
