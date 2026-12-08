using System;
using System.Runtime.InteropServices;
namespace MotionDesk.Services;
// Platform facts only; existing native provider checks and WindowsUpdateGuard remain authoritative.
internal static class WindowsPlatformCapabilities
{
    internal static int CurrentBuild => OperatingSystem.IsWindows() ? Environment.OSVersion.Version.Build : 0;
    internal static bool SupportsBuild(int actual, int minimum) => actual > 0 && minimum > 0 && actual >= minimum;
    internal static bool IsSupportedHost => OperatingSystem.IsWindows() &&
        RuntimeInformation.ProcessArchitecture == Architecture.X64 && SupportsBuild(CurrentBuild, 19041);
    internal static bool CanRequestNativeMutation(int actual, int minimum, bool safeMode, bool compatibilityHold) =>
        SupportsBuild(actual, minimum) && !safeMode && !compatibilityHold;
}
