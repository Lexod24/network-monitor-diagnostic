using System;
using System.IO;

namespace NetworkMonitorApp
{
    internal sealed class CommandFiles : ICommandFiles
    {
        private static string Known(Environment.SpecialFolder folder)
        {
            return Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
        }

        public string SystemFolder { get { return Environment.SystemDirectory; } }
        public string[] Roots
        {
            get
            {
                return new[] { Known(Environment.SpecialFolder.ProgramFiles), Known(Environment.SpecialFolder.ProgramFilesX86),
                    Known(Environment.SpecialFolder.LocalApplicationData), Known(Environment.SpecialFolder.ApplicationData),
                    Known(Environment.SpecialFolder.CommonApplicationData) };
            }
        }

        public string[] Denied
        {
            get
            {
                return new[] { Known(Environment.SpecialFolder.Windows), Path.GetTempPath().TrimEnd('\\'),
                    Known(Environment.SpecialFolder.CommonProgramFiles), Known(Environment.SpecialFolder.CommonProgramFilesX86),
                    Known(Environment.SpecialFolder.DesktopDirectory), Known(Environment.SpecialFolder.MyDocuments),
                    AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\') };
            }
        }

        public bool Fixed(string drive) { return new DriveInfo(drive).DriveType == DriveType.Fixed; }
        public FileAttributes Attributes(string path) { return File.GetAttributes(path); }

        internal static bool Safe(ICommandFiles files, string path, bool directory)
        {
            if (!UninstallCommandParser.Local(path) || !files.Fixed(Path.GetPathRoot(path))) return false;
            // Inspect ancestors first so a redirected directory is never followed.
            string current = Path.GetPathRoot(path);
            foreach (var segment in path.Substring(3).Split('\\'))
            {
                current = Path.Combine(current, segment);
                var attributes = files.Attributes(current);
                if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                    ((attributes & FileAttributes.Directory) != 0) != (directory || current != path)) return false;
            }
            return true;
        }
    }
}
