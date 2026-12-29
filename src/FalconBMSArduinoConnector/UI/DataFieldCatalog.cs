using F4SharedMem;
using F4SharedMem.Headers;
using System;
using System.Globalization;

namespace FalconBMSArduinoConnector.UI
{
    /// <summary>One caption/value instrument reading.</summary>
    internal sealed class DataField
    {
        public string Caption;
        public Func<FlightData, string> Format;

        public DataField(string caption, Func<FlightData, string> format)
        {
            Caption = caption;
            Format = format;
        }
    }

    /// <summary>
    /// Declarative list of every scalar reading, grouped the way the Data tabs present them.
    /// Units live here so the formatting is in one place rather than scattered through the UI.
    /// </summary>
    internal static class DataFieldCatalog
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private static string F0(float v) { return v.ToString("F0", Inv); }
        private static string F1(float v) { return v.ToString("F1", Inv); }
        private static string F2(float v) { return v.ToString("F2", Inv); }

        public static DataField[] Engine()
        {
            return new[]
            {
                new DataField("RPM 1",          f => F0(f.rpm) + " %"),
                new DataField("RPM 2",          f => F0(f.rpm2) + " %"),
                new DataField("FTIT 1",         f => F0(f.ftit) + " °C"),
                new DataField("FTIT 2",         f => F0(f.ftit2) + " °C"),
                new DataField("Nozzle 1",       f => F0(f.nozzlePos * 100f) + " %"),
                new DataField("Nozzle 2",       f => F0(f.nozzlePos2 * 100f) + " %"),
                new DataField("Oil Press 1",    f => F0(f.oilPressure) + " %"),
                new DataField("Oil Press 2",    f => F0(f.oilPressure2) + " %"),
                new DataField("Fuel Flow 1",    f => F0(f.fuelFlow) + " pph"),
                new DataField("Fuel Flow 2",    f => F0(f.fuelFlow2) + " pph"),
            };
        }

        public static DataField[] Fuel()
        {
            return new[]
            {
                new DataField("Internal Fuel",  f => F0(f.internalFuel) + " lbs"),
                new DataField("External Fuel",  f => F0(f.externalFuel) + " lbs"),
                new DataField("Total Fuel",     f => F0(f.total) + " lbs"),
                new DataField("FWD Tank",       f => F0(f.fwd) + " lbs"),
                new DataField("AFT Tank",       f => F0(f.aft) + " lbs"),
                new DataField("Bingo Fuel",     f => F0(f.bingoFuel) + " lbs"),
                new DataField("EPU Fuel",       f => F0(f.epuFuel) + " %"),
            };
        }

        public static DataField[] Countermeasures()
        {
            return new[]
            {
                new DataField("Chaff Count",    f => F0(f.ChaffCount)),
                new DataField("Flare Count",    f => F0(f.FlareCount)),
                new DataField("CMDS Mode",      f => CmdsModeName(f.cmdsMode)),
                new DataField("ECM Oper",       f => EcmOperName(f.ecmOper)),
            };
        }

        public static DataField[] Flight()
        {
            return new[]
            {
                new DataField("KIAS",           f => F0(f.kias) + " kts"),
                new DataField("True Airspeed",  f => F0(f.vt) + " ft/s"),
                new DataField("Mach",           f => F2(f.mach)),
                new DataField("G Load",         f => F1(f.gs) + " G"),
                new DataField("AOA (alpha)",    f => F1(f.alpha) + "°"),
                new DataField("Sideslip (beta)",f => F1(f.beta) + "°"),
                new DataField("Radar Alt",      f => F0(f.RALT) + " ft"),
                new DataField("Cabin Alt",      f => F0(f.cabinAlt) + " ft"),
            };
        }

