using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Linboard;

public partial class SplashWindow : Window
{
    private readonly List<Ellipse> _dots = new();
    private readonly DispatcherTimer _timer;
    private int _step;

    public SplashWindow()
    {
        InitializeComponent();
        BuildSpinner();

        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(90)
        };
        _timer.Tick += (_, _) => Tick();

        Loaded += (_, _) => _timer.Start();
        Closed += (_, _) => _timer.Stop();
    }

    private void BuildSpinner()
    {
        var fill = ColorUtil.Brush(Color.FromRgb(0x26, 0xC1, 0x60));
        const double radius = 9.5;
        for (var i = 0; i < 8; i++)
        {
            var angle = i * Math.PI / 4;
            var dot = new Ellipse
            {
                Width = 4.5,
                Height = 4.5,
                Fill = fill,
                Opacity = 0.2
            };
            Canvas.SetLeft(dot, 13 + Math.Cos(angle) * radius - 2.25);
            Canvas.SetTop(dot, 13 + Math.Sin(angle) * radius - 2.25);
            _dots.Add(dot);
            SpinnerCanvas.Children.Add(dot);
        }
        Tick();
    }

    private void Tick()
    {
        _step = (_step + 1) % 8;
        for (var i = 0; i < _dots.Count; i++)
        {
            var diff = (i - _step + 8) % 8;
            _dots[i].Opacity = 0.16 + 0.84 * (1.0 - diff / 8.0);
        }
    }
}
