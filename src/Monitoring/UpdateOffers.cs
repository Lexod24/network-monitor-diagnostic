using System;

namespace NetworkMonitorApp
{
    internal sealed class UpdateOffers
    {
        private UpdateManifest pending;
        private Version lastPrompt;
        private Version lastNotice;

        internal bool Receive(UpdateManifest update, bool monitoring)
        {
            pending = update;
            if (!monitoring || (lastNotice != null && lastNotice == update.Version)) return false;
            lastNotice = update.Version;
            return true;
        }

        internal UpdateManifest Take(bool monitoring, bool installing)
        {
            if (monitoring || installing || pending == null) return null;
            UpdateManifest update = pending;
            pending = null;
            if (lastPrompt != null && lastPrompt == update.Version) return null;
            lastPrompt = update.Version;
            return update;
        }

        internal void Defer(UpdateManifest update) { pending = update; }

        internal void Retry(UpdateManifest update)
        {
            pending = update;
            lastPrompt = null;
        }
    }
}
