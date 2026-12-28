using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Linboard;

public enum BoardTool
{
    Pen,
    Eraser,
    Select
}

public sealed class BoardView : FrameworkElement
{
    private const int MouseId = -1;
    private const double MinScale = 0.2;
    private const double MaxScale = 5.0;
    private const int MaxHistory = 60;

    private static readonly double[] PenSizes = { 2, 4, 8 };
    private static readonly Brush SelectionBrush = ColorUtil.Brush(Color.FromRgb(0x2F, 0x7C, 0xF6));
    private static readonly Pen SelectionPen = CreateDashedPen(1.5, 4, 3);
    private static readonly Pen LassoPen = CreateDashedPen(2, 4, 3);

    private readonly AppSettings _settings;
    private readonly List<Page> _pages = new();
    private readonly List<HistoryEntry> _history = new();
    private readonly List<Stroke> _selected = new();
    private readonly Dictionary<int, Stroke> _drawings = new();
    private readonly Dictionary<int, TouchInfo> _touches = new();
    private readonly Dictionary<int, TouchDevice> _touchDevices = new();

    private int _historyIndex = -1;
    private int _pageIndex;
    private BoardTool _tool = BoardTool.Pen;
    private Color _penColor;
    private double _penSize;

    private List<Point>? _eraserLasso;
    private List<Point>? _selectLasso;
    private int? _lassoOwnerId;
    private int? _selectOwnerId;
    private SelectionMove? _moving;
    private bool _mouseDown;
    private bool _eraseChanged;
    private bool _pinching;
    private PinchState? _pinch;
    private int[]? _pinchIds;
    private double _viewScale = 1;
    private double _viewX;
    private double _viewY;

    private Brush? _backgroundBrush;
    private Color _backgroundBrushColor;

    public BoardView()
    {
        _settings = SettingsStore.Load();
        _settings.Normalize();
        _penColor = ColorUtil.FromHex(_settings.PenColor, Color.FromRgb(0x1E, 0x2A, 0x38));
        _penSize = NormalizePenSize(_settings.PenSize);
        _pages.Add(new Page(ColorUtil.FromHex(_settings.BackgroundColor, Colors.White)));
        _history.Add(CaptureSnapshot());
        _historyIndex = 0;
        ClipToBounds = true;
    }

    public event EventHandler? UiStateChanged;
    public event EventHandler<BoardPressedEventArgs>? BoardPressed;

    public BoardTool Tool => _tool;
    public bool IsMulti => _settings.Multi;
    public Color PenColor => _penColor;
    public double PenSize => _penSize;
    public double EraserSize => _settings.EraserSize;
    public bool IsLassoErase => _settings.LassoErase;
    public bool PalmErase => _settings.PalmErase;
    public double PalmThreshold => _settings.PalmThreshold;
    public Color BackgroundColor => CurrentPage.Background;
    public int PageIndex => _pageIndex;
    public int PageCount => _pages.Count;
    public int SelectedCount => _selected.Count;
    public bool CanUndo => _historyIndex > 0;
    public static IReadOnlyList<double> AvailablePenSizes => PenSizes;

    private Page CurrentPage => _pages[_pageIndex];

    private bool HasActiveInput =>
        _mouseDown || _touches.Count > 0 || _pinching || _drawings.Count > 0 ||
        _moving != null || _selectLasso != null || _eraserLasso != null;

    public void SetTool(BoardTool tool)
    {
        if (_tool == tool) return;
        _tool = tool;
        InvalidateVisual();
    }

    public void SetPenColor(Color color)
    {
        _penColor = color;
        _settings.PenColor = ColorUtil.ToHex(color);
        SaveSettings();
    }

    public void SetPenSize(double size)
    {
        _penSize = NormalizePenSize(size);
        _settings.PenSize = _penSize;
        SaveSettings();
    }

    public void SetEraserSize(double size)
    {
        _settings.EraserSize = Math.Clamp(size, 8, 140);
        SaveSettings();
    }

    public void SetLassoErase(bool enabled)
    {
        _settings.LassoErase = enabled;
        SaveSettings();
    }

