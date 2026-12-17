using System;
using System.IO;
using System.Text.RegularExpressions;

namespace NetworkMonitorApp
{
    internal static class ProtectedApplicationPolicy
    {
        private const string OwnKey = "{5AA03A60-1278-4B18-9A25-4B7A443A6E48}_is1";

        internal static ProtectionReason Evaluate(InstalledApplication app, string ownDirectory, bool conflict)
        {
            string name = ApplicationFilter.Normalize(app.DisplayName);
            string publisher = ApplicationFilter.Normalize(app.Publisher);
            if (name.Contains("NETWORK & SYSTEM MONITOR") || publisher == "NETWORK & SYSTEM MONITOR" ||
                String.Equals(app.Identity.SubKey, OwnKey, StringComparison.OrdinalIgnoreCase))
                return ProtectionReason.OwnApplication;

            string own = LocalPath(ownDirectory);
            string location = LocalPath(app.InstallLocation);
            if (own != null && (Under(location, own) || OwnCommand(app.UninstallString, own) ||
                OwnCommand(app.QuietUninstallString, own))) return ProtectionReason.OwnApplication;

            if (Regex.IsMatch(name, @"\b(DEFENDER|ANTIVIRUS|ANTI-VIRUS|ANTI-MALWARE|ANTIMALWARE|ENDPOINT (PROTECTION|SECURITY)|INTERNET SECURITY|TOTAL SECURITY|WINDOWS SECURITY|FIREWALL|SECURITY AGENT)\b") ||
                Regex.IsMatch(name + " " + publisher, @"\b(ESET|BITDEFENDER|KASPERSKY|MALWAREBYTES|NORTON|MCAFEE|AVAST|AVG|SOPHOS|CROWDSTRIKE|SENTINELONE|TREND MICRO)\b"))
                return ProtectionReason.Security;
            if (Regex.IsMatch(name, @"\b(DRIVERS?|CHIPSET|DISPLAY AUDIO|GRAPHICS SOFTWARE|NETWORK ADAPTER|ETHERNET CONTROLLER|WI-FI SOFTWARE|RADEON SOFTWARE|AMD SOFTWARE|REALTEK HIGH DEFINITION AUDIO)\b"))
                return ProtectionReason.Driver;
            if ((name.Contains("VISUAL C++") && name.Contains("REDISTRIBUTABLE")) ||
                (name.Contains("RUNTIME") && (name.Contains(".NET") || name.Contains("WINDOWS DESKTOP") ||
                name.Contains("WEBVIEW2"))) || name.Contains("DIRECTX"))
                return ProtectionReason.Runtime;
            if (Regex.IsMatch(name, @"^(MICROSOFT )?WINDOWS( |$)") ||
                Regex.IsMatch(name, @"\b(WINDOWS UPDATE|WINDOWS COMPONENT|WINDOWS INSTALLER|KB[0-9]+)\b"))
                return ProtectionReason.WindowsComponent;
            if (publisher.Contains("MICROSOFT")) return ProtectionReason.MicrosoftPublisher;
            if (app.NoRemove == 1) return ProtectionReason.NoRemove;
            if (String.IsNullOrWhiteSpace(app.UninstallString)) return ProtectionReason.NoUninstallCommand;

            // This decision only governs inventory eligibility. Command validation belongs to PR 5.
            if (conflict || own == null || publisher.Length == 0 || name.Length == 0 ||
                String.IsNullOrWhiteSpace(app.Identity.SubKey) ||
                (!String.IsNullOrWhiteSpace(app.InstallLocation) && location == null) ||
                (app.WindowsInstaller == 1 && !app.Identity.ProductCode.HasValue) ||
                !BinaryFlag(app.SystemComponent) || !BinaryFlag(app.NoRemove) || !BinaryFlag(app.WindowsInstaller) ||
                app.UninstallString.IndexOf('\0') >= 0)
                return ProtectionReason.Ambiguous;
            return ProtectionReason.None;
        }

        private static bool BinaryFlag(int? value)
        {
            return !value.HasValue || value == 0 || value == 1;
        }

        private static bool OwnCommand(string command, string own)
        {
            if (String.IsNullOrWhiteSpace(command)) return false;
            string line = command.TrimStart();
            int end = line.StartsWith("\"", StringComparison.Ordinal)
                ? line.IndexOf('"', 1) : line.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (end < 0) return false;
            string exe = line[0] == '"' ? line.Substring(1, end - 1) : line.Substring(0, end + 4);
            return Under(LocalPath(exe), own);
        }

        private static bool Under(string path, string own)
        {
            return path != null && (path.Equals(own, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(own + "\\", StringComparison.OrdinalIgnoreCase));
        }

        private static string LocalPath(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return null;
            string path = value.Trim().Trim('"').Replace('/', '\\');
            if (!Regex.IsMatch(path, @"^[A-Za-z]:\\")) return null;
            try
            {
                string full = Path.GetFullPath(path).TrimEnd('\\');
                return full.Length > 2 ? full : null;
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (IOException) { return null; }
            catch (System.Security.SecurityException) { return null; }
        }
    }
}
