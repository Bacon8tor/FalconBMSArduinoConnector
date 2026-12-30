using F4SharedMem;
using F4SharedMem.Headers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FalconBMSArduinoConnector.Sim.DcsBios
{
    /// <summary>
    /// Maps the DCS <c>F-16C_50</c> module onto the BMS <see cref="FlightData"/> layout.
    ///
    /// This is the whole point of the DCS backend: DCS-BIOS happens to publish almost exactly the
    /// set of lamps, ECM programs and DED lines that FBAC's serial protocol already carries, so
    /// projecting one onto the other lets an unmodified FBAC Arduino sketch drive the same
    /// physical panel from either sim.
    ///
    /// Everything is keyed by control identifier and resolved through
    /// <see cref="ControlReference"/>; nothing here may contain a literal address.
    /// </summary>
    internal static class F16CMapping
    {
        public const string AircraftName = "F-16C_50";
        public const string ModuleFile = "F-16C_50.json";
        public const string CommonDataFile = "CommonData.json";
        public const string MetadataFile = "MetadataStart.json";
        public const string AircraftNameIdentifier = "_ACFT_NAME";

        private const int EcmPrograms = 5;   // BMS MAX_ECM_PROGRAMS, matches ArduinoConnector.EcmCount

        /// <summary>
        /// One BMS lamp bit and the DCS control that drives it. Several identifiers may be given,
        /// newest first: DCS-BIOS has renamed and split lamps between releases, and trying each in
        /// turn lets one table serve both vintages of the control reference.
        /// </summary>
        private struct Lamp
        {
            public readonly uint Bit;
            public readonly string[] Identifiers;

            public Lamp(uint bit, string[] identifiers)
            {
                Bit = bit;
                Identifiers = identifiers;
            }
        }

        /// <summary>A DCS gauge and the BMS field it feeds, with its real-world full-scale value.</summary>
        private struct Gauge
        {
            public readonly string Identifier;
            public readonly float FullScale;
            public readonly Action<FlightData, float> Set;

            public Gauge(string identifier, float fullScale, Action<FlightData, float> set)
            {
                Identifier = identifier;
                FullScale = fullScale;
                Set = set;
            }
        }

        private static Lamp L(LightBits bit, params string[] ids) => new Lamp((uint)bit, ids);
        private static Lamp L(LightBits2 bit, params string[] ids) => new Lamp((uint)bit, ids);
        private static Lamp L(LightBits3 bit, params string[] ids) => new Lamp(Convert.ToUInt32(bit), ids);

        private static readonly Lamp[] LightBitsLamps =
        {
            L(LightBits.MasterCaution,  "LIGHT_MASTER_CAUTION"),
            L(LightBits.TF,             "LIGHT_TF_FAIL"),
            L(LightBits.OXY_BROW,       "LIGHT_OXY_LOW"),
            L(LightBits.EQUIP_HOT,      "LIGHT_EQUIP_HOT"),
            L(LightBits.ENG_FIRE,       "LIGHT_ENG_FIRE"),
            L(LightBits.CONFIG,         "LIGHT_STORES_CONFIG"),
            L(LightBits.HYD,            "LIGHT_HYD_OIL_PRESS"),
            L(LightBits.FLCS,           "LIGHT_FLCS"),
            L(LightBits.CAN,            "LIGHT_CANOPY"),
            L(LightBits.T_L_CFG,        "LIGHT_TO_LDG_CONFIG"),
            L(LightBits.AOAAbove,       "LIGHT_AOA_UP"),
            L(LightBits.AOAOn,          "LIGHT_AOA_MID"),
            L(LightBits.AOABelow,       "LIGHT_AOA_DN"),
            L(LightBits.RefuelRDY,      "LIGHT_RDY"),
            L(LightBits.RefuelAR,       "LIGHT_AR_NWS"),
            L(LightBits.RefuelDSC,      "LIGHT_DISC"),
            L(LightBits.FltControlSys,  "LIGHT_FLCS_FAULT"),
            L(LightBits.EngineFault,    "LIGHT_ENGINE_FAULT"),
            L(LightBits.Overheat,       "LIGHT_OVERHEAT"),
            L(LightBits.FuelLow,        "LIGHT_FWD_FUEL_LOW"),
            L(LightBits.Avionics,       "LIGHT_AVIONICS_FAULT"),
            L(LightBits.RadarAlt,       "LIGHT_RADAR_ALT"),
            L(LightBits.IFF,            "LIGHT_IFF"),
            // The bare caution-panel ECM lamp only exists in newer control references; older
            // ones publish just the ECM button lamps, so fall back to the panel's A lamp.
            L(LightBits.ECM,            "LIGHT_ECM", "LIGHT_ECM_A"),
            L(LightBits.Hook,           "LIGHT_HOOK"),
            L(LightBits.NWSFail,        "LIGHT_NWS_FAIL"),
            L(LightBits.CabinPress,     "LIGHT_CABIN_PRESS"),
            // No DCS counterpart: ONGROUND, Flcs_ABCD, AutoPilotOn, TFR_STBY, LEFlaps.
        };

        private static readonly Lamp[] LightBits2Lamps =
        {
            L(LightBits2.HandOff,       "LIGHT_RWR_HANDOFF_UP"),
            L(LightBits2.Launch,        "LIGHT_RWR_MSL_LAUNCH"),
            L(LightBits2.PriMode,       "LIGHT_RWR_MODE_PRI"),
            L(LightBits2.Naval,         "LIGHT_RWR_SHIP_UNK"),
            // Newer references split the naval and unknown lamps; older ones have the one
            // combined SHIP/UNK lamp, which then drives both BMS bits.
            L(LightBits2.Unk,           "LIGHT_RWR_SHIP_U", "LIGHT_RWR_SHIP_UNK"),
            L(LightBits2.TgtSep,        "LIGHT_RWR_TGTSEP_UP"),
            L(LightBits2.Go,            "LIGHT_CMDS_GO"),
            L(LightBits2.NoGo,          "LIGHT_CMDS_NO_GO"),
            L(LightBits2.Degr,          "LIGHT_CMDS_DISP"),
            L(LightBits2.Rdy,           "LIGHT_CMDS_RDY"),
            L(LightBits2.AuxSrch,       "LIGHT_RWR_SEARCH"),
            L(LightBits2.AuxAct,        "LIGHT_RWR_ACTIVITY"),
            L(LightBits2.AuxLow,        "LIGHT_RWR_ALT_LOW"),
            L(LightBits2.AuxPwr,        "LIGHT_RWR_POWER"),
            L(LightBits2.EcmPwr,        "LIGHT_ECM_A"),
            L(LightBits2.EcmFail,       "LIGHT_ECM_F"),
            L(LightBits2.FwdFuelLow,    "LIGHT_FWD_FUEL_LOW"),
            L(LightBits2.AftFuelLow,    "LIGHT_AFT_FUEL_LOW"),
            L(LightBits2.EPUOn,         "LIGHT_EPU"),
            L(LightBits2.JFSOn,         "LIGHT_JFS_RUN"),
            L(LightBits2.SEC,           "LIGHT_SEC"),
            L(LightBits2.OXY_LOW,       "LIGHT_OXY_LOW"),
            L(LightBits2.PROBEHEAT,     "LIGHT_PROBE_HEAT"),
            L(LightBits2.SEAT_ARM,      "LIGHT_SEAT_NOT"),
            L(LightBits2.BUC,           "LIGHT_BUC"),
            L(LightBits2.FUEL_OIL_HOT,  "LIGHT_FUEL_OIL_HOT"),
            L(LightBits2.ANTI_SKID,     "LIGHT_ANTI_SKID"),
            L(LightBits2.ENGINE,        "LIGHT_ENGINE"),
            // No DCS counterpart: ChaffLo, FlareLo, TFR_ENGAGED, GEARHANDLE.
        };

        private static readonly Lamp[] LightBits3Lamps =
        {
            L(LightBits3.FlcsPmg,         "LIGHT_FLCS_PMG"),
            L(LightBits3.MainGen,         "LIGHT_MAIN_GEN"),
            L(LightBits3.StbyGen,         "LIGHT_STBY_GEN"),
            L(LightBits3.EpuGen,          "LIGHT_EPU_GEN"),
            L(LightBits3.EpuPmg,          "LIGHT_EPU_PMG"),
            L(LightBits3.ToFlcs,          "LIGHT_TO_FLCS"),
            L(LightBits3.FlcsRly,         "LIGHT_FLCS_RLY"),
            L(LightBits3.BatFail,         "LIGHT_ACFT_BATT_FAIL"),
            L(LightBits3.Hydrazine,       "LIGHT_HYDRAZN"),
            L(LightBits3.Air,             "LIGHT_AIR"),
            L(LightBits3.Elec_Fault,      "LIGHT_ELEC_SYS"),
            L(LightBits3.FlcsBitRun,      "LIGHT_FL_RUN"),
            L(LightBits3.FlcsBitFail,     "LIGHT_FL_FAIL"),
            L(LightBits3.DbuWarn,         "LIGHT_DBU_ON"),
            L(LightBits3.NoseGearDown,    "LIGHT_GEAR_N"),
            L(LightBits3.LeftGearDown,    "LIGHT_GEAR_L"),
            L(LightBits3.RightGearDown,   "LIGHT_GEAR_R"),
            L(LightBits3.cadc,            "LIGHT_CADC"),
            L(LightBits3.SysTest,         "LIGHT_FLCS_PWR_A"),
            L(LightBits3.ATF_Not_Engaged, "LIGHT_ATF_NOT"),
            L(LightBits3.Inlet_Icing,     "LIGHT_INLET_ICING"),
            // No DCS counterpart: OnGround, ParkBrakeOn, Power_Off, MCAnnounced, MLGWOW, NLGWOW,
            // Lef_Fault, and SpeedBrake (the BMS bit; the DCS indicator is read as a gauge below).
        };

        /// <summary>
        /// BMS lamps with no DCS-BIOS equivalent. Listed so the gap is visible in one place
        /// rather than being an accident of an incomplete table; these stay dark under DCS.
        /// </summary>
        public static readonly string[] UnmappedBmsLamps =
        {
            "LightBits.ONGROUND", "LightBits.Flcs_ABCD", "LightBits.AutoPilotOn", "LightBits.TFR_STBY",
            "LightBits.LEFlaps",
            "LightBits2.ChaffLo", "LightBits2.FlareLo", "LightBits2.TFR_ENGAGED", "LightBits2.GEARHANDLE",
            "LightBits3.OnGround", "LightBits3.ParkBrakeOn", "LightBits3.Power_Off", "LightBits3.MCAnnounced",
            "LightBits3.MLGWOW", "LightBits3.NLGWOW", "LightBits3.SpeedBrake", "LightBits3.Lef_Fault",
        };

        // Full-scale values are the real-world gauge ranges; DCS-BIOS reports a gauge as
        // 0..max_value from the JSON, so the two together convert back to engineering units.
        private static readonly Gauge[] Gauges =
        {
            new Gauge("ENGINE_TACHOMETER",     100f,   (f, v) => f.rpm = v),
            new Gauge("ENGINE_FTIT",          1200f,   (f, v) => f.ftit = v),
            new Gauge("ENGINE_NOZZLE_POSITION", 100f,  (f, v) => f.nozzlePos = v),
            new Gauge("ENGINE_OIL_PRESSURE",   100f,   (f, v) => f.oilPressure = v),
            new Gauge("SYSA_PRESSURE",        4000f,   (f, v) => f.hydPressureA = v),
            new Gauge("SYSB_PRESSURE",        4000f,   (f, v) => f.hydPressureB = v),
            new Gauge("SPEEDBRAKE_INDICATOR",    1f,   (f, v) => f.speedBrake = v),
            new Gauge("COCKPIT_ALITITUDE",   50000f,   (f, v) => f.cabinAlt = v),   // sic, DCS-BIOS spelling
            new Gauge("HYDRAZIN_VOLUME",       100f,   (f, v) => f.epuFuel = v),
            new Gauge("FUEL_AL",              5000f,   (f, v) => f.aft = v),
            new Gauge("FUEL_FR",              5000f,   (f, v) => f.fwd = v),
            new Gauge("LIGHT_INST_PNL",        255f,   (f, v) => f.instrLight = (byte)Clamp(v, 0f, 255f)),
        };

        // Identifiers that have been renamed between DCS-BIOS generations are listed newest
        // first and resolved by trying each in turn, so FBAC works against either vintage of the
        // control reference without the user having to match versions.
        private static readonly string[] DedTextNames = { "DED_L{0}", "DED_LINE_{0}" };
        private static readonly string[] DedFormatNames = { "DED_L{0}_FORMAT" };
        private static readonly string[] ChaffCountNames = { "CMDS_CH_AMOUNT", "CMDS_CH_Amount" };
        private static readonly string[] FlareCountNames = { "CMDS_FL_AMOUNT", "CMDS_FL_Amount" };
        private static readonly string[] UhfChannelNames = { "UHF_CHAN_DISP" };
        private static readonly string[] UhfFrequencyNames = { "UHF_FREQ_DISP" };

        /// <summary>
        /// Identifiers that did not resolve against the installed control reference. Populated by
        /// <see cref="Project"/> so a DCS-BIOS rename shows up in the UI instead of silently
        /// leaving a panel dark.
        /// </summary>
        public static IReadOnlyList<string> Unresolved => _unresolved;
        private static string[] _unresolved = new string[0];

        /// <summary>
        /// Builds a <see cref="FlightData"/> from the current export-stream state.
        /// </summary>
        public static FlightData Project(ControlReference reference, ExportStreamParser parser, bool inFlight)
        {
            var f = new FlightData();

            // A fresh FlightData leaves these null; the payload builder and the Data panel both
            // index into them, so they have to be allocated whether or not DCS fills them.
            f.DEDLines = BlankLines();
            f.Invert = BlankLines();
            f.PFLLines = BlankLines();      // DCS has no PFL
            f.PFLInvert = BlankLines();
            f.ecmBits = new uint[EcmPrograms];

            if (reference == null || !reference.IsLoaded)
                return f;

            var unresolved = new List<string>();

            f.lightBits = ReadLamps(reference, parser, LightBitsLamps, unresolved);
            f.lightBits2 = ReadLamps(reference, parser, LightBits2Lamps, unresolved);
            f.lightBits3 = ReadLamps(reference, parser, LightBits3Lamps, unresolved);

            ReadEcm(reference, parser, f, unresolved);
            ReadDed(reference, parser, f);
            ReadGauges(reference, parser, f, unresolved);
            ReadDrums(reference, parser, f);

            // Drives FbacCommand.SimStatus and the "Not in 3D" status text, the same way the BMS
            // path reads IntellivibeData. It is a struct behind a property, so it has to be
            // copied out, modified and assigned back.
            var intellivibe = f.IntellivibeData;
            intellivibe.In3D = inFlight;
            f.IntellivibeData = intellivibe;

            _unresolved = unresolved.ToArray();
            return f;
        }

        private static string[] BlankLines()
        {
            var lines = new string[DedTextCodec.LineCount];
            for (int i = 0; i < lines.Length; i++) lines[i] = string.Empty;
            return lines;
        }

        private static uint ReadLamps(ControlReference reference, ExportStreamParser parser,
                                      Lamp[] lamps, List<string> unresolved)
        {
            uint bits = 0;
            foreach (var lamp in lamps)
            {
                if (!TryResolveInteger(reference, lamp.Identifiers, out BiosOutput o))
                {
                    unresolved.Add(string.Join(" | ", lamp.Identifiers));
                    continue;
                }

                if (parser.ReadValue(o.Address, o.Mask, o.ShiftBy) != 0)
                    bits |= lamp.Bit;
            }
            return bits;
        }

        /// <summary>
        /// Composes the BMS per-program ECM state enum from the four independent DCS lamps.
        /// BMS reports one state per program (standby/active/transmit/fail); DCS-BIOS exposes the
        /// S, A, F and T lamps of each button separately, so the state has to be inferred.
        /// </summary>
        private static void ReadEcm(ControlReference reference, ExportStreamParser parser,
                                    FlightData f, List<string> unresolved)
        {
            for (int program = 0; program < EcmPrograms; program++)
            {
                string prefix = "LIGHT_ECM_" + (program + 1).ToString(CultureInfo.InvariantCulture) + "_";
                bool s = ReadLamp(reference, parser, prefix + "S", unresolved);
                bool a = ReadLamp(reference, parser, prefix + "A", unresolved);
                bool fail = ReadLamp(reference, parser, prefix + "F", unresolved);
                bool t = ReadLamp(reference, parser, prefix + "T", unresolved);

                EcmBits state;
                if (s && a && fail && t) state = EcmBits.ECM_PRESSED_ALL_LIT;
                else if (t) state = EcmBits.ECM_PRESSED_TRANSMIT;
                else if (fail) state = EcmBits.ECM_PRESSED_FAIL;
                else if (a) state = EcmBits.ECM_PRESSED_ACTIVE;
                else if (s) state = EcmBits.ECM_PRESSED_STANDBY;
                else state = EcmBits.ECM_UNPRESSED_NO_LIT;

                f.ecmBits[program] = Convert.ToUInt32(state);
            }
        }

        private static bool ReadLamp(ControlReference reference, ExportStreamParser parser,
                                     string identifier, List<string> unresolved)
        {
            if (!reference.TryGetInteger(identifier, out BiosOutput o))
            {
                unresolved.Add(identifier);
                return false;
            }
            return parser.ReadValue(o.Address, o.Mask, o.ShiftBy) != 0;
        }

        /// <summary>
        /// Reads the DED and converts its format string into the inversion mask that
        /// <see cref="DedTextCodec"/> expects. DCS marks inverse characters with 'i' in a parallel
        /// DED_Ln_FORMAT string; the codec tests for the character value 2, which is what BMS puts
        /// in its own invert array.
        /// </summary>
        private static void ReadDed(ControlReference reference, ExportStreamParser parser, FlightData f)
        {
            for (int line = 0; line < DedTextCodec.LineCount; line++)
            {
                object number = line + 1;

                if (TryResolveString(reference, DedTextNames, number, out BiosOutput text))
                    f.DEDLines[line] = parser.ReadString(text.Address, text.MaxLength);

                // Older control references only publish the deprecated DED_LINE_n, which carries
                // no inversion data. The text still renders; inverse characters just show as
                // normal ones until the user updates DCS-BIOS.
                f.Invert[line] = TryResolveString(reference, DedFormatNames, number, out BiosOutput format)
                    ? ToInvertMask(parser.ReadString(format.Address, format.MaxLength))
                    : string.Empty;
            }
        }

        /// <summary>
        /// Resolves the first of several candidate identifiers that exists in the control
        /// reference. <paramref name="arg"/> is substituted into each candidate's {0}.
        /// </summary>
        private static bool TryResolveString(ControlReference reference, string[] candidates,
                                             object arg, out BiosOutput output)
        {
            foreach (string candidate in candidates)
            {
                string identifier = string.Format(CultureInfo.InvariantCulture, candidate, arg);
                if (reference.TryGetString(identifier, out output)) return true;
            }
            output = null;
            return false;
        }

        /// <summary>Integer counterpart of <see cref="TryResolveString"/>.</summary>
        private static bool TryResolveInteger(ControlReference reference, string[] candidates,
                                              out BiosOutput output)
        {
            foreach (string identifier in candidates)
                if (reference.TryGetInteger(identifier, out output)) return true;

            output = null;
            return false;
        }

        private static string ToInvertMask(string formatLine)
        {
            if (string.IsNullOrEmpty(formatLine)) return string.Empty;

            var mask = new StringBuilder(formatLine.Length);
            foreach (char c in formatLine)
            {
                // 'i' is inverse, 'b' is the large font, which FBAC's fixed-width DED ignores.
                mask.Append(c == 'i' ? (char)2 : (char)0);
            }
            return mask.ToString();
        }

        private static void ReadGauges(ControlReference reference, ExportStreamParser parser,
                                       FlightData f, List<string> unresolved)
        {
            foreach (var gauge in Gauges)
            {
                if (!reference.TryGetInteger(gauge.Identifier, out BiosOutput o))
                {
                    unresolved.Add(gauge.Identifier);
                    continue;
                }

                if (o.MaxValue <= 0) continue;

                int raw = parser.ReadValue(o.Address, o.Mask, o.ShiftBy);
                gauge.Set(f, raw / (float)o.MaxValue * gauge.FullScale);
            }
        }

        /// <summary>
        /// Reads the mechanical drum displays, which DCS-BIOS publishes as strings rather than as
        /// scaled gauges: the backup UHF channel and frequency, and the IFF code drums.
        /// </summary>
        private static void ReadDrums(ControlReference reference, ExportStreamParser parser, FlightData f)
        {
            f.BupUhfPreset = ReadNumericString(reference, parser, UhfChannelNames);
            f.BupUhfFreq = ReadNumericString(reference, parser, UhfFrequencyNames);

            // The CMDS counters are published as strings, not as scaled gauges, so they are read
            // here rather than in the gauge table.
            f.ChaffCount = ReadNumericString(reference, parser, ChaffCountNames);
            f.FlareCount = ReadNumericString(reference, parser, FlareCountNames);

            f.iffBackupMode1Digit1 = ReadIffDrum(reference, parser, 1);
            f.iffBackupMode1Digit2 = ReadIffDrum(reference, parser, 2);
            f.iffBackupMode3ADigit1 = ReadIffDrum(reference, parser, 3);
            f.iffBackupMode3ADigit2 = ReadIffDrum(reference, parser, 4);
        }

        /// <summary>
        /// IFF code drums are integer outputs scaled over their full range, unlike the other
        /// drum displays, so they need the gauge treatment rather than a string parse.
        /// </summary>
        private static byte ReadIffDrum(ControlReference reference, ExportStreamParser parser, int digit)
        {
            string identifier = "IFF_CODE_DRUM_DIGIT_" + digit.ToString(CultureInfo.InvariantCulture);
            if (!reference.TryGetInteger(identifier, out BiosOutput o) || o.MaxValue <= 0) return 0;

            int raw = parser.ReadValue(o.Address, o.Mask, o.ShiftBy);
            return (byte)Clamp((float)Math.Round(raw / (double)o.MaxValue * 9.0), 0f, 9f);
        }

        private static int ReadNumericString(ControlReference reference, ExportStreamParser parser,
                                             string[] candidates)
        {
            if (!TryResolveString(reference, candidates, null, out BiosOutput o)) return 0;

            string text = parser.ReadString(o.Address, o.MaxLength);
            if (string.IsNullOrEmpty(text)) return 0;

            // Drum displays pad with spaces and show a blank digit while rolling over.
            var digits = new StringBuilder(text.Length);
            foreach (char c in text)
                if (c >= '0' && c <= '9') digits.Append(c);

            return digits.Length > 0 &&
                   int.TryParse(digits.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                ? value
                : 0;
        }

        private static float Clamp(float value, float min, float max) =>
            value < min ? min : value > max ? max : value;
    }
}
