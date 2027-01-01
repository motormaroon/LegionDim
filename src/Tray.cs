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

internal sealed class Tray : ApplicationContext
{
    private readonly NotifyIcon icon;
    private readonly Icon applicationIcon;
    private readonly ToolStripMenuItem updateItem;
    private readonly ContextMenuStrip menu = new ContextMenuStrip();
    // "LegionDim.exe --exit" signals this; Windows waits on it for us and the UI thread exits.
    private readonly EventWaitHandle exitRequest = new EventWaitHandle(false, EventResetMode.AutoReset, LegionDim.ExitEventName);
    private readonly RegisteredWaitHandle exitWait;
    private int theme = MenuTheme.Load();
    private readonly ToolStripMenuItem brightnessMenu;
    private readonly ToolStripMenuItem colorMenu = new ToolStripMenuItem("Keyboard color theme");
    internal static readonly string[] ColorThemes = AppSettings.ColorThemes;
    private readonly ToolStripMenuItem tenPercentItem = new ToolStripMenuItem("10%");
    private int colorTheme = AppSettings.ThemeIndex(Preferences.GetInt("KeyboardColorTheme", 5, 0, 5));
    private int EffectiveTheme { get { return scheduleApplied ? settings.ScheduleTheme : colorTheme; } }
    private int ThemeVariant { get { return settings.VariantFor(EffectiveTheme); } }
    private int schedulePreviousLevel = -1, schedulePreviousVariant = -1;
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

    // What should be on the keyboard: re-applied after sleep, a reconnect, or waking from idle.
    // wantVariant is an Extra Dim variant (0-3), or -1 for the plain level wantLevel. When Extra Dim
    // is wanted, wantLevel is the level to return to.
    private int wantLevel = -1, wantVariant = -1;
    private int lastVariant = Math.Max(0, Array.IndexOf(ExtraDim.Keys, Preferences.Get("LastExtraDim") ?? ""));
    private bool firstConnect = true;
    private volatile bool idleOff;
    private bool? scheduleInside;
    private bool scheduleApplied;
    private AppSettings settings = AppSettings.Load();
    private readonly Indicator indicator = new Indicator();
    private BrightnessFlyout flyout;
    private HotkeyWindow hotkey;
    private readonly System.Windows.Forms.Timer scheduleTimer = new System.Windows.Forms.Timer { Interval = 30000 };
    private readonly System.Windows.Forms.Timer idleTimer = new System.Windows.Forms.Timer { Interval = 1000 };

    private sealed class PendingEcho
    {
        internal int Level;
        internal long SentAt;
    }

    private static string BrightnessLabel(int level)
    {
        return level == 10 ? "10%" : level == 0 ? "Off" : ((level + 1) * 10) + "%";
    }

