using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

// --self-test: checks that need no keyboard, run by CI on every push. Covers the Fn step mapping,
// the schedule's time window, hotkey parsing, Extra Dim variant numbering, release-notes trimming
// and LegionDim.ini reading/writing (on a temporary file, never the real settings).
// Returns a PASS report; throws listing every failure.
internal static class SelfTest
{
    internal static string Run()
    {
        var failures = new List<string>();
        int count = 0;
        Action<bool, string> check = delegate(bool ok, string what)
        {
            count++;
            if (!ok) failures.Add(what);
        };

        // Fn step mapping: previous level, event kind, reported level, expected level.
        int[,] examples = {
            {0,2,3,1}, {1,2,3,6}, {1,2,4,6}, {6,2,9,9}, {9,2,9,9},
            {9,3,6,6}, {6,3,3,1}, {1,3,0,0}, {0,3,0,0},
            {1,2,1,1}, {6,2,6,6}, {9,2,9,9}, {6,2,0,0},
            {3,3,0,1}, {4,2,7,6}, {6,2,99,6}
        };
        for (int i = 0; i < examples.GetLength(0); i++)
            check(LegionDim.Map(examples[i, 0], examples[i, 1], examples[i, 2]) == examples[i, 3], "Fn mapping example " + i);

        // Schedule window, including one that wraps past midnight and an empty one.
        Func<int, int, TimeSpan> t = delegate(int h, int m) { return new TimeSpan(h, m, 0); };
        check(AppSettings.InWindow(t(22, 0), t(21, 0), t(7, 0)), "22:00 inside 21:00-07:00");
        check(AppSettings.InWindow(t(3, 0), t(21, 0), t(7, 0)), "03:00 inside 21:00-07:00");
        check(AppSettings.InWindow(t(21, 0), t(21, 0), t(7, 0)), "21:00 inside 21:00-07:00 (start inclusive)");
        check(!AppSettings.InWindow(t(7, 0), t(21, 0), t(7, 0)), "07:00 outside 21:00-07:00 (end exclusive)");
        check(!AppSettings.InWindow(t(12, 0), t(21, 0), t(7, 0)), "12:00 outside 21:00-07:00");
        check(AppSettings.InWindow(t(10, 0), t(9, 0), t(17, 0)), "10:00 inside 09:00-17:00");
        check(!AppSettings.InWindow(t(18, 0), t(9, 0), t(17, 0)), "18:00 outside 09:00-17:00");
        check(!AppSettings.InWindow(t(9, 0), t(9, 0), t(9, 0)), "equal start and end is never inside");

        // Hotkey text.
        uint modifiers;
        Keys key;
        check(HotkeyWindow.TryParse("Ctrl+Alt+D", out modifiers, out key) && key == Keys.D && modifiers == 3, "Ctrl+Alt+D parses");
        check(HotkeyWindow.TryParse("alt+shift+F9", out modifiers, out key) && key == Keys.F9 && modifiers == 5, "alt+shift+F9 parses");
        check(HotkeyWindow.TryParse("Ctrl+5", out modifiers, out key) && key == Keys.D5, "Ctrl+5 parses as the 5 key");
        check(!HotkeyWindow.TryParse("D", out modifiers, out key), "a plain key is rejected");
        check(!HotkeyWindow.TryParse("Shift+D", out modifiers, out key), "Shift alone is not enough");
        check(!HotkeyWindow.TryParse("Ctrl+A+B", out modifiers, out key), "two keys are rejected");
        check(!HotkeyWindow.TryParse("Ctrl+Nonsense", out modifiers, out key), "an unknown key is rejected");
        check(!HotkeyWindow.TryParse("", out modifiers, out key), "empty text is rejected");

        // Extra Dim variants: menu order 0-3 and back.
        check(ExtraDim.Of(false, 0) == 0 && ExtraDim.Of(true, 0) == 1 && ExtraDim.Of(true, 1) == 2 && ExtraDim.Of(true, 2) == 3, "variant numbering");
        for (int v = 0; v < ExtraDim.Keys.Length; v++)
            check(ExtraDim.Of(ExtraDim.Colored(v), ExtraDim.Spill(v)) == v, "variant " + v + " round-trips");
        check(ExtraDim.Names.Length == ExtraDim.Keys.Length, "every variant has a name");

        // Release notes shown by Check for updates.
        string notes = Updater.ShortNotes("## What's new\n\n- **Hotkey** for `Extra Dim`\n- Idle off\n\n**Full Changelog**: a...b");
        check(notes == "• Hotkey for Extra Dim\r\n• Idle off", "release notes are trimmed to plain bullets");
        check(Updater.ShortNotes("   ") == null && Updater.ShortNotes(null) == null, "empty release notes give none");
        var many = new System.Text.StringBuilder();
        for (int i = 0; i < 30; i++) many.Append("- item " + i + "\n");
        string cut = Updater.ShortNotes(many.ToString());
        check(cut != null && cut.EndsWith("…") && cut.Split('\n').Length == 13, "long release notes are cut after 12 lines");

        // LegionDim.ini: comments and other lines are kept, values replaced in place or added.
        string ini = Path.Combine(Path.GetTempPath(), "LegionDim-self-test-" + Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            File.WriteAllLines(ini, new[] { "; comment", "# another", "Theme=Dark", "  Hotkey = Ctrl+Alt+D  " });
            check(Settings.ReadFile(ini, "theme") == "Dark", "ini names ignore case");
            check(Settings.ReadFile(ini, "Hotkey") == "Ctrl+Alt+D", "ini values are trimmed");
            check(Settings.ReadFile(ini, "Missing") == null, "a missing ini name gives none");
            Settings.WriteFile(ini, "Theme", "System");
            Settings.WriteFile(ini, "IdleMinutes", "12");
            string[] lines = File.ReadAllLines(ini);
            check(lines.Length == 5 && lines[0] == "; comment" && lines[1] == "# another" && lines[2] == "Theme=System" && lines[4] == "IdleMinutes=12", "ini writes keep comments, replace in place and append new names");
            check(!File.Exists(ini + ".tmp"), "ini write leaves no temporary file");
        }
        finally
        {
            File.Delete(ini);
            if (File.Exists(ini + ".tmp")) File.Delete(ini + ".tmp");
        }

        // Saved time format.
        check(Preferences.FormatTime(t(7, 5)) == "07:05", "times are saved as HH:mm");

        if (failures.Count != 0)
            throw new Exception("Self-test failed (" + failures.Count + " of " + count + "):\r\n- " + string.Join("\r\n- ", failures));
        return "PASS: " + count + " checks: Fn step mapping, schedule window, hotkey parsing, Extra Dim variants, release notes, LegionDim.ini.\r\n";
    }
}
