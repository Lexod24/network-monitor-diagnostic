using System;
using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal sealed class WindowsAnalysisClient : IAnalysisClient
    {
        public AiProvider LoadProvider() { return AiProviderClient.Load().Provider; }
        public bool Connected { get { return ChatGptPlanClient.IsConnected; } }
        public bool Configured { get { return AiProviderClient.IsConfigured; } }
        public string Connect() { return ChatGptPlanClient.Connect(); }
        public void Disconnect() { ChatGptPlanClient.Disconnect(); }
        public string ChatExplanation(IList<Sample> samples, AppLanguage language)
        {
            return ChatGptPlanClient.Explain(samples, language);
        }
        public string AlternativeExplanation(IList<Sample> samples, AppLanguage language)
        {
            return AiProviderClient.Explain(samples, language);
        }
    }
}
