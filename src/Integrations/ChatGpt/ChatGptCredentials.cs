using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web;
using System.Web.Script.Serialization;

namespace NetworkMonitorApp
{
    internal sealed class ChatGptCredentials
    {
        public string ClientId;
        public string AccessToken;
        public string RefreshToken;
        public string IdToken;
        public string Subject;
        public string HostId;
        public DateTime ExpiresUtc;
    }
}
