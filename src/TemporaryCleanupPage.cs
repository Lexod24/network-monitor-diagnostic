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

    internal sealed class AutomaticCleanupResult
    {
        internal int DeletedFiles;
        internal int SkippedBrowserCategories;
    }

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

    internal static class AutomaticCleanupPolicy
    {
        internal static bool ShouldRunOnExit(int settingValue)
        {
            return settingValue != 0;
        }

        internal static bool IsCategoryEligible(string categoryId, bool supportedBrowserRunning)
        {
            if (String.Equals(categoryId, "user-temp", StringComparison.Ordinal)) return true;
            return String.Equals(categoryId, "browser-cache", StringComparison.Ordinal) && !supportedBrowserRunning;
        }

        internal static bool IsOldEnough(DateTime lastWriteUtc, DateTime cutoffUtc)
        {
            return lastWriteUtc < cutoffUtc;
        }
    }

    internal sealed class TemporaryCleanupPage : LiquidBackdropPanel
    {
        private const int MaximumFilesPerCategory = 50000;

        internal static string LimitNotice(int count, AppLanguage language)
        {
            if (count < MaximumFilesPerCategory) return "";
            return " · " + new[] { "Scan limit reached", "Limită de scanare atinsă", "Limite d’analyse atteinte", "Límite de análisis alcanzado", "Limite di scansione raggiunto", "Scanlimit erreicht", "Limite de análise atingido" }[(int)language];
        }
        private readonly List<CleanupCategory> categories = new List<CleanupCategory>();
        private readonly Panel content;
        private readonly Panel categoryList;
        private readonly Label heading;
        private readonly Label subtitle;
        private readonly Label selectedValue;
        private readonly Label selectedDetails;
        private readonly Label status;
        private readonly Label categoriesHeading;
        private Label browserSectionHeading;
        private Panel browserSectionRule;
        private readonly Label previewHeading;
        private readonly TextBox previewText;
        private readonly CheckBox selectAllCheckBox;
        private bool synchronizingSelectAll;
        private readonly GlassButton scanButton;
        private readonly GlassButton cleanButton;
        private AppLanguage language = AppLanguage.English;
        private bool busy;
        private bool hasScanned;
        private static readonly string[] SupportedBrowserProcesses = { "chrome", "msedge", "brave", "vivaldi", "opera", "opera_gx", "chromium", "firefox", "browser" };

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            LiquidBackdropPainter.Paint(e.Graphics, ClientRectangle);
        }

        internal TemporaryCleanupPage()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            BackColor = LiquidGlassTheme.Window;

            content = new Panel { Location = new Point(24, 18), Size = new Size(1160, 1120), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.Transparent };
            Controls.Add(content);
            heading = new Label { Location = new Point(4, 0), Size = new Size(800, 38), Font = new Font("Segoe UI Semibold", 21F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            content.Controls.Add(heading);
            subtitle = new Label { Location = new Point(6, 39), Size = new Size(900, 32), Font = new Font("Segoe UI", 9.5F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = true };
            content.Controls.Add(subtitle);

            SoftSurfacePanel summary = new SoftSurfacePanel { Location = new Point(0, 88), Size = new Size(content.Width, 132), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, CornerRadius = 16, Padding = new Padding(18) };
            content.Controls.Add(summary);
            selectedDetails = new Label { Location = new Point(18, 14), Size = new Size(600, 20), Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent };
            summary.Controls.Add(selectedDetails);
            selectedValue = new Label { Location = new Point(18, 36), Size = new Size(620, 48), Font = new Font("Segoe UI Semibold", 25F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent, AutoEllipsis = true };
            summary.Controls.Add(selectedValue);
            scanButton = new GlassButton { Size = new Size(118, 38), Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), Cursor = Cursors.Hand };
            scanButton.Click += delegate { Scan(); };
            summary.Controls.Add(scanButton);
            cleanButton = new GlassButton { Size = new Size(166, 38), Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = LiquidGlassTheme.Sapphire, ForeColor = Color.FromArgb(9, 15, 24), Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), Cursor = Cursors.Hand, Enabled = false };
            cleanButton.Click += CleanSelected;
            summary.Controls.Add(cleanButton);
            summary.Resize += delegate
            {
                cleanButton.Location = new Point(Math.Max(12, summary.ClientSize.Width - cleanButton.Width - 16), 44);
                scanButton.Location = new Point(cleanButton.Left - scanButton.Width - 10, 44);
                selectedValue.Width = Math.Max(220, scanButton.Left - 34);
            };
            cleanButton.Location = new Point(summary.ClientSize.Width - cleanButton.Width - 16, 44);
            scanButton.Location = new Point(cleanButton.Left - scanButton.Width - 10, 44);

            status = new Label { Location = new Point(4, 236), Size = new Size(content.Width - 8, 46), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 8.5F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = true };
            content.Controls.Add(status);
            categoriesHeading = new Label { Location = new Point(4, 290), Size = new Size(content.Width - 208, 26), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            content.Controls.Add(categoriesHeading);
            selectAllCheckBox = new CheckBox { Location = new Point(content.Width - 190, 289), Size = new Size(184, 28), Anchor = AnchorStyles.Top | AnchorStyles.Right, AutoSize = false, Checked = false, BackColor = Color.Transparent, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), Cursor = Cursors.Hand, FlatStyle = FlatStyle.Flat, CheckAlign = ContentAlignment.MiddleLeft, TextAlign = ContentAlignment.MiddleLeft };
            selectAllCheckBox.CheckedChanged += SelectAllCheckedChanged;
            content.Controls.Add(selectAllCheckBox);

            categoryList = new Panel { Location = new Point(0, 322), Size = new Size(content.Width, 510), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, AutoScroll = true, BackColor = Color.Transparent };
            content.Controls.Add(categoryList);
            CreateCategories();
            CreateCategoryCards();

            SoftSurfacePanel previewCard = new SoftSurfacePanel { Location = new Point(0, 848), Size = new Size(content.Width, 240), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, CornerRadius = 16, Padding = new Padding(14) };
            content.Controls.Add(previewCard);
            previewHeading = new Label { Location = new Point(14, 10), Size = new Size(previewCard.ClientSize.Width - 28, 24), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent, AutoEllipsis = true };
            previewCard.Controls.Add(previewHeading);
            previewText = new TextBox { Location = new Point(12, 40), Size = new Size(previewCard.ClientSize.Width - 24, previewCard.ClientSize.Height - 52), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = false, BorderStyle = BorderStyle.None, BackColor = LiquidGlassTheme.Window, ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Consolas", 8.5F) };
            previewCard.Controls.Add(previewText);
            previewCard.Resize += delegate { previewHeading.Width = Math.Max(200, previewCard.ClientSize.Width - 28); previewText.Width = Math.Max(220, previewCard.ClientSize.Width - 24); previewText.Height = Math.Max(100, previewCard.ClientSize.Height - 52); };
            SizeChanged += delegate { content.Width = Math.Max(600, ClientSize.Width - 48); ResizeCategoryCards(); };
            Disposed += delegate { foreach (CleanupCategory category in categories) if (category.Card != null) category.Card.Dispose(); };
            RefreshLanguage();
            UpdateSelectionSummary();
            GlassWindowEffects.ApplyDarkScrollbars(this);
        }

        internal AppLanguage Language
        {
            get { return language; }
            set { language = value; RefreshLanguage(); }
        }

        private static IEnumerable<CleanupCategory> DiskCategories(string local, string temp)
        {
            yield return new CleanupCategory { Id = "stremio-cache", NameEnglish = "Stremio streaming cache", NameRomanian = "Cache de redare Stremio", DescriptionEnglish = "Cached streams · close Stremio first", DescriptionRomanian = "Fișiere de redare memorate temporar · închide Stremio înainte", Roots = new[] { Path.Combine(local, "Stremio", "stremio-cache") }, MinimumAge = TimeSpan.Zero };
            yield return new CleanupCategory { Id = "user-temp", NameEnglish = "User temporary files", NameRomanian = "Fișiere temporare ale utilizatorului", DescriptionEnglish = "%TEMP% · older than 24 hours", DescriptionRomanian = "%TEMP% · mai vechi de 24 de ore", Roots = TempRoots(local, temp), MinimumAge = TimeSpan.FromHours(24) };
            yield return new CleanupCategory { Id = "directx", NameEnglish = "DirectX shader cache", NameRomanian = "Cache de shadere DirectX", DescriptionEnglish = "Windows Direct3D cache · older than 7 days", DescriptionRomanian = "Cache Direct3D Windows · mai vechi de 7 zile", Roots = new[] { Path.Combine(local, "D3DSCache") }, MinimumAge = TimeSpan.FromDays(7) };
            yield return new CleanupCategory { Id = "nvidia-dx", NameEnglish = "NVIDIA DirectX shader cache", NameRomanian = "Cache DirectX NVIDIA", DescriptionEnglish = "NVIDIA DXCache · older than 7 days", DescriptionRomanian = "NVIDIA DXCache · mai vechi de 7 zile", Roots = new[] { Path.Combine(local, "NVIDIA", "DXCache") }, MinimumAge = TimeSpan.FromDays(7) };
            yield return new CleanupCategory { Id = "nvidia-gl", NameEnglish = "NVIDIA OpenGL shader cache", NameRomanian = "Cache OpenGL NVIDIA", DescriptionEnglish = "NVIDIA GLCache · older than 7 days", DescriptionRomanian = "NVIDIA GLCache · mai vechi de 7 zile", Roots = new[] { Path.Combine(local, "NVIDIA", "GLCache") }, MinimumAge = TimeSpan.FromDays(7) };
            yield return new CleanupCategory { Id = "amd-dx", NameEnglish = "AMD DirectX shader cache", NameRomanian = "Cache DirectX AMD", DescriptionEnglish = "AMD DxCache · older than 7 days", DescriptionRomanian = "AMD DxCache · mai vechi de 7 zile", Roots = new[] { Path.Combine(local, "AMD", "DxCache") }, MinimumAge = TimeSpan.FromDays(7) };
            yield return new CleanupCategory { Id = "amd-compiler", NameEnglish = "AMD compiler shader cache", NameRomanian = "Cache compiler AMD", DescriptionEnglish = "AMD DxcCache · older than 7 days", DescriptionRomanian = "AMD DxcCache · mai vechi de 7 zile", Roots = new[] { Path.Combine(local, "AMD", "DxcCache") }, MinimumAge = TimeSpan.FromDays(7) };
            yield return new CleanupCategory { Id = "amd-gl", NameEnglish = "AMD OpenGL shader cache", NameRomanian = "Cache OpenGL AMD", DescriptionEnglish = "AMD GLCache · older than 7 days", DescriptionRomanian = "AMD GLCache · mai vechi de 7 zile", Roots = new[] { Path.Combine(local, "AMD", "GLCache") }, MinimumAge = TimeSpan.FromDays(7) };

            yield return new CleanupCategory { Id = "browser-cache", NameEnglish = "Browser temporary cache", NameRomanian = "Cache temporar browser", DescriptionEnglish = "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex and Firefox · older than 7 days · close browsers first", DescriptionRomanian = "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex și Firefox · mai vechi de 7 zile · închide browserele", Roots = new string[0], MinimumAge = TimeSpan.FromDays(7), IsBrowserCategory = true };
        }

        internal static List<CleanupCategory> FindDiskCandidates(string drive, CancellationToken token, IProgress<string> progress)
        {
            return FindDiskCandidates(drive, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Path.GetTempPath(), GetRunningSupportedBrowsers().Length != 0, StremioRunning(), token, progress);
        }

        // A redirected TEMP may point at a whole volume or an unrelated user folder.
        // Only a dedicated Temp/Tmp directory is eligible for recursive cleanup.
        private static string[] TempRoots(string local, string temp)
        {
            var roots = new List<string>();
            if (!String.IsNullOrEmpty(local) && !ProtectedTempLocation(Path.Combine(local, "Temp"))) roots.Add(Path.Combine(local, "Temp"));
            if (!String.IsNullOrWhiteSpace(temp) && Path.IsPathRooted(temp))
            {
                var dir = new DirectoryInfo(temp);
                if (dir.Parent != null && !ProtectedTempLocation(dir.FullName) && (String.Equals(dir.Name, "Temp", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(dir.Name, "Tmp", StringComparison.OrdinalIgnoreCase))) roots.Add(dir.FullName.TrimEnd(Path.DirectorySeparatorChar));
            }
            return roots.Distinct(StringComparer.OrdinalIgnoreCase).Where(root => !roots.Any(parent => IsWithinRoot(root, parent))).ToArray();
        }

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath(ref Guid folder, uint flags, IntPtr token, out IntPtr path);

        internal static string DownloadsPath()
        {
            Guid downloads = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr path = IntPtr.Zero;
            try
            {
                return SHGetKnownFolderPath(ref downloads, 0x4000, IntPtr.Zero, out path) == 0
                    ? Marshal.PtrToStringUni(path) : null;
            }
            finally { if (path != IntPtr.Zero) Marshal.FreeCoTaskMem(path); }
        }

        internal static bool ProtectedTempLocation(string candidate)
        {
            string path = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar);
            string downloads = DownloadsPath();
            if (String.IsNullOrEmpty(downloads) || String.Equals(path, downloads, StringComparison.OrdinalIgnoreCase) || IsWithinRoot(path, downloads) || IsWithinRoot(downloads, path)) return true;
            foreach (var id in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures,
                Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.DesktopDirectory,
                Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData })
            {
                string known = Environment.GetFolderPath(id, Environment.SpecialFolderOption.DoNotVerify);
                if (String.IsNullOrEmpty(known)) continue;
                if (String.Equals(path, known, StringComparison.OrdinalIgnoreCase) || IsWithinRoot(path, known) || IsWithinRoot(known, path)) return true;
            }
            return false;
        }
        internal static List<CleanupCategory> FindDiskCandidates(string drive, string local, string temp,
            bool browserOpen, bool stremioOpen, CancellationToken token, IProgress<string> progress)
        {
            var found = new List<CleanupCategory>();
            if (String.IsNullOrEmpty(local) || !Path.IsPathRooted(local)) return found;
            foreach (var category in DiskCategories(local, temp))
            {
                token.ThrowIfCancellationRequested();
                if ((category.IsBrowserCategory && browserOpen) || (category.Id == "stremio-cache" && stremioOpen)) continue;
                if (category.IsBrowserCategory) category.Roots = BrowserCacheRoots(local, FindChromiumProfiles(local));
                var matchedRoots = new List<string>();
                DateTime cutoff = DateTime.UtcNow.Subtract(category.MinimumAge);
                foreach (string root in category.Roots)
                {
                    if (!String.Equals(Path.GetPathRoot(root), drive, StringComparison.OrdinalIgnoreCase) ||
                        !Directory.Exists(root) || !SafeDirectoryTree(root)) continue;
                    if (progress != null) progress.Report(root);
                    int before = category.Files.Count;
                    ScanDirectory(root, root, cutoff, category.Files, token);
                    if (category.Files.Count > before) matchedRoots.Add(root);
                    if (category.Files.Count >= MaximumFilesPerCategory) break;
                }
                if (matchedRoots.Count == 0) continue;
                category.Roots = matchedRoots.ToArray();
                found.Add(category);
            }
            return found;
        }

        private static bool SafeDirectoryTree(string path)
        {
            try
            {
                for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
                    if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.Security.SecurityException) { return false; }
        }
        internal void ReviewDiskCategory(CleanupCategory snapshot)
        {
            if (snapshot == null) return;
            if (busy)
            {
                GlassMessageDialog.Show(this, Localization.Pair(language, "A cleanup operation is in progress. Review this category after it finishes.", "O operațiune de curățare este în curs. Verifică această categorie după finalizare."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var target = categories.First(c => c.Id == snapshot.Id);
            foreach (var category in categories) category.Selected.Checked = false;
            target.Files.Clear();
            target.Files.AddRange(snapshot.Files);
            hasScanned = true;
            target.Selected.Checked = true;
            target.SizeLabel.Text = GetCategoryCountText(target);
            target.PreviewButton.Enabled = true;
            ShowPreview(target);
            UpdateSelectionSummary();
            ScrollControlIntoView(previewText);
        }
        private void CreateCategories()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            categories.AddRange(DiskCategories(local, Path.GetTempPath()));
            categories.Add(new CleanupCategory { Id = "browser-cookies", NameEnglish = "Browser cookies", NameRomanian = "Cookie-uri browser", DescriptionEnglish = "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex and Firefox · signs you out · close browsers first", DescriptionRomanian = "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex și Firefox · te deconectează din conturi · închide browserele", Roots = new string[0], MinimumAge = TimeSpan.Zero, IsBrowserCategory = true, ConfirmCookies = true });
            categories.Add(new CleanupCategory { Id = "browser-history", NameEnglish = "Chromium browser history", NameRomanian = "Istoric browsere Chromium", DescriptionEnglish = "Chrome, Edge, Brave, Vivaldi, Opera, Yandex and Chromium · history and download list · close browsers first", DescriptionRomanian = "Chrome, Edge, Brave, Vivaldi, Opera, Yandex și Chromium · istoric și lista de descărcări · închide browserele", Roots = new string[0], MinimumAge = TimeSpan.Zero, IsBrowserCategory = true, ConfirmHistory = true });
            RefreshBrowserLocations();
        }

        private void RefreshBrowserLocations()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            List<string> browserProfiles = FindChromiumProfiles(local);
            CleanupCategory cache = categories.First(delegate(CleanupCategory item) { return item.Id == "browser-cache"; });
            cache.Roots = BrowserCacheRoots(local, browserProfiles);
            CleanupCategory cookies = categories.First(delegate(CleanupCategory item) { return item.Id == "browser-cookies"; });
            cookies.ExactFiles.Clear();
            foreach (string profile in browserProfiles)
            {
                AddExistingCandidate(cookies, Path.Combine(profile, "Network", "Cookies"));
                AddExistingCandidate(cookies, Path.Combine(profile, "Cookies"));
            }
            foreach (string profile in EnumerateChildDirectories(Path.Combine(roaming, "Mozilla", "Firefox", "Profiles"))) AddExistingCandidate(cookies, Path.Combine(profile, "cookies.sqlite"));
            CleanupCategory history = categories.First(delegate(CleanupCategory item) { return item.Id == "browser-history"; });
            history.ExactFiles.Clear();
            foreach (string profile in browserProfiles) AddExistingCandidate(history, Path.Combine(profile, "History"));
        }

        private static string[] BrowserCacheRoots(string local, List<string> browserProfiles)
        {
            List<string> cacheRoots = new List<string>();
            foreach (string profile in browserProfiles)
                foreach (string cacheName in new[] { "Cache", "Network\\Cache", "Code Cache", "GPUCache", "DawnCache", "GrShaderCache", "GraphiteDawnCache", "ShaderCache", "Media Cache" })
                    cacheRoots.Add(Path.Combine(profile, cacheName));
            foreach (string profile in EnumerateChildDirectories(Path.Combine(local, "Mozilla", "Firefox", "Profiles"))) cacheRoots.Add(Path.Combine(profile, "cache2"));

            return cacheRoots.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static List<string> FindChromiumProfiles(string local)
        {
            List<string> profiles = new List<string>();
            string[] userDataRoots = {
                Path.Combine(local, "Google", "Chrome", "User Data"),
                Path.Combine(local, "Microsoft", "Edge", "User Data"),
                Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data"),
                Path.Combine(local, "Vivaldi", "User Data"),
                Path.Combine(local, "Chromium", "User Data"),
                Path.Combine(local, "Yandex", "YandexBrowser", "User Data"),
                Path.Combine(local, "Opera Software", "Opera Stable"),
                Path.Combine(local, "Opera Software", "Opera GX Stable")
            };
            foreach (string root in userDataRoots)
            {
                if (!Directory.Exists(root)) continue;
                foreach (string profile in EnumerateChildDirectories(root))
                {
                    string name = Path.GetFileName(profile);
                    if (String.Equals(name, "Default", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase) || String.Equals(name, "Guest Profile", StringComparison.OrdinalIgnoreCase)) profiles.Add(profile);
                }
                if (root.EndsWith("Opera Stable", StringComparison.OrdinalIgnoreCase) || root.EndsWith("Opera GX Stable", StringComparison.OrdinalIgnoreCase)) profiles.Add(root);
            }
            return profiles.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static IEnumerable<string> EnumerateChildDirectories(string path)
        {
            try { return Directory.Exists(path) ? Directory.GetDirectories(path, "*", SearchOption.TopDirectoryOnly) : new string[0]; }
            catch { return new string[0]; }
        }

        private static void AddExistingCandidate(CleanupCategory category, string databasePath)
        {
            category.ExactFiles.Add(databasePath);
            category.ExactFiles.Add(databasePath + "-wal");
            category.ExactFiles.Add(databasePath + "-shm");
            category.ExactFiles.Add(databasePath + "-journal");
        }

        private static string[] GetRunningSupportedBrowsers()
        {
            List<string> running = new List<string>();
            foreach (string processName in SupportedBrowserProcesses)
            {
                try
                {
                    Process[] processes = Process.GetProcessesByName(processName);
                    if (processes.Length > 0) running.Add(processName);
                    foreach (Process process in processes) process.Dispose();
                }
                catch { }
            }
            return running.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static bool StremioRunning()
        {
            foreach (string name in new[] { "stremio", "stremio-runtime", "stremio-service", "stremio-server" })
            {
                Process[] processes = Process.GetProcessesByName(name);
                foreach (Process process in processes) process.Dispose();
                if (processes.Length > 0) return true;
            }
            return false;
        }

        private void CreateCategoryCards()
        {
            int y = 0;
            bool browserSectionCreated = false;
            foreach (CleanupCategory category in categories)
            {
                if (category.IsBrowserCategory && !browserSectionCreated)
                {
                    browserSectionCreated = true;
                    browserSectionHeading = new Label { Location = new Point(8, y), Size = new Size(190, 22), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Sapphire, BackColor = LiquidGlassTheme.Window, AutoEllipsis = true };
                    categoryList.Controls.Add(browserSectionHeading);
                    browserSectionRule = new Panel { Location = new Point(8, y + 25), Size = new Size(Math.Max(220, categoryList.ClientSize.Width - 26), 1), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = LiquidGlassTheme.Stroke };
                    categoryList.Controls.Add(browserSectionRule);
                    y += 34;
                }
                SoftSurfacePanel card = new SoftSurfacePanel { Location = new Point(0, y), Size = new Size(Math.Max(400, categoryList.ClientSize.Width - 18), 66), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, CornerRadius = 12, Padding = new Padding(10) };
                category.Card = card;
                category.Selected = new CheckBox { Location = new Point(12, 18), Size = new Size(22, 24), AutoSize = false, Checked = false, BackColor = Color.Transparent, ForeColor = LiquidGlassTheme.Text, Cursor = Cursors.Hand };
                category.Selected.CheckedChanged += delegate { UpdateSelectionSummary(); };
                card.Controls.Add(category.Selected);
                category.NameLabel = new Label { Location = new Point(44, 10), Size = new Size(480, 22), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent, AutoEllipsis = true };
                card.Controls.Add(category.NameLabel);
                category.DescriptionLabel = new Label { Location = new Point(44, 33), Size = new Size(480, 20), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = true };
                card.Controls.Add(category.DescriptionLabel);
                category.SizeLabel = new Label { Location = new Point(550, 19), Size = new Size(170, 22), Anchor = AnchorStyles.Top | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleRight, AutoEllipsis = true };
                card.Controls.Add(category.SizeLabel);
                category.PreviewButton = new GlassButton { Location = new Point(card.ClientSize.Width - 110, 17), Size = new Size(96, 30), Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 8F), Cursor = Cursors.Hand };
                CleanupCategory selectedCategory = category;
                category.PreviewButton.Click += delegate { ShowPreview(selectedCategory); };
                card.Controls.Add(category.PreviewButton);
                card.Resize += delegate
                {
                    category.PreviewButton.Left = Math.Max(12, card.ClientSize.Width - category.PreviewButton.Width - 12);
                    category.SizeLabel.Left = Math.Max(300, category.PreviewButton.Left - 184);
                    category.NameLabel.Width = Math.Max(160, category.SizeLabel.Left - 54);
                    category.DescriptionLabel.Width = category.NameLabel.Width;
                };
                categoryList.Controls.Add(card);
                y += 74;
            }
            ResizeCategoryCards();
        }

        private void ResizeCategoryCards()
        {
            if (categoryList == null) return;
            int width = Math.Max(400, categoryList.ClientSize.Width - 18 - (categoryList.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0));
            foreach (CleanupCategory category in categories) if (category.Card != null) category.Card.Width = width;
        }

        private void RefreshLanguage()
        {
            heading.Text = Localization.Pair(language, "Temporary file cleanup", "Curățare fișiere temporare");
            subtitle.Text = Localization.Pair(language, "Scan and preview files first. Only categories you select are deleted.", "Scanează și previzualizează fișierele. Se șterg numai categoriile bifate de tine.");
            categoriesHeading.Text = Localization.Pair(language, "Temporary file categories", "Categorii temporare");
            if (browserSectionHeading != null) browserSectionHeading.Text = Localization.Pair(language, "Browser data", "Date din browser");
            scanButton.Text = Localization.Pair(language, "Scan", "Scanează");
            cleanButton.Text = Localization.Pair(language, "Clean selected", "Șterge selecția");
            selectAllCheckBox.Text = Localization.Pair(language, "Select all", "Selectează tot");
            status.Text = Localization.Pair(language, "Not scanned yet. Scanning stays local; documents, Downloads, and the Recycle Bin are not included.", "Nu s-a scanat încă. Scanarea este locală; nu include documente, Descărcări sau Coșul de reciclare.");
            previewHeading.Text = Localization.Pair(language, "File preview", "Previzualizare fișiere");
            previewText.Text = Localization.Pair(language, "Choose Preview after scanning to see the paths of found files.", "Alege Previzualizare după scanare pentru a vedea căile fișierelor găsite.");
            foreach (CleanupCategory category in categories)
            {
                category.NameLabel.Text = Localization.Pair(language, category.NameEnglish, category.NameRomanian);
                category.DescriptionLabel.Text = Localization.Pair(language, category.DescriptionEnglish, category.DescriptionRomanian);
                category.PreviewButton.Text = Localization.Pair(language, "Preview", "Previzualizare");
                category.PreviewButton.Enabled = !busy && category.Files.Count > 0;
                category.SizeLabel.Text = GetCategoryCountText(category);
            }
            UpdateSelectionSummary();
        }

        private string GetCategoryCountText(CleanupCategory category)
        {
            if (category.Files.Count == 0) return language == AppLanguage.Romanian ? "—" : "—";
            return category.Files.Count.ToString("N0", CultureInfo.CurrentCulture) + " · " + MemoryOptimizerPolicy.FormatBytes(category.Files.Sum(delegate(CleanupFileCandidate file) { return (double)file.Length; }), language) + LimitNotice(category.Files.Count, language);
        }

        private void UpdateSelectionSummary()
        {
            List<CleanupCategory> selected = categories.Where(delegate(CleanupCategory item) { return item.Selected != null && item.Selected.Checked; }).ToList();
            int count = selected.Sum(delegate(CleanupCategory item) { return item.Files.Count; });
            long bytes = selected.SelectMany(delegate(CleanupCategory item) { return item.Files; }).Sum(delegate(CleanupFileCandidate file) { return file.Length; });
            selectedValue.Text = MemoryOptimizerPolicy.FormatBytes(bytes, language);
            selectedDetails.Text = String.Format(Localization.CultureFor(language), Localization.Text(language, "{0} of {1} categories · {2} files · {3}"), selected.Count.ToString(Localization.CultureFor(language)), categories.Count.ToString(Localization.CultureFor(language)), count.ToString("N0", Localization.CultureFor(language)), Localization.Text(language, hasScanned ? "selected to clean" : "not scanned"));
            bool allSelected = categories.Count > 0 && selected.Count == categories.Count;
            selectAllCheckBox.Text = allSelected
                ? Localization.Pair(language, "Deselect all", "Deselectează tot")
                : Localization.Pair(language, "Select all", "Selectează tot");
            selectAllCheckBox.Enabled = !busy;
            if (selectAllCheckBox.Checked != allSelected)
            {
                synchronizingSelectAll = true;
                selectAllCheckBox.Checked = allSelected;
                synchronizingSelectAll = false;
            }
            cleanButton.Enabled = !busy && hasScanned && count > 0;
        }

        private void SelectAllCheckedChanged(object sender, EventArgs e)
        {
            if (synchronizingSelectAll || busy) return;
            bool select = selectAllCheckBox.Checked;
            foreach (CleanupCategory category in categories) if (category.Selected != null) category.Selected.Checked = select;
            UpdateSelectionSummary();
        }

        private void Scan()
        {
            if (busy) return;
            RefreshBrowserLocations();
            busy = true;
            selectAllCheckBox.Enabled = false;
            scanButton.Enabled = false;
            cleanButton.Enabled = false;
            foreach (CleanupCategory category in categories) category.PreviewButton.Enabled = false;
            status.Text = Localization.Pair(language, "Scanning temporary locations...", "Scanez locațiile temporare...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, List<CleanupFileCandidate>> results = new Dictionary<string, List<CleanupFileCandidate>>(StringComparer.Ordinal);
                string[] runningBrowsers = GetRunningSupportedBrowsers();
                foreach (CleanupCategory category in categories)
                {
                    List<CleanupFileCandidate> files = new List<CleanupFileCandidate>();
                    DateTime cutoff = DateTime.UtcNow.Subtract(category.MinimumAge);
                    if (category.IsBrowserCategory && runningBrowsers.Length > 0)
                    {
                        results[category.Id] = files;
                        continue;
                    }
                    foreach (string exactFile in category.ExactFiles)
                    {
                        if (files.Count >= MaximumFilesPerCategory) break;
                        try
                        {
                            if (!File.Exists(exactFile)) continue;
                            FileAttributes attributes = File.GetAttributes(exactFile);
                            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) continue;
                            DateTime modified = File.GetLastWriteTimeUtc(exactFile);
                            if (modified >= cutoff) continue;
                            string parent = Path.GetDirectoryName(Path.GetFullPath(exactFile));
                            files.Add(new CleanupFileCandidate { Path = exactFile, Root = parent, Length = new FileInfo(exactFile).Length, LastWriteUtc = modified, CutoffUtc = cutoff });
                        }
                        catch { }
                    }
                    foreach (string root in category.Roots)
                    {
                        if (files.Count >= MaximumFilesPerCategory) break;
                        if (category.Id == "stremio-cache" && !IsSafeNonReparsePath(root, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))) continue;
                        ScanDirectory(root, root, cutoff, files);
                    }
                    results[category.Id] = files;
                }
                PostToUi(delegate
                {
                    hasScanned = true;
                    foreach (CleanupCategory category in categories)
                    {
                        category.Files.Clear();
                        category.Files.AddRange(results[category.Id]);
                        category.SizeLabel.Text = GetCategoryCountText(category);
                        category.PreviewButton.Enabled = category.Files.Count > 0;
                    }
                    busy = false;
                    scanButton.Enabled = true;
                    int filesFound = categories.Sum(delegate(CleanupCategory item) { return item.Files.Count; });
                    long bytesFound = categories.SelectMany(delegate(CleanupCategory item) { return item.Files; }).Sum(delegate(CleanupFileCandidate file) { return file.Length; });
                    status.Text = String.Format(Localization.CultureFor(language), Localization.Text(language, "Scan complete: {0} files · {1}. Nothing was deleted."), filesFound.ToString("N0", Localization.CultureFor(language)), MemoryOptimizerPolicy.FormatBytes(bytesFound, language));
                    if (categories.Any(c => c.Files.Count >= MaximumFilesPerCategory)) status.Text += LimitNotice(MaximumFilesPerCategory, language);
                    if (runningBrowsers.Length > 0)
                        status.Text += " " + Localization.Pair(language, "Close open browsers and rescan to include browser data.", "Închide browserele deschise și rescanează pentru datele browserului.");
                    UpdateSelectionSummary();
                });
            });
        }

        private static void ScanDirectory(string root, string directory, DateTime cutoffUtc, List<CleanupFileCandidate> results, CancellationToken cancellationToken = default(CancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (results.Count >= MaximumFilesPerCategory) return;
            try
            {
                FileAttributes directoryAttributes = File.GetAttributes(directory);
                if ((directoryAttributes & FileAttributes.Directory) == 0 || (directoryAttributes & FileAttributes.ReparsePoint) != 0) return;
            }
            catch { return; }

            try
            {
                foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (results.Count >= MaximumFilesPerCategory) break;
                    try
                    {
                        FileAttributes attributes = File.GetAttributes(file);
                        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) continue;
                        DateTime modified = File.GetLastWriteTimeUtc(file);
                        if (modified >= cutoffUtc) continue;
                        long length = new FileInfo(file).Length;
                        results.Add(new CleanupFileCandidate { Path = file, Root = Path.GetFullPath(root), Length = length, LastWriteUtc = modified, CutoffUtc = cutoffUtc });
                    }
                    catch { }
                }
                foreach (string child in Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (results.Count >= MaximumFilesPerCategory) break;
                    ScanDirectory(root, child, cutoffUtc, results, cancellationToken);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        private void ShowPreview(CleanupCategory category)
        {
            previewHeading.Text = Localization.Pair(language, "Found files · ", "Fișiere găsite · ") + Localization.Pair(language, category.NameEnglish, category.NameRomanian);
            IEnumerable<CleanupFileCandidate> files = category.Files.OrderByDescending(delegate(CleanupFileCandidate file) { return file.Length; });
            StringBuilder builder = new StringBuilder();
            int shown = 0;
            foreach (CleanupFileCandidate file in files)
            {
                if (shown >= 250) break;
                shown++;
                builder.Append(MemoryOptimizerPolicy.FormatBytes(file.Length, language).PadRight(12));
                builder.Append(file.LastWriteUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture).PadRight(22));
                builder.AppendLine(file.Path);
            }
            if (category.Files.Count > shown) builder.AppendLine(String.Format(Localization.CultureFor(language), Localization.Text(language, "… {0} more files"), (category.Files.Count - shown).ToString(Localization.CultureFor(language))));
            previewText.Text = builder.ToString();
        }

        private void CleanSelected(object sender, EventArgs e)
        {
            if (busy) return;
            List<CleanupCategory> selected = categories.Where(delegate(CleanupCategory item) { return item.Selected.Checked && item.Files.Count > 0; }).ToList();
            List<CleanupFileCandidate> files = selected.SelectMany(delegate(CleanupCategory item) { return item.Files; }).ToList();
            if (files.Count == 0) return;
            if (selected.Any(item => item.Id == "stremio-cache") && StremioRunning())
            {
                GlassMessageDialog.Show(this, Localization.Pair(language, "Close Stremio before cleaning its cache.", "Închide Stremio înainte de a-i curăța cache-ul."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (selected.Any(delegate(CleanupCategory item) { return item.IsBrowserCategory; }))
            {
                string[] runningBrowsers = GetRunningSupportedBrowsers();
                if (runningBrowsers.Length > 0)
                {
                    GlassMessageDialog.Show(this, Localization.Pair(language, "Close all open browsers and rescan before cleanup. Nothing was deleted.", "Închide toate browserele deschise și rescanează înainte de curățare. Nu am șters nimic."), Localization.Pair(language, "Browser still open", "Browser încă deschis"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }
            long bytes = files.Sum(delegate(CleanupFileCandidate file) { return file.Length; });
            bool ro = language == AppLanguage.Romanian;
            if (selected.Any(delegate(CleanupCategory item) { return item.ConfirmCookies; }))
            {
                string cookiePrompt = Localization.Pair(language, "Deleting cookies can sign you out of websites and remove sign-in preferences. Continue?", "Ștergerea cookie-urilor te poate deconecta de pe site-uri și poate șterge preferințele de autentificare. Vrei să continui?");
                if (GlassMessageDialog.Show(this, cookiePrompt, Localization.Pair(language, "Confirm cookie deletion", "Confirmă ștergerea cookie-urilor"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            if (selected.Any(delegate(CleanupCategory item) { return item.ConfirmHistory; }))
            {
                string historyPrompt = Localization.Pair(language, "Deleting Chromium history also removes its download list. Bookmarks and saved passwords are not included. Firefox is excluded because it stores history and bookmarks together. Continue?", "Ștergerea istoricului Chromium șterge și lista de descărcări. Marcajele și parolele salvate nu sunt incluse. Firefox nu este inclus aici, deoarece baza lui de date combină istoricul cu marcajele. Continui?");
                if (GlassMessageDialog.Show(this, historyPrompt, Localization.Pair(language, "Confirm history deletion", "Confirmă ștergerea istoricului"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            string prompt = String.Format(Localization.CultureFor(language), Localization.Text(language, "Delete {0} temporary files from {1} categories (about {2})? Locked, recent, or out-of-scope files will be kept."), files.Count.ToString("N0", Localization.CultureFor(language)), selected.Count.ToString(Localization.CultureFor(language)), MemoryOptimizerPolicy.FormatBytes(bytes, language));
            if (GlassMessageDialog.Show(this, prompt, Localization.Pair(language, "Confirm cleanup", "Confirmă curățarea"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            busy = true;
            selectAllCheckBox.Enabled = false;
            scanButton.Enabled = false;
            cleanButton.Enabled = false;
            foreach (CleanupCategory category in categories) category.PreviewButton.Enabled = false;
            status.Text = Localization.Pair(language, "Deleting the selected temporary files...", "Șterg fișierele temporare selectate...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                int deleted = 0;
                long freed = 0;
                int skipped = 0;
                var stremioPaths = new HashSet<string>(selected.Where(c => c.Id == "stremio-cache").SelectMany(c => c.Files).Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
                var stremioCheck = new Stopwatch();
                bool stremioOpen = false;
                HashSet<string> deletedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> browserPaths = new HashSet<string>(selected.Where(delegate(CleanupCategory item) { return item.IsBrowserCategory; }).SelectMany(delegate(CleanupCategory item) { return item.Files; }).Select(delegate(CleanupFileCandidate file) { return file.Path; }), StringComparer.OrdinalIgnoreCase);
                Stopwatch browserProcessCheck = Stopwatch.StartNew();
                bool browserProcessRunning = browserPaths.Count > 0 && GetRunningSupportedBrowsers().Length > 0;
                foreach (CleanupFileCandidate file in files)
                {
                    try
                    {
                        if (stremioPaths.Contains(file.Path))
                        {
                            if (!stremioCheck.IsRunning || stremioCheck.ElapsedMilliseconds >= 250)
                            {
                                stremioOpen = StremioRunning();
                                stremioCheck.Restart();
                            }
                            if (stremioOpen || !IsSafeNonReparsePath(file.Path, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))) { skipped++; continue; }
                        }
                        if (browserPaths.Contains(file.Path))
                        {
                            if (browserProcessCheck.ElapsedMilliseconds >= 250)
                            {
                                browserProcessRunning = GetRunningSupportedBrowsers().Length > 0;
                                browserProcessCheck.Restart();
                            }
                            if (browserProcessRunning) { skipped++; continue; }
                        }
                        if (!DeleteReviewedFile(file)) { skipped++; continue; }
                        deleted++;
                        freed += file.Length;
                        deletedPaths.Add(file.Path);
                    }
                    catch { skipped++; }
                }
                PostToUi(delegate
                {
                    busy = false;
                    foreach (CleanupCategory category in categories)
                    {
                        category.Files.RemoveAll(delegate(CleanupFileCandidate file) { return deletedPaths.Contains(file.Path); });
                        category.SizeLabel.Text = GetCategoryCountText(category);
                        category.PreviewButton.Enabled = category.Files.Count > 0;
                    }
                    scanButton.Enabled = true;
                    status.Text = String.Format(Localization.CultureFor(language), Localization.Text(language, "Cleanup complete: {0} deleted · {1} freed · {2} kept."), deleted.ToString("N0", Localization.CultureFor(language)), MemoryOptimizerPolicy.FormatBytes(freed, language), skipped.ToString("N0", Localization.CultureFor(language)));
                    UpdateSelectionSummary();
                });
            });
        }

        internal AutomaticCleanupResult CleanAutomaticOnExit(CancellationToken cancellationToken, Action<string> reportProgress)
        {
            AutomaticCleanupResult result = new AutomaticCleanupResult();
            RefreshBrowserLocations();
            cancellationToken.ThrowIfCancellationRequested();
            string[] runningBrowsers = GetRunningSupportedBrowsers();
            int categoryIndex = 0;
            foreach (CleanupCategory category in categories.Where(delegate(CleanupCategory item) { return item.Id == "user-temp" || item.Id == "browser-cache"; }))
            {
                cancellationToken.ThrowIfCancellationRequested();
                categoryIndex++;
                if (reportProgress != null) reportProgress(categoryIndex == 1 ? "user-temp" : "browser-cache");
                if (!AutomaticCleanupPolicy.IsCategoryEligible(category.Id, runningBrowsers.Length > 0))
                {
                    result.SkippedBrowserCategories++;
                    continue;
                }
                List<CleanupFileCandidate> files = new List<CleanupFileCandidate>();
                DateTime cutoff = DateTime.UtcNow.Subtract(category.MinimumAge);
                // Keep the automatic scope independent of merged manual-scan roots.
                var automaticRoots = category.Id == "user-temp"
                    ? TempRoots(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), null)
                    : category.Roots;
                foreach (string root in automaticRoots)
                {
                    if (files.Count >= MaximumFilesPerCategory) break;
                    if (!SafeDirectoryTree(root)) continue;
                    ScanDirectory(root, root, cutoff, files, cancellationToken);
                }
                DeleteAutomaticFiles(category.IsBrowserCategory, files, cancellationToken, result,
                    delegate { return GetRunningSupportedBrowsers().Length > 0; });
            }
            if (reportProgress != null) reportProgress("complete");
            return result;
        }

        internal static void DeleteAutomaticFiles(bool browserCache, IEnumerable<CleanupFileCandidate> files,
            CancellationToken token, AutomaticCleanupResult result, Func<bool> browserRunning)
        {
            var check = new Stopwatch();
            foreach (var file in files)
            {
                token.ThrowIfCancellationRequested();
                if (browserCache && (!check.IsRunning || check.ElapsedMilliseconds >= 250))
                {
                    if (browserRunning()) { result.SkippedBrowserCategories++; return; }
                    check.Restart();
                }
                try { if (DeleteReviewedFile(file)) result.DeletedFiles++; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (System.Security.SecurityException) { }
            }
        }
        private static bool IsWithinRoot(string path, string root)
        {
            try
            {
                string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string fullPath = Path.GetFullPath(path);
                return fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    fullPath.StartsWith(fullRoot + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        internal static bool DeleteReviewedFile(CleanupFileCandidate file)
        {
            if (!IsWithinRoot(file.Path, file.Root) || !SafeDirectoryTree(Path.GetDirectoryName(file.Path))) return false;
            var current = new FileInfo(file.Path);
            if (!current.Exists || (current.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                current.Length != file.Length || current.LastWriteTimeUtc != file.LastWriteUtc || current.LastWriteTimeUtc >= file.CutoffUtc) return false;
            current.Delete();
            return true;
        }

        private static bool IsSafeNonReparsePath(string path, string root)
        {
            try
            {
                string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                FileAttributes rootAttributes = File.GetAttributes(fullRoot);
                if ((rootAttributes & FileAttributes.ReparsePoint) != 0) return false;
                string directory = Path.GetDirectoryName(Path.GetFullPath(path));
                while (!String.IsNullOrEmpty(directory) && directory.Length >= fullRoot.Length)
                {
                    if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) return false;
                    if (String.Equals(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), fullRoot, StringComparison.OrdinalIgnoreCase)) return true;
                    directory = Path.GetDirectoryName(directory);
                }
            }
            catch { }
            return false;
        }

        private void PostToUi(MethodInvoker action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); } catch (InvalidOperationException) { }
        }
    }
}

