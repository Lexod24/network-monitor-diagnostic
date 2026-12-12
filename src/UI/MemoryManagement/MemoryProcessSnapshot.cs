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
    internal sealed class MemoryProcessSnapshot
    {
        internal int ProcessId;
        internal string Name;
        internal long WorkingSetBytes;
        internal long PrivateBytes;
        internal long StartTimeUtcTicks;
        internal bool HasUserWindow;
        internal bool CanClose;
    }
}
