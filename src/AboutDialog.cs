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
        DialogTheme.Track(this);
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
