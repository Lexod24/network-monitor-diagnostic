using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private static bool VerifyUpdateProgressStrip()
        {
            using (var strip = new UpdateProgressStrip())
            {
                var version = new Version(2, 3, 10);
                foreach (AppLanguage language in Enum.GetValues(typeof(AppLanguage)))
                    foreach (int width in new[] { 260, 440, 960 })
                    {
                        strip.Width = width;
                        var messages = new HashSet<string>();
                        foreach (UpdateProgressStage stage in new[] { UpdateProgressStage.Downloading, UpdateProgressStage.Verifying, UpdateProgressStage.Restarting })
                        {
                            strip.Render(language, stage, version);
                            if (!strip.Visible) return false;
                            Label[] labels = strip.Controls.OfType<Label>().OrderBy(label => label.Top).ToArray();
                            if (labels.Length != 2 || !labels[0].Text.Contains(version.ToString()) || !messages.Add(labels[1].Text)) return false;
                            if (labels.Any(label => label.AutoEllipsis || label.Height < label.GetPreferredSize(new Size(label.Width, 0)).Height)) return false;
                            if (labels[0].Bottom > labels[1].Top || strip.Controls.Cast<Control>().Any(child => !strip.ClientRectangle.Contains(child.Bounds)))
                                return false;
                        }
                        strip.Render(language, UpdateProgressStage.Hidden, version);
                        if (strip.Visible) return false;
                    }
                return true;
            }
        }

        private static bool VerifyGlassComboPopupBounds()
        {
            // The profile selector in the reported layout exceeded the window by hundreds of pixels.
            Rectangle owner = new Rectangle(34, 37, 1480, 941);
            Rectangle oversized = new Rectangle(343, 194, 1820, 28);
            Rectangle below = GlassWindowEffects.FitComboPopup(oversized, owner, 26);
            if (below != new Rectangle(343, 222, 1171, 26) || !owner.Contains(below)) return false;

            Rectangle secondaryMonitor = new Rectangle(-1130, 100, 800, 700);
            Rectangle lowSelector = new Rectangle(-1100, 760, 420, 32);
            Rectangle above = GlassWindowEffects.FitComboPopup(lowSelector, secondaryMonitor, 148);
            if (above != new Rectangle(-1100, 612, 420, 148) || !secondaryMonitor.Contains(above)) return false;

            Rectangle smallOwner = new Rectangle(100, 100, 230, 94);
            Rectangle clipped = GlassWindowEffects.FitComboPopup(new Rectangle(90, 125, 250, 28), smallOwner, 160);
            return clipped == new Rectangle(100, 153, 230, 41) && smallOwner.Contains(clipped) &&
                GlassWindowEffects.FitComboPopup(new Rectangle(400, 400, 80, 20), smallOwner, 60).IsEmpty &&
                GlassWindowEffects.FitComboPopup(smallOwner, smallOwner, 30).IsEmpty;
        }
    }
}
