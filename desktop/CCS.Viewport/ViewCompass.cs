using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace CCS.Viewport;

public sealed class ViewCompass : FrameworkElement
{
    private static readonly string[] Names = ["N", "E", "S", "W"];
    private static readonly Brush RingFill = new SolidColorBrush(Color.FromRgb(38, 50, 61));
    private static readonly Pen RingStroke = new(new SolidColorBrush(Color.FromRgb(110, 143, 163)), 1);
    private static readonly Typeface Font = new("Segoe UI");
    private double Radius => Math.Max(14, Math.Min(ActualWidth, ActualHeight) / 2 - 11);
    private double azimuth = -Math.PI / 2;
    private Point? press;
    private double previousAngle;
    private bool dragging;

    public event EventHandler<double>? HeadingRequested;
    public event EventHandler<double>? HeadingDragged;

    public void SetHeading(double heading)
    {
        azimuth = heading;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        var outer = new EllipseGeometry(Center, Radius + 8, Radius + 8);
        var inner = new EllipseGeometry(Center, Radius - 9, Radius - 9);
        var ring = new CombinedGeometry(GeometryCombineMode.Exclude, outer, inner);
        drawing.DrawGeometry(RingFill, RingStroke, ring);
        for (int i = 0; i < Names.Length; i++)
        {
            var location = LabelPosition(i);
            var text = new FormattedText(Names[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Font, 10, i == 0 ? Brushes.Orange : Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawing.DrawText(text, new Point(location.X - text.Width / 2, location.Y - text.Height / 2));
        }
    }

    protected override HitTestResult HitTestCore(PointHitTestParameters parameters)
    {
        double distance = (parameters.HitPoint - Center).Length;
        return distance >= Radius - 10 && distance <= Radius + 9
            ? new PointHitTestResult(this, parameters.HitPoint) : null!;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var point = e.GetPosition(this);
        if ((point - Center).LengthSquared < 36 || !CaptureMouse()) return;
        press = point;
        previousAngle = Angle(point);
        dragging = false;
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (press is not { } start) return;
        var point = e.GetPosition(this);
        if (!dragging && (point - start).Length < 4) return;
        dragging = true;
        if ((point - Center).LengthSquared < 36) return;
        double angle = Angle(point);
        var delta = Math.IEEERemainder(angle - previousAngle, 2 * Math.PI);
        previousAngle = angle;
        HeadingDragged?.Invoke(this, delta);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (press == null) return;
        bool wasDragging = dragging;
        var point = e.GetPosition(this);
        ReleaseMouseCapture();
        if (!wasDragging)
        {
            int closest = Enumerable.Range(0, Names.Length).MinBy(i => (LabelPosition(i) - point).LengthSquared);
            if ((LabelPosition(closest) - point).Length <= 13)
                HeadingRequested?.Invoke(this, (closest - 1) * Math.PI / 2);
        }
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        press = null;
        dragging = false;
    }

    private Point Center => new(ActualWidth / 2, ActualHeight / 2);

    private Point LabelPosition(int direction)
    {
        var angle = (direction - 2) * Math.PI / 2 - azimuth;
        return Center + new Vector(Math.Cos(angle), Math.Sin(angle)) * Radius;
    }

    private double Angle(Point point) => Math.Atan2(point.Y - Center.Y, point.X - Center.X);
}
