using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

// Integration check: real tray click handlers, the keyboard's readback, and its
// asynchronous host echoes. Restores the original brightness before exiting.
internal static class BrightnessCheck
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static Tray tray;
    private static ToolStripMenuItem[] items;
    private static object gate;

    private static object Field(string name) { return typeof(Tray).GetField(name, Private).GetValue(tray); }
    private static void Pump(int milliseconds)
    {
        var end = DateTime.UtcNow.AddMilliseconds(milliseconds);
        do { Application.DoEvents(); Thread.Sleep(10); } while (DateTime.UtcNow < end);
    }
    private static void AssertLevel(int level)
    {
        lock (gate)
        {
            int actual = ((Spectrum)Field("active")).GetBrightness();
            if (actual != level || (int)Field("currentLevel") != level)
                throw new Exception("Wrong level: expected=" + level + " actual=" + actual + " state=" + Field("currentLevel"));
        }
        int count = 0;
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i].Checked) count++;
            if (items[i].Checked != (i == level)) throw new Exception("Menu check mismatch at " + i);
        }
        if (count != 1) throw new Exception("Expected exactly one checked brightness item");
    }
    private static void WaitLevel(int level)
    {
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < deadline)
        {
            Pump(30);
            lock (gate)
            {
                if ((int)Field("currentLevel") == level && ((Spectrum)Field("active")).GetBrightness() == level)
                {
                    Pump(20);
                    AssertLevel(level);
                    return;
                }
            }
        }
        AssertLevel(level);
    }
    private static void SaveMenu(ToolStrip menu, string name)
    {
        menu.CreateControl();
        menu.PerformLayout();
        menu.Size = menu.GetPreferredSize(Size.Empty);
        using (var bitmap = new Bitmap(menu.Width, menu.Height))
        {
            menu.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            bitmap.Save(Path.Combine(LegionDim.Folder, name));
        }
    }

    [STAThread]
    private static int Main()
    {
        int original = -1;
        string result = Path.Combine(LegionDim.Folder, "brightness-check.txt");
        try
        {
            using (var probe = Spectrum.Open()) original = probe.GetBrightness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            tray = new Tray();
            gate = Field("activeLock");
            items = (ToolStripMenuItem[])Field("brightnessItems");
            for (int i = 0; i < 50 && Field("active") == null; i++) Pump(50);
            if (Field("active") == null) throw new Exception("Tray did not connect");
            Pump(50);
            for (int level = 0; level <= 9; level++)
            {
                items[level].PerformClick();
                Pump(120);
                AssertLevel(level);
            }
            foreach (int level in new int[] {1,9,0,6,2,9,4,0,6,1}) items[level].PerformClick();
            Pump(200);
            AssertLevel(1);
            items[0].PerformClick(); Pump(100);
            // A host write emits the same type-2 report as firmware Fn+Up.
            int[] nativeLevels = {3,3,9};
            int[] mappedLevels = {1,6,9};
            for (int i = 0; i < nativeLevels.Length; i++)
            {
                lock (gate) ((Spectrum)Field("active")).SetBrightness(nativeLevels[i]);
                WaitLevel(mappedLevels[i]);
            }
            AssertLevel(9);
            items[1].PerformClick(); Pump(100); AssertLevel(1);
            byte[] saved;
            lock (gate) saved = ((Spectrum)Field("active")).GetProfileSnapshot();
            var extra = (ToolStripMenuItem)Field("extraDimItem");
            extra.PerformClick(); Pump(150);
            if (!(bool)Field("extraDimActive") || !extra.Checked || items[1].Checked)
                throw new Exception("Extra dim menu selection did not activate");
            lock (gate)
            {
                if (((Spectrum)Field("active")).GetBrightness() != 1) throw new Exception("Extra dim native level mismatch");
                if (Convert.ToBase64String(saved) != Convert.ToBase64String(((Spectrum)Field("active")).GetProfileSnapshot()))
                    throw new Exception("Extra dim modified stored profile");
            }
            items[1].PerformClick(); Pump(100); AssertLevel(1);
            if ((bool)Field("extraDimActive") || File.Exists(Path.Combine(LegionDim.Folder, "extra-dim-recovery.txt")))
                throw new Exception("Normal brightness selection did not restore lighting");
            var colorExtra = (ToolStripMenuItem)Field("extraDimColorItem");
            colorExtra.PerformClick(); Pump(150);
            if (!(bool)Field("extraDimActive") || !(bool)Field("extraDimColorActive") || !colorExtra.Checked || extra.Checked)
                throw new Exception("Extra Dim Color menu selection did not activate");
            lock (gate)
            {
                if (((Spectrum)Field("active")).GetBrightness() != 1 || Convert.ToBase64String(saved) != Convert.ToBase64String(((Spectrum)Field("active")).GetProfileSnapshot()))
                    throw new Exception("Extra Dim Color changed native brightness or stored profile");
            }
            extra.PerformClick(); Pump(100);
            if (!(bool)Field("extraDimActive") || (bool)Field("extraDimColorActive") || !extra.Checked || colorExtra.Checked)
                throw new Exception("Switch from colored to plain extra dim failed");
            colorExtra.PerformClick(); Pump(100);
            items[1].PerformClick(); Pump(100); AssertLevel(1);
            if ((bool)Field("extraDimActive") || colorExtra.Checked)
                throw new Exception("Normal brightness did not leave Extra Dim Color");
            var lowSpill = (ToolStripMenuItem)Field("extraDimLowSpillItem");
            lowSpill.PerformClick(); Pump(150);
            if (!(bool)Field("extraDimActive") || (int)Field("extraDimLowSpillLevel") != 1 || !lowSpill.Checked || colorExtra.Checked || extra.Checked)
                throw new Exception("Low Spill menu state is wrong");
            lock (gate)
            {
                if (((Spectrum)Field("active")).GetBrightness() != 1 || Convert.ToBase64String(saved) != Convert.ToBase64String(((Spectrum)Field("active")).GetProfileSnapshot()))
                    throw new Exception("Low Spill changed native brightness or stored profile");
            }
            colorExtra.PerformClick(); Pump(100);
            if ((int)Field("extraDimLowSpillLevel") != 0 || lowSpill.Checked || !colorExtra.Checked)
                throw new Exception("Switch from Low Spill to original Color failed");
            lowSpill.PerformClick(); Pump(100);
            extra.PerformClick(); Pump(100);
            if ((int)Field("extraDimLowSpillLevel") != 0 || lowSpill.Checked || !extra.Checked)
                throw new Exception("Switch from Low Spill to original plain mode failed");
            var lowerSpill = (ToolStripMenuItem)Field("extraDimLowerSpillItem");
            lowerSpill.PerformClick(); Pump(150);
            if (!(bool)Field("extraDimActive") || (int)Field("extraDimLowSpillLevel") != 2 || !lowerSpill.Checked || lowSpill.Checked || colorExtra.Checked || extra.Checked)
                throw new Exception("Lower Spill menu state is wrong");
            lock (gate)
            {
                if (((Spectrum)Field("active")).GetBrightness() != 1 || Convert.ToBase64String(saved) != Convert.ToBase64String(((Spectrum)Field("active")).GetProfileSnapshot()))
                    throw new Exception("Lower Spill changed native brightness or stored profile");
            }
            lowSpill.PerformClick(); Pump(100);
            if ((int)Field("extraDimLowSpillLevel") != 1 || lowerSpill.Checked || !lowSpill.Checked)
                throw new Exception("Switch from Lower Spill to Low Spill failed");
            items[1].PerformClick(); Pump(100); AssertLevel(1);
            SaveMenu(((NotifyIcon)Field("icon")).ContextMenuStrip, "tray-menu.png");
            SaveMenu(((ToolStripMenuItem)Field("brightnessMenu")).DropDown, "brightness-menu.png");
            lowerSpill.PerformClick(); Pump(150);
            tray.ExitThread(); tray.Dispose(); tray = null;
            using (var probe = Spectrum.Open())
            {
                if (probe.GetBrightness() != 1 || Convert.ToBase64String(saved) != Convert.ToBase64String(probe.GetProfileSnapshot()))
                    throw new Exception("Exit did not restore prior normal lighting");
                probe.SetBrightness(original);
            }
            File.WriteAllText(result, "PASS: all ten tray choices, native readback, check marks, rapid selections, Fn+Up-style reports, all four extra-dim modes, switching between them, normal-mode restore and restore on Exit. Stored profile unchanged; original brightness restored.\r\n");
            return 0;
        }
        catch (Exception e) { File.WriteAllText(result, e.ToString()); return 1; }
        finally
        {
            if (tray != null)
            {
                try { if (original >= 0 && Field("active") != null) { items[original].PerformClick(); Pump(120); } }
                finally { tray.ExitThread(); tray.Dispose(); }
            }
        }
    }
}
