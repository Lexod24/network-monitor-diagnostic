using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace NetworkMonitorApp
{
    internal enum TargetedResult { Present, Absent, OtherViewPresent, AccessDenied, Incomplete, SystemError, IdentityChanged }

    internal interface ITargetedApplicationReader
    {
        TargetedResult Read(ApplicationIdentity id);
    }

    internal sealed class RegistryTargetedReader : ITargetedApplicationReader
    {
        private readonly Func<RegistryView, string> basePath;

        internal RegistryTargetedReader(Func<RegistryView, string> root) { basePath = root; }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegOpenKeyEx(SafeRegistryHandle key, string path, int options,
            int access, out SafeRegistryHandle result);

        public TargetedResult Read(ApplicationIdentity id)
        {
            bool both = Environment.Is64BitOperatingSystem;
            if (id == null || String.IsNullOrWhiteSpace(id.SubKey) || id.SubKey.IndexOfAny(new[] { '\\', '\0' }) >= 0 ||
                (id.Hive != RegistryHive.CurrentUser && id.Hive != RegistryHive.LocalMachine) ||
                (id.View != RegistryView.Registry32 && !(both && id.View == RegistryView.Registry64)))
                return TargetedResult.Incomplete;
            try
            {
                var current = Probe(id, id.View);
                if (!both) return current;
                var other = Probe(id, id.View == RegistryView.Registry32 ? RegistryView.Registry64 : RegistryView.Registry32);
                if (current != TargetedResult.Absent) return current;
                return other == TargetedResult.Present || other == TargetedResult.IdentityChanged
                    ? TargetedResult.OtherViewPresent : other;
            }
            catch (UnauthorizedAccessException) { return TargetedResult.AccessDenied; }
            catch (System.Security.SecurityException) { return TargetedResult.AccessDenied; }
            catch (System.IO.IOException) { return TargetedResult.Incomplete; }
            catch (ArgumentException) { return TargetedResult.SystemError; }
        }

        private TargetedResult Probe(ApplicationIdentity id, RegistryView view)
        {
            string root = basePath(view);
            if (String.IsNullOrWhiteSpace(root)) return TargetedResult.Incomplete;
            // RegistryKey.Handle on a predefined root may request write access.
            using (var hive = new SafeRegistryHandle(new IntPtr((int)id.Hive), false))
            {
                // Only ERROR_FILE_NOT_FOUND proves absence. Request KEY_QUERY_VALUE in the explicit view.
                SafeRegistryHandle handle;
                int error = RegOpenKeyEx(hive, root + "\\" + id.SubKey, 0, 1 | (int)view, out handle);
                using (handle)
                {
                    if (error == 2) return TargetedResult.Absent;
                    if (error == 5) return TargetedResult.AccessDenied;
                    if (error != 0) return TargetedResult.SystemError;
                    using (var key = RegistryKey.FromHandle(handle, view))
                    {
                        var marker = key.GetValue("WindowsInstaller", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                        Guid guid;
                        Guid? product = marker as int? == 1 && Guid.TryParse(id.SubKey, out guid) ? guid : (Guid?)null;
                        if (marker as int? == 1 && !product.HasValue) return TargetedResult.IdentityChanged;
                        return product == id.ProductCode ? TargetedResult.Present : TargetedResult.IdentityChanged;
                    }
                }
            }
        }
    }
}
