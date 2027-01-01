using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

// Portable mode: when LegionDim.ini sits beside the EXE, settings are kept there instead of the
// registry. The portable zip ships that file; the installer never does.
internal static class Settings
{
    internal const string FileName = "LegionDim.ini";
    private static readonly string FullPath = Path.Combine(LegionDim.Folder, FileName);
    internal static readonly bool Portable = File.Exists(FullPath);

    // The value of "name=value" in the file, or null. Lines starting with ; or # are comments.
    internal static string Read(string name) { return ReadFile(FullPath, name); }

    internal static string ReadFile(string path, string name)
    {
        foreach (string raw in File.ReadAllLines(path))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
            int equals = line.IndexOf('=');
            if (equals > 0 && string.Equals(line.Substring(0, equals).Trim(), name, StringComparison.OrdinalIgnoreCase))
                return line.Substring(equals + 1).Trim();
        }
        return null;
    }

    // Sets "name=value", keeping the file's other lines and comments.
    internal static void Write(string name, string value) { WriteFile(FullPath, name, value); }

    internal static void WriteFile(string path, string name, string value)
    {
        var lines = new List<string>(File.Exists(path) ? File.ReadAllLines(path) : new string[0]);
        bool found = false;
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i].Trim();
            int equals = line.IndexOf('=');
            if (line.Length == 0 || line[0] == ';' || line[0] == '#' || equals <= 0) continue;
            if (!string.Equals(line.Substring(0, equals).Trim(), name, StringComparison.OrdinalIgnoreCase)) continue;
            lines[i] = name + "=" + value;
            found = true;
        }
        if (!found) lines.Add(name + "=" + value);
        string temporary = path + ".tmp";
        File.WriteAllLines(temporary, lines);
        File.Copy(temporary, path, true);
        File.Delete(temporary);
    }
}

// Reads and writes one named value where this copy keeps its settings: LegionDim.ini for a
// portable copy, HKCU\Software\LegionDim (as text) for an installed one.
internal static class Preferences
{
    private const string Key = @"Software\LegionDim";
    private static readonly object Gate = new object();

    internal static string Get(string name)
    {
        lock (Gate)
        {
            try
            {
                if (Settings.Portable) return Settings.Read(name);
                using (var key = Registry.CurrentUser.OpenSubKey(Key))
                {
                    object value = key == null ? null : key.GetValue(name);
                    return value == null ? null : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
                }
            }
            catch (Exception e)
            {
                LegionDim.Log("Cannot read setting " + name + ": " + e.Message);
                return null;
            }
        }
    }

    internal static void Set(string name, string value)
    {
        lock (Gate)
        {
            if (Settings.Portable)
            {
                Settings.Write(name, value);
                return;
            }
            using (var key = Registry.CurrentUser.CreateSubKey(Key))
            {
                if (key == null) throw new IOException("Cannot open LegionDim's settings");
                key.SetValue(name, value, RegistryValueKind.String);
            }
        }
    }

    internal static bool GetBool(string name, bool fallback)
    {
        string value = Get(name);
        if (value == null) return fallback;
        value = value.Trim();
        if (value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "on", StringComparison.OrdinalIgnoreCase)) return true;
        if (value == "0" || string.Equals(value, "false", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "off", StringComparison.OrdinalIgnoreCase)) return false;
        return fallback;
    }

    internal static int GetInt(string name, int fallback, int min, int max)
    {
        int value;
        if (!int.TryParse(Get(name), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out value)) return fallback;
        return value < min || value > max ? fallback : value;
    }

    internal static TimeSpan GetTime(string name, TimeSpan fallback)
    {
        TimeSpan value;
        string text = Get(name);
        if (text == null || !TimeSpan.TryParseExact(text.Trim(), @"h\:mm", System.Globalization.CultureInfo.InvariantCulture, out value)) return fallback;
        return value >= TimeSpan.Zero && value < TimeSpan.FromDays(1) ? value : fallback;
    }

    internal static string FormatTime(TimeSpan value)
    {
        return value.ToString(@"hh\:mm", System.Globalization.CultureInfo.InvariantCulture);
    }
}

// The options in the Settings dialog, loaded once and saved together.
internal sealed class AppSettings
{
    internal enum Steps { Classic, Fine, FineExtraDim }
    internal static readonly string[] StepNames = { "Classic", "Fine (native levels)", "10% steps" };
    internal Steps FnSteps = Steps.FineExtraDim;
    internal bool RestoreAtStartup = true;
    internal bool ShowIndicator = true;
    internal bool HotkeyEnabled = true;
    internal string Hotkey = "Ctrl+Alt+D";
    internal bool ScheduleEnabled;
    internal TimeSpan ScheduleStart = new TimeSpan(21, 0, 0);
    internal TimeSpan ScheduleEnd = new TimeSpan(7, 0, 0);
    internal int BackgroundBrightness;
    internal int ScheduleTheme = 1;
    internal int SchedulePercent = 10;

