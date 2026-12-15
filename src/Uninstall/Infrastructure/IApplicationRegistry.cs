using System.Collections.Generic;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal interface IApplicationRegistry
    {
        bool Is64BitOperatingSystem { get; }
        string[] SubKeys(RegistryHive hive, RegistryView view);
        IDictionary<string, object> Read(RegistryHive hive, RegistryView view, string subKey);
    }
}
