using System;

namespace NetworkMonitorApp
{
    internal interface IRouteProbe
    {
        string Target { get; }
        string Run(AppLanguage language);
    }

    internal sealed class WindowsRouteProbe : IRouteProbe
    {
        public string Target { get { return RouteTrace.SelectedTarget; } }
        public string Run(AppLanguage language) { return RouteTrace.Run(language); }
    }
}
