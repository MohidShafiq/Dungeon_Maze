// AssetDeck — IES (IESNA LM-63) header reader for Unity.
//
// An .ies file is a small text file: a keyword block in square brackets, then a
// TILT= line, then the photometric table. We only read the header here — the
// lumen output, wattage and the fitting's identity. Reading the full candela
// table would only matter if Unity could use it, and Unity cannot (see
// AssetDeckLightProfile for why).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace AssetDeck
{
    internal sealed class IesHeader
    {
        public string Version = "";
        public string Test = "";
        public string Manufacturer = "";
        public string Lumcat = "";
        public string Luminaire = "";
        public string Lamp = "";
        public double Lumens;
        public double Watts;
        public int VerticalAngles;
        public int HorizontalAngles;

        public string Describe()
        {
            var bits = new List<string>();
            if (!string.IsNullOrEmpty(Manufacturer)) bits.Add(Manufacturer);
            if (!string.IsNullOrEmpty(Lumcat)) bits.Add(Lumcat);
            if (!string.IsNullOrEmpty(Luminaire)) bits.Add(Luminaire);
            if (Lumens > 0) bits.Add(Lumens.ToString("0", CultureInfo.InvariantCulture) + " lm");
            if (Watts > 0) bits.Add(Watts.ToString("0", CultureInfo.InvariantCulture) + " W");
            return bits.Count == 0 ? "no photometric header found" : string.Join(" / ", bits.ToArray());
        }

        /// <summary>Read the header block. Never throws — a malformed profile still imports.</summary>
        public static IesHeader Parse(string path)
        {
            var head = new IesHeader();
            string[] lines;
            try
            {
                lines = File.ReadAllLines(path);
            }
            catch (Exception)
            {
                return head;
            }

            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (i == 0) head.Version = line;

                if (line.StartsWith("[", StringComparison.Ordinal))
                {
                    var close = line.IndexOf(']');
                    if (close > 1)
                    {
                        var key = line.Substring(1, close - 1);
                        var value = line.Substring(close + 1).Trim();
                        if (value.Length > 0) fields[key] = value;
                    }
                    continue;
                }

                if (line.StartsWith("TILT=", StringComparison.OrdinalIgnoreCase))
                {
                    // The numbers line follows TILT. Layout (LM-63):
                    //   lamps  lumens-per-lamp  candela-multiplier
                    //   #vert-angles  #horiz-angles  photometric-type ...
                    if (i + 1 < lines.Length)
                    {
                        // The numbers line follows TILT. Layout (LM-63):
                        //   lamps  lumens-per-lamp  candela-multiplier
                        //   #vert-angles  #horiz-angles  photometric-type ...
                        // Parsed with a helper rather than a local function: Unity
                        // compiles this with whichever language version the editor
                        // ships, and the older ones reject local functions.
                        var nums = Regex.Split(lines[i + 1].Trim(), @"\\s+");
                        var lamps = Num(nums, 0);
                        var perLamp = Num(nums, 1);
                        head.Lumens = lamps > 0 ? lamps * perLamp : perLamp;
                        head.VerticalAngles = (int)Num(nums, 3);
                        head.HorizontalAngles = (int)Num(nums, 4);
                    }
                    break;
                }
            }

            head.Test = Get(fields, "TEST");
            head.Manufacturer = Get(fields, "MANUFAC", "MANUFACTURER");
            head.Lumcat = Get(fields, "LUMCAT");
            head.Luminaire = Get(fields, "LUMINAIRE");
            head.Lamp = Get(fields, "LAMP");

            var m = Regex.Match(head.Lamp, @"(\d+(\.\d+)?)\s*W\b", RegexOptions.IgnoreCase);
            double watts;
            if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out watts))
            {
                head.Watts = watts;
            }

            return head;
        }

        static double Num(string[] nums, int index)
        {
            double v;
            if (index < nums.Length &&
                double.TryParse(nums[index], NumberStyles.Float, CultureInfo.InvariantCulture, out v))
            {
                return v;
            }
            return 0;
        }

        static string Get(Dictionary<string, string> fields, params string[] keys)
        {
            foreach (var k in keys)
            {
                string v;
                if (fields.TryGetValue(k, out v) && !string.IsNullOrEmpty(v)) return v;
            }
            return "";
        }
    }
}
