using F4SharedMem;

namespace FalconBMSArduinoConnector.Sim
{
    /// <summary>
    /// The single hand-off point between the UI tick, which samples the active sim once per
    /// 50 ms, and the serial threads, which used to each open their own shared-memory reader and
    /// pull on the wire thread.
    ///
    /// A published snapshot is treated as immutable, so the reference assignment is the whole of
    /// the synchronisation: a reader sees either the previous frame or the next one, never a
    /// half-written mixture of the two.
    /// </summary>
    internal static class SnapshotProvider
    {
        private static volatile FlightData _current;

        /// <summary>The most recent snapshot, or null when no sim is running or has no data.</summary>
        public static FlightData Current => _current;

        /// <summary>Publishes a snapshot. Pass null to signal "no data"; the serial path then
        /// falls back to its zero-filled reply of the correct length.</summary>
        public static void Publish(FlightData data) => _current = data;
    }
}