    public void SetBackground(Color color)
    {
        if (CurrentPage.Background == color) return;
        CurrentPage.Background = color;
        _settings.BackgroundColor = ColorUtil.ToHex(color);
        SaveSettings();
        InvalidateVisual();
    }

    public void SetPalmErase(bool enabled)
    {
        _settings.PalmErase = enabled;
        SaveSettings();
    }

    public void SetPalmThreshold(double threshold)
    {
        _settings.PalmThreshold = Math.Max(4, threshold);
        SaveSettings();
    }

    public void SetMulti(bool enabled)
    {
        _settings.Multi = enabled;
        SaveSettings();
    }

    public void ToggleMulti()
    {
        SetMulti(!_settings.Multi);
    }

    public void Undo()
    {
        if (_historyIndex <= 0 || HasActiveInput) return;
        RestoreSnapshot(_history[_historyIndex - 1], _historyIndex - 1);
    }

    public void GoPage(int index)
    {
        if (HasActiveInput || index < 0 || index >= _pages.Count) return;
        _pageIndex = index;
        SetSelected(Array.Empty<Stroke>());
        InvalidateVisual();
        NotifyChanged();
    }

    public void AddPage()
    {
        if (HasActiveInput) return;
        var background = CurrentPage.Background;
        _pages.Add(new Page(background));
        _pageIndex = _pages.Count - 1;
        SetSelected(Array.Empty<Stroke>());
        PushHistory();
        InvalidateVisual();
    }

    public void ClearCurrentPage()
    {
        if (HasActiveInput) return;
        var changed = CurrentPage.Strokes.Count > 0;
        if (!changed) return;
        CurrentPage.Strokes.Clear();
        SetSelected(Array.Empty<Stroke>());
        PushHistory();
        InvalidateVisual();
    }

    public void ClearAllPages()
    {
        if (HasActiveInput) return;
        var background = CurrentPage.Background;
        _pages.Clear();
        _pages.Add(new Page(background));
        _pageIndex = 0;
        SetSelected(Array.Empty<Stroke>());
        PushHistory();
        InvalidateVisual();
    }

    public void DeleteSelected()
    {
        if (_selected.Count == 0 || HasActiveInput) return;
        var removed = CurrentPage.Strokes.RemoveAll(stroke => _selected.Contains(stroke));
        if (removed > 0)
        {
            SetSelected(Array.Empty<Stroke>());
            PushHistory();
            InvalidateVisual();
        }
    }

    public void ClearSelection()
    {
        if (_selected.Count == 0) return;
        SetSelected(Array.Empty<Stroke>());
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        dc.DrawRectangle(GetBackgroundBrush(), null, new Rect(0, 0, width, height));

        dc.PushTransform(new MatrixTransform(new Matrix(
            _viewScale, 0, 0, _viewScale, _viewX, _viewY)));

        foreach (var stroke in CurrentPage.Strokes)
        {
            stroke.Draw(dc);
        }
        foreach (var stroke in _drawings.Values)
        {
            stroke.Draw(dc);
        }

        dc.Pop();

        DrawLasso(dc, _eraserLasso, LassoPen);
        DrawLasso(dc, _selectLasso, LassoPen);

        if (_selected.Count > 0)
        {
            foreach (var stroke in _selected)
            {
                var bounds = stroke.GetBounds();
                if (bounds.IsEmpty) continue;
                var topLeft = BoardToScreen(new Point(bounds.Left, bounds.Top));
                var bottomRight = BoardToScreen(new Point(bounds.Right, bounds.Bottom));
                var padding = 6 + stroke.Thickness * _viewScale / 2;
                var rect = new Rect(
                    topLeft.X - padding,
                    topLeft.Y - padding,
                    Math.Max(0, bottomRight.X - topLeft.X) + padding * 2,
                    Math.Max(0, bottomRight.Y - topLeft.Y) + padding * 2);
                dc.DrawRectangle(null, SelectionPen, rect);
            }
        }
    }

