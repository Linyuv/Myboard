using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Linboard;

public partial class MainWindow : Window
{
    private static readonly Color[] PenColors =
    {
        Color.FromRgb(0xE2, 0x48, 0x3D),
        Color.FromRgb(0x1E, 0x2A, 0x38),
        Color.FromRgb(0xF5, 0xA6, 0x23),
        Color.FromRgb(0xF5, 0xEE, 0x1E),
        Color.FromRgb(0x2F, 0x7C, 0xF6),
        Color.FromRgb(0x8E, 0x5C, 0xF6),
        Color.FromRgb(0x37, 0xC0, 0x71),
        Color.FromRgb(0xF5, 0x9E, 0x0B),
        Color.FromRgb(0x6B, 0x72, 0x80),
        Color.FromRgb(0xFF, 0xFF, 0xFF)
    };

    private static readonly Color[] BackgroundColors =
    {
        Color.FromRgb(0xFF, 0xFF, 0xFF),
        Color.FromRgb(0xF5, 0xF1, 0xE6),
        Color.FromRgb(0xE8, 0xF1, 0xFF),
        Color.FromRgb(0xEA, 0xF7, 0xEE),
        Color.FromRgb(0xFF, 0xF6, 0xE1),
        Color.FromRgb(0x1D, 0x3B, 0x2A),
        Color.FromRgb(0x11, 0x11, 0x11)
    };

    private readonly BoardView _board;
    private readonly TopmostGuard _topmost;
    private bool _uiReady;
    private bool _syncing;
    private bool _syncingClear;
    private bool _updatingColor;
    private Action<Color>? _colorPicked;
    private Action? _confirmAction;
    private bool _syncQueued;
    private bool _penPaletteReady;
    private bool _bgPaletteReady;
    private double _calibArea;
    private static readonly Brush SwatchBorderBrush =
        ColorUtil.Brush(Color.FromArgb(0x22, 0x00, 0x00, 0x00));

