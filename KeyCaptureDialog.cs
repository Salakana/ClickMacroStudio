using System.Runtime.InteropServices;

namespace ClickMacroStudio;

sealed class KeyCaptureDialog : Form, IMessageFilter
{
    [DllImport("user32.dll")]
    static extern short GetKeyState(int virtualKey);

    readonly Label prompt = new()
    {
        Text = "Press a key or hold the modifiers and press the final key.",
        Dock = DockStyle.Fill,
        Padding = new Padding(16),
        TextAlign = ContentAlignment.MiddleCenter
    };

    Keys pending;
    public string? CapturedKey { get; private set; }

    public KeyCaptureDialog(string title)
    {
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(500, 125);
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8)
        };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(cancel);
        Controls.Add(prompt);
        Controls.Add(buttons);
    }

    public bool PreFilterMessage(ref Message message)
    {
        if (ActiveForm != this || message.Msg is not (0x100 or 0x101 or 0x104 or 0x105))
            return false;

        var key = (Keys)message.WParam.ToInt32();
        bool released = message.Msg is 0x101 or 0x105;
        if (released)
        {
            if (pending != Keys.None && key == pending) DialogResult = DialogResult.OK;
            return true;
        }
        if (pending != Keys.None || IsModifier(key)) return true;

        var parts = new List<string>();
        Keys modifiers = ModifierKeys;
        if ((modifiers & Keys.Control) != 0) parts.Add("Ctrl");
        if ((modifiers & Keys.Shift) != 0) parts.Add("Shift");
        if ((modifiers & Keys.Alt) != 0) parts.Add("Alt");
        if (GetKeyState((int)Keys.LWin) < 0 || GetKeyState((int)Keys.RWin) < 0) parts.Add("Win");
        parts.Add(key.ToString());
        string text = string.Join("+", parts);
        try
        {
            Shortcut.Parse(text);
            pending = key;
            CapturedKey = text;
            prompt.Text = $"{text} captured. Release the key to confirm.";
        }
        catch (ArgumentException e) { prompt.Text = e.Message; }
        return true;
    }

    static bool IsModifier(Keys key) => key is Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey
        or Keys.ControlKey or Keys.LControlKey or Keys.RControlKey or Keys.Menu or Keys.LMenu
        or Keys.RMenu or Keys.LWin or Keys.RWin;

    protected override void OnShown(EventArgs e)
    {
        Application.AddMessageFilter(this);
        base.OnShown(e);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        if (DialogResult == DialogResult.None)
        {
            pending = Keys.None;
            CapturedKey = null;
            prompt.Text = "Press a key or hold the modifiers and press the final key.";
        }
        base.OnDeactivate(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Application.RemoveMessageFilter(this);
        base.Dispose(disposing);
    }
}
