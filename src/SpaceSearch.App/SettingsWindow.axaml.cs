using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SpaceSearch.App.Services;
using SpaceSearch.App.ViewModels;

namespace SpaceSearch.App;

/// <summary>The settings dialog of the launcher.</summary>
public partial class SettingsWindow : Window
{
    private bool _capturing;

    public SettingsWindow()
    {
        InitializeComponent();

        AddHandler(InputElement.KeyDownEvent, OnTunnelKeyDown, RoutingStrategies.Tunnel);
    }

    private SettingsViewModel ViewModel => (SettingsViewModel)DataContext!;

    /// <summary>Raised when the user saves the settings.</summary>
    public event Action? SettingsSaved;

    /// <summary>Raised when the user closes the dialog without saving.</summary>
    public event Action? SettingsCancelled;

    /// <summary>Raised when the user wants to try out the shortcut.</summary>
    public event Action? TestRequested;

    /// <summary>Raised when the user clicks a theme card to preview it live.</summary>
    public event Action<string>? ThemePreviewRequested;

    /// <summary>Raised when the user asks to clear frequent and recent records.</summary>
    public event Action? ClearHistoryRequested;

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnThemeCardPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (sender is Control control && control.DataContext is ThemeOptionViewModel option)
        {
            ViewModel.SelectedThemeId = option.Id;
            ThemePreviewRequested?.Invoke(option.Id);
            e.Handled = true;
        }
    }

    private void OnTunnelKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_capturing)
        {
            return;
        }

        e.Handled = true;

        if (e.Key == Key.Escape)
        {
            StopCapture();
            return;
        }

        var text = HotkeyCapture.FromKeyEvent(e.Key, e.KeyModifiers);
        if (text is null)
        {
            return;
        }

        ViewModel.Hotkey = text;
        StopCapture();
    }

    private void StopCapture()
    {
        _capturing = false;
        ViewModel.IsCapturing = false;
    }

    private void OnCaptureClick(object? sender, RoutedEventArgs e)
    {
        if (_capturing)
        {
            StopCapture();
            return;
        }

        _capturing = true;
        ViewModel.IsCapturing = true;
    }

    private void OnTestClick(object? sender, RoutedEventArgs e)
    {
        TestRequested?.Invoke();
    }

    private void OnClearHistoryClick(object? sender, RoutedEventArgs e)
    {
        ClearHistoryRequested?.Invoke();
    }

    private void OnCheckUpdateClick(object? sender, RoutedEventArgs e)
    {
        _ = ViewModel.CheckForUpdatesAsync();
    }

    private void OnInstallUpdateClick(object? sender, RoutedEventArgs e)
    {
        _ = ViewModel.DownloadAndInstallUpdateAsync();
    }

    private void OnOpenReleasesClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.OpenReleasesPage();
    }

    private void OnResetClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.ResetToDefaults();
        ThemePreviewRequested?.Invoke(ViewModel.SelectedThemeId);
    }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.Save();
        SettingsSaved?.Invoke();

        // The window stays open when something went wrong, for example when the
        // chosen shortcut is already used by another program.
        if (ViewModel.HasHotkeyError)
        {
            return;
        }

        Close();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        SettingsCancelled?.Invoke();
        Close();
    }
}
