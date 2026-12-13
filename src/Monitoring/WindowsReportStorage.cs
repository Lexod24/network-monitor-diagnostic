using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace NetworkMonitorApp
{
    internal sealed class WindowsReportStorage : IReportStorage
    {
        public DateTime UtcNow { get { return DateTime.UtcNow; } }

        public void OpenLogs()
        {
            Directory.CreateDirectory(CsvLogger.LogDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + CsvLogger.LogDirectory + "\"") { UseShellExecute = true });
        }

        public void Save(string path, string text)
        {
            File.WriteAllText(path, text, new UTF8Encoding(true));
        }
    }
}
