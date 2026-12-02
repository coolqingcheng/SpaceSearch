using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SpaceSearch.App.ViewModels;
using SpaceSearch.Core.Native;

namespace SpaceSearch.App;

/// <summary>The floating search panel, modelled after the macOS Spotlight.</summary>
public partial class MainWindow : Window
{
    private const double TopShadowMargin = 14.0;
    private const double DragThreshold = 5.0;

    private bool _hasCustomPosition;
    private bool _isDragging;
    private DateTime _lastShownUtc = DateTime.MinValue;
    private Point? _pendingSearchBoxDragStart;

    public MainWindow()
    {
        InitializeComponent();

        Deactivated += OnWindowDeactivated;

        // Allow dragging even when the user grabs inside an empty SearchBox and moves past a small threshold.
        SearchBox.AddHandler(PointerPressedEvent, OnSearchBoxTunnelPointerPressed, RoutingStrategies.Tunnel);
        SearchBox.AddHandler(PointerMovedEvent, OnSearchBoxTunnelPointerMoved, RoutingStrategies.Tunnel);
        SearchBox.AddHandler(PointerReleasedEvent, OnSearchBoxTunnelPointerReleased, RoutingStrategies.Tunnel);
    }

    private SearchViewModel ViewModel => (SearchViewModel)DataContext!;

    /// <summary>Raised when the user clicks the settings icon on the search panel.</summary>
    public event Action? SettingsRequested;

    /// <summary>Toggles visibility when the global hot key is pressed.</summary>
    public void TogglePanel()
    {
        if (IsVisible && IsActive)
        {
            HidePanel();
            return;
        }

        ShowPanel(null);
    }

    /// <summary>Shows the panel and places it in the upper third of the screen unless the user dragged it.</summary>
    public void ShowPanel()
    {
        ShowPanel(null);
    }