    internal static readonly string[] BackgroundNames = { "Standard", "Dimmer", "Dimmest" };
    internal static readonly string[] ColorThemes = { "Lenovo presets", "White", "Pink & White", "Orange & Blue" };
    internal static int ThemeIndex(int legacy) { return legacy == 5 ? 3 : Math.Min(legacy, 2); }
    internal int VariantFor(int theme) { return theme == 3 ? 4 : theme == 2 ? 1 + BackgroundBrightness : theme - 1; }
    internal static int LegacyTheme(int theme) { return theme == 3 ? 5 : theme; }

    internal bool IdleEnabled;
    internal int IdleMinutes = 5;

    internal static AppSettings Load()
    {
        var s = new AppSettings();
        s.FnSteps = (Steps)Preferences.GetInt("FnSteps", (int)s.FnSteps, 0, 2);
        s.RestoreAtStartup = Preferences.GetBool("RestoreAtStartup", s.RestoreAtStartup);
        s.ShowIndicator = Preferences.GetBool("ShowIndicator", s.ShowIndicator);
        s.HotkeyEnabled = Preferences.GetBool("HotkeyEnabled", s.HotkeyEnabled);
        s.Hotkey = Preferences.Get("Hotkey") ?? s.Hotkey;
        s.ScheduleEnabled = Preferences.GetBool("ScheduleEnabled", s.ScheduleEnabled);
        s.ScheduleStart = Preferences.GetTime("ScheduleStart", s.ScheduleStart);
        s.ScheduleEnd = Preferences.GetTime("ScheduleEnd", s.ScheduleEnd);
        int oldTheme = Preferences.GetInt("KeyboardColorTheme", 5, 0, 5);
        int previous = Array.IndexOf(ExtraDim.Keys, Preferences.Get("LastMode") ?? "");
        int lastDim = Array.IndexOf(ExtraDim.Keys, Preferences.Get("LastExtraDim") ?? "");
        int schedule = Array.IndexOf(ExtraDim.Keys, Preferences.Get("ScheduleMode") ?? "");
        int spill = oldTheme == 3 || oldTheme == 4 ? oldTheme - 2 :
            previous == 2 || previous == 3 ? previous - 1 :
            lastDim == 2 || lastDim == 3 ? lastDim - 1 :
            schedule == 2 || schedule == 3 ? schedule - 1 : 0;
        s.BackgroundBrightness = Preferences.GetInt("BackgroundBrightness", spill, 0, 2);
        s.ScheduleTheme = Preferences.GetInt("ScheduleColorTheme", ThemeIndex(Math.Max(1, schedule + 1)), 0, 3);
        s.SchedulePercent = Preferences.GetInt("SchedulePercent", 10, 10, 100) / 10 * 10;
        if (s.ScheduleTheme == 0 && s.SchedulePercent == 10) s.SchedulePercent = 20;
        s.IdleEnabled = Preferences.GetBool("IdleEnabled", s.IdleEnabled);
        s.IdleMinutes = Preferences.GetInt("IdleMinutes", s.IdleMinutes, 1, 240);
        return s;
    }

    internal void Save()
    {
        Preferences.Set("FnSteps", ((int)FnSteps).ToString());
        Preferences.Set("RestoreAtStartup", RestoreAtStartup ? "1" : "0");
        Preferences.Set("ShowIndicator", ShowIndicator ? "1" : "0");
        Preferences.Set("HotkeyEnabled", HotkeyEnabled ? "1" : "0");
        Preferences.Set("Hotkey", Hotkey);
        Preferences.Set("ScheduleEnabled", ScheduleEnabled ? "1" : "0");
        Preferences.Set("ScheduleStart", Preferences.FormatTime(ScheduleStart));
        Preferences.Set("ScheduleEnd", Preferences.FormatTime(ScheduleEnd));
        Preferences.Set("BackgroundBrightness", BackgroundBrightness.ToString());
        Preferences.Set("ScheduleColorTheme", ScheduleTheme.ToString());
        Preferences.Set("SchedulePercent", SchedulePercent.ToString());
        Preferences.Set("IdleEnabled", IdleEnabled ? "1" : "0");
        Preferences.Set("IdleMinutes", IdleMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    // True when the time of day falls in [start, end), which may wrap past midnight.
    internal static bool InWindow(TimeSpan now, TimeSpan start, TimeSpan end)
    {
        if (start == end) return false;
        return start < end ? now >= start && now < end : now >= start || now < end;
    }
}

// The four Extra Dim variants, numbered 0-3 in menu order.
internal static class ExtraDim
{
    internal static readonly string[] Names = { "Extra Dim (White)", "Extra Dim (Pink & White)", "Extra Dim (Pink & White, Dimmer)", "Extra Dim (Pink & White, Dimmest)", "Extra Dim (Orange & Blue)" };
    internal static readonly string[] Keys = { "White", "Color", "LowSpill", "LowerSpill", "OrangeBlue" };
    internal static bool Colored(int variant) { return variant > 0; }
    internal static int Spill(int variant) { return variant <= 1 ? 0 : variant - 1; }
    internal static int Of(bool colored, int lowSpill) { return !colored ? 0 : lowSpill + 1; }
}
