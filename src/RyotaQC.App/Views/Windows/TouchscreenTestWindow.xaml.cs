using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace RyotaQC.App.Views.Windows;

/// <summary>
/// Fullscreen touchscreen grid test — divides the entire screen into a grid
/// of small boxes. Each box turns green when tapped and shows the tap count.
/// No title, no buttons — pure fullscreen test. Close with ESC only.
/// When all boxes are green, shows "Test Done Bang Aman" and auto-closes.
/// </summary>
public partial class TouchscreenTestWindow : Window
{
    private const int GridCols = 12;
    private const int GridRows = 8;
    private readonly Border[,] _cells;
    private readonly int[,] _tapCounts;
    private readonly Dictionary<int, (int col, int row)> _activeTouchCell = new();
    private (int col, int row)? _activeMouseCell;
    private DateTime _lastTouchEventUtc = DateTime.MinValue;
    private Grid? _grid;
    private int _tappedCells;
    private readonly DispatcherTimer? _autoCloseTimer;

    private static readonly SolidColorBrush TappedFillBrush = CreateFrozenBrush(Color.FromArgb(0xFF, 0x1E, 0x7A, 0x4B));
    private static readonly SolidColorBrush TappedBorderBrush = CreateFrozenBrush(Color.FromArgb(0xFF, 0x39, 0xC8, 0x6B));
    private static readonly SolidColorBrush GhostWarnForegroundBrush = CreateFrozenBrush(Color.FromArgb(0xFF, 0xFF, 0xE0, 0xA8));

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    /// <summary>True if all cells were tapped (all green) when closed.</summary>
    public bool AllTapped { get; private set; }

    public TouchscreenTestWindow()
    {
        InitializeComponent();
        Helpers.FullscreenWindow.Apply(this);
        _cells = new Border[GridCols, GridRows];
        _tapCounts = new int[GridCols, GridRows];

        BuildGrid();

        _autoCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _autoCloseTimer.Tick += (_, _) =>
        {
            _autoCloseTimer.Stop();
            AllTapped = true;
            Close();
        };
    }

    private void BuildGrid()
    {
        var grid = new Grid();

        for (var c = 0; c < GridCols; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var r = 0; r < GridRows; r++)
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        for (var c = 0; c < GridCols; c++)
        {
            for (var r = 0; r < GridRows; r++)
            {
                var cell = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(Color.FromArgb(0x22, 0x12, 0x16, 0x25)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0x5A, 0x87, 0xE6)),
                    BorderThickness = new Thickness(0.8),
                    Margin = new Thickness(1.5),
                    Cursor = Cursors.Hand,
                    Tag = (c, r)
                };

                var label = new TextBlock
                {
                    Text = "",
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                cell.Child = label;

                Grid.SetColumn(cell, c);
                Grid.SetRow(cell, r);
                grid.Children.Add(cell);
                _cells[c, r] = cell;
            }
        }

        grid.Background = Brushes.Transparent;
        grid.TouchDown += Grid_OnTouchDown;
        grid.TouchMove += Grid_OnTouchMove;
        grid.TouchUp += Grid_OnTouchUp;
        grid.MouseLeftButtonDown += Grid_OnMouseLeftButtonDown;
        grid.MouseMove += Grid_OnMouseMove;
        grid.MouseLeftButtonUp += (_, _) => _activeMouseCell = null;

        _grid = grid;
        TestGridContainer.Children.Add(grid);
    }

    private (int col, int row)? MapPointToCell(Point p)
    {
        if (_grid is null || _grid.ActualWidth <= 0 || _grid.ActualHeight <= 0)
        {
            return null;
        }

        var c = Math.Clamp((int)(p.X / (_grid.ActualWidth / GridCols)), 0, GridCols - 1);
        var r = Math.Clamp((int)(p.Y / (_grid.ActualHeight / GridRows)), 0, GridRows - 1);
        return (c, r);
    }

    private void Grid_OnTouchDown(object? sender, TouchEventArgs e)
    {
        if (_grid is null) return;
        _lastTouchEventUtc = DateTime.UtcNow;
        if (MapPointToCell(e.GetTouchPoint(_grid).Position) is { } cellPos)
        {
            _activeTouchCell[e.TouchDevice.Id] = cellPos;
            RegisterCellHit(cellPos.col, cellPos.row);
        }
        e.Handled = true;
    }

    private void Grid_OnTouchMove(object? sender, TouchEventArgs e)
    {
        if (_grid is null) return;
        _lastTouchEventUtc = DateTime.UtcNow;
        if (MapPointToCell(e.GetTouchPoint(_grid).Position) is { } cellPos)
        {
            if (!_activeTouchCell.TryGetValue(e.TouchDevice.Id, out var prev) || prev != cellPos)
            {
                _activeTouchCell[e.TouchDevice.Id] = cellPos;
                RegisterCellHit(cellPos.col, cellPos.row);
            }
        }
        e.Handled = true;
    }

    private void Grid_OnTouchUp(object? sender, TouchEventArgs e)
    {
        _lastTouchEventUtc = DateTime.UtcNow;
        _activeTouchCell.Remove(e.TouchDevice.Id);
    }

    private void Grid_OnMouseLeftButtonDown(object? sender, MouseButtonEventArgs e)
    {
        if (_grid is null) return;
        // Ignore Windows touch-promoted synthetic mouse events right after real Touch input.
        if ((DateTime.UtcNow - _lastTouchEventUtc).TotalMilliseconds < 350) return;

        if (MapPointToCell(e.GetPosition(_grid)) is { } cellPos)
        {
            _activeMouseCell = cellPos;
            RegisterCellHit(cellPos.col, cellPos.row);
        }
        e.Handled = true;
    }

    private void Grid_OnMouseMove(object? sender, MouseEventArgs e)
    {
        if (_grid is null || e.LeftButton != MouseButtonState.Pressed) return;
        if ((DateTime.UtcNow - _lastTouchEventUtc).TotalMilliseconds < 350) return;

        if (MapPointToCell(e.GetPosition(_grid)) is { } cellPos)
        {
            if (_activeMouseCell != cellPos)
            {
                _activeMouseCell = cellPos;
                RegisterCellHit(cellPos.col, cellPos.row);
            }
        }
    }

    private void RegisterCellHit(int c, int r)
    {
        var cell = _cells[c, r];
        _tapCounts[c, r]++;

        if (_tapCounts[c, r] == 1)
            _tappedCells++;

        cell.Background = TappedFillBrush;
        cell.BorderBrush = TappedBorderBrush;

        if (cell.Child is TextBlock label)
        {
            label.Text = _tapCounts[c, r].ToString();
            if (_tapCounts[c, r] > 1)
                label.Foreground = GhostWarnForegroundBrush;
        }

        if (_tappedCells >= GridCols * GridRows)
        {
            DoneOverlay.Visibility = Visibility.Visible;
            _autoCloseTimer?.Start();
        }
    }

    private void Window_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            AllTapped = _tappedCells >= GridCols * GridRows;
            Close();
        }
    }
}
