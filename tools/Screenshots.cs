using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// The README screenshots, rendered offscreen with the app's own theme code: the tray menu with its
// Brightness submenu open (menu-dark.png, menu-light.png) and the Settings window (settings.png).
// Needs no keyboard and doesn't touch a running LegionDim. Nothing appears on screen.
//
// Writes next to its own EXE, or into the folder given:
//   Screenshots.exe docs
//
// The tray menu is built inside Tray's constructor, which also opens the keyboard, so Menu() below
// builds the same items itself. Keep it in step with Tray when the menu changes.
internal static class Screenshots
{
    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            string folder = args.Length > 0 ? Path.GetFullPath(args[0]) : AppDomain.CurrentDomain.BaseDirectory;
            Directory.CreateDirectory(folder);
            Menu(0, Color.FromArgb(32, 32, 32), Path.Combine(folder, "menu-dark.png"));
            Menu(1, Color.FromArgb(243, 243, 243), Path.Combine(folder, "menu-light.png"));
            Menu(0, Color.FromArgb(32, 32, 32), Path.Combine(folder, "colors-dark.png"), true);
            Menu(1, Color.FromArgb(243, 243, 243), Path.Combine(folder, "colors-light.png"), true);
            SettingsWindow(Path.Combine(folder, "settings.png"));
            Flyout(0, Path.Combine(folder, "flyout-dark.png"));
            Flyout(1, Path.Combine(folder, "flyout-light.png"));
            Console.WriteLine("Wrote tray menu and Settings screenshots to " + folder);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }

    // The menu at 10% with a submenu open, on a plain
    // background in the theme's desktop colour.
    private static void Menu(int theme, Color background, string path, bool showColors = false)
    {
        var menu = new ContextMenuStrip();
        var brightness = new ToolStripMenuItem("Brightness: 10%");
        foreach (string level in new[] { "Off", "10%", "20%", "30%", "40%", "50%", "60%", "70%", "80%", "90%", "100%" })
            brightness.DropDownItems.Add(new ToolStripMenuItem(level) { Checked = level == "10%" });
        menu.Items.Add(brightness);
        var extraDim = new ToolStripMenuItem("Keyboard color theme");
        foreach (string name in Tray.ColorThemes)
            extraDim.DropDownItems.Add(new ToolStripMenuItem(name.Replace("&", "&&")) { Checked = name == "Orange & Blue" });
        menu.Items.Add(extraDim);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Settings…");
        var help = new ToolStripMenuItem("Help");
        help.DropDownItems.Add("Check for updates");
        help.DropDownItems.Add("Open log");
        help.DropDownItems.Add(new ToolStripSeparator());
        help.DropDownItems.Add("About LegionDim");
        menu.Items.Add(help);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit");
        MenuTheme.Apply(menu, theme);

        var selected = showColors ? extraDim : brightness;
        using (Bitmap main = Render(menu, selected))
        using (Bitmap sub = Render(selected.DropDown, null))
        {
            const int pad = 16;
            // The submenu overlaps the menu's edge slightly, its first item level with the highlighted one.
            int subX = pad + main.Width - 3;
            int subY = pad + selected.Bounds.Top - selected.DropDown.Padding.Top - 1;
            int width = subX + sub.Width + pad, height = Math.Max(pad + main.Height, subY + sub.Height) + pad;
            using (var shot = new Bitmap(width, height))
            {
                using (Graphics g = Graphics.FromImage(shot))
                {
                    g.Clear(background);
                    g.DrawImage(main, pad, pad);
                    g.DrawImage(sub, subX, subY);
                }
                shot.Save(path, ImageFormat.Png);
            }
        }
    }

    // A menu window as it looks open, optionally with one item highlighted. It is never shown.
    private static Bitmap Render(ToolStripDropDown drop, ToolStripItem selected)
    {
        drop.CreateControl();
        drop.Size = drop.GetPreferredSize(Size.Empty);
        drop.PerformLayout();
        if (selected != null) selected.Select();
        var bitmap = new Bitmap(drop.Width, drop.Height);
        drop.DrawToBitmap(bitmap, new Rectangle(Point.Empty, drop.Size));
        return bitmap;
    }

    private static void Flyout(int theme, string path)
    {
        using (var form = new BrightnessFlyout(MenuTheme.Resolve(theme), delegate { }, delegate { }))
        {
            form.ShowState(6, false, true);
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-10000, -10000);
            form.Show();
            Application.DoEvents();
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                bitmap.Save(path, ImageFormat.Png);
            }
        }
    }

    // The Settings window in Light with default options and the System theme. It is shown off-screen,
    // because a window that was never shown doesn't create its controls.
    private static void SettingsWindow(string path)
    {
        DialogTheme.Set(1);
        ConstructorInfo create = typeof(SettingsDialog).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
            new[] { typeof(AppSettings), typeof(Action<AppSettings>), typeof(int), typeof(Action<int>) }, null);
        var form = (Form)create.Invoke(new object[] { new AppSettings(), (Action<AppSettings>)delegate { }, MenuTheme.SystemTheme, (Action<int>)delegate { } });
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-10000, -10000);
        form.ShowInTaskbar = false;
        form.Show();
        for (int i = 0; i < 10; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(50); }

        // Start with Windows reads as on only for the EXE registered to start, which this isn't.
        // Show it on, as a typical installed copy has it.
        var startWithWindows = (CheckBox)typeof(SettingsDialog).GetField("startWithWindows", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
        startWithWindows.Enabled = true;
        startWithWindows.Checked = true;
        Application.DoEvents();

        using (var bitmap = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
            bitmap.Save(path, ImageFormat.Png);
        }
        form.Close();
    }
}
