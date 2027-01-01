using System;
using System.Drawing;
using System.Windows.Forms;

// LegionDim's options in one window: Start with Windows, the theme, startup restore, the on-screen
// indicator, the Extra Dim hotkey, the evening schedule and turning the backlight off when idle.
// OK saves them all.
internal sealed class SettingsDialog : Form
{
    private static SettingsDialog open;
    private readonly Action<AppSettings> saved;
    private readonly Action<int> themeChosen;
    private readonly int theme;
    private readonly bool autoStartWas;
    private readonly CheckBox startWithWindows, restore, indicator, hotkeyOn, scheduleOn, idleOn;
    private readonly TextBox hotkey;
    private readonly TimeInput from, to;
    private readonly ComboBox scheduleMode, themeBox, fnSteps, backgroundBrightness, scheduleBrightness;
    private readonly NumericUpDown idleMinutes;
    private string hotkeyText;

    internal static void ShowSingle(Action<AppSettings> saved, int theme, Action<int> themeChosen)
    {
        if (open != null && !open.IsDisposed)
        {
            open.Activate();
            return;
        }
        open = new SettingsDialog(AppSettings.Load(), saved, theme, themeChosen);
        open.FormClosed += delegate { open = null; };
        open.Show();
        open.Activate();
    }

    private SettingsDialog(AppSettings s, Action<AppSettings> saved, int theme, Action<int> themeChosen)
    {
        this.saved = saved;
        this.theme = theme;
        this.themeChosen = themeChosen;
        Text = "LegionDim settings";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Font;
        Font = SystemFonts.MessageBoxFont;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(14);
        using (var resource = typeof(SettingsDialog).Assembly.GetManifestResourceStream("LegionDim.ico"))
            if (resource != null) Icon = new Icon(resource);

        var page = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Fill };

