using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// A system-wide hotkey (RegisterHotKey) delivered to a hidden message-only window on the UI thread.
// RegisterHotKey only claims one key combination: it is not a keyboard hook and sees no other keys.
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int Id = 1;
    private const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;
    private readonly Action pressed;
    private bool registered;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    internal HotkeyWindow(Action pressed)
    {
        this.pressed = pressed;
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
    }

    // Registers the combination, replacing any earlier one. Returns null on success, or why not.
    internal string Register(string text)
    {
        Unregister();
        uint modifiers;
        Keys key;
        if (!TryParse(text, out modifiers, out key)) return "\"" + text + "\" is not a key combination LegionDim understands.";
        if (!RegisterHotKey(Handle, Id, modifiers | MOD_NOREPEAT, (uint)key))
            return Format(text) + " is already used by another program.";
        registered = true;
        return null;
    }

    internal void Unregister()
    {
        if (!registered) return;
        UnregisterHotKey(Handle, Id);
        registered = false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && (int)m.WParam == Id) pressed();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        Unregister();
        DestroyHandle();
    }

    // "Ctrl+Alt+D" style text. At least one of Ctrl, Alt or Win is required, so a plain key is
    // never taken from every other program.
    internal static bool TryParse(string text, out uint modifiers, out Keys key)
    {
        modifiers = 0;
        key = Keys.None;
        if (string.IsNullOrEmpty(text)) return false;
        foreach (string raw in text.Split('+'))
        {
            string part = raw.Trim();
            if (part.Length == 0) return false;
            if (Is(part, "Ctrl", "Control")) modifiers |= MOD_CONTROL;
            else if (Is(part, "Alt")) modifiers |= MOD_ALT;
            else if (Is(part, "Shift")) modifiers |= MOD_SHIFT;
            else if (Is(part, "Win", "Windows")) modifiers |= MOD_WIN;
            else
            {
                if (key != Keys.None) return false;
                Keys parsed;
                if (part.Length == 1 && char.IsDigit(part[0])) part = "D" + part;
                if (!Enum.TryParse(part, true, out parsed) || parsed == Keys.None || (parsed & Keys.Modifiers) != 0) return false;
                key = parsed;
            }
        }
        return key != Keys.None && (modifiers & (MOD_CONTROL | MOD_ALT | MOD_WIN)) != 0;
    }

    // Text for a key pressed in the Settings dialog, or null while only modifiers are held.
    internal static string FromKeyEvent(KeyEventArgs e)
    {
        Keys code = e.KeyCode;
        if (code == Keys.ControlKey || code == Keys.Menu || code == Keys.ShiftKey || code == Keys.LWin || code == Keys.RWin || code == Keys.None) return null;
        var parts = new List<string>();
        if (e.Control) parts.Add("Ctrl");
        if (e.Alt) parts.Add("Alt");
        if (e.Shift) parts.Add("Shift");
        string name = code >= Keys.D0 && code <= Keys.D9 ? ((int)(code - Keys.D0)).ToString() : code.ToString();
        parts.Add(name);
        return string.Join("+", parts);
    }

    internal static string Format(string text)
    {
        uint modifiers;
        Keys key;
        return TryParse(text, out modifiers, out key) ? text : "(none)";
    }

    private static bool Is(string part, params string[] names)
    {
        foreach (string name in names)
            if (string.Equals(part, name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
