using F4SharedMem;
using System;
using System.Diagnostics;

namespace FalconBMSArduinoConnector.Sim.DcsBios
{
    /// <summary>
    /// DCS World backend. Listens to the DCS-BIOS export stream and projects the F-16C cockpit
    /// onto <see cref="FlightData"/>, so the rest of FBAC cannot tell which sim it is talking to.
    ///
    /// Only the F-16C is supported: FBAC's serial command set is the BMS F-16 layout, and there is
    /// no sensible way to express an A-10C or an F/A-18C through it. Any other module is reported
    /// as unsupported rather than silently producing a dark panel.
    /// </summary>
    internal sealed class DcsBiosSimSource : ISimSource
    {
        /// <summary>A mission is considered live while frames keep arriving.</summary>
        private static readonly TimeSpan FrameTimeout = TimeSpan.FromSeconds(2);

        /// <summary>What DCS-BIOS publishes in _ACFT_NAME outside a mission.</summary>
        private const string NoAircraft = "NONE";

        private readonly ExportStreamParser _parser = new ExportStreamParser();
        private readonly ControlReference _reference = new ControlReference();
        private readonly DcsBiosClient _client;

        private string _aircraft = string.Empty;
        private bool _started;

        public DcsBiosSimSource()
        {
            _client = new DcsBiosClient(_parser);
            _parser.FrameComplete += OnFrameComplete;
        }

        public string DisplayName => "DCS World";
        public bool IsRunning { get; private set; }
        public string ProcessName { get; private set; } = "N/A";
        public string VersionString { get; private set; } = "N/A";
        public string StateText { get; private set; } = "Not Running";

        public void Start()
        {
            if (_started) return;
            _started = true;

            _reference.Load(F16CMapping.ModuleFile, F16CMapping.CommonDataFile, F16CMapping.MetadataFile);
            if (!_reference.IsLoaded)
                Debug.WriteLine("DCS-BIOS control reference unavailable: " + _reference.LoadError);

            _client.Start();
        }

        public void Stop()
        {
            if (!_started) return;
            _started = false;

            _client.Stop();
            _parser.Clear();
            _aircraft = string.Empty;
            IsRunning = false;
            StateText = "Not Running";
        }

        private void OnFrameComplete()
        {
            _client.NoteFrame();

            // _ACFT_NAME is published by the MetadataStart module at mission start and blanked at
            // mission end, which is the only reliable in-flight signal DCS-BIOS gives us. It is
            // read here, at the frame boundary, because a string write can be split across frames.
            if (_reference.TryGetString(F16CMapping.AircraftNameIdentifier, out BiosOutput o))
                _aircraft = _parser.ReadString(o.Address, o.MaxLength).Trim();
        }

        public FlightData Poll()
        {
            ProcessName = IsDcsRunning() ? "DCS" : "N/A";

            if (!_started || !_client.IsListening)
            {
                IsRunning = false;
                VersionString = "N/A";
                StateText = _client.LastError ?? "Listener stopped";
                return null;
            }

            if (!_reference.IsLoaded)
            {
                IsRunning = false;
                VersionString = "N/A";
                StateText = _reference.LoadError ?? "DCS-BIOS not installed";
                return null;
            }

            if (_client.SinceLastFrame > FrameTimeout)
            {
                IsRunning = false;
                VersionString = "N/A";
                StateText = ProcessName == "DCS" ? "Waiting for DCS-BIOS export" : "Not Running";
                return null;
            }

            IsRunning = true;
            VersionString = "DCS-BIOS";

            string aircraft = _aircraft;

            // Outside a mission DCS-BIOS publishes the literal string "NONE", not an empty one.
            if (string.IsNullOrEmpty(aircraft) ||
                string.Equals(aircraft, NoAircraft, StringComparison.OrdinalIgnoreCase))
            {
                StateText = "Not in 3D";
                // Still publish a zeroed frame so the panel blanks rather than freezing on the
                // last cockpit state from the previous mission.
                return F16CMapping.Project(_reference, _parser, inFlight: false);
            }

            // Matched by module, not by name: every F-16D and F-16I variant is driven by the
            // F-16C_50 module and works with this mapping.
            if (!_reference.AircraftUsesModule(aircraft, F16CMapping.AircraftName))
            {
                StateText = "Unsupported aircraft: " + aircraft;
                return null;
            }

            StateText = "Flying";
            return F16CMapping.Project(_reference, _parser, inFlight: true);
        }

        private static bool IsDcsRunning()
        {
            // Matches FalconConnector.IsProcessRunning: the handles have to be released or the
            // 50 ms tick leaks them.
            var processes = Process.GetProcessesByName("DCS");
            foreach (var p in processes) p.Dispose();
            return processes.Length > 0;
        }
    }
}
