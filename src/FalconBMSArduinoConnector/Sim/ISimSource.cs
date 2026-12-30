using F4SharedMem;

namespace FalconBMSArduinoConnector.Sim
{
    /// <summary>
    /// A source of flight data. <see cref="FlightData"/> stays the canonical internal model for
    /// every backend, so the serial payload builder, the Data panel views and both UI catalogs
    /// work unchanged regardless of which sim is feeding them.
    /// </summary>
    internal interface ISimSource
    {
        /// <summary>Name shown in the settings selector, e.g. "Falcon BMS".</summary>
        string DisplayName { get; }

        /// <summary>Set by <see cref="Poll"/>. True when the sim is running and reachable.</summary>
        bool IsRunning { get; }

        /// <summary>Set by <see cref="Poll"/>. Shown in the Process status label.</summary>
        string ProcessName { get; }

        /// <summary>Set by <see cref="Poll"/>. Shown in the Version status label.</summary>
        string VersionString { get; }

        /// <summary>Set by <see cref="Poll"/>. Shown in the Status label, e.g. "Flying".</summary>
        string StateText { get; }

        /// <summary>
        /// Samples the sim once, refreshing the status properties above, and returns the snapshot
        /// (null when there is no data). Call exactly once per UI tick; the status properties are
        /// only meaningful after it has run. Taking one sample per tick rather than per reader is
        /// what lets several Arduino tabs share a single read.
        /// </summary>
        FlightData Poll();

        /// <summary>Opens whatever the source needs (sockets, threads). Safe to call twice.</summary>
        void Start();

        /// <summary>Releases everything <see cref="Start"/> opened. Safe to call twice.</summary>
        void Stop();
    }
}
