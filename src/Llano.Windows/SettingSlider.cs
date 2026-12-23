using System.Drawing.Drawing2D;

namespace LlanoEnhanced;

internal sealed class SettingSlider : UserControl
{
    private readonly TrackBar track;
    private readonly Label value;

    internal SettingSlider(string title, int minimum, int maximum, string unit, string help, ToolTip hints)
    {
        Size = new Size(175, 65);
        Margin = new Padding(0, 3, 10, 4);
        var label = new Label
        {
            Text = title, AutoSize = true, ForeColor = Color.FromArgb(197, 211, 227),
            Location = new Point(2, 4),
        };
        value = new Label
        {
            TextAlign = ContentAlignment.MiddleRight, ForeColor = Color.FromArgb(130, 230, 196),
            Bounds = new Rectangle(126, 3, 46, 22), Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };
        track = new TrackBar
        {
            AccessibleName = title, AccessibleDescription = help, Minimum = minimum, Maximum = maximum,
            TickStyle = TickStyle.None, SmallChange = 1, LargeChange = Math.Max(1, (maximum - minimum) / 10),
            AutoSize = false, Bounds = new Rectangle(0, 28, Width, 30),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };

        Controls.AddRange([label, value, track]);
        foreach (var target in new Control[] { this, label, value, track }) hints.SetToolTip(target, help);
        track.ValueChanged += (_, _) =>
        {
            value.Text = track.Value + unit;
            ValueChanged?.Invoke(this, EventArgs.Empty);
        };
        value.Text = track.Value + unit;
    }

    internal int Value { get => track.Value; set => track.Value = value; }
    internal event EventHandler? ValueChanged;
}

internal sealed class FanCurveView : Control
{
    private FanCurve curve = FanCurve.Default;
    private double? degrees;

    internal FanCurveView()
    {
        Size = new Size(550, 152);
        BackColor = Color.FromArgb(17, 25, 37);
        ForeColor = Color.FromArgb(174, 193, 214);
        AccessibleName = "Courbe de ventilation selon la température";
        DoubleBuffered = true;
        ResizeRedraw = true;
        Margin = new Padding(0, 9, 0, 8);
    }

    internal void UpdateCurve(FanCurve next, double? current)
    {
        if (curve == next && degrees == current) return;
        curve = next;
        degrees = current;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var plot = new RectangleF(54, 14, Width - 70, Height - 41);
        if (plot.Width <= 0 || plot.Height <= 0) return;
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var grid = new Pen(Color.FromArgb(45, 59, 76));
        using var line = new Pen(Color.FromArgb(130, 230, 196), 2.4f);
        using var fill = new SolidBrush(Color.FromArgb(35, 130, 230, 196));
        using var text = new SolidBrush(ForeColor);
        using var marker = new SolidBrush(line.Color);

        float X(double t) => plot.Left + (float)((Math.Clamp(t, 30, 100) - 30) / 70 * plot.Width);
        float Y(int percent) => plot.Bottom - percent / 100f * plot.Height;

        foreach (int tick in new[] { 0, 50, 100 })
        {
            float y = Y(tick);
            graphics.DrawLine(grid, plot.Left, y, plot.Right, y);
            graphics.DrawString($"{tick} %", Font, text, 4, y - Font.Height / 2f);
        }
        foreach (int tick in new[] { 30, 45, 60, 75, 90, 100 })
        {
            float x = X(tick);
            if (tick != 30 && tick != 100) graphics.DrawLine(grid, x, plot.Top, x, plot.Bottom);
            graphics.DrawString($"{tick}°", Font, text, Math.Min(x - 9, Width - 32), plot.Bottom + 3);
        }

        PointF[] points = Enumerable.Range(30, 71)
            .Select(t => new PointF(X(t), Y(curve.Target(t)))).ToArray();
        using var shaded = new GraphicsPath();
        shaded.AddLines(points);
        shaded.AddLine(points[^1], new PointF(plot.Right, plot.Bottom));
        shaded.AddLine(plot.Right, plot.Bottom, plot.Left, plot.Bottom);
        shaded.CloseFigure();
        graphics.FillPath(fill, shaded);
        graphics.DrawLines(line, points);
        if (degrees is double temperature)
        {
            float x = X(temperature);
            float y = Y(curve.Target(temperature));
            graphics.FillEllipse(marker, x - 4, y - 4, 8, 8);
        }
    }
}
