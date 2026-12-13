using System;
using System.Globalization;

namespace NetworkMonitorApp
{
    internal static class NetworkMessages
    {
        private static string Label(AppLanguage language, string key, string fallback)
        {
            return language >= AppLanguage.French && language <= AppLanguage.Portuguese
                ? TranslationLookup.Get(language, key) : fallback;
        }

        internal static string Event(AppLanguage language, string code)
        {
            bool ro = language == AppLanguage.Romanian;
            string count = "";
            int separator = (code ?? "").LastIndexOf(':');
            int parsedCount;
            if (separator > 0 && Int32.TryParse(code.Substring(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out parsedCount))
            {
                count = " ×" + parsedCount.ToString(CultureInfo.InvariantCulture);
                code = code.Substring(0, separator);
            }
            switch (code)
            {
                case "WiFiDisconnected": return Label(language, code, ro ? "Wi-Fi deconectat" : "Wi-Fi disconnected");
                case "WeakWiFiSignal": return Label(language, code, ro ? "Semnal Wi-Fi slab" : "Weak Wi-Fi signal");
                case "GatewayUnreachable": return Label(language, code, ro ? "Gateway fara raspuns" : "Gateway did not respond");
                case "InternetTargetDisagreement": return Label(language, code, ro ? "Tinte Internet cu raspunsuri diferite" : "Internet targets disagree");
                case "IPv6TargetDisagreement": return Label(language, code, ro ? "Tinte IPv6 cu raspunsuri diferite" : "IPv6 targets disagree");
                case "IPv6OnlyReachable": return Label(language, code, ro ? "Acces confirmat prin IPv6" : "IPv6 access confirmed");
                case "CaptivePortalSuspected": return Label(language, code, ro ? "Portal captiv sau interceptare HTTPS suspectata" : "Captive portal or HTTPS interception suspected");
                case "ActiveRouteChanged": return Label(language, code, ro ? "Ruta de retea a trecut pe alta interfata" : "Windows switched the active route interface");
                case "ICMPUnavailableHTTPSOk": return Label(language, code, ro ? "Ping filtrat, HTTPS reusit" : "Ping unavailable, HTTPS succeeded");
                case "InternetOutage": return Label(language, code, ro ? "Probe Internet neconcludente" : "Internet probes inconclusive");
                case "InternetOutageSuspected": return Label(language, code, ro ? "Intrerupere Internet suspectata" : "Internet interruption suspected");
                case "DNSFailure": return Label(language, code, ro ? "Esec DNS" : "DNS failure");
                case "DNSProbeDisagreement": return Label(language, code, ro ? "Rezultate DNS diferite intre domenii" : "DNS results differ across domains");
                case "GatewayLatencySpike": return Label(language, code, ro ? "Latența gateway-ului a crescut" : "Gateway latency spike");
                case "InternetLatencySpike": return Label(language, code, ro ? "Latența Internetului a crescut" : "Internet latency spike");
                case "HTTPSLatencySpike": return Label(language, code, ro ? "Latența HTTPS a crescut" : "HTTPS latency spike");
                case "HTTPSProbeDisagreement": return Label(language, code, ro ? "Endpointurile HTTPS au rezultate diferite" : "HTTPS endpoints disagree");
                case "WifiAccessPointChanged": return Label(language, code, ro ? "Punctul de acces Wi-Fi s-a schimbat" : "Wi-Fi access point changed") + count;
                case "WindowsWifiConnected": return Label(language, code, ro ? "Jurnal Windows: Wi-Fi conectat" : "Windows log: Wi-Fi connected") + count;
                case "WindowsWifiDisconnected": return Label(language, code, ro ? "Jurnal Windows: Wi-Fi deconectat" : "Windows log: Wi-Fi disconnected") + count;
                case "WindowsWifiConnectFailed": return Label(language, code, ro ? "Jurnal Windows: conectare Wi-Fi eșuată" : "Windows log: Wi-Fi connection failed") + count;
                case "WindowsDnsTimeout": return Label(language, code, ro ? "Jurnal Windows: timeout DNS" : "Windows log: DNS timeout") + count;
                case "WindowsDhcpIssue": return Label(language, code, ro ? "Jurnal Windows: problemă DHCP" : "Windows log: DHCP issue") + count;
                case "WindowsInterfaceDisconnected": return Label(language, code, ro ? "Jurnal Windows: interfață deconectată" : "Windows log: interface disconnected") + count;
                case "WindowsInterfaceConnected": return Label(language, code, ro ? "Jurnal Windows: interfață reconectată" : "Windows log: interface reconnected") + count;
                case "WindowsAdapterReset": return Label(language, code, ro ? "Jurnal Windows: adaptorul se resetează sau a terminat resetarea" : "Windows log: adapter reset started or completed") + count;
                case "WindowsEventAccessNotConsented": return Label(language, code, ro ? "Jurnalele Windows: colectarea nu a fost aprobată pentru această sesiune." : "Windows logs: collection was not enabled for this session.");
                case "WindowsEventAccessDenied": return Label(language, code, ro ? "Jurnalele Windows: acces refuzat de Windows pentru cel puțin un jurnal; probele active au continuat fără drepturi de administrator." : "Windows logs: Windows denied access to at least one channel; active probes continued without administrator rights.");
                case "WindowsEventAccessUnavailable": return Label(language, code, ro ? "Jurnalele Windows: jurnale dezactivate, lipsă sau indisponibile; probele active au continuat." : "Windows logs: channels were disabled, missing, or unavailable; active probes continued.");
                case "WindowsEventAccessReadable": return Label(language, code, ro ? "Jurnalele Windows: cel puțin un canal permis a fost citit cu drepturile utilizatorului curent." : "Windows logs: at least one permitted channel was read with current-user permissions.");
                case "ProbeError": return TranslationLookup.Get(language, "ProbeError");
                default: return code;
            }
        }

        internal static string Status(AppLanguage language, string status)
        {
            bool ro = language == AppLanguage.Romanian;
            if (status == "Connected") return TranslationLookup.Get(language, "Connected");
            if (status == "Disconnected") return TranslationLookup.Get(language, "Disconnected");
            if (status == "Unavailable" || status == "NoGateway") return TranslationLookup.Get(language, "Unavailable");
            if (status == "OK") return TranslationLookup.Get(language, "OK");
            if (status == "Degraded") return TranslationLookup.Get(language, "Degraded");
            if (status == "Outage") return Label(language, "OutageSuspected", ro ? "Intrerupere suspectata" : "Outage suspected");
            if (status == "OutageSuspected") return TranslationLookup.Get(language, "OutageSuspected");
            if (status == "AllFailed") return Label(language, "AllFailed", ro ? "Toate probele au esuat" : "All probes failed");
            if (status == "Partial") return Label(language, "Partial", ro ? "Raspuns partial" : "Partial response");
            if (status == "Success") return Label(language, "Success", ro ? "Reusit" : "Success");
            if (status == "NotChecked") return Label(language, "NotChecked", ro ? "Neverificat" : "Not checked");
            if (status == "NotNeeded") return Label(language, "NotNeeded", ro ? "Nefolosit" : "Not needed");
            if (status == "TimedOut") return Label(language, "TimedOut", ro ? "A expirat" : "Timed out");
            if (status == "Timeout") return Label(language, "TimedOut", ro ? "A expirat" : "Timed out");
            if (status == "Failed") return Label(language, "Failed", ro ? "Esuat" : "Failed");
            return status;
        }
    }
}
