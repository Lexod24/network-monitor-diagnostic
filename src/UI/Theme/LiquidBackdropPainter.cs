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
    internal static class LiquidBackdropPainter
    {
        private static readonly object CacheGate = new object();
        private const int MaximumCachedBackgrounds = 3;
        private static readonly Dictionary<Size, Bitmap> Backgrounds = new Dictionary<Size, Bitmap>();
        private static readonly Dictionary<Size, LinkedListNode<Size>> BackgroundOrder = new Dictionary<Size, LinkedListNode<Size>>();
        private static readonly LinkedList<Size> MostRecentlyUsed = new LinkedList<Size>();

        internal static void Paint(Graphics graphics, Rectangle bounds)
        {
            if (bounds.Width < 2 || bounds.Height < 2) return;
            lock (CacheGate)
            {
                Bitmap background;
                if (!Backgrounds.TryGetValue(bounds.Size, out background))
                {
                    background = new Bitmap(bounds.Width, bounds.Height);
                    using (Graphics imageGraphics = Graphics.FromImage(background))
                    {
                        imageGraphics.SmoothingMode = SmoothingMode.HighQuality;
                        Rectangle imageBounds = new Rectangle(Point.Empty, bounds.Size);
                        using (LinearGradientBrush baseLayer = new LinearGradientBrush(imageBounds, Color.FromArgb(255, 7, 10, 16), Color.FromArgb(255, 12, 19, 30), 28F))
                            imageGraphics.FillRectangle(baseLayer, imageBounds);
                        using (LinearGradientBrush pearlReflection = new LinearGradientBrush(imageBounds, Color.FromArgb(26, 73, 113, 176), Color.FromArgb(0, 73, 113, 176), 125F))
                            imageGraphics.FillRectangle(pearlReflection, imageBounds);
                    }
                    Backgrounds.Add(bounds.Size, background);
                    BackgroundOrder.Add(bounds.Size, MostRecentlyUsed.AddLast(bounds.Size));
                    while (Backgrounds.Count > MaximumCachedBackgrounds)
                    {
                        Size oldest = MostRecentlyUsed.First.Value;
                        MostRecentlyUsed.RemoveFirst();
                        BackgroundOrder.Remove(oldest);
                        Bitmap expired = Backgrounds[oldest];
                        Backgrounds.Remove(oldest);
                        expired.Dispose();
                    }
                }
                else
                {
                    LinkedListNode<Size> node = BackgroundOrder[bounds.Size];
                    MostRecentlyUsed.Remove(node);
                    BackgroundOrder[bounds.Size] = MostRecentlyUsed.AddLast(bounds.Size);
                }
                graphics.DrawImageUnscaled(background, bounds.Location);
            }
        }
    }
}
