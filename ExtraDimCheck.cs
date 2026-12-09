using System;
using System.IO;

internal static class ExtraDimCheck
{
    private static int Main(string[] args)
    {
        var path = Path.Combine(LegionDim.Folder, "extra-dim-check.txt");
        try
        {
            if (args.Length != 0 && args[0] == "--abandon")
            {
                var interrupted = Spectrum.Open();
                interrupted.BeginExtraDim(interrupted.GetBrightness());
                interrupted.SetBrightness(1);
                Environment.Exit(0); // Deliberately bypass Dispose, like a killed process.
            }
            using (var lamps = LampArray.Open()) File.WriteAllText(path, lamps.Description + "\r\n");
            using (var keyboard = Spectrum.Open())
            {
                keyboard.RecoverInterruptedExtraDim();
                int before = keyboard.GetBrightness();
                byte[] profile = keyboard.GetProfileSnapshot();
                File.WriteAllBytes(Path.Combine(LegionDim.Folder, "lighting-profile-before.bin"), profile);
                try
                {
                    keyboard.BeginExtraDim(before);
                    keyboard.SetBrightness(1);
                    if (keyboard.GetBrightness() != 1) throw new Exception("Extra dim did not select minimum native brightness");
                    File.AppendAllText(path, "PASS: RGB host control, static gray request, native level 1 readback.\r\n");
                }
                finally
                {
                    keyboard.RestoreColor();
                    keyboard.SetBrightness(before);
                }
                byte[] after = keyboard.GetProfileSnapshot();
                if (Convert.ToBase64String(profile) != Convert.ToBase64String(after)) throw new Exception("Lighting profile changed during trial");
                if (keyboard.GetBrightness() != before) throw new Exception("Original brightness did not restore");
                if (File.Exists(Path.Combine(LegionDim.Folder, "extra-dim-recovery.txt"))) throw new Exception("Recovery marker remained after restore");
                File.AppendAllText(path, "PASS: firmware control restored, original brightness restored, stored profile byte-for-byte unchanged.\r\n");
            }
            return 0;
        }
        catch (Exception e) { File.AppendAllText(path, e.ToString()); return 1; }
    }
}
