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

    internal sealed class DiskUsageScan
    {
        internal readonly List<DiskUsageEntry> Entries = new List<DiskUsageEntry>();
        internal int Skipped;
        private readonly IProgress<string> progress;
        private readonly Stopwatch progressInterval = Stopwatch.StartNew();

        internal DiskUsageScan(IProgress<string> progress = null) { this.progress = progress; }

        internal void Read(string folder, CancellationToken token)
        {
            Measure(new DirectoryInfo(folder), true, token);
            Entries.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
        }

        private long Measure(DirectoryInfo folder, bool listChildren, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (progress != null && progressInterval.ElapsedMilliseconds >= 500)
            {
                progress.Report(folder.FullName);
                progressInterval.Restart();
            }
            long total = 0;
            try
            {
                if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) { Skipped++; return 0; }
                foreach (FileSystemInfo item in folder.EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        if ((item.Attributes & FileAttributes.ReparsePoint) != 0) { Skipped++; continue; }
                        DirectoryInfo child = item as DirectoryInfo;
                        long bytes = child == null ? ((FileInfo)item).Length : Measure(child, false, token);
                        total += bytes;
                        if (listChildren) Entries.Add(new DiskUsageEntry { Path = item.FullName, Directory = child != null, Bytes = bytes });
                    }
                    catch (IOException) { Skipped++; }
                    catch (UnauthorizedAccessException) { Skipped++; }
                    catch (SecurityException) { Skipped++; }
                }
            }
            catch (IOException) { Skipped++; }
            catch (UnauthorizedAccessException) { Skipped++; }
            catch (SecurityException) { Skipped++; }
            return total;
        }
    }

    internal sealed class DiskUsageForm : Form
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHQueryRecycleBin(string root, [In, Out] byte[] info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHEmptyRecycleBin(IntPtr owner, string root, uint flags);

        private readonly AppLanguage language;
        private readonly ComboBox drives = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70 };
        private readonly Button up = new Button { AutoSize = true, Enabled = false }, bin = new Button { AutoSize = true, Enabled = false };
        private readonly Label location = new Label { Dock = DockStyle.Top, Height = 34, AutoEllipsis = true };
        private readonly Label status = new Label { Dock = DockStyle.Bottom, Height = 42 };
        private readonly ListView list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
        private string folder;
        private CancellationTokenSource scan;
        private readonly Stack<KeyValuePair<string, DiskUsageScan>> parents = new Stack<KeyValuePair<string, DiskUsageScan>>();
        private DiskUsageScan displayed;

        private string T(params string[] values) { return values[(int)language]; }

        internal DiskUsageForm(AppLanguage language, string selectedDrive)
        {
            this.language = language;
            Text = T("Disk space", "Spațiu pe disc", "Espace disque", "Espacio en disco", "Spazio su disco", "Speicherplatz", "Espaço em disco");
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(800, 490);
            MinimumSize = new Size(540, 330);
            Padding = new Padding(16);
            BackColor = LiquidGlassTheme.Window;
            ForeColor = LiquidGlassTheme.Text;
            list.BackColor = LiquidGlassTheme.WindowRaised;
            list.ForeColor = ForeColor;
            list.Columns.Add(T("Folder or file", "Folder sau fișier", "Dossier ou fichier", "Carpeta o archivo", "Cartella o file", "Ordner oder Datei", "Pasta ou ficheiro"), 420);
            list.Columns.Add(T("Logical size", "Dimensiune logică", "Taille logique", "Tamaño lógico", "Dimensione logica", "Logische Größe", "Tamanho lógico"), 130);
            list.Resize += delegate { list.Columns[0].Width = Math.Max(150, list.ClientSize.Width - 155); };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 8) };
            up.Text = T("Up", "Folder superior", "Remonter", "Subir", "Risali", "Nach oben", "Subir");
            var clean = new Button { AutoSize = true, Text = Localization.Get(language, "CleanupTab"), DialogResult = DialogResult.OK };
            foreach (Button button in new[] { up, clean, bin }) { button.FlatStyle = FlatStyle.Flat; button.BackColor = LiquidGlassTheme.GlassInset; }
            bar.Controls.AddRange(new Control[] { drives, up, clean, bin });
            Controls.Add(list); Controls.Add(status); Controls.Add(location); Controls.Add(bar);
            foreach (DriveInfo drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed)) drives.Items.Add(drive.Name);
            drives.SelectedItem = selectedDrive;
            if (drives.SelectedIndex < 0 && drives.Items.Count > 0) drives.SelectedIndex = 0;
            Shown += delegate { OpenDrive(); };
            drives.SelectedIndexChanged += delegate { OpenDrive(); };
            up.Click += delegate
            {
                if (parents.Count == 0) return;
                var previous = parents.Pop();
                OpenFolder(previous.Key, previous.Value);
            };
            list.ItemActivate += delegate
            {
                if (displayed == null || list.SelectedItems.Count != 1) return;
                var entry = (DiskUsageEntry)list.SelectedItems[0].Tag;
                if (!entry.Directory) return;
                parents.Push(new KeyValuePair<string, DiskUsageScan>(folder, displayed));
                OpenFolder(entry.Path);
            };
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
            FormClosed += delegate { if (scan != null) scan.Cancel(); };
        }

        private void OpenDrive()
        {
            parents.Clear();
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
            OpenFolder(root);
        }

        private static string FormatSize(long bytes)
        {
            if (bytes >= 1073741824L) return (bytes / 1073741824d).ToString("N2") + " GiB";
            if (bytes >= 1048576L) return (bytes / 1048576d).ToString("N1") + " MiB";
            return bytes.ToString("N0") + " B";
        }

        private async void OpenFolder(string path, DiskUsageScan previous = null)
        {
            if (scan != null) scan.Cancel();
            var request = new CancellationTokenSource();
            scan = request;
            folder = path;
            displayed = null;
            location.Text = path;
            up.Enabled = parents.Count > 0;
            list.Items.Clear();
            string scanning = T("Scanning…", "Se analizează…", "Analyse…", "Analizando…", "Analisi…", "Analyse läuft…", "A analisar…");
            status.Text = scanning;
            try
            {
                var result = previous ?? new DiskUsageScan(new Progress<string>(current =>
                {
                    if (scan == request && !request.IsCancellationRequested && !IsDisposed) status.Text = scanning + "  " + current;
                }));
                if (previous == null)
                    await Task.Run(delegate { result.Read(path, request.Token); }, request.Token);
                if (request.IsCancellationRequested || IsDisposed) return;
                displayed = result;
                list.BeginUpdate();
                try
                {
                    foreach (var entry in result.Entries)
                    {
                        var row = new ListViewItem(Path.GetFileName(entry.Path) + (entry.Directory ? Path.DirectorySeparatorChar.ToString() : "")) { Tag = entry };
                        row.SubItems.Add(FormatSize(entry.Bytes)); list.Items.Add(row);
                    }
                }
                finally { list.EndUpdate(); }
                status.Text = T("Double-click a folder to explore. Skipped entries", "Dublu clic pe un folder pentru detalii. Elemente omise", "Double-cliquez sur un dossier. Éléments ignorés", "Doble clic para explorar. Elementos omitidos", "Doppio clic per esplorare. Elementi ignorati", "Doppelklick öffnet einen Ordner. Übersprungen", "Clique duas vezes para explorar. Itens ignorados") + ": " + result.Skipped;
            }
            catch (OperationCanceledException) { }
            finally { if (scan == request) scan = null; request.Dispose(); }
        }
    }
}
