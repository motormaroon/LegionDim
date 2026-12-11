using System;
using System.Collections.Generic;
using System.IO;

internal static class ColorMapCheck
{
    private static int Main()
    {
        string result = Path.Combine(LegionDim.Folder, "color-map-check.txt");
        try
        {
            var expected = new Dictionary<int, int> {
                {0x3A,1}, {0x46,14}, {0x4C,15}, {0x2A,33}, {0x2B,38}, {0x1A,40},
                {0x04,56}, {0x16,57}, {0x07,58}, {0x28,67}, {0xFE,88}
            };
            var lines = new List<string>();
            using (var lamps = LampArray.Open())
            {
                var plan = lamps.HighlightPlan();
                if (plan.Count != 11) throw new Exception("Expected eleven highlighted keys");
                foreach (var color in plan)
                {
                    if (!expected.ContainsKey(color.Lamp.Binding) || expected[color.Lamp.Binding] != color.Lamp.Id)
                        throw new Exception("Wrong key-to-lamp mapping");
                    if (color.R != 96 || color.G > 96 || color.B > 96) throw new Exception("Color exceeds the approved highlight intensity");
                    if (color.Lamp.Binding == 0x4C && (color.G != 84 || color.B != 0 || color.Role != "yellow"))
                        throw new Exception("Delete is not yellow");
                    if (color.Lamp.Binding != 0x4C && (color.G != 24 || color.B != 60 || color.Role != "pink"))
                        throw new Exception("Highlight is not pink");
                    lines.Add(string.Format("Lamp {0}, binding {1:X4}: {2} RGB({3},{4},{5})", color.Lamp.Id, color.Lamp.Binding, color.Role, color.R, color.G, color.B));
                }
            }
            lines.Add("PASS: all eleven requested keys match this keyboard's live lamp map; highlight channels do not exceed 96.");
            File.WriteAllLines(result, lines);
            return 0;
        }
        catch (Exception e) { File.WriteAllText(result, e.ToString()); return 1; }
    }
}
