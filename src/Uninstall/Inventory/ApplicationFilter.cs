using System;
using System.Text.RegularExpressions;

namespace NetworkMonitorApp
{
    internal static class ApplicationFilter
    {
        internal static string Normalize(string value)
        {
            return Regex.Replace((value ?? "").Trim(), @"\s+", " ").ToUpperInvariant();
        }

        internal static ProtectionReason HiddenReason(InstalledApplication app)
        {
            string name = Normalize(app.DisplayName);
            if (app.SystemComponent == 1 || !String.IsNullOrWhiteSpace(app.ParentKeyName) ||
                Regex.IsMatch(name, @"^KB[0-9]+$") || name.StartsWith("UPDATE FOR ", StringComparison.Ordinal))
                return ProtectionReason.WindowsComponent;
            switch (Normalize(app.ReleaseType))
            {
                case "UPDATE":
                case "UPDATE ROLLUP":
                case "HOTFIX":
                case "SERVICE PACK":
                case "SECURITY UPDATE":
                case "CRITICAL UPDATE":
                    return ProtectionReason.WindowsComponent;
            }
            return name.Length == 0 || name.IndexOf('\0') >= 0
                ? ProtectionReason.Ambiguous : ProtectionReason.None;
        }
    }
}
