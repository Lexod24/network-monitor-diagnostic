using System;
using System.Collections.Generic;
using System.IO;

namespace NetworkMonitorApp
{
    internal interface ICleanupStorage
    {
        bool DirectoryExists(string path);
        bool FileExists(string path);
        string[] Children(string path);
        IEnumerable<string> Directories(string path);
        IEnumerable<string> Files(string path);
        IEnumerable<FileAttributes> Ancestors(string path);
        FileAttributes Attributes(string path);
        DateTime Modified(string path);
        long Length(string path);
        IReviewedFile Inspect(string path);
    }

    internal interface IReviewedFile
    {
        bool Exists { get; }
        FileAttributes Attributes { get; }
        long Length { get; }
        DateTime LastWriteTimeUtc { get; }
        void Delete();
    }

    internal sealed class WindowsCleanupStorage : ICleanupStorage
    {
        public bool DirectoryExists(string path) { return Directory.Exists(path); }
        public bool FileExists(string path) { return File.Exists(path); }
        public string[] Children(string path) { return Directory.GetDirectories(path, "*", SearchOption.TopDirectoryOnly); }
        public IEnumerable<string> Directories(string path) { return Directory.EnumerateDirectories(path, "*", SearchOption.TopDirectoryOnly); }
        public IEnumerable<string> Files(string path) { return Directory.EnumerateFiles(path, "*", SearchOption.TopDirectoryOnly); }
        public IEnumerable<FileAttributes> Ancestors(string path)
        {
            for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
                yield return dir.Attributes;
        }
        public FileAttributes Attributes(string path) { return File.GetAttributes(path); }
        public DateTime Modified(string path) { return File.GetLastWriteTimeUtc(path); }
        public long Length(string path) { return new FileInfo(path).Length; }
        public IReviewedFile Inspect(string path) { return new ReviewedFile(path); }

        private sealed class ReviewedFile : IReviewedFile
        {
            private readonly FileInfo file;
            internal ReviewedFile(string path) { file = new FileInfo(path); }
            public bool Exists { get { return file.Exists; } }
            public FileAttributes Attributes { get { return file.Attributes; } }
            public long Length { get { return file.Length; } }
            public DateTime LastWriteTimeUtc { get { return file.LastWriteTimeUtc; } }
            public void Delete() { file.Delete(); }
        }
    }
}
