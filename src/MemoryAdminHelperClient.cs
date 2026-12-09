using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Globalization;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;

namespace NetworkMonitorApp
{
    internal sealed class MemoryAdminHelperClient : IDisposable
    {
        private readonly object gate = new object();
        private Process helperProcess;
        private NamedPipeServerStream pipe;
        private StreamReader reader;
        private StreamWriter writer;

        internal bool IsConnected { get { return pipe != null && pipe.IsConnected; } }

        internal void Start()
        {
            lock (gate)
            {
                if (IsConnected) return;
                if (pipe != null || helperProcess != null) Dispose();
                string helperPath = EnsureHelper();
                // Keep a read-only, non-delete-sharing handle open from the final hash
                // check through process creation and the helper handshake. The helper
                // lives in the user's profile, so this closes the replace-after-check
                // window for ordinary same-user file operations.
                using (FileStream imageLock = new FileStream(helperPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    ValidateLockedHelperImage(helperPath, imageLock);
                    string pipeName = "NetworkMonitorMemory-" + Guid.NewGuid().ToString("N");
                    PipeSecurity security = new PipeSecurity();
                    SecurityIdentifier currentUser = WindowsIdentity.GetCurrent().User;
                    security.AddAccessRule(new PipeAccessRule(currentUser, PipeAccessRights.ReadWrite, AccessControlType.Allow));
                    security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
                    security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
                    pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous, 4096, 4096, security);

                    ProcessStartInfo start = new ProcessStartInfo
                    {
                        FileName = helperPath,
                        Arguments = "--memory-helper " + pipeName,
                        UseShellExecute = true,
                        Verb = "runas",
                        WorkingDirectory = Path.GetDirectoryName(helperPath)
                    };
                    helperProcess = Process.Start(start);
                    if (helperProcess == null) throw new InvalidOperationException("The elevated helper did not start.");

                    IAsyncResult pending = pipe.BeginWaitForConnection(null, null);
                    DateTime connectionDeadline = DateTime.UtcNow.AddSeconds(30);
                    while (!pending.AsyncWaitHandle.WaitOne(250))
                    {
                        try
                        {
                            if (helperProcess.HasExited)
                            {
                                string detail = ReadHelperStartupFailure(pipeName);
                                throw new InvalidOperationException("The elevated memory helper exited before connecting (exit code " + helperProcess.ExitCode.ToString(CultureInfo.InvariantCulture) + ")" +
                                    (String.IsNullOrWhiteSpace(detail) ? "." : ": " + detail));
                            }
                        }
                        catch (InvalidOperationException) { throw; }
                        catch { }
                        if (DateTime.UtcNow >= connectionDeadline)
                            throw new TimeoutException("The elevated helper did not connect to its private pipe within 30 seconds.");
                    }
                    pipe.EndWaitForConnection(pending);
                    reader = new StreamReader(pipe, new UTF8Encoding(false), false, 1024, true);
                    writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, true) { AutoFlush = true };
                    if (!String.Equals(ReadResponseLine(5000), "READY", StringComparison.Ordinal))
                        throw new InvalidDataException("The elevated helper did not complete its handshake.");
                }
            }
        }

