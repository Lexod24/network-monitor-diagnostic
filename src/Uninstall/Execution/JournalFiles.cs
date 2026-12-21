using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace NetworkMonitorApp
{
    internal sealed class JournalFiles
    {
        private const int Limit = 1024 * 1024;
        private const uint OpenExisting = 3, CreateNew = 1, OpenLink = 0x200000;
        private const uint ReadWriteDelete = 0xC0010000;
        private readonly string root;

        internal JournalFiles(string root = null) { this.root = root; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Info
        {
            internal FileAttributes Attributes;
            internal System.Runtime.InteropServices.ComTypes.FILETIME Created, Access, Write;
            internal uint Volume, High, Low, Links, IndexHigh, IndexLow;
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
            IntPtr security, uint mode, uint flags, IntPtr template);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out Info info);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")]
        private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, ref int value, uint size);

        private static void Check(SafeFileHandle handle, bool directory)
        {
            Info info;
            if (handle.IsInvalid || !GetFileInformationByHandle(handle, out info) ||
                (info.Attributes & FileAttributes.ReparsePoint) != 0 ||
                ((info.Attributes & FileAttributes.Directory) != 0) != directory ||
                (!directory && info.Links != 1)) throw new IOException();
        }

        private string Pin(Stack<SafeFileHandle> handles)
        {
            string path = root;
            if (path == null)
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (String.IsNullOrEmpty(local)) throw new IOException();
                path = Path.Combine(local, @"NetworkSystemMonitor\Uninstall\Logs");
            }
            path = Path.GetFullPath(path);
            string parent = Path.GetPathRoot(path);
            if (parent.Length != 3 || new DriveInfo(parent).DriveType != DriveType.Fixed) throw new IOException();
            foreach (string part in path.Substring(3).Split('\\'))
            {
                parent = Path.Combine(parent, part);
                if (!Directory.Exists(parent)) Directory.CreateDirectory(parent);
                var handle = CreateFileW(parent, 0, FileShare.ReadWrite, IntPtr.Zero,
                    OpenExisting, OpenLink | 0x02000000, IntPtr.Zero);
                handles.Push(handle);
                Check(handle, true);
            }
            return path;
        }

        internal void Append(byte[] line, DateTime utc)
        {
            var handles = new Stack<SafeFileHandle>();
            try
            {
                string folder = Pin(handles);
                if (line.Length > Limit) throw new IOException();
                var logs = new List<string>();
                foreach (var path in Directory.GetFiles(folder, "nsm-*.jsonl"))
                {
                    string name = Path.GetFileNameWithoutExtension(path);
                    long ticks;
                    Guid nonce;
                    if (!String.Equals(Path.GetExtension(path), ".jsonl", StringComparison.OrdinalIgnoreCase) ||
                        (name.Length != 56 && (name.Length != 89 || name[56] != '-' ||
                            !Guid.TryParseExact(name.Substring(57), "N", out nonce))) ||
                        name[23] != '-' ||
                        !Int64.TryParse(name.Substring(4, 19), NumberStyles.None, CultureInfo.InvariantCulture, out ticks) ||
                        !Guid.TryParseExact(name.Substring(24, 32), "N", out nonce)) continue;
                    if (ticks > DateTime.MaxValue.Ticks) continue;
                    bool keep = ticks > utc.AddDays(-14).Ticks;
                    try
                    {
                        if (Access(path, null, false, keep) && keep) logs.Add(path);
                    }
                    catch (IOException) { continue; }
                    catch (UnauthorizedAccessException) { continue; }
                }
                logs.Sort(StringComparer.Ordinal);
                if (logs.Count > 0 && Access(logs[logs.Count - 1], line, false)) return;
                while (logs.Count >= 3)
                {
                    Access(logs[0], null, false);
                    logs.RemoveAt(0);
                }
                string firstId = Encoding.UTF8.GetString(line, 16, 36);
                string file = "nsm-" + utc.Ticks.ToString("D19", CultureInfo.InvariantCulture) +
                    "-" + Guid.ParseExact(firstId, "D").ToString("N") + ".jsonl";
                string target = Path.Combine(folder, file);
                if (File.Exists(target))
                    target = Path.Combine(folder, Path.GetFileNameWithoutExtension(file) + "-" +
                        Guid.NewGuid().ToString("N") + ".jsonl");
                Access(target, line, true);
            }
            finally
            {
                while (handles.Count > 0) handles.Pop().Dispose();
            }
        }

        private static bool Access(string path, byte[] line, bool create, bool inspectOnly = false)
        {
            using (var handle = CreateFileW(path, ReadWriteDelete, FileShare.None, IntPtr.Zero,
                create ? CreateNew : OpenExisting, OpenLink, IntPtr.Zero))
            {
                Check(handle, false);
                using (var file = new FileStream(handle, FileAccess.ReadWrite))
                {
                    if (!create)
                    {
                        string name = Path.GetFileNameWithoutExtension(path);
                        var first = Guid.ParseExact(name.Substring(24, 32), "N");
                        var stamp = new DateTime(Int64.Parse(name.Substring(4, 19), CultureInfo.InvariantCulture), DateTimeKind.Utc);
                        var header = Encoding.UTF8.GetBytes("{\"OperationId\":\"" + first + "\",\"Utc\":\"" +
                            stamp.ToString("O", CultureInfo.InvariantCulture) + "\"");
                        foreach (byte value in header)
                        {
                            int actual = file.ReadByte();
                            if (actual < 0)
                            {
                                // Only an empty file or an exact prefix can be a torn header.
                                line = null;
                                inspectOnly = false;
                                break;
                            }
                            if (actual != value) return false;
                        }
                        if (inspectOnly) return true;
                    }
                    if (line == null)
                    {
                        int remove = 1;
                        // FileDispositionInfo targets the validated handle, never a reopened path.
                        if (!SetFileInformationByHandle(handle, 4, ref remove, 4)) throw new IOException();
                        return false;
                    }
                    if (file.Length + line.Length > Limit) return false;
                    file.Seek(0, SeekOrigin.End);
                    file.Write(line, 0, line.Length);
                    return true;
                }
            }
        }
    }
}
