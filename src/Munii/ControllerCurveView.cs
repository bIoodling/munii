using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Munii;

internal sealed class ControllerCurveView : FrameworkElement
{
    private readonly StickProfile profile;
    private readonly Brush ink, line;
    private int selected = -1;
    private double position;
    public event Action? Edited;

    public ControllerCurveView(StickProfile profile, Brush ink, Brush line)
    {
        this.profile = profile;
        this.ink = ink;
        this.line = line;
        Height = 150;
        Focusable = true;
        System.Windows.Automation.AutomationProperties.SetName(this, "Response curve editor");
    }

    private Rect Plot => new(10, 10, Math.Max(1, ActualWidth - 20), Math.Max(1, ActualHeight - 20));
    private Point Pixel(double x, double y) => new(Plot.Left + x * Plot.Width, Plot.Bottom - y * Plot.Height);

    public void Live(double value)
    {
        double next = Math.Clamp((value - profile.Inner) / (profile.Outer - profile.Inner), 0, 1);
        if (Math.Abs(next - position) < .001) return;
        position = next;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        context.DrawRectangle(new SolidColorBrush(Color.FromArgb(20, 128, 128, 128)), new Pen(line, 1), Plot);
        for (int i = 1; i < 4; i++)
        {
            double m = i / 4d;
            context.DrawLine(new Pen(line, .5), Pixel(m, 0), Pixel(m, 1));
            context.DrawLine(new Pen(line, .5), Pixel(0, m), Pixel(1, m));
        }
        for (int i = 1; i < profile.Points.Length; i++)
        {
            var a = profile.Points[i - 1]; var b = profile.Points[i];
            context.DrawLine(new Pen(ink, 2), Pixel(a.X, a.Y), Pixel(b.X, b.Y));
        }
        for (int i = 0; i < profile.Points.Length; i++)
        {
            var p = profile.Points[i];
            context.DrawEllipse(i == selected ? Brushes.Orange : ink, null, Pixel(p.X, p.Y), 4, 4);
        }
        context.DrawEllipse(Brushes.DodgerBlue, null, Pixel(position, profile.Evaluate(position)), 5, 5);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        Point where = e.GetPosition(this);
        selected = -1;
        for (int i = 1; i < profile.Points.Length - 1; i++)
        {
            var p = profile.Points[i];
            if ((Pixel(p.X, p.Y) - where).Length <= 14) { selected = i; break; }
        }
        if (selected > 0) CaptureMouse();
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseCaptured || selected < 1) return;
        Point p = e.GetPosition(this);
        MovePoint((p.X - Plot.Left) / Plot.Width, (Plot.Bottom - p.Y) / Plot.Height);
    }

    private void MovePoint(double x, double y)
    {
        var before = profile.Points[selected - 1];
        var after = profile.Points[selected + 1];
        profile.Points[selected] = new CurvePoint(
            Math.Clamp(x, before.X + .005, after.X - .005),
            Math.Clamp(y, before.Y, after.Y));
        InvalidateVisual();
        Edited?.Invoke();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured) ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Tab) return;
        if (e.Key is Key.D1 or Key.D2 or Key.D3)
        {
            selected = (int)e.Key - (int)Key.D1 + 1;
            InvalidateVisual();
        }
        else if (selected > 0)
        {
            var point = profile.Points[selected];
            double x = point.X, y = point.Y;
            switch (e.Key)
            {
                case Key.Left: x -= .02; break;
                case Key.Right: x += .02; break;
                case Key.Down: y -= .02; break;
                case Key.Up: y += .02; break;
                default: return;
            }
            MovePoint(x, y);
        }
        else return;
        e.Handled = true;
    }
}
