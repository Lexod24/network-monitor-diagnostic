using System;
using System.Collections.Generic;
using System.Globalization;

namespace NetworkMonitorApp
{
    internal enum AppLanguage { English, Romanian, French, Spanish, Italian, German, Portuguese }

    internal static class Localization
    {
        public static string Get(AppLanguage language, string key)
        {
            if (language == AppLanguage.English || language == AppLanguage.Romanian) return GetEnglishRomanian(language, key);
            string[] translated;
            Dictionary<string, string[]> catalog = Translations;
            if (catalog.TryGetValue(key, out translated))
            {
                int index = (int)language - (int)AppLanguage.French;
                if (index >= 0 && index < translated.Length && !String.IsNullOrWhiteSpace(translated[index])) return translated[index];
            }
            return GetEnglishRomanian(AppLanguage.English, key);
        }

        public static string Pair(AppLanguage language, string english, string romanian)
        {
            if (language == AppLanguage.Romanian) return romanian;
            if (language == AppLanguage.English) return english;
            string[] translated;
            return EnglishTextTranslations.TryGetValue(english, out translated) ? translated[(int)language - (int)AppLanguage.French] : english;
        }

        public static string Text(AppLanguage language, string english)
        {
            if (language == AppLanguage.Romanian) return english;
            if (language == AppLanguage.English) return english;
            string[] translated;
            return EnglishTextTranslations.TryGetValue(english, out translated) ? translated[(int)language - (int)AppLanguage.French] : english;
        }