    protected override void OnTouchDown(TouchEventArgs e)
    {
        base.OnTouchDown(e);
        var device = e.TouchDevice;
        var touchPoint = e.GetTouchPoint(this);
        var area = Math.Max(touchPoint.Bounds.Width, touchPoint.Bounds.Height);
        try
        {
            device.Capture(this);
        }
        catch
        {
            // 捕获失败时仍可依赖窗口内的触摸事件继续处理。
        }
        _touchDevices[device.Id] = device;
        PointerDown(device.Id, touchPoint.Position, area, true);
        e.Handled = true;
    }

    protected override void OnTouchMove(TouchEventArgs e)
    {
        base.OnTouchMove(e);
        var device = e.TouchDevice;
        if (!_touchDevices.TryGetValue(device.Id, out var active) || !ReferenceEquals(active, device))
        {
            return;
        }
        var touchPoint = e.GetTouchPoint(this);
        var area = Math.Max(touchPoint.Bounds.Width, touchPoint.Bounds.Height);
        PointerMove(device.Id, touchPoint.Position, area);
        e.Handled = true;
    }

    protected override void OnTouchUp(TouchEventArgs e)
    {
        base.OnTouchUp(e);
        var device = e.TouchDevice;
        if (!_touchDevices.TryGetValue(device.Id, out var active) || !ReferenceEquals(active, device))
        {
            return;
        }
        _touchDevices.Remove(device.Id);
        PointerUp(device.Id);
        try
        {
            device.Capture(null);
        }
        catch
        {
            // 忽略已失效触摸设备的释放异常。
        }
        e.Handled = true;
    }

