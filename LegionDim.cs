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
    internal const string Version = "1.0.1";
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

internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "LegionDim";
    private static string Command { get { return "\"" + Application.ExecutablePath + "\""; } }

    internal static bool IsEnabled()
    {
        using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
            return key != null && string.Equals(key.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase);
    }

    internal static void SetEnabled(bool enabled)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (key == null) throw new IOException("Cannot open your Windows startup settings");
            if (enabled) key.SetValue(ValueName, Command, RegistryValueKind.String);
            else key.DeleteValue(ValueName, false);
        }
    }
}

// Check for updates: the only network access LegionDim makes, and only when chosen from the menu.
// Reads the latest GitHub release; an installed copy can download its installer, check it against
// the release's SHA256SUMS.txt, and run it (setup then closes this copy and starts the new one).
internal static class Updater
{
    internal const string Repository = "motormaroon/LegionDim";
    // Not const so tests can point it at local files.
    internal static string LatestUrl = "https://api.github.com/repos/" + Repository + "/releases/latest";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\LegionDim-4B0CBC97-3013-41DA-8D67-18FD2EC5EC24_is1";
    internal const string SumsName = "SHA256SUMS.txt";

    internal sealed class Release
    {
        internal Version Version;
        internal string Tag, Page, SetupName, SetupUrl, SumsUrl;
    }

    internal static Version Current { get { return new Version(LegionDim.Version); } }

    // True when this EXE is the one setup installed (not a portable or development copy).
    internal static bool IsInstalledCopy
    {
        get
        {
            if (Settings.Portable) return false;
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey))
                {
                    string location = key == null ? null : key.GetValue("InstallLocation") as string;
                    if (string.IsNullOrEmpty(location)) return false;
                    return string.Equals(Path.GetFullPath(location).TrimEnd('\\'), Path.GetFullPath(LegionDim.Folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }
    }

    private static System.Net.WebClient Client()
    {
        System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
        var client = new System.Net.WebClient();
        client.Headers[System.Net.HttpRequestHeader.UserAgent] = "LegionDim-update-check";
        return client;
    }

    internal static Release Latest()
    {
        string json;
        try
        {
            using (var client = Client())
            {
                client.Headers[System.Net.HttpRequestHeader.Accept] = "application/vnd.github+json";
                json = client.DownloadString(LatestUrl);
            }
        }
        catch (System.Net.WebException e)
        {
            var response = e.Response as System.Net.HttpWebResponse;
            if (response != null && response.StatusCode == System.Net.HttpStatusCode.NotFound)
                throw new IOException("No published release was found on GitHub.");
            throw new IOException("GitHub could not be reached: " + e.Message);
        }
        var data = (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json);
        var release = new Release { Tag = data["tag_name"] as string, Page = data["html_url"] as string };
        Version parsed;
        if (release.Tag == null || !Version.TryParse(release.Tag.TrimStart('v', 'V'), out parsed))
            throw new IOException("The latest release has an unexpected tag: " + release.Tag);
        release.Version = parsed;
        foreach (object entry in (object[])data["assets"])
        {
            var asset = (Dictionary<string, object>)entry;
            string name = asset["name"] as string, url = asset["browser_download_url"] as string;
            if (name == null || url == null) continue;
            if (string.Equals(name, SumsName, StringComparison.OrdinalIgnoreCase)) release.SumsUrl = url;
            else if (name.StartsWith("LegionDim-Setup-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                release.SetupName = name;
                release.SetupUrl = url;
            }
        }
        return release;
    }

    // Downloads the release's installer to %TEMP%\LegionDim-update and returns its path, once its
    // SHA-256 matches the release's SHA256SUMS.txt.
    internal static string DownloadSetup(Release release)
    {
        if (release.SetupUrl == null || release.SumsUrl == null)
            throw new IOException("The release has no installer or no " + SumsName + ".");
        string expected = null;
        using (var client = Client())
        {
            foreach (string line in client.DownloadString(release.SumsUrl).Split('\n'))
            {
                string[] parts = line.Trim().Split(new[] { ' ', '\t' }, 2, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && string.Equals(parts[1].Trim().TrimStart('*'), release.SetupName, StringComparison.OrdinalIgnoreCase))
                    expected = parts[0].ToLowerInvariant();
            }
            if (expected == null) throw new IOException(SumsName + " has no entry for " + release.SetupName + ".");
            string folder = Path.Combine(Path.GetTempPath(), "LegionDim-update");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, Path.GetFileName(release.SetupName));
            client.DownloadFile(release.SetupUrl, path);
            string actual;
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var file = File.OpenRead(path))
                actual = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
            if (actual != expected)
            {
                File.Delete(path);
                throw new IOException("The downloaded installer failed its checksum check and was deleted.");
            }
            return path;
        }
    }
}

// About LegionDim: the app's icon, name, version, whether this copy is installed or portable, the
// license, and a link to the GitHub page. Only one is open at a time; choosing About again brings
// it to the front.
internal sealed class AboutDialog : Form
{
    private static AboutDialog open;

    internal static void ShowSingle()
    {
        if (open != null && !open.IsDisposed)
        {
            open.Activate();
            return;
        }
        open = new AboutDialog();
        open.FormClosed += delegate { open = null; };
        open.Show();
        open.Activate();
    }

