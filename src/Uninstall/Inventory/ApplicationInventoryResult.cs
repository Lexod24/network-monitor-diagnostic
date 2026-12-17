using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal enum ProtectionReason
    {
        None, OwnApplication, WindowsComponent, Runtime, Driver, Security,
        MicrosoftPublisher, NoRemove, NoUninstallCommand, Ambiguous
    }

    internal sealed class ApplicationDecision
    {
        internal InstalledApplication Application { get; set; }
        internal bool Visible { get; set; }
        internal bool CanUninstall { get { return Visible && Reason == ProtectionReason.None; } }
        internal ProtectionReason Reason { get; set; }
    }

    internal sealed class ApplicationInventoryResult
    {
        internal readonly List<ApplicationDecision> Entries = new List<ApplicationDecision>();

        internal static ApplicationInventoryResult Read(IApplicationRegistry source, string ownDirectory)
        {
            var result = new ApplicationInventoryResult();
            var duplicates = new ApplicationDeduplicator();
            foreach (var app in ApplicationInventory.Read(source, duplicates))
            {
                var hidden = ApplicationFilter.HiddenReason(app);
                result.Entries.Add(new ApplicationDecision
                {
                    Application = app,
                    Visible = hidden == ProtectionReason.None,
                    Reason = hidden != ProtectionReason.None ? hidden :
                        ProtectedApplicationPolicy.Evaluate(app, ownDirectory, duplicates.Conflicts(app.Identity))
                });
            }
            return result;
        }
    }
}
