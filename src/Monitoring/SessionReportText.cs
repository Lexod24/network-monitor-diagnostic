using System;
using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal sealed class SessionReportText
    {
        private readonly MonitoringSession session;
        internal string Explanation;
        internal string Provider;
        internal string FailureDetails;
        internal bool Attempted;
        internal bool Failed;
        internal AppLanguage Language = AppLanguage.English;

        internal SessionReportText(MonitoringSession session) { this.session = session; }

        internal string BuildLocalizedReport(IList<Sample> values, AppLanguage language)
        {
            string report = BuildLocalizedLocalReport(values, language);
            if (Attempted)
            {
                if (Failed)
                    report += Environment.NewLine + Localization.Get(language, "AIFailedPrefix") +
                        (String.IsNullOrWhiteSpace(FailureDetails) ? String.Empty : Environment.NewLine + FailureDetails);
                else if (!String.IsNullOrWhiteSpace(Explanation))
                {
                    report += Environment.NewLine + Localization.Get(language, "AIExplanationHeader") + " (" + Provider + ")";
                    if (Language != language)
                        report += " " + Localization.Format(language, "AIExplanationLanguageNote", Localization.Get(Language, Language == AppLanguage.Romanian ? "Romanian" : "English"));
                    report += Environment.NewLine + Explanation;
                }
            }
            else report += Environment.NewLine + Localization.Get(language, "AIDataNotice");
            return report;
        }

        internal string BuildLocalizedLocalReport(IList<Sample> values, AppLanguage language)
        {
            string report = DiagnosticEngine.Analyze(values, language);
            List<LoadLatencySessionMarker> markers;
            bool truncated;
            markers = session.Markers(out truncated);
            if (truncated)
                report += Environment.NewLine + Environment.NewLine + Localization.Pair(language,
                    "Only about the most recent 24 hours are included in this report; the complete CSV log remains available.",
                    "Raportul include doar ultimele 24 de ore; jurnalul CSV complet rămâne disponibil.");
            string loadTimeline = LoadLatencyTestPolicy.FormatTimeline(markers, language);
            if (!String.IsNullOrEmpty(loadTimeline)) report += Environment.NewLine + Environment.NewLine + loadTimeline;
            return report;
        }

        internal string PanelText(AppLanguage language, bool aiAnalysisInProgress)
        {
            if (aiAnalysisInProgress)
                return Localization.Get(language, "AIAnalyzingStatus");
            else if (Failed)
                return Localization.Get(language, "AIFailedPrefix") +
                    (String.IsNullOrWhiteSpace(FailureDetails) ? String.Empty : Environment.NewLine + FailureDetails);
            else
            {
                string text = Explanation ?? String.Empty;
                if (!String.IsNullOrWhiteSpace(text) && Language != language)
                    text += Environment.NewLine + Environment.NewLine + Localization.Format(language, "AIExplanationLanguageNote", Localization.Get(Language, Language == AppLanguage.Romanian ? "Romanian" : "English"));
                return text;
            }
        }
    }
}