        startWithWindows = new CheckBox { AutoSize = true, Text = "Start with Windows", Margin = new Padding(0, 0, 0, 4) };
        try { autoStartWas = startWithWindows.Checked = AutoStart.IsEnabled(); }
        catch (Exception e)
        {
            startWithWindows.Enabled = false;
            LegionDim.Log("Cannot read autostart: " + e.Message);
        }
        page.Controls.Add(startWithWindows);
        var themeRow = Row();
        themeRow.Margin = new Padding(0, 0, 0, 8);
        themeRow.Controls.Add(new Label { AutoSize = true, Text = "App theme:", Anchor = AnchorStyles.Left, Margin = new Padding(0, 3, 3, 3) });
        themeBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(120), Anchor = AnchorStyles.Left, AccessibleName = "Theme" };
        themeBox.Items.AddRange(MenuTheme.Names);
        themeBox.SelectedIndex = theme;
        themeRow.Controls.Add(themeBox);
        page.Controls.Add(themeRow);
        var themeNote = Note("System follows Windows' light or dark mode.");
        themeNote.Margin = new Padding(0, 0, 0, 10);
        page.Controls.Add(themeNote);

        var stepRow = Row();
        stepRow.Controls.Add(new Label { AutoSize = true, Text = "Fn brightness steps:", Anchor = AnchorStyles.Left });
        fnSteps = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(200), AccessibleName = "Fn brightness steps" };
        fnSteps.Items.AddRange(AppSettings.StepNames);
        stepRow.Controls.Add(fnSteps);
        page.Controls.Add(stepRow);
        var stepNote = Note("");
        fnSteps.SelectedIndexChanged += delegate {
            stepNote.Text = fnSteps.SelectedIndex == 0 ? "Off, 20%, 70%, 100%."
                : fnSteps.SelectedIndex == 1 ? "Off, then 20% to 100% in steps of 10%."
                : "Off to 100% in steps of 10%. Lenovo presets skip 10%.";
        };
        fnSteps.SelectedIndex = (int)s.FnSteps;
        page.Controls.Add(stepNote);

        var backgroundRow = Row();
        backgroundRow.Controls.Add(new Label { AutoSize = true, Text = "Pink && White background:", Anchor = AnchorStyles.Left });
        backgroundBrightness = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(120), AccessibleName = "Pink & White background" };
        backgroundBrightness.Items.AddRange(AppSettings.BackgroundNames);
        backgroundBrightness.SelectedIndex = s.BackgroundBrightness;
        backgroundRow.Controls.Add(backgroundBrightness);
        page.Controls.Add(backgroundRow);
        page.Controls.Add(Note("Dims the ordinary keys while keeping the pink and yellow highlights."));

        restore = new CheckBox { AutoSize = true, Text = "Restore lighting at startup (defaults to Orange && Blue at 10%)", Checked = s.RestoreAtStartup, Margin = new Padding(0, 0, 0, 4) };
        indicator = new CheckBox { AutoSize = true, Text = "Show the level on screen when it changes from the keyboard, hotkey or schedule", Checked = s.ShowIndicator, Margin = new Padding(0, 0, 0, 12) };
        page.Controls.Add(restore);
        page.Controls.Add(indicator);

        var hotkeyRow = Row();
        hotkeyOn = new CheckBox { AutoSize = true, Text = "Hotkey to toggle 10% brightness:", Checked = s.HotkeyEnabled, Anchor = AnchorStyles.Left };
        hotkeyText = s.Hotkey;
        hotkey = new TextBox { ReadOnly = true, Text = s.Hotkey, Width = LogicalToDeviceUnits(140), BackColor = SystemColors.Window, Anchor = AnchorStyles.Left };
        hotkey.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            string pressed = HotkeyWindow.FromKeyEvent(e);
            uint modifiers;
            Keys key;
            if (pressed != null && HotkeyWindow.TryParse(pressed, out modifiers, out key))
            {
                hotkeyText = pressed;
                hotkey.Text = pressed;
            }
        };
        hotkeyRow.Controls.Add(hotkeyOn);
        hotkeyRow.Controls.Add(hotkey);
        page.Controls.Add(hotkeyRow);
        page.Controls.Add(Note("Click the box and press a combination with Ctrl or Alt. Uses the current keyboard theme. Lenovo presets have no 10% step."));

        var scheduleRow = Row();
        scheduleOn = new CheckBox { AutoSize = true, Text = "Every day, switch to", Checked = s.ScheduleEnabled, Anchor = AnchorStyles.Left };
        scheduleMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(200), Anchor = AnchorStyles.Left };
        scheduleMode.Items.AddRange(AppSettings.ColorThemes);
        scheduleMode.SelectedIndex = s.ScheduleTheme;
        scheduleBrightness = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(76), AccessibleName = "Scheduled brightness" };
        Action<int> fillLevels = delegate(int percent)
        {
            scheduleBrightness.Items.Clear();
            int min = scheduleMode.SelectedIndex == 0 ? 20 : 10;
            for (int level = min; level <= 100; level += 10)
                scheduleBrightness.Items.Add(level + "%");
            scheduleBrightness.SelectedIndex = (Math.Max(min, percent) - min) / 10;
        };
        fillLevels(s.SchedulePercent);
        scheduleMode.SelectedIndexChanged += delegate {
            int percent;
            if (!int.TryParse(scheduleBrightness.Text.TrimEnd('%'), out percent)) percent = 10;
            fillLevels(percent);
        };
        scheduleRow.Controls.Add(scheduleOn);
        scheduleRow.Controls.Add(scheduleMode);
        scheduleRow.Controls.Add(scheduleBrightness);
        page.Controls.Add(scheduleRow);
        var timesRow = Row();
        timesRow.Padding = new Padding(LogicalToDeviceUnits(18), 0, 0, 0);
        from = new TimeInput(s.ScheduleStart, "Start", LogicalToDeviceUnits(44));
        to = new TimeInput(s.ScheduleEnd, "End", LogicalToDeviceUnits(44));
        timesRow.Controls.Add(new Label { AutoSize = true, Text = "from", Anchor = AnchorStyles.Left });
        timesRow.Controls.Add(from);
        timesRow.Controls.Add(new Label { AutoSize = true, Text = "until", Anchor = AnchorStyles.Left });
        timesRow.Controls.Add(to);
        page.Controls.Add(timesRow);
        page.Controls.Add(Note("At the end time your previous theme and brightness return unless you changed the lighting yourself."));

        var idleRow = Row();
        idleOn = new CheckBox { AutoSize = true, Text = "Turn the backlight off after", Checked = s.IdleEnabled, Anchor = AnchorStyles.Left };
        idleMinutes = new NumericUpDown { Minimum = 1, Maximum = 240, Value = s.IdleMinutes, Width = LogicalToDeviceUnits(60), Anchor = AnchorStyles.Left };
        idleRow.Controls.Add(idleOn);
        idleRow.Controls.Add(idleMinutes);
        idleRow.Controls.Add(new Label { AutoSize = true, Text = "minutes without keyboard or mouse input", Anchor = AnchorStyles.Left });
        page.Controls.Add(idleRow);
        page.Controls.Add(Note("Any key or mouse movement turns it back on as it was."));

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right, Margin = new Padding(0, 8, 0, 0) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(LogicalToDeviceUnits(80), 0) };
        var ok = new Button { Text = "OK", AutoSize = true, MinimumSize = new Size(LogicalToDeviceUnits(80), 0) };
        cancel.Click += delegate { Close(); };
        ok.Click += delegate { Save(); };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = cancel;

        var outer = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
        outer.Controls.Add(page, 0, 0);
        outer.Controls.Add(buttons, 0, 1);
        Controls.Add(outer);
        DialogTheme.Track(this);
    }

    private void Save()
    {
        var s = new AppSettings
        {
            FnSteps = (AppSettings.Steps)fnSteps.SelectedIndex,
            RestoreAtStartup = restore.Checked,
            ShowIndicator = indicator.Checked,
            HotkeyEnabled = hotkeyOn.Checked,
            Hotkey = hotkeyText,
            ScheduleEnabled = scheduleOn.Checked,
            ScheduleStart = from.Value,
            ScheduleEnd = to.Value,
            BackgroundBrightness = backgroundBrightness.SelectedIndex,
            ScheduleTheme = scheduleMode.SelectedIndex,
            SchedulePercent = int.Parse(scheduleBrightness.Text.TrimEnd('%')),
            IdleEnabled = idleOn.Checked,
            IdleMinutes = (int)idleMinutes.Value,
        };
        if (s.ScheduleEnabled && s.ScheduleStart == s.ScheduleEnd)
        {
            MessageBox.Show(this, "The schedule's start and end times are the same.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (startWithWindows.Enabled && startWithWindows.Checked != autoStartWas)
        {
            try
            {
                AutoStart.SetEnabled(startWithWindows.Checked);
                LegionDim.Log("Start with Windows: " + (startWithWindows.Checked ? "on" : "off"));
            }
            catch (Exception e)
            {
                LegionDim.Log("Cannot change autostart: " + e.Message);
                MessageBox.Show(this, "Could not change Start with Windows.\r\n\r\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }
        try { s.Save(); }
        catch (Exception e)
        {
            LegionDim.Log("Cannot save settings: " + e.Message);
            MessageBox.Show(this, "Could not save the settings.\r\n\r\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        Close();
        saved(s);
        if (themeBox.SelectedIndex >= 0 && themeBox.SelectedIndex != theme) themeChosen(themeBox.SelectedIndex);
    }

    private FlowLayoutPanel Row()
    {
        return new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 0) };
    }

    private Label Note(string text)
    {
        return new Label { AutoSize = true, Text = text, Tag = DialogTheme.NoteTag, Margin = new Padding(LogicalToDeviceUnits(18), 0, 0, 10), MaximumSize = new Size(LogicalToDeviceUnits(460), 0) };
    }
}
