namespace NetworkMonitorApp
{
    internal interface IExecutableIdentityReader
    {
        ExecutableIdentity Read(string path);
        ExecutableLease Acquire(string path);
    }

    internal sealed class ExecutableIdentity
    {
        internal readonly ulong Volume, FileLow, FileHigh;
        internal readonly long Size, LastWriteTime;

        internal ExecutableIdentity(ulong volume, ulong low, ulong high, long size, long lastWriteTime)
        {
            Volume = volume;
            FileLow = low;
            FileHigh = high;
            Size = size;
            LastWriteTime = lastWriteTime;
        }

        internal bool Matches(ExecutableIdentity other)
        {
            return other != null && Volume == other.Volume && FileLow == other.FileLow &&
                FileHigh == other.FileHigh && Size == other.Size && LastWriteTime == other.LastWriteTime;
        }
    }
}
