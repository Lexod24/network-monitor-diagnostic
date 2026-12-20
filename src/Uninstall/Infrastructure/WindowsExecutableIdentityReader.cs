using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace NetworkMonitorApp
{
    internal sealed class WindowsExecutableIdentityReader : IExecutableIdentityReader
    {
        private const uint FileReadData = 0x00000001;
        private const uint OpenExisting = 3;
        private const uint OpenReparsePoint = 0x00200000;
        private const uint BackupSemantics = 0x02000000;
        private const int FileIdInfo = 18;

        [StructLayout(LayoutKind.Sequential)]
        private struct FileIdentifier
        {
            internal ulong Volume, Low, High;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FileDetails
        {
            internal FileAttributes Attributes;
            internal System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Modified;
            internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
            IntPtr security, uint disposition, uint flags, IntPtr template);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileDetails details);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind,
            out FileIdentifier id, uint length);

        public ExecutableIdentity Read(string path)
        {
            using (var lease = Open(path, false))
                return lease == null ? null : lease.Identity;
        }

        public ExecutableLease Acquire(string path)
        {
            return Open(path, true);
        }

        private static ExecutableLease Open(string path, bool protectFile)
        {
            bool transferred = false;
            var handles = new Stack<SafeFileHandle>();
            try
            {
                if (!UninstallCommandParser.Local(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    return null;
                string current = Path.GetPathRoot(path);
                if (new DriveInfo(current).DriveType != DriveType.Fixed) return null;

                // Hold each parent without delete sharing until the last metadata read.
                foreach (string part in path.Substring(3).Split('\\'))
                {
                    current = Path.Combine(current, part);
                    bool last = current == path;
                    uint access = last && protectFile ? FileReadData : 0u;
                    var handle = CreateFileW(current, access, last ? FileShare.Read : FileShare.ReadWrite,
                        IntPtr.Zero, OpenExisting, OpenReparsePoint | BackupSemantics, IntPtr.Zero);
                    handles.Push(handle);
                    FileDetails details;
                    if (handle.IsInvalid || !GetFileInformationByHandle(handle, out details) ||
                        (details.Attributes & FileAttributes.ReparsePoint) != 0 ||
                        ((details.Attributes & FileAttributes.Directory) != 0) == last) return null;
                    if (!last) continue;

                    FileIdentifier id;
                    if (!GetFileInformationByHandleEx(handle, FileIdInfo, out id,
                        (uint)Marshal.SizeOf(typeof(FileIdentifier))) || (id.Low == 0 && id.High == 0)) return null;
                    long size = ((long)details.SizeHigh << 32) | details.SizeLow;
                    long time = ((long)details.Modified.dwHighDateTime << 32) | (uint)details.Modified.dwLowDateTime;
                    var identity = new ExecutableIdentity(id.Volume, id.Low, id.High, size, time);
                    var lease = new ExecutableLease(path, identity, () => Close(handles));
                    transferred = true;
                    return lease;
                }
                return null;
            }
            catch (Exception e)
            {
                if (e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException ||
                    e is ArgumentException || e is NotSupportedException || e is EntryPointNotFoundException ||
                    e is DllNotFoundException) return null;
                throw;
            }
            finally
            {
                if (!transferred) Close(handles);
            }
        }

        private static void Close(Stack<SafeFileHandle> handles)
        {
            while (handles.Count != 0) handles.Pop().Dispose();
        }
    }
}
