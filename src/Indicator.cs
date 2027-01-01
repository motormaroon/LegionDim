using System;
using System.Drawing;
using System.Windows.Forms;

// A small on-screen indicator near the bottom of the screen, like Windows' own volume indicator.
// It never takes focus, lets clicks through, makes no sound and leaves nothing in the
// notification centre. Hides itself after a moment.
internal sealed class Indicator : Form
{
    private const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private readonly Timer hide = new Timer { Interval = 1600 };
    private string text = "";
    private int level = -1;
    private Theme theme = Theme.Dark;

    internal Indicator()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        Font = new Font(SystemFonts.MessageBoxFont.FontFamily, SystemFonts.MessageBoxFont.Size * 1.15f);
        hide.Tick += delegate { hide.Stop(); Hide(); };
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return p;
        }
    }

    // level 0-9 draws a ten-step bar; -1 shows the text alone (Extra Dim, idle).
    internal void ShowState(string text, int level, Theme theme)
    {
        this.text = text;
        this.level = level;
        this.theme = theme;
        float scale = DeviceScale();
        Size = new Size((int)(260 * scale), (int)((level >= 0 ? 64 : 44) * scale));
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Bottom - Height - (int)(48 * scale));
        BackColor = theme.Back;
        Invalidate();
        if (!Visible) Show();
        hide.Stop();
        hide.Start();
    }

    private float DeviceScale()
    {
        using (var g = CreateGraphics()) return g.DpiX / 96f;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        float scale = e.Graphics.DpiX / 96f;
        int pad = (int)(14 * scale);
        using (var border = new Pen(theme.Line)) e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        var textArea = new Rectangle(pad, pad / 2, Width - 2 * pad, (int)(28 * scale));
        TextRenderer.DrawText(e.Graphics, text, Font, textArea, theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (level < 0) return;
        int gap = (int)Math.Max(2, 3 * scale), top = textArea.Bottom + (int)(4 * scale), height = (int)(10 * scale);
        int width = (Width - 2 * pad - 8 * gap) / 9;
        using (var on = new SolidBrush(theme.Text))
        using (var off = new SolidBrush(theme.Disabled))
        {
            // Nine segments for 20%-100%; Off leaves them all empty.
            for (int i = 0; i < 9; i++)
            {
                var r = new Rectangle(pad + i * (width + gap), top, width, height);
                if (i < level) e.Graphics.FillRectangle(on, r);
                else using (var outline = new Pen(off.Color)) e.Graphics.DrawRectangle(outline, r.X, r.Y, r.Width - 1, r.Height - 1);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) hide.Dispose();
        base.Dispose(disposing);
    }
}

// Opens on a left-click of the tray icon: a slider for the ten levels (the mouse wheel moves it)
// and a button that turns Extra Dim on or off. Closes when it loses focus.
internal sealed class BrightnessFlyout : Form
{
    private readonly TrackBar slider;
    private bool showTenPercent;
    private readonly Label value;
    private readonly Button extraDim;
    private readonly Action<int> levelChosen;
    private readonly Action extraDimToggled;
    private bool updating;

    internal BrightnessFlyout(Theme theme, Action<int> levelChosen, Action extraDimToggled)
    {
        this.levelChosen = levelChosen;
        this.extraDimToggled = extraDimToggled;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.Font;
        Font = SystemFonts.MessageBoxFont;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(1);
        BackColor = theme.Line; // the 1px padding shows as a border

        var layout = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, BackColor = theme.Back, Padding = new Padding(12, 10, 12, 10), Margin = Padding.Empty };
        layout.Controls.Add(new Label { AutoSize = true, Text = "Keyboard backlight", ForeColor = theme.Text, Margin = new Padding(0, 0, 0, 6) }, 0, 0);
        value = new Label { AutoSize = true, ForeColor = theme.Text, Anchor = AnchorStyles.Right, Margin = new Padding(0, 0, 0, 6) };
        layout.Controls.Add(value, 1, 0);
        slider = new TrackBar { Minimum = 0, Maximum = 9, SmallChange = 1, LargeChange = 1, TickStyle = TickStyle.None, BackColor = theme.Back, Width = LogicalToDeviceUnits(240), Margin = Padding.Empty };
        slider.ValueChanged += delegate
        {
            int level = slider.Value;
            if (showTenPercent && level > 0) level = level == 1 ? 10 : level - 1;
            value.Text = level == 10 ? "10%" : level == 0 ? "Off" : ((level + 1) * 10) + "%";
            if (!updating) this.levelChosen(level);
        };
        layout.Controls.Add(slider, 0, 1);
        layout.SetColumnSpan(slider, 2);
        extraDim = new Button { AutoSize = true, FlatStyle = FlatStyle.Flat, ForeColor = theme.Text, BackColor = theme.Back, Margin = new Padding(0, 6, 0, 0) };
        extraDim.FlatAppearance.BorderColor = theme.Line;
        extraDim.Click += delegate { this.extraDimToggled(); };
        layout.Controls.Add(extraDim, 0, 2);
        layout.SetColumnSpan(extraDim, 2);
        Controls.Add(layout);
        Deactivate += delegate { Close(); };
        KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
    }

    // Shows the keyboard's state without sending it back to the keyboard.
    internal void ShowState(int level, bool extraDimOn, bool allowTenPercent)
    {
        updating = true;
        try
        {
            showTenPercent = allowTenPercent;
            slider.Maximum = showTenPercent ? 10 : 9;
            slider.Value = level == 10 ? 1 : showTenPercent && level > 0 ? level + 1 : level;
            value.Text = level == 10 ? "10%" : level == 0 ? "Off" : ((level + 1) * 10) + "%";
        }
        finally { updating = false; }
        extraDim.Visible = allowTenPercent;
        extraDim.Text = extraDimOn ? "Restore previous brightness" : "Switch to 10%";
    }

    // Above the taskbar, centred on the mouse, kept on screen.
    internal void ShowNear(Point cursor)
    {
        CreateControl();
        PerformLayout();
        Rectangle area = Screen.FromPoint(cursor).WorkingArea;
        int x = Math.Max(area.Left + 8, Math.Min(cursor.X - Width / 2, area.Right - Width - 8));
        int y = cursor.Y > area.Bottom - 8 ? area.Bottom - Height - 8 : Math.Max(area.Top + 8, Math.Min(cursor.Y - Height - 8, area.Bottom - Height - 8));
        Location = new Point(x, y);
        Show();
        Activate();
        slider.Focus();
    }
}
