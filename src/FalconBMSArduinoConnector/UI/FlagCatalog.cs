using F4SharedMem;
using F4SharedMem.Headers;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace FalconBMSArduinoConnector.UI
{
    internal enum FlagSource
    {
        LightBits,
        LightBits2,
        LightBits3,
        BlinkBits,
        HsiBits,
        MiscBits,
        PowerBits,
        AltBits,
        BettyBits,
    }

    /// <summary>How a lamp should be coloured when lit.</summary>
    internal enum LedRole
    {
        Caution,   // red
        Advisory,  // amber
        State,     // green
    }

    internal sealed class FlagDescriptor
    {
        public FlagSource Source;
        public string EnumName;
        public uint Mask;
        public string DisplayName;
        public LedRole Role;
    }

    /// <summary>
    /// Describes every lamp bit by reflecting over the F4SharedMem flag enums, so the UI can
    /// never silently miss a flag the way the old hand-written checkbox list did.
    /// </summary>
    internal static class FlagCatalog
    {
        private static readonly Dictionary<FlagSource, Type> SourceTypes = new Dictionary<FlagSource, Type>
        {
            { FlagSource.LightBits,  typeof(LightBits)  },
            { FlagSource.LightBits2, typeof(LightBits2) },
            { FlagSource.LightBits3, typeof(LightBits3) },
            { FlagSource.BlinkBits,  typeof(BlinkBits)  },
            { FlagSource.HsiBits,    typeof(HsiBits)    },
            { FlagSource.MiscBits,   typeof(MiscBits)   },
            { FlagSource.PowerBits,  typeof(PowerBits)  },
            { FlagSource.AltBits,    typeof(AltBits)    },
            { FlagSource.BettyBits,  typeof(BettyBits)  },
        };

        /// <summary>
        /// Friendly labels carried over verbatim from the old hand-written checkbox list, so the
        /// restructure does not silently rename anything the user already knows. Key is
        /// "Source.EnumName"; anything absent falls through to <see cref="Prettify"/>.
        /// </summary>
        private static readonly Dictionary<string, string> DisplayOverrides = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // --- LightBits ---
            { "LightBits.MasterCaution",  "Master Caution" },
            { "LightBits.OXY_BROW",       "OXY BROW" },
            { "LightBits.EQUIP_HOT",      "EQUIP HOT" },
            { "LightBits.ONGROUND",       "On Ground" },          // had no checkbox before
            { "LightBits.ENG_FIRE",       "ENG FIRE" },
            { "LightBits.Flcs_ABCD",      "FLCS ABCD" },
            { "LightBits.T_L_CFG",        "T-L CFG" },
            { "LightBits.AOAAbove",       "AOA Above" },
            { "LightBits.AOAOn",          "AOA On" },
            { "LightBits.AOABelow",       "AOA Below" },
            { "LightBits.RefuelRDY",      "Refuel RDY" },
            { "LightBits.RefuelAR",       "Refuel AR" },
            { "LightBits.RefuelDSC",      "Refuel DSC" },
            { "LightBits.FltControlSys",  "Flight Control Sys" },
            { "LightBits.LEFlaps",        "LE Flaps" },
            { "LightBits.EngineFault",    "Engine Fault" },
            { "LightBits.FuelLow",        "Fuel Low" },
            { "LightBits.RadarAlt",       "Radar Alt" },
            { "LightBits.NWSFail",        "NWS Fail" },
            { "LightBits.CabinPress",     "Cabin Press" },
            { "LightBits.AutoPilotOn",    "Autopilot On" },       // had no checkbox before
            { "LightBits.TFR_STBY",       "TFR STBY" },           // had no checkbox before

            // --- LightBits2 ---
            { "LightBits2.Go",            "GO" },
            { "LightBits2.NoGo",          "NO GO" },
            { "LightBits2.Degr",          "DEGR" },
            { "LightBits2.Rdy",           "RDY" },
            { "LightBits2.ChaffLo",       "Chaff Low" },
            { "LightBits2.FlareLo",       "Flare Low" },
            { "LightBits2.AuxSrch",       "Aux Search" },
            { "LightBits2.AuxAct",        "Aux Active" },
            { "LightBits2.AuxLow",        "Aux Low" },
            { "LightBits2.AuxPwr",        "Aux Power" },
            { "LightBits2.EcmPwr",        "ECM Power" },
            { "LightBits2.EcmFail",       "ECM Fail" },
            { "LightBits2.FwdFuelLow",    "FWD Fuel Low" },
            { "LightBits2.AftFuelLow",    "AFT Fuel Low" },
            { "LightBits2.EPUOn",         "EPU On" },
            { "LightBits2.JFSOn",         "JFS On" },
            { "LightBits2.OXY_LOW",       "OXY LOW" },
            { "LightBits2.PROBEHEAT",     "PROBE HEAT" },
            { "LightBits2.SEAT_ARM",      "SEAT ARM" },
            { "LightBits2.FUEL_OIL_HOT",  "FUEL/OIL HOT" },
            { "LightBits2.ANTI_SKID",     "ANTI SKID" },
            { "LightBits2.TFR_ENGAGED",   "TFR ENGAGED" },
            { "LightBits2.GEARHANDLE",    "GEAR HANDLE" },

            // --- LightBits3 ---
            { "LightBits3.FlcsPmg",         "Flcs PMG" },
            { "LightBits3.MainGen",         "Main Gen" },
            { "LightBits3.StbyGen",         "Stby Gen" },
            { "LightBits3.EpuGen",          "EPU Gen" },
            { "LightBits3.EpuPmg",          "EPU PMG" },
            { "LightBits3.ToFlcs",          "To FLCS" },
            { "LightBits3.FlcsRly",         "FLCS Relay" },
            { "LightBits3.BatFail",         "Battery Fail" },
            { "LightBits3.Elec_Fault",      "Elec Fault" },
            { "LightBits3.Lef_Fault",       "LEF Fault" },
            { "LightBits3.OnGround",        "On Ground" },
            { "LightBits3.FlcsBitRun",      "FLCS BIT Run" },
            { "LightBits3.FlcsBitFail",     "FLCS BIT Fail" },
            { "LightBits3.DbuWarn",         "DBU Warn" },
            { "LightBits3.NoseGearDown",    "Nose Gear Down" },
            { "LightBits3.LeftGearDown",    "Left Gear Down" },
            { "LightBits3.RightGearDown",   "Right Gear Down" },
            { "LightBits3.ParkBrakeOn",     "Park Brake On" },
            { "LightBits3.Power_Off",       "Power Off" },
            { "LightBits3.cadc",            "CADC" },
            { "LightBits3.SpeedBrake",      "Speed Brake" },
            { "LightBits3.SysTest",         "System Test" },
            { "LightBits3.MCAnnounced",     "MC Announced" },
            { "LightBits3.MLGWOW",          "MLG WOW" },
            { "LightBits3.NLGWOW",          "NLG WOW" },
            { "LightBits3.ATF_Not_Engaged", "ATF Not Engaged" },
            { "LightBits3.Inlet_Icing",     "Inlet Icing" },

            // --- BlinkBits ---
            { "BlinkBits.OuterMarker",  "Outer Marker" },
            { "BlinkBits.MiddleMarker", "Middle Marker" },
            { "BlinkBits.PROBEHEAT",    "PROBE HEAT" },
            { "BlinkBits.AuxSrch",      "Aux Search" },
            { "BlinkBits.Elec_Fault",   "Elec Fault" },
            { "BlinkBits.OXY_BROW",     "OXY BROW" },
            { "BlinkBits.EPUOn",        "EPU On" },
            { "BlinkBits.JFSOn_Slow",   "JFS On (Slow)" },
            { "BlinkBits.JFSOn_Fast",   "JFS On (Fast)" },
            { "BlinkBits.ECM_Oper",     "ECM Oper" },

            // --- HsiBits ---
            { "HsiBits.ToTrue",        "TO (True)" },
            { "HsiBits.FromTrue",      "FROM (True)" },
            { "HsiBits.IlsWarning",    "ILS Warning" },
            { "HsiBits.CourseWarning", "Course Warning" },
            { "HsiBits.TotalFlags",    "Total Flags" },
            { "HsiBits.ADI_OFF",       "ADI OFF" },
            { "HsiBits.ADI_AUX",       "ADI AUX" },
            { "HsiBits.ADI_GS",        "ADI GS" },
            { "HsiBits.ADI_LOC",       "ADI LOC" },
            { "HsiBits.HSI_OFF",       "HSI OFF" },
            { "HsiBits.BUP_ADI_OFF",   "BUP ADI OFF" },
            { "HsiBits.OuterMarker",   "Outer Marker" },
            { "HsiBits.MiddleMarker",  "Middle Marker" },

            // --- MiscBits ---
            { "MiscBits.RALT_Valid",     "RALT Valid" },
            { "MiscBits.Flcs_Flcc_A",    "FLCC A" },
            { "MiscBits.Flcs_Flcc_B",    "FLCC B" },
            { "MiscBits.Flcs_Flcc_C",    "FLCC C" },
            { "MiscBits.Flcs_Flcc_D",    "FLCC D" },
            { "MiscBits.SolenoidStatus", "Solenoid Status" },

            // --- PowerBits ---
            { "PowerBits.BusPowerBattery",      "Bus: Battery" },
            { "PowerBits.BusPowerEmergency",    "Bus: Emergency" },
            { "PowerBits.BusPowerEssential",    "Bus: Essential" },
            { "PowerBits.BusPowerNonEssential", "Bus: Non-Essential" },
            { "PowerBits.MainGenerator",        "Main Generator" },
            { "PowerBits.StandbyGenerator",     "Standby Generator" },
            { "PowerBits.JetFuelStarter",       "Jet Fuel Starter" },

            // --- AltBits ---
            { "AltBits.CalType",  "Cal Type (inHg)" },
            { "AltBits.PneuFlag", "Pneumatic Flag" },
        };

        /// <summary>
        /// Flags that report normal state rather than a fault, so they read green instead of red.
        /// Everything in <see cref="FlagSource.BlinkBits"/> is amber; everything else defaults to red.
        /// </summary>
        private static readonly HashSet<string> StateFlags = new HashSet<string>(StringComparer.Ordinal)
        {
            "LightBits.ONGROUND", "LightBits.AutoPilotOn", "LightBits.TFR_STBY",
            "LightBits.AOAAbove", "LightBits.AOAOn", "LightBits.AOABelow",
            "LightBits.RefuelRDY", "LightBits.RefuelAR",
            "LightBits2.Go", "LightBits2.Rdy", "LightBits2.EPUOn", "LightBits2.JFSOn",
            "LightBits2.SEAT_ARM", "LightBits2.TFR_ENGAGED", "LightBits2.GEARHANDLE",
            "LightBits3.OnGround", "LightBits3.NoseGearDown", "LightBits3.LeftGearDown",
            "LightBits3.RightGearDown", "LightBits3.ParkBrakeOn", "LightBits3.SpeedBrake",
            "LightBits3.MLGWOW", "LightBits3.NLGWOW", "LightBits3.SysTest",
            "LightBits3.MainGen", "LightBits3.StbyGen", "LightBits3.EpuGen",
            "LightBits3.FlcsPmg", "LightBits3.EpuPmg",
            "HsiBits.ToTrue", "HsiBits.FromTrue", "HsiBits.Flying",
            "MiscBits.RALT_Valid", "MiscBits.Flcs_Flcc_A", "MiscBits.Flcs_Flcc_B",
            "MiscBits.Flcs_Flcc_C", "MiscBits.Flcs_Flcc_D", "MiscBits.SolenoidStatus",
            "PowerBits.BusPowerBattery", "PowerBits.BusPowerEmergency",
            "PowerBits.BusPowerEssential", "PowerBits.BusPowerNonEssential",
            "PowerBits.MainGenerator", "PowerBits.StandbyGenerator", "PowerBits.JetFuelStarter",
            "AltBits.CalType", "AltBits.PneuFlag",
        };

        private static readonly Dictionary<FlagSource, IList<FlagDescriptor>> Cache =
            new Dictionary<FlagSource, IList<FlagDescriptor>>();

        /// <summary>All single-bit flags of a source, in enum declaration order. Built once, cached.</summary>
        public static IList<FlagDescriptor> For(FlagSource source)
        {
            IList<FlagDescriptor> cached;
            if (Cache.TryGetValue(source, out cached))
                return cached;

            cached = Describe(source).AsReadOnly();
            Cache[source] = cached;
            return cached;
        }

        private static List<FlagDescriptor> Describe(FlagSource source)
        {
            Type enumType = SourceTypes[source];
            var seen = new HashSet<uint>();
            var result = new List<FlagDescriptor>();

            foreach (string name in Enum.GetNames(enumType))
            {
                // uint, not int: LightBits.TFR_STBY and HsiBits.Flying are both 0x80000000
                // and would overflow or go negative as Int32.
                uint mask = Convert.ToUInt32(Enum.Parse(enumType, name));

                if (mask == 0) continue;            // "AllClear"-style members
                if (PopCount(mask) != 1) continue;  // composite AllLampBits*On masks
                if (!seen.Add(mask)) continue;      // aliases

                string key = source + "." + name;
                string display;
                if (!DisplayOverrides.TryGetValue(key, out display))
                    display = Prettify(name);

                result.Add(new FlagDescriptor
                {
                    Source = source,
                    EnumName = name,
                    Mask = mask,
                    DisplayName = display,
                    Role = source == FlagSource.BlinkBits ? LedRole.Advisory
                         : StateFlags.Contains(key) ? LedRole.State
                         : LedRole.Caution,
                });
            }
            return result;
        }

        /// <summary>Reads the raw bitfield a source corresponds to out of a shared-memory snapshot.</summary>
        public static uint Value(FlightData fd, FlagSource source)
        {
            if (fd == null) return 0;
            switch (source)
            {
                case FlagSource.LightBits:  return (uint)fd.lightBits;
                case FlagSource.LightBits2: return (uint)fd.lightBits2;
                case FlagSource.LightBits3: return (uint)fd.lightBits3;
                case FlagSource.BlinkBits:  return (uint)fd.blinkBits;
                case FlagSource.HsiBits:    return (uint)fd.hsiBits;
                case FlagSource.MiscBits:   return (uint)fd.miscBits;
                case FlagSource.PowerBits:  return (uint)fd.powerBits;
                case FlagSource.AltBits:    return (uint)fd.altBits;
                case FlagSource.BettyBits:  return (uint)fd.bettyBits;
                default: return 0;
            }
        }

        private static int PopCount(uint v)
        {
            int c = 0;
            while (v != 0) { v &= v - 1; c++; }
            return c;
        }

        /// <summary>
        /// Fallback label: underscores become spaces, camelCase is split, and runs of capitals
        /// (acronyms like RALT, JFS) are left intact.
        /// </summary>
        private static string Prettify(string name)
        {
            var sb = new StringBuilder(name.Length + 8);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '_')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' ');
                    continue;
                }

                bool boundary = i > 0
                    && char.IsUpper(c)
                    && (char.IsLower(name[i - 1])                                   // ...aB
                        || (i + 1 < name.Length && char.IsLower(name[i + 1])         // ...ABc
                            && char.IsUpper(name[i - 1])));
                if (boundary && sb.Length > 0 && sb[sb.Length - 1] != ' ')
                    sb.Append(' ');

                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Tripwire for an F4SharedMem update that adds, removes or renames a flag - the one
        /// failure mode the data-driven approach cannot fix by itself. Counts measured from the
        /// shipped DLL.
        /// </summary>
        [Conditional("DEBUG")]
        public static void AssertShape()
        {
            Debug.Assert(For(FlagSource.LightBits).Count == 32,  "LightBits flag count changed");
            Debug.Assert(For(FlagSource.LightBits2).Count == 32, "LightBits2 flag count changed");
            Debug.Assert(For(FlagSource.LightBits3).Count == 29, "LightBits3 flag count changed");
            Debug.Assert(For(FlagSource.BlinkBits).Count == 13,  "BlinkBits flag count changed");
            Debug.Assert(For(FlagSource.HsiBits).Count == 18,    "HsiBits flag count changed");
            Debug.Assert(For(FlagSource.MiscBits).Count == 6,    "MiscBits flag count changed");
            Debug.Assert(For(FlagSource.PowerBits).Count == 7,   "PowerBits flag count changed");
            Debug.Assert(For(FlagSource.BettyBits).Count == 18,  "BettyBits flag count changed");

            // Every override must still match a live enum member, or a rename has gone unnoticed.
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (FlagSource s in Enum.GetValues(typeof(FlagSource)))
                foreach (var f in For(s))
                    known.Add(s + "." + f.EnumName);

            foreach (var key in DisplayOverrides.Keys)
                Debug.Assert(known.Contains(key), "Stale display override: " + key);
            foreach (var key in StateFlags)
                Debug.Assert(known.Contains(key), "Stale state-flag entry: " + key);
        }
    }
}