    internal AboutDialog()
    {
        Text = "About LegionDim";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Font;
        Font = SystemFonts.MessageBoxFont;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);

        using (var resource = typeof(AboutDialog).Assembly.GetManifestResourceStream("LegionDim.ico"))
        {
            if (resource != null)
            {
                Icon = new Icon(resource);
            }
        }

        var layout = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Dock = DockStyle.Fill };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        int iconSize = LogicalToDeviceUnits(64);
        var picture = new PictureBox
        {
            Size = new Size(iconSize, iconSize),
            SizeMode = PictureBoxSizeMode.Zoom,
            Margin = new Padding(0, 0, 16, 0),
            Image = LargestIconFrame(),
        };
        layout.Controls.Add(picture, 0, 0);
        layout.SetRowSpan(picture, 2);

        var text = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        text.Controls.Add(new Label { AutoSize = true, Text = "LegionDim", Font = new Font(Font.FontFamily, Font.Size * 1.6f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 2) });
        text.Controls.Add(new Label { AutoSize = true, Text = "Version " + LegionDim.Version + (Settings.Portable ? " (portable)" : Updater.IsInstalledCopy ? " (installed)" : ""), Margin = new Padding(0, 0, 0, 10) });
        text.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(LogicalToDeviceUnits(340), 0), Text = "Keyboard backlight helper for the Lenovo Legion Pro 7 16IAX10H. Not affiliated with Lenovo.", Margin = new Padding(0, 0, 0, 10) });
        text.Controls.Add(new Label { AutoSize = true, Text = "MIT License", Margin = new Padding(0, 0, 0, 2) });
        var link = new LinkLabel { AutoSize = true, Text = "github.com/" + Updater.Repository, Margin = new Padding(0, 0, 0, 12) };
        link.LinkClicked += delegate
        {
            try { Process.Start("https://github.com/" + Updater.Repository); }
            catch (Exception e) { LegionDim.Log("Cannot open the GitHub page: " + e.Message); }
        };
        text.Controls.Add(link);
        layout.Controls.Add(text, 1, 0);

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true, MinimumSize = new Size(LogicalToDeviceUnits(80), 0), Anchor = AnchorStyles.Right };
        ok.Click += delegate { Close(); };
        layout.Controls.Add(ok, 1, 1);
        AcceptButton = ok;
        CancelButton = ok;

        Controls.Add(layout);
    }

    // The ICO's largest frame as an image. make_icon.py stores each frame as a PNG, which
    // Icon.ToBitmap cannot read, so the frame is taken from the file's directory directly.
    private static Image LargestIconFrame()
    {
        try
        {
            byte[] ico;
            using (var resource = typeof(AboutDialog).Assembly.GetManifestResourceStream("LegionDim.ico"))
            {
                if (resource == null) return null;
                var buffer = new MemoryStream();
                resource.CopyTo(buffer);
                ico = buffer.ToArray();
            }
            int count = BitConverter.ToUInt16(ico, 4), best = -1, bestSize = 0;
            for (int i = 0; i < count; i++)
            {
                int entry = 6 + 16 * i, size = ico[entry] == 0 ? 256 : ico[entry];
                if (size > bestSize) { bestSize = size; best = entry; }
            }
            if (best < 0) return null;
            int length = BitConverter.ToInt32(ico, best + 8), offset = BitConverter.ToInt32(ico, best + 12);
            using (var frame = new MemoryStream(ico, offset, length))
                return new Bitmap(Image.FromStream(frame));
        }
        catch (Exception e)
        {
            LegionDim.Log("Cannot read the icon for About: " + e.Message);
            return null;
        }
    }
}

// Portable mode: when LegionDim.ini sits beside the EXE, settings are kept there instead of the
// registry. The portable zip ships that file; the installer never does.
internal static class Settings
{
    internal const string FileName = "LegionDim.ini";
    private static readonly string FullPath = Path.Combine(LegionDim.Folder, FileName);
    internal static readonly bool Portable = File.Exists(FullPath);

    // The value of "name=value" in the file, or null. Lines starting with ; or # are comments.
    internal static string Read(string name)
    {
        foreach (string raw in File.ReadAllLines(FullPath))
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
    internal static void Write(string name, string value)
    {
        var lines = new List<string>(File.Exists(FullPath) ? File.ReadAllLines(FullPath) : new string[0]);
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
        string temporary = FullPath + ".tmp";
        File.WriteAllLines(temporary, lines);
        File.Copy(temporary, FullPath, true);
        File.Delete(temporary);
    }
}

// The tray menu's colours. Dark (the default) is white on true black, Light black on true white:
// no grey backgrounds. Text against its background is at least 7:1 (WCAG AAA) in every state,
// including disabled items; lines are at least 6.9:1. Windows' high-contrast mode overrides both
// with the user's own system colours.
internal sealed class Theme
{
    internal readonly Color Back, Text, Disabled, Line, Hover, HoverText;

    private Theme(Color back, Color text, Color disabled, Color line, Color hover, Color hoverText)
    {
        Back = back; Text = text; Disabled = disabled; Line = line; Hover = hover; HoverText = hoverText;
    }

