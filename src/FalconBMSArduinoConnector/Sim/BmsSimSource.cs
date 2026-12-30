using F4SharedMem;

namespace FalconBMSArduinoConnector.Sim
{
    /// <summary>
    /// Falcon BMS backend: a thin adapter over the existing <see cref="FalconConnector"/>.
    /// All of the behaviour lives in that class; this only fixes the call order and caches the
    /// status strings so the UI reads them instead of re-querying shared memory per label.
    /// </summary>
    internal sealed class BmsSimSource : ISimSource
    {
        private readonly FalconConnector _falcon = new FalconConnector();

        public string DisplayName => "Falcon BMS";
        public bool IsRunning { get; private set; }
        public string ProcessName { get; private set; } = "N/A";
        public string VersionString { get; private set; } = "N/A";
        public string StateText { get; private set; } = "Not Running";

        // Shared memory needs no setup or teardown; the reader is created with the connector.
        public void Start() { }
        public void Stop() { }

        public FlightData Poll()
        {
            // isFalconRunning() sets the internal flag that GetFalconVersion() reads, so it has
            // to run first. Keeping that ordering here is the reason the form no longer calls
            // FalconConnector directly.
            IsRunning = _falcon.isFalconRunning();
            ProcessName = _falcon.GetFalconProcessName();

            if (!IsRunning)
            {
                VersionString = "N/A";
                StateText = "Not Running";
                return null;
            }

            FlightData fd = _falcon.GetFlightData();
            if (fd == null)
            {
                VersionString = "N/A";
                StateText = "No data available";
                return null;
            }

            VersionString = _falcon.GetFalconVersion(fd);
            StateText = _falcon.GetFlyingState(fd);
            return fd;
        }
    }
}
