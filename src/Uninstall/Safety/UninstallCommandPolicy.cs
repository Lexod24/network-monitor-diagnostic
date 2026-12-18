using System;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace NetworkMonitorApp
{
    internal static class UninstallCommandPolicy
    {
        private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;

        internal static UninstallPlan Build(ApplicationDecision item, ApplicationInventoryResult inventory, ICommandFiles files)
        {
            var app = item.Application;
            string stamp = Fingerprint(app);
            if (!item.CanUninstall || !inventory.Entries.Contains(item) || String.IsNullOrWhiteSpace(app.UninstallString))
                return new UninstallPlan(PlanKind.Refused, PlanReason.Ineligible, stamp);
            try
            {
                if ((app.InstallLocation ?? "").Contains("%") || Regex.IsMatch(app.UninstallString, "%[^%]+%"))
                    return Fallback(PlanReason.Variables, stamp);
                if (app.WindowsInstaller == 1 || app.Identity.ProductCode.HasValue)
                    return MsiCommandBuilder.Build(app, files, stamp);
                return BuildExe(app, inventory, files, stamp);
            }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException || e is SecurityException ||
                    e is ArgumentException || e is NotSupportedException)) throw;
                return Fallback(PlanReason.UnsafeFile, stamp);
            }
        }

        private static UninstallPlan Fallback(PlanReason reason, string stamp)
        {
            return new UninstallPlan(PlanKind.Fallback, reason, stamp);
        }

        private static UninstallPlan BuildExe(InstalledApplication app, ApplicationInventoryResult inventory,
            ICommandFiles files, string stamp)
        {
            string exe, args;
            var reason = UninstallCommandParser.Parse(app.UninstallString, out exe, out args);
            if (reason != PlanReason.None) return Fallback(reason, stamp);

            string folder = Path.GetDirectoryName(exe);
            string location = UninstallCommandParser.Folder(app.InstallLocation);
            var roots = files.Roots.Where(UninstallCommandParser.Local).ToArray();
            if (Segment(exe, "Package Cache")) return Fallback(PlanReason.PackageCache, stamp);
            if (Denied(exe, files) || Generic(folder, roots)) return Fallback(PlanReason.DeniedPath, stamp);
            bool matches = false;
            if (!String.IsNullOrWhiteSpace(app.InstallLocation))
            {
                if (!UninstallCommandParser.Local(location) || Generic(location, roots) ||
                    Denied(location, files) || !CommandFiles.Safe(files, location, true))
                    return Fallback(PlanReason.InvalidLocation, stamp);
                if (Path.GetFileName(exe).Equals("Update.exe", IgnoreCase) &&
                    folder.Equals(Path.GetDirectoryName(location), IgnoreCase))
                    return Fallback(PlanReason.Squirrel, stamp);
                matches = Under(exe, location);
            }
            if (!matches && !roots.Any(root => Under(folder, root)))
                return Fallback(PlanReason.UnknownFolder, stamp);
            if (Shared(inventory, app, matches ? location : folder))
                return Fallback(PlanReason.SharedFolder, stamp);
            if (!CommandFiles.Safe(files, exe, false)) return Fallback(PlanReason.UnsafeFile, stamp);
            return new UninstallPlan(PlanKind.Exe, PlanReason.None, stamp, exe, args);
        }

        private static bool Shared(ApplicationInventoryResult inventory, InstalledApplication app, string folder)
        {
            foreach (var other in inventory.Entries.Select(x => x.Application))
            {
                if (other == app) continue;
                string dir = UninstallCommandParser.Folder(other.InstallLocation);
                if (dir.Equals(folder, IgnoreCase) || Under(dir, folder)) return true;
                string command = (other.UninstallString ?? "").TrimStart(' ', '"');
                if (Under(command, folder)) return true;
            }
            return false;
        }

        private static bool Under(string path, string folder)
        {
            return path.StartsWith(folder + "\\", IgnoreCase);
        }

        private static bool Segment(string path, string value)
        {
            return path.Split('\\').Any(part => part.Equals(value, IgnoreCase));
        }

        private static bool Generic(string path, string[] roots)
        {
            return path.Length <= 3 || roots.Any(root => root.Equals(path, IgnoreCase) || Under(root, path)) ||
                Regex.IsMatch(path, @"(?i)\\(users|programs|program files( \(x86\))?|programdata|appdata|local|roaming|public)$") ||
                Regex.IsMatch(path, @"(?i)^[a-z]:\\users\\[^\\]+$");
        }

        private static bool Denied(string path, ICommandFiles files)
        {
            return files.Denied.Any(root => !String.IsNullOrEmpty(root) &&
                (root.Equals(path, IgnoreCase) || Under(path, root))) ||
                Regex.IsMatch(path, @"(?i)\\(windows|temp|tmp|downloads|windowsapps|common files|package cache|microsoft)(\\|$)");
        }

        internal static string Fingerprint(InstalledApplication app)
        {
            var id = app.Identity;
            using (var buffer = new MemoryStream())
            using (var writer = new BinaryWriter(buffer, Encoding.Unicode))
            using (var hash = SHA256.Create())
            {
                writer.Write((int)id.Hive);
                writer.Write((int)id.View);
                foreach (string value in new[] { id.SubKey, id.ProductCode.ToString(), app.DisplayName,
                    app.Publisher, app.DisplayVersion, app.WindowsInstaller.ToString(), app.InstallLocation, app.UninstallString })
                {
                    writer.Write(value != null);
                    if (value != null) writer.Write(value);
                }
                writer.Flush();
                return Convert.ToBase64String(hash.ComputeHash(buffer.ToArray()));
            }
        }
    }
}
