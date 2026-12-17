using System;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal sealed class WindowsMsiProductQuery : IMsiProductQuery
    {
        private readonly IMsiApi api;

        internal WindowsMsiProductQuery() : this(new WindowsMsiApi()) { }

        internal WindowsMsiProductQuery(IMsiApi api) { this.api = api; }

        public MsiProductState Query(ApplicationIdentity target)
        {
            Guid code;
            if (target == null || !Guid.TryParse(target.SubKey, out code) || code == Guid.Empty ||
                target.ProductCode != code ||
                (target.Hive != RegistryHive.CurrentUser && target.Hive != RegistryHive.LocalMachine))
                return MsiProductState.Unknown;
            try { return Lookup(code, target.Hive); }
            catch (UnauthorizedAccessException) { return MsiProductState.AccessDenied; }
            catch (System.Security.SecurityException) { return MsiProductState.AccessDenied; }
            catch (DllNotFoundException) { return MsiProductState.Unknown; }
            catch (EntryPointNotFoundException) { return MsiProductState.Unknown; }
            catch (BadImageFormatException) { return MsiProductState.Unknown; }
        }

        private const uint Machine = 4;
        private const uint NoMoreItems = 259;

        private MsiProductState Lookup(Guid code, RegistryHive hive)
        {
            uint context = 0;
            bool multiple = false;
            for (uint index = 0; ; index++)
            {
                string product;
                uint scope;
                uint result = api.Enumerate(index, out product, out scope);
                if (result == NoMoreItems) break;
                if (result != 0) return Failure(result);
                Guid candidate;
                if (!Guid.TryParse(product, out candidate) || candidate == Guid.Empty ||
                    (scope != 1 && scope != 2 && scope != Machine)) return MsiProductState.Unknown;
                if (candidate != code) continue;
                if (context != 0) multiple = true;
                context = scope;
            }

            // Only a completed enumeration of all applicable contexts can establish absence.
            if (context == 0) return MsiProductState.Absent;
            if (multiple || (context == Machine) != (hive == RegistryHive.LocalMachine))
                return MsiProductState.Ambiguous;

            string key = code.ToString("B").ToUpperInvariant();
            string value;
            uint error = api.Info(key, context, out value);
            if (error != 0) return Failure(error);
            int overall = api.State(key);
            // INSTALLSTATE_ABSENT (2) may indicate installation for a different user.
            if ((overall != 1 && overall != 5) || (value != "1" && value != "5"))
                return MsiProductState.Unknown;
            if ((overall == 5) != (value == "5")) return MsiProductState.Ambiguous;
            return overall == 5 ? MsiProductState.Installed : MsiProductState.Advertised;
        }

        private static MsiProductState Failure(uint error)
        {
            return error == 5 ? MsiProductState.AccessDenied : MsiProductState.Unknown;
        }
    }
}
