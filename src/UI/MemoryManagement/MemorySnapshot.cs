using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed class MemorySnapshot
    {
        internal ulong TotalBytes;
        internal ulong AvailableBytes;
        internal uint LoadPercent;
        internal DateTime Timestamp;
    }
}
