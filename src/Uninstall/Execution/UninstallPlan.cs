using System;
using System.IO;

namespace NetworkMonitorApp
{
    internal enum PlanKind { Msi, Exe, Fallback, Refused }
    internal enum PlanReason
    {
        None, Ineligible, InvalidMsi, Variables, InvalidCommand, Interpreter, Arguments,
        InvalidLocation, PackageCache, Squirrel, DeniedPath, SharedFolder, UnknownFolder, UnsafeFile
    }

    internal interface ICommandFiles
    {
        string SystemFolder { get; }
        string[] Roots { get; }
        string[] Denied { get; }
        bool Fixed(string drive);
        FileAttributes Attributes(string path);
    }

    // A snapshot for comparison only. Re-read inventory and validate again before any launch.
    internal sealed class UninstallPlan
    {
        internal readonly PlanKind Kind;
        internal readonly PlanReason Reason;
        internal readonly string Executable, Arguments, Fingerprint;
        internal readonly Guid? ProductCode;
        internal const string SettingsTarget = "ms-settings:appsfeatures";

        internal UninstallPlan(PlanKind kind, PlanReason reason, string fingerprint,
            string exe = null, string args = null, Guid? code = null)
        {
            Kind = kind;
            Reason = reason;
            Fingerprint = fingerprint;
            Executable = exe;
            Arguments = args;
            ProductCode = code;
        }
    }
}