    internal static readonly Theme Dark = new Theme(
        Color.FromArgb(0x00, 0x00, 0x00), Color.FromArgb(0xFF, 0xFF, 0xFF), Color.FromArgb(0xA0, 0xA0, 0xA0),
        Color.FromArgb(0xA0, 0xA0, 0xA0), Color.FromArgb(0x1A, 0x3A, 0x5C), Color.FromArgb(0xFF, 0xFF, 0xFF));

    internal static readonly Theme Light = new Theme(
        Color.FromArgb(0xFF, 0xFF, 0xFF), Color.FromArgb(0x00, 0x00, 0x00), Color.FromArgb(0x55, 0x55, 0x55),
        Color.FromArgb(0x5A, 0x5A, 0x5A), Color.FromArgb(0xCC, 0xE4, 0xF7), Color.FromArgb(0x00, 0x00, 0x00));

    // The theme to draw with: the chosen one, unless Windows is in high-contrast mode.
    internal static Theme Effective(Theme chosen)
    {
        if (!SystemInformation.HighContrast) return chosen;
        return new Theme(SystemColors.Menu, SystemColors.MenuText, SystemColors.GrayText,
            SystemColors.MenuText, SystemColors.Highlight, SystemColors.HighlightText);
    }
}

// The Theme submenu, the saved choice, and painting a menu (with all its submenus) in a theme.
// Kept apart from Tray so it can be tested without opening the keyboard controller.
internal static class MenuTheme
{
    private const string SettingsKey = @"Software\LegionDim";
    private const string ValueName = "Theme";
    private static readonly Theme[] Themes = { Theme.Dark, Theme.Light };
    private static readonly string[] Names = { "Dark", "Light" };

    // 0 Dark (the default, also when unset or unreadable), 1 Light.
    // Portable copies keep it in LegionDim.ini as Theme=Dark or Theme=Light; installed ones in the registry.
    internal static int Load()
    {
        try
        {
            if (Settings.Portable)
            {
                int index = Array.FindIndex(Names, n => string.Equals(n, Settings.Read(ValueName), StringComparison.OrdinalIgnoreCase));
                return index >= 0 ? index : 0;
            }
            using (var key = Registry.CurrentUser.OpenSubKey(SettingsKey))
            {
                object value = key == null ? null : key.GetValue(ValueName);
                if (value is int && (int)value >= 0 && (int)value < Themes.Length) return (int)value;
            }
        }
        catch (Exception e) { LegionDim.Log("Cannot read theme: " + e.Message); }
        return 0;
    }

    internal static void Save(int theme)
    {
        if (Settings.Portable)
        {
            Settings.Write(ValueName, Names[theme]);
            return;
        }
        using (var key = Registry.CurrentUser.CreateSubKey(SettingsKey))
        {
            if (key == null) throw new IOException("Cannot open LegionDim's settings");
            key.SetValue(ValueName, theme, RegistryValueKind.DWord);
        }
    }

    internal static ToolStripMenuItem CreateMenu(Action<int> chosen)
    {
        var menu = new ToolStripMenuItem("Theme") { Name = "Theme" };
        for (int i = 0; i < Names.Length; i++)
        {
            int index = i;
            var item = new ToolStripMenuItem(Names[i]) { Tag = index };
            item.Click += delegate { chosen(index); };
            menu.DropDownItems.Add(item);
        }
        return menu;
    }

    internal static void Apply(ContextMenuStrip menu, int theme)
    {
        var renderer = new ThemedMenuRenderer(Theme.Effective(Themes[theme]));
        menu.Renderer = renderer;
        ApplyToItems(menu.Items, renderer, theme);
    }

    // Each submenu is its own window and keeps the renderer it first opened with: set them all.
    private static void ApplyToItems(ToolStripItemCollection items, ToolStripRenderer renderer, int theme)
    {
        foreach (ToolStripItem item in items)
        {
            var parent = item as ToolStripMenuItem;
            if (parent == null) continue;
            if (parent.Tag is int && parent.OwnerItem != null && parent.OwnerItem.Name == "Theme")
                parent.Checked = (int)parent.Tag == theme;
            if (parent.HasDropDownItems)
            {
                parent.DropDown.Renderer = renderer;
                ApplyToItems(parent.DropDownItems, renderer, theme);
            }
        }
    }
}

// Draws a menu in a Theme: the stock renderer's colours come from the table below, and the text,
// arrows and check marks (which it would draw in black, or Windows' grey when disabled) are drawn
// in the theme's colours.
internal sealed class ThemedMenuRenderer : ToolStripProfessionalRenderer
{
    private const char Check = (char)0x2713;
    private readonly Theme theme;

    internal ThemedMenuRenderer(Theme theme) : base(new ThemedMenuColors(theme))
    {
        this.theme = theme;
        RoundedEdges = false;
    }

    private Color TextFor(ToolStripItem item)
    {
        if (item == null) return theme.Text;
        if (!item.Enabled) return theme.Disabled;
        return item.Selected ? theme.HoverText : theme.Text;
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (!e.Item.Enabled)
        {
            // The stock renderer ignores TextColor for disabled items and uses Windows' grey.
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, theme.Disabled, e.TextFormat);
            return;
        }
        e.TextColor = TextFor(e.Item);
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = TextFor(e.Item);
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        TextRenderer.DrawText(e.Graphics, Check.ToString(), e.Item.Font, e.ImageRectangle, TextFor(e.Item),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }
}

internal sealed class ThemedMenuColors : ProfessionalColorTable
{
    private readonly Theme theme;

