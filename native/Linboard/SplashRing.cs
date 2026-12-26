using System.Windows;
using System.Windows.Media;

namespace Linboard;

/// <summary>
/// WinUI ProgressRing 不定态的 WPF 绘制版本。
/// 一个 2 秒周期：前 1 秒弧从 0 长到半圈，后 1 秒从起点收回；
/// 同时以 450°/秒 匀速旋转（2 秒共 900°）。
/// 尺寸比例取自 WinUI 源码：80×80 画布、半径 35、描边 7.5。
/// </summary>
public sealed class SplashRing : FrameworkElement
{
    private const double Period = 2.0;
    private const double Spin = 450.0;

    private readonly Pen _pen;
    private TimeSpan _origin;
    private bool _hasOrigin;
    private bool _hooked;
    private double _seconds;

    public SplashRing()
    {
        IsHitTestVisible = false;
        var brush = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
        brush.Freeze();
        _pen = new Pen(brush, 1)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        Loaded += (_, _) => Hook();
        Unloaded += (_, _) => Unhook();
    }

    private void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        CompositionTarget.Rendering += OnFrame;
    }

    private void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        if (e is not RenderingEventArgs args) return;
        if (!_hasOrigin)
        {
            _origin = args.RenderingTime;
            _hasOrigin = true;
        }
        _seconds = (args.RenderingTime - _origin).TotalSeconds;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;

        var radius = size * 35.0 / 80.0;
        var thickness = size * 7.5 / 80.0;
        var center = new Point(ActualWidth / 2.0, ActualHeight / 2.0);

        // 用渲染时间直接换算，不依赖定时器间隔，帧率变化时速度不变。
        var phase = (_seconds % Period) / Period;
        var rotation = (_seconds * Spin) % 360.0;

        double trimStart;
        double trimEnd;
        if (phase < 0.5)
        {
            trimStart = 0;
            trimEnd = phase;
        }
        else
        {
            trimStart = phase - 0.5;
            trimEnd = 0.5;
        }

        var sweep = (trimEnd - trimStart) * 360.0;
        if (sweep < 0.05) return;

        var start = rotation + trimStart * 360.0;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(PointAt(center, radius, start), false, false);
            ctx.ArcTo(
                PointAt(center, radius, start + sweep),
                new Size(radius, radius),
                0,
                sweep > 180.0,
                SweepDirection.Clockwise,
                true,
                false);
        }
        geometry.Freeze();

        _pen.Thickness = thickness;
        drawingContext.DrawGeometry(null, _pen, geometry);
    }

    private static Point PointAt(Point center, double radius, double degrees)
    {
        var rad = degrees * Math.PI / 180.0;
        return new Point(center.X + radius * Math.Cos(rad), center.Y + radius * Math.Sin(rad));
    }
}
