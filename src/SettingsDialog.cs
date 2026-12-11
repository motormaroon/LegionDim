using System;
using System.Drawing;
using System.Windows.Forms;

// LegionDim's options in one window: startup restore, the on-screen indicator, the Extra Dim
// hotkey, the evening schedule and turning the backlight off when idle. OK saves them all.
internal sealed class SettingsDialog : Form
{
    private static SettingsDialog open;
    private readonly Action<AppSettings> saved;
    private readonly CheckBox restore, indicator, hotkeyOn, scheduleOn, idleOn;
    private readonly TextBox hotkey;
    private readonly DateTimePicker from, to;
    private readonly ComboBox scheduleMode;
    private readonly NumericUpDown idleMinutes;
    private string hotkeyText;

    internal static void ShowSingle(Action<AppSettings> saved)
    {
        if (open != null && !open.IsDisposed)
        {
            open.Activate();
            return;
        }
        open = new SettingsDialog(AppSettings.Load(), saved);
        open.FormClosed += delegate { open = null; };
        open.Show();
        open.Activate();
    }

    private SettingsDialog(AppSettings s, Action<AppSettings> saved)
    {
        this.saved = saved;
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

        restore = new CheckBox { AutoSize = true, Text = "Restore the last brightness or Extra Dim mode when LegionDim starts", Checked = s.RestoreAtStartup, Margin = new Padding(0, 0, 0, 4) };
        indicator = new CheckBox { AutoSize = true, Text = "Show the level on screen when it changes from the keyboard, hotkey or schedule", Checked = s.ShowIndicator, Margin = new Padding(0, 0, 0, 12) };
        page.Controls.Add(restore);
        page.Controls.Add(indicator);

        var hotkeyRow = Row();
        hotkeyOn = new CheckBox { AutoSize = true, Text = "Hotkey to turn Extra Dim on and off:", Checked = s.HotkeyEnabled, Anchor = AnchorStyles.Left };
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
        page.Controls.Add(Note("Click the box and press a combination with Ctrl or Alt. Extra Dim uses the variant you chose last."));

        var scheduleRow = Row();
        scheduleOn = new CheckBox { AutoSize = true, Text = "Every day, switch to", Checked = s.ScheduleEnabled, Anchor = AnchorStyles.Left };
        scheduleMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(200), Anchor = AnchorStyles.Left };
        scheduleMode.Items.AddRange(ExtraDim.Names);
        scheduleMode.SelectedIndex = s.ScheduleVariant;
        scheduleRow.Controls.Add(scheduleOn);
        scheduleRow.Controls.Add(scheduleMode);
        page.Controls.Add(scheduleRow);
        var timesRow = Row();
        timesRow.Padding = new Padding(LogicalToDeviceUnits(18), 0, 0, 0);
        from = TimePicker(s.ScheduleStart);
        to = TimePicker(s.ScheduleEnd);
        timesRow.Controls.Add(new Label { AutoSize = true, Text = "from", Anchor = AnchorStyles.Left });
        timesRow.Controls.Add(from);
        timesRow.Controls.Add(new Label { AutoSize = true, Text = "until", Anchor = AnchorStyles.Left });
        timesRow.Controls.Add(to);
        page.Controls.Add(timesRow);
        page.Controls.Add(Note("At the end time your previous level comes back, unless you changed it yourself in between."));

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
    }

    private void Save()
    {
        var s = new AppSettings
        {
            RestoreAtStartup = restore.Checked,
            ShowIndicator = indicator.Checked,
            HotkeyEnabled = hotkeyOn.Checked,
            Hotkey = hotkeyText,
            ScheduleEnabled = scheduleOn.Checked,
            ScheduleStart = from.Value.TimeOfDay,
            ScheduleEnd = to.Value.TimeOfDay,
            ScheduleVariant = Math.Max(0, scheduleMode.SelectedIndex),
            IdleEnabled = idleOn.Checked,
            IdleMinutes = (int)idleMinutes.Value,
        };
        s.ScheduleStart = new TimeSpan(s.ScheduleStart.Hours, s.ScheduleStart.Minutes, 0);
        s.ScheduleEnd = new TimeSpan(s.ScheduleEnd.Hours, s.ScheduleEnd.Minutes, 0);
        if (s.ScheduleEnabled && s.ScheduleStart == s.ScheduleEnd)
        {
            MessageBox.Show(this, "The schedule's start and end times are the same.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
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
    }

    private FlowLayoutPanel Row()
    {
        return new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 0) };
    }

    private Label Note(string text)
    {
        return new Label { AutoSize = true, Text = text, ForeColor = SystemColors.GrayText, Margin = new Padding(LogicalToDeviceUnits(18), 0, 0, 10), MaximumSize = new Size(LogicalToDeviceUnits(460), 0) };
    }

    private DateTimePicker TimePicker(TimeSpan time)
    {
        return new DateTimePicker
        {
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "HH:mm",
            ShowUpDown = true,
            Value = DateTime.Today + time,
            Width = LogicalToDeviceUnits(80),
            Anchor = AnchorStyles.Left,
        };
    }
}