    internal ThemedMenuColors(Theme theme)
    {
        this.theme = theme;
        UseSystemColors = false;
    }

    public override Color ToolStripDropDownBackground { get { return theme.Back; } }
    public override Color ImageMarginGradientBegin { get { return theme.Back; } }
    public override Color ImageMarginGradientMiddle { get { return theme.Back; } }
    public override Color ImageMarginGradientEnd { get { return theme.Back; } }
    public override Color MenuBorder { get { return theme.Line; } }
    public override Color MenuItemBorder { get { return theme.Hover; } }
    public override Color MenuItemSelected { get { return theme.Hover; } }
    public override Color MenuItemSelectedGradientBegin { get { return theme.Hover; } }
    public override Color MenuItemSelectedGradientEnd { get { return theme.Hover; } }
    public override Color MenuItemPressedGradientBegin { get { return theme.Hover; } }
    public override Color MenuItemPressedGradientMiddle { get { return theme.Hover; } }
    public override Color MenuItemPressedGradientEnd { get { return theme.Hover; } }
    public override Color SeparatorDark { get { return theme.Line; } }
    public override Color SeparatorLight { get { return theme.Back; } }
    public override Color CheckBackground { get { return theme.Back; } }
    public override Color CheckSelectedBackground { get { return theme.Hover; } }
    public override Color CheckPressedBackground { get { return theme.Hover; } }
}

internal sealed class Tray : ApplicationContext
{
    private readonly NotifyIcon icon;
    private readonly Icon applicationIcon;
    private readonly ToolStripMenuItem autoStartItem;
    private readonly ToolStripMenuItem updateItem;
    private readonly ContextMenuStrip menu = new ContextMenuStrip();
    // "LegionDim.exe --exit" signals this; Windows waits on it for us and the UI thread exits.
    private readonly EventWaitHandle exitRequest = new EventWaitHandle(false, EventResetMode.AutoReset, LegionDim.ExitEventName);
    private readonly RegisteredWaitHandle exitWait;
    private int theme = MenuTheme.Load();
    private readonly ToolStripMenuItem brightnessMenu;
    private readonly ToolStripMenuItem extraDimItem;
    private readonly ToolStripMenuItem extraDimColorItem;
    private readonly ToolStripMenuItem extraDimLowSpillItem;
    private readonly ToolStripMenuItem extraDimLowerSpillItem;
    private readonly ToolStripMenuItem[] brightnessItems = new ToolStripMenuItem[10];
    private readonly Control dispatcher = new Control();
    private readonly Thread worker;
    private volatile bool stopping;
    private Spectrum active;
    private readonly object activeLock = new object();
    private int currentLevel = -1;
    private bool extraDimActive;
    private bool extraDimColorActive;
    private int extraDimLowSpillLevel;
    private int beforeExtraDim;
    private bool startExtraDim;
    private bool startExtraDimColor;
    private int startExtraDimLowSpill;
    private readonly List<PendingEcho> pendingEchoes = new List<PendingEcho>();

    private sealed class PendingEcho
    {
        internal int Level;
        internal long SentAt;
    }

    private static string BrightnessLabel(int level)
    {
        return level == 0 ? "Off" : ((level + 1) * 10) + "%";
    }

