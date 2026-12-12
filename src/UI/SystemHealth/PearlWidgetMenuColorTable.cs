using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed class PearlWidgetMenuColorTable : ProfessionalColorTable
    {
        private static readonly Color Surface = Color.FromArgb(255, 13, 18, 27);
        private static readonly Color SurfaceRaised = Color.FromArgb(255, 21, 30, 43);
        private static readonly Color Accent = Color.FromArgb(255, 105, 235, 198);

        public override Color ToolStripDropDownBackground { get { return Surface; } }
        public override Color ImageMarginGradientBegin { get { return Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Surface; } }
        public override Color ImageMarginGradientEnd { get { return Surface; } }
        public override Color MenuItemSelected { get { return SurfaceRaised; } }
        public override Color MenuItemSelectedGradientBegin { get { return SurfaceRaised; } }
        public override Color MenuItemSelectedGradientEnd { get { return SurfaceRaised; } }
        public override Color MenuItemBorder { get { return Color.FromArgb(100, Accent); } }
        public override Color MenuItemPressedGradientBegin { get { return Color.FromArgb(255, 25, 43, 52); } }
        public override Color MenuItemPressedGradientEnd { get { return Color.FromArgb(255, 16, 29, 38); } }
        public override Color CheckBackground { get { return Color.FromArgb(255, 18, 37, 42); } }
        public override Color CheckSelectedBackground { get { return Color.FromArgb(255, 26, 56, 59); } }
        public override Color CheckPressedBackground { get { return Color.FromArgb(255, 24, 50, 54); } }
        public override Color SeparatorDark { get { return Color.FromArgb(90, 133, 154, 177); } }
        public override Color SeparatorLight { get { return Surface; } }
    }
}
