using System;
using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal interface IAnalysisClient
    {
        AiProvider LoadProvider();
        bool Connected { get; }
        bool Configured { get; }
        string Connect();
        void Disconnect();
        string ChatExplanation(IList<Sample> samples, AppLanguage language);
        string AlternativeExplanation(IList<Sample> samples, AppLanguage language);
    }

    internal sealed class SessionAnalysis
    {
        private readonly IAnalysisClient client;
        private readonly AiProvider provider;
        private readonly bool explainWithChatGpt;
        private readonly bool explainWithAlternative;
        internal bool Attempted { get { return explainWithAlternative || explainWithChatGpt; } }
        internal string Explanation { get; private set; }
        internal string FailureDetails { get; private set; }
        internal bool Failed { get; private set; }
        internal string ProviderName { get; private set; }

        internal static string Status(IAnalysisClient client)
        {
            if (client.Configured) return "AIProviderReady";
            return client.Connected ? "AIConnectedStatus" : "AINotConnectedStatus";
        }

        internal SessionAnalysis(IAnalysisClient client)
        {
            this.client = client;
            provider = client.LoadProvider();
            explainWithAlternative = provider != AiProvider.None;
            explainWithChatGpt = !explainWithAlternative && client.Connected;
        }

        internal string Run(List<Sample> copy, AppLanguage reportLanguage, string report)
        {
            if (explainWithChatGpt || explainWithAlternative)
            {
                try
                {
                    Explanation = explainWithChatGpt ? client.ChatExplanation(copy, reportLanguage) : client.AlternativeExplanation(copy, reportLanguage);
                    ProviderName = explainWithChatGpt ? "ChatGPT" : provider.ToString();
                    report += Environment.NewLine + Localization.Format(reportLanguage, "AIExplanationHeader") + " (" + ProviderName + ")" + Environment.NewLine + Explanation;
                }
                catch (Exception error)
                {
                    Failed = true;
                    FailureDetails = error.Message;
                    report += Environment.NewLine + Localization.Get(reportLanguage, "AIFailedPrefix") + Environment.NewLine + FailureDetails;
                }
            }
            else
                report += Environment.NewLine + Localization.Get(reportLanguage, "AIDataNotice");
            return report;
        }
    }
}