    public MainWindow()
    {
        InitializeComponent();
        _topmost = new TopmostGuard(this);
        _board = Board;
        _board.UiStateChanged += (_, _) => QueueSyncChrome();
        _board.BoardPressed += Board_BoardPressed;

        UpdateAboutVersion();
        _uiReady = true;
        SyncChrome();
    }

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Maximized;
        }
        Show();
        _topmost.Raise();
        Activate();
    }

    private bool AnyPopupOpen =>
        PenPopup.Visibility == Visibility.Visible ||
        EraserPopup.Visibility == Visibility.Visible ||
        BgPopup.Visibility == Visibility.Visible ||
        SelectPopup.Visibility == Visibility.Visible ||
        ClearPopup.Visibility == Visibility.Visible ||
        MenuPopup.Visibility == Visibility.Visible;

    private bool AnyModalOverlayOpen =>
        CalibOverlay.Visibility == Visibility.Visible ||
        AboutOverlay.Visibility == Visibility.Visible ||
        ColorOverlay.Visibility == Visibility.Visible ||
        ConfirmOverlay.Visibility == Visibility.Visible;

    private void SyncChrome()
    {
        if (_syncing) return;
        _syncing = true;
        try
        {
            PenBtn.Active = _board.Tool == BoardTool.Pen;
            EraserBtn.Active = _board.Tool == BoardTool.Eraser;
            SelectBtn.Active = _board.Tool == BoardTool.Select;
            BgBtn.Active = BgPopup.Visibility == Visibility.Visible;
            ClearBtn.Active = ClearPopup.Visibility == Visibility.Visible;
            MenuBtn.Active = MenuPopup.Visibility == Visibility.Visible;

            UndoBtn.IsEnabled = _board.CanUndo;
            PrevPageBtn.IsEnabled = _board.PageIndex > 0;
            NextPageBtn.IsEnabled = _board.PageIndex < _board.PageCount - 1;
            PageText.Text = $"{_board.PageIndex + 1} / {_board.PageCount}";

            ModeBtn.Label = _board.IsMulti ? "多点" : "单点";
            ModeBtn.Active = _board.IsMulti;

            PenSize2.IsChecked = Math.Abs(_board.PenSize - 2) < 0.01;
            PenSize4.IsChecked = Math.Abs(_board.PenSize - 4) < 0.01;
            PenSize8.IsChecked = Math.Abs(_board.PenSize - 8) < 0.01;

            EraserSizeSlider.Value = _board.EraserSize;
            EraserSizeText.Text = Math.Round(_board.EraserSize).ToString(CultureInfo.InvariantCulture);
            EraserLassoBtn.Tag = _board.IsLassoErase ? "active" : null;
            EraserNormalBtn.Tag = _board.IsLassoErase ? null : "active";
            PalmToggle.IsChecked = _board.PalmErase;
            PalmToggle.Content = _board.PalmErase ? "开" : "关";

            MenuModeToggle.IsChecked = _board.IsMulti;
            MenuModeToggle.Content = _board.IsMulti ? "多点" : "单点";

            DeleteSelectedBtn.IsEnabled = _board.SelectedCount > 0;
            ClearSelectionBtn.IsEnabled = _board.SelectedCount > 0;

            PenCustomSwatch.Background = ColorUtil.Brush(_board.PenColor);
            BgCustomSwatch.Background = ColorUtil.Brush(_board.BackgroundColor);
            if (_penPaletteReady) UpdatePaletteSelection(PenPalette, _board.PenColor);
            if (_bgPaletteReady) UpdatePaletteSelection(BgPalette, _board.BackgroundColor);
        }
        finally
        {
            _syncing = false;
        }
    }

    private void QueueSyncChrome()
    {
        if (_syncQueued || Dispatcher.HasShutdownStarted) return;
        _syncQueued = true;
        Dispatcher.BeginInvoke(
            DispatcherPriority.Render,
            new Action(() =>
            {
                _syncQueued = false;
                if (IsLoaded) SyncChrome();
            }));
    }

    private void BuildPalette(WrapPanel panel, IReadOnlyList<Color> colors, Action<Color> onPicked)
    {
        panel.Children.Clear();
        foreach (var color in colors)
        {
            var button = new Button
            {
                Style = (Style)FindResource("SwatchButtonStyle"),
                Background = ColorUtil.Brush(color),
                BorderBrush = SwatchBorderBrush,
                BorderThickness = new Thickness(1),
                Tag = color
            };
            button.Click += (_, _) => onPicked(color);
            panel.Children.Add(button);
        }
    }

    private void UpdatePaletteSelection(WrapPanel panel, Color selected)
    {
        var selectedBrush = (Brush)FindResource("AccentBrush");
        foreach (var child in panel.Children)
        {
            if (child is not Button button || button.Tag is not Color color) continue;
            var isSelected = color == selected;
            button.BorderBrush = isSelected ? selectedBrush : SwatchBorderBrush;
            button.BorderThickness = new Thickness(isSelected ? 2 : 1);
        }
    }

    private void EnsurePenPalette()
    {
        if (!_penPaletteReady)
        {
            BuildPalette(PenPalette, PenColors, pickedColor =>
            {
                _board.SetPenColor(pickedColor);
                UpdatePaletteSelection(PenPalette, pickedColor);
                SyncChrome();
            });
            _penPaletteReady = true;
        }
        UpdatePaletteSelection(PenPalette, _board.PenColor);
    }

    private void EnsureBgPalette()
    {
        if (!_bgPaletteReady)
        {
            BuildPalette(BgPalette, BackgroundColors, pickedColor =>
            {
                _board.SetBackground(pickedColor);
                UpdatePaletteSelection(BgPalette, pickedColor);
                SyncChrome();
            });
            _bgPaletteReady = true;
        }
        UpdatePaletteSelection(BgPalette, _board.BackgroundColor);
    }

    private void Board_BoardPressed(object? sender, BoardPressedEventArgs e)
    {
        if (!AnyPopupOpen) return;
        ClosePopups();
        SyncChrome();
        e.Cancel = true;
    }

    private void ClosePopups()
    {
        PenPopup.Visibility = Visibility.Collapsed;
        EraserPopup.Visibility = Visibility.Collapsed;
        BgPopup.Visibility = Visibility.Collapsed;
        SelectPopup.Visibility = Visibility.Collapsed;
        ClearPopup.Visibility = Visibility.Collapsed;
        MenuPopup.Visibility = Visibility.Collapsed;
        MenuListPanel.Visibility = Visibility.Visible;
        MenuSettingsPanel.Visibility = Visibility.Collapsed;

        if (ClearSlider.Value != 0)
        {
            _syncingClear = true;
            ClearSlider.Value = 0;
            _syncingClear = false;
        }
    }

    private void OpenPopup(FrameworkElement popup, FrameworkElement anchor, bool alignLeft = false)
    {
        popup.Visibility = Visibility.Visible;
        popup.UpdateLayout();
        PositionPopup(popup, anchor, alignLeft);
    }

    private void PositionPopup(FrameworkElement popup, FrameworkElement anchor, bool alignLeft)
    {
        var width = popup.ActualWidth;
        var height = popup.ActualHeight;
        if (width <= 0 || height <= 0)
        {
            popup.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            width = popup.DesiredSize.Width;
            height = popup.DesiredSize.Height;
        }

        var anchorPosition = anchor.TransformToAncestor(Root)
            .Transform(new Point(anchor.ActualWidth / 2, 0));
        var left = alignLeft ? 10 : anchorPosition.X - width / 2;
        var maxLeft = Math.Max(8, Root.ActualWidth - width - 8);
        left = Math.Min(Math.Max(left, 8), maxLeft);
        var top = Math.Max(8, anchorPosition.Y - height - 8);

        Canvas.SetLeft(popup, left);
        Canvas.SetTop(popup, top);
    }

    private void PenBtn_Click(object sender, RoutedEventArgs e)
    {
        var wasOpen = PenPopup.Visibility == Visibility.Visible;
        _board.SetTool(BoardTool.Pen);
        ClosePopups();
        if (!wasOpen)
        {
            EnsurePenPalette();
            OpenPopup(PenPopup, PenBtn);
        }
        SyncChrome();
    }

    private void EraserBtn_Click(object sender, RoutedEventArgs e)
    {
        var wasOpen = EraserPopup.Visibility == Visibility.Visible;
        _board.SetTool(BoardTool.Eraser);
        ClosePopups();
        if (!wasOpen)
        {
            OpenPopup(EraserPopup, EraserBtn);
        }
        SyncChrome();
    }

    private void SelectBtn_Click(object sender, RoutedEventArgs e)
    {
        var wasSelect = _board.Tool == BoardTool.Select;
        var wasOpen = SelectPopup.Visibility == Visibility.Visible;
        _board.SetTool(BoardTool.Select);
        ClosePopups();
        // 第一次点“选择”只进入选择工具；选好之后再次点“选择”才弹出调整菜单。
        if (wasSelect && !wasOpen)
        {
            OpenPopup(SelectPopup, SelectBtn);
        }
        SyncChrome();
    }

    private void BgBtn_Click(object sender, RoutedEventArgs e)
    {
        var wasOpen = BgPopup.Visibility == Visibility.Visible;
        ClosePopups();
        if (!wasOpen)
        {
            EnsureBgPalette();
            OpenPopup(BgPopup, BgBtn);
        }
        SyncChrome();
    }

    private void ClearBtn_Click(object sender, RoutedEventArgs e)
    {
        var wasOpen = ClearPopup.Visibility == Visibility.Visible;
        ClosePopups();
        if (!wasOpen)
        {
            _syncingClear = true;
            ClearSlider.Value = 0;
            _syncingClear = false;
            OpenPopup(ClearPopup, ClearBtn);
        }
        SyncChrome();
    }

    private void MenuBtn_Click(object sender, RoutedEventArgs e)
    {
        var wasOpen = MenuPopup.Visibility == Visibility.Visible;
        ClosePopups();
        if (!wasOpen)
        {
            MenuListPanel.Visibility = Visibility.Visible;
            MenuSettingsPanel.Visibility = Visibility.Collapsed;
            OpenPopup(MenuPopup, MenuBtn, true);
        }
        SyncChrome();
    }

    private void MenuSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        MenuListPanel.Visibility = Visibility.Collapsed;
        MenuSettingsPanel.Visibility = Visibility.Visible;
        MenuPopup.UpdateLayout();
        PositionPopup(MenuPopup, MenuBtn, true);
    }

    private void MenuBackBtn_Click(object sender, RoutedEventArgs e)
    {
        MenuListPanel.Visibility = Visibility.Visible;
        MenuSettingsPanel.Visibility = Visibility.Collapsed;
        MenuPopup.UpdateLayout();
        PositionPopup(MenuPopup, MenuBtn, true);
    }

    private void MenuCloseBtn_Click(object sender, RoutedEventArgs e)
    {
        ClosePopups();
        SyncChrome();
    }

    private void MenuClearAllBtn_Click(object sender, RoutedEventArgs e)
    {
        ClosePopups();
        ShowConfirm(
            "清空全部页面？所有页面上的笔迹都会被删除，可立即用“撤销”恢复。",
            "清空",
            () => _board.ClearAllPages());
        SyncChrome();
    }

    private void ShowConfirm(string message, string okText, Action action)
    {
        ConfirmMessage.Text = message;
        ConfirmOkBtn.Content = okText;
        _confirmAction = action;
        ConfirmOverlay.Visibility = Visibility.Visible;
    }

    private void ConfirmOkBtn_Click(object sender, RoutedEventArgs e)
    {
        ConfirmOverlay.Visibility = Visibility.Collapsed;
        var action = _confirmAction;
        _confirmAction = null;
        action?.Invoke();
        SyncChrome();
    }

    private void ConfirmCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        ConfirmOverlay.Visibility = Visibility.Collapsed;
        _confirmAction = null;
    }

    private void MenuAboutBtn_Click(object sender, RoutedEventArgs e)
    {
        ClosePopups();
        AboutOverlay.Visibility = Visibility.Visible;
        SyncChrome();
    }

    private void AboutCloseBtn_Click(object sender, RoutedEventArgs e)
    {
        AboutOverlay.Visibility = Visibility.Collapsed;
    }

    private void UndoBtn_Click(object sender, RoutedEventArgs e)
    {
        _board.Undo();
        SyncChrome();
    }

    private void ModeBtn_Click(object sender, RoutedEventArgs e)
    {
        _board.ToggleMulti();
        SyncChrome();
    }

    private void AddPageBtn_Click(object sender, RoutedEventArgs e)
    {
        ClosePopups();
        _board.AddPage();
        SyncChrome();
    }

    private void PrevPageBtn_Click(object sender, RoutedEventArgs e)
    {
        ClosePopups();
        _board.GoPage(_board.PageIndex - 1);
        SyncChrome();
    }

    private void NextPageBtn_Click(object sender, RoutedEventArgs e)
    {
        ClosePopups();
        _board.GoPage(_board.PageIndex + 1);
        SyncChrome();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void PenSize_Checked(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _syncing) return;
        if (sender is RadioButton radio && radio.Tag is string tag &&
            double.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out var size))
        {
            _board.SetPenSize(size);
            SyncChrome();
        }
    }

    private void EraserLassoBtn_Click(object sender, RoutedEventArgs e)
    {
        _board.SetLassoErase(true);
        SyncChrome();
    }

    private void EraserNormalBtn_Click(object sender, RoutedEventArgs e)
    {
        _board.SetLassoErase(false);
        SyncChrome();
    }

    private void EraserSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_uiReady || _syncing) return;
        _board.SetEraserSize(e.NewValue);
        EraserSizeText.Text = Math.Round(e.NewValue).ToString(CultureInfo.InvariantCulture);
    }

    private void PalmToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _syncing || sender is not ToggleButton toggle) return;
        _board.SetPalmErase(toggle.IsChecked == true);
        SyncChrome();
    }

    private void MenuModeToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _syncing || sender is not ToggleButton toggle) return;
        _board.SetMulti(toggle.IsChecked == true);
        SyncChrome();
    }

    private void CalibrateBtn_Click(object sender, RoutedEventArgs e)
    {
        ClosePopups();
        OpenCalibration();
        SyncChrome();
    }

    private void DeleteSelectedBtn_Click(object sender, RoutedEventArgs e)
    {
        _board.DeleteSelected();
        ClosePopups();
        SyncChrome();
    }

    private void ClearSelectionBtn_Click(object sender, RoutedEventArgs e)
    {
        _board.ClearSelection();
        ClosePopups();
        SyncChrome();
    }

    private void PenCustomSwatch_Click(object sender, RoutedEventArgs e)
    {
        OpenColorPicker(_board.PenColor, color =>
        {
            _board.SetPenColor(color);
            if (_penPaletteReady) UpdatePaletteSelection(PenPalette, color);
            SyncChrome();
        });
    }

    private void BgCustomSwatch_Click(object sender, RoutedEventArgs e)
    {
        OpenColorPicker(_board.BackgroundColor, color =>
        {
            _board.SetBackground(color);
            if (_bgPaletteReady) UpdatePaletteSelection(BgPalette, color);
            SyncChrome();
        });
    }

    private void ClearSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_uiReady || _syncingClear) return;
        if (ClearSlider.Value < 99) return;

        _syncingClear = true;
        ClearSlider.Value = 0;
        _syncingClear = false;

        _board.ClearCurrentPage();
        ClosePopups();
        SyncChrome();
    }

    private void OpenColorPicker(Color initial, Action<Color> onPicked)
    {
        _colorPicked = onPicked;
        _updatingColor = true;
        ColorRSlider.Value = initial.R;
        ColorGSlider.Value = initial.G;
        ColorBSlider.Value = initial.B;
        _updatingColor = false;
        UpdateColorPreview();
        ColorOverlay.Visibility = Visibility.Visible;
    }

    private void ColorSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_uiReady || _updatingColor) return;
        UpdateColorPreview();
    }

    private Color CurrentPickerColor()
    {
        return Color.FromRgb(
            (byte)Math.Round(ColorRSlider.Value),
            (byte)Math.Round(ColorGSlider.Value),
            (byte)Math.Round(ColorBSlider.Value));
    }

    private void UpdateColorPreview()
    {
        var color = CurrentPickerColor();
        ColorPreview.Background = ColorUtil.Brush(color);
        ColorHexText.Text = ColorUtil.ToHex(color);
        ColorRText.Text = color.R.ToString(CultureInfo.InvariantCulture);
        ColorGText.Text = color.G.ToString(CultureInfo.InvariantCulture);
        ColorBText.Text = color.B.ToString(CultureInfo.InvariantCulture);
    }

    private void ColorOkBtn_Click(object sender, RoutedEventArgs e)
    {
        var color = CurrentPickerColor();
        ColorOverlay.Visibility = Visibility.Collapsed;
        var callback = _colorPicked;
        _colorPicked = null;
        callback?.Invoke(color);
    }

    private void ColorCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        ColorOverlay.Visibility = Visibility.Collapsed;
        _colorPicked = null;
    }

    private void OpenCalibration()
    {
        _calibArea = 0;
        CalibValue.Text = "—";
        CalibSaveBtn.IsEnabled = false;
        CalibOverlay.Visibility = Visibility.Visible;
    }

    private void CalibPad_TouchDown(object sender, TouchEventArgs e)
    {
        var touchPoint = e.GetTouchPoint(CalibPad);
        var area = Math.Max(touchPoint.Bounds.Width, touchPoint.Bounds.Height);
        _calibArea = area;
        if (area > 0.1)
        {
            CalibValue.Text = $"接触面积 ≈ {Math.Round(area).ToString(CultureInfo.InvariantCulture)}";
            CalibSaveBtn.IsEnabled = true;
        }
        else
        {
            CalibValue.Text = "未读取到接触面积，请用指腹或手背重试";
            CalibSaveBtn.IsEnabled = false;
        }
        e.Handled = true;
    }

    private void CalibPad_MouseDown(object sender, MouseButtonEventArgs e)
    {
        CalibValue.Text = "请用手指或手背触摸这个方框";
        e.Handled = true;
    }

    private void CalibSaveBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_calibArea <= 0.1) return;
        _board.SetPalmThreshold(Math.Max(4, Math.Round(_calibArea * 0.8)));
        CalibOverlay.Visibility = Visibility.Collapsed;
        SyncChrome();
    }

    private void CalibCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        CalibOverlay.Visibility = Visibility.Collapsed;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            Close();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (ConfirmOverlay.Visibility == Visibility.Visible)
            {
                ConfirmCancelBtn_Click(this, new RoutedEventArgs());
                e.Handled = true;
            }
            else if (ColorOverlay.Visibility == Visibility.Visible)
            {
                ColorCancelBtn_Click(this, new RoutedEventArgs());
                e.Handled = true;
            }
            else if (CalibOverlay.Visibility == Visibility.Visible)
            {
                CalibCancelBtn_Click(this, new RoutedEventArgs());
                e.Handled = true;
            }
            else if (AboutOverlay.Visibility == Visibility.Visible)
            {
                AboutOverlay.Visibility = Visibility.Collapsed;
                e.Handled = true;
            }
            else if (AnyPopupOpen)
            {
                ClosePopups();
                SyncChrome();
                e.Handled = true;
            }
            return;
        }

        if (e.Key == Key.Z &&
            (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control &&
            !AnyModalOverlayOpen)
        {
            _board.Undo();
            SyncChrome();
            e.Handled = true;
        }
    }

    private void UpdateAboutVersion()
    {
        var version = typeof(MainWindow).Assembly.GetName().Version;
        if (version != null)
        {
            AboutVersionText.Text =
                $"版本 {version.Major}.{version.Minor}.{version.Build}";
        }
    }
}
