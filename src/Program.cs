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

// LegionDim.Version is the one place the version is set: the installer and the portable zip read
// it back from the built EXE's product version.
[assembly: System.Reflection.AssemblyTitle("LegionDim")]
[assembly: System.Reflection.AssemblyProduct("LegionDim")]
[assembly: System.Reflection.AssemblyVersion(LegionDim.Version + ".0")]
[assembly: System.Reflection.AssemblyFileVersion(LegionDim.Version + ".0")]
[assembly: System.Reflection.AssemblyInformationalVersion(LegionDim.Version)]

// Narrowly scoped to the Spectrum controller found on this Legion Pro 7.
// No keyboard hooks, EC writes, drivers, network calls, or Lenovo SDK required.
internal static class LegionDim
{
    internal const string Version = "1.1.0";
    internal static readonly string Folder = AppDomain.CurrentDomain.BaseDirectory;
    private static readonly object LogLock = new object();

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length != 0 && args[0] == "--status")
            {
                var lines = new List<string>();
                foreach (DeviceInfo d in Hid.Discover()) lines.Add(d.ToString());
                File.WriteAllLines(Path.Combine(Folder, "status.txt"), lines);
                using (var device = Spectrum.Open()) lines.Add("Brightness: " + device.GetBrightness());
                File.WriteAllLines(Path.Combine(Folder, "status.txt"), lines);
                return 0;
            }
            if (args.Length != 0 && args[0] == "--self-test")
            {
                SelfTest();
                File.WriteAllText(Path.Combine(Folder, "self-test.txt"), "PASS: custom steps, firmware jumps, host echoes and boundaries.\r\n");
                return 0;
            }
            if (args.Length != 0 && args[0] == "--lighting-status")
            {
                using (var lamps = LampArray.Open())
                    File.WriteAllText(Path.Combine(Folder, "lighting-status.txt"), lamps.Description + "\r\n");
                return 0;
            }
            if (args.Length != 0 && args[0] == "--lamp-map")
            {
                using (var lamps = LampArray.Open())
                {
                    var lines = new List<string>();
                    lines.Add("Id,Binding,X,Y,Purpose,RedLevels,GreenLevels,BlueLevels,IntensityLevels");
                    foreach (var lamp in lamps.ReadLamps()) lines.Add(lamp.ToString());
                    File.WriteAllLines(Path.Combine(Folder, "lamp-map.csv"), lines);
                }
                return 0;
            }
            if (args.Length != 0 && args[0] == "--hardware-check")
            {
                using (var device = Spectrum.Open())
                {
                    int before = device.GetBrightness();
                    device.CheckEcho(before);
                    int after = device.GetBrightness();
                    if (after != before) throw new IOException("Brightness changed during hardware check");
                    File.WriteAllText(Path.Combine(Folder, "hardware-check.txt"), "PASS: vendor event received after same-level brightness write; readback=" + after + ". Brightness unchanged.\r\n");
                }
                return 0;
            }
            if (args.Length != 0 && args[0] == "--exit")
                return RequestExit();
            // One copy at a time, whichever copy it is (installed or portable): the session lock is the
            // one setup and --exit watch; the machine-wide lock also stops a copy in another user's
            // session, which would drive the same keyboard.
            using (var single = new Mutex(false, InstanceName))
            {
                if (!single.WaitOne(0)) return 0;
                try
                {
                    Mutex machine = OpenMachineLock();
                    if (machine == null) return 0;
                    using (machine)
                    {
                        try
                        {
                            Log(Settings.Portable ? "Portable mode: settings in " + Settings.FileName : "Installed mode: settings in the registry");
                            Application.EnableVisualStyles();
                            Application.SetCompatibleTextRenderingDefault(false);
                            Application.Run(new Tray(args.Length != 0 && args[0] == "--extra-dim", args.Length != 0 && args[0] == "--extra-dim-color", args.Length == 0 ? 0 : (args[0] == "--extra-dim-lower-spill" ? 2 : (args[0] == "--extra-dim-low-spill" ? 1 : 0))));
                        }
                        finally { machine.ReleaseMutex(); }
                    }
                }
                finally { single.ReleaseMutex(); }
            }
            return 0;
        }
        catch (Exception e)
        {
            Log(e.ToString());
            File.WriteAllText(Path.Combine(Folder, "error.txt"), e.ToString());
            if (args.Length == 0) MessageBox.Show(e.Message, "LegionDim", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    internal const string InstanceName = "Local\\LegionDim-048D-C197";
    internal const string ExitEventName = "Local\\LegionDim-048D-C197.Exit";
    internal const string MachineInstanceName = "Global\\LegionDim-048D-C197";

    // The machine-wide lock, held, or null when another copy holds it. A lock created in another
    // user's session may refuse us access: that copy is running all the same.
    private static Mutex OpenMachineLock()
    {
        Mutex machine;
        try { machine = new Mutex(false, MachineInstanceName); }
        catch (UnauthorizedAccessException) { return null; }
        try
        {
            if (machine.WaitOne(0)) return machine;
        }
        catch (AbandonedMutexException) { return machine; } // its owner ended without releasing: ours now
        machine.Dispose();
        return null;
    }

    // --exit: asks the running copy to exit exactly as its menu's Exit does (restoring extra dim and
    // handing the Fn shortcuts back to the firmware), then waits until it has gone.
    // Returns 0 when it has gone (or none was running), 1 if it was still running after 15 seconds.
    private static int RequestExit()
    {
        EventWaitHandle quit;
        if (!EventWaitHandle.TryOpenExisting(ExitEventName, out quit)) return 0; // none running
        using (quit) quit.Set();
        using (var single = new Mutex(false, InstanceName))
        {
            bool gone;
            try { gone = single.WaitOne(15000); }
            catch (AbandonedMutexException) { gone = true; } // it ended without releasing: gone all the same
            if (gone) single.ReleaseMutex();
            if (!gone) return 1;
        }
        // The lock is released just before the process ends: wait for the process too, so its exe
        // is free (an installer replaces it next).
        int self = Process.GetCurrentProcess().Id;
        foreach (Process other in Process.GetProcessesByName("LegionDim"))
        {
            using (other)
            {
                if (other.Id != self && !other.WaitForExit(5000)) return 1;
            }
        }
        return 0;
    }

    internal static void Log(string message)
    {
        lock (LogLock)
        {
            try
            {
                string path = Path.Combine(Folder, "LegionDim.log");
                if (File.Exists(path) && new FileInfo(path).Length > 128 * 1024)
                    File.WriteAllText(path, "");
                File.AppendAllText(path, DateTimeOffset.Now.ToString("o") + " " + message + Environment.NewLine);
            }
            catch { }
        }
    }

    // Event 2 is also sent for host writes and Fn+Space. Equal levels are echoes.
    // Only upward changes in event 2 are interpreted as Fn+Up. Event 3 is Fn+Down.
    internal static int Map(int previous, int kind, int reported)
    {
        if (reported < 0 || reported > 9) return previous;
        if (kind == 3)
        {
            if (previous > 6) return 6;
            if (previous > 1) return 1;
            return 0;
        }
        if (kind == 2 && reported > previous)
        {
            if (previous < 1) return 1;
            if (previous < 6) return 6;
            return 9;
        }
        return reported;
    }

    private static void SelfTest()
    {
        int[,] examples = {
            {0,2,3,1}, {1,2,3,6}, {1,2,4,6}, {6,2,9,9}, {9,2,9,9},
            {9,3,6,6}, {6,3,3,1}, {1,3,0,0}, {0,3,0,0},
            {1,2,1,1}, {6,2,6,6}, {9,2,9,9}, {6,2,0,0},
            {3,3,0,1}, {4,2,7,6}, {6,2,99,6}
        };
        for (int i = 0; i < examples.GetLength(0); i++)
            if (Map(examples[i,0], examples[i,1], examples[i,2]) != examples[i,3])
                throw new Exception("Mapping self-test failed at " + i);
    }
}
