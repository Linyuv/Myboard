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
        var count = EffectivePointCount();
        if (count == 0) return;

        if (count == 1)
        {
            dc.DrawEllipse(GetBrush(), null, Points[0], Thickness / 2, Thickness / 2);
            return;
        }

        dc.DrawGeometry(null, GetPen(), GetGeometry(count));
    }

    /// <summary>
    /// 收笔时去掉末尾“从远处一步跳回落笔点”的异常点。
    /// 真实书写的回环会逐点靠近落点，不会一步跳回。
    /// </summary>
    public void TrimClosingTail()
    {
        while (Points.Count >= 3)
        {
            var start = Points[0];
            var last = Points[^1];
            var prev = Points[^2];
            if (Distance(last, start) > 4) break;
            if (Distance(prev, start) <= 10) break;
            Points.RemoveAt(Points.Count - 1);
            _geometry = null;
        }
    }

    /// <summary>
    /// 渲染时再兜底一次，确保任何情况下都不会画出“抬点连回落点”的线段。
    /// </summary>
    private int EffectivePointCount()
    {
        var count = Points.Count;
        while (count >= 3)
        {
            var start = Points[0];
            var last = Points[count - 1];
            var prev = Points[count - 2];
            if (Distance(last, start) > 4) break;
            if (Distance(prev, start) <= 10) break;
            count--;
        }
        return count;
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

    private Geometry GetGeometry(int count)
    {
        if (_geometry != null) return _geometry;

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            // 显式 isClosed:false：开口折线，首尾永不自动闭合。
            ctx.BeginFigure(Points[0], isFilled: false, isClosed: false);
            for (var i = 1; i < count; i++)
            {
                ctx.LineTo(Points[i], isStroked: true, isSmoothJoin: false);
            }
        }

        geometry.Freeze();
        _geometry = geometry;
        return geometry;
    }

    private static double Distance(Point a, Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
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