    protected override void OnLostTouchCapture(TouchEventArgs e)
    {
        base.OnLostTouchCapture(e);
        var device = e.TouchDevice;
        if (!_touchDevices.TryGetValue(device.Id, out var active) || !ReferenceEquals(active, device))
        {
            return;
        }
        _touchDevices.Remove(device.Id);
        if (_touches.ContainsKey(device.Id))
        {
            PointerUp(device.Id);
        }
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton != MouseButton.Left || _mouseDown || _pinching) return;
        _mouseDown = true;
        CaptureMouse();
        PointerDown(MouseId, e.GetPosition(this), 0, false);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_mouseDown) return;
        PointerMove(MouseId, e.GetPosition(this), 0);
        e.Handled = true;
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_mouseDown || e.ChangedButton != MouseButton.Left) return;
        _mouseDown = false;
        PointerUp(MouseId);
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_mouseDown) return;
        _mouseDown = false;
        PointerUp(MouseId);
    }

    private void PointerDown(int id, Point screenPoint, double area, bool isTouch)
    {
        var pressed = new BoardPressedEventArgs();
        BoardPressed?.Invoke(this, pressed);
        if (pressed.Cancel)
        {
            if (isTouch)
            {
                _touches[id] = new TouchInfo
                {
                    Id = id,
                    Position = screenPoint,
                    Area = area,
                    Suppressed = true
                };
            }
            return;
        }

        TouchInfo? info = null;
        if (isTouch)
        {
            var isPalm = _tool == BoardTool.Pen && _settings.PalmErase &&
                         area >= _settings.PalmThreshold;
            info = new TouchInfo
            {
                Id = id,
                Position = screenPoint,
                Area = area,
                Palm = isPalm,
                Suppressed = _pinching
            };
            _touches[id] = info;

            if (_pinching)
            {
                return;
            }

            if (isPalm)
            {
                if (EraseNormal(ToBoard(screenPoint))) _eraseChanged = true;
                InvalidateVisual();
                return;
            }

            if (!_settings.Multi && !_mouseDown && CountActiveNonPalmTouches() >= 2)
            {
                StartPinch();
                return;
            }
        }
        else if (_pinching)
        {
            return;
        }

        var board = ToBoard(screenPoint);

        if (_tool == BoardTool.Pen)
        {
            // 同一个 id 若还有没结束的旧笔迹，直接丢掉。
            // 那不是同一笔，不能把新落笔的点追加到旧笔迹末尾，
            // 否则会从上一次抬笔的位置拉一条直线到这次落笔的位置。
            _drawings.Remove(id);
            var stroke = new Stroke(_penColor, _penSize);
            stroke.AddPoint(board);
            _drawings[id] = stroke;
        }
        else if (_tool == BoardTool.Eraser)
        {
            if (_settings.LassoErase)
            {
                if (_lassoOwnerId != null) return;
                _lassoOwnerId = id;
                _eraserLasso = new List<Point> { board };
            }
            else
            {
                if (EraseNormal(board)) _eraseChanged = true;
            }
        }
        else
        {
            if (_selectOwnerId != null) return;
            _selectOwnerId = id;
            var hit = HitStroke(board);
            if (hit != null)
            {
                if (!_selected.Contains(hit))
                {
                    SetSelected(new List<Stroke> { hit });
                }
                _moving = new SelectionMove(id, board, _selected);
            }
            else
            {
                SetSelected(Array.Empty<Stroke>());
                _selectLasso = new List<Point> { board };
            }
        }

        InvalidateVisual();
    }

    private void PointerMove(int id, Point screenPoint, double area)
    {
        var isTouch = _touches.TryGetValue(id, out var info);
        if (isTouch && info != null)
        {
            info.Position = screenPoint;
            info.Area = area;
        }

        if (_pinching)
        {
            UpdatePinch();
            return;
        }

        if (isTouch && (info == null || info.Suppressed)) return;

        if (isTouch && info != null && info.Palm)
        {
            if (EraseNormal(ToBoard(screenPoint))) _eraseChanged = true;
            InvalidateVisual();
            return;
        }

        var board = ToBoard(screenPoint);

        // 没有有效按下事件的鼠标（按下不在画板上，后来才滑上来）不能往已有草稿里加点。
        if (!isTouch && id == MouseId && !_mouseDown) return;

        if (_moving != null && _moving.OwnerId == id)
        {
            var dx = board.X - _moving.Start.X;
            var dy = board.Y - _moving.Start.Y;
            foreach (var item in _moving.Items)
            {
                var moved = new Point[item.Original.Length];
                for (var i = 0; i < item.Original.Length; i++)
                {
                    moved[i] = new Point(item.Original[i].X + dx, item.Original[i].Y + dy);
                }
                item.Stroke.SetPoints(moved);
            }
            InvalidateVisual();
            return;
        }

        if (_selectLasso != null && _selectOwnerId == id)
        {
            AddLassoPoint(_selectLasso, board);
            InvalidateVisual();
            return;
        }

        if (_eraserLasso != null && _lassoOwnerId == id)
        {
            AddLassoPoint(_eraserLasso, board);
            InvalidateVisual();
            return;
        }

        if (_drawings.TryGetValue(id, out var drawing))
        {
            var last = drawing.Points[^1];
            // 触摸屏偶尔会在抬笔时补一个无效坐标，或者回跳到最后落笔位置。
            // 这一跳会从笔迹末尾拉一条直线回到起点，看起来像首尾自动连起来。
            // 正常书写的相邻采样点距离很小，超过阈值的一跳直接丢掉。
            if (Distance(last, board) >= 1 && !IsJump(drawing, board))
            {
                drawing.AddPoint(board);
                InvalidateVisual();
            }
            return;
        }

        if (_tool == BoardTool.Eraser && !_settings.LassoErase)
        {
            if (EraseNormal(board)) _eraseChanged = true;
            InvalidateVisual();
        }
    }

    private void PointerUp(int id)
    {
        var isTouch = _touches.Remove(id, out var info);

        if (_pinching)
        {
            if (_pinchIds == null || _pinchIds.Any(pinchId => !_touches.ContainsKey(pinchId)))
            {
                EndPinch();
            }
            return;
        }

        if (_moving != null && _moving.OwnerId == id)
        {
            var moving = _moving;
            _moving = null;
            _selectOwnerId = null;
            var changed = false;
            foreach (var item in moving.Items)
            {
                if (item.Stroke.Points.Count == 0) continue;
                if (Distance(item.Stroke.Points[0], item.Original[0]) > 0.5)
                {
                    changed = true;
                    break;
                }
            }
            if (changed) PushHistory();
            InvalidateVisual();
            return;
        }

        if (_selectLasso != null && _selectOwnerId == id)
        {
            var polygon = _selectLasso;
            _selectLasso = null;
            _selectOwnerId = null;
            SelectByPolygon(polygon);
            InvalidateVisual();
            return;
        }

        if (_eraserLasso != null && _lassoOwnerId == id)
        {
            var polygon = _eraserLasso;
            _eraserLasso = null;
            _lassoOwnerId = null;
            var changed = EraseLasso(polygon);
            if (changed) PushHistory();
            InvalidateVisual();
            return;
        }

        if (_drawings.Remove(id, out var drawing))
        {
            if (drawing.Points.Count > 0)
            {
                CurrentPage.Strokes.Add(drawing);
                PushHistory();
            }
            InvalidateVisual();
            return;
        }

        if (isTouch && info != null && info.Suppressed)
        {
            return;
        }

        if (_eraseChanged)
        {
            _eraseChanged = false;
            PushHistory();
            InvalidateVisual();
        }
    }

    private void StartPinch()
    {
        var points = NonPalmTouches().Where(touch => !touch.Suppressed).Take(2).ToArray();
        if (points.Length < 2) return;

        if (_moving != null)
        {
            foreach (var item in _moving.Items)
            {
                item.Stroke.SetPoints(item.Original);
            }
            _moving = null;
        }
        _selectOwnerId = null;
        _selectLasso = null;
        _eraserLasso = null;
        _lassoOwnerId = null;
        _drawings.Clear();

        if (_eraseChanged)
        {
            _eraseChanged = false;
            PushHistory();
        }

        _pinchIds = new[] { points[0].Id, points[1].Id };
        foreach (var touch in _touches.Values)
        {
            touch.Suppressed = !_pinchIds.Contains(touch.Id);
        }

        var a = points[0].Position;
        var b = points[1].Position;
        _pinch = new PinchState
        {
            Mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2),
            Distance = Math.Max(1, Distance(a, b)),
            Scale = _viewScale,
            X = _viewX,
            Y = _viewY
        };
        _pinching = true;
        InvalidateVisual();
    }

    private void UpdatePinch()
    {
        if (_pinch == null) return;
        if (_pinchIds == null ||
            !_touches.TryGetValue(_pinchIds[0], out var first) ||
            !_touches.TryGetValue(_pinchIds[1], out var second))
        {
            return;
        }

        var a = first.Position;
        var b = second.Position;
        var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        var distance = Math.Max(1, Distance(a, b));
        var ratio = Math.Clamp(distance / _pinch.Distance, 0.2, 5.0);
        var newScale = Math.Clamp(_pinch.Scale * ratio, MinScale, MaxScale);
        var scaleRatio = newScale / _pinch.Scale;
        _viewScale = newScale;
        _viewX = mid.X - (_pinch.Mid.X - _pinch.X) * scaleRatio;
        _viewY = mid.Y - (_pinch.Mid.Y - _pinch.Y) * scaleRatio;
        InvalidateVisual();
    }

    private void EndPinch()
    {
        _pinching = false;
        _pinch = null;
        _pinchIds = null;
        foreach (var touch in _touches.Values)
        {
            touch.Suppressed = true;
        }
        InvalidateVisual();
    }

    private IEnumerable<TouchInfo> NonPalmTouches()
    {
        foreach (var touch in _touches.Values)
        {
            if (!touch.Palm) yield return touch;
        }
    }

    private int CountActiveNonPalmTouches()
    {
        var count = 0;
        foreach (var touch in _touches.Values)
        {
            if (!touch.Palm && !touch.Suppressed) count++;
        }
        return count;
    }

    private bool EraseNormal(Point point)
    {
        var radius = _settings.EraserSize / 2;
        var changed = false;
        var strokes = CurrentPage.Strokes;
        for (var i = strokes.Count - 1; i >= 0; i--)
        {
            var stroke = strokes[i];
            var hit = false;
            foreach (var p in stroke.Points)
            {
                if (Distance(p, point) <= radius + stroke.Thickness / 2)
                {
                    hit = true;
                    break;
                }
            }
            if (!hit) continue;
            strokes.RemoveAt(i);
            _selected.Remove(stroke);
            changed = true;
        }
        return changed;
    }

    private bool EraseLasso(IReadOnlyList<Point> polygon)
    {
        if (polygon.Count < 3) return false;
        var changed = false;
        var strokes = CurrentPage.Strokes;
        for (var i = strokes.Count - 1; i >= 0; i--)
        {
            var stroke = strokes[i];
            var hit = false;
            foreach (var p in stroke.Points)
            {
                if (PointInPolygon(p, polygon))
                {
                    hit = true;
                    break;
                }
            }
            if (!hit) continue;
            strokes.RemoveAt(i);
            _selected.Remove(stroke);
            changed = true;
        }
        return changed;
    }

    private Stroke? HitStroke(Point point)
    {
        var strokes = CurrentPage.Strokes;
        var extra = 8 / Math.Max(0.01, _viewScale);
        for (var i = strokes.Count - 1; i >= 0; i--)
        {
            var stroke = strokes[i];
            foreach (var p in stroke.Points)
            {
                if (Distance(p, point) <= stroke.Thickness / 2 + extra)
                {
                    return stroke;
                }
            }
        }
        return null;
    }

    private void SelectByPolygon(IReadOnlyList<Point> polygon)
    {
        if (polygon.Count < 3)
        {
            SetSelected(Array.Empty<Stroke>());
            return;
        }

        var chosen = new List<Stroke>();
        foreach (var stroke in CurrentPage.Strokes)
        {
            var center = stroke.Center();
            if (PointInPolygon(center, polygon))
            {
                chosen.Add(stroke);
            }
        }
        SetSelected(chosen);
    }

    private void SetSelected(IReadOnlyList<Stroke> strokes)
    {
        _selected.Clear();
        if (strokes.Count > 0)
        {
            _selected.AddRange(strokes);
        }
        NotifyChanged();
    }

    private static void AddLassoPoint(List<Point> points, Point point)
    {
        var last = points[^1];
        if (Distance(last, point) >= 2)
        {
            points.Add(point);
        }
    }

    private static bool PointInPolygon(Point point, IReadOnlyList<Point> polygon)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var pi = polygon[i];
            var pj = polygon[j];
            if (((pi.Y > point.Y) != (pj.Y > point.Y)) &&
                (point.X < (pj.X - pi.X) * (point.Y - pi.Y) / (pj.Y - pi.Y) + pi.X))
            {
                inside = !inside;
            }
        }
        return inside;
    }

    private void DrawLasso(DrawingContext dc, IReadOnlyList<Point>? points, Pen pen)
    {
        if (points == null || points.Count < 2) return;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(BoardToScreen(points[0]), false, true);
            for (var i = 1; i < points.Count; i++)
            {
                ctx.LineTo(BoardToScreen(points[i]), true, true);
            }
        }
        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    private Brush GetBackgroundBrush()
    {
        var color = CurrentPage.Background;
        if (_backgroundBrush != null && _backgroundBrushColor == color)
        {
            return _backgroundBrush;
        }
        _backgroundBrushColor = color;
        _backgroundBrush = ColorUtil.Brush(color);
        return _backgroundBrush;
    }

    private Point ToBoard(Point screenPoint)
    {
        return new Point(
            (screenPoint.X - _viewX) / _viewScale,
            (screenPoint.Y - _viewY) / _viewScale);
    }

    private Point BoardToScreen(Point boardPoint)
    {
        return new Point(
            boardPoint.X * _viewScale + _viewX,
            boardPoint.Y * _viewScale + _viewY);
    }

    private void PushHistory()
    {
        if (_history.Count > _historyIndex + 1)
        {
            _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
        }
        _history.Add(CaptureSnapshot());
        _historyIndex = _history.Count - 1;
        if (_history.Count > MaxHistory)
        {
            _history.RemoveAt(0);
            _historyIndex--;
        }
        NotifyChanged();
    }

    private HistoryEntry CaptureSnapshot()
    {
        var entry = new HistoryEntry { PageIndex = _pageIndex };
        foreach (var page in _pages)
        {
            var pageCopy = new PageSnapshot { Background = page.Background };
            foreach (var stroke in page.Strokes)
            {
                pageCopy.Strokes.Add(stroke.Clone());
            }
            entry.Pages.Add(pageCopy);
        }
        return entry;
    }

    private void RestoreSnapshot(HistoryEntry snapshot, int index)
    {
        _pages.Clear();
        foreach (var page in snapshot.Pages)
        {
            var restored = new Page(page.Background);
            foreach (var stroke in page.Strokes)
            {
                restored.Strokes.Add(stroke.Clone());
            }
            _pages.Add(restored);
        }
        _pageIndex = Math.Clamp(snapshot.PageIndex, 0, _pages.Count - 1);
        _historyIndex = index;
        _selected.Clear();
        _drawings.Clear();
        _touchDevices.Clear();
        _eraserLasso = null;
        _selectLasso = null;
        _moving = null;
        _lassoOwnerId = null;
        _selectOwnerId = null;
        _eraseChanged = false;
        InvalidateVisual();
        NotifyChanged();
    }

    private void SaveSettings()
    {
        SettingsStore.Save(_settings);
    }

    private void NotifyChanged()
    {
        UiStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private static double NormalizePenSize(double size)
    {
        foreach (var candidate in PenSizes)
        {
            if (Math.Abs(size - candidate) < 0.01) return candidate;
        }
        return 4;
    }

    private static double Distance(Point a, Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static bool IsJump(Stroke drawing, Point point)
    {
        var last = drawing.Points[^1];
        var gap = Distance(last, point);
        if (gap <= 80) return false;

        // 用相邻点平均步长判断：一步远大于平时步长的，视为异常跳变。
        if (drawing.Points.Count < 4) return gap > 200;
        var total = 0.0;
        var count = Math.Min(drawing.Points.Count - 1, 24);
        for (var i = drawing.Points.Count - 1; i > drawing.Points.Count - 1 - count; i--)
        {
            total += Distance(drawing.Points[i], drawing.Points[i - 1]);
        }
        var average = total / count;
        return gap > Math.Max(200, average * 30);
    }

    private static Pen CreateDashedPen(double thickness, double dash, double gap)
    {
        var pen = new Pen(SelectionBrush, thickness)
        {
            DashStyle = new DashStyle(new[] { dash, gap }, 0),
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            DashCap = PenLineCap.Round
        };
        pen.Freeze();
        return pen;
    }

    private sealed class TouchInfo
    {
        public int Id;
        public Point Position;
        public double Area;
        public bool Palm;
        public bool Suppressed;
    }

    private sealed class PinchState
    {
        public Point Mid;
        public double Distance;
        public double Scale;
        public double X;
        public double Y;
    }

    private sealed class SelectionMove
    {
        public SelectionMove(int ownerId, Point start, IEnumerable<Stroke> strokes)
        {
            OwnerId = ownerId;
            Start = start;
            foreach (var stroke in strokes)
            {
                Items.Add(new SelectionItem(stroke));
            }
        }

        public int OwnerId { get; }
        public Point Start { get; }
        public List<SelectionItem> Items { get; } = new();
    }

    private sealed class SelectionItem
    {
        public SelectionItem(Stroke stroke)
        {
            Stroke = stroke;
            Original = stroke.Points.ToArray();
        }

        public Stroke Stroke { get; }
        public Point[] Original { get; }
    }

    private sealed class HistoryEntry
    {
        public int PageIndex;
        public List<PageSnapshot> Pages { get; } = new();
    }

    private sealed class PageSnapshot
    {
        public Color Background;
        public List<Stroke> Strokes { get; } = new();
    }
}

public sealed class BoardPressedEventArgs : EventArgs
{
    public bool Cancel { get; set; }
}
