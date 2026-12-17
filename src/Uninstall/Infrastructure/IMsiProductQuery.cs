namespace NetworkMonitorApp
{
    internal enum MsiProductState { Installed, Absent, Advertised, Ambiguous, AccessDenied, Unknown }

    internal interface IMsiProductQuery
    {
        MsiProductState Query(ApplicationIdentity target);
    }

    internal interface IMsiApi
    {
        uint Enumerate(uint index, out string product, out uint context);
        int State(string product);
        uint Info(string product, uint context, out string state);
    }
}
