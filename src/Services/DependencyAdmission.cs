using System;
namespace MotionDesk.Services;
internal static class DependencyAdmission
{
    internal static bool IsRegisteredVersion(string? value) =>
        value != null && Version.TryParse(value, out var version) &&
        version.Build >= 0 && version.Revision >= 0 &&
        version.CompareTo(new Version(0, 0, 0, 0)) > 0;
}
