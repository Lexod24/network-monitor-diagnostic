using System;
using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal sealed class PlanExplanation
    {
        private readonly PlanSession session;
        private readonly IPlanHttp http;

        internal PlanExplanation(PlanSession session, IPlanHttp http)
        {
            this.session = session;
            this.http = http;
        }

        internal string Explain(IList<Sample> samples, AppLanguage language)
        {
            ChatGptCredentials credentials = session.GetFreshCredentials();
            if (credentials == null) throw new InvalidOperationException("Connect with ChatGPT to enable AI explanations.");
            string summary = PlanSummary.BuildAggregatedSummary(samples, language);
            string model = http.GetFirstAvailableModel(credentials.AccessToken);
            Dictionary<string, object> developerMessage = new Dictionary<string, object>();
            developerMessage["role"] = "developer";
            developerMessage["content"] = language == AppLanguage.Romanian
                ? "Interpreteaza numai sumarul agregat de masuratori furnizat. Nu inventa valori, teste sau cauze. Lipsa unui raspuns ICMP nu dovedeste pierderea traficului; un singur endpoint esuat nu dovedeste o cadere generala. Distingi IPv4 de IPv6, probele partiale, portalul/proxy-ul suspectat si faptele de ipoteze. Explica incertitudinea, indica probele si propune cel mult trei pasi practici. Nu afirma defectiunea ISP-ului sau hardware-ului fara dovezi. Raspunde clar pentru un utilizator fara experienta tehnica."
                : "Interpret only the aggregated measurements provided. Do not invent values, tests, or causes. An ICMP non-response does not prove packet loss; one failed endpoint does not prove a general outage. Distinguish IPv4 from IPv6, partial probe results, suspected portal/proxy behavior, and measured facts from hypotheses. Explain uncertainty, identify supporting evidence, and give up to three practical next steps. Do not claim an ISP or hardware fault without evidence. Answer clearly for a non-technical user.";
            Dictionary<string, object> userMessage = new Dictionary<string, object>();
            userMessage["role"] = "user";
            userMessage["content"] = summary;
            Dictionary<string, object> requestBody = CreateResponsesPayload(model, developerMessage, userMessage);
            return http.PostResponses(credentials.AccessToken, requestBody);
        }

        internal static Dictionary<string, object> CreateResponsesPayload(string model, Dictionary<string, object> developerMessage, Dictionary<string, object> userMessage)
        {
            Dictionary<string, object> requestBody = new Dictionary<string, object>();
            requestBody["model"] = model;
            requestBody["input"] = new object[] { developerMessage, userMessage };
            requestBody["store"] = false;
            requestBody["stream"] = true;
            return requestBody;
        }
    }
}
