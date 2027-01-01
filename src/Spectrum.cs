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

internal sealed class Spectrum : IDisposable
{
    internal readonly DeviceInfo Info;
    internal readonly DeviceInfo InputInfo;
    private readonly SafeFileHandle control;
    private readonly SafeFileHandle readerHandle;
    private readonly FileStream reader;
    private LampArray extraLamps;
    internal bool HasExtraDimControl { get { return extraLamps != null; } }
    private static string RecoveryPath { get { return Path.Combine(LegionDim.Folder, "extra-dim-recovery.txt"); } }
    private Spectrum(DeviceInfo info, DeviceInfo inputInfo)
    {
        Info = info;
        InputInfo = inputInfo;
        control = Hid.Open(info.Path, 0, false);
        try
        {
            readerHandle = Hid.Open(inputInfo.Path, 0x80000000, true);
            reader = new FileStream(readerHandle, FileAccess.Read, inputInfo.Caps.InputReportByteLength, true);
        }
        catch { control.Dispose(); if (reader != null) reader.Dispose(); else if (readerHandle != null) readerHandle.Dispose(); throw; }
    }

    internal static Spectrum Open()
    {
        DeviceInfo control = null, input = null;
        foreach (var d in Hid.Discover())
        {
            // Vendor collection only. Never open the keyboard typing collection.
            if (d.Caps.UsagePage == 0xFF89 && d.Caps.Usage == 7 && d.Caps.FeatureReportByteLength == 960) control = d;
            if (d.Caps.UsagePage == 0xFF99 && d.Caps.Usage == 0x10 && d.Caps.InputReportByteLength == 10) input = d;
        }
        if (control != null && input != null) return new Spectrum(control, input);
        throw new IOException("Spectrum control/event collections (048D:C197) not found.");
    }

    internal int GetBrightness()
    {
        var buffer = new byte[Info.Caps.FeatureReportByteLength];
        buffer[0] = 7; buffer[1] = 0xCD; buffer[2] = 1;
        if (!Hid.HidD_SetFeature(control, buffer, buffer.Length)) throw new Win32Exception();
        Array.Clear(buffer, 0, buffer.Length); buffer[0] = 7;
        if (!Hid.HidD_GetFeature(control, buffer, buffer.Length)) throw new Win32Exception();
        if (buffer[0] != 7 || buffer[1] != 0xCD || buffer[4] > 9) throw new IOException("Unexpected brightness response: " + BitConverter.ToString(buffer, 0, 8));
        return buffer[4];
    }

    internal void SetBrightness(int level)
    {
        if (level < 0 || level > 9) throw new ArgumentOutOfRangeException("level");
        var buffer = new byte[Info.Caps.FeatureReportByteLength];
        buffer[0] = 7; buffer[1] = 0xCE; buffer[2] = 1; buffer[4] = (byte)level;
        if (!Hid.HidD_SetFeature(control, buffer, buffer.Length)) throw new Win32Exception();
    }

    private void SetLightingOwner(bool firmware)
    {
        var buffer = new byte[Info.Caps.FeatureReportByteLength];
        buffer[0] = 7; buffer[1] = 0xAA; buffer[2] = 1; buffer[4] = firmware ? (byte)1 : (byte)0;
        if (!Hid.HidD_SetFeature(control, buffer, buffer.Length)) throw new Win32Exception();
    }

    internal void RecoverInterruptedExtraDim()
    {
        if (!File.Exists(RecoveryPath)) return;
        int restoreLevel;
        if (!int.TryParse(File.ReadAllText(RecoveryPath).Trim(), out restoreLevel) || restoreLevel < 0 || restoreLevel > 9)
            throw new IOException("Invalid extra-dim recovery record; lighting left unchanged");
        SetLightingOwner(true);
        using (var lamps = LampArray.Open()) lamps.SetAutonomous(true);
        SetBrightness(restoreLevel);
        File.Delete(RecoveryPath);
        LegionDim.Log("Recovered normal lighting after interrupted extra-dim session");
    }

