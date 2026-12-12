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
    internal sealed class CleanupCategory
    {
        internal string Id;
        internal string NameEnglish;
        internal string NameRomanian;
        internal string DescriptionEnglish;
        internal string DescriptionRomanian;
        internal string[] Roots;
        internal TimeSpan MinimumAge;
        internal bool IsBrowserCategory;
        internal bool ConfirmCookies;
        internal bool ConfirmHistory;
        internal readonly List<string> ExactFiles = new List<string>();
        internal readonly List<CleanupFileCandidate> Files = new List<CleanupFileCandidate>();
        internal SoftSurfacePanel Card;
        internal CheckBox Selected;
        internal Label NameLabel;
        internal Label DescriptionLabel;
        internal Label SizeLabel;
        internal GlassButton PreviewButton;
    }
}
