using System;
using System.Threading.Tasks;

namespace NetworkMonitorApp
{
    internal sealed partial class UninstallPage
    {
        private readonly Func<Task<ApplicationInventoryResult>> read;
        private ApplicationInventoryResult data;
        private bool loading;
        private bool failed;
        internal string Summary { get { return summary.Text; } }
        internal string Details { get { return details.Text; } }

        internal void EnsureLoaded()
        {
            if (data == null && !failed) Reload();
        }

        private async void Reload()
        {
            if (loading) return;
            loading = true;
            failed = false;
            refresh.Enabled = false;
            Render(true);
            try { data = await read(); }
            catch (Exception) { failed = true; }
            finally
            {
                loading = false;
                if (!IsDisposed && !Disposing)
                {
                    refresh.Enabled = true;
                    Render(true);
                }
            }
        }
    }
}
