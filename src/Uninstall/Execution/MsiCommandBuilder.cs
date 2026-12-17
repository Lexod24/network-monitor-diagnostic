using System;
using System.IO;

namespace NetworkMonitorApp
{
    internal static class MsiCommandBuilder
    {
        internal static UninstallPlan Build(InstalledApplication app, ICommandFiles files, string fingerprint)
        {
            Guid code;
            if (app.WindowsInstaller != 1 || !Guid.TryParse(app.Identity.SubKey, out code) ||
                code == Guid.Empty || code != app.Identity.ProductCode)
                return new UninstallPlan(PlanKind.Fallback, PlanReason.InvalidMsi, fingerprint);

            string exe = Path.Combine(files.SystemFolder, "msiexec.exe");
            if (!CommandFiles.Safe(files, exe, false))
                return new UninstallPlan(PlanKind.Fallback, PlanReason.UnsafeFile, fingerprint);
            return new UninstallPlan(PlanKind.Msi, PlanReason.None, fingerprint, exe, "/x" + code.ToString("B"), code);
        }
    }
}
