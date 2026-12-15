using System;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal sealed class ApplicationIdentity
    {
        internal readonly RegistryHive Hive;
        internal readonly RegistryView View;
        internal readonly string SubKey;
        internal readonly Guid? ProductCode;

        internal ApplicationIdentity(RegistryHive hive, RegistryView view, string subKey, Guid? productCode)
        {
            Hive = hive;
            View = view;
            SubKey = subKey;
            ProductCode = productCode;
        }
    }
}
