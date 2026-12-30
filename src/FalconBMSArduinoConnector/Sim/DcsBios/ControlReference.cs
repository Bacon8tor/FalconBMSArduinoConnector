using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace FalconBMSArduinoConnector.Sim.DcsBios
{
    /// <summary>One output of one DCS-BIOS control, as published in the control reference JSON.</summary>
    internal sealed class BiosOutput
    {
        public int Address;
        public ushort Mask;
        public int ShiftBy;
        public int MaxValue;
        public int MaxLength;
        public bool IsString;
    }

    /// <summary>
    /// Loads the DCS-BIOS control reference and indexes it by control identifier.
    ///
    /// Addresses are deliberately never hardcoded anywhere in FBAC: they shift between DCS-BIOS
    /// releases (LIGHT_MASTER_CAUTION has been published at both 0x4476 and 0x4472), so reading a
    /// stale constant would silently return a neighbouring control's bits. Everything is resolved
    /// by name against the JSON that shipped with the installed version.
    /// </summary>
    internal sealed class ControlReference
    {
        private readonly Dictionary<string, BiosOutput> _integers =
            new Dictionary<string, BiosOutput>(StringComparer.Ordinal);
        private readonly Dictionary<string, BiosOutput> _strings =
            new Dictionary<string, BiosOutput>(StringComparer.Ordinal);
        private readonly Dictionary<string, string[]> _aliases =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Folder the reference was loaded from, or null if it was not found.</summary>
        public string JsonFolder { get; private set; }

        /// <summary>Why loading failed, for the status label. Null on success.</summary>
        public string LoadError { get; private set; }

        public bool IsLoaded => _integers.Count > 0 || _strings.Count > 0;

        public bool TryGetInteger(string identifier, out BiosOutput output) =>
            _integers.TryGetValue(identifier, out output);

        public bool TryGetString(string identifier, out BiosOutput output) =>
            _strings.TryGetValue(identifier, out output);

        /// <summary>
        /// True when the aircraft DCS reports in <c>_ACFT_NAME</c> is driven by the given module.
        /// AircraftAliases.json maps several airframes onto one module - every F-16D and F-16I
        /// variant uses <c>F-16C_50</c> - so matching the module rather than the aircraft name is
        /// what makes those variants work instead of being rejected as unsupported.
        /// </summary>
        public bool AircraftUsesModule(string aircraftName, string moduleName)
        {
            if (string.IsNullOrEmpty(aircraftName)) return false;

            // Exact match first, so a missing or unreadable alias table still supports the module
            // the mapping was written for.
            if (string.Equals(aircraftName, moduleName, StringComparison.Ordinal)) return true;

            return _aliases.TryGetValue(aircraftName, out string[] modules) &&
                   Array.IndexOf(modules, moduleName) >= 0;
        }

        /// <summary>
        /// Finds the newest <c>Saved Games\DCS*\Scripts\DCS-BIOS\doc\json</c>. Both the stable
        /// (<c>DCS</c>) and open beta (<c>DCS.openbeta</c>) install layouts are covered, and the
        /// most recently written one wins when a machine has both.
        /// </summary>
        public static string FindJsonFolder()
        {
            try
            {
                // Saved Games has no SpecialFolder on .NET Framework; it sits beside the profile.
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string savedGames = Path.Combine(profile, "Saved Games");
                if (!Directory.Exists(savedGames)) return null;

                return Directory.GetDirectories(savedGames, "DCS*")
                    .Select(d => Path.Combine(d, "Scripts", "DCS-BIOS", "doc", "json"))
                    .Where(Directory.Exists)
                    .OrderByDescending(Directory.GetLastWriteTimeUtc)
                    .FirstOrDefault();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("Could not search for the DCS-BIOS control reference: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Loads the given module files, e.g. "F-16C_50.json". Missing files are skipped rather
        /// than treated as fatal: CommonData and MetadataStart move between DCS-BIOS versions,
        /// and a partial reference still drives most of the panel.
        /// </summary>
        public void Load(params string[] moduleFileNames)
        {
            string folder = FindJsonFolder();
            if (folder == null)
            {
                _integers.Clear();
                _strings.Clear();
                JsonFolder = null;
                LoadError = "DCS-BIOS control reference not found under Saved Games";
                return;
            }

            LoadFrom(folder, moduleFileNames);
        }

        /// <summary>
        /// Loads from an explicit folder. Separate from <see cref="Load"/> so the reference can be
        /// pointed at a known-good copy for testing without a DCS install.
        /// </summary>
        public void LoadFrom(string folder, params string[] moduleFileNames)
        {
            _integers.Clear();
            _strings.Clear();
            _aliases.Clear();
            LoadError = null;
            JsonFolder = folder;

            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var missing = new List<string>();

            LoadAliases(serializer, Path.Combine(folder, AliasesFile));

            foreach (string fileName in moduleFileNames)
            {
                string path = Path.Combine(JsonFolder, fileName);
                if (!File.Exists(path))
                {
                    missing.Add(fileName);
                    continue;
                }

                try
                {
                    LoadModule(serializer, path);
                }
                catch (Exception ex)
                {
                    missing.Add(fileName);
                    Debug.WriteLine("Failed to parse " + fileName + ": " + ex.Message);
                }
            }

            if (!IsLoaded)
                LoadError = "No usable control reference in " + JsonFolder;
            else if (missing.Count > 0)
                Debug.WriteLine("DCS-BIOS modules not loaded: " + string.Join(", ", missing));
        }

        /// <summary>Name of the alias table shipped alongside the module references.</summary>
        public const string AliasesFile = "AircraftAliases.json";

        // Layout is { "AircraftName": [ "CommonData", "F-16C_50", ... ] }
        private void LoadAliases(JavaScriptSerializer serializer, string path)
        {
            if (!File.Exists(path)) return;   // older references predate the alias table

            try
            {
                var root = serializer.DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
                if (root == null) return;

                foreach (var entry in root)
                {
                    if (entry.Value is object[] modules)
                        _aliases[entry.Key] = modules.OfType<string>().ToArray();
                }
            }
            catch (Exception ex)
            {
                // Not fatal: AircraftUsesModule still matches the module name exactly.
                Debug.WriteLine("Failed to parse " + AliasesFile + ": " + ex.Message);
            }
        }

        // Layout is { "Category": { "IDENTIFIER": { ..., "outputs": [ { ... } ] } } }
        private void LoadModule(JavaScriptSerializer serializer, string path)
        {
            var root = serializer.DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            if (root == null) return;

            foreach (var category in root.Values.OfType<Dictionary<string, object>>())
            {
                foreach (var control in category)
                {
                    if (!(control.Value is Dictionary<string, object> body)) continue;
                    if (!(body.TryGetValue("outputs", out object raw) && raw is object[] outputs)) continue;

                    foreach (var entry in outputs.OfType<Dictionary<string, object>>())
                        AddOutput(control.Key, entry);
                }
            }
        }

        private void AddOutput(string identifier, Dictionary<string, object> entry)
        {
            bool isString = AsString(entry, "type") == "string";

            var output = new BiosOutput
            {
                Address = AsInt(entry, "address"),
                Mask = (ushort)AsInt(entry, "mask"),
                ShiftBy = AsInt(entry, "shift_by"),
                MaxValue = AsInt(entry, "max_value"),
                MaxLength = AsInt(entry, "max_length"),
                IsString = isString,
            };

            // A few controls publish both an integer and a string at the same address; keeping
            // them in separate tables means asking for the wrong kind cannot return junk.
            var target = isString ? _strings : _integers;
            target[identifier] = output;
        }

        private static int AsInt(Dictionary<string, object> entry, string key)
        {
            if (!entry.TryGetValue(key, out object value) || value == null) return 0;
            try
            {
                return Convert.ToInt32(value);
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static string AsString(Dictionary<string, object> entry, string key)
        {
            return entry.TryGetValue(key, out object value) ? value as string : null;
        }
    }
}