    internal Tray(bool tryExtraDim = false, bool tryExtraDimColor = false, int tryExtraDimLowSpill = 0)
    {
        startExtraDim = tryExtraDim || tryExtraDimColor || tryExtraDimLowSpill > 0;
        startExtraDimColor = tryExtraDimColor || tryExtraDimLowSpill > 0;
        startExtraDimLowSpill = tryExtraDimLowSpill;
        dispatcher.CreateControl();
        // Lighting: the hardware levels and the Extra Dim modes, each in its own submenu. Then the
        // Settings window, which holds every option, a Help submenu, and Exit.
        brightnessMenu = new ToolStripMenuItem("Brightness: connecting");
        brightnessMenu.ToolTipText = "Set the current keyboard brightness.";
        for (int i = 0; i < brightnessItems.Length; i++)
        {
            int level = i;
            var item = new ToolStripMenuItem(BrightnessLabel(level));
            item.Click += delegate { SelectBrightness(level); };
            brightnessItems[i] = item;
            brightnessMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(brightnessMenu);

        tenPercentItem.Click += delegate { SelectBrightness(10); };
        brightnessMenu.DropDownItems.Insert(1, tenPercentItem);
        for (int i = 0; i < ColorThemes.Length; i++)
        {
            int choice = i;
            colorMenu.DropDownItems.Add(ColorThemes[i].Replace("&", "&&"), null, delegate { SelectColorTheme(choice); });
        }
        menu.Items.Add(colorMenu);
        menu.Opening += delegate { RefreshBrightness(); };
        RefreshBrightness();
        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add("Settings\u2026", null, delegate { SettingsDialog.ShowSingle(ApplySettings, theme, SelectTheme); });
        var help = new ToolStripMenuItem("Help");
        updateItem = new ToolStripMenuItem("Check for updates");
        updateItem.ToolTipText = "Version " + LegionDim.Version + ". Looks for a newer release on GitHub.";
        updateItem.Click += delegate { CheckForUpdates(); };
        help.DropDownItems.Add(updateItem);
        help.DropDownItems.Add("Open log", null, delegate { Process.Start("notepad.exe", "\"" + Path.Combine(LegionDim.Folder, "LegionDim.log") + "\""); });
        help.DropDownItems.Add(new ToolStripSeparator());
        help.DropDownItems.Add("About LegionDim", null, delegate { AboutDialog.ShowSingle(); });
        menu.Items.Add(help);
        menu.Items.Add(new ToolStripSeparator());

        var exit = new ToolStripMenuItem("Exit") { ToolTipText = "Closes LegionDim. The Fn keys go back to their normal steps." };
        exit.Click += delegate { ExitThread(); };
        menu.Items.Add(exit);
        MenuTheme.Apply(menu, theme);
        DialogTheme.Set(theme);
        // Turning Windows' high-contrast mode on or off, or its light/dark mode, changes the colours.
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        using (var resource = typeof(Tray).Assembly.GetManifestResourceStream("LegionDim.ico"))
        {
            if (resource == null) throw new IOException("Embedded LegionDim icon not found");
            applicationIcon = new Icon(resource, SystemInformation.SmallIconSize);
        }
        icon = new NotifyIcon { Icon = applicationIcon, Text = "LegionDim: connecting", ContextMenuStrip = menu, Visible = true };
        icon.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowFlyout(); };
        hotkey = new HotkeyWindow(ToggleExtraDim);
        RegisterHotkey();
        scheduleTimer.Tick += delegate { EvaluateSchedule(); };
        scheduleTimer.Start();
        idleTimer.Tick += delegate { CheckIdle(IdleMilliseconds()); };
        idleTimer.Start();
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
            colorMenu.Enabled = brightnessMenu.Enabled;
            for (int i = 0; i < ColorThemes.Length; i++)
                ((ToolStripMenuItem)colorMenu.DropDownItems[i]).Checked = i == EffectiveTheme;
            tenPercentItem.Visible = EffectiveTheme != 0;
            tenPercentItem.Checked = brightnessMenu.Enabled && extraDimActive;
            string extraName = "10%";
            brightnessMenu.Text = brightnessMenu.Enabled ? "Brightness: " +
                (extraDimActive ? extraName : BrightnessLabel(currentLevel)) : "Brightness: unavailable";
            for (int i = 0; i < brightnessItems.Length; i++)
                brightnessItems[i].Checked = brightnessMenu.Enabled && !extraDimActive && i == currentLevel;
            if (icon != null && brightnessMenu.Enabled)
                icon.Text = "LegionDim: " + (extraDimActive ? extraName : BrightnessLabel(currentLevel)) + (idleOff ? " (idle)" : "");
            if (flyout != null && !flyout.IsDisposed && brightnessMenu.Enabled)
                flyout.ShowState(extraDimActive ? 10 : currentLevel, extraDimActive, EffectiveTheme != 0 || extraDimActive);
        }
    }

    private void NotifyBrightness()
    {
        if (stopping) return;
        try { dispatcher.BeginInvoke((Action)delegate { if (!stopping) RefreshBrightness(); }); }
        catch (InvalidOperationException) { }
    }

    // user: chosen by the user (menu, flyout, hotkey), so it is remembered for next time and ends
    // a scheduled Extra Dim. The schedule passes false.
    private void SelectBrightness(int level, bool user = true)
    {
        try
        {
            lock (activeLock)
            {
                if (active == null) throw new IOException("Keyboard is not connected. Please try again when it reconnects.");
                if (user) scheduleApplied = false;
                ApplyBrightnessLocked(level);
                LegionDim.Log((user ? "Tray brightness: " : "Schedule brightness: ") + BrightnessLabel(level));
                RememberLocked(user);
            }
        }
        catch (Exception e)
        {
            LegionDim.Log("Cannot set tray brightness: " + e.Message);
            MessageBox.Show("Could not set keyboard brightness.\r\n\r\n" + e.Message, "LegionDim", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        RefreshBrightness();
    }

    private void SelectExtraDim(bool colored = false, int lowSpill = 0, bool user = true)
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
                if (user) lastVariant = ExtraDim.Of(colored, lowSpill);
                RememberLocked(user);
                LegionDim.Log(ExtraDim.Names[ExtraDim.Of(colored, lowSpill)] + "; native level 1");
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
        idleOff = false; // a key changed the level: that is the user's choice now
        bool wasScheduled = scheduleApplied;
        scheduleApplied = false;
        if (extraDimActive)
        {
            int normal = kind == 3 ? 0 : 1;
            currentLevel = reported;
            ApplyBrightnessLocked(normal);
            RememberLocked(true);
            NotifyBrightness();
            OnUi(delegate { ShowIndicator(); });
            return;
        }
        var steps = settings.FnSteps;
        if (EffectiveTheme != 0 && steps == AppSettings.Steps.FineExtraDim &&
            ((currentLevel == 0 && kind == 2 && reported > 0) || (currentLevel == 1 && kind == 3)))
        {
            int previous = currentLevel;
            currentLevel = reported;
            try
            {
                BeginVariantLocked(previous, ThemeVariant);
                RememberLocked(true);
                NotifyBrightness();
                OnUi(delegate { ShowIndicator(); });
                return;
            }
            catch (Exception e)
            {
                LegionDim.Log("Fn Extra Dim unavailable, using native step: " + e.Message);
                RestoreExtraDimLocked();
                currentLevel = previous;
            }
        }
        int target = LegionDim.Map(currentLevel, kind, reported, steps);
        if (reported == currentLevel && target == currentLevel && !wasScheduled) return;
        bool changed = currentLevel != target;
        LegionDim.Log("Event=" + kind + " previous=" + currentLevel + " firmware=" + reported + " target=" + target);
        // The reported level is already on the device, including if a correction fails.
        currentLevel = reported;
        if (wasScheduled || changed || currentLevel != target || (EffectiveTheme != 0 && !active.HasExtraDimControl && target > 0) ||
            (target == 0 && active.HasExtraDimControl)) ApplyBrightnessLocked(target);
        RememberLocked(true);
        NotifyBrightness();
        OnUi(delegate { ShowIndicator(); });
    }

    // Records the keyboard's state as the one to keep. A user's choice is also saved for the next
    // start and ends a scheduled Extra Dim.
    private void RememberLocked(bool user)
    {
        if (active == null || currentLevel < 0) return;
        wantVariant = extraDimActive ? ExtraDim.Of(extraDimColorActive, extraDimLowSpillLevel) : -1;
        wantLevel = extraDimActive ? beforeExtraDim : currentLevel;
        if (!user) return;
        scheduleApplied = false;
        try
        {
            Preferences.Set("LastLevel", wantLevel.ToString());
            Preferences.Set("LastMode", wantVariant < 0 ? "Level" : ExtraDim.Keys[wantVariant]);
            Preferences.Set("LastExtraDim", ExtraDim.Keys[lastVariant]);
        }
        catch (Exception e) { LegionDim.Log("Cannot save the last level: " + e.Message); }
    }

    private void BeginVariantLocked(int restoreLevel, int variant)
    {
        beforeExtraDim = restoreLevel;
        active.BeginExtraDim(restoreLevel, ExtraDim.Colored(variant), ExtraDim.Spill(variant));
        extraDimActive = true;
        extraDimColorActive = ExtraDim.Colored(variant);
        extraDimLowSpillLevel = ExtraDim.Spill(variant);
        WriteBrightnessLocked(1);
    }

    // Puts the wanted state back on the keyboard, reading what is there first.
    private void ApplyWantLocked()
    {
        if (active == null || wantLevel < 0) return;
        currentLevel = active.GetBrightness();
        if (wantVariant >= 0)
        {
            BeginVariantLocked(wantLevel, wantVariant);
        }
        else
        {
            ApplyBrightnessLocked(wantLevel);
        }
    }

    private void LoadSavedWant()
    {
        int level = Preferences.GetInt("LastLevel", -1, 0, 9);
        if (level < 0)
        {
            wantLevel = 1;
            wantVariant = ThemeVariant;
            return;
        }
        wantLevel = level;
        wantVariant = Array.IndexOf(ExtraDim.Keys, Preferences.Get("LastMode") ?? "");
        if (wantVariant >= 1 && wantVariant <= 3) wantVariant = settings.VariantFor(2);
    }

    private string StateText()
    {
        lock (activeLock)
        {
            if (active == null || currentLevel < 0) return null;
            return extraDimActive ? "10%" : BrightnessLabel(currentLevel);
        }
    }

    // The on-screen indicator, when it is turned on in Settings.
    private void ShowIndicator(string suffix = null)
    {
        if (!settings.ShowIndicator) return;
        int level;
        string text;
        lock (activeLock)
        {
            if (active == null || currentLevel < 0) return;
            level = extraDimActive ? -1 : currentLevel;
        }
        text = StateText();
        if (text == null) return;
        indicator.ShowState("Keyboard backlight: " + text + (suffix ?? ""), level, MenuTheme.Resolve(theme));
    }

    private void ShowFlyout()
    {
        if (flyout != null && !flyout.IsDisposed) { flyout.Close(); return; }
        lock (activeLock) { if (active == null || currentLevel < 0) return; }
        flyout = new BrightnessFlyout(MenuTheme.Resolve(theme), delegate(int level) { SelectBrightness(level); }, ToggleExtraDim);
        flyout.FormClosed += delegate { flyout = null; };
        RefreshBrightness();
        flyout.ShowNear(Cursor.Position);
    }

    // The hotkey and the flyout's button: Extra Dim (the variant chosen last) on, or back off to
    // the level from before.
    private void ToggleExtraDim()
    {
        bool on;
        int before;
        lock (activeLock)
        {
            if (active == null || currentLevel < 0) return;
            on = extraDimActive;
            before = beforeExtraDim;
        }
        if (on) SelectBrightness(before);
        else if (colorTheme != 0) SelectBrightness(10);
        if (flyout == null) ShowIndicator();
    }

    // Returns why the hotkey could not be registered, or null.
    private string RegisterHotkey()
    {
        hotkey.Unregister();
        if (!settings.HotkeyEnabled) return null;
        string problem = hotkey.Register(settings.Hotkey);
        if (problem != null) LegionDim.Log("Hotkey not registered: " + problem);
        else LegionDim.Log("Hotkey " + settings.Hotkey + " toggles 10% brightness");
        return problem;
    }

    private void SelectColorTheme(int choice)
    {
        lock (activeLock)
        {
            if (active == null) return;
            int previous = colorTheme;
            int level = extraDimActive ? 10 : currentLevel;
            try
            {
                scheduleApplied = false;
                colorTheme = choice;
                ApplyBrightnessLocked(level == 10 && choice == 0 ? 1 : level);
                Preferences.Set("BackgroundBrightness", settings.BackgroundBrightness.ToString());
                Preferences.Set("KeyboardColorTheme", AppSettings.LegacyTheme(choice).ToString());
                if (choice != 0) lastVariant = ThemeVariant;
                RememberLocked(true);
            }
            catch (Exception e)
            {
                colorTheme = previous;
                try { ApplyBrightnessLocked(level); }
                catch (Exception restoreError) { LegionDim.Log("Theme rollback: " + restoreError.Message); }
                LegionDim.Log("Cannot apply keyboard color theme: " + e.Message);
            }
        }
        RefreshBrightness();
    }

    private void ApplyBrightnessLocked(int level)
    {
        if (level == 10)
        {
            if (EffectiveTheme == 0) return;
            BeginVariantLocked(extraDimActive ? beforeExtraDim : currentLevel, ThemeVariant);
            return;
        }
        if (EffectiveTheme == 0 || level == 0) RestoreExtraDimLocked();
        else
        {
            int variant = ThemeVariant;
            active.BeginExtraDim(level, ExtraDim.Colored(variant), ExtraDim.Spill(variant), true);
            extraDimActive = false;
        }
        if (currentLevel != level) WriteBrightnessLocked(level);
    }

    // From the Settings dialog after it saved.
    private void ApplySettings(AppSettings updated)
    {
        lock (activeLock)
        {
            bool backgroundChanged = settings.BackgroundBrightness != updated.BackgroundBrightness;
            settings = updated;
            if (backgroundChanged && active != null && EffectiveTheme == 2 && !idleOff)
            {
                try
                {
                    ApplyBrightnessLocked(extraDimActive ? 10 : currentLevel);
                    RememberLocked(!scheduleApplied);
                }
                catch (Exception e) { LegionDim.Log("Cannot update highlight background: " + e.Message); }
            }
        }
        string problem = RegisterHotkey();
        if (problem != null) MessageBox.Show("The hotkey is not active.\r\n\r\n" + problem, "LegionDim settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        scheduleInside = null; // evaluate the new times now, as if just started
        EvaluateSchedule();
        if (!settings.IdleEnabled && idleOff) WakeFromIdle();
        LegionDim.Log("Settings saved");
    }

    // Every 30 seconds, and at connect: switches to the scheduled Extra Dim when the window starts
    // (or LegionDim starts inside it), and back to the earlier level when it ends, unless the user
    // changed something in between.
    private void EvaluateSchedule()
    {
        if (stopping) return;
        lock (activeLock)
        {
            if (active == null || currentLevel < 0) return;
            bool inside = settings.ScheduleEnabled &&
                AppSettings.InWindow(DateTime.Now.TimeOfDay, settings.ScheduleStart, settings.ScheduleEnd);
            if (scheduleInside.HasValue && scheduleInside.Value == inside) return;
            scheduleInside = inside;
            if (!inside && !scheduleApplied) return;
            try
            {
                if (inside)
                {
                    if (!scheduleApplied)
                    {
                        if (wantLevel < 0) RememberLocked(false);
                        schedulePreviousLevel = wantLevel;
                        schedulePreviousVariant = wantVariant;
                    }
                    scheduleApplied = true;
                    int percent = settings.SchedulePercent;
                    ApplyBrightnessLocked(percent == 10 ? 10 : percent / 10 - 1);
                    RememberLocked(false);
                }
                else
                {
                    scheduleApplied = false;
                    wantLevel = schedulePreviousLevel;
                    wantVariant = schedulePreviousVariant;
                    ApplyWantLocked();
                }
            }
            catch (Exception e)
            {
                scheduleApplied = false;
                wantLevel = schedulePreviousLevel;
                wantVariant = schedulePreviousVariant;
                LegionDim.Log("Cannot change scheduled lighting: " + e.Message);
                try { ApplyWantLocked(); }
                catch (Exception restoreError) { LegionDim.Log("Cannot restore previous lighting: " + restoreError.Message); }
            }
        }
        RefreshBrightness();
        ShowIndicator(" (schedule)");
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

    // Milliseconds since the last keyboard or mouse input anywhere in this session.
    private static uint IdleMilliseconds()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(LASTINPUTINFO)) };
        if (!GetLastInputInfo(ref info)) return 0;
        return unchecked((uint)Environment.TickCount - info.dwTime);
    }

    // Every second: turns the backlight off after the idle time, and back on at the first input.
    private void CheckIdle(uint idle)
    {
        if (stopping) return;
        if (!settings.IdleEnabled) return;
        if (idleOff)
        {
            if (idle < 1500) WakeFromIdle();
            return;
        }
        if (idle < (uint)settings.IdleMinutes * 60000u) return;
        lock (activeLock)
        {
            if (active == null || currentLevel < 0 || (currentLevel == 0 && !extraDimActive)) return;
            try
            {
                if (wantLevel < 0) RememberLocked(false);
                if (extraDimActive) RestoreExtraDimLocked();
                WriteBrightnessLocked(0);
                idleOff = true;
                LegionDim.Log("Idle for " + settings.IdleMinutes + " min: backlight off");
            }
            catch (Exception e) { LegionDim.Log("Cannot turn the backlight off when idle: " + e.Message); }
        }
        RefreshBrightness();
    }

    private void WakeFromIdle()
    {
        lock (activeLock)
        {
            if (!idleOff) return;
            idleOff = false;
            if (active == null) return;
            try
            {
                ApplyWantLocked();
                LegionDim.Log("Input after idle: lighting restored");
            }
            catch (Exception e) { LegionDim.Log("Cannot restore lighting after idle: " + e.Message); }
        }
        RefreshBrightness();
    }

    // Sleep can reset the keyboard's lighting without any event: put the wanted state back a few
    // seconds after waking, once the keyboard has settled. A keyboard that disconnected instead is
    // handled by the reconnect in Run.
    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume || stopping) return;
        LegionDim.Log("Resumed from sleep");
        ThreadPool.QueueUserWorkItem(delegate
        {
            Thread.Sleep(3000);
            lock (activeLock)
            {
                if (stopping || active == null) return;
                try
                {
                    idleOff = false;
                    ApplyWantLocked();
                    LegionDim.Log("Lighting re-applied after resume");
                }
                catch (Exception ex) { LegionDim.Log("Cannot re-apply lighting after resume: " + ex.Message); }
            }
            NotifyBrightness();
        });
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
        string available = "LegionDim " + release.Version + " is available. You have " + LegionDim.Version + "."
            + (release.Notes == null ? "" : "\r\n\r\nWhat's new:\r\n" + release.Notes);
        bool canInstall = Updater.IsInstalledCopy && release.SetupUrl != null && release.SumsUrl != null;
        if (!canInstall)
        {
            string why = Settings.Portable ? "This is a portable copy: download the new zip from the release page." : "Download it from the release page.";
            if (MessageBox.Show(available + "\r\n\r\n" + why + "\r\n\r\nOpen the release page?", title, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                Process.Start(release.Page);
            return;
        }
        if (MessageBox.Show(available + "\r\n\r\nDownload and install it now? LegionDim will close and restart.",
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
        DialogTheme.Set(theme);
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (stopping || (e.Category != UserPreferenceCategory.Accessibility && e.Category != UserPreferenceCategory.Color && e.Category != UserPreferenceCategory.General)) return;
        try { dispatcher.BeginInvoke((Action)delegate { if (!stopping) { MenuTheme.Apply(menu, theme); DialogTheme.Set(theme); } }); }
        catch (InvalidOperationException) { }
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
                        idleOff = false;
                        LegionDim.Log("Connected; level=" + currentLevel + "; " + device.Info);
                        // At the first connect, the saved state if Settings says so; after a
                        // reconnect (sleep, a USB reset), the state from before.
                        if (firstConnect)
                        {
                            firstConnect = false;
                            if (!startExtraDim && settings.RestoreAtStartup) LoadSavedWant();
                        }
                        if (!startExtraDim)
                        {
                            try
                            {
                                if (wantLevel < 0) wantLevel = currentLevel;
                                ApplyWantLocked();
                                LegionDim.Log("Restored " + (wantVariant >= 0 ? ExtraDim.Names[wantVariant] : "level " + wantLevel));
                            }
                            catch (Exception e) { LegionDim.Log("Cannot restore lighting: " + e.Message); }
                        }
                        else RememberLocked(false);
                    }
                    NotifyBrightness();
                    OnUi(EvaluateSchedule);
                    if (startExtraDim)
                    {
                        startExtraDim = false;
                        dispatcher.BeginInvoke((Action)delegate { if (!stopping) SelectExtraDim(startExtraDimColor, startExtraDimLowSpill); });
                    }
                    lastError = null;
                    // Beyond the restore above, brightness only changes on a user action.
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
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; // static events: unhook or leak
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        scheduleTimer.Dispose();
        idleTimer.Dispose();
        if (hotkey != null) hotkey.Dispose();
        if (flyout != null && !flyout.IsDisposed) flyout.Close();
        indicator.Dispose();
        exitWait.Unregister(null);
        exitRequest.Dispose();
        lock (activeLock)
        {
            if (active != null)
            {
                try
                {
                    if (extraDimActive) { RestoreExtraDimLocked(); WriteBrightnessLocked(beforeExtraDim); }
                    else if (active.HasExtraDimControl) RestoreExtraDimLocked();
                    else if (idleOff && wantLevel >= 0) WriteBrightnessLocked(wantLevel);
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
