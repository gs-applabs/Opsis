using System;
using System.Runtime.InteropServices;
namespace MotionDesk.Services;
// Platform facts only; existing native provider checks and WindowsUpdateGuard remain authoritative.
internal static class WindowsPlatformCapabilities
{
    internal const int MinimumProductBuild = 26100;
    internal static bool SupportsProductBuild(int build) => SupportsBuild(build, MinimumProductBuild);
    // Main build admission is not an assertion of private shell ABI stability.
    internal static bool SameSupportedFamily(int left, int right) =>
        left == right && SupportsProductBuild(left);
    internal static int CurrentBuild => OperatingSystem.IsWindows() ? Environment.OSVersion.Version.Build : 0;
    internal static bool SupportsBuild(int actual, int minimum) => actual > 0 && minimum > 0 && actual >= minimum;
    internal static bool IsSupportedHost => OperatingSystem.IsWindows() &&
        RuntimeInformation.ProcessArchitecture == Architecture.X64 && SupportsProductBuild(CurrentBuild);
    internal static bool CanRequestNativeMutation(int actual, int minimum, bool safeMode, bool compatibilityHold) =>
        SupportsProductBuild(actual) && SupportsBuild(actual, minimum) && !safeMode && !compatibilityHold;
}