    /// <summary>
    /// Shows the panel. When <paramref name="initialQuery"/> is given the search box is
    /// filled with it, otherwise the previous text is cleared.
    /// </summary>
    public void ShowPanel(string? initialQuery)
    {
        _lastShownUtc = DateTime.UtcNow;
        ViewModel.Query = initialQuery ?? string.Empty;
        _ = ViewModel.RefreshEverythingStatusAsync();

        if (!IsVisible)
        {
            Show();
        }

        if (!_hasCustomPosition)
        {
            PositionPanel();
        }

        var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        WindowActivation.BringToFront(hwnd);

        Activate();
        SearchBox.Focus();
        SearchBox.SelectAll();

        Dispatcher.UIThread.Post(() =>
        {
            if (IsVisible)
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
            }
        }, DispatcherPriority.Input);
    }

    /// <summary>Hides the panel without closing the application.</summary>
    public void HidePanel()
    {
        _pendingSearchBoxDragStart = null;
        if (IsVisible)
        {
            Hide();
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_isDragging || !IsVisible)
        {
            return;
        }

        // Ignore transient focus handoff immediately after ShowPanel.
        if ((DateTime.UtcNow - _lastShownUtc).TotalMilliseconds < 250)
        {
            return;
        }

        HidePanel();
    }

    private void PositionPanel()
    {
        try
        {
            var screen = Screens.Primary;
            var area = screen?.WorkingArea ?? default;
            var scaling = (VisualRoot as TopLevel)?.RenderScaling ?? 1.0;

            var logicalWidth = Bounds.Width > 0 ? Bounds.Width : (double.IsNaN(Width) ? 720.0 : Width);
            var width = (int)(logicalWidth * scaling);

            var x = area.X + ((area.Width - width) / 2);
            var y = area.Y + (int)(area.Height * 0.16) - (int)(TopShadowMargin * scaling);

            Position = new PixelPoint(x, Math.Max(area.Y, y));
        }
        catch (Exception)
        {
            // Keep the default position when the screen information is unavailable.
        }
    }

    private void StartWindowDrag(PointerPressedEventArgs e)
    {
        _hasCustomPosition = true;
        _isDragging = true;
        try
        {
            BeginMoveDrag(e);
        }
        finally
        {
            _isDragging = false;
        }
    }

    private void OnDragStripPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (e.ClickCount >= 2)
        {
            _hasCustomPosition = false;
            PositionPanel();
            e.Handled = true;
            return;
        }

        StartWindowDrag(e);
        e.Handled = true;
    }

    private void OnChromePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (IsInteractiveSource(e.Source as Visual))
        {
            return;
        }

        StartWindowDrag(e);
        e.Handled = true;
    }

    private void OnSearchBoxTunnelPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && string.IsNullOrEmpty(SearchBox.Text))
        {
            _pendingSearchBoxDragStart = e.GetPosition(this);
        }
        else
        {
            _pendingSearchBoxDragStart = null;
        }
    }

    private void OnSearchBoxTunnelPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pendingSearchBoxDragStart is not { } start)
        {
            return;
        }

        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
        {
            _pendingSearchBoxDragStart = null;
            return;
        }

        var current = point.Position;
        if (Math.Abs(current.X - start.X) >= DragThreshold || Math.Abs(current.Y - start.Y) >= DragThreshold)
        {
            _pendingSearchBoxDragStart = null;
            // Construct a synthetic drag handoff using the active pointer press on the window.
            if (e is PointerPressedEventArgs pressed)
            {
                StartWindowDrag(pressed);
            }
            else
            {
                // BeginMoveDrag requires PointerPressedEventArgs; use Win32-safe fallback via window drag API below.
                BeginNativeWindowDrag();
            }
        }
    }

    private void OnSearchBoxTunnelPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _pendingSearchBoxDragStart = null;
    }

    private void BeginNativeWindowDrag()
    {
        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        _hasCustomPosition = true;
        _isDragging = true;
        try
        {
            NativeDrag.ReleaseCapture();
            NativeDrag.SendMessage(handle, NativeDrag.WmNcLButtonDown, (IntPtr)NativeDrag.HtCaption, IntPtr.Zero);
        }
        finally
        {
            _isDragging = false;
        }
    }

    private static bool IsInteractiveSource(Visual? source)
    {
        for (var current = source; current is not null; current = current.GetVisualParent())
        {
            if (current is Button || current is TextBox || current is ScrollBar)
            {
                return true;
            }

            if (current is Border border && border.Classes.Contains("result-row"))
            {
                return true;
            }
        }

        return false;
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                ViewModel.MoveSelection(1);
                ScrollSelectedIntoView();
                e.Handled = true;
                break;

            case Key.Up:
                ViewModel.MoveSelection(-1);
                ScrollSelectedIntoView();
                e.Handled = true;
                break;

            case Key.Enter:
                ViewModel.ActivateSelected();
                e.Handled = true;
                break;

            case Key.Escape:
                HidePanel();
                e.Handled = true;
                break;
        }
    }

    private void ScrollSelectedIntoView()
    {
        var selected = ViewModel.SelectedRow;
        if (selected is null)
        {
            return;
        }

        foreach (var visual in ResultsScrollViewer.GetVisualDescendants())
        {
            if (visual is Border border && ReferenceEquals(border.DataContext, selected))
            {
                border.BringIntoView();
                return;
            }
        }
    }

    private void OnRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        // Ignore clicks on inline action buttons (such as the per-row remove "x" button).
        for (var current = e.Source as Visual; current is not null && !ReferenceEquals(current, sender); current = current.GetVisualParent())
        {
            if (current is Button)
            {
                return;
            }
        }

        if (sender is Control control && control.DataContext is RowViewModel row)
        {
            ViewModel.Activate(row);
            e.Handled = true;
        }
        else if (e.Source is StyledElement element && element.DataContext is RowViewModel sourceRow)
        {
            ViewModel.Activate(sourceRow);
            e.Handled = true;
        }
    }

    private void OnRowRemoveClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control control && control.DataContext is RowViewModel row)
        {
            ViewModel.RemoveRow(row);
            SearchBox.Focus();
            e.Handled = true;
        }
    }

    private void OnSectionClearClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control control && control.DataContext is SectionViewModel section)
        {
            ViewModel.RequestClearSection(section);
            e.Handled = true;
        }
    }

    private void OnSectionConfirmClearClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control control && control.DataContext is SectionViewModel section)
        {
            ViewModel.ConfirmClearSection(section);
            SearchBox.Focus();
            e.Handled = true;
        }
    }

    private void OnSectionCancelClearClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control control && control.DataContext is SectionViewModel section)
        {
            ViewModel.CancelClearSection(section);
            SearchBox.Focus();
            e.Handled = true;
        }
    }

    private void OnUndoClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.PerformUndo();
        SearchBox.Focus();
        e.Handled = true;
    }

    private void OnLaunchEverythingClick(object? sender, RoutedEventArgs e)
    {
        _ = ViewModel.LaunchEverythingAsync();
        SearchBox.Focus();
        e.Handled = true;
    }

    private void OnClearClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.ClearQuery();
        SearchBox.Focus();
    }

    private void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        HidePanel();
        SettingsRequested?.Invoke();
    }

    private static partial class NativeDrag
    {
        public const uint WmNcLButtonDown = 0x00A1;
        public const int HtCaption = 2;

        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        public static partial bool ReleaseCapture();

        [System.Runtime.InteropServices.LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
        public static partial IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    }
}
