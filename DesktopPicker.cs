namespace ClickMacroStudio;

sealed class DesktopPicker : Form
{
    readonly bool pickArea;
    readonly System.Windows.Forms.Timer refresh = new() { Interval = 33 };
    Point? dragStart;
    Point pointer;

    public Rectangle Selection { get; private set; }

    public DesktopPicker(bool pickArea)
    {
        this.pickArea = pickArea;
        AutoScaleMode = AutoScaleMode.None;
        AutoSize = false;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(20, 28, 41);
        Opacity = 0.48;
        DoubleBuffered = true;
        base.Cursor = Cursors.Cross;
        Bounds = SystemInformation.VirtualScreen;
        pointer = Cursor.Position;
        refresh.Tick += (_, _) =>
        {
            pointer = Cursor.Position;
            Invalidate();
        };
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Bounds = SystemInformation.VirtualScreen;
        Activate();
        refresh.Start();
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData != Keys.Escape) return base.ProcessCmdKey(ref message, keyData);
        DialogResult = DialogResult.Cancel;
        return true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Right)
        {
            DialogResult = DialogResult.Cancel;
            return;
        }
        if (e.Button != MouseButtons.Left) return;

        dragStart = Cursor.Position;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || dragStart is not Point start) return;
        Point end = Cursor.Position;
        if (!pickArea)
        {
            if (Screen.AllScreens.Any(screen => screen.Bounds.Contains(end)))
            {
                Selection = new Rectangle(end.X, end.Y, 1, 1);
                DialogResult = DialogResult.OK;
            }
            return;
        }

        Rectangle area = Rectangle.Intersect(InclusiveArea(start, end), SystemInformation.VirtualScreen);
        dragStart = null;
        Capture = false;
        if (!Screen.AllScreens.Any(screen => screen.Bounds.IntersectsWith(area)))
        {
            Invalidate();
            return;
        }

        Selection = area;
        DialogResult = DialogResult.OK;
    }

    static Rectangle InclusiveArea(Point a, Point b) => Rectangle.FromLTRB(
        Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
        Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var screen = Screen.FromPoint(pointer).Bounds;
        Rectangle monitor = RectangleToClient(screen);
        Point local = PointToClient(pointer);
        using var outline = new Pen(Color.White, 2);
        string details = $"X {pointer.X}, Y {pointer.Y}";

        if (pickArea && dragStart is Point start)
        {
            Rectangle area = InclusiveArea(start, pointer);
            Rectangle display = RectangleToClient(area);
            using var fill = new SolidBrush(Color.FromArgb(115, 110, 197, 255));
            e.Graphics.FillRectangle(fill, display);
            e.Graphics.DrawRectangle(outline, display.X, display.Y, display.Width - 1, display.Height - 1);
            details = $"{area.Width} × {area.Height} px   |   X {area.X}, Y {area.Y}";
        }
        else
        {
            e.Graphics.DrawLine(outline, local.X - 12, local.Y, local.X + 12, local.Y);
            e.Graphics.DrawLine(outline, local.X, local.Y - 12, local.X, local.Y + 12);
        }

        string instruction = pickArea ? "Drag to select an area" : "Click to select a point";
        TextRenderer.DrawText(e.Graphics, $"{instruction}   |   Esc or right-click to cancel\n{details}",
            Font, new Point(monitor.Left + 20, monitor.Top + 20), Color.White);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            dragStart = null;
            Invalidate();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) refresh.Dispose();
        base.Dispose(disposing);
    }
}
