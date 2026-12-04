using System.Runtime.InteropServices;

namespace ClickMacroStudio;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainWindow());
    }
}

enum ActionKind { LeftClick, RightClick, MiddleClick, LeftDoubleClick, RightDoubleClick, Move, KeyPress, Wait }
enum TargetKind { Cursor, Point, Rectangle, Desktop }
enum RestoreKind { Never, AfterStep, AtEnd }
enum StepPointerReturn { UseProfile, PreviousPosition, KeepPosition }

sealed class Step
{
    public Step() { }

    public ActionKind Action { get; set; } = ActionKind.LeftClick;
    public TargetKind Target { get; set; } = TargetKind.Rectangle;
    public int X { get; set; } = -1332;
    public int Y { get; set; } = 282;
    public int Width { get; set; } = 36;
    public int Height { get; set; } = 36;
    public int MinMs { get; set; } = 65000;
    public int MaxMs { get; set; } = 80000;
    public string Key { get; set; } = "Space";
    public StepPointerReturn ReturnPointer { get; set; } = StepPointerReturn.UseProfile;

    public Step Copy() => (Step)MemberwiseClone();
}

sealed class Profile
{
    public Profile() { }

    public string Name { get; set; } = "Random click";
    public string Shortcut { get; set; } = "Add";
    public int MinRepeats { get; set; }
    public int MaxRepeats { get; set; }
    public RestoreKind Restore { get; set; } = RestoreKind.AfterStep;
    public List<Step> Steps { get; set; } = [new()];

    public Profile Copy()
    {
        var copy = (Profile)MemberwiseClone();
        copy.Steps = Steps.Select(step => step.Copy()).ToList();
        return copy;
    }
}

readonly record struct Shortcut(uint Modifiers, Keys Key)
{
    public static Shortcut Parse(string text)
    {
        uint modifiers = 0;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        foreach (string part in parts[..^1])
        {
            uint flag = part.ToUpperInvariant() switch
            {
                "ALT" => 1, "CTRL" or "CONTROL" => 2, "SHIFT" => 4, "WIN" => 8,
                _ => throw new ArgumentException($"Unknown modifier: {part}.")
            };
            if ((modifiers & flag) != 0) throw new ArgumentException($"Repeated modifier: {part}.");
            modifiers |= flag;
        }
        string name = parts[^1];
        if (name.Length == 1 && char.IsAsciiDigit(name[0])) name = "D" + name;
        if (name.Equals("Space", StringComparison.OrdinalIgnoreCase)) return new(modifiers, Keys.Space);
        if (!Enum.GetNames<Keys>().Contains(name, StringComparer.OrdinalIgnoreCase) ||
            !Enum.TryParse(name, true, out Keys key) || (int)key is < 8 or > 254 ||
            key is Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LWin or Keys.RWin ||
            (int)key is >= 160 and <= 165)
            throw new ArgumentException($"Unknown key: {parts[^1]}. Use a key name such as A, Enter, F9 or Add.");
        return new(modifiers, key);
    }
}

static class Native
{
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr window, int id);

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint count, [In] Input[] inputs, int size);

    [StructLayout(LayoutKind.Sequential)]
    struct Input { public uint Type; public InputData Data; }

    [StructLayout(LayoutKind.Explicit)]
    struct InputData
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyboardInput
    {
        public ushort Key, ScanCode;
        public uint Flags, Time;
        public UIntPtr Extra;
    }

    static void Send(Input[] inputs, Input[] releaseOnFailure)
    {
        int size = Marshal.SizeOf<Input>();
        uint sent = SendInput((uint)inputs.Length, inputs, size);
        if (sent == inputs.Length) return;
        if (sent > 0) SendInput((uint)releaseOnFailure.Length, releaseOnFailure, size);
        throw new InvalidOperationException("Windows blocked input. The target may be running with higher privileges.");
    }

    public static void Click(ActionKind kind)
    {
        uint down = kind switch
        {
            ActionKind.RightClick or ActionKind.RightDoubleClick => 8,
            ActionKind.MiddleClick => 32,
            _ => 2
        };
        var press = new Input { Data = new InputData { Mouse = new MouseInput { Flags = down } } };
        var release = new Input { Data = new InputData { Mouse = new MouseInput { Flags = down * 2 } } };
        Send(kind is ActionKind.LeftDoubleClick or ActionKind.RightDoubleClick
            ? [press, release, press, release] : [press, release], [release]);
    }

    static Input KeyInput(Keys key, bool release)
    {
        bool extended = key is Keys.RControlKey or Keys.RMenu or Keys.Insert or Keys.Delete
            or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown or Keys.Left or Keys.Right
            or Keys.Up or Keys.Down or Keys.NumLock or Keys.Divide or Keys.LWin or Keys.RWin
            or Keys.Apps or Keys.PrintScreen;
        return new Input
        {
            Type = 1,
            Data = new InputData { Keyboard = new KeyboardInput
            {
                Key = (ushort)key,
                Flags = (extended ? 1u : 0u) | (release ? 2u : 0u)
            } }
        };
    }

    public static void Press(Shortcut shortcut)
    {
        var keys = new List<Keys>();
        if ((shortcut.Modifiers & 2) != 0) keys.Add(Keys.LControlKey);
        if ((shortcut.Modifiers & 4) != 0) keys.Add(Keys.LShiftKey);
        if ((shortcut.Modifiers & 1) != 0) keys.Add(Keys.LMenu);
        if ((shortcut.Modifiers & 8) != 0) keys.Add(Keys.LWin);
        keys.Add(shortcut.Key);
        Input[] releases = keys.AsEnumerable().Reverse().Select(key => KeyInput(key, true)).ToArray();
        Send(keys.Select(key => KeyInput(key, false)).Concat(releases).ToArray(), releases);
    }
}

