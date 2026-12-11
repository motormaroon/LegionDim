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

// The tray menu's colours. Dark is white on true black, Light black on true white:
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
    private static readonly string[] Names = { "Dark", "Light", "System" };
    internal const int SystemTheme = 2;

    // 0 Dark, 1 Light, 2 System (the default, also when unset or unreadable): follows Windows'
    // taskbar colour mode. Portable copies keep it in LegionDim.ini as Theme=Dark, Light or System;
    // installed ones in the registry.
    internal static int Load()
    {
        try
        {
            if (Settings.Portable)
            {
                int index = Array.FindIndex(Names, n => string.Equals(n, Settings.Read(ValueName), StringComparison.OrdinalIgnoreCase));
                return index >= 0 ? index : SystemTheme;
            }
            using (var key = Registry.CurrentUser.OpenSubKey(SettingsKey))
            {
                object value = key == null ? null : key.GetValue(ValueName);
                if (value is int && (int)value >= 0 && (int)value < Names.Length) return (int)value;
            }
        }
        catch (Exception e) { LegionDim.Log("Cannot read theme: " + e.Message); }
        return SystemTheme;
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
        var renderer = new ThemedMenuRenderer(Resolve(theme));
        menu.Renderer = renderer;
        ApplyToItems(menu.Items, renderer, theme);
    }

    // The colours to draw with for a saved choice: System picks Dark or Light from Windows' taskbar
    // setting, and high-contrast mode overrides all of them.
    internal static Theme Resolve(int theme)
    {
        Theme chosen = theme == SystemTheme ? (SystemUsesLightTheme() ? Theme.Light : Theme.Dark) : Themes[theme];
        return Theme.Effective(chosen);
    }

    private static bool SystemUsesLightTheme()
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                object value = key == null ? null : key.GetValue("SystemUsesLightTheme");
                return value is int && (int)value != 0;
            }
        }
        catch { return false; }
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
