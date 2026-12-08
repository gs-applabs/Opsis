using System;
namespace MotionDesk.Services;
// Same strict four-component registration format as installer; not binary certification.
internal static class DependencyAdmission
{
    internal static bool IsRegisteredVersion(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 43) return false;
        var parts = value.Split('.');
        if (parts.Length != 4) return false;
        bool positive = false;
        foreach (var part in parts)
        {
            if (part.Length == 0 || !part.All(char.IsAsciiDigit) ||
                !int.TryParse(part, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int component)) return false;
            positive |= component > 0;
        }
        return positive;
    }
}