        private static string GetEnglishRomanian(AppLanguage language, string key)
        {
            bool ro = language == AppLanguage.Romanian;
            switch (key)
            {
                case "AppTitle": return "Network & System Monitor";
                case "ApplicationSettings": return ro ? "Setări aplicație" : "Application settings";
                case "ConnectionAlertsEnabled": return ro ? "Notifică-mă despre întreruperile conexiunii și revenirea ei" : "Notify me about connection interruptions and recovery";
                case "ConnectionAlertsDetails": return ro ? "Folosește probele monitorizării existente. Alertele cer două probe consecutive care suspectează întreruperea; revenirea cere două probe normale consecutive. Nu se trimite trafic suplimentar." : "Uses existing monitor samples. Alerts require two consecutive suspected-outage samples and two consecutive normal samples for recovery; no extra traffic is sent.";
                case "ConnectionAlertOutageTitle": return ro ? "Întrerupere de conexiune suspectată" : "Connection interruption suspected";
                case "ConnectionAlertOutageBody": return ro ? "Două probe consecutive indică o posibilă întrerupere. Deschide fila Rețea pentru detalii." : "Two consecutive samples indicate a possible interruption. Open the Network tab for details.";
                case "ConnectionAlertRecoveredTitle": return ro ? "Conexiunea a revenit" : "Connection recovered";
                case "ConnectionAlertRecoveredBody": return ro ? "Monitorul a confirmat două probe normale consecutive." : "The monitor confirmed two consecutive normal samples.";
                case "Heading": return ro ? "Prezentare conexiune" : "Connection overview";
                case "Language": return ro ? "Limba:" : "Language:";
                case "StartWithWindows": return ro ? "Pornește Network & System Monitor odată cu Windows" : "Start Network & System Monitor with Windows";
                case "CleanTemporaryFilesOnExit": return ro ? "Șterge automat fișierele temporare la închiderea aplicației" : "Automatically clean temporary files when the app closes";
                case "CleanTemporaryFilesOnExitDetails": return ro ? "Se curăță cache-ul browserelor mai vechi de 7 zile. Cache-ul se omite cât timp este deschis un browser." : "Cleans browser cache older than 7 days. Browser cache is skipped while a browser is open.";
                case "English": return "English";
                case "Romanian": return ro ? "Română" : "Romanian";
                case "French": return "French";
                case "Spanish": return "Spanish";
                case "Italian": return "Italian";
                case "German": return "German";
                case "Portuguese": return "Portuguese";
                case "Start": return ro ? "Porneste monitorizarea" : "Start monitoring";
                case "StartingMonitoring": return ro ? "Pornesc monitorizarea..." : "Starting probes...";
                case "Stop": return ro ? "Opreste si analizeaza" : "Stop and analyze";
                case "Restart": return ro ? "Porneste din nou" : "Start again";
                case "Stopped": return ro ? "Oprit - datele raman locale" : "Stopped - data stays local";
                case "Running": return ro ? "Ruleaza - colecteaza probe locale" : "Running - collecting local probes";
                case "Stopping": return ro ? "Oprire si analiza..." : "Stopping and analyzing...";
                case "AIDisconnecting": return ro ? "Deconectez ChatGPT..." : "Disconnecting ChatGPT...";
                case "IcmpNoReply": return ro ? "fără răspuns ICMP " : "ICMP no reply ";
                case "SessionAnalyzed": return ro ? "Sesiune analizată" : "Session analyzed";
                case "ReportPreparing": return ro ? "Pregătesc raportul sesiunii..." : "Preparing the session report...";
                case "InitialMonitoringSummary": return ro ? "Pornește monitorizarea când apare problema. Diagnosticul local nu necesită cont sau cheie AI." : "Start monitoring when the issue happens. Local diagnosis needs no account or AI key.";
                case "ActiveMonitoringSummary": return ro ? "Probează gateway-ul, DNS-ul, HTTPS și țintele IPv4/IPv6. Lasă aplicația pornită cât timp observi problema." : "Checking your gateway, DNS, HTTPS, and IPv4/IPv6 targets. Keep the app running while the issue occurs.";
                case "MonitoringSummary": return ro ? "Monitorizarea rulează. Las-o activă până când apare sau trece problema." : "Monitoring is running. Leave it active until the issue appears or passes.";
                case "SessionStoppedSummary": return ro ? "Sesiune oprită. Deschide diagnosticul pentru dovezi și pașii următori." : "Session stopped. Open Diagnosis for evidence and next steps.";
                case "SessionReportReadySummary": return ro ? "Raport pregătit din {0} măsurători. Vezi constatările și pașii următori." : "Report ready from {0} samples. Review the findings and next steps.";
                case "OpenLogs": return ro ? "Deschide jurnalele" : "Open logs";
                case "CopyReport": return ro ? "Copiază diagnosticul" : "Copy diagnosis";
                case "RouteTraceButton": return ro ? "Testează ruta" : "Trace route";
                case "LoadButton": return ro ? "Latență sub sarcină" : "Latency under load";
                case "LoadTitle": return ro ? "Latență sub sarcină" : "Latency under load";
                case "LoadPreparing": return ro ? "Pregătesc testul; probele obișnuite sunt suspendate..." : "Preparing test; ordinary probes are paused...";
                case "LoadRunning": return ro ? "Testul Cloudflare rulează. Valorile sunt temporare." : "Cloudflare test is running. Values are temporary.";
                case "LoadCancel": return ro ? "Anulează testul" : "Cancel test";
                case "LoadStartButton": return ro ? "Începe testul" : "Start test";
                case "LoadDisclosureTitle": return ro ? "Înainte să începi" : "Before you start";
                case "LoadReady": return ro ? "Nu s-a trimis trafic. Apasă «Începe testul» când ești pregătit." : "No traffic has been sent. Select Start test when you are ready.";
                case "LoadNoData": return ro ? "Rezultatele vor apărea aici după începerea testului." : "Results will appear here after the test starts.";
                case "LoadConnecting": return ro ? "Conectez testul Cloudflare..." : "Preparing the Cloudflare test...";
                case "LoadStartFailed": return ro ? "Testul nu a pornit. Verifică WebView2 și încearcă din nou." : "The test did not start. Check WebView2 and try again.";
                case "LoadClose": return ro ? "Închide" : "Close";
                case "LoadRuntimeUnavailable": return ro ? "Testul nu a putut porni deoarece WebView2 nu este disponibil." : "The test could not start because WebView2 is unavailable.";
                case "LoadProbeBusy": return ro ? "O probă de monitorizare încă rulează; testul de sarcină nu a pornit. Încearcă din nou." : "A monitoring probe is still running; the load test did not start. Try again.";
                case "LoadHeading": return ro ? "Latență fără sarcină și sub trafic" : "Latency unloaded and under traffic";
                case "LoadSubtitle": return ro ? "Test Cloudflare opțional · rezultatele nu sunt păstrate de aplicație" : "Optional Cloudflare test · results are not retained by the app";
                case "LoadBaseline": return ro ? "Latență fără sarcină" : "Unloaded latency";
                case "LoadDownload": return ro ? "Latență sub descărcare" : "Latency under download";
                case "LoadUpload": return ro ? "Latență sub încărcare" : "Latency under upload";
                case "LoadDownloadRate": return ro ? "Viteză descărcare" : "Download rate";
                case "LoadUploadRate": return ro ? "Viteză încărcare" : "Upload rate";
                case "LoadStarting": return ro ? "Pregătesc testul..." : "Preparing test...";
                case "LoadLatencyPhase": return ro ? "Măsor latența fără sarcină..." : "Measuring unloaded latency...";
                case "LoadDownloadPhase": return ro ? "Măsor latența și debitul la descărcare..." : "Measuring download latency and throughput...";
                case "LoadUploadPhase": return ro ? "Măsor latența și debitul la încărcare..." : "Measuring upload latency and throughput...";
                case "LoadFinished": return ro ? "Test terminat. Valorile sunt temporare și nu au fost salvate." : "Test finished. Values are temporary and were not saved.";
                case "LoadFailed": return ro ? "Testul Cloudflare a eșuat sau a fost întrerupt. Rezultatele parțiale sunt afișate unde sunt disponibile." : "The Cloudflare test failed or was interrupted. Partial results are shown where available.";
                case "LoadCancelled": return ro ? "Test anulat; cererea în curs a fost oprită." : "Test cancelled; the active request was stopped.";
                case "LoadTimeout": return ro ? "Test oprit după atingerea limitei de 60 de secunde." : "Test stopped after reaching the 60-second limit.";
                case "LoadOutcomeCompleted": return ro ? "terminat" : "completed";
                case "LoadOutcomeFailed": return ro ? "eșuat" : "failed";
                case "LoadOutcomeCancelled": return ro ? "anulat" : "cancelled";
                case "LoadOutcomeTimeout": return ro ? "limită de timp" : "timed out";
                case "LoadOutcomeRunning": return ro ? "în curs" : "in progress";
                case "LoadOutcomeNotStarted": return ro ? "nepornit" : "not started";
                case "LoadOutcomeUnavailable": return ro ? "indisponibil" : "unavailable";
                case "LoadTimelineHeading": return ro ? "TEST DE LATENȚĂ SUB SARCINĂ — interval exclus din probele obișnuite" : "LATENCY-UNDER-LOAD TEST — interval excluded from ordinary probes";
                case "LoadTimelineStarted": return ro ? "a început testul Cloudflare; probele obișnuite au fost suspendate" : "Cloudflare test started; ordinary probes were paused";
                case "LoadTimelineEnded": return ro ? "s-a încheiat testul Cloudflare; probele obișnuite au fost reluate" : "Cloudflare test ended; ordinary probes resumed";
                case "LoadTimelineOutcome": return ro ? "Rezultat" : "Outcome";
                case "LoadTimelineExcluded": return ro ? "Latența și pierderile obișnuite nu au fost măsurate în acest interval; valorile testului sunt afișate separat și nu intră în diagnosticul obișnuit sau analiza AI." : "Ordinary latency and loss were not measured during this interval; load-test values are shown separately and are excluded from ordinary diagnosis and AI analysis.";
                case "RouteTraceConfirmTitle": return ro ? "Test de ruta" : "Route trace";
                case "RouteTraceConfirmPrompt": return ro ? "Testul trimite probe ICMP cu volum redus catre o tinta IPv4 sau IPv6, in functie de ruta disponibila. Routerele intermediare pot aparea ca adrese IP. Rezultatul este afisat doar pe acest calculator; nu este salvat sau trimis. Unele routere nu raspund. Continui?" : "This sends a small number of ICMP TTL probes to an IPv4 or IPv6 target, based on the available route. Intermediate routers may appear as IP addresses. Results are shown only on this PC and are not saved or sent. Some routers do not reply. Continue?";
                case "RouteTraceRunning": return ro ? "Se testeaza ruta..." : "Tracing route...";
                case "RouteTraceDialogTitle": return ro ? "Traseul conexiunii" : "Route trace";
                case "RouteTraceSubtitle": return ro ? "Catre {0} · maximum 8 salturi" : "To {0} · up to 8 hops";
                case "RouteTracePrivacyNote": return ro ? "Rezultatul ramane pe acest calculator. Routerele pot ignora probele; un timeout izolat nu dovedeste o defectiune." : "Results stay on this PC. Routers may ignore probes; a single timeout does not prove a connection fault.";
                case "RouteTraceSummaryReached": return ro ? "Tinta a raspuns la ultimul salt." : "The target responded at the final hop.";
                case "RouteTraceSummaryPartial": return ro ? "Ruta a fost observata, dar tinta nu a fost atinsa in limita de 8 salturi. Unele routere pot sa nu raspunda." : "A route was observed, but the target was not reached within 8 hops. Some routers may not respond.";
                case "RouteTraceSummaryNoReplies": return ro ? "Niciun salt nu a raspuns. Acest rezultat singur nu confirma o intrerupere." : "No hops responded. This result alone does not confirm an outage.";
                case "RouteTraceSummaryUnavailable": return ro ? "Windows nu a returnat randuri de traseu interpretabile." : "Windows returned no readable hop details.";
                case "RouteTraceHopCount": return ro ? "SALTURI OBSERVATE" : "HOPS OBSERVED";
                case "RouteTraceColumnHop": return ro ? "Salt" : "Hop";
                case "RouteTraceColumnProbe1": return ro ? "Proba 1" : "Probe 1";
                case "RouteTraceColumnProbe2": return ro ? "Proba 2" : "Probe 2";
                case "RouteTraceColumnProbe3": return ro ? "Proba 3" : "Probe 3";
                case "RouteTraceColumnAddress": return ro ? "Router / adresa" : "Router / address";
                case "RouteTraceColumnResponse": return ro ? "Raspuns" : "Response";
                case "RouteTraceResponded": return ro ? "A raspuns" : "Responded";
                case "RouteTraceNoReply": return ro ? "Fara raspuns" : "No reply";
                case "RouteTraceClose": return ro ? "Inchide" : "Close";
                case "RouteTraceRawDetails": return ro ? "Detaliu raportat de Windows:" : "Windows detail:";
                case "RouteTraceLocalFooter": return ro ? "Traseul nu este salvat. Apasa Esc pentru a inchide." : "The trace is not saved. Press Esc to close.";
                case "ContinueChatGPT": return ro ? "Continuă cu ChatGPT" : "Continue with ChatGPT";
                case "AISettings": return ro ? "Setări AI" : "AI options";
                case "LatencyChartTitle": return ro ? "Latență (ms) - ultimele 60 de esantioane" : "Latency (ms) - latest 60 samples";
                case "LatencyChartGateway": return ro ? "Router" : "Gateway";
                case "LatencyChartInternet": return ro ? "Internet" : "Internet";
                case "LatencyChartEmpty": return ro ? "Porneste monitorizarea pentru a vedea istoricul latenței" : "Start monitoring to draw the latency history";
                case "DisconnectChatGPT": return ro ? "Deconectează ChatGPT" : "Disconnect ChatGPT";
                case "AIConnected": return ro ? "AI ChatGPT conectat" : "ChatGPT AI connected";
                case "AINotConnected": return ro ? "AI neconfigurat - analiza locala disponibila" : "AI not configured - local analysis available";
                case "AIProviderReady": return ro ? "Furnizor AI configurat" : "AI provider configured";
                case "AISigningIn": return ro ? "Autentificare ChatGPT in browser..." : "Signing in to ChatGPT in browser...";
                case "AIAnalyzing": return ro ? "AI analizeaza sumarul masuratorilor..." : "AI is analyzing the measurement summary...";
                case "AIUnavailable": return ro ? "AI indisponibil; afisez analiza locala." : "AI unavailable; showing local analysis.";
                case "NoSamples": return ro ? "Nu exista masuratori suficiente pentru diagnostic." : "There are not enough measurements for a diagnosis.";
                case "InitialDiagnosis": return ro ? "Apasa Porneste monitorizarea. Compara mai multe tinte si ruleaza cat apare problema. Comparatia de trafic este pasiva; aplicatia nu genereaza trafic." : "Press Start monitoring. Multiple targets are compared; keep it running while the issue occurs. Traffic comparison is passive; the app does not generate traffic.";
                case "Footer": return ro ? "Tinte independente la 5 sec | DNS la 60 sec | Fara IP-uri/SSID salvate | Fara administrator" : "Independent targets every 5 sec | DNS every 60 sec | No IPs/SSID saved | No admin needed";
                case "MetricWifi": return ro ? "Wi-Fi" : "Wi-Fi";
                case "MetricSignal": return ro ? "Semnal" : "Signal";
                case "MetricGateway": return ro ? "Router" : "Gateway";
                case "MetricInternet": return ro ? "Internet" : "Internet";
                case "MetricDns": return ro ? "DNS" : "DNS";
                case "MetricDownload": return ro ? "Descarcare" : "Download";
                case "MetricUpload": return ro ? "Incarcare" : "Upload";
                case "NoValue": return ro ? "—" : "n/a";
                case "Connected": return ro ? "Conectat" : "Connected";
                case "Disconnected": return ro ? "Deconectat" : "Disconnected";
                case "Unavailable": return ro ? "Indisponibil" : "Unavailable";
                case "Degraded": return ro ? "Degradat" : "Degraded";
                case "OK": return ro ? "OK" : "OK";
                case "OutageSuspected": return ro ? "Intrerupere suspectata" : "Outage suspected";
                case "Events": return ro ? "Evenimente" : "Events";
                case "CollectWindowsEventsPrompt": return ro ? "Opțional: permiți citirea, numai pe durata acestei sesiuni, a unor categorii de evenimente Wi-Fi, adaptor, DHCP și DNS din jurnalele Windows? Se salvează doar categoria, ora și codul evenimentului, nu textul mesajelor. Accesul refuzat nu oprește monitorizarea și nu este necesar administrator." : "Optional: allow reading Wi-Fi, adapter, DHCP, and DNS event categories from Windows logs for this session only? Only category, time, and event code are retained, never message text. Denied access does not stop monitoring and administrator rights are not required.";
                case "State": return ro ? "Stare" : "State";
                case "Time": return ro ? "Ora locala" : "Local time";
                case "GridWiFi": return "Wi-Fi";
                case "GridSignal": return ro ? "Semnal" : "Signal";
                case "GridGateway": return ro ? "Router" : "Gateway";
                case "GridInternet": return "Internet";
                case "GridTargets": return ro ? "Tinte externe" : "External targets";
                case "GridDNS": return "DNS";
                case "DiagnosisGroup": return ro ? "Diagnostic - constatari, dovezi si limite" : "Diagnosis - findings, evidence, and limits";
                case "ReportTitle": return ro ? "DIAGNOSTIC LOCAL - Reguli transparente" : "LOCAL DIAGNOSIS - Transparent rules";
                case "ReportTitleAI": return ro ? "DIAGNOSTIC CU EXPLICATIE AI - Dovezile sunt masurate local" : "AI-EXPLAINED DIAGNOSIS - Evidence measured locally";
                case "Interval": return ro ? "Interval" : "Time span";
                case "SampleCount": return ro ? "Esantioane" : "Samples";
                case "NominalFrequency": return ro ? "frecventa nominala: 5 secunde" : "nominal interval: 5 seconds";
                case "Averages": return ro ? "Medii masurate" : "Measured averages";
                case "Findings": return ro ? "CONSTATARE SI INTERPRETARE" : "FINDINGS AND INTERPRETATION";
                case "NextSteps": return ro ? "CE POTI FACE ACUM" : "WHAT TO DO NEXT";
                case "NoAnomalies": return ro ? "Nu s-au detectat intreruperi sau anomalii peste pragurile definite in perioada masurata. Asta nu exclude probleme din afara intervalului inregistrat." : "No interruptions or anomalies above the defined thresholds were detected during this session. This does not rule out problems outside the recorded period.";
                case "Limitations": return ro ? "Limite: ping-ul poate fi filtrat. Wi-Fi-ul poate lipsi daca Windows nu expune informatia. O singura destinatie nereusita nu confirma o cadere generala; comparatia mai multor endpointuri reduce, dar nu elimina, ambiguitatea. Jurnalul nu poate dovedi singur defecte hardware sau vina furnizorului." : "Limits: ping may be filtered. Wi-Fi details may be unavailable if Windows does not expose them. One failed destination does not prove a general outage; comparing multiple endpoints reduces, but does not remove, ambiguity. The log alone cannot prove hardware failure or ISP fault.";
                case "AIDataNotice": return ro ? "AI este optional. Sumarul poate include canalul/banda/radio/ratele linkului Wi-Fi si numarul pe categorii de evenimente Windows. Nu include CSV-ul brut, mesajele Windows, SSID/BSSID sau IP-uri. Analiza locala functioneaza fara AI." : "AI is optional. The summary may include Wi-Fi channel/band/radio/link rates and counts by Windows event category. It excludes raw CSV, Windows event text, SSID/BSSID, and IP addresses. Local analysis works without AI.";
                case "WindowsEventAccessNotConsented": return ro ? "Jurnalele Windows: colectarea nu a fost aprobată pentru această sesiune." : "Windows logs: collection was not enabled for this session.";
                case "WindowsEventAccessDenied": return ro ? "Jurnalele Windows: acces refuzat de Windows pentru cel puțin un jurnal; probele active au continuat fără drepturi de administrator." : "Windows logs: Windows denied access to at least one channel; active probes continued without administrator rights.";
                case "WindowsEventAccessUnavailable": return ro ? "Jurnalele Windows: jurnale dezactivate, lipsă sau indisponibile; probele active au continuat." : "Windows logs: channels were disabled, missing, or unavailable; active probes continued.";
                case "WindowsEventAccessReadable": return ro ? "Jurnalele Windows: cel puțin un canal permis a fost citit cu drepturile utilizatorului curent." : "Windows logs: at least one permitted channel was read with current-user permissions.";
                case "AIConsentTitle": return ro ? "Continuă cu ChatGPT" : "Continue with ChatGPT";
                case "AIConnectSuccess": return ro ? "Contul ChatGPT a fost conectat. Aplicația îl va folosi pentru explicațiile AI după sesiunile de monitorizare." : "ChatGPT is connected. The app will use this account for AI explanations after each monitoring session.";
                case "AIConnectFailure": return ro ? "Autentificarea ChatGPT nu a reușit. Verifică fereastra browserului și conexiunea, apoi încearcă din nou. Diagnosticul local rămâne disponibil." : "ChatGPT sign-in could not be completed. Check the browser window and your connection, then try again. Local diagnosis is still available.";
                case "AIDisconnectSuccess": return ro ? "Sesiunea ChatGPT a fost deconectată local." : "The ChatGPT session was disconnected locally.";
                case "AIProviderSaveError": return ro ? "Setările furnizorului AI nu au putut fi salvate. Verifică modelul și cheia API, apoi încearcă din nou." : "AI provider settings could not be saved. Check the model and API key, then try again.";
                case "AIExplanationError": return ro ? "Explicația AI nu a putut fi obținută. Verifică furnizorul, modelul, cheia API și conexiunea. Diagnosticul local rămâne disponibil." : "The AI explanation could not be obtained. Check the provider, model, API key, and connection. Local diagnosis remains available.";
                case "RouteTraceError": return ro ? "Testul rutei nu a putut fi finalizat. Verifică dacă Windows și software-ul de securitate permit această probă." : "The route trace could not be completed. Check whether Windows and security software allow this probe.";
                case "OpenLogsError": return ro ? "Folderul cu jurnale nu a putut fi deschis." : "The log folder could not be opened.";
                case "HeaderSubtitle": return ro ? "Sănătatea rețelei în timp real" : "Live network health";
                case "ViewTitle": return ro ? "MONITORIZARE" : "MONITORING";
                case "SpeedTab": return ro ? "Test de viteză" : "Speed test";
                case "SystemTab": return ro ? "Sistem" : "System";
                case "MemoryTab": return ro ? "Memorie RAM" : "Memory";
                case "CleanupTab": return ro ? "Curățare" : "Cleanup";
                case "SystemHealthTitle": return ro ? "Sănătatea sistemului" : "System health";
                case "SystemHealthSubtitle": return ro ? "Utilizare CPU/GPU, spațiu de stocare și configurația calculatorului" : "CPU and GPU usage, storage space, and computer configuration";
                case "PerformanceWidgetOpen": return ro ? "Deschide widgetul de utilizare" : "Open usage widget";
                case "PerformanceWidgetTitle": return ro ? "Utilizare în timp real" : "Live usage";
                case "PerformanceWidgetPin": return ro ? "Fixează deasupra ferestrelor" : "Keep on top";
                case "PerformanceWidgetPinned": return ro ? "Widgetul rămâne deasupra ferestrelor" : "Widget stays on top";
                case "WidgetGameBoosterActive": return ro ? "Amplificator jocuri activ" : "Game Booster active";
                case "WidgetGameBoosterInactive": return ro ? "Amplificator jocuri inactiv" : "Game Booster inactive";
                case "HistoryOpen": return ro ? "Istoric conexiune" : "Connection history";
                case "HistoryTitle": return ro ? "Istoricul conexiunii" : "Connection history";
                case "HistorySubtitle": return ro ? "Episoade reconstruite din măsurătorile locale salvate de monitor." : "Episodes reconstructed from the monitor’s saved local measurements.";
                case "HistoryBack": return ro ? "Înapoi la Rețea" : "Back to Network";
                case "HistoryRefresh": return ro ? "Reîncarcă" : "Refresh";
                case "HistoryLoading": return ro ? "Se citesc jurnalele locale…" : "Reading local logs…";
                case "HistorySummary": return ro ? "{0} episoade · {1} măsurători citite" : "{0} episodes · {1} samples read";
                case "HistorySkippedFiles": return ro ? "Nu s-au putut citi {0} fișiere jurnal. Celelalte date rămân disponibile." : "Could not read {0} log files. Other records remain available.";
                case "HistoryFolderUnavailable": return ro ? "Folderul jurnalelor locale nu este disponibil sau accesul a fost refuzat." : "The local log folder is unavailable or access was denied.";
                case "HistoryEmpty": return ro ? "Nu există măsurători salvate. Pornește monitorizarea în Rețea pentru a începe înregistrarea." : "No saved measurements yet. Start monitoring in Network to begin recording.";
                case "HistoryCoverage": return ro ? "Se înregistrează numai cât timp monitorizarea este pornită. Istoricul se păstrează local și este limitat de rotația jurnalelor existente." : "Records are created only while monitoring is running. History stays local and follows the existing log rotation limit.";
                case "HistoryAll": return ro ? "Tot istoricul păstrat" : "All retained history";
                case "History24Hours": return ro ? "Ultimele 24 de ore" : "Last 24 hours";
                case "History7Days": return ro ? "Ultimele 7 zile" : "Last 7 days";
                case "History30Days": return ro ? "Ultimele 30 de zile" : "Last 30 days";
                case "HistoryDetails": return ro ? "Detaliile episodului selectat" : "Selected episode details";
                case "HistoryStart": return ro ? "Început observat" : "First observed";
                case "HistoryDuration": return ro ? "Durată estimată" : "Estimated duration";
                case "HistoryType": return ro ? "Categorie" : "Category";
                case "HistoryStatus": return ro ? "Stare" : "Status";
                case "HistorySamples": return ro ? "Probe" : "Samples";
                case "HistoryOutage": return ro ? "Întrerupere suspectată" : "Suspected interruption";
                case "HistoryDegraded": return ro ? "Conexiune degradată" : "Degraded connection";
                case "HistoryPartial": return ro ? "Probe cu rezultate diferite" : "Probe results disagree";
                case "HistoryRecovered": return ro ? "Revenire observată" : "Recovery observed";
                case "HistoryUnconfirmed": return ro ? "Fără revenire observată" : "No recovery observed";
                case "HistoryGap": return ro ? "Pauză în măsurători" : "Measurement gap";
                case "HistorySelect": return ro ? "Selectează un episod pentru a vedea măsurătorile și evenimentele asociate." : "Select an episode to see its measurements and related events.";
                case "HistoryNoSelection": return ro ? "Nu există episoade în intervalul selectat." : "There are no episodes in the selected period.";
                case "HistoryObservedAt": return ro ? "Prima probă afectată: {0}" : "First affected sample: {0}";
                case "HistoryGateway": return ro ? "Latență maximă gateway: {0} ms" : "Highest gateway latency: {0} ms";
                case "HistoryInternet": return ro ? "Latență maximă Internet: {0} ms" : "Highest Internet latency: {0} ms";
                case "HistoryDns": return ro ? "Ultima stare DNS înregistrată: {0}" : "Last recorded DNS status: {0}";
                case "HistoryWifi": return ro ? "Stare Wi-Fi: {0}" : "Wi-Fi state: {0}";
                case "HistoryEvents": return ro ? "Indicii înregistrate: {0}" : "Recorded clues: {0}";
                case "HistoryGapNote": return ro ? "A existat o pauză de peste 30 de secunde între probe. Durata nu include acea pauză, iar revenirea nu este confirmată." : "A gap longer than 30 seconds occurred between samples. The duration excludes that gap, and recovery is unconfirmed.";
                case "HistoryRecoveredNote": return ro ? "Monitorul a observat ulterior o probă normală. Aceasta este o observație, nu dovada cauzei problemei." : "The monitor later observed a normal sample. This is an observation, not proof of the cause.";
                case "HistoryUnconfirmedNote": return ro ? "Nu există o probă normală ulterioară în jurnalele păstrate; problema poate să fi continuat sau monitorizarea să se fi oprit." : "No later normal sample appears in retained logs; the issue may have continued or monitoring may have stopped.";
                case "HistoryMinutes": return ro ? "~{0} min" : "~{0} min";
                case "HistorySeconds": return ro ? "~{0} sec" : "~{0} sec";
                case "SystemProcessor": return ro ? "PROCESOR" : "PROCESSOR";
                case "SystemGraphics": return ro ? "PLACĂ VIDEO" : "GRAPHICS";
                case "SystemStorage": return ro ? "Stocare" : "Storage";
                case "SystemConfiguration": return ro ? "Configurația calculatorului" : "Computer configuration";
                case "SystemUpdated": return ro ? "Actualizat automat la {0}" : "Automatically updated at {0}";
                case "SpeedHeading": return ro ? "Test de viteză" : "Speed test";
                case "SpeedSubtitle": return ro ? "Deschide și rulează testul furnizorului în aplicație." : "Open and run the provider's test inside the app.";
                case "SpeedProvider": return ro ? "Alege furnizorul" : "Choose a provider";
                case "SpeedLoad": return ro ? "Încarcă testul" : "Load test";
                case "SpeedBack": return ro ? "Înapoi" : "Back";
                case "SpeedReload": return ro ? "Reîncarcă" : "Reload";
                case "SpeedBrowser": return ro ? "Deschide în browser" : "Open in browser";
                case "SpeedPrivacy": return ro ? "Confidențialitate" : "Privacy";
                case "SpeedEmpty": return ro ? "Alege furnizorul și citește informarea înainte să încarci pagina. Testul nu pornește automat." : "Choose a provider and review the notice before loading its page. The test does not start automatically.";
                case "SpeedDisclosure": return ro ? "Furnizor: {0}. Testul poate transfera mult trafic și afecta temporar monitorizarea, pingul și alte aplicații; volumul îl decide furnizorul. Site-ul poate procesa IP-ul public, informații despre browser/conexiune și datele testului. Aplicația nu citește și nu salvează rezultatele și nu le trimite către AI. Profilul WebView2 este temporar și se șterge la închiderea aplicației." : "Provider: {0}. A test can transfer substantial data and temporarily affect monitoring, ping, and other apps; the provider controls the volume. The site may process your public IP, browser/connection details, and test data. The app does not read or save results or send them to AI. The WebView2 profile is temporary and removed when the app closes.";
                case "SpeedDisclosureVodafone": return ro ? "Furnizor: {0}. Adresa publică poate fi indisponibilă sau se poate schimba. Testul poate transfera mult trafic și afecta temporar monitorizarea, pingul și alte aplicații; volumul îl decide furnizorul. Site-ul poate procesa IP-ul public, informații despre browser/conexiune și datele testului. Aplicația nu citește și nu salvează rezultatele și nu le trimite către AI. Profilul WebView2 este temporar și se șterge la închiderea aplicației." : "Provider: {0}. Its public web address may be unavailable or change. A test can transfer substantial data and temporarily affect monitoring, ping, and other apps; the provider controls the volume. The site may process your public IP, browser/connection details, and test data. The app does not read or save results or send them to AI. The WebView2 profile is temporary and removed when the app closes.";
                case "SpeedCheckingRuntime": return ro ? "Verific disponibilitatea WebView2..." : "Checking WebView2 availability...";
                case "SpeedRuntimeUnavailable": return ro ? "WebView2 nu este disponibil sau nu a putut porni ({0}). Poți deschide testul în browser." : "WebView2 is unavailable or could not start ({0}). You can open the test in your browser.";
                case "SpeedRuntimeUnavailableShort": return ro ? "WebView2 nu a putut inițializa pagina. Folosește browserul." : "WebView2 could not initialize the page. Use your browser.";
                case "SpeedFallbackReady": return ro ? "Pagina nu poate fi afișată aici. Deschiderea în browser este disponibilă la cerere." : "The page cannot be shown here. Browser fallback is available on request.";
                case "SpeedLoading": return ro ? "Se încarcă pagina furnizorului..." : "Loading provider page...";
                case "SpeedProviderSelected": return ro ? "Furnizor selectat. Apasă „Încarcă testul” pentru a-l afișa; deschiderea în browser folosește furnizorul selectat." : "Provider selected. Click Load test to display it; browser fallback uses the selected provider.";
                case "SpeedPageLoaded": return ro ? "Pagina s-a încărcat. Dacă testul nu funcționează aici, folosește „Deschide în browser”. Aplicația nu citește rezultatele." : "Page loaded. If the test does not work here, use Open in browser. The app does not read results.";
                case "SpeedPageFailed": return ro ? "Pagina a raportat o eroare sau un răspuns HTTP nereușit. Încearcă browserul." : "The page reported an error or unsuccessful HTTP response. Try your browser.";
                case "SpeedExternalNavigationBlocked": return ro ? "Navigarea către alt site este oprită în aplicație. Folosește browserul dacă dorești să continui." : "Navigation to another site is blocked inside the app. Use your browser if you want to continue.";
                case "SpeedPopupBlocked": return ro ? "Pagina a cerut o fereastră nouă. Pentru compatibilitate, continuă în browser." : "The page requested a new window. Continue in your browser for compatibility.";
                case "SpeedOpenedBrowser": return ro ? "Testul a fost deschis în browserul implicit." : "The test was opened in your default browser.";
                case "SpeedBrowserError": return ro ? "Browserul nu a putut fi deschis: {0}" : "Could not open the browser: {0}";
                case "MonitorOverview": return ro ? "Prezentare" : "Overview";
                case "MonitorDiagnosis": return ro ? "Diagnostic" : "Diagnosis";
                case "NetworkTab": return ro ? "Rețea" : "Network";
                case "LatencyTab": return ro ? "Latență" : "Latency";
                case "GameBoosterTab": return ro ? "Amplificator jocuri" : "Game Booster";
                case "SettingsTab": return ro ? "Setări" : "Settings";
                case "SettingsHeading": return ro ? "Setări" : "Settings";
                case "SettingsSubtitle": return ro ? "Preferințele aplicației și ale furnizorului AI." : "Application and AI provider preferences.";
                case "SettingsActionsTitle": return ro ? "Preferințe aplicație" : "Application preferences";
                case "NetworkViewTitle": return ro ? "Diagnostic și instrumente de rețea" : "Network diagnostics and tools";
                case "Monitoring": return ro ? "Monitorizare" : "Monitoring";
                case "StoppedShort": return ro ? "Oprită" : "Stopped";
                case "ConnectionStatus": return ro ? "STAREA CONEXIUNII" : "CONNECTION STATUS";
                case "MetricHeading": return ro ? "VERIFICĂRI DE REȚEA" : "NETWORK CHECKS";
                case "MetricProbeNote": return ro ? "Probe IPv4/IPv6 și HTTPS independente" : "Independent IPv4/IPv6 and HTTPS probes";
                case "MetricLatency": return ro ? "Latență mediană" : "Median latency";
                case "MetricTargetsShort": return ro ? "ținte" : "targets";
                case "ActivityTitle": return ro ? "ACTIVITATE RECENTĂ" : "RECENT ACTIVITY";
                case "Median": return ro ? "mediană" : "median";
                case "NoSuccessfulSamples": return ro ? "fără măsurători reușite" : "no successful samples";
                case "Minimum": return ro ? "minim" : "min";
                case "Maximum": return ro ? "maxim" : "max";
                case "Jitter": return ro ? "variație" : "jitter";
                case "P95": return "p95";
                case "ReportSavedLocally": return ro ? "Raport salvat local: " : "Report saved locally: ";
                case "WindowsTraceUnavailable": return ro ? "Utilitarul tracert.exe din Windows nu este disponibil." : "Windows tracert.exe is not available.";
                case "WindowsTraceTimeout": return ro ? "Testul rutei a depășit limita de siguranță de 12 secunde și a fost oprit. Unele routere nu răspund la aceste probe." : "The route trace exceeded its 12-second safety limit and was stopped. Some routers do not answer traceroute probes.";
                case "WindowsTraceEmpty": return ro ? "Windows nu a returnat rezultate pentru testul rutei." : "No route trace output was returned.";
                case "UpdateAvailableTitle": return ro ? "Actualizare disponibilă" : "Update available";
                case "UpdateOfferVersion": return ro ? "Versiunea {0}" : "Version {0}";
                case "UpdateInstall": return ro ? "Actualizează acum" : "Update now";
                case "UpdateLater": return ro ? "Mai târziu" : "Later";
                case "UpdateAvailablePrompt": return ro ? "Aplicația va descărca și verifica actualizarea, apoi va reporni pentru a o instala." : "The app will download and verify the update, then restart to install it.";
                case "UpdateProgressTitle": return ro ? "Actualizare la versiunea {0}" : "Updating to version {0}";
                case "UpdateDownloading": return ro ? "Se descarcă pachetul…" : "Downloading the package…";
                case "UpdateVerifying": return ro ? "Se verifică pachetul descărcat…" : "Verifying the downloaded package…";
                case "UpdateRestarting": return ro ? "Actualizare verificată. Aplicația se repornește pentru instalare…" : "Update verified. Restarting to install…";
                case "UpdateFailureTitle": return ro ? "Actualizare nereușită" : "Update failed";
                case "UpdateFailed": return ro ? "Actualizarea nu a putut fi instalată. Versiunea curentă a rămas disponibilă. Detalii: {0}" : "The update could not be installed. The current version is still available. Details: {0}";
                case "UpdateUnavailable": return ro ? "Verificarea actualizărilor nu este disponibilă acum. Poți folosi în continuare versiunea instalată." : "Update checking is unavailable right now. You can continue using the installed version.";
                case "UpdateDuringMonitoring": return ro ? "Este disponibilă o actualizare. Monitorizarea nu va fi întreruptă; după ce oprești sesiunea, îți voi oferi instalarea." : "An update is available. Monitoring will not be interrupted; when you stop the session, you will be offered the install.";
                case "AIConsentPrompt": return ro ? "Pentru explicatia AI, aplicatia trimite la ChatGPT, dupa autentificarea si acordul tau, un sumar agregat ce poate include canalul/banda/radio/ratele linkului Wi-Fi si numarul pe categorii de evenimente Windows. CSV-ul brut, mesajele Windows, SSID/BSSID si IP-urile nu sunt trimise. Cererea foloseste limitele planului contului tau. Continui?" : "After sign-in and your consent, the app sends ChatGPT an aggregated summary that may include Wi-Fi channel/band/radio/link rates and counts by Windows event category. It does not send raw CSV, Windows event text, SSID/BSSID, or IP addresses. The request uses your ChatGPT account's plan limits. Continue?";
                case "AIConnectedStatus": return ro ? "ChatGPT conectat" : "ChatGPT connected";
                case "AINotConnectedStatus": return ro ? "ChatGPT neconectat - raport local disponibil" : "ChatGPT not connected - local report available";
                case "AIAnalyzingStatus": return ro ? "AI analizeaza sumarul masuratorilor..." : "AI is analyzing the measurement summary...";
                case "AIFailedPrefix": return ro ? "Explicația AI nu a putut fi obținută. Diagnosticul local rămâne disponibil." : "AI explanation unavailable; the local diagnosis is still available.";
                case "AIExplanationHeader": return ro ? "EXPLICATIE AI - interpretare suplimentara" : "AI EXPLANATION - supplementary interpretation";
                case "AIExplanationLanguageNote": return ro ? "(generată în {0})" : "(generated in {0})";
                case "AIRevocationNote": return ro ? "Deconectat local. Revocarea la distanta nu a putut fi confirmata; poti revoca accesul in setarile ChatGPT." : "Signed out locally. Remote revocation could not be confirmed; you can revoke access in ChatGPT settings.";
                case "ProbeError": return ro ? "Monitorul a intampinat o eroare la colectarea acestei probe." : "The monitor encountered an error while collecting this sample.";
                default: return key;
            }
        }