    internal Tray(bool tryExtraDim = false, bool tryExtraDimColor = false, int tryExtraDimLowSpill = 0)
    {
        startExtraDim = tryExtraDim || tryExtraDimColor || tryExtraDimLowSpill > 0;
        startExtraDimColor = tryExtraDimColor || tryExtraDimLowSpill > 0;
        startExtraDimLowSpill = tryExtraDimLowSpill;
        dispatcher.CreateControl();
        brightnessMenu = new ToolStripMenuItem("Brightness: connecting");
        extraDimItem = new ToolStripMenuItem("Extra Dim (White)");
        extraDimItem.ToolTipText = "Static dim white below the lowest native setting. Choose a normal level to restore your lighting.";
        extraDimItem.Click += delegate { SelectExtraDim(); };
        extraDimColorItem = new ToolStripMenuItem("Extra Dim (Color)");
        extraDimColorItem.ToolTipText = "Dim white with pink key highlights and a yellow Delete key.";
        extraDimColorItem.Click += delegate { SelectExtraDim(true); };
        extraDimLowSpillItem = new ToolStripMenuItem("Extra Dim (Color, Low Spill)");
        extraDimLowSpillItem.ToolTipText = "Dimmer white keys with the same stronger pink and yellow highlights.";
        extraDimLowSpillItem.Click += delegate { SelectExtraDim(true, 1); };
        extraDimLowerSpillItem = new ToolStripMenuItem("Extra Dim (Color, Lower Spill)");
        extraDimLowerSpillItem.ToolTipText = "Even dimmer white keys, retaining the same strong pink and yellow highlights.";
        extraDimLowerSpillItem.Click += delegate { SelectExtraDim(true, 2); };
        for (int i = 0; i < brightnessItems.Length; i++)
        {
            int level = i;
            var item = new ToolStripMenuItem(BrightnessLabel(level));
            item.Click += delegate { SelectBrightness(level); };
            brightnessItems[i] = item;
            brightnessMenu.DropDownItems.Add(item);
            if (i == 0)
            {
                brightnessMenu.DropDownItems.Add(extraDimItem);
                brightnessMenu.DropDownItems.Add(extraDimColorItem);
                brightnessMenu.DropDownItems.Add(extraDimLowSpillItem);
                brightnessMenu.DropDownItems.Add(extraDimLowerSpillItem);
            }
        }
        menu.Items.Add(brightnessMenu);
        var title = new ToolStripMenuItem("Fn arrows: 0 / 20 / 70 / 100%");
        title.Enabled = false;
        menu.Items.Add(title);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuTheme.CreateMenu(SelectTheme));
        autoStartItem = new ToolStripMenuItem("Start with Windows");
        autoStartItem.ToolTipText = "Launch LegionDim when you sign in.";
        autoStartItem.Click += delegate
        {
            try
            {
                bool enabled = !AutoStart.IsEnabled();
                AutoStart.SetEnabled(enabled);
                LegionDim.Log("Start with Windows: " + (enabled ? "on" : "off"));
            }
            catch (Exception e)
            {
                LegionDim.Log("Cannot change autostart: " + e.Message);
                MessageBox.Show("Could not change Start with Windows.\r\n\r\n" + e.Message, "LegionDim", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            RefreshAutoStart();
        };
        menu.Items.Add(autoStartItem);
        menu.Opening += delegate { RefreshAutoStart(); RefreshBrightness(); };
        RefreshAutoStart();
        RefreshBrightness();
        updateItem = new ToolStripMenuItem("Check for updates");
        updateItem.ToolTipText = "Version " + LegionDim.Version + ". Looks for a newer release on GitHub.";
        updateItem.Click += delegate { CheckForUpdates(); };
        menu.Items.Add(updateItem);
        menu.Items.Add("About LegionDim", null, delegate { AboutDialog.ShowSingle(); });
        menu.Items.Add("Open log", null, delegate { Process.Start("notepad.exe", "\"" + Path.Combine(LegionDim.Folder, "LegionDim.log") + "\""); });
        menu.Items.Add("Exit (restore normal Fn steps)", null, delegate { ExitThread(); });
        MenuTheme.Apply(menu, theme);
        // Turning Windows' high-contrast mode on or off changes the colours to draw with.
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        using (var resource = typeof(Tray).Assembly.GetManifestResourceStream("LegionDim.ico"))
        {
            if (resource == null) throw new IOException("Embedded LegionDim icon not found");
            applicationIcon = new Icon(resource, SystemInformation.SmallIconSize);
        }
        icon = new NotifyIcon { Icon = applicationIcon, Text = "LegionDim: connecting", ContextMenuStrip = menu, Visible = true };
        worker = new Thread(Run) { IsBackground = true, Name = "Spectrum brightness events" };
        worker.Start();
        exitWait = ThreadPool.RegisterWaitForSingleObject(exitRequest, delegate
        {
            if (stopping) return;
            LegionDim.Log("Exit requested from the command line");
            try { dispatcher.BeginInvoke((Action)delegate { if (!stopping) ExitThread(); }); }
            catch (InvalidOperationException) { }
        }, null, Timeout.Infinite, false);
    }

    private void RefreshBrightness()
    {
        lock (activeLock)
        {
            brightnessMenu.Enabled = active != null && currentLevel >= 0;
            string extraName = extraDimLowSpillLevel == 2 ? "Extra Dim (Color, Lower Spill)" : (extraDimLowSpillLevel == 1 ? "Extra Dim (Color, Low Spill)" : (extraDimColorActive ? "Extra Dim (Color)" : "Extra Dim (White)"));
            brightnessMenu.Text = brightnessMenu.Enabled ? "Brightness: " + (extraDimActive ? extraName : BrightnessLabel(currentLevel)) : "Brightness: unavailable";
            extraDimItem.Checked = brightnessMenu.Enabled && extraDimActive && !extraDimColorActive;
            extraDimColorItem.Checked = brightnessMenu.Enabled && extraDimActive && extraDimColorActive && extraDimLowSpillLevel == 0;
            extraDimLowSpillItem.Checked = brightnessMenu.Enabled && extraDimActive && extraDimLowSpillLevel == 1;
            extraDimLowerSpillItem.Checked = brightnessMenu.Enabled && extraDimActive && extraDimLowSpillLevel == 2;
            for (int i = 0; i < brightnessItems.Length; i++)
                brightnessItems[i].Checked = brightnessMenu.Enabled && !extraDimActive && i == currentLevel;
        }
    }

    private void NotifyBrightness()
    {
        if (stopping) return;
        try { dispatcher.BeginInvoke((Action)delegate { if (!stopping) RefreshBrightness(); }); }
        catch (InvalidOperationException) { }
    }

    private void SelectBrightness(int level)
    {
        try
        {
            lock (activeLock)
            {
                if (active == null) throw new IOException("Keyboard is not connected. Please try again when it reconnects.");
                RestoreExtraDimLocked();
                WriteBrightnessLocked(level);
                LegionDim.Log("Tray brightness: " + BrightnessLabel(level));
            }
        }
        catch (Exception e)
        {
            LegionDim.Log("Cannot set tray brightness: " + e.Message);
            MessageBox.Show("Could not set keyboard brightness.\r\n\r\n" + e.Message, "LegionDim", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        RefreshBrightness();
    }

    private void SelectExtraDim(bool colored = false, int lowSpill = 0)
    {
        try
        {
            lock (activeLock)
            {
                if (active == null) throw new IOException("Keyboard is not connected. Please try again when it reconnects.");
                if (!extraDimActive)
                {
                    beforeExtraDim = currentLevel;
                    active.BeginExtraDim(beforeExtraDim, colored, lowSpill);
                    extraDimActive = true;
                }
                else active.BeginExtraDim(beforeExtraDim, colored, lowSpill);
                extraDimColorActive = colored;
                extraDimLowSpillLevel = colored ? lowSpill : 0;
                WriteBrightnessLocked(1);
                LegionDim.Log(colored ? (lowSpill == 2 ? "Extra Dim (Color, Lower Spill): white base 32" : (lowSpill == 1 ? "Extra Dim (Color, Low Spill): white base 48" : "Extra Dim (Color): white base 64")) + ", ten pink keys and yellow Delete at up to 96; native level 1" : "Extra Dim (White): static RGB 64/64/64 at native level 1");
            }
        }
        catch (Exception e)
        {
            LegionDim.Log("Cannot enable extra dim: " + e.Message);
            lock (activeLock)
            {
                if (active != null && active.HasExtraDimControl)
                {
                    try { RestoreExtraDimLocked(); WriteBrightnessLocked(beforeExtraDim); }
                    catch (Exception restoreError) { LegionDim.Log("Extra dim rollback pending: " + restoreError.Message); }
                }
            }
            MessageBox.Show("Could not enable extra dim.\r\n\r\n" + e.Message, "LegionDim", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        RefreshBrightness();
    }

    private void RestoreExtraDimLocked()
    {
        if (!extraDimActive && !active.HasExtraDimControl) return;
        active.RestoreColor();
        extraDimActive = false;
        extraDimColorActive = false;
        extraDimLowSpillLevel = 0;
        LegionDim.Log("Extra dim ended; firmware lighting restored");
    }

    // UI writes and firmware corrections share this lock and state. Track our
    // replies so an upward tray selection is never mistaken for another Fn+Up.
    private void WriteBrightnessLocked(int level)
    {
        var echo = new PendingEcho { Level = level, SentAt = Stopwatch.GetTimestamp() };
        pendingEchoes.Add(echo);
        try { active.SetBrightness(level); }
        catch { pendingEchoes.Remove(echo); throw; }
        currentLevel = level;
    }

    private void ProcessBrightnessEventLocked(int kind, int reported)
    {
        long now = Stopwatch.GetTimestamp();
        pendingEchoes.RemoveAll(delegate(PendingEcho echo) { return now - echo.SentAt > 2 * Stopwatch.Frequency; });
        if (kind == 2)
        {
            int index = pendingEchoes.FindIndex(delegate(PendingEcho echo) { return echo.Level == reported; });
            if (index >= 0)
            {
                pendingEchoes.RemoveAt(index);
                if (reported == currentLevel) return;
                // Some firmware writes do not emit an echo. A later real Fn
                // event can therefore match an old pending value. Ignore it
                // only if the device has already moved beyond that report.
                if (active.GetBrightness() != reported) return;
            }
        }
        if (extraDimActive)
        {
            RestoreExtraDimLocked();
            int normal = kind == 3 ? 0 : 1;
            currentLevel = reported;
            if (reported != normal) WriteBrightnessLocked(normal);
            NotifyBrightness();
            return;
        }
        int target = LegionDim.Map(currentLevel, kind, reported);
        if (reported == currentLevel && target == currentLevel) return;
        LegionDim.Log("Event=" + kind + " previous=" + currentLevel + " firmware=" + reported + " target=" + target);
        // The reported level is already on the device, including if a correction fails.
        currentLevel = reported;
        if (target != reported) WriteBrightnessLocked(target);
        NotifyBrightness();
    }

    // Runs the network work off the UI thread; each answer comes back to the UI thread as a dialog.
    private void CheckForUpdates()
    {
        updateItem.Enabled = false;
        updateItem.Text = "Checking for updates\u2026";
        ThreadPool.QueueUserWorkItem(delegate
        {
            Updater.Release release = null;
            Exception error = null;
            try { release = Updater.Latest(); }
            catch (Exception e) { error = e; }
            OnUi(delegate { ShowUpdateResult(release, error); });
        });
    }

    private void ShowUpdateResult(Updater.Release release, Exception error)
    {
        ResetUpdateItem();
        const string title = "LegionDim updates";
        if (error != null)
        {
            LegionDim.Log("Update check failed: " + error.Message);
            MessageBox.Show("Couldn't check for updates.\r\n\r\n" + error.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        LegionDim.Log("Update check: latest " + release.Version + ", this copy " + LegionDim.Version);
        if (release.Version <= Updater.Current)
        {
            MessageBox.Show("You have the latest version (" + LegionDim.Version + ").", title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string available = "LegionDim " + release.Version + " is available. You have " + LegionDim.Version + ".";
        bool canInstall = Updater.IsInstalledCopy && release.SetupUrl != null && release.SumsUrl != null;
        if (!canInstall)
        {
            string why = Settings.Portable ? "This is a portable copy: download the new zip from the release page." : "Download it from the release page.";
            if (MessageBox.Show(available + "\r\n\r\n" + why + "\r\n\r\nOpen the release page?", title, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                Process.Start(release.Page);
            return;
        }
        if (MessageBox.Show(available + "\r\n\r\nDownload and install it now? LegionDim will close and restart. If an Extra Dim mode is on, choose it again afterwards.",
                title, MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
            return;
        updateItem.Enabled = false;
        updateItem.Text = "Downloading update\u2026";
        ThreadPool.QueueUserWorkItem(delegate
        {
            string setup = null;
            Exception failed = null;
            try { setup = Updater.DownloadSetup(release); }
            catch (Exception e) { failed = e; }
            OnUi(delegate
            {
                ResetUpdateItem();
                if (failed != null)
                {
                    LegionDim.Log("Update download failed: " + failed.Message);
                    MessageBox.Show("Couldn't download the update.\r\n\r\n" + failed.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                LegionDim.Log("Running " + setup);
                // Setup closes this copy with --exit and starts the new one when it finishes.
                Process.Start(setup, "/SILENT /SUPPRESSMSGBOXES /NORESTART");
            });
        });
    }

    private void ResetUpdateItem()
    {
        updateItem.Text = "Check for updates";
        updateItem.Enabled = true;
    }

    private void OnUi(Action action)
    {
        if (stopping) return;
        try { dispatcher.BeginInvoke((Action)delegate { if (!stopping) action(); }); }
        catch (InvalidOperationException) { }
    }

    private void SelectTheme(int selected)
    {
        theme = selected;
        try { MenuTheme.Save(theme); }
        catch (Exception e) { LegionDim.Log("Cannot save theme: " + e.Message); }
        MenuTheme.Apply(menu, theme);
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (stopping || (e.Category != UserPreferenceCategory.Accessibility && e.Category != UserPreferenceCategory.Color)) return;
        try { dispatcher.BeginInvoke((Action)delegate { if (!stopping) MenuTheme.Apply(menu, theme); }); }
        catch (InvalidOperationException) { }
    }

    private void RefreshAutoStart()
    {
        try
        {
            autoStartItem.Checked = AutoStart.IsEnabled();
            autoStartItem.Enabled = true;
        }
        catch (Exception e)
        {
            autoStartItem.Enabled = false;
            LegionDim.Log("Cannot read autostart: " + e.Message);
        }
    }

    private void SetText(string text)
    {
        if (stopping) return;
        try { dispatcher.BeginInvoke((Action)delegate { if (!stopping) icon.Text = text; }); }
        catch (InvalidOperationException) { }
    }

    private void Run()
    {
        string lastError = null;
        while (!stopping)
        {
            try
            {
                var device = Spectrum.Open();
                try
                {
                    lock (activeLock)
                    {
                        if (stopping) return;
                        device.RecoverInterruptedExtraDim();
                        currentLevel = device.GetBrightness();
                        extraDimActive = false;
                        extraDimColorActive = false;
                        extraDimLowSpillLevel = 0;
                        pendingEchoes.Clear();
                        active = device;
                        LegionDim.Log("Connected; level=" + currentLevel + "; " + device.Info);
                    }
                    NotifyBrightness();
                    if (startExtraDim)
                    {
                        startExtraDim = false;
                        dispatcher.BeginInvoke((Action)delegate { if (!stopping) SelectExtraDim(startExtraDimColor, startExtraDimLowSpill); });
                    }
                    SetText("LegionDim: Fn arrows 0 / 20 / 70 / 100%");
                    lastError = null;
                    // Do not alter brightness at startup. Wait for a user action.
                    byte[] report = new byte[device.InputInfo.Caps.InputReportByteLength];
                    while (!stopping)
                    {
                        int read = device.Read(report);
                        if (read == 0) throw new IOException("Keyboard disconnected");
                        if (read < 3 || report[0] != 5 || (report[1] != 2 && report[1] != 3) || report[2] > 9) continue;
                        lock (activeLock)
                        {
                            if (stopping) return;
                            ProcessBrightnessEventLocked(report[1], report[2]);
                        }
                    }
                }
                finally
                {
                    lock (activeLock)
                    {
                        active = null;
                        currentLevel = -1;
                        pendingEchoes.Clear();
                        device.Dispose();
                    }
                }
            }
            catch (Exception e)
            {
                if (stopping) return;
                if (lastError != e.Message) { LegionDim.Log("Waiting for keyboard: " + e.Message); lastError = e.Message; }
                SetText("LegionDim: waiting for keyboard (see log)");
            }
            finally
            {
                lock (activeLock) { active = null; currentLevel = -1; extraDimActive = false; extraDimColorActive = false; extraDimLowSpillLevel = 0; pendingEchoes.Clear(); }
                NotifyBrightness();
            }
            for (int i = 0; i < 20 && !stopping; i++) Thread.Sleep(100);
        }
    }

    protected override void ExitThreadCore()
    {
        stopping = true;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; // a static event: unhook or leak
        exitWait.Unregister(null);
        exitRequest.Dispose();
        lock (activeLock)
        {
            if (active != null)
            {
                try
                {
                    if (extraDimActive) { RestoreExtraDimLocked(); WriteBrightnessLocked(beforeExtraDim); }
                }
                catch (Exception e) { LegionDim.Log("Extra dim restore on exit failed; will retry at startup: " + e.Message); }
                active.CancelRead();
            }
        }
        worker.Join(1500);
        icon.Visible = false;
        icon.Dispose();
        applicationIcon.Dispose();
        dispatcher.Dispose();
        LegionDim.Log("Stopped; firmware shortcuts remain in control.");
        base.ExitThreadCore();
    }
}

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

    internal void BeginExtraDim(int restoreLevel, bool colored = false, int lowSpill = 0)
    {
        if (extraLamps != null) { extraLamps.SetExtraDimColors(colored, lowSpill); return; }
        extraLamps = LampArray.Open();
        try
        {
            File.WriteAllText(RecoveryPath, restoreLevel.ToString());
            extraLamps.SetAutonomous(false);
            extraLamps.SetExtraDimColors(colored, lowSpill);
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
    internal void SetExtraDimColors(bool colored, int lowSpill = 0)
    {
        if (lowSpill < 0 || lowSpill > 2) throw new ArgumentOutOfRangeException("lowSpill");
        if (!colored) { SetGray(64); return; }
        var colors = HighlightPlan(); // Validate the map before changing any lamp.
        byte baseWhite = lowSpill == 2 ? (byte)32 : (lowSpill == 1 ? (byte)48 : (byte)64);
        SetRange(0, count - 1, baseWhite, baseWhite, baseWhite, false);
        for (int i = 0; i < colors.Count; i++)
        {
            var color = colors[i];
            SetRange(color.Lamp.Id, color.Lamp.Id, color.R, color.G, color.B, i == colors.Count - 1);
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

internal sealed class DeviceInfo
{
    internal string Path;
    internal Hid.Caps Caps;
    public override string ToString()
    {
        return string.Format("{0} usage={1:X4}:{2:X4} input={3} feature={4}", Path, Caps.UsagePage, Caps.Usage, Caps.InputReportByteLength, Caps.FeatureReportByteLength);
    }
}

internal static class Hid
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct InterfaceData { internal int Size; internal Guid ClassGuid; internal int Flags; internal IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Caps
    {
        internal ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] internal ushort[] Reserved;
        internal ushort LinkCollectionNodes, InputButtonCaps, InputValueCaps, InputDataIndices;
        internal ushort OutputButtonCaps, OutputValueCaps, OutputDataIndices, FeatureButtonCaps, FeatureValueCaps, FeatureDataIndices;
    }

    internal static List<DeviceInfo> Discover(string hardwareId = "vid_048d&pid_c197")
    {
        Guid guid; HidD_GetHidGuid(out guid);
        IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x12);
        if (set == new IntPtr(-1)) throw new Win32Exception();
        var result = new List<DeviceInfo>();
        try
        {
            for (uint index = 0; ; index++)
            {
                var data = new InterfaceData { Size = Marshal.SizeOf(typeof(InterfaceData)) };
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, index, ref data))
                {
                    if (Marshal.GetLastWin32Error() == 259) break;
                    throw new Win32Exception();
                }
                int size;
                SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out size, IntPtr.Zero);
                IntPtr detail = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetail(set, ref data, detail, size, out size, IntPtr.Zero)) throw new Win32Exception();
                    string path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                    if (path.IndexOf(hardwareId, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    using (var handle = Open(path, 0, false))
                    {
                        IntPtr prep;
                        if (!HidD_GetPreparsedData(handle, out prep)) throw new Win32Exception();
                        try
                        {
                            Caps caps;
                            if (HidP_GetCaps(prep, out caps) != 0x00110000) throw new IOException("Cannot read HID capabilities");
                            result.Add(new DeviceInfo { Path = path, Caps = caps });
                        }
                        finally { HidD_FreePreparsedData(prep); }
                    }
                }
                finally { Marshal.FreeHGlobal(detail); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return result;
    }

    internal static SafeFileHandle Open(string path, uint access, bool async)
    {
        var handle = CreateFile(path, access, 3, IntPtr.Zero, 3, async ? 0x40000000u : 0u, IntPtr.Zero);
        if (!handle.IsInvalid) return handle;
        int code = Marshal.GetLastWin32Error(); handle.Dispose(); throw new Win32Exception(code);
    }

    [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);
    [DllImport("hid.dll")] private static extern bool HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")] private static extern int HidP_GetCaps(IntPtr data, out Caps caps);
    [DllImport("hid.dll", SetLastError = true)] internal static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] report, int size);
    [DllImport("hid.dll", SetLastError = true)] internal static extern bool HidD_GetFeature(SafeFileHandle handle, [Out] byte[] report, int size);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr SetupDiGetClassDevs(ref Guid guid, string enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr dev, ref Guid guid, uint index, ref InterfaceData data);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData data, IntPtr detail, int size, out int required, IntPtr dev);
    [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFile(string path, uint access, uint sharing, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool CancelIoEx(SafeFileHandle handle, IntPtr overlapped);
}
