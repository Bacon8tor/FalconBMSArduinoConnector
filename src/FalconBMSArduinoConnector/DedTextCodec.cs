using System;
using System.Text;

namespace FalconBMSArduinoConnector
{
    /// <summary>
    /// Encodes BMS DED/PFL lines into the custom falconded font layout, where inverted
    /// characters live at a second set of code points. Shared by the serial path
    /// (<see cref="ArduinoConnector"/>) and the on-screen DED/PFL preview so both render
    /// identically.
    /// </summary>
    internal static class DedTextCodec
    {
        public const int LineLength = 24;
        public const int LineCount = 5;

        // ISO-8859-1 maps chars 0-255 to the same byte, which is what the Arduino DED font expects
        private static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        // Adapted from the DEDuino project: https://github.com/uriba107/deduino_connector
        // Merges a DED/PFL line and its inversion mask into the font encoding
        // (inverted letters are lowercase, other inverted chars are +128).
        /// <summary>
        /// Merges one display line with its inversion mask. Always returns exactly
        /// <see cref="LineLength"/> characters, space-padded.
        /// </summary>
        public static string Normalize(string disp, string inv)
        {
            var normLine = new char[LineLength];
            for (int j = 0; j < LineLength; j++)
                normLine[j] = ' ';

            if (disp == null)
                return new string(normLine);

            int count = Math.Min(LineLength, disp.Length);
            for (int j = 0; j < count; j++)
            {
                char c = disp[j];
                bool inverted = inv != null && j < inv.Length && inv[j] == 2;

                if (inverted)
                {
                    if (char.IsLetter(c)) normLine[j] = char.ToLower(c);  // inverted glyphs live at lowercase
                    else if (c == 1) normLine[j] = (char)192;             // selection arrows
                    else if (c == 2) normLine[j] = (char)170;             // DED "*"
                    else if (c == 3) normLine[j] = (char)223;             // DED "_"
                    else if (c == '~') normLine[j] = (char)252;           // arrow down (PFD)
                    else if (c == '^') normLine[j] = (char)222;           // degree symbol
                    else normLine[j] = (char)Math.Min(255, c + 128);
                }
                else
                {
                    if (c == 1) normLine[j] = '@';        // selector double arrow
                    else if (c == 2) normLine[j] = '*';
                    else if (c == 3) normLine[j] = '_';
                    else if (c == '~') normLine[j] = '|'; // arrow down (PFD)
                    else normLine[j] = c > 255 ? '?' : c;
                }
            }
            return new string(normLine);
        }

        /// <summary>Same as <see cref="Normalize"/>, encoded for the wire.</summary>
        public static byte[] NormalizeToBytes(string disp, string inv)
        {
            return Latin1.GetBytes(Normalize(disp, inv));
        }

        /// <summary>
        /// Merges all five lines of a display into one flat payload of
        /// <see cref="LineCount"/> * <see cref="LineLength"/> bytes.
        /// </summary>
        public static byte[] BuildDisplayPayload(string[] lines, string[] invert)
        {
            var merged = new byte[LineCount * LineLength];
            for (int i = 0; i < LineCount; i++)
            {
                string line = lines != null && i < lines.Length ? lines[i] : null;
                string inv = invert != null && i < invert.Length ? invert[i] : null;
                Array.Copy(NormalizeToBytes(line, inv), 0, merged, i * LineLength, LineLength);
            }
            return merged;
        }
    }
}
