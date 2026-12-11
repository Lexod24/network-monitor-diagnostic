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
    internal sealed class ReviewedCleanupResult
    {
        internal readonly HashSet<string> DeletedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal long Freed;
        internal int Skipped;
        internal string Summary(AppLanguage language)
        {
            return String.Format(Localization.CultureFor(language), Localization.Pair(language, "Cleanup complete: {0} deleted · {1} freed · {2} kept.", "Curățare finalizată: {0} șterse · {1} eliberați · {2} păstrate."),
                DeletedPaths.Count, MemoryOptimizerPolicy.FormatBytes(Freed, language), Skipped);
        }
    }
}
