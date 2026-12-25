using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Linboard;

public sealed class Page
{
    public Page(Color background)
    {
        Background = background;
    }

    public Color Background { get; set; }
    public List<Stroke> Strokes { get; } = new();
}

public sealed class Stroke
{
    private Geometry? _geometry;
    private Pen? _pen;
    private Brush? _brush;

    public Stroke(Color color, double thickness)
    {
        Color = color;
        Thickness = thickness;
    }

    public Color Color { get; }
    public double Thickness { get; }
    public List<Point> Points { get; } = new();

    public void AddPoint(Point point)
    {
        Points.Add(point);
        _geometry = null;
    }

    public void SetPoints(IReadOnlyList<Point> points)
    {
        Points.Clear();
        Points.AddRange(points);
        _geometry = null;
    }

    public void Draw(DrawingContext dc)
    {
        if (Points.Count == 0) return;

        if (Points.Count == 1)
        {
            dc.DrawEllipse(GetBrush(), null, Points[0], Thickness / 2, Thickness / 2);
            return;
        }

        dc.DrawGeometry(null, GetPen(), GetGeometry());
    }

    public Rect GetBounds()
    {
        if (Points.Count == 0) return Rect.Empty;

        var minX = double.MaxValue;
        var minY = double.MaxValue;
        var maxX = double.MinValue;
        var maxY = double.MinValue;
        foreach (var p in Points)
        {
            if (p.X < minX) minX = p.X;
            if (p.Y < minY) minY = p.Y;
            if (p.X > maxX) maxX = p.X;
            if (p.Y > maxY) maxY = p.Y;
        }

        return new Rect(minX, minY, Math.Max(0, maxX - minX), Math.Max(0, maxY - minY));
    }

    public Point Center()
    {
        if (Points.Count == 0) return new Point();

        double x = 0, y = 0;
        foreach (var p in Points)
        {
            x += p.X;
            y += p.Y;
        }
        return new Point(x / Points.Count, y / Points.Count);
    }

    public Stroke Clone()
    {
        var copy = new Stroke(Color, Thickness);
        copy.Points.AddRange(Points);
        return copy;
    }

    private Brush GetBrush()
    {
        if (_brush != null) return _brush;
        var brush = new SolidColorBrush(Color);
        brush.Freeze();
        _brush = brush;
        return brush;
    }

    private Pen GetPen()
    {
        if (_pen != null) return _pen;
        var pen = new Pen(GetBrush(), Thickness)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        pen.Freeze();
        _pen = pen;
        return pen;
    }

    private Geometry GetGeometry()
    {
        if (_geometry != null) return _geometry;

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(Points[0], false, false);
            if (Points.Count == 2)
            {
                ctx.LineTo(Points[1], true, true);
            }
            else
            {
                for (var i = 1; i < Points.Count - 1; i++)
                {
                    var current = Points[i];
                    var next = Points[i + 1];
                    var mid = new Point((current.X + next.X) / 2, (current.Y + next.Y) / 2);
                    ctx.QuadraticBezierTo(current, mid, true, true);
                }
                ctx.LineTo(Points[^1], true, true);
            }
        }

        geometry.Freeze();
        _geometry = geometry;
        return geometry;
    }
}

public static class ColorUtil
{
    public static Color FromHex(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        try
        {
            if (ColorConverter.ConvertFromString(hex) is Color color)
            {
                if (color.A != 255) color.A = 255;
                return color;
            }
        }
        catch
        {
            // 使用调用方提供的默认色。
        }
        return fallback;
    }

    public static string ToHex(Color color)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"#{color.R:X2}{color.G:X2}{color.B:X2}");
    }

    public static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
