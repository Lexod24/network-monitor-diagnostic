using System;
using System.Collections.Generic;
using System.Linq;

namespace NetworkMonitorApp
{
    internal static class ApplicationListQuery
    {
        internal static List<ApplicationDecision> Select(ApplicationInventoryResult data, string text,
            int filter, int column, bool descending)
        {
            string term = (text ?? "").Trim();
            var matches = data.Entries.Where(x => x.Visible &&
                (filter == 0 || (filter == 1) == x.CanUninstall) &&
                (Contains(x.Application.DisplayName, term) || Contains(x.Application.Publisher, term)));
            Func<ApplicationDecision, IComparable> sort = item =>
            {
                var app = item.Application;
                switch (column)
                {
                    case 1: return app.Publisher;
                    case 2: return app.InstallDate;
                    case 3: return app.EstimatedSizeBytes;
                    default: return app.DisplayName;
                }
            };
            var comparer = Comparer<IComparable>.Create((a, b) => a is string ?
                StringComparer.OrdinalIgnoreCase.Compare((string)a, (string)b) : Comparer<IComparable>.Default.Compare(a, b));
            var ordered = matches.OrderBy(x => sort(x) == null);
            return (descending ? ordered.ThenByDescending(sort, comparer) : ordered.ThenBy(sort, comparer))
                .ThenBy(x => x.Application.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static bool Contains(string value, string term)
        {
            return (value ?? "").IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static string Location(string location)
        {
            if (String.IsNullOrWhiteSpace(location)) return "—";
            string path = location.Trim().Trim('"');
            return System.Text.RegularExpressions.Regex.IsMatch(path,
                @"(?i)^(?:[a-z]:[\\/]|%[^%]+%[\\/])[^""\r\n]*$") &&
                !System.Text.RegularExpressions.Regex.IsMatch(path, @"(?i)\.(exe|com|bat|cmd|ps1|msi|vbs|js|dll)(?:$|[\s,])")
                ? path : "—";
        }

        internal static string Date(DateTime? date, AppLanguage language)
        {
            return date.HasValue ? date.Value.ToString("d", Localization.CultureFor(language)) : "—";
        }

        internal static string Size(long? bytes, AppLanguage language)
        {
            if (!bytes.HasValue) return "—";
            var units = Localization.Get(language, "UninstallUnits").Split('|');
            double value = bytes.Value;
            int index = 0;
            while (value >= 1024 && index < units.Length - 1) { index++; value /= 1024; }
            return value.ToString("0.#", Localization.CultureFor(language)) + " " + units[index];
        }
    }
}
