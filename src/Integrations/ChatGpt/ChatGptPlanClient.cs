using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal static class ChatGptPlanClient
    {
        private static readonly IPlanStore Store = new WindowsPlanStore();
        private static readonly IPlanHttp Http = new PlanHttp();
        private static readonly IPlanRuntime Runtime = new PlanRuntime();
        private static readonly PlanSession Session = new PlanSession(Store, Http, Runtime);

        public static bool IsConnected { get { return Session.LoadCredentials() != null; } }

        public static string Connect()
        {
            return new PlanSignIn(Session, Store, Http, Runtime).Connect(new PlanCallback());
        }

        public static string Disconnect() { return Session.Disconnect(); }

        public static string Explain(IList<Sample> samples, AppLanguage language)
        {
            return new PlanExplanation(Session, Http).Explain(samples, language);
        }

        internal static string CreateCodeChallenge(string verifier)
        {
            return PlanProtocol.CreateCodeChallenge(verifier);
        }

        internal static string ResolveIssuedClientId(string savedClientId, string pendingClientId, string callbackClientId)
        {
            return PlanProtocol.ResolveIssuedClientId(savedClientId, pendingClientId, callbackClientId);
        }

        internal static string BuildSignInFailureMessage(string oauthError, string requestStage, string httpStatus)
        {
            return PlanErrors.BuildSignInFailureMessage(oauthError, requestStage, httpStatus);
        }

        internal static string SanitizeRequestId(string value)
        {
            return PlanErrors.SanitizeRequestId(value);
        }

        internal static Dictionary<string, object> CreateResponsesPayload(string model, Dictionary<string, object> developerMessage, Dictionary<string, object> userMessage)
        {
            return PlanExplanation.CreateResponsesPayload(model, developerMessage, userMessage);
        }

        internal static string BuildAggregatedSummary(IList<Sample> samples, AppLanguage language)
        {
            return PlanSummary.BuildAggregatedSummary(samples, language);
        }

        internal static bool SelfTestLoopbackCallback()
        {
            return PlanCallback.SelfTestLoopbackCallback();
        }
    }
}
