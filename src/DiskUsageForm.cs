using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed class DiskUsageEntry
    {
        internal string Path;
        internal bool Directory;
        internal long Bytes;
    }

    internal sealed class DuplicateInventory
    {
        private readonly Dictionary<string, List<DiskUsageEntry>> matches = new Dictionary<string, List<DiskUsageEntry>>();
        internal readonly List<List<DiskUsageEntry>> Groups = new List<List<DiskUsageEntry>>();
        internal int Skipped;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        [StructLayout(LayoutKind.Sequential)]
        private struct FileIdentity
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Modified;
            public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle, out FileIdentity info);

        private readonly HashSet<long> candidateSizes = new HashSet<long>();
        internal int FilesHashed { get; private set; }

        private void IndexSizes(DirectoryInfo directory, HashSet<long> seen, CancellationToken token, IProgress<string> progress)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) return;
                if (progress != null && clock.ElapsedMilliseconds >= 350) { progress.Report(directory.FullName); clock.Restart(); }
                foreach (var item in directory.EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    if ((item.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    var child = item as DirectoryInfo;
                    if (child != null) IndexSizes(child, seen, token, progress);
                    else
                    {
                        long length = ((FileInfo)item).Length;
                        if (!seen.Add(length)) candidateSizes.Add(length);
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
        }

        private readonly byte[] buffer = new byte[65536];

        internal void Read(string path, CancellationToken token, IProgress<string> progress)
        {
            IndexSizes(new DirectoryInfo(path), new HashSet<long>(), token, progress);
            Visit(new DirectoryInfo(path), token, progress, true);
            Groups.AddRange(matches.Values.Where(g => g.Count > 1).OrderByDescending(g => g[0].Bytes));
        }

        private string Visit(FileSystemInfo item, CancellationToken token, IProgress<string> progress, bool root)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0) { Skipped++; return null; }
                if (progress != null && clock.ElapsedMilliseconds >= 350) { progress.Report(item.FullName); clock.Restart(); }
                var dir = item as DirectoryInfo;
                long bytes = 0;
                string signature;
                using (var hash = System.Security.Cryptography.SHA256.Create())
                {
                    if (dir == null)
                    {
                        if (!candidateSizes.Contains(((FileInfo)item).Length)) return null;
                        using (var stream = new FileStream(item.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan))
                        {
                            FileIdentity info;
                            // Linked names share storage. Excluding them also prevents a partially
                            // inspected directory from being presented as an independent copy.
                            if (!GetFileInformationByHandle(stream.SafeFileHandle, out info) || info.Links > 1)
                            {
                                Skipped++;
                                return null;
                            }
                            bytes = stream.Length;

                            if (!candidateSizes.Contains(bytes))
                            {
                                // A unique length cannot contribute to an identical file or directory pair.
                                return null;
                            }
                            FilesHashed++;
                            int n;
                            while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                token.ThrowIfCancellationRequested();
                                hash.TransformBlock(buffer, 0, n, buffer, 0);
                            }
                            hash.TransformFinalBlock(buffer, 0, 0);
                            signature = "F" + Convert.ToBase64String(hash.Hash);
                        }
                    }
                    else
                    {
                        bool complete = true;
                        using (var data = new MemoryStream())
                        using (var writer = new BinaryWriter(data))
                        {
                            foreach (var child in dir.EnumerateFileSystemInfos().OrderBy(c => c.Name, StringComparer.Ordinal))
                            {
                                string childSignature = Visit(child, token, progress, false);
                                if (childSignature == null) { complete = false; continue; }
                                writer.Write(child.Name);
                                writer.Write(childSignature);
                                bytes += matches[childSignature][0].Bytes;
                            }
                            if (!complete) return null;
                            writer.Flush();
                            data.Position = 0;
                            signature = "D" + Convert.ToBase64String(hash.ComputeHash(data));
                        }
                    }
                }
                if (!root)
                {
                    List<DiskUsageEntry> group;
                    if (!matches.TryGetValue(signature, out group)) matches.Add(signature, group = new List<DiskUsageEntry>());
                    group.Add(new DiskUsageEntry { Path = item.FullName, Directory = dir != null, Bytes = bytes });
                }
                return signature;
            }
            catch (IOException) { Skipped++; }
            catch (UnauthorizedAccessException) { Skipped++; }
            catch (SecurityException) { Skipped++; }
            return null;
        }
    }
    internal sealed class DiskUsageForm : Form
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHQueryRecycleBin(string root, [In, Out] byte[] info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHEmptyRecycleBin(IntPtr owner, string root, uint flags);

        private readonly AppLanguage language;
        private readonly GlassComboBox drives = new GlassComboBox { Size = new Size(92, 34) };
        private readonly GlassButton up = new GlassButton { Enabled = false }, bin = new GlassButton { Enabled = false };
        private readonly Label location = new Label { Dock = DockStyle.Top, Height = 34, AutoEllipsis = true };
        private readonly Label status = new Label { Dock = DockStyle.Bottom, Height = 42, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        private readonly ListView list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
        private CancellationTokenSource scan;
        private bool duplicateMode;
        internal Func<bool> CleanupBusy;
        internal event Action<CleanupCategory, ReviewedCleanupResult> Cleaned;
        private bool deleting;
        private readonly GlassButton closeView = new GlassButton { Text = "×", Dock = DockStyle.Right, Width = 44, Name = "CloseDiskAnalysis" };
        private readonly TextBox preview = new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Bottom, Height = 96, Visible = false, BorderStyle = BorderStyle.None, BackColor = LiquidGlassTheme.WindowRaised, ForeColor = LiquidGlassTheme.Text };
        private readonly GlassButton review = new GlassButton { Enabled = false };
        private string T(params string[] values) { return values[(int)language]; }

        internal DiskUsageForm(AppLanguage language, string selectedDrive)
        {
            this.language = language;
            Text = T("Disk space", "Spațiu pe disc", "Espace disque", "Espacio en disco", "Spazio su disco", "Speicherplatz", "Espaço em disco");
            GlassWindowEffects.Attach(this, false);
            ShowIcon = false;
            Font = SystemFonts.MessageBoxFont;
            drives.AccessibleName = Text;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(800, 490);
            MinimumSize = new Size(540, 330);
            Padding = new Padding(16);
            BackColor = LiquidGlassTheme.Window;
            ForeColor = LiquidGlassTheme.Text;
            list.BackColor = LiquidGlassTheme.WindowRaised;
            list.ForeColor = ForeColor;
            list.BorderStyle = BorderStyle.None;
            list.OwnerDraw = true;
            list.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e)
            {
                using (var fill = new SolidBrush(LiquidGlassTheme.GlassInset)) e.Graphics.FillRectangle(fill, e.Bounds);
                var bounds = Rectangle.Inflate(e.Bounds, -6, 0);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, list.Font, bounds, ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
            list.DrawItem += delegate(object sender, DrawListViewItemEventArgs e) { e.DrawDefault = true; };
            list.DrawSubItem += delegate(object sender, DrawListViewSubItemEventArgs e) { e.DrawDefault = true; };
            list.Columns.Add(T("Folder or file", "Folder sau fișier", "Dossier ou fichier", "Carpeta o archivo", "Cartella o file", "Ordner oder Datei", "Pasta ou ficheiro"), 420);
            list.Columns.Add(T("Path", "Cale", "Chemin", "Ruta", "Percorso", "Pfad", "Caminho"), 320);
            list.Columns.Add(T("Logical size", "Dimensiune logică", "Taille logique", "Tamaño lógico", "Dimensione logica", "Logische Größe", "Tamanho lógico"), 130);
            list.Resize += delegate { int w = list.ClientSize.Width; list.Columns[0].Width = Math.Max(125, w / 4); list.Columns[1].Width = Math.Max(110, w - list.Columns[0].Width - 155); };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 8) };
            up.Enabled = true;
            up.Text = SearchText;
            review.Text = T("Clean category", "Curăță categoria", "Nettoyer la catégorie", "Limpiar categoría", "Pulisci categoria", "Kategorie bereinigen", "Limpar categoria");
            review.Click += delegate { CleanSelection(); };
            list.SelectedIndexChanged += delegate
            {
                var category = list.SelectedItems.Count == 1 ? list.SelectedItems[0].Tag as CleanupCategory : null;
                review.Enabled = category != null && !deleting;
                preview.Visible = category != null;
                preview.Text = category == null ? "" : TemporaryCleanupPage.PreviewFiles(category, language);
            };
            foreach (GlassButton button in new[] { up, review, bin })
            {
                button.ForeColor = ForeColor;
                button.Height = 34;
                button.TextChanged += delegate { button.Width = TextRenderer.MeasureText(button.Text, button.Font).Width + 32; };
                button.Width = TextRenderer.MeasureText(button.Text, button.Font).Width + 32;
            }
            bar.Controls.AddRange(new Control[] { drives, up, review, bin });
            var surface = new SoftSurfacePanel { Dock = DockStyle.Fill, Padding = new Padding(12), CornerRadius = 16 };
            surface.Controls.Add(list); surface.Controls.Add(preview);
            var heading = new Label { Dock = DockStyle.Top, Height = 42, Font = new Font("Segoe UI", 16, FontStyle.Bold), Text = T("Free up disk space", "Eliberează spațiu pe disc", "Utilisation du disque", "Uso del disco", "Spazio occupato", "Speicherbelegung", "Utilização do disco") };
            var header = new Panel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(0, 0, 0, 6) };
            heading.Dock = DockStyle.Fill;
            closeView.AccessibleName = T("Close and return to System", "Închide și revino la Sistem", "Fermer et revenir au système", "Cerrar y volver a Sistema", "Chiudi e torna a Sistema", "Schließen und zurück zu System", "Fechar e voltar ao Sistema");
            closeView.ForeColor = ForeColor;
            closeView.BackColor = LiquidGlassTheme.GlassInset;
            closeView.Click += delegate { Close(); };
            CancelButton = closeView;
            header.Controls.Add(heading);
            header.Controls.Add(closeView);
            Controls.Add(surface); Controls.Add(status); Controls.Add(location); Controls.Add(bar); Controls.Add(header);
            foreach (DriveInfo drive in DriveInfo.GetDrives().Where(d => (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady)) drives.Items.Add(drive.Name);
            drives.SelectedIndex = drives.Items.IndexOf(selectedDrive ?? String.Empty);
            if (drives.SelectedIndex < 0 && drives.Items.Count > 0) drives.SelectedIndex = 0;
            Shown += delegate { OpenDrive(); };
            drives.SelectedIndexChanged += delegate { OpenDrive(); };
            up.Click += delegate
            {
                if (duplicateMode) { OpenDrive(); return; }
                using (var picker = new FolderBrowserDialog { ShowNewFolderButton = false, SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Description = SearchText })
                    if (picker.ShowDialog(this) == DialogResult.OK) ShowResults(picker.SelectedPath, true);
            };
            list.ItemActivate += delegate { if (review.Enabled) review.PerformClick(); };
            bin.Click += delegate
            {
                string root = (string)drives.SelectedItem;
                string prompt = String.Format(T("Permanently delete all items in the Recycle Bin on {0}?", "Ștergi definitiv toate elementele din Coșul de reciclare de pe {0}?", "Supprimer définitivement tous les éléments de la corbeille de {0} ?", "¿Eliminar definitivamente todos los elementos de la papelera de {0}?", "Eliminare definitivamente tutti gli elementi del cestino di {0}?", "Alle Elemente im Papierkorb auf {0} endgültig löschen?", "Eliminar permanentemente todos os itens da reciclagem de {0}?"), root);
                if (GlassMessageDialog.Show(this, prompt, bin.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                const uint noSecondConfirmation = 1;
                int result = SHEmptyRecycleBin(Handle, root, noSecondConfirmation);
                if (result < 0 && result != unchecked((int)0x800704C7)) GlassMessageDialog.Show(this, Marshal.GetExceptionForHR(result).Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                OpenDrive();
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (deleting && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
            FormClosed += delegate { if (scan != null) scan.Cancel(); };
        }

        private async void CleanSelection()
        {
            if (deleting || list.SelectedItems.Count != 1) return;
            var row = list.SelectedItems[0];
            var category = row.Tag as CleanupCategory;
            if (category == null || category.Files.Count == 0) return;
            if (CleanupBusy != null && CleanupBusy())
            {
                status.Text = Localization.Pair(language, "A cleanup operation is in progress. Review this category after it finishes.", "O operațiune de curățare este în curs. Verifică această categorie după finalizare.");
                return;
            }
            var files = category.Files.ToList();
            string name = Localization.Pair(language, category.NameEnglish, category.NameRomanian);
            string prompt = String.Format(Localization.CultureFor(language), Localization.Pair(language,
                "Delete {0} temporary files from {1} categories (about {2})? Locked, recent, or out-of-scope files will be kept.", "Ștergi {0} fișiere temporare din {1} categorii (aproximativ {2})? Fișierele blocate, recente sau din afara categoriilor selectate vor fi păstrate."),
                files.Count, 1, FormatSize(files.Sum(f => f.Length)));
            if (GlassMessageDialog.Show(this, name + Environment.NewLine + prompt, review.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            deleting = true;
            bool binEnabled = bin.Enabled;
            closeView.Enabled = drives.Enabled = up.Enabled = review.Enabled = bin.Enabled = list.Enabled = false;
            status.Text = Localization.Pair(language, "Deleting the selected temporary files...", "Șterg fișierele temporare selectate...");
            try
            {
                var result = await Task.Run(() => TemporaryCleanupPage.DeleteCategoryFiles(new[] { category }, files));
                if (IsDisposed) return;
                category.Files.RemoveAll(f => result.DeletedPaths.Contains(f.Path));
                row.Selected = false;
                if (category.Files.Count == 0) list.Items.Remove(row);
                else row.SubItems[2].Text = FormatSize(category.Files.Sum(f => f.Length));
                preview.Visible = false;
                preview.Clear();
                status.Text = name + " · " + result.Summary(language);
                if (Cleaned != null) Cleaned(category, result);
            }
            finally
            {
                deleting = false;
                if (!IsDisposed)
                {
                    closeView.Enabled = drives.Enabled = up.Enabled = list.Enabled = true;
                    bin.Enabled = binEnabled;
                }
            }
        }
        private void OpenDrive()
        {

            string root = drives.SelectedItem as string;
            bin.Enabled = false;
            if (root == null) return;
            // shellapi.h uses pack(1) on Win32 and native alignment on Win64.
            int offset = IntPtr.Size;
            byte[] info = new byte[offset + 16];
            BitConverter.GetBytes(info.Length).CopyTo(info, 0);
            bool known = SHQueryRecycleBin(root, info) == 0;
            bin.Text = T("Empty Recycle Bin", "Golește Coșul", "Vider la corbeille", "Vaciar papelera", "Svuota cestino", "Papierkorb leeren", "Esvaziar reciclagem") + (known ? " · " + FormatSize(BitConverter.ToInt64(info, offset)) : "");
            bin.Enabled = known && BitConverter.ToInt64(info, offset + 8) > 0;
            ShowResults(root, false);
        }

        private static string FormatSize(long bytes)
        {
            if (bytes >= 1073741824L) return (bytes / 1073741824d).ToString("N2") + " GiB";
            if (bytes >= 1048576L) return (bytes / 1048576d).ToString("N1") + " MiB";
            return bytes.ToString("N0") + " B";
        }

        private string SearchText { get { return T("Find duplicates…", "Caută duplicate…", "Chercher des doublons…", "Buscar duplicados…", "Cerca duplicati…", "Duplikate suchen…", "Procurar duplicados…"); } }

        private async void ShowResults(string path, bool duplicates)
        {
            if (scan != null) scan.Cancel();
            var request = new CancellationTokenSource();
            scan = request;
            duplicateMode = duplicates;
            up.Text = duplicates ? T("Back to cleanup", "Înapoi la curățare", "Retour au nettoyage", "Volver a limpieza", "Torna alla pulizia", "Zur Bereinigung", "Voltar à limpeza") : SearchText;
            bin.Visible = review.Visible = !duplicates;
            list.Items.Clear();
            list.Columns[0].Text = duplicates ? T("Duplicate", "Duplicat", "Doublon", "Duplicado", "Duplicato", "Duplikat", "Duplicado") : T("Cleanup category", "Ce poți curăța", "Catégorie", "Categoría", "Categoria", "Kategorie", "Categoria");
            list.ShowGroups = duplicates;
            list.Groups.Clear();
            location.Text = path;
            string scanning = T("Scanning…", "Se analizează…", "Analyse…", "Analizando…", "Analisi…", "Analyse läuft…", "A analisar…");
            status.Text = scanning;
            IProgress<string> progress = new Progress<string>(p => { if (scan == request && !IsDisposed && !request.IsCancellationRequested) status.Text = scanning + "  " + p; });
            try
            {
                if (duplicates)
                {
                    var found = new DuplicateInventory();
                    await Task.Run(() => found.Read(path, request.Token, progress), request.Token);
                    if (request.IsCancellationRequested || IsDisposed) return;
                    list.BeginUpdate();
                    try
                    {
                        foreach (var group in found.Groups)
                        {
                            var label = new ListViewGroup((group[0].Directory ? T("Folders", "Foldere", "Dossiers", "Carpetas", "Cartelle", "Ordner", "Pastas") : T("Files", "Fișiere", "Fichiers", "Archivos", "File", "Dateien", "Ficheiros")) + " · " + (list.Groups.Count + 1));
                            list.Groups.Add(label);
                            foreach (var entry in group)
                            {
                                var row = new ListViewItem(Path.GetFileName(entry.Path), label);
                                row.SubItems.Add(entry.Path);
                                row.SubItems.Add(FormatSize(entry.Bytes));
                                list.Items.Add(row);
                            }
                        }
                    }
                    finally { list.EndUpdate(); }
                    status.Text = T("Duplicate groups", "Grupuri de duplicate", "Groupes de doublons", "Grupos de duplicados", "Gruppi di duplicati", "Duplikatgruppen", "Grupos de duplicados") + ": " + found.Groups.Count + "    ·    " + T("Skipped", "Omise", "Ignorés", "Omitidos", "Ignorati", "Übersprungen", "Ignorados") + ": " + found.Skipped;
                }
                else
                {
                    var drive = new DriveInfo(path);
                    location.Text += "    " + String.Format(T("{0} free of {1}", "{0} liberi din {1}", "{0} libres sur {1}", "{0} libres de {1}", "{0} liberi su {1}", "{0} frei von {1}", "{0} livres de {1}"), FormatSize(drive.AvailableFreeSpace), FormatSize(drive.TotalSize));
                    var categories = await Task.Run(() => TemporaryCleanupPage.FindDiskCandidates(path, request.Token, progress), request.Token);
                    if (request.IsCancellationRequested || IsDisposed) return;
                    foreach (var category in categories.OrderByDescending(c => c.Files.Sum(f => f.Length)))
                    {
                        var row = new ListViewItem(Localization.Pair(language, category.NameEnglish, category.NameRomanian)) { Tag = category };
                        row.SubItems.Add(String.Join(" · ", category.Roots));
                        row.SubItems.Add(FormatSize(category.Files.Sum(f => f.Length)) + TemporaryCleanupPage.LimitNotice(category.Files.Count, language));
                        list.Items.Add(row);
                    }
                    status.Text = categories.Count == 0 ? T("No eligible files found", "Nu s-au găsit fișiere eligibile", "Aucun fichier éligible", "No hay archivos aptos", "Nessun file idoneo", "Keine geeigneten Dateien", "Nenhum ficheiro elegível") :
                        T("Select a category to review its files.", "Selectează o categorie pentru a verifica fișierele înainte de ștergere.", "Sélectionnez une catégorie pour examiner ses fichiers.", "Selecciona una categoría para revisar sus archivos.", "Seleziona una categoria per esaminare i file.", "Kategorie auswählen, um Dateien zu prüfen.", "Selecione uma categoria para rever os ficheiros.");
                    if (categories.Count > 0) status.Text += TemporaryCleanupPage.LimitNotice(categories.Max(c => c.Files.Count), language);
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException ex) { if (scan == request && !IsDisposed) status.Text = ex.Message; }
            catch (UnauthorizedAccessException ex) { if (scan == request && !IsDisposed) status.Text = ex.Message; }
            finally { if (scan == request) scan = null; request.Dispose(); }
        }
    }
}