static class Playback
{
    public static bool UsesPointer(Step step) => step.Action is not (ActionKind.KeyPress or ActionKind.Wait);

    public static int RandomBetween(int min, int max) => (int)Random.Shared.NextInt64(min, (long)max + 1);

    public static Rectangle[] Regions(Step step)
    {
        var requested = step.Target == TargetKind.Desktop
            ? SystemInformation.VirtualScreen : new Rectangle(step.X, step.Y, step.Width, step.Height);
        return Screen.AllScreens.Select(screen => Rectangle.Intersect(requested, screen.Bounds))
            .Where(area => area.Width > 0 && area.Height > 0).Distinct().ToArray();
    }

    public static void Validate(Profile profile)
    {
        if (profile.MinRepeats < 0 || profile.MaxRepeats < profile.MinRepeats ||
            (profile.MinRepeats == 0 && profile.MaxRepeats != 0))
            throw new ArgumentException("Use 0 and 0 to repeat until stopped, or enter a positive repeat range.");
        if (profile.Steps.Count == 0) throw new ArgumentException("Add at least one step.");
        for (int i = 0; i < profile.Steps.Count; i++)
        {
            var step = profile.Steps[i];
            try
            {
                if (step.MinMs < 0 || step.MaxMs < step.MinMs)
                    throw new ArgumentException("Maximum delay must be at least the minimum delay, and both must be nonnegative.");
                if (step.Action == ActionKind.KeyPress) Shortcut.Parse(step.Key);
                if (!UsesPointer(step)) continue;
                if (step.Target == TargetKind.Point && !Screen.AllScreens.Any(s => s.Bounds.Contains(step.X, step.Y)))
                    throw new ArgumentException("Point is outside your monitors.");
                if (step.Target == TargetKind.Rectangle &&
                    (step.Width <= 0 || step.Height <= 0 || (long)step.X + step.Width > int.MaxValue ||
                    (long)step.Y + step.Height > int.MaxValue || Regions(step).Length == 0))
                    throw new ArgumentException(
                        $"Rectangle X {step.X}, Y {step.Y}, {step.Width} × {step.Height} does not cover a usable screen area. Use Pick area to select it again.");
            }
            catch (ArgumentException e) { throw new ArgumentException($"Step {i + 1} — {e.Message}"); }
        }
    }

    static Point PickPoint(Step step)
    {
        if (step.Target == TargetKind.Point) return new(step.X, step.Y);
        var regions = Regions(step);
        long total = regions.Sum(area => (long)area.Width * area.Height);
        if (total == 0) throw new InvalidOperationException("The target area is outside your current monitors.");
        long sample = Random.Shared.NextInt64(total);
        foreach (var area in regions)
        {
            long size = (long)area.Width * area.Height;
            if (sample < size)
                return new(area.X + (int)(sample % area.Width), area.Y + (int)(sample / area.Width));
            sample -= size;
        }
        throw new InvalidOperationException("Could not select a point.");
    }

    public static void Execute(Step step, RestoreKind restore)
    {
        if (step.Action == ActionKind.Wait) return;
        if (step.Action == ActionKind.KeyPress) { Native.Press(Shortcut.Parse(step.Key)); return; }
        Point before = Cursor.Position;
        bool move = step.Target != TargetKind.Cursor;
        bool returnAfterStep = step.ReturnPointer switch
        {
            StepPointerReturn.PreviousPosition => true,
            StepPointerReturn.KeepPosition => false,
            _ => restore == RestoreKind.AfterStep
        };
        try
        {
            if (move)
            {
                Point point = PickPoint(step);
                if (!Screen.AllScreens.Any(screen => screen.Bounds.Contains(point)))
                    throw new InvalidOperationException("The target point is outside your current monitors.");
                Cursor.Position = point;
                if (Cursor.Position != point) throw new InvalidOperationException("Windows could not move the pointer.");
            }
            if (step.Action != ActionKind.Move) Native.Click(step.Action);
        }
        finally
        {
            if (move && returnAfterStep) Cursor.Position = before;
        }
    }
}