        public static DataField[] Surfaces()
        {
            return new[]
            {
                new DataField("Speed Brake",    f => F0(f.speedBrake * 100f) + " %"),
                new DataField("Gear Position",  f => F0(f.gearPos * 100f) + " %"),
                new DataField("LE Flap",        f => F1(f.lefPos) + "°"),
                new DataField("TE Flap",        f => F1(f.tefPos) + "°"),
                new DataField("Hyd Press A",    f => F0(f.hydPressureA) + " psi"),
                new DataField("Hyd Press B",    f => F0(f.hydPressureB) + " psi"),
            };
        }

        public static DataField[] Navigation()
        {
            return new[]
            {
                new DataField("Current Heading",  f => F0(f.currentHeading) + "°"),
                new DataField("Desired Heading",  f => F0(f.desiredHeading) + "°"),
                new DataField("Desired Course",   f => F0(f.desiredCourse) + "°"),
                new DataField("Course Deviation", f => F1(f.courseDeviation) + "°"),
                new DataField("Bearing to Beacon",f => F0(f.bearingToBeacon) + "°"),
                new DataField("Distance to Bcn",  f => F1(f.distanceToBeacon) + " nm"),
                new DataField("Nav Mode",         f => NavModeName(f.navMode)),
            };
        }

        public static DataField[] Radios()
        {
            return new[]
            {
                new DataField("UHF Preset",     f => f.BupUhfPreset.ToString(Inv)),
                new DataField("UHF Frequency",  f => FormatUhf(f.BupUhfFreq)),
                new DataField("TACAN (UFC)",    f => f.UFCTChan.ToString(Inv)),
                new DataField("TACAN (AUX)",    f => f.AUXTChan.ToString(Inv)),
                new DataField("IFF Mode 1",     f => string.Concat(f.iffBackupMode1Digit1, f.iffBackupMode1Digit2)),
                new DataField("IFF Mode 3A",    f => string.Concat(f.iffBackupMode3ADigit1, f.iffBackupMode3ADigit2)),
            };
        }

        public static DataField[] Switches()
        {
            return new[]
            {
                new DataField("INSTR Light",    f => InstrLightName(f.instrLight)),
                new DataField("Flood Console",  f => FloodConsoleName(f.floodConsole)),
            };
        }

        // --- Enum rendering -------------------------------------------------------------
        // Written by hand rather than via a generic Enum.ToString path, because the FlightData
        // field types do not match the enum types: cmdsMode is Int32, instrLight and navMode
        // are Byte. A generic path would also box on every one of these calls.

        private static string CmdsModeName(int mode)
        {
            switch (mode)
            {
                case 0: return "OFF";
                case 1: return "STBY";
                case 2: return "MAN";
                case 3: return "SEMI";
                case 4: return "AUTO";
                case 5: return "BYP";
                default: return mode.ToString(Inv);
            }
        }

        private static string InstrLightName(byte v)
        {
            switch (v)
            {
                case 0: return "OFF";
                case 1: return "DIM";
                case 2: return "BRT";
                default: return v.ToString(Inv);
            }
        }

        private static string FloodConsoleName(FloodConsole v)
        {
            // FLOOD_CONSOLE_OFF .. FLOOD_CONSOLE_6
            return v == 0 ? "OFF" : ((int)v).ToString(Inv);
        }

        private static string NavModeName(byte v)
        {
            switch (v)
            {
                case 0: return "ILS/TACAN";
                case 1: return "TACAN";
                case 2: return "NAV";
                case 3: return "ILS/NAV";
                default: return v.ToString(Inv);
            }
        }

        private static string EcmOperName(EcmOperStates v)
        {
            switch ((int)v)
            {
                case 0: return "NO LIT";
                case 1: return "STDBY";
                case 2: return "ACTIVE";
                case 3: return "ALL LIT";
                default: return ((int)v).ToString(Inv);
            }
        }

        /// <summary>251000 -> "251.000". Carried over from the old Other Info label.</summary>
        private static string FormatUhf(int khz)
        {
            if (khz <= 0) return "---.---";
            return (khz / 1000).ToString(Inv) + "." + (khz % 1000).ToString("D3", Inv);
        }
    }
}
