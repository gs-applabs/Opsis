using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using MotionDesk.Services;
using System.IO;
using System.Linq;

namespace MotionDesk.Widgets
{
    // "DeskCursors" — διαχειριστής δείκτη ποντικιού μέσω του επίσημου registry μηχανισμού των
    // ίδιων των Windows (HKCU\Control Panel\Cursors + SystemParametersInfo), όχι τρίτου κώδικα.
    // Οι ρόλοι/ονόματα εδώ επαληθεύτηκαν έναντι πραγματικού registry state στη μηχανή-στόχο πριν
    // γραφτούν (Arrow/IBeam/Hand/Wait/AppStarting/No — οι πιο συχνά αλλαγμένοι ρόλοι σε ένα scheme).
    internal static class DeskCursorsEngine
    {
        public static readonly (string RegistryName, string LabelKey)[] Roles =
        {
            ("Arrow", "Cursors.RoleArrow"),
            ("IBeam", "Cursors.RoleIBeam"),
            ("Hand", "Cursors.RoleHand"),
            ("Wait", "Cursors.RoleWait"),
            ("AppStarting", "Cursors.RoleAppStarting"),
            ("No", "Cursors.RoleNo"),
            ("Help", "Cursors.RoleHelp"),
            ("Crosshair", "Cursors.RoleCrosshair"),
            ("UpArrow", "Cursors.RoleUpArrow"),
            ("SizeNWSE", "Cursors.RoleSizeNWSE"),
            ("SizeNESW", "Cursors.RoleSizeNESW"),
            ("SizeWE", "Cursors.RoleSizeWE"),
            ("SizeNS", "Cursors.RoleSizeNS"),
            ("SizeAll", "Cursors.RoleSizeAll"),
            ("Pin", "Cursors.RolePin"),
            ("Person", "Cursors.RolePerson"),
            ("NWPen", "Cursors.RoleNWPen"),
        };

        internal static string ExtendedRoleLabel(string role, bool greek) => role switch
        {
            "Help" => greek ? "Βοήθεια" : "Help",
            "Crosshair" => greek ? "Σταυρός επιλογής" : "Precision select",
            "UpArrow" => greek ? "Εναλλακτική επιλογή" : "Alternate select",
            "SizeNWSE" => greek ? "Διαγώνια αλλαγή μεγέθους ↘" : "Diagonal resize ↘",
            "SizeNESW" => greek ? "Διαγώνια αλλαγή μεγέθους ↗" : "Diagonal resize ↗",
            "SizeWE" => greek ? "Οριζόντια αλλαγή μεγέθους" : "Horizontal resize",
            "SizeNS" => greek ? "Κατακόρυφη αλλαγή μεγέθους" : "Vertical resize",
            "SizeAll" => greek ? "Μετακίνηση" : "Move",
            "Pin" => greek ? "Επιλογή τοποθεσίας" : "Location select",
            "Person" => greek ? "Επιλογή ατόμου" : "Person select",
            "NWPen" => greek ? "Χειρόγραφη εισαγωγή" : "Handwriting",
            _ => ""
        };

        private const string CursorsKeyPath = @"Control Panel\Cursors";

        internal static ShellAssetPack.Slot PackSlot(string role)
        {
            if (!Roles.Any(r => r.RegistryName == role)) throw new InvalidDataException("Unsupported cursor role: " + role);
            return new ShellAssetPack.Slot(CursorsKeyPath, role, "");
        }

        public static string? GetCursor(string registryName)
        {
            using var key = Registry.CurrentUser.OpenSubKey(CursorsKeyPath);
            var v = key?.GetValue(registryName) as string;
            return string.IsNullOrEmpty(v) ? null : v;
        }

        public static void SetCursor(string registryName, string? path)
        {
            ShellAssetPack.CheckWritable();
            _ = PackSlot(registryName);
            if (!string.IsNullOrEmpty(path)) ShellAssetPack.ValidateLocalAsset(path, true, allowAnimated: true);
            ShellAssetPack.ApplyCursorPreferences(new System.Collections.Generic.Dictionary<string, ShellAssetPack.Value>
            {
                [registryName] = string.IsNullOrEmpty(path) ? new(false, "", 0) : new(true, path, (int)RegistryValueKind.ExpandString)
            });
        }

        public static void ApplyNow(string schemeName = "Opsis Custom")
        {
            ShellAssetPack.CheckWritable();
            ShellAssetPack.ApplyCursorPreferences(new System.Collections.Generic.Dictionary<string, ShellAssetPack.Value>
            {
                [""] = new(true, schemeName, (int)RegistryValueKind.String)
            });
            RefreshCurrent();
        }

        private static int _refreshRunning, _refreshRequested;
        internal static void RefreshCurrent()
        {
            System.Threading.Interlocked.Exchange(ref _refreshRequested, 1);
            if (System.Threading.Interlocked.CompareExchange(ref _refreshRunning, 1, 0) != 0) return;
            _ = System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    // One worker even if a broadcast is blocked by another app.
                    while (System.Threading.Interlocked.Exchange(ref _refreshRequested, 0) != 0)
                    {
                        try
                        {
                            if (!SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, SPIF_SENDCHANGE))
                                RotatingLogger.Write("Cursor reload failed: " + Marshal.GetLastWin32Error());
                        }
                        catch (Exception ex) { RotatingLogger.Write("Cursor reload: " + ex.Message); }
                    }
                }
                finally
                {
                    System.Threading.Volatile.Write(ref _refreshRunning, 0);
                    if (System.Threading.Volatile.Read(ref _refreshRequested) != 0) RefreshCurrent();
                }
            });
        }

        public static void ResetAllToWindowsDefault()
        {
            ShellAssetPack.ApplyCursorPreferences(DefaultPreferences());
            RefreshCurrent();
        }

        internal static System.Collections.Generic.Dictionary<string, ShellAssetPack.Value> DefaultPreferences()
        {
            var values = Roles.ToDictionary(role => role.RegistryName, _ => new ShellAssetPack.Value(false, "", 0), StringComparer.Ordinal);
            values.Add("", new(true, "Windows Default", (int)RegistryValueKind.String));
            return values;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);
        private const uint SPI_SETCURSORS = 0x0057;
        private const uint SPIF_SENDCHANGE = 0x02;
    }
}
