using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Settings and About in the same theme as the tray menu: the saved choice (Dark, Light or System,
// which follows Windows), white on black or black on white. In high-contrast mode the dialogs keep
// Windows' own colours. Open dialogs are recoloured when the choice or Windows' mode changes.
internal static class DialogTheme
{
    private static readonly List<Form> open = new List<Form>();
    private static int choice = MenuTheme.SystemTheme;

    // Dark-mode accents that WinForms has no table for, at least 7:1 against black.
    private static readonly Color DarkLink = Color.FromArgb(0x8C, 0xC8, 0xFF);
    private static readonly Color DarkField = Color.FromArgb(0x00, 0x00, 0x00);

    internal const string NoteTag = "note";

    // The tray calls this at start and whenever the theme or Windows' colours change.
    internal static void Set(int theme)
    {
        choice = theme;
        foreach (Form form in open.ToArray()) Apply(form);
    }

    internal static void Track(Form form)
    {
        open.Add(form);
        form.FormClosed += delegate { open.Remove(form); };
        form.HandleCreated += delegate { SetDarkTitleBar(form, IsDark()); };
        Apply(form);
    }

    private static bool IsDark()
    {
        return !SystemInformation.HighContrast && MenuTheme.Resolve(choice) == Theme.Dark;
    }

    private static void Apply(Form form)
    {
        Theme theme = SystemInformation.HighContrast ? null : MenuTheme.Resolve(choice);
        bool dark = theme == Theme.Dark;
        form.SuspendLayout();
        Paint(form, theme, dark);
        form.ResumeLayout(true);
        if (form.IsHandleCreated) SetDarkTitleBar(form, dark);
        form.Invalidate(true);
    }

    // theme null: Windows' own colours (high contrast).
    private static void Paint(Control control, Theme theme, bool dark)
    {
        Color back = theme == null ? Color.Empty : theme.Back;
        Color text = theme == null ? Color.Empty : theme.Text;
        control.BackColor = back;
        control.ForeColor = text;

        var button = control as Button;
        var check = control as CheckBox;
        var link = control as LinkLabel;
        var label = control as Label;
        var combo = control as ComboBox;
        var upDown = control as NumericUpDown;
        var textBox = control as TextBox;

        if (button != null)
        {
            button.FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard;
            button.UseVisualStyleBackColor = !dark;
            if (dark)
            {
                button.FlatAppearance.BorderColor = theme.Line;
                button.FlatAppearance.MouseOverBackColor = theme.Hover;
                button.FlatAppearance.MouseDownBackColor = theme.Hover;
            }
        }
        else if (check != null)
        {
            check.FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard;
            if (dark)
            {
                check.FlatAppearance.BorderColor = theme.Text;
                check.FlatAppearance.CheckedBackColor = theme.Back;
                check.FlatAppearance.MouseOverBackColor = theme.Hover;
                check.FlatAppearance.MouseDownBackColor = theme.Hover;
            }
        }
        else if (link != null)
        {
            // Color.Empty puts back Windows' own link colours.
            link.LinkColor = dark ? DarkLink : Color.Empty;
            link.ActiveLinkColor = dark ? DarkLink : Color.Empty;
            link.VisitedLinkColor = dark ? DarkLink : Color.Empty;
        }
        else if (label != null && NoteTag.Equals(label.Tag))
        {
            label.ForeColor = theme == null ? SystemColors.GrayText : theme.Disabled;
        }
        else if (combo != null)
        {
            // WinForms' flat combo draws its button light whatever the colours; Windows' own dark
            // combo theme (Windows 10 1809 and later) draws all of it dark.
            if (dark) combo.BackColor = DarkField;
            ControlTheme.For(combo).Name = dark ? "DarkMode_CFD" : null;
        }
        else if (textBox != null)
        {
            // Read-only boxes would otherwise be grey.
            textBox.BackColor = dark ? DarkField : theme == null ? SystemColors.Window : theme.Back;
        }
        else if (upDown != null)
        {
            if (dark) upDown.BackColor = DarkField;
            if (upDown.Controls.Count > 0) SpinPainter.For(upDown.Controls[0]).Theme = dark ? theme : null;
        }

        // A NumericUpDown's spin buttons and edit box are handled above; its edit box takes the colours itself.
        if (upDown != null) return;
        foreach (Control child in control.Controls) Paint(child, theme, dark);
    }

    private static void SetDarkTitleBar(Form form, bool dark)
    {
        int value = dark ? 1 : 0;
        try
        {
            // 20 on Windows 10 20H1 and later, 19 before that.
            if (DwmSetWindowAttribute(form.Handle, 20, ref value, sizeof(int)) != 0)
                DwmSetWindowAttribute(form.Handle, 19, ref value, sizeof(int));
        }
        catch (Exception e) { LegionDim.Log("Cannot set the title bar colour: " + e.Message); }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

    // A control's visual-style name, set again if its window is recreated. null is Windows' default.
    private sealed class ControlTheme
    {
        private readonly Control control;
        private string name;

        private ControlTheme(Control control)
        {
            this.control = control;
            control.HandleCreated += delegate { Set(); };
        }

        internal static ControlTheme For(Control control)
        {
            var theme = control.Tag as ControlTheme;
            if (theme == null) control.Tag = theme = new ControlTheme(control);
            return theme;
        }

        internal string Name
        {
            set
            {
                if (value == name) return;
                name = value;
                if (control.IsHandleCreated) { Set(); control.Invalidate(); }
            }
        }

        private void Set()
        {
            try { SetWindowTheme(control.Handle, name, null); }
            catch (Exception e) { LegionDim.Log("Cannot set a control's theme: " + e.Message); }
        }
    }

    // WinForms draws a NumericUpDown's arrow buttons in the light visual style whatever the colours.
    // In dark mode this paints over them after each paint: theme background, arrows in the text
    // colour, the pressed half highlighted.
    private sealed class SpinPainter : NativeWindow
    {
        private const int WM_PAINT = 0x000F;
        private readonly Control buttons;
        private Theme theme;

        private SpinPainter(Control buttons)
        {
            this.buttons = buttons;
            buttons.HandleCreated += delegate { AssignHandle(buttons.Handle); };
            buttons.HandleDestroyed += delegate { ReleaseHandle(); };
            if (buttons.IsHandleCreated) AssignHandle(buttons.Handle);
        }

        internal static SpinPainter For(Control buttons)
        {
            var painter = buttons.Tag as SpinPainter;
            if (painter == null) buttons.Tag = painter = new SpinPainter(buttons);
            return painter;
        }

        internal Theme Theme
        {
            set { theme = value; buttons.Invalidate(); }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_PAINT && theme != null) Draw();
        }

        private void Draw()
        {
            Rectangle all = buttons.ClientRectangle;
            if (all.Width <= 0 || all.Height <= 0) return;
            int half = all.Height / 2;
            var up = new Rectangle(0, 0, all.Width, half);
            var down = new Rectangle(0, half, all.Width, all.Height - half);
            Point cursor = buttons.PointToClient(Control.MousePosition);
            bool pressed = (Control.MouseButtons & MouseButtons.Left) != 0;
            using (Graphics g = Graphics.FromHwnd(Handle))
            using (var back = new SolidBrush(theme.Back))
            using (var hover = new SolidBrush(theme.Hover))
            using (var arrow = new SolidBrush(theme.Text))
            using (var line = new Pen(theme.Line))
            {
                g.FillRectangle(pressed && up.Contains(cursor) ? hover : back, up);
                g.FillRectangle(pressed && down.Contains(cursor) ? hover : back, down);
                g.DrawLine(line, 0, 0, 0, all.Height);
                Triangle(g, arrow, up, true);
                Triangle(g, arrow, down, false);
            }
        }

        private static void Triangle(Graphics g, Brush brush, Rectangle r, bool up)
        {
            int h = Math.Max(2, Math.Min(r.Height - 4, (r.Width * 3 / 5) / 2)), w = h * 2;
            int x = r.Left + (r.Width - w) / 2 + 1, y = r.Top + (r.Height - h) / 2;
            Point[] points = up
                ? new[] { new Point(x, y + h), new Point(x + w, y + h), new Point(x + w / 2, y) }
                : new[] { new Point(x, y), new Point(x + w, y), new Point(x + w / 2, y + h) };
            g.FillPolygon(brush, points);
        }
    }
}

// A time of day as two zero-padded spin boxes, hours and minutes. Replaces DateTimePicker, which
// cannot be drawn in dark colours.
internal sealed class TimeInput : FlowLayoutPanel
{
    private readonly TwoDigitUpDown hours, minutes;

    internal TimeInput(TimeSpan time, string name, int boxWidth)
    {
        AutoSize = true;
        WrapContents = false;
        Margin = new Padding(3, 0, 3, 0);
        Anchor = AnchorStyles.Left;
        hours = new TwoDigitUpDown { Maximum = 23, Value = time.Hours, Width = boxWidth, AccessibleName = name + " hour", Margin = Padding.Empty };
        minutes = new TwoDigitUpDown { Maximum = 59, Value = time.Minutes, Width = boxWidth, AccessibleName = name + " minute", Margin = Padding.Empty };
        Controls.Add(hours);
        Controls.Add(new Label { AutoSize = true, Text = ":", Anchor = AnchorStyles.Left, Margin = new Padding(1, 0, 1, 0) });
        Controls.Add(minutes);
    }

    internal TimeSpan Value
    {
        get { return new TimeSpan((int)hours.Value, (int)minutes.Value, 0); }
    }

    private sealed class TwoDigitUpDown : NumericUpDown
    {
        protected override void UpdateEditText()
        {
            if (UserEdit) ParseEditText();
            ChangingText = true;
            Text = ((int)Value).ToString("00");
        }
    }
}
