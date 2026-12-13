using System;
using System.Collections.Generic;
using System.Linq;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private static void TestLocalizationRules(List<string> results)
        {
            Action<bool, string> check = (ok, name) => results.Add((ok ? "PASS" : "FAIL") + " | localization: " + name);
            string[] keys = ("AppTitle ApplicationSettings ConnectionAlertsEnabled ConnectionAlertsDetails " +
                "ConnectionAlertOutageTitle ConnectionAlertOutageBody ConnectionAlertRecoveredTitle " +
                "ConnectionAlertRecoveredBody Heading Language StartWithWindows CleanTemporaryFilesOnExit " +
                "CleanTemporaryFilesOnExitDetails English Romanian French Spanish Italian German Portuguese " +
                "Start StartingMonitoring Stop Restart Stopped Running Stopping AIDisconnecting IcmpNoReply " +
                "SessionAnalyzed ReportPreparing InitialMonitoringSummary ActiveMonitoringSummary " +
                "MonitoringSummary SessionStoppedSummary SessionReportReadySummary OpenLogs CopyReport " +
                "RouteTraceButton LoadButton LoadTitle LoadPreparing LoadRunning LoadCancel LoadStartButton " +
                "LoadDisclosureTitle LoadReady LoadNoData LoadConnecting LoadStartFailed LoadClose " +
                "LoadRuntimeUnavailable LoadProbeBusy LoadHeading LoadSubtitle LoadBaseline LoadDownload " +
                "LoadUpload LoadDownloadRate LoadUploadRate LoadStarting LoadLatencyPhase LoadDownloadPhase " +
                "LoadUploadPhase LoadFinished LoadFailed LoadCancelled LoadTimeout LoadOutcomeCompleted " +
                "LoadOutcomeFailed LoadOutcomeCancelled LoadOutcomeTimeout LoadOutcomeRunning " +
                "LoadOutcomeNotStarted LoadOutcomeUnavailable LoadTimelineHeading LoadTimelineStarted " +
                "LoadTimelineEnded LoadTimelineOutcome LoadTimelineExcluded RouteTraceConfirmTitle " +
                "RouteTraceConfirmPrompt RouteTraceRunning RouteTraceDialogTitle RouteTraceSubtitle " +
                "RouteTracePrivacyNote RouteTraceSummaryReached RouteTraceSummaryPartial " +
                "RouteTraceSummaryNoReplies RouteTraceSummaryUnavailable RouteTraceHopCount RouteTraceColumnHop " +
                "RouteTraceColumnProbe1 RouteTraceColumnProbe2 RouteTraceColumnProbe3 RouteTraceColumnAddress " +
                "RouteTraceColumnResponse RouteTraceResponded RouteTraceNoReply RouteTraceClose " +
                "RouteTraceRawDetails RouteTraceLocalFooter ContinueChatGPT AISettings LatencyChartTitle " +
                "LatencyChartGateway LatencyChartInternet LatencyChartEmpty DisconnectChatGPT AIConnected " +
                "AINotConnected AIProviderReady AISigningIn AIAnalyzing AIUnavailable NoSamples " +
                "InitialDiagnosis Footer MetricWifi MetricSignal MetricGateway MetricInternet MetricDns " +
                "MetricDownload MetricUpload NoValue Connected Disconnected Unavailable Degraded OK " +
                "OutageSuspected Events CollectWindowsEventsPrompt State Time GridWiFi GridSignal GridGateway " +
                "GridInternet GridTargets GridDNS DiagnosisGroup ReportTitle ReportTitleAI Interval SampleCount " +
                "NominalFrequency Averages Findings NextSteps NoAnomalies Limitations AIDataNotice " +
                "WindowsEventAccessNotConsented WindowsEventAccessDenied WindowsEventAccessUnavailable " +
                "WindowsEventAccessReadable AIConsentTitle AIConnectSuccess AIConnectFailure " +
                "AIDisconnectSuccess AIProviderSaveError AIExplanationError RouteTraceError OpenLogsError " +
                "HeaderSubtitle ViewTitle SpeedTab SystemTab MemoryTab CleanupTab SystemHealthTitle " +
                "SystemHealthSubtitle PerformanceWidgetOpen PerformanceWidgetTitle PerformanceWidgetPin " +
                "PerformanceWidgetPinned WidgetGameBoosterActive WidgetGameBoosterInactive HistoryOpen " +
                "HistoryTitle HistorySubtitle HistoryBack HistoryRefresh HistoryLoading HistorySummary " +
                "HistorySkippedFiles HistoryFolderUnavailable HistoryEmpty HistoryCoverage HistoryAll " +
                "History24Hours History7Days History30Days HistoryDetails HistoryStart HistoryDuration " +
                "HistoryType HistoryStatus HistorySamples HistoryOutage HistoryDegraded HistoryPartial " +
                "HistoryRecovered HistoryUnconfirmed HistoryGap HistorySelect HistoryNoSelection " +
                "HistoryObservedAt HistoryGateway HistoryInternet HistoryDns HistoryWifi HistoryEvents " +
                "HistoryGapNote HistoryRecoveredNote HistoryUnconfirmedNote HistoryMinutes HistorySeconds " +
                "SystemProcessor SystemGraphics SystemStorage SystemConfiguration SystemUpdated SpeedHeading " +
                "SpeedSubtitle SpeedProvider SpeedLoad SpeedBack SpeedReload SpeedBrowser SpeedPrivacy " +
                "SpeedEmpty SpeedDisclosure SpeedDisclosureVodafone SpeedCheckingRuntime " +
                "SpeedRuntimeUnavailable SpeedRuntimeUnavailableShort SpeedFallbackReady SpeedLoading " +
                "SpeedProviderSelected SpeedPageLoaded SpeedPageFailed SpeedExternalNavigationBlocked " +
                "SpeedPopupBlocked SpeedOpenedBrowser SpeedBrowserError MonitorOverview MonitorDiagnosis " +
                "NetworkTab LatencyTab GameBoosterTab SettingsTab SettingsHeading SettingsSubtitle " +
                "SettingsActionsTitle NetworkViewTitle Monitoring StoppedShort ConnectionStatus MetricHeading " +
                "MetricProbeNote MetricLatency MetricTargetsShort ActivityTitle Median NoSuccessfulSamples " +
                "Minimum Maximum Jitter P95 ReportSavedLocally WindowsTraceUnavailable WindowsTraceTimeout " +
                "WindowsTraceEmpty UpdateAvailableTitle UpdateOfferVersion UpdateInstall UpdateLater " +
                "UpdateAvailablePrompt UpdateProgressTitle UpdateDownloading UpdateVerifying UpdateRestarting " +
                "UpdateFailureTitle UpdateFailed UpdateUnavailable UpdateDuringMonitoring AIConsentPrompt " +
                "AIConnectedStatus AINotConnectedStatus AIAnalyzingStatus AIFailedPrefix AIExplanationHeader " +
                "AIExplanationLanguageNote AIRevocationNote ProbeError").Split(' ');
            string[] events = ("WiFiDisconnected WeakWiFiSignal GatewayUnreachable InternetTargetDisagreement " +
                "IPv6TargetDisagreement IPv6OnlyReachable CaptivePortalSuspected ActiveRouteChanged " +
                "ICMPUnavailableHTTPSOk InternetOutage InternetOutageSuspected DNSFailure DNSProbeDisagreement " +
                "GatewayLatencySpike InternetLatencySpike HTTPSLatencySpike HTTPSProbeDisagreement " +
                "WifiAccessPointChanged WindowsWifiConnected WindowsWifiDisconnected WindowsWifiConnectFailed " +
                "WindowsDnsTimeout WindowsDhcpIssue WindowsInterfaceDisconnected WindowsInterfaceConnected " +
                "WindowsAdapterReset WindowsEventAccessNotConsented WindowsEventAccessDenied " +
                "WindowsEventAccessUnavailable WindowsEventAccessReadable ProbeError").Split(' ');
            string[] statuses = ("Connected Disconnected Unavailable NoGateway OK Degraded Outage OutageSuspected AllFailed " +
                "Partial Success NotChecked NotNeeded TimedOut Timeout Failed").Split(' ');
            var en = AppLanguage.English;
            var ro = AppLanguage.Romanian;
            var fr = AppLanguage.French;
            string[] cultures = { "en-US", "ro-RO", "fr-FR", "es-ES", "it-IT", "de-DE", "pt-PT" };
            string[] languages = { "Language:", "Limba:", "Langue :", "Idioma:", "Lingua:", "Sprache:", "Idioma:" };
            string[] select = { "Select all", "Selectează tot", "Tout sélectionner", "Seleccionar todo",
                "Seleziona tutto", "Alles auswählen", "Selecionar tudo" };
            check(Object.ReferenceEquals(KeyTranslations.Translations, KeyTranslations.Translations), "Reuse key dictionary");
            check(Object.ReferenceEquals(TextTranslations.EnglishTextTranslations, TextTranslations.EnglishTextTranslations), "Reuse text dictionary");
            check(NetworkTranslations.Labels.Values.All(row => row.Length == 5 && row.All(x => !String.IsNullOrWhiteSpace(x))), "Network translation columns");
            string[] timeoutLabels = { "Délai dépassé", "Tiempo de espera agotado", "Tempo scaduto", "Zeitüberschreitung", "Tempo limite excedido" };
            for (int i = 0; i < timeoutLabels.Length; i++)
            {
                AppLanguage lang = (AppLanguage)((int)fr + i);
                check(events.All(code => Localization.Event(lang, code) != Localization.Event(en, code)
                    && Localization.Event(lang, code) != code), lang + " network events");
                check(statuses.All(code => code == "OK" || (Localization.Status(lang, code) != Localization.Status(en, code)
                    && Localization.Status(lang, code) != code)), lang + " network statuses");
                check(Localization.Status(lang, "Timeout") == timeoutLabels[i] && Localization.Status(lang, "TimedOut") == timeoutLabels[i], lang + " timeout");
                check(Localization.Event(lang, "WindowsDnsTimeout:003") == Localization.Event(lang, "WindowsDnsTimeout") + " ×3", lang + " event count");
                check(Localization.Event(lang, "Connected") == "Connected" && Localization.Status(lang, "DNSFailure") == "DNSFailure", lang + " unknown codes");
            }
            foreach (AppLanguage language in Enum.GetValues(typeof(AppLanguage)))
            {
                check(Localization.CultureFor(language).Name == cultures[(int)language], language + " culture");
                check(Localization.Get(language, "Language") == languages[(int)language], language + " keyed label");
                check(Localization.Pair(language, select[0], select[1]) == select[(int)language], language + " paired label");
                check(Localization.Text(language, select[0]) == (language == ro ? select[0] : select[(int)language]),
                    language + " English source lookup");
            }
            check(keys.All(key => !String.IsNullOrEmpty(Localization.Get(en, key)) &&
                !String.IsNullOrEmpty(Localization.Get(ro, key)) &&
                (Localization.Get(en, key) != key || Localization.Get(ro, key) != key || key == "OK" || Enum.GetNames(typeof(AppLanguage)).Contains(key))),
                "primary key inventory");
            check(KeyTranslations.Translations.Values.All(row => row.Length == 5), "key translation columns");
            check(TextTranslations.EnglishTextTranslations.Values.All(row => row.Length == 5), "text translation columns");
            check(Localization.Get(fr, "AppTitle") == "Network & System Monitor", "missing translation uses English");
            check(Localization.Get(ro, "unknown-key") == "unknown-key" && Localization.Get(fr, "unknown-key") == "unknown-key",
                "unknown key fallback");
            check(Localization.Get(fr, "language") == "language", "case-sensitive keys");
            check(Localization.Pair(fr, "unknown text", "other") == "unknown text"
                && Localization.Text(fr, "unknown text") == "unknown text", "unknown English text");
            check(Localization.Format(ro, "UpdateOfferVersion", "test") == "Versiunea test", "version format");
            check(Localization.Format(en, "AIExplanationLanguageNote", "test") == "(generated in test)", "language note");
            check(Localization.Format(fr, "{0:N1}", 1.5) == "1,5", "culture-specific number");
            check(Localization.Get(en, "LoadTitle") == "Latency under load" &&
                Localization.Get(ro, "LoadTitle") == "Latență sub sarcină", "load labels");
            check(events.All(code => Localization.Event(en, code) != code && Localization.Event(ro, code) != code),
                "known network events");
            check(Localization.Event(en, "WindowsDnsTimeout:003") == "Windows log: DNS timeout ×3", "numeric count");
            check(Localization.Event(ro, "WindowsDnsTimeout:2") == "Jurnal Windows: timeout DNS ×2", "Romanian count");
            check(Localization.Event(en, "unknown:2") == "unknown" && Localization.Event(en, "unknown:x") == "unknown:x",
                "unknown event suffix handling");
            check(Localization.Event(en, "unknown:2147483648") == "unknown:2147483648", "overflow count");
            check(Localization.Event(en, null) == null && Localization.Status(en, null) == null, "null codes");
            check(statuses.All(code => !String.IsNullOrEmpty(Localization.Status(en, code)) &&
                !String.IsNullOrEmpty(Localization.Status(ro, code))), "status inventory");
            check(Localization.Status(fr, "NoGateway") == Localization.Get(fr, "Unavailable"), "gateway fallback");
            check(Localization.Status(ro, "TimedOut") == Localization.Status(ro, "Timeout"), "timeout aliases");
            check(Localization.Status(en, "unknown") == "unknown", "unknown status");
        }
    }
}
