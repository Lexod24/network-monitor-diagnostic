using System;
using System.Globalization;

namespace NetworkMonitorApp
{
    internal static class NetworkMessages
    {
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
                case "WiFiDisconnected": return ro ? "Wi-Fi deconectat" : "Wi-Fi disconnected";
                case "WeakWiFiSignal": return ro ? "Semnal Wi-Fi slab" : "Weak Wi-Fi signal";
                case "GatewayUnreachable": return ro ? "Gateway fara raspuns" : "Gateway did not respond";
                case "InternetTargetDisagreement": return ro ? "Tinte Internet cu raspunsuri diferite" : "Internet targets disagree";
                case "IPv6TargetDisagreement": return ro ? "Tinte IPv6 cu raspunsuri diferite" : "IPv6 targets disagree";
                case "IPv6OnlyReachable": return ro ? "Acces confirmat prin IPv6" : "IPv6 access confirmed";
                case "CaptivePortalSuspected": return ro ? "Portal captiv sau interceptare HTTPS suspectata" : "Captive portal or HTTPS interception suspected";
                case "ActiveRouteChanged": return ro ? "Ruta de retea a trecut pe alta interfata" : "Windows switched the active route interface";
                case "ICMPUnavailableHTTPSOk": return ro ? "Ping filtrat, HTTPS reusit" : "Ping unavailable, HTTPS succeeded";
                case "InternetOutage": return ro ? "Probe Internet neconcludente" : "Internet probes inconclusive";
                case "InternetOutageSuspected": return ro ? "Intrerupere Internet suspectata" : "Internet interruption suspected";
                case "DNSFailure": return ro ? "Esec DNS" : "DNS failure";
                case "DNSProbeDisagreement": return ro ? "Rezultate DNS diferite intre domenii" : "DNS results differ across domains";
                case "GatewayLatencySpike": return ro ? "Latența gateway-ului a crescut" : "Gateway latency spike";
                case "InternetLatencySpike": return ro ? "Latența Internetului a crescut" : "Internet latency spike";
                case "HTTPSLatencySpike": return ro ? "Latența HTTPS a crescut" : "HTTPS latency spike";
                case "HTTPSProbeDisagreement": return ro ? "Endpointurile HTTPS au rezultate diferite" : "HTTPS endpoints disagree";
                case "WifiAccessPointChanged": return (ro ? "Punctul de acces Wi-Fi s-a schimbat" : "Wi-Fi access point changed") + count;
                case "WindowsWifiConnected": return (ro ? "Jurnal Windows: Wi-Fi conectat" : "Windows log: Wi-Fi connected") + count;
                case "WindowsWifiDisconnected": return (ro ? "Jurnal Windows: Wi-Fi deconectat" : "Windows log: Wi-Fi disconnected") + count;
                case "WindowsWifiConnectFailed": return (ro ? "Jurnal Windows: conectare Wi-Fi eșuată" : "Windows log: Wi-Fi connection failed") + count;
                case "WindowsDnsTimeout": return (ro ? "Jurnal Windows: timeout DNS" : "Windows log: DNS timeout") + count;
                case "WindowsDhcpIssue": return (ro ? "Jurnal Windows: problemă DHCP" : "Windows log: DHCP issue") + count;
                case "WindowsInterfaceDisconnected": return (ro ? "Jurnal Windows: interfață deconectată" : "Windows log: interface disconnected") + count;
                case "WindowsInterfaceConnected": return (ro ? "Jurnal Windows: interfață reconectată" : "Windows log: interface reconnected") + count;
                case "WindowsAdapterReset": return (ro ? "Jurnal Windows: adaptorul se resetează sau a terminat resetarea" : "Windows log: adapter reset started or completed") + count;
                case "WindowsEventAccessNotConsented": return ro ? "Jurnalele Windows: colectarea nu a fost aprobată pentru această sesiune." : "Windows logs: collection was not enabled for this session.";
                case "WindowsEventAccessDenied": return ro ? "Jurnalele Windows: acces refuzat de Windows pentru cel puțin un jurnal; probele active au continuat fără drepturi de administrator." : "Windows logs: Windows denied access to at least one channel; active probes continued without administrator rights.";
                case "WindowsEventAccessUnavailable": return ro ? "Jurnalele Windows: jurnale dezactivate, lipsă sau indisponibile; probele active au continuat." : "Windows logs: channels were disabled, missing, or unavailable; active probes continued.";
                case "WindowsEventAccessReadable": return ro ? "Jurnalele Windows: cel puțin un canal permis a fost citit cu drepturile utilizatorului curent." : "Windows logs: at least one permitted channel was read with current-user permissions.";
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
            if (status == "Outage") return ro ? "Intrerupere suspectata" : "Outage suspected";
            if (status == "OutageSuspected") return TranslationLookup.Get(language, "OutageSuspected");
            if (status == "AllFailed") return ro ? "Toate probele au esuat" : "All probes failed";
            if (status == "Partial") return ro ? "Raspuns partial" : "Partial response";
            if (status == "Success") return ro ? "Reusit" : "Success";
            if (status == "NotChecked") return ro ? "Neverificat" : "Not checked";
            if (status == "NotNeeded") return ro ? "Nefolosit" : "Not needed";
            if (status == "TimedOut") return ro ? "A expirat" : "Timed out";
            if (status == "Timeout") return ro ? "A expirat" : "Timed out";
            if (status == "Failed") return ro ? "Esuat" : "Failed";
            return status;
        }
    }
}
