using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;

namespace NetworkMonitorApp
{
    internal sealed class CleanupFileCandidate
    {
        internal string Path;
        internal string Root;
        internal long Length;
        internal DateTime CutoffUtc;
        internal DateTime LastWriteUtc;
    }
}