        private static void ValidateLockedHelperImage(string helperPath, Stream lockedImage)
        {
            byte[] expectedBytes;
            using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("NetworkMonitorApp.MemoryAdminHelper.exe"))
            {
                if (resource == null) throw new FileNotFoundException("The embedded memory helper is missing.");
                using (MemoryStream buffer = new MemoryStream())
                {
                    byte[] chunk = new byte[8192];
                    int read;
                    while ((read = resource.Read(chunk, 0, chunk.Length)) > 0)
                    {
                        if (buffer.Length + read > 8 * 1024 * 1024) throw new InvalidDataException("The embedded memory helper is too large.");
                        buffer.Write(chunk, 0, read);
                    }
                    expectedBytes = buffer.ToArray();
                }
            }
            string expectedHash;
            using (SHA256 sha = SHA256.Create()) expectedHash = BitConverter.ToString(sha.ComputeHash(expectedBytes)).Replace("-", String.Empty);
            lockedImage.Position = 0;
            string actualHash;
            using (SHA256 sha = SHA256.Create()) actualHash = BitConverter.ToString(sha.ComputeHash(lockedImage)).Replace("-", String.Empty);
            if (!String.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase) ||
                AssemblyName.GetAssemblyName(helperPath).Version != new Version(AppVersion.Current + ".0"))
                throw new InvalidDataException("The elevated memory helper failed final image validation.");
        }

        internal MemoryAdminTrimResult Trim(int ownerProcessId, int foregroundProcessId, bool foregroundIsFullScreen, MemoryProcessSnapshot[] candidates)
        {
            lock (gate)
            {
                if (!IsConnected || candidates == null || candidates.Length == 0) return new MemoryAdminTrimResult();
                int count = Math.Min(MemoryOptimizerPolicy.MaximumProcessesPerPass, candidates.Length);
                StringBuilder payload = new StringBuilder("TRIM|");
                payload.Append(ownerProcessId).Append('|').Append(foregroundProcessId).Append('|').Append(foregroundIsFullScreen ? '1' : '0').Append('|');
                for (int i = 0; i < count; i++)
                {
                    MemoryProcessSnapshot item = candidates[i];
                    if (item == null || item.ProcessId <= 4 || item.StartTimeUtcTicks <= 0) continue;
                    if (payload[payload.Length - 1] != '|') payload.Append(';');
                    payload.Append(item.ProcessId).Append(',').Append(item.StartTimeUtcTicks).Append(',')
                        .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(item.Name ?? String.Empty)));
                }
                writer.WriteLine(payload.ToString());
                string response = ReadResponseLine(1500);
                if (String.IsNullOrEmpty(response)) throw new IOException("The elevated helper disconnected.");
                string[] fields = response.Split('|');
                int trimmed;
                long bytes;
                int measured;
                if (fields.Length != 4 || !Int32.TryParse(fields[3], out measured) || fields[0] != "OK" || !Int32.TryParse(fields[1], out trimmed) || !Int64.TryParse(fields[2], out bytes))
                    throw new InvalidDataException("The elevated helper returned an invalid response.");
                return new MemoryAdminTrimResult { ProcessCount = trimmed, MeasuredCount = measured, EstimatedBytes = Math.Max(0, bytes) };
            }
        }

        private string ReadResponseLine(int timeoutMilliseconds)
        {
            Task<string> pending = reader.ReadLineAsync();
            if (!pending.Wait(timeoutMilliseconds))
            {
                try { pipe.Dispose(); } catch { }
                throw new TimeoutException("The elevated helper did not respond within " + timeoutMilliseconds.ToString(CultureInfo.InvariantCulture) + " ms.");
            }
            return pending.GetAwaiter().GetResult();
        }

        internal static bool IsValidHelperImageLength(long length) { return length >= 4096 && length <= 8L * 1024L * 1024L; }

        private static string ReadHelperStartupFailure(string pipeName)
        {
            try
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetworkMonitor", "Logs", "memory-helper-" + pipeName + ".log");
                if (!File.Exists(path)) return null;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                return lines.Length < 2 ? null : lines[lines.Length - 1];
            }
            catch { return null; }
        }

        private static string EnsureHelper()
        {
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetworkMonitor", "MemoryHelper", AppVersion.Current);
            Directory.CreateDirectory(directory);
            string helperPath = Path.Combine(directory, "MemoryAdminHelper.exe");
            Version expected = new Version(AppVersion.Current + ".0");
            string resourceName = "NetworkMonitorApp.MemoryAdminHelper.exe";
            byte[] helperBytes;
            using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (resource == null) throw new FileNotFoundException("The embedded memory helper is missing.");
                using (MemoryStream buffer = new MemoryStream())
                {
                    byte[] chunk = new byte[8192];
                    int read;
                    while ((read = resource.Read(chunk, 0, chunk.Length)) > 0)
                    {
                        if (buffer.Length + read > 8 * 1024 * 1024) throw new InvalidDataException("The embedded memory helper is too large.");
                        buffer.Write(chunk, 0, read);
                    }
                    helperBytes = buffer.ToArray();
                }
            }
            if (!IsValidHelperImageLength(helperBytes.Length))
                throw new InvalidDataException("The embedded memory helper failed validation.");
            string expectedHash;
            using (SHA256 sha = SHA256.Create()) expectedHash = BitConverter.ToString(sha.ComputeHash(helperBytes)).Replace("-", String.Empty);
            if (File.Exists(helperPath))
            {
                try
                {
                    if (AssemblyName.GetAssemblyName(helperPath).Version == expected)
                    {
                        string existingHash;
                        using (FileStream existing = File.OpenRead(helperPath))
                        using (SHA256 sha = SHA256.Create()) existingHash = BitConverter.ToString(sha.ComputeHash(existing)).Replace("-", String.Empty);
                        if (String.Equals(existingHash, expectedHash, StringComparison.OrdinalIgnoreCase)) return helperPath;
                    }
                }
                catch { }
                File.Delete(helperPath);
            }
            string temporaryPath = helperPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temporaryPath, helperBytes);
                FileInfo info = new FileInfo(temporaryPath);
                string stagedHash;
                using (FileStream staged = File.OpenRead(temporaryPath))
                using (SHA256 sha = SHA256.Create()) stagedHash = BitConverter.ToString(sha.ComputeHash(staged)).Replace("-", String.Empty);
                if (!IsValidHelperImageLength(info.Length) || AssemblyName.GetAssemblyName(temporaryPath).Version != expected ||
                    !String.Equals(stagedHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The embedded memory helper failed validation.");
                File.Move(temporaryPath, helperPath);
                return helperPath;
            }
            finally { try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch { } }
        }

        public void Dispose()
        {
            lock (gate)
            {
                try { if (writer != null) writer.WriteLine("EXIT"); } catch { }
                try { if (pipe != null) pipe.Dispose(); } catch { }
                try { if (reader != null) reader.Dispose(); } catch { }
                try { if (writer != null) writer.Dispose(); } catch { }
                try { if (helperProcess != null && !helperProcess.HasExited) helperProcess.WaitForExit(1000); } catch { }
                try { if (helperProcess != null) helperProcess.Dispose(); } catch { }
                pipe = null; reader = null; writer = null; helperProcess = null;
            }
        }
    }

    internal sealed class MemoryAdminTrimResult
    {
        internal int ProcessCount;
        internal int MeasuredCount;
        internal long EstimatedBytes;
    }

}
