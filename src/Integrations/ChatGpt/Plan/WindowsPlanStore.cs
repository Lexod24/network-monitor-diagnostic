using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace NetworkMonitorApp
{
    internal interface IPlanStore
    {
        byte[] ReadSession();
        void EnsureDirectory();
        void WriteSession(byte[] clear);
        void DeleteSession();
        string LoadOrCreateHostId();
        string LoadRegisteredClientId();
        void SaveRegisteredClientId(string clientId);
        void ClearRegisteredClientId();
    }

    internal sealed class WindowsPlanStore : IPlanStore
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("NetworkMonitor.ChatGPT.credentials.v1");
        private readonly string directory;
        internal WindowsPlanStore() { }
        internal WindowsPlanStore(string directory) { this.directory = directory; }

        private string StorageDirectory
        {
            get { return directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetworkMonitor"); }
        }

        private string CredentialsPath { get { return Path.Combine(StorageDirectory, "chatgpt-session.bin"); } }
        private string HostIdPath { get { return Path.Combine(StorageDirectory, "chatgpt-host-id.txt"); } }
        private string RegisteredClientIdPath { get { return Path.Combine(StorageDirectory, "chatgpt-client-id.txt"); } }

        public byte[] ReadSession()
        {
            if (!File.Exists(CredentialsPath)) return null;
            byte[] encrypted = File.ReadAllBytes(CredentialsPath);
            return ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
        }

        public void EnsureDirectory() { Directory.CreateDirectory(StorageDirectory); }

        public void WriteSession(byte[] clear)
        {
            byte[] encrypted = ProtectedData.Protect(clear, Entropy, DataProtectionScope.CurrentUser);
            string temp = CredentialsPath + ".tmp";
            using (FileStream stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(encrypted, 0, encrypted.Length);
                stream.Flush(true);
            }
            if (File.Exists(CredentialsPath)) File.Replace(temp, CredentialsPath, null);
            else File.Move(temp, CredentialsPath);
        }

        public void DeleteSession()
        {
            if (File.Exists(CredentialsPath)) File.Delete(CredentialsPath);
        }

        public string LoadOrCreateHostId()
        {
            try
            {
                if (File.Exists(HostIdPath))
                {
                    string existing = File.ReadAllText(HostIdPath).Trim();
                    Guid parsed;
                    if (existing.StartsWith("urn:uuid:", StringComparison.Ordinal) && Guid.TryParse(existing.Substring(9), out parsed)) return existing;
                }
            }
            catch { }
            Directory.CreateDirectory(StorageDirectory);
            string value = "urn:uuid:" + Guid.NewGuid().ToString("D");
            File.WriteAllText(HostIdPath, value, new UTF8Encoding(false));
            return value;
        }

        public string LoadRegisteredClientId()
        {
            try
            {
                if (!File.Exists(RegisteredClientIdPath)) return null;
                string value = File.ReadAllText(RegisteredClientIdPath).Trim();
                return PlanProtocol.IsValidIssuedClientId(value) ? value : null;
            }
            catch { return null; }
        }

        public void SaveRegisteredClientId(string clientId)
        {
            if (!PlanProtocol.IsValidIssuedClientId(clientId)) throw new InvalidOperationException("OpenAI returned an invalid app registration ID.");
            Directory.CreateDirectory(StorageDirectory);
            string temp = RegisteredClientIdPath + ".tmp";
            File.WriteAllText(temp, clientId, new UTF8Encoding(false));
            if (File.Exists(RegisteredClientIdPath)) File.Replace(temp, RegisteredClientIdPath, null);
            else File.Move(temp, RegisteredClientIdPath);
        }

        public void ClearRegisteredClientId()
        {
            try { if (File.Exists(RegisteredClientIdPath)) File.Delete(RegisteredClientIdPath); } catch { }
            try { if (File.Exists(RegisteredClientIdPath + ".tmp")) File.Delete(RegisteredClientIdPath + ".tmp"); } catch { }
        }
    }
}