        public static string Event(AppLanguage language, string code)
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
                case "ProbeError": return Localization.Get(language, "ProbeError");
                default: return code;
            }
        }

        public static string Status(AppLanguage language, string status)
        {
            bool ro = language == AppLanguage.Romanian;
            if (status == "Connected") return Get(language, "Connected");
            if (status == "Disconnected") return Get(language, "Disconnected");
            if (status == "Unavailable" || status == "NoGateway") return Get(language, "Unavailable");
            if (status == "OK") return Get(language, "OK");
            if (status == "Degraded") return Get(language, "Degraded");
            if (status == "Outage") return ro ? "Intrerupere suspectata" : "Outage suspected";
            if (status == "OutageSuspected") return Get(language, "OutageSuspected");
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

        public static string Format(AppLanguage language, string key, params object[] args)
        {
            return String.Format(CultureFor(language), Get(language, key), args);
        }

        public static CultureInfo CultureFor(AppLanguage language)
        {
            string culture = language == AppLanguage.Romanian ? "ro-RO" : language == AppLanguage.French ? "fr-FR" : language == AppLanguage.Spanish ? "es-ES" : language == AppLanguage.Italian ? "it-IT" : language == AppLanguage.German ? "de-DE" : language == AppLanguage.Portuguese ? "pt-PT" : "en-US";
            return CultureInfo.GetCultureInfo(culture);
        }

        private static Dictionary<string, string[]> Translations
        {
            get
            {
                return new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    { "ApplicationSettings", new[] { "Paramètres de l’application", "Ajustes de la aplicación", "Impostazioni applicazione", "App-Einstellungen", "Definições da aplicação" } },
                    { "ConnectionAlertsEnabled", new[] { "M’avertir des interruptions de connexion et du rétablissement", "Avisarme de las interrupciones de conexión y de la recuperación", "Avvisami delle interruzioni della connessione e del ripristino", "Bei Verbindungsunterbrechungen und Wiederherstellung benachrichtigen", "Notificar-me sobre interrupções e recuperação da ligação" } },
                    { "ConnectionAlertsDetails", new[] { "Utilise les mesures existantes. Une alerte nécessite deux mesures consécutives signalant une interruption possible ; le rétablissement nécessite deux mesures normales consécutives. Aucun trafic supplémentaire n’est généré.", "Usa las mediciones existentes. La alerta requiere dos mediciones consecutivas que indiquen una posible interrupción; la recuperación requiere dos mediciones normales consecutivas. No genera tráfico adicional.", "Usa le misurazioni esistenti. L’avviso richiede due misurazioni consecutive che indichino una possibile interruzione; il ripristino richiede due misurazioni normali consecutive. Non genera traffico aggiuntivo.", "Verwendet vorhandene Messwerte. Für einen Hinweis sind zwei aufeinanderfolgende Messwerte mit vermuteter Unterbrechung nötig; für die Wiederherstellung zwei normale Messwerte. Es entsteht kein zusätzlicher Datenverkehr.", "Usa as medições existentes. O alerta exige duas medições consecutivas que indiquem uma possível interrupção; a recuperação exige duas medições normais consecutivas. Não gera tráfego adicional." } },
                    { "ConnectionAlertOutageTitle", new[] { "Interruption de connexion suspectée", "Posible interrupción de la conexión", "Interruzione della connessione sospetta", "Verbindungsunterbrechung vermutet", "Possível interrupção da ligação" } },
                    { "ConnectionAlertOutageBody", new[] { "Deux mesures consécutives indiquent une interruption possible. Ouvrez l’onglet Réseau pour plus de détails.", "Dos mediciones consecutivas indican una posible interrupción. Abre la pestaña Red para ver los detalles.", "Due misurazioni consecutive indicano una possibile interruzione. Apri la scheda Rete per i dettagli.", "Zwei aufeinanderfolgende Messwerte weisen auf eine mögliche Unterbrechung hin. Weitere Informationen finden Sie im Netzwerk-Tab.", "Duas medições consecutivas indicam uma possível interrupção. Abra o separador Rede para ver detalhes." } },
                    { "ConnectionAlertRecoveredTitle", new[] { "Connexion rétablie", "Conexión restablecida", "Connessione ripristinata", "Verbindung wiederhergestellt", "Ligação restabelecida" } },
                    { "ConnectionAlertRecoveredBody", new[] { "Le moniteur a confirmé deux mesures normales consécutives.", "El monitor confirmó dos mediciones normales consecutivas.", "Il monitor ha confermato due misurazioni normali consecutive.", "Der Monitor hat zwei aufeinanderfolgende normale Messwerte bestätigt.", "O monitor confirmou duas medições normais consecutivas." } },
                    { "Language", new[] { "Langue :", "Idioma:", "Lingua:", "Sprache:", "Idioma:" } },
                    { "StartWithWindows", new[] { "Démarrer Network & System Monitor avec Windows", "Iniciar Network & System Monitor con Windows", "Avvia Network & System Monitor con Windows", "Network & System Monitor mit Windows starten", "Iniciar o Network & System Monitor com o Windows" } },
                    { "CleanTemporaryFilesOnExit", new[] { "Nettoyer automatiquement les fichiers temporaires à la fermeture de l’application", "Limpiar automáticamente los archivos temporales al cerrar la aplicación", "Pulisci automaticamente i file temporanei alla chiusura dell’app", "Temporäre Dateien beim Schließen der App automatisch bereinigen", "Limpar automaticamente os ficheiros temporários ao fechar a aplicação" } },
                    { "CleanTemporaryFilesOnExitDetails", new[] { "Nettoie le cache des navigateurs datant de plus de 7 jours. Le cache est ignoré tant qu’un navigateur est ouvert.", "Limpia la caché del navegador de más de 7 días. La caché se omite mientras haya un navegador abierto.", "Pulisce la cache del browser più vecchia di 7 giorni. La cache viene ignorata se un browser è aperto.", "Bereinigt Browsercache, der älter als 7 Tage ist. Der Cache wird übersprungen, solange ein Browser geöffnet ist.", "Limpa a cache do navegador com mais de 7 dias. A cache é ignorada enquanto um navegador estiver aberto." } },
                    { "AIFailedPrefix", new[] { "L’explication IA est indisponible. Le diagnostic local reste accessible.", "La explicación de IA no está disponible. El diagnóstico local sigue disponible.", "La spiegazione IA non è disponibile. La diagnosi locale resta disponibile.", "Die KI-Erklärung ist nicht verfügbar. Die lokale Diagnose bleibt verfügbar.", "A explicação de IA não está disponível. O diagnóstico local continua disponível." } },
                    { "AIExplanationHeader", new[] { "EXPLICATION IA · ANALYSE COMPLÉMENTAIRE", "EXPLICACIÓN DE IA · ANÁLISIS COMPLEMENTARIO", "SPIEGAZIONE IA · ANALISI AGGIUNTIVA", "KI-ERKLÄRUNG · ZUSATZANALYSE", "EXPLICAÇÃO DE IA · ANÁLISE COMPLEMENTAR" } },
                    { "AIAnalyzingStatus", new[] { "L’IA analyse le résumé des mesures…", "La IA está analizando el resumen de mediciones…", "L’IA sta analizzando il riepilogo delle misurazioni…", "Die KI analysiert die Messwertübersicht…", "A IA está a analisar o resumo das medições…" } },
                    { "AIExplanationLanguageNote", new[] { "(générée en {0})", "(generada en {0})", "(generata in {0})", "(erstellt auf {0})", "(gerada em {0})" } },
                    { "English", new[] { "Anglais", "Inglés", "Inglese", "Englisch", "Inglês" } },
                    { "Romanian", new[] { "Roumain", "Rumano", "Rumeno", "Rumänisch", "Romeno" } },
                    { "French", new[] { "Français", "Francés", "Francese", "Französisch", "Francês" } },
                    { "Spanish", new[] { "Espagnol", "Español", "Spagnolo", "Spanisch", "Espanhol" } },
                    { "Italian", new[] { "Italien", "Italiano", "Italiano", "Italienisch", "Italiano" } },
                    { "German", new[] { "Allemand", "Alemán", "Tedesco", "Deutsch", "Alemão" } },
                    { "Portuguese", new[] { "Portugais", "Portugués", "Portoghese", "Portugiesisch", "Português" } },
                    { "Heading", new[] { "Vue d’ensemble de la connexion", "Resumen de la conexión", "Panoramica della connessione", "Verbindungsübersicht", "Visão geral da ligação" } },
                    { "HeaderSubtitle", new[] { "État du réseau en temps réel", "Salud de la red en tiempo real", "Stato della rete in tempo reale", "Netzwerkstatus in Echtzeit", "Estado da rede em tempo real" } },
                    { "MonitorOverview", new[] { "Vue d’ensemble", "Resumen", "Panoramica", "Übersicht", "Visão geral" } },
                    { "NetworkTab", new[] { "Réseau", "Red", "Rete", "Netzwerk", "Rede" } },
                    { "LatencyTab", new[] { "Latence", "Latencia", "Latenza", "Latenz", "Latência" } },
                    { "GameBoosterTab", new[] { "Optimisation des jeux", "Optimizador de juegos", "Ottimizzazione giochi", "Spieleoptimierung", "Otimização de jogos" } },
                    { "SettingsTab", new[] { "Paramètres", "Ajustes", "Impostazioni", "Einstellungen", "Definições" } },
                    { "SettingsHeading", new[] { "Paramètres", "Ajustes", "Impostazioni", "Einstellungen", "Definições" } },
                    { "SettingsSubtitle", new[] { "Préférences de l’application et du fournisseur IA.", "Preferencias de la aplicación y del proveedor de IA.", "Preferenze dell’applicazione e del fornitore IA.", "Einstellungen für App und KI-Anbieter.", "Preferências da aplicação e do fornecedor de IA." } },
                    { "SettingsActionsTitle", new[] { "Préférences de l’application", "Preferencias de la aplicación", "Preferenze dell’applicazione", "App-Einstellungen", "Preferências da aplicação" } },
                    { "NetworkViewTitle", new[] { "Diagnostic et outils réseau", "Diagnóstico y herramientas de red", "Diagnostica e strumenti di rete", "Netzwerkdiagnose und -tools", "Diagnóstico e ferramentas de rede" } },
                    { "Monitoring", new[] { "Surveillance", "Monitorización", "Monitoraggio", "Überwachung", "Monitorização" } },
                    { "StoppedShort", new[] { "Arrêté", "Detenido", "Fermo", "Angehalten", "Parado" } },
                    { "MonitorDiagnosis", new[] { "Diagnostic", "Diagnóstico", "Diagnosi", "Diagnose", "Diagnóstico" } },
                    { "SystemTab", new[] { "Système", "Sistema", "Sistema", "System", "Sistema" } },
                    { "SpeedTab", new[] { "Test de débit", "Prueba de velocidad", "Test di velocità", "Geschwindigkeitstest", "Teste de velocidade" } },
                    { "MemoryTab", new[] { "Mémoire", "Memoria", "Memoria", "Arbeitsspeicher", "Memória" } },
                    { "CleanupTab", new[] { "Nettoyage", "Limpieza", "Pulizia", "Bereinigung", "Limpeza" } },
                    { "ConnectionStatus", new[] { "ÉTAT DE LA CONNEXION", "ESTADO DE LA CONEXIÓN", "STATO DELLA CONNESSIONE", "VERBINDUNGSSTATUS", "ESTADO DA LIGAÇÃO" } },
                    { "Stopped", new[] { "Arrêté — les données restent locales", "Detenido: los datos permanecen localmente", "Fermo: i dati restano locali", "Angehalten – Daten bleiben lokal", "Parado — os dados permanecem locais" } },
                    { "Running", new[] { "En cours — collecte de mesures locales", "En curso: recopilando mediciones locales", "In corso: raccolta di misurazioni locali", "Läuft – lokale Messwerte werden erfasst", "Em execução — a recolher medições locais" } },
                    { "StartingMonitoring", new[] { "Démarrage des mesures…", "Iniciando las mediciones…", "Avvio delle misurazioni…", "Messungen werden gestartet…", "A iniciar as medições…" } },
                    { "Start", new[] { "Démarrer la surveillance", "Iniciar supervisión", "Avvia monitoraggio", "Überwachung starten", "Iniciar monitorização" } },
                    { "Stop", new[] { "Arrêter et analyser", "Detener y analizar", "Interrompi e analizza", "Stoppen und analysieren", "Parar e analisar" } },
                    { "Restart", new[] { "Redémarrer", "Iniciar de nuevo", "Riavvia", "Erneut starten", "Reiniciar" } },
                    { "Stopping", new[] { "Arrêt et analyse…", "Deteniendo y analizando…", "Arresto e analisi…", "Wird gestoppt und analysiert…", "A parar e analisar…" } },
                    { "SessionAnalyzed", new[] { "Session analysée", "Sesión analizada", "Sessione analizzata", "Sitzung analysiert", "Sessão analisada" } },
                    { "InitialMonitoringSummary", new[] { "Démarrez la surveillance lorsque le problème survient. Le diagnostic local ne nécessite ni compte ni clé IA.", "Inicia la supervisión cuando aparezca el problema. El diagnóstico local no necesita cuenta ni clave de IA.", "Avvia il monitoraggio quando si verifica il problema. La diagnosi locale non richiede account né chiavi IA.", "Starten Sie die Überwachung, wenn das Problem auftritt. Die lokale Diagnose benötigt weder Konto noch KI-Schlüssel.", "Inicie a monitorização quando ocorrer o problema. O diagnóstico local não precisa de conta nem de chave de IA." } },
                    { "OpenLogs", new[] { "Ouvrir les journaux", "Abrir registros", "Apri registri", "Protokolle öffnen", "Abrir registos" } },
                    { "CopyReport", new[] { "Copier le diagnostic", "Copiar diagnóstico", "Copia diagnosi", "Diagnose kopieren", "Copiar diagnóstico" } },
                    { "RouteTraceButton", new[] { "Tracer la route", "Trazar ruta", "Traccia percorso", "Route verfolgen", "Traçar rota" } },
                    { "LoadButton", new[] { "Latence en charge", "Latencia bajo carga", "Latenza sotto carico", "Latenz unter Last", "Latência sob carga" } },
                    { "AISettings", new[] { "Options IA", "Opciones de IA", "Opzioni IA", "KI-Optionen", "Opções de IA" } },
                    { "ContinueChatGPT", new[] { "Continuer avec ChatGPT", "Continuar con ChatGPT", "Continua con ChatGPT", "Mit ChatGPT fortfahren", "Continuar com o ChatGPT" } },
                    { "DisconnectChatGPT", new[] { "Déconnecter ChatGPT", "Desconectar ChatGPT", "Disconnetti ChatGPT", "ChatGPT trennen", "Desligar o ChatGPT" } },
                    { "MetricHeading", new[] { "VÉRIFICATIONS RÉSEAU", "COMPROBACIONES DE RED", "CONTROLLI DI RETE", "NETZWERKPRÜFUNGEN", "VERIFICAÇÕES DE REDE" } },
                    { "MetricSignal", new[] { "Signal", "Señal", "Segnale", "Signal", "Sinal" } },
                    { "MetricGateway", new[] { "Passerelle", "Puerta de enlace", "Gateway", "Gateway", "Gateway" } },
                    { "MetricDownload", new[] { "Téléchargement", "Descarga", "Download", "Download", "Transferência" } },
                    { "MetricUpload", new[] { "Envoi", "Subida", "Upload", "Upload", "Envio" } },
                    { "MetricProbeNote", new[] { "Sondes IPv4/IPv6 et HTTPS indépendantes", "Sondas IPv4/IPv6 y HTTPS independientes", "Probe IPv4/IPv6 e HTTPS indipendenti", "Unabhängige IPv4-/IPv6- und HTTPS-Prüfungen", "Testes IPv4/IPv6 e HTTPS independentes" } },
                    { "MetricLatency", new[] { "Latence médiane", "Latencia mediana", "Latenza mediana", "Medianlatenz", "Latência mediana" } },
                    { "MetricTargetsShort", new[] { "cibles", "destinos", "destinazioni", "Ziele", "destinos" } },
                    { "ActivityTitle", new[] { "ACTIVITÉ RÉCENTE", "ACTIVIDAD RECIENTE", "ATTIVITÀ RECENTE", "LETZTE AKTIVITÄT", "ATIVIDADE RECENTE" } },
                    { "SpeedHeading", new[] { "Test de débit", "Prueba de velocidad", "Test di velocità", "Geschwindigkeitstest", "Teste de velocidade" } },
                    { "SpeedSubtitle", new[] { "Ouvrez et lancez le test du fournisseur dans l’application.", "Abre y ejecuta la prueba del proveedor en la aplicación.", "Apri ed esegui il test del provider nell’app.", "Öffnen und starten Sie den Anbietertest in der App.", "Abra e execute o teste do fornecedor na aplicação." } },
                    { "SpeedProvider", new[] { "Choisir un fournisseur", "Elegir proveedor", "Scegli provider", "Anbieter auswählen", "Escolher fornecedor" } },
                    { "SpeedLoad", new[] { "Charger le test", "Cargar prueba", "Carica test", "Test laden", "Carregar teste" } },
                    { "SpeedBack", new[] { "Retour", "Atrás", "Indietro", "Zurück", "Voltar" } },
                    { "SpeedReload", new[] { "Recharger", "Recargar", "Ricarica", "Neu laden", "Recarregar" } },
                    { "SpeedBrowser", new[] { "Ouvrir dans le navigateur", "Abrir en el navegador", "Apri nel browser", "Im Browser öffnen", "Abrir no navegador" } },
                    { "SpeedPrivacy", new[] { "Confidentialité", "Privacidad", "Privacy", "Datenschutz", "Privacidade" } },
                    { "UpdateAvailableTitle", new[] { "Mise à jour disponible", "Actualización disponible", "Aggiornamento disponibile", "Update verfügbar", "Atualização disponível" } },
                    { "UpdateProgressTitle", new[] { "Mise à jour vers la version {0}", "Actualizando a la versión {0}", "Aggiornamento alla versione {0}", "Update auf Version {0}", "A atualizar para a versão {0}" } },
                    { "UpdateDownloading", new[] { "Téléchargement du paquet…", "Descargando el paquete…", "Download del pacchetto…", "Das Paket wird heruntergeladen…", "A transferir o pacote…" } },
                    { "UpdateVerifying", new[] { "Vérification du paquet téléchargé…", "Verificando el paquete descargado…", "Verifica del pacchetto scaricato…", "Das heruntergeladene Paket wird geprüft…", "A verificar o pacote transferido…" } },
                    { "UpdateRestarting", new[] { "Mise à jour vérifiée. Redémarrage pour l’installation…", "Actualización verificada. Reiniciando para instalar…", "Aggiornamento verificato. Riavvio per l’installazione…", "Update geprüft. Neustart zur Installation…", "Atualização verificada. A reiniciar para instalar…" } },
                    { "UpdateFailureTitle", new[] { "Échec de la mise à jour", "Error de actualización", "Aggiornamento non riuscito", "Update fehlgeschlagen", "Falha na atualização" } },
                    { "UpdateFailed", new[] { "Impossible d’installer la mise à jour. La version actuelle reste disponible. Détails : {0}", "No se pudo instalar la actualización. La versión actual sigue disponible. Detalles: {0}", "Impossibile installare l’aggiornamento. La versione attuale resta disponibile. Dettagli: {0}", "Das Update konnte nicht installiert werden. Die aktuelle Version bleibt verfügbar. Details: {0}", "Não foi possível instalar a atualização. A versão atual continua disponível. Detalhes: {0}" } },
                    { "UpdateOfferVersion", new[] { "Version {0}", "Versión {0}", "Versione {0}", "Version {0}", "Versão {0}" } },
                    { "UpdateInstall", new[] { "Mettre à jour", "Actualizar ahora", "Aggiorna ora", "Jetzt aktualisieren", "Atualizar agora" } },
                    { "UpdateLater", new[] { "Plus tard", "Más tarde", "Più tardi", "Später", "Mais tarde" } },
                    { "UpdateAvailablePrompt", new[] { "L’application téléchargera et vérifiera la mise à jour, puis redémarrera pour l’installer.", "La aplicación descargará y verificará la actualización. Después se reiniciará para instalarla.", "L’app scaricherà e verificherà l’aggiornamento, poi si riavvierà per installarlo.", "Die App lädt das Update herunter, prüft es und startet zur Installation neu.", "A aplicação vai transferir e verificar a atualização e depois reiniciar para a instalar." } },
                    { "SystemHealthTitle", new[] { "État du système", "Estado del sistema", "Stato del sistema", "Systemstatus", "Estado do sistema" } },
                    { "SystemHealthSubtitle", new[] { "Utilisation du processeur et du processeur graphique, stockage et configuration", "Uso de CPU y GPU, almacenamiento y configuración del equipo", "Utilizzo di CPU e GPU, archiviazione e configurazione del computer", "CPU- und GPU-Auslastung, Speicher und Computerkonfiguration", "Utilização de CPU e GPU, armazenamento e configuração do computador" } },
                    { "PerformanceWidgetOpen", new[] { "Ouvrir le widget d’utilisation", "Abrir widget de uso", "Apri widget di utilizzo", "Auslastungs-Widget öffnen", "Abrir widget de utilização" } },
                    { "PerformanceWidgetTitle", new[] { "Utilisation en direct", "Uso en tiempo real", "Utilizzo in tempo reale", "Live-Auslastung", "Utilização em tempo real" } },
                    { "PerformanceWidgetPin", new[] { "Garder au premier plan", "Mantener siempre visible", "Mantieni in primo piano", "Immer im Vordergrund", "Manter sempre visível" } },
                    { "PerformanceWidgetPinned", new[] { "Le widget reste au premier plan", "El widget permanece siempre visible", "Il widget resta in primo piano", "Widget bleibt im Vordergrund", "O widget permanece sempre visível" } },
                    { "WidgetGameBoosterActive", new[] { "Optimisation des jeux active", "Optimizador de juegos activo", "Ottimizzazione giochi attiva", "Spieleoptimierung aktiv", "Otimização de jogos ativa" } },
                    { "WidgetGameBoosterInactive", new[] { "Optimisation des jeux inactive", "Optimizador de juegos inactivo", "Ottimizzazione giochi inattiva", "Spieleoptimierung inaktiv", "Otimização de jogos inativa" } },
                    { "HistoryOpen", new[] { "Historique réseau", "Historial de conexión", "Cronologia connessione", "Verbindungsverlauf", "Histórico da ligação" } },
                    { "HistoryTitle", new[] { "Historique de la connexion", "Historial de conexión", "Cronologia della connessione", "Verbindungsverlauf", "Histórico da ligação" } },
                    { "HistorySubtitle", new[] { "Épisodes reconstitués à partir des mesures locales enregistrées.", "Incidencias reconstruidas a partir de las mediciones locales guardadas.", "Eventi ricostruiti dalle misurazioni locali salvate.", "Episoden aus lokal gespeicherten Messungen rekonstruiert.", "Ocorrências reconstruídas a partir das medições locais guardadas." } },
                    { "HistoryBack", new[] { "Retour au réseau", "Volver a Red", "Torna a Rete", "Zurück zu Netzwerk", "Voltar à Rede" } },
                    { "HistoryRefresh", new[] { "Actualiser", "Actualizar", "Aggiorna", "Aktualisieren", "Atualizar" } },
                    { "HistoryLoading", new[] { "Lecture des journaux locaux…", "Leyendo registros locales…", "Lettura dei registri locali…", "Lokale Protokolle werden gelesen…", "A ler os registos locais…" } },
                    { "HistorySummary", new[] { "{0} épisodes · {1} mesures lues", "{0} episodios · {1} mediciones leídas", "{0} episodi · {1} misurazioni lette", "{0} Vorfälle · {1} Messungen gelesen", "{0} ocorrências · {1} medições lidas" } },
                    { "HistorySkippedFiles", new[] { "Impossible de lire {0} fichiers journaux. Les autres données restent disponibles.", "No se pudieron leer {0} archivos de registro. Los demás datos siguen disponibles.", "Impossibile leggere {0} file di registro. Gli altri dati restano disponibili.", "{0} Protokolldateien konnten nicht gelesen werden. Andere Daten bleiben verfügbar.", "Não foi possível ler {0} ficheiros de registo. Os restantes dados continuam disponíveis." } },
                    { "HistoryFolderUnavailable", new[] { "Le dossier des journaux locaux est indisponible ou l’accès a été refusé.", "La carpeta de registros locales no está disponible o se denegó el acceso.", "La cartella dei registri locali non è disponibile o l’accesso è stato negato.", "Der lokale Protokollordner ist nicht verfügbar oder der Zugriff wurde verweigert.", "A pasta dos registos locais não está disponível ou o acesso foi negado." } },
                    { "HistoryEmpty", new[] { "Aucune mesure enregistrée. Lancez la surveillance dans Réseau pour commencer.", "Aún no hay mediciones guardadas. Inicia la monitorización en Red para empezar.", "Nessuna misurazione salvata. Avvia il monitoraggio in Rete per iniziare.", "Noch keine Messungen gespeichert. Starten Sie die Überwachung unter Netzwerk.", "Ainda não existem medições guardadas. Inicie a monitorização em Rede." } },
                    { "HistoryCoverage", new[] { "Les mesures sont enregistrées uniquement pendant la surveillance. L’historique reste local et suit la rotation actuelle des journaux.", "Las mediciones solo se guardan mientras la monitorización está activa. El historial es local y respeta la rotación actual de registros.", "Le misurazioni vengono registrate solo durante il monitoraggio. La cronologia resta locale e segue la rotazione attuale dei registri.", "Messungen werden nur während der Überwachung gespeichert. Der Verlauf bleibt lokal und folgt der aktuellen Protokollrotation.", "As medições só são guardadas durante a monitorização. O histórico é local e segue a rotação atual dos registos." } },
                    { "HistoryAll", new[] { "Tout l’historique conservé", "Todo el historial guardado", "Tutta la cronologia conservata", "Gesamter gespeicherter Verlauf", "Todo o histórico guardado" } },
                    { "History24Hours", new[] { "Dernières 24 heures", "Últimas 24 horas", "Ultime 24 ore", "Letzte 24 Stunden", "Últimas 24 horas" } },
                    { "History7Days", new[] { "7 derniers jours", "Últimos 7 días", "Ultimi 7 giorni", "Letzte 7 Tage", "Últimos 7 dias" } },
                    { "History30Days", new[] { "30 derniers jours", "Últimos 30 días", "Ultimi 30 giorni", "Letzte 30 Tage", "Últimos 30 dias" } },
                    { "HistoryDetails", new[] { "Détails de l’épisode sélectionné", "Detalles del episodio seleccionado", "Dettagli dell’episodio selezionato", "Details zum ausgewählten Vorfall", "Detalhes da ocorrência selecionada" } },
                    { "HistoryStart", new[] { "Première observation", "Primera observación", "Prima osservazione", "Zuerst beobachtet", "Primeira observação" } },
                    { "HistoryDuration", new[] { "Durée estimée", "Duración estimada", "Durata stimata", "Geschätzte Dauer", "Duração estimada" } },
                    { "HistoryType", new[] { "Catégorie", "Categoría", "Categoria", "Kategorie", "Categoria" } },
                    { "HistoryStatus", new[] { "État", "Estado", "Stato", "Status", "Estado" } },
                    { "HistorySamples", new[] { "Mesures", "Muestras", "Misurazioni", "Messungen", "Amostras" } },
                    { "HistoryOutage", new[] { "Interruption suspectée", "Interrupción sospechada", "Interruzione sospetta", "Verdächtige Unterbrechung", "Interrupção suspeita" } },
                    { "HistoryDegraded", new[] { "Connexion dégradée", "Conexión degradada", "Connessione degradata", "Verbindung beeinträchtigt", "Ligação degradada" } },
                    { "HistoryPartial", new[] { "Résultats de sondes divergents", "Resultados de pruebas discrepantes", "Risultati delle sonde discordanti", "Widersprüchliche Prüfergebnisse", "Resultados das sondas divergentes" } },
                    { "HistoryRecovered", new[] { "Rétablissement observé", "Recuperación observada", "Ripristino osservato", "Wiederherstellung beobachtet", "Recuperação observada" } },
                    { "HistoryUnconfirmed", new[] { "Aucun rétablissement observé", "Sin recuperación observada", "Nessun ripristino osservato", "Keine Wiederherstellung beobachtet", "Sem recuperação observada" } },
                    { "HistoryGap", new[] { "Interruption des mesures", "Pausa de mediciones", "Interruzione delle misurazioni", "Messlücke", "Pausa nas medições" } },
                    { "HistorySelect", new[] { "Sélectionnez un épisode pour afficher les mesures et événements associés.", "Selecciona un episodio para ver las mediciones y los eventos relacionados.", "Seleziona un episodio per vedere le misurazioni e gli eventi associati.", "Wählen Sie einen Vorfall, um Messungen und zugehörige Ereignisse anzuzeigen.", "Selecione uma ocorrência para ver as medições e os eventos associados." } },
                    { "HistoryNoSelection", new[] { "Aucun épisode pour la période sélectionnée.", "No hay episodios en el periodo seleccionado.", "Nessun episodio nel periodo selezionato.", "Keine Vorfälle im ausgewählten Zeitraum.", "Não há ocorrências no período selecionado." } },
                    { "HistoryObservedAt", new[] { "Première mesure affectée : {0}", "Primera medición afectada: {0}", "Prima misurazione interessata: {0}", "Erste betroffene Messung: {0}", "Primeira medição afetada: {0}" } },
                    { "HistoryGateway", new[] { "Latence maximale de la passerelle : {0} ms", "Latencia máxima de la puerta de enlace: {0} ms", "Latenza massima del gateway: {0} ms", "Höchste Gateway-Latenz: {0} ms", "Latência máxima do gateway: {0} ms" } },
                    { "HistoryInternet", new[] { "Latence Internet maximale : {0} ms", "Latencia máxima de Internet: {0} ms", "Latenza Internet massima: {0} ms", "Höchste Internet-Latenz: {0} ms", "Latência máxima da Internet: {0} ms" } },
                    { "HistoryDns", new[] { "Dernier état DNS enregistré : {0}", "Último estado DNS registrado: {0}", "Ultimo stato DNS registrato: {0}", "Zuletzt aufgezeichneter DNS-Status: {0}", "Último estado DNS registado: {0}" } },
                    { "HistoryWifi", new[] { "État Wi-Fi : {0}", "Estado de Wi-Fi: {0}", "Stato Wi-Fi: {0}", "WLAN-Status: {0}", "Estado do Wi-Fi: {0}" } },
                    { "HistoryEvents", new[] { "Indices enregistrés : {0}", "Indicadores registrados: {0}", "Indizi registrati: {0}", "Aufgezeichnete Hinweise: {0}", "Indícios registados: {0}" } },
                    { "HistoryGapNote", new[] { "Une pause de plus de 30 secondes sépare des mesures. La durée exclut cette pause et le rétablissement n’est pas confirmé.", "Hay una pausa superior a 30 segundos entre mediciones. La duración excluye esa pausa y no se confirma la recuperación.", "Tra le misurazioni c’è una pausa superiore a 30 secondi. La durata esclude la pausa e il ripristino non è confermato.", "Zwischen Messungen liegt eine Pause von über 30 Sekunden. Die Dauer schließt sie aus; eine Wiederherstellung ist unbestätigt.", "Existe uma pausa superior a 30 segundos entre medições. A duração exclui essa pausa e a recuperação não está confirmada." } },
                    { "HistoryRecoveredNote", new[] { "Le moniteur a ensuite observé une mesure normale. Cela ne prouve pas la cause du problème.", "El monitor observó después una medición normal. Esto no demuestra la causa del problema.", "Il monitor ha poi osservato una misurazione normale. Ciò non dimostra la causa del problema.", "Der Monitor beobachtete später einen normalen Messwert. Das beweist nicht die Ursache.", "O monitor observou posteriormente uma medição normal. Isto não prova a causa do problema." } },
                    { "HistoryUnconfirmedNote", new[] { "Aucune mesure normale ultérieure n’apparaît dans les journaux conservés ; le problème a pu continuer ou la surveillance s’arrêter.", "No aparece una medición normal posterior en los registros guardados; el problema pudo continuar o detenerse la monitorización.", "Nei registri conservati non compare una misurazione normale successiva; il problema potrebbe essere continuato o il monitoraggio essersi fermato.", "In den gespeicherten Protokollen folgt kein normaler Messwert; das Problem kann fortbestanden oder die Überwachung geendet haben.", "Não aparece uma medição normal posterior nos registos guardados; o problema pode ter continuado ou a monitorização parado." } },
                    { "HistoryMinutes", new[] { "~{0} min", "~{0} min", "~{0} min", "~{0} Min.", "~{0} min" } },
                    { "HistorySeconds", new[] { "~{0} s", "~{0} s", "~{0} s", "~{0} Sek.", "~{0} s" } },
                    { "SystemProcessor", new[] { "PROCESSEUR", "PROCESADOR", "PROCESSORE", "PROZESSOR", "PROCESSADOR" } },
                    { "SystemGraphics", new[] { "GRAPHIQUES", "GRÁFICOS", "GRAFICA", "GRAFIK", "GRÁFICOS" } },
                    { "SystemStorage", new[] { "Stockage", "Almacenamiento", "Archiviazione", "Speicher", "Armazenamento" } },
                    { "SystemConfiguration", new[] { "Configuration de l’ordinateur", "Configuración del equipo", "Configurazione del computer", "Computerkonfiguration", "Configuração do computador" } },
                    { "SystemUpdated", new[] { "Mis à jour automatiquement à {0}", "Actualizado automáticamente a las {0}", "Aggiornato automaticamente alle {0}", "Automatisch aktualisiert um {0}", "Atualizado automaticamente às {0}" } },
                    { "Close", new[] { "Fermer", "Cerrar", "Chiudi", "Schließen", "Fechar" } },
                    { "Save", new[] { "Enregistrer", "Guardar", "Salva", "Speichern", "Guardar" } },
                    { "Cancel", new[] { "Annuler", "Cancelar", "Annulla", "Abbrechen", "Cancelar" } }
                };
            }
        }

        private static Dictionary<string, string[]> EnglishTextTranslations
        {
            get { return new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                { "“{0}” is still running. Force stopping it may lose unsaved work. Do you want to force stop it?", new[] { "« {0} » fonctionne toujours. Forcer son arrêt risque de perdre les modifications non enregistrées. Forcer l’arrêt ?", "«{0}» sigue en ejecución. Si fuerzas el cierre, puedes perder los cambios sin guardar. ¿Forzar el cierre?", "«{0}» è ancora in esecuzione. La chiusura forzata può causare la perdita dei dati non salvati. Forzare la chiusura?", "„{0}“ läuft noch. Beim erzwungenen Beenden können ungespeicherte Änderungen verloren gehen. Beenden erzwingen?", "«{0}» continua em execução. Forçar o encerramento pode causar a perda de alterações não guardadas. Forçar o encerramento?" } },
                { "Confirm force stop", new[] { "Confirmer l’arrêt forcé", "Confirmar el cierre forzado", "Conferma chiusura forzata", "Erzwungenes Beenden bestätigen", "Confirmar encerramento forçado" } },
                { "Partial measurement", new[] { "Mesure partielle", "Medición parcial", "Misurazione parziale", "Unvollständige Messung", "Medição parcial" } },
                { "System health", new[] { "État du système", "Estado del sistema", "Stato del sistema", "Systemstatus", "Estado do sistema" } },
                { "Only about the most recent 24 hours are included in this report; the complete CSV log remains available.", new[] { "Ce rapport inclut environ les 24 dernières heures ; le journal CSV complet reste disponible.", "Este informe incluye aproximadamente las últimas 24 horas; el registro CSV completo sigue disponible.", "Questo rapporto include circa le ultime 24 ore; il registro CSV completo resta disponibile.", "Dieser Bericht umfasst ungefähr die letzten 24 Stunden; das vollständige CSV-Protokoll bleibt verfügbar.", "Este relatório inclui aproximadamente as últimas 24 horas; o registo CSV completo continua disponível." } },
                { "CPU and GPU usage, storage space, and computer configuration", new[] { "Utilisation du processeur et du processeur graphique, stockage et configuration", "Uso de CPU y GPU, almacenamiento y configuración del equipo", "Utilizzo di CPU e GPU, archiviazione e configurazione del computer", "CPU- und GPU-Auslastung, Speicher und Computerkonfiguration", "Utilização de CPU e GPU, armazenamento e configuração do computador" } },
                { "PROCESSOR", new[] { "PROCESSEUR", "PROCESADOR", "PROCESSORE", "PROZESSOR", "PROCESSADOR" } }, { "GRAPHICS", new[] { "GRAPHIQUES", "GRÁFICOS", "GRAFICA", "GRAFIK", "GRÁFICOS" } },
                { "Storage", new[] { "Stockage", "Almacenamiento", "Archiviazione", "Speicher", "Armazenamento" } }, { "Computer configuration", new[] { "Configuration de l’ordinateur", "Configuración del equipo", "Configurazione del computer", "Computerkonfiguration", "Configuração do computador" } },
                { "Core components", new[] { "Composants principaux", "Componentes principales", "Componenti principali", "Kernkomponenten", "Componentes principais" } },
                { "Connectivity", new[] { "Connectivité", "Conectividad", "Connettività", "Konnektivität", "Conectividade" } },
                { "Ports & peripherals", new[] { "Ports et périphériques", "Puertos y periféricos", "Porte e periferiche", "Anschlüsse & Peripheriegeräte", "Portas e periféricos" } },
                { "Processor: ", new[] { "Processeur : ", "Procesador: ", "Processore: ", "Prozessor: ", "Processador: " } }, { "Graphics: ", new[] { "Carte graphique : ", "Gráficos: ", "Grafica: ", "Grafik: ", "Gráficos: " } },
                { "Installed RAM: ", new[] { "Mémoire RAM installée : ", "Memoria RAM instalada: ", "RAM installata: ", "Installierter RAM: ", "Memória RAM instalada: " } }, { "Operating system: ", new[] { "Système d’exploitation : ", "Sistema operativo: ", "Sistema operativo: ", "Betriebssystem: ", "Sistema operativo: " } },
                { "Baseboard: ", new[] { "Carte mère : ", "Placa base: ", "Scheda madre: ", "Hauptplatine: ", "Placa-mãe: " } }, { "Drives", new[] { "Disques", "Unidades", "Unità", "Laufwerke", "Unidades" } },
                { "Physical drives: ", new[] { "Disques physiques : ", "Unidades físicas: ", "Unità fisiche: ", "Physische Laufwerke: ", "Unidades físicas: " } },
                { "Audio devices", new[] { "Périphériques audio", "Dispositivos de audio", "Dispositivi audio", "Audiogeräte", "Dispositivos de áudio" } }, { "Wired network: ", new[] { "Réseau filaire : ", "Red cableada: ", "Rete cablata: ", "Kabelnetzwerk: ", "Rede com fios: " } },
                { "Wireless: ", new[] { "Sans fil : ", "Inalámbrico: ", "Wireless: ", "Drahtlos: ", "Sem fios: " } }, { "USB detected: ", new[] { "USB détecté : ", "USB detectado: ", "USB rilevato: ", "USB erkannt: ", "USB detetado: " } },
                { "controllers, ", new[] { " contrôleurs, ", " controladores, ", " controller, ", " Controller, ", " controladores, " } }, { "devices (not a physical port count)", new[] { " appareils détectés (ce n’est pas le nombre de ports physiques)", " dispositivos (no es el número de puertos físicos)", " dispositivi (non è il numero di porte fisiche)", " Geräte (keine Anzahl physischer Anschlüsse)", " dispositivos (não é o número de portas físicas)" } },
                { "Physical HDMI/USB-C port counts are not reliably exposed by Windows.", new[] { "Windows ne fournit pas de manière fiable le nombre de ports HDMI/USB-C physiques.", "Windows no informa de forma fiable del número de puertos HDMI/USB-C físicos.", "Windows non espone in modo affidabile il numero di porte HDMI/USB-C fisiche.", "Windows stellt die Anzahl physischer HDMI-/USB-C-Anschlüsse nicht zuverlässig bereit.", "O Windows não disponibiliza de forma fiável o número de portas HDMI/USB-C físicas." } },
                { "Low disk space on ", new[] { "Espace disque faible sur ", "Poco espacio en disco en ", "Spazio su disco insufficiente in ", "Wenig Speicherplatz auf ", "Pouco espaço em disco em " } }, { "unavailable", new[] { "indisponible", "no disponible", "non disponibile", "nicht verfügbar", "indisponível" } },
                { "Automatically updated ", new[] { "Mis à jour automatiquement à ", "Actualizado automáticamente a las ", "Aggiornato automaticamente alle ", "Automatisch aktualisiert um ", "Atualizado automaticamente às " } }, { "Some hardware readings failed: ", new[] { "Échec de certaines lectures matérielles : ", "Falló la lectura de algunos datos del hardware: ", "Lettura di alcuni dati hardware non riuscita: ", "Einige Hardwarewerte konnten nicht gelesen werden: ", "Falha ao ler alguns dados do hardware: " } },
                { "No fixed drives are available.", new[] { "Aucun volume fixe n’est disponible.", "No hay unidades fijas disponibles.", "Nessuna unità fissa disponibile.", "Keine festen Laufwerke verfügbar.", "Não existem unidades fixas disponíveis." } }, { "SYSTEM", new[] { "SYSTÈME", "SISTEMA", "SISTEMA", "SYSTEM", "SISTEMA" } },
                { "WINDOWS", new[] { "WINDOWS", "WINDOWS", "WINDOWS", "WINDOWS", "WINDOWS" } }, { " free of ", new[] { " libres sur ", " libres de ", " liberi su ", " frei von ", " livres de " } },
                { "% free", new[] { "% libre", "% libre", "% libero", "% frei", "% livre" } }
                ,{ "Close", new[] { "Fermer", "Cerrar", "Chiudi", "Schließen", "Fechar" } }
                ,{ "App settings", new[] { "Paramètres de l’application", "Ajustes de la aplicación", "Impostazioni app", "App-Einstellungen", "Definições da aplicação" } }
                ,{ "WORKSPACE", new[] { "ESPACE DE TRAVAIL", "ESPACIO DE TRABAJO", "AREA DI LAVORO", "ARBEITSBEREICH", "ÁREA DE TRABALHO" } }
                ,{ "SESSION REPORT", new[] { "RAPPORT DE SESSION", "INFORME DE SESIÓN", "REPORT SESSIONE", "SITZUNGSBERICHT", "RELATÓRIO DA SESSÃO" } }
                ,{ "Findings and next steps", new[] { "Constats et prochaines étapes", "Hallazgos y próximos pasos", "Risultati e prossimi passi", "Ergebnisse und nächste Schritte", "Constatações e próximos passos" } }
                ,{ "EVIDENCE & NEXT STEPS", new[] { "ÉLÉMENTS ET PROCHAINES ÉTAPES", "EVIDENCIAS Y PRÓXIMOS PASOS", "PROVE E PROSSIMI PASSI", "BELEGE UND NÄCHSTE SCHRITTE", "EVIDÊNCIAS E PRÓXIMOS PASSOS" } }
                ,{ "Yes", new[] { "Oui", "Sí", "Sì", "Ja", "Sim" } }, { "No", new[] { "Non", "No", "No", "Nein", "Não" } }
                ,{ "Retry", new[] { "Réessayer", "Reintentar", "Riprova", "Wiederholen", "Tentar novamente" } }, { "Abort", new[] { "Abandonner", "Abortar", "Interrompi", "Abbrechen", "Abortar" } }
                ,{ "Ignore", new[] { "Ignorer", "Ignorar", "Ignora", "Ignorieren", "Ignorar" } }, { "Warning", new[] { "Avertissement", "Advertencia", "Avviso", "Warnung", "Aviso" } }
                ,{ "Error", new[] { "Erreur", "Error", "Errore", "Fehler", "Erro" } }, { "Question", new[] { "Question", "Pregunta", "Domanda", "Frage", "Pergunta" } }
                ,{ "Information", new[] { "Information", "Información", "Informazione", "Information", "Informação" } }
                ,{ "Memory", new[] { "Mémoire", "Memoria", "Memoria", "Arbeitsspeicher", "Memória" } }
                ,{ "Monitor RAM and trim inactive apps only when memory pressure is sustained.", new[] { "Surveille la RAM et réduit les ensembles de travail des applications inactives uniquement si la pression mémoire persiste.", "Supervisa la RAM y reduce la memoria de aplicaciones inactivas solo si la presión de memoria se mantiene.", "Monitora la RAM e riduce la memoria delle app inattive solo se la pressione persiste.", "Überwacht den RAM und reduziert den Arbeitsspeicher inaktiver Apps nur bei anhaltendem Speicherdruck.", "Monitoriza a RAM e reduz a memória de aplicações inativas apenas quando a pressão de memória se mantém." } }
                ,{ "Optimize now", new[] { "Optimiser maintenant", "Optimizar ahora", "Ottimizza ora", "Jetzt optimieren", "Otimizar agora" } }, { "of total physical memory", new[] { "de la mémoire physique totale", "de la memoria física total", "della memoria fisica totale", "des gesamten physischen Speichers", "da memória física total" } }
                ,{ "Areas", new[] { "Zones", "Áreas", "Aree", "Bereiche", "Áreas" } }, { "Working sets", new[] { "Ensembles de travail", "Conjuntos de trabajo", "Working set", "Arbeitssätze", "Conjuntos de trabalho" } }
                ,{ "Trim resident pages from background apps. Apps stay open; some data may reload more slowly.", new[] { "Libère des pages résidentes des applications en arrière-plan. Les applications restent ouvertes ; certaines données peuvent se recharger plus lentement.", "Libera páginas residentes de aplicaciones en segundo plano. Las aplicaciones siguen abiertas; algunos datos pueden tardar más en cargarse.", "Riduce le pagine residenti delle app in background. Le app restano aperte; alcuni dati potrebbero ricaricarsi più lentamente.", "Gibt residente Seiten von Hintergrund-Apps frei. Apps bleiben geöffnet; einige Daten werden möglicherweise langsamer neu geladen.", "Liberta páginas residentes de aplicações em segundo plano. As aplicações permanecem abertas; alguns dados podem demorar mais a carregar." } }
                ,{ "The Admin helper can trim background apps denied to normal access. Windows manages its own caches; they are not forcibly purged.", new[] { "L’assistant administrateur peut réduire la mémoire des applications en arrière-plan dont l’accès normal est refusé. Windows gère ses caches ; ils ne sont pas vidés de force.", "El asistente de administrador puede reducir la memoria de aplicaciones en segundo plano con acceso denegado. Windows gestiona sus cachés; no se vacían a la fuerza.", "L’assistente Admin può ridurre la memoria delle app in background a cui è negato l’accesso normale. Windows gestisce le proprie cache, che non vengono svuotate forzatamente.", "Der Admin-Helfer kann den Arbeitsspeicher von Hintergrund-Apps reduzieren, auf die der normale Zugriff verweigert wird. Windows verwaltet seine Caches; sie werden nicht zwangsweise geleert.", "O assistente Admin pode reduzir a memória de aplicações em segundo plano cujo acesso normal é recusado. O Windows gere as próprias caches; não são limpas à força." } }
                ,{ "Admin helper active", new[] { "Assistant administrateur actif", "Asistente de administrador activo", "Assistente Admin attivo", "Admin-Helfer aktiv", "Assistente Admin ativo" } }, { "Start Admin helper", new[] { "Démarrer l’assistant administrateur", "Iniciar asistente de administrador", "Avvia assistente Admin", "Admin-Helfer starten", "Iniciar assistente Admin" } }
                ,{ "Close selected app", new[] { "Fermer l’application sélectionnée", "Cerrar la aplicación seleccionada", "Chiudi l’app selezionata", "Ausgewählte App schließen", "Fechar a aplicação selecionada" } }
                ,{ "Only apps with a user window can be closed. A normal close is attempted first; force stop needs separate confirmation.", new[] { "Seules les applications avec une fenêtre utilisateur peuvent être fermées. Une fermeture normale est tentée d’abord ; l’arrêt forcé demande une confirmation distincte.", "Solo se pueden cerrar aplicaciones con una ventana visible. Primero se intenta el cierre normal; forzar la detención requiere otra confirmación.", "Si possono chiudere solo le app con una finestra utente. Si prova prima la chiusura normale; l’arresto forzato richiede un’ulteriore conferma.", "Nur Apps mit einem Benutzerfenster können geschlossen werden. Zuerst wird ein normaler Abschluss versucht; das Erzwingen erfordert eine separate Bestätigung.", "Só é possível fechar aplicações com uma janela visível. Primeiro tenta-se o fecho normal; forçar a paragem exige outra confirmação." } }
                ,{ "Auto optimize", new[] { "Optimisation automatique", "Optimización automática", "Ottimizzazione automatica", "Automatische Optimierung", "Otimização automática" } }, { "When available RAM stays below threshold", new[] { "Lorsque la RAM disponible reste sous le seuil", "Cuando la RAM disponible se mantiene por debajo del umbral", "Quando la RAM disponibile resta sotto la soglia", "Wenn der verfügbare RAM dauerhaft unter dem Schwellenwert liegt", "Quando a RAM disponível permanece abaixo do limite" } }
                ,{ "Available RAM threshold (%)", new[] { "Seuil de RAM disponible (%)", "Umbral de RAM disponible (%)", "Soglia RAM disponibile (%)", "Schwellenwert für verfügbaren RAM (%)", "Limite de RAM disponível (%)" } }, { "Minimum interval between optimizations (minutes)", new[] { "Intervalle minimal entre optimisations (minutes)", "Intervalo mínimo entre optimizaciones (minutos)", "Intervallo minimo tra ottimizzazioni (minuti)", "Mindestabstand zwischen Optimierungen (Minuten)", "Intervalo mínimo entre otimizações (minutos)" } }
                ,{ "Notify when memory is reclaimed", new[] { "Notifier lorsqu’une partie de la mémoire est libérée", "Notificar cuando se libere memoria", "Notifica quando viene liberata memoria", "Bei freigegebenem Arbeitsspeicher benachrichtigen", "Notificar quando for libertada memória" } }, { "Largest processes", new[] { "Processus les plus gourmands", "Procesos con mayor consumo", "Processi con maggiore utilizzo", "Prozesse mit dem höchsten Verbrauch", "Processos com maior consumo" } }
                ,{ "Process", new[] { "Processus", "Proceso", "Processo", "Prozess", "Processo" } }, { "Private memory", new[] { "Mémoire privée", "Memoria privada", "Memoria privata", "Privater Arbeitsspeicher", "Memória privada" } }
                ,{ "Temporary file cleanup", new[] { "Nettoyage des fichiers temporaires", "Limpieza de archivos temporales", "Pulizia dei file temporanei", "Temporäre Dateien bereinigen", "Limpeza de ficheiros temporários" } }
                ,{ "Scan and preview files first. Only categories you select are deleted.", new[] { "Analysez et prévisualisez les fichiers. Seules les catégories sélectionnées sont supprimées.", "Analiza y previsualiza los archivos. Solo se eliminan las categorías seleccionadas.", "Scansiona e visualizza l’anteprima. Verranno eliminate solo le categorie selezionate.", "Dateien zuerst prüfen und in der Vorschau ansehen. Nur ausgewählte Kategorien werden gelöscht.", "Analise e pré-visualize os ficheiros. Só são eliminadas as categorias selecionadas." } }
                ,{ "Temporary file categories", new[] { "Catégories de fichiers temporaires", "Categorías de archivos temporales", "Categorie di file temporanei", "Kategorien temporärer Dateien", "Categorias de ficheiros temporários" } }
                ,{ "Browser data", new[] { "Données du navigateur", "Datos del navegador", "Dati del browser", "Browserdaten", "Dados do navegador" } }
                ,{ "Scan", new[] { "Analyser", "Analizar", "Scansiona", "Scannen", "Analisar" } }, { "Clean selected", new[] { "Nettoyer la sélection", "Limpiar selección", "Pulisci selezione", "Auswahl bereinigen", "Limpar seleção" } }
                ,{ "Not scanned yet. Scanning stays local; documents, Downloads, and the Recycle Bin are not included.", new[] { "Pas encore analysé. L’analyse reste locale ; les documents, les téléchargements et la corbeille sont exclus.", "Aún no se ha analizado. El análisis es local; no incluye documentos, descargas ni la papelera.", "Non ancora scansionato. L’analisi resta locale; documenti, download e cestino sono esclusi.", "Noch nicht gescannt. Der Scan bleibt lokal; Dokumente, Downloads und Papierkorb sind ausgeschlossen.", "Ainda não analisado. A análise é local; documentos, Transferências e Reciclagem não são incluídos." } }
                ,{ "File preview", new[] { "Aperçu des fichiers", "Vista previa de archivos", "Anteprima file", "Dateivorschau", "Pré-visualização de ficheiros" } }
                ,{ "Choose Preview after scanning to see the paths of found files.", new[] { "Choisissez Aperçu après l’analyse pour afficher les chemins des fichiers trouvés.", "Selecciona Vista previa después del análisis para ver las rutas de los archivos encontrados.", "Scegli Anteprima dopo la scansione per visualizzare i percorsi dei file trovati.", "Nach dem Scan Vorschau auswählen, um die Pfade der gefundenen Dateien anzuzeigen.", "Escolha Pré-visualizar após a análise para ver os caminhos dos ficheiros encontrados." } }
                ,{ "Preview", new[] { "Aperçu", "Vista previa", "Anteprima", "Vorschau", "Pré-visualizar" } }
                ,{ "User temporary files", new[] { "Fichiers temporaires utilisateur", "Archivos temporales del usuario", "File temporanei utente", "Temporäre Benutzerdateien", "Ficheiros temporários do utilizador" } }
                ,{ "Stremio streaming cache", new[] { "Cache de lecture Stremio", "Caché de reproducción de Stremio", "Cache di riproduzione Stremio", "Stremio-Wiedergabecache", "Cache de reprodução do Stremio" } }
                ,{ "Cached streams · close Stremio first", new[] { "Vidéos en cache · fermez d’abord Stremio", "Vídeos en caché · cierra Stremio primero", "Video in cache · chiudi prima Stremio", "Zwischengespeicherte Streams · Stremio zuerst schließen", "Vídeos em cache · feche primeiro o Stremio" } }
                ,{ "Close Stremio before cleaning its cache.", new[] { "Fermez Stremio avant de vider son cache.", "Cierra Stremio antes de borrar su caché.", "Chiudi Stremio prima di svuotare la cache.", "Schließe Stremio, bevor du den Cache leerst.", "Feche o Stremio antes de limpar a cache." } }
                ,{ "DirectX shader cache", new[] { "Cache de shaders DirectX", "Caché de sombreadores DirectX", "Cache shader DirectX", "DirectX-Shadercache", "Cache de shaders DirectX" } }
                ,{ "NVIDIA DirectX shader cache", new[] { "Cache de shaders DirectX NVIDIA", "Caché de sombreadores DirectX de NVIDIA", "Cache shader DirectX NVIDIA", "NVIDIA-DirectX-Shadercache", "Cache de shaders DirectX NVIDIA" } }
                ,{ "NVIDIA OpenGL shader cache", new[] { "Cache de shaders OpenGL NVIDIA", "Caché de sombreadores OpenGL de NVIDIA", "Cache shader OpenGL NVIDIA", "NVIDIA-OpenGL-Shadercache", "Cache de shaders OpenGL NVIDIA" } }
                ,{ "AMD DirectX shader cache", new[] { "Cache de shaders DirectX AMD", "Caché de sombreadores DirectX de AMD", "Cache shader DirectX AMD", "AMD-DirectX-Shadercache", "Cache de shaders DirectX AMD" } }
                ,{ "AMD compiler shader cache", new[] { "Cache du compilateur AMD", "Caché del compilador de AMD", "Cache compilatore AMD", "AMD-Compiler-Shadercache", "Cache do compilador AMD" } }
                ,{ "AMD OpenGL shader cache", new[] { "Cache de shaders OpenGL AMD", "Caché de sombreadores OpenGL de AMD", "Cache shader OpenGL AMD", "AMD-OpenGL-Shadercache", "Cache de shaders OpenGL AMD" } }
                ,{ "Browser temporary cache", new[] { "Cache temporaire du navigateur", "Caché temporal del navegador", "Cache temporanea del browser", "Temporärer Browsercache", "Cache temporária do navegador" } }
                ,{ "Browser cookies", new[] { "Cookies du navigateur", "Cookies del navegador", "Cookie del browser", "Browser-Cookies", "Cookies do navegador" } }
                ,{ "Chromium browser history", new[] { "Historique des navigateurs Chromium", "Historial de navegadores Chromium", "Cronologia browser Chromium", "Chromium-Browserverlauf", "Histórico de navegadores Chromium" } }
                ,{ "%TEMP% · older than 24 hours", new[] { "%TEMP% · datant de plus de 24 heures", "%TEMP% · con más de 24 horas", "%TEMP% · più vecchi di 24 ore", "%TEMP% · älter als 24 Stunden", "%TEMP% · com mais de 24 horas" } }
                ,{ "Windows Direct3D cache · older than 7 days", new[] { "Cache Direct3D Windows · datant de plus de 7 jours", "Caché Direct3D de Windows · con más de 7 días", "Cache Direct3D di Windows · più vecchia di 7 giorni", "Windows-Direct3D-Cache · älter als 7 Tage", "Cache Direct3D do Windows · com mais de 7 dias" } }
                ,{ "NVIDIA DXCache · older than 7 days", new[] { "NVIDIA DXCache · datant de plus de 7 jours", "NVIDIA DXCache · con más de 7 días", "NVIDIA DXCache · più vecchia di 7 giorni", "NVIDIA-DXCache · älter als 7 Tage", "NVIDIA DXCache · com mais de 7 dias" } }
                ,{ "NVIDIA GLCache · older than 7 days", new[] { "NVIDIA GLCache · datant de plus de 7 jours", "NVIDIA GLCache · con más de 7 días", "NVIDIA GLCache · più vecchia di 7 giorni", "NVIDIA-GLCache · älter als 7 Tage", "NVIDIA GLCache · com mais de 7 dias" } }
                ,{ "AMD DxCache · older than 7 days", new[] { "AMD DxCache · datant de plus de 7 jours", "AMD DxCache · con más de 7 días", "AMD DxCache · più vecchia di 7 giorni", "AMD-DxCache · älter als 7 Tage", "AMD DxCache · com mais de 7 dias" } }
                ,{ "AMD DxcCache · older than 7 days", new[] { "AMD DxcCache · datant de plus de 7 jours", "AMD DxcCache · con más de 7 días", "AMD DxcCache · più vecchia di 7 giorni", "AMD-DxcCache · älter als 7 Tage", "AMD DxcCache · com mais de 7 dias" } }
                ,{ "AMD GLCache · older than 7 days", new[] { "AMD GLCache · datant de plus de 7 jours", "AMD GLCache · con más de 7 días", "AMD GLCache · più vecchia di 7 giorni", "AMD-GLCache · älter als 7 Tage", "AMD GLCache · com mais de 7 dias" } }
                ,{ "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex and Firefox · older than 7 days · close browsers first", new[] { "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex et Firefox · datant de plus de 7 jours · fermez d’abord les navigateurs", "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex y Firefox · con más de 7 días · cierra primero los navegadores", "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex e Firefox · più vecchia di 7 giorni · chiudi prima i browser", "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex und Firefox · älter als 7 Tage · Browser zuerst schließen", "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex e Firefox · com mais de 7 dias · feche primeiro os navegadores" } }
                ,{ "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex and Firefox · signs you out · close browsers first", new[] { "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex et Firefox · déconnexion possible · fermez d’abord les navigateurs", "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex y Firefox · cierra las sesiones · cierra primero los navegadores", "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex e Firefox · disconnette dagli account · chiudi prima i browser", "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex und Firefox · meldet Sie ab · Browser zuerst schließen", "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex e Firefox · termina as sessões · feche primeiro os navegadores" } }
                ,{ "Chrome, Edge, Brave, Vivaldi, Opera, Yandex and Chromium · history and download list · close browsers first", new[] { "Chrome, Edge, Brave, Vivaldi, Opera, Yandex et Chromium · historique et liste des téléchargements · fermez d’abord les navigateurs", "Chrome, Edge, Brave, Vivaldi, Opera, Yandex y Chromium · historial y lista de descargas · cierra primero los navegadores", "Chrome, Edge, Brave, Vivaldi, Opera, Yandex e Chromium · cronologia ed elenco download · chiudi prima i browser", "Chrome, Edge, Brave, Vivaldi, Opera, Yandex und Chromium · Verlauf und Downloadliste · Browser zuerst schließen", "Chrome, Edge, Brave, Vivaldi, Opera, Yandex e Chromium · histórico e lista de transferências · feche primeiro os navegadores" } }
                ,{ "Select all", new[] { "Tout sélectionner", "Seleccionar todo", "Seleziona tutto", "Alles auswählen", "Selecionar tudo" } }
                ,{ "Deselect all", new[] { "Tout désélectionner", "Deseleccionar todo", "Deseleziona tutto", "Alles abwählen", "Desmarcar tudo" } }
                ,{ "{0} of {1} categories · {2} files · {3}", new[] { "{0} sur {1} catégories · {2} fichiers · {3}", "{0} de {1} categorías · {2} archivos · {3}", "{0} di {1} categorie · {2} file · {3}", "{0} von {1} Kategorien · {2} Dateien · {3}", "{0} de {1} categorias · {2} ficheiros · {3}" } }
                ,{ "selected to clean", new[] { "sélectionnées", "seleccionadas", "selezionati", "zur Bereinigung ausgewählt", "selecionadas" } }
                ,{ "not scanned", new[] { "non analysées", "sin analizar", "non analizzate", "nicht gescannt", "não analisadas" } }
                ,{ "Close all open browsers and rescan before cleanup. Nothing was deleted.", new[] { "Fermez tous les navigateurs puis relancez l’analyse avant le nettoyage. Aucun fichier n’a été supprimé.", "Cierra todos los navegadores y vuelve a analizar antes de limpiar. No se ha eliminado nada.", "Chiudi tutti i browser e ripeti la scansione prima della pulizia. Non è stato eliminato nulla.", "Schließen Sie alle Browser und starten Sie den Scan vor der Bereinigung erneut. Es wurde nichts gelöscht.", "Feche todos os browsers e volte a analisar antes da limpeza. Nada foi eliminado." } }
                ,{ "Browser still open", new[] { "Navigateur encore ouvert", "El navegador sigue abierto", "Browser ancora aperto", "Browser noch geöffnet", "Browser ainda aberto" } }
                ,{ "Deleting cookies can sign you out of websites and remove sign-in preferences. Continue?", new[] { "La suppression des cookies peut vous déconnecter des sites et effacer vos préférences de connexion. Continuer ?", "Al eliminar las cookies, se cerrará tu sesión en algunos sitios y se borrarán preferencias de inicio de sesión. ¿Continuar?", "Eliminando i cookie potresti uscire dai siti e perdere le preferenze di accesso. Continuare?", "Durch das Löschen von Cookies werden Sie möglicherweise von Websites abgemeldet und Anmeldeeinstellungen entfernt. Fortfahren?", "A eliminação de cookies pode terminar sessões em sites e remover preferências de início de sessão. Continuar?" } }
                ,{ "Confirm cookie deletion", new[] { "Confirmer la suppression des cookies", "Confirmar eliminación de cookies", "Conferma eliminazione cookie", "Löschen von Cookies bestätigen", "Confirmar eliminação de cookies" } }
                ,{ "Deleting Chromium history also removes its download list. Bookmarks and saved passwords are not included. Firefox is excluded because it stores history and bookmarks together. Continue?", new[] { "La suppression de l’historique Chromium efface aussi la liste des téléchargements. Les favoris et mots de passe enregistrés sont conservés. Firefox est exclu, car son historique et ses favoris sont stockés ensemble. Continuer ?", "Al eliminar el historial de Chromium también se elimina la lista de descargas. No se incluyen los marcadores ni las contraseñas guardadas. Firefox queda excluido porque almacena juntos el historial y los marcadores. ¿Continuar?", "L’eliminazione della cronologia Chromium rimuove anche l’elenco dei download. Segnalibri e password salvate non sono inclusi. Firefox è escluso perché conserva cronologia e segnalibri insieme. Continuare?", "Beim Löschen des Chromium-Verlaufs wird auch die Downloadliste entfernt. Lesezeichen und gespeicherte Passwörter bleiben erhalten. Firefox ist ausgeschlossen, da Verlauf und Lesezeichen gemeinsam gespeichert werden. Fortfahren?", "A eliminação do histórico do Chromium também remove a lista de transferências. Os marcadores e as palavras-passe guardadas não são incluídos. O Firefox é excluído porque guarda o histórico e os marcadores em conjunto. Continuar?" } }
                ,{ "Confirm history deletion", new[] { "Confirmer la suppression de l’historique", "Confirmar eliminación del historial", "Conferma eliminazione cronologia", "Löschen des Verlaufs bestätigen", "Confirmar eliminação do histórico" } }
                ,{ "Delete {0} temporary files from {1} categories (about {2})? Locked, recent, or out-of-scope files will be kept.", new[] { "Supprimer {0} fichiers temporaires dans {1} catégories (environ {2}) ? Les fichiers verrouillés, récents ou hors des emplacements autorisés seront conservés.", "¿Eliminar {0} archivos temporales de {1} categorías (unos {2})? Se conservarán los archivos bloqueados, recientes o fuera de las ubicaciones permitidas.", "Eliminare {0} file temporanei da {1} categorie (circa {2})? I file bloccati, recenti o fuori dalle posizioni consentite verranno mantenuti.", "{0} temporäre Dateien aus {1} Kategorien löschen (etwa {2})? Gesperrte, aktuelle oder außerhalb der freigegebenen Speicherorte liegende Dateien bleiben erhalten.", "Eliminar {0} ficheiros temporários de {1} categorias (cerca de {2})? Os ficheiros bloqueados, recentes ou fora das localizações aprovadas serão mantidos." } }
                ,{ "Confirm cleanup", new[] { "Confirmer le nettoyage", "Confirmar limpieza", "Conferma pulizia", "Bereinigung bestätigen", "Confirmar limpeza" } }
                ,{ "Deleting the selected temporary files...", new[] { "Suppression des fichiers temporaires sélectionnés…", "Eliminando los archivos temporales seleccionados…", "Eliminazione dei file temporanei selezionati…", "Ausgewählte temporäre Dateien werden gelöscht…", "A eliminar os ficheiros temporários selecionados…" } }
                ,{ "Cleanup complete: {0} deleted · {1} freed · {2} kept.", new[] { "Nettoyage terminé : {0} supprimés · {1} libérés · {2} conservés.", "Limpieza completada: {0} eliminados · {1} liberados · {2} conservados.", "Pulizia completata: {0} eliminati · {1} liberati · {2} mantenuti.", "Bereinigung abgeschlossen: {0} gelöscht · {1} freigegeben · {2} beibehalten.", "Limpeza concluída: {0} eliminados · {1} libertados · {2} mantidos." } }
                ,{ "Other network adapters: ", new[] { "Autres adaptateurs réseau : ", "Otros adaptadores de red: ", "Altri adattatori di rete: ", "Weitere Netzwerkadapter: ", "Outros adaptadores de rede: " } }
                ,{ "Working set", new[] { "Mémoire résidente", "Memoria residente", "Set di lavoro", "Arbeitsspeicher", "Conjunto de trabalho" } }
                ,{ "Scanning temporary locations...", new[] { "Analyse des emplacements temporaires…", "Analizando ubicaciones temporales…", "Scansione delle posizioni temporanee…", "Temporäre Speicherorte werden gescannt…", "A analisar localizações temporárias…" } }
                ,{ "Scan complete: {0} files · {1}. Nothing was deleted.", new[] { "Analyse terminée : {0} fichiers · {1}. Aucun fichier n’a été supprimé.", "Análisis completado: {0} archivos · {1}. No se ha eliminado nada.", "Scansione completata: {0} file · {1}. Non è stato eliminato nulla.", "Scan abgeschlossen: {0} Dateien · {1}. Es wurde nichts gelöscht.", "Análise concluída: {0} ficheiros · {1}. Nada foi eliminado." } }
                ,{ "Close open browsers and rescan to include browser data.", new[] { "Fermez les navigateurs ouverts et relancez l’analyse pour inclure leurs données.", "Cierra los navegadores abiertos y vuelve a analizar para incluir sus datos.", "Chiudi i browser aperti e ripeti la scansione per includere i dati del browser.", "Schließen Sie offene Browser und starten Sie den Scan erneut, um Browserdaten einzubeziehen.", "Feche os browsers abertos e volte a analisar para incluir os respetivos dados." } }
                ,{ "Found files · ", new[] { "Fichiers trouvés · ", "Archivos encontrados · ", "File trovati · ", "Gefundene Dateien · ", "Ficheiros encontrados · " } }
                ,{ "… {0} more files", new[] { "… {0} fichiers supplémentaires", "… {0} archivos más", "… altri {0} file", "… {0} weitere Dateien", "… mais {0} ficheiros" } }
                ,{ "available", new[] { "disponible", "disponible", "disponibile", "verfügbar", "disponível" } }
                ,{ "total RAM", new[] { "RAM totale", "RAM total", "RAM totale", "gesamter RAM", "RAM total" } }
                ,{ "In use: ", new[] { "Utilisée : ", "En uso: ", "In uso: ", "In Verwendung: ", "Em utilização: " } }
                ,{ "Windows could not read memory status.", new[] { "Windows n’a pas pu lire l’état de la mémoire.", "Windows no pudo leer el estado de la memoria.", "Windows non è riuscito a leggere lo stato della memoria.", "Windows konnte den Speicherstatus nicht lesen.", "O Windows não conseguiu ler o estado da memória." } }
                ,{ "Memoria disponibile include pagini cache pe care Windows le poate reutiliza fără scriere pe disc.", new[] { "La mémoire disponible inclut les pages en cache que Windows peut réutiliser sans écrire sur le disque.", "La memoria disponible incluye páginas en caché que Windows puede reutilizar sin escribir en el disco.", "La memoria disponibile include pagine cache che Windows può riutilizzare senza scrivere sul disco.", "Der verfügbare Speicher umfasst zwischengespeicherte Seiten, die Windows ohne Schreibzugriff auf den Datenträger wiederverwenden kann.", "A memória disponível inclui páginas em cache que o Windows pode reutilizar sem escrever no disco." } }
                ,{ "Available memory includes cached pages Windows can reuse without writing them to disk.", new[] { "La mémoire disponible inclut les pages en cache que Windows peut réutiliser sans écrire sur le disque.", "La memoria disponible incluye páginas en caché que Windows puede reutilizar sin escribir en el disco.", "La memoria disponibile include pagine cache che Windows può riutilizzare senza scrivere sul disco.", "Der verfügbare Speicher umfasst zwischengespeicherte Seiten, die Windows ohne Schreibzugriff auf den Datenträger wiederverwenden kann.", "A memória disponível inclui páginas em cache que o Windows pode reutilizar sem escrever no disco." } }
                ,{ "This process has no safely closable app window or is protected by Windows.", new[] { "Ce processus n’a aucune fenêtre d’application pouvant être fermée en toute sécurité ou il est protégé par Windows.", "Este proceso no tiene una ventana de aplicación que pueda cerrarse de forma segura o está protegido por Windows.", "Questo processo non ha una finestra applicativa chiudibile in sicurezza oppure è protetto da Windows.", "Dieser Prozess hat kein sicher schließbares Anwendungsfenster oder wird von Windows geschützt.", "Este processo não tem uma janela de aplicação que possa ser fechada em segurança ou está protegido pelo Windows." } }
            }; }
        }
    }
}


