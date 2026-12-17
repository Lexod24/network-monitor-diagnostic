using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private static void TestUninstallPage(List<string> results)
        {
            Action<bool,string> check = (ok, name) => results.Add((ok ? "PASS" : "FAIL") + " | inventory page | " + name);
            var inventory = new ApplicationInventoryResult();
            var a = new ApplicationDecision { Visible = true, Application = new InstalledApplication {
                Identity = new ApplicationIdentity(RegistryHive.CurrentUser, RegistryView.Registry32, "a", null),
                DisplayName = "Alpha", Publisher = "Zulu", EstimatedSizeBytes = 2048, InstallDate = new DateTime(2024,1,1),
                InstallLocation = @"C:\SECRET\remove.exe", UninstallString = "SECRET", QuietUninstallString = "SECRET" } };
            var b = new ApplicationDecision { Visible = true, Reason = ProtectionReason.Driver, Application = new InstalledApplication {
                Identity = new ApplicationIdentity(RegistryHive.LocalMachine, RegistryView.Registry64, "b", null),
                DisplayName = "Beta", Publisher = "Acme", EstimatedSizeBytes = 512, InstallDate = new DateTime(2025,1,1) } };
            inventory.Entries.AddRange(new[] { b, a, new ApplicationDecision() });
            Func<string,int,int,bool,List<ApplicationDecision>> query = (text, filter, column, reverse) =>
                ApplicationListQuery.Select(inventory, text, filter, column, reverse);
            check(query("",0,0,false).SequenceEqual(new[] { a,b }), "visible sorted names");
            check(query(" ALp ",0,0,false).SequenceEqual(new[] { a }), "name search");
            check(query("cMe",0,0,false).SequenceEqual(new[] { b }), "publisher search");
            check(query("",1,0,false).SequenceEqual(new[] { a }), "eligible only");
            check(query("",2,0,false).SequenceEqual(new[] { b }), "blocked only");
            check(query("",0,1,true).FirstOrDefault() == a, "publisher descending");
            check(query("",0,2,false).FirstOrDefault() == a, "install date ascending");
            check(query("",0,3,true).FirstOrDefault() == a, "size descending");
            b.Application.EstimatedSizeBytes = null;
            check(query("",0,3,false).FirstOrDefault() == a, "unknown size last");
            check(ApplicationListQuery.Size(2048, AppLanguage.English).Contains("KiB") &&
                ApplicationListQuery.Size(null, AppLanguage.English) == "—", "units and absent size");
            check(ApplicationListQuery.Date(null, AppLanguage.Romanian) == "—" &&
                ApplicationListQuery.Date(a.Application.InstallDate, AppLanguage.Romanian).Contains("2024"), "localized date");
            string[] labels = "Tab Search All Eligible Blocked Refresh Name Publisher Date Size Version Location Source Loading Empty Error Count Units".Split(' ');
            foreach (AppLanguage language in Enum.GetValues(typeof(AppLanguage)))
            {
                bool valid = true;
                foreach (string suffix in labels.Concat(Enum.GetNames(typeof(ProtectionReason))))
                {
                    string key = "Uninstall" + suffix;
                    string value = Localization.Get(language, key) ?? "";
                    if (language >= AppLanguage.French)
                        valid &= UninstallTranslations.Labels.ContainsKey(key) &&
                            UninstallTranslations.Labels[key].Length == 5 &&
                            UninstallTranslations.Labels[key][(int)language - (int)AppLanguage.French] == value;
                    if (suffix == "Tab")
                        valid &= value == new[] { "Uninstaller", "Dezinstalare", "Désinstallation", "Desinstalación",
                            "Disinstallazione", "Deinstallation", "Desinstalação" }[(int)language];
                    valid &= !String.IsNullOrWhiteSpace(value) && value != key && (!Enum.IsDefined(typeof(ProtectionReason), suffix) || value != suffix) &&
                        !value.Contains("UninstallString") && !value.Contains("FailureKind") &&
                        String.Join("", Regex.Matches(value, @"\{\d+\}").Cast<Match>().Select(m => m.Value)) ==
                        (suffix == "Count" ? "{0}" : "");
                    if (suffix == "Units") valid &= value.Split('|').Length == 5;
                }
                check(valid, "labels and placeholders " + language);
            }
            var pending = new TaskCompletionSource<ApplicationInventoryResult>();
            using (var page = new UninstallPage(() => pending.Task))
            {
                page.EnsureLoaded();
                check(page.Summary == "Loading applications…", "loading state");
                pending.SetResult(new ApplicationInventoryResult());
                for (int i = 0; i < 10; i++) System.Windows.Forms.Application.DoEvents();
                check(page.Summary == "No matching applications", "empty state");
            }
            using (var page = new UninstallPage(delegate { throw new InvalidOperationException("SECRET"); }))
            {
                page.EnsureLoaded();
                check(page.Summary == "Unable to load applications", "error state");
            }
            using (var page = new UninstallPage(() => Task.FromResult(inventory)))
            {
                page.EnsureLoaded();
                check(page.Details.Contains("Zulu") && page.Details.Contains("HKCU") && !page.Details.Contains("SECRET"), "safe details");
            }
        }
    }
}