    internal void BeginExtraDim(int restoreLevel, bool colored = false, int lowSpill = 0, bool normalBrightness = false)
    {
        if (extraLamps != null)
        {
            // Already ours: send the whole takeover again, since sleep can hand the lamps back to
            // the firmware without telling us.
            extraLamps.SetAutonomous(false);
            extraLamps.SetExtraDimColors(colored, lowSpill, normalBrightness);
            SetLightingOwner(false);
            return;
        }
        extraLamps = LampArray.Open();
        try
        {
            File.WriteAllText(RecoveryPath, restoreLevel.ToString());
            extraLamps.SetAutonomous(false);
            extraLamps.SetExtraDimColors(colored, lowSpill, normalBrightness);
            SetLightingOwner(false);
        }
        catch
        {
            if (File.Exists(RecoveryPath)) RestoreColor();
            else { extraLamps.Dispose(); extraLamps = null; }
            throw;
        }
    }

    internal void RestoreColor()
    {
        if (extraLamps == null) return;
        SetLightingOwner(true);
        extraLamps.SetAutonomous(true);
        File.Delete(RecoveryPath);
        extraLamps.Dispose();
        extraLamps = null;
    }

    internal byte[] GetProfileSnapshot()
    {
        var buffer = new byte[Info.Caps.FeatureReportByteLength];
        buffer[0] = 7; buffer[1] = 0xCA; buffer[2] = 0xC0; buffer[3] = 3;
        if (!Hid.HidD_SetFeature(control, buffer, buffer.Length)) throw new Win32Exception();
        Array.Clear(buffer, 0, buffer.Length); buffer[0] = 7;
        if (!Hid.HidD_GetFeature(control, buffer, buffer.Length)) throw new Win32Exception();
        if (buffer[1] != 0xCA || buffer[4] > 6) throw new IOException("Unexpected lighting profile response");
        byte profile = buffer[4];
        Array.Clear(buffer, 0, buffer.Length);
        buffer[0] = 7; buffer[1] = 0xCC; buffer[2] = 0xC0; buffer[3] = 3; buffer[4] = profile;
        if (!Hid.HidD_SetFeature(control, buffer, buffer.Length)) throw new Win32Exception();
        Array.Clear(buffer, 0, buffer.Length); buffer[0] = 7;
        if (!Hid.HidD_GetFeature(control, buffer, buffer.Length)) throw new Win32Exception();
        if (buffer[1] != 0xCC || buffer[4] != profile) throw new IOException("Unexpected lighting effects response");
        return buffer;
    }

    internal int Read(byte[] buffer) { return reader.Read(buffer, 0, buffer.Length); }
    internal void CheckEcho(int level)
    {
        var buffer = new byte[InputInfo.Caps.InputReportByteLength];
        var deadline = DateTime.UtcNow.AddSeconds(3);
        SetBrightness(level);
        while (DateTime.UtcNow < deadline)
        {
            IAsyncResult pending = reader.BeginRead(buffer, 0, buffer.Length, null, null);
            using (var ready = pending.AsyncWaitHandle)
            {
                if (!ready.WaitOne(Math.Max(1, (int)(deadline - DateTime.UtcNow).TotalMilliseconds)))
                {
                    CancelRead();
                    try { reader.EndRead(pending); } catch (IOException) { }
                    throw new IOException("No brightness event received within three seconds");
                }
                int count = reader.EndRead(pending);
                if (count >= 3 && buffer[0] == 5 && buffer[1] == 2 && buffer[2] == level) return;
            }
        }
        throw new IOException("Expected brightness echo not received");
    }
    internal void CancelRead() { Hid.CancelIoEx(readerHandle, IntPtr.Zero); }
    public void Dispose()
    {
        try { RestoreColor(); }
        catch (Exception e) { LegionDim.Log("Lighting restore pending: " + e.Message); }
        finally
        {
            if (extraLamps != null) { extraLamps.Dispose(); extraLamps = null; }
            CancelRead(); reader.Dispose(); control.Dispose();
        }
    }
}
