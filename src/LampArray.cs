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

internal sealed class LampArray : IDisposable
{
    internal sealed class LampColor
    {
        internal Lamp Lamp;
        internal byte R, G, B;
        internal string Role;
    }
    internal sealed class Lamp
    {
        internal int Id, Binding, X, Y;
        internal uint Purpose;
        internal byte RedLevels, GreenLevels, BlueLevels, IntensityLevels;
        public override string ToString()
        {
            return string.Format("{0},{1:X4},{2},{3},{4:X},{5},{6},{7},{8}", Id, Binding, X, Y, Purpose, RedLevels, GreenLevels, BlueLevels, IntensityLevels);
        }
    }
    private readonly SafeFileHandle handle;
    private readonly int reportLength;
    private readonly int count;
    private readonly int updateDelay;
    private Lamp[] lampMap;
    internal string Description { get { return "LampArray: " + count + " lamps, feature length=" + reportLength + ", update interval=" + updateDelay + "ms"; } }

    private LampArray(DeviceInfo info)
    {
        handle = Hid.Open(info.Path, 0, false);
        reportLength = info.Caps.FeatureReportByteLength;
        try
        {
            var attributes = GetReport(1);
            count = BitConverter.ToUInt16(attributes, 1);
            if (count < 1 || count > 2048) throw new IOException("Unexpected LampArray size");
            updateDelay = (int)Math.Min(1000u, Math.Max(1u, (BitConverter.ToUInt32(attributes, 19) + 999u) / 1000u));
        }
        catch { handle.Dispose(); throw; }
    }

    internal static LampArray Open()
    {
        foreach (var info in Hid.Discover("vid_048d&pid_c193"))
            if (info.Caps.UsagePage == 0x59 && info.Caps.Usage == 1 && info.Caps.FeatureReportByteLength >= 23)
                return new LampArray(info);
        throw new IOException("The keyboard's RGB LampArray interface was not found");
    }

    private byte[] GetReport(byte id)
    {
        var report = new byte[id == 3 ? 30 : 23]; report[0] = id;
        if (!Hid.HidD_GetFeature(handle, report, report.Length)) throw new Win32Exception();
        if (report[0] != id) throw new IOException("Unexpected RGB report");
        return report;
    }
    private void Send(byte[] data, bool waitForUpdate = true)
    {
        var report = new byte[reportLength]; Array.Copy(data, report, data.Length);
        if (!Hid.HidD_SetFeature(handle, report, report.Length)) throw new Win32Exception();
        if (waitForUpdate) Thread.Sleep(updateDelay);
    }
    internal Lamp[] ReadLamps()
    {
        if (lampMap != null) return lampMap;
        var lamps = new Lamp[count];
        Send(new byte[] {2, 0, 0}, false);
        for (int i = 0; i < count; i++)
        {
            var report = GetReport(3);
            if (BitConverter.ToUInt16(report, 1) != i) throw new IOException("Unexpected lamp ID while reading key map");
            lamps[i] = new Lamp {
                Id = i, X = BitConverter.ToInt32(report, 3), Y = BitConverter.ToInt32(report, 7),
                Purpose = BitConverter.ToUInt32(report, 15), RedLevels = report[23], GreenLevels = report[24],
                BlueLevels = report[25], IntensityLevels = report[26], Binding = BitConverter.ToUInt16(report, 28)
            };
        }
        lampMap = lamps;
        return lamps;
    }
    internal List<LampColor> HighlightPlan()
    {
        var pink = new HashSet<int>(new int[] {0x3A, 0x2B, 0x1A, 0x04, 0x16, 0x07, 0xFE, 0x2A, 0x28, 0x46});
        var found = new HashSet<int>();
        var colors = new List<LampColor>();
        foreach (var lamp in ReadLamps())
        {
            if (pink.Contains(lamp.Binding))
            {
                colors.Add(new LampColor { Lamp = lamp, R = 96, G = 24, B = 60, Role = "pink" });
                found.Add(lamp.Binding);
            }
            else if (lamp.Binding == 0x4C)
            {
                colors.Add(new LampColor { Lamp = lamp, R = 96, G = 84, B = 0, Role = "yellow" });
                found.Add(lamp.Binding);
            }
        }
        if (found.Count != 11) throw new IOException("The keyboard map does not contain all eleven highlighted keys");
        return colors;
    }
    internal void SetExtraDimColors(bool colored, int lowSpill = 0, bool normalBrightness = false)
    {
        if (colored && lowSpill == 3)
        {
            SetOrangeBlue(normalBrightness);
            return;
        }
        if (lowSpill < 0 || lowSpill > 2) throw new ArgumentOutOfRangeException("lowSpill");
        int scale = normalBrightness ? 2 : 1;
        if (!colored) { SetGray((byte)(64 * scale)); return; }
        var colors = HighlightPlan(); // Validate the map before changing any lamp.
        byte baseWhite = lowSpill == 2 ? (byte)32 : (lowSpill == 1 ? (byte)48 : (byte)64);
        baseWhite *= (byte)scale;
        SetRange(0, count - 1, baseWhite, baseWhite, baseWhite, false);
        for (int i = 0; i < colors.Count; i++)
        {
            var color = colors[i];
            SetRange(color.Lamp.Id, color.Lamp.Id, (byte)(color.R * scale), (byte)(color.G * scale), (byte)(color.B * scale), i == colors.Count - 1);
        }
    }

    private void SetOrangeBlue(bool normalBrightness)
    {
        // Static keyboard colors captured from the active Spectrum preset. Map its
        // accents by HID usage because the two controllers use different key IDs.
        var accents = HighlightPlan();
        int divisor = normalBrightness ? 1 : 2;
        SetRange(0, count - 1, (byte)(3 / divisor), (byte)(105 / divisor), (byte)(130 / divisor), false);
        for (int i = 0; i < accents.Count; i++)
        {
            var accent = accents[i];
            byte green = (byte)((accent.Lamp.Binding == 0x4C ? 251 : 123) / divisor);
            byte blue = (byte)((accent.Lamp.Binding == 0x4C ? 0 : 76) / divisor);
            SetRange(accent.Lamp.Id, accent.Lamp.Id, (byte)(255 / divisor), green, blue, i == accents.Count - 1);
        }
    }
    internal void SetAutonomous(bool enabled) { Send(new byte[] {6, enabled ? (byte)1 : (byte)0}); }
    internal void SetGray(byte value)
    {
        SetRange(0, count - 1, value, value, value, true);
    }
    private void SetRange(int first, int last, byte r, byte g, byte b, bool complete)
    {
        if (first < 0 || last < first || last >= count) throw new ArgumentOutOfRangeException("first");
        Send(new byte[] {5, complete ? (byte)1 : (byte)0, (byte)(first & 255), (byte)(first >> 8),
            (byte)(last & 255), (byte)(last >> 8), r, g, b, 1}, complete);
    }
    public void Dispose() { handle.Dispose(); }
}
