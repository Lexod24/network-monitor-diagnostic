using System;
using System.Collections.Generic;
using System.Linq;

namespace NetworkMonitorApp
{
    internal sealed class RouteSummary
    {
        internal readonly List<RouteTraceHop> Hops;
        internal readonly string Target;
        internal readonly string Summary;
        internal readonly bool ReachedTarget;
        internal readonly bool AnyResponse;

        internal RouteSummary(string result, AppLanguage language, IRouteProbe probe)
        {
            Hops = RouteTrace.ParseHops(result);
            Target = probe.Target;
            Summary = RouteTrace.Summarize(Hops, Target, language);
            ReachedTarget = Hops.Count > 0 && Hops[Hops.Count - 1].Responded &&
                !String.IsNullOrWhiteSpace(Hops[Hops.Count - 1].Address) &&
                Hops[Hops.Count - 1].Address.IndexOf(Target, StringComparison.OrdinalIgnoreCase) >= 0;
            AnyResponse = Hops.Any(delegate(RouteTraceHop hop) { return hop.Responded; });
        }
    }
}
