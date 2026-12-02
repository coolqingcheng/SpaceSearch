using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using SpaceSearch.App.Services;
using SpaceSearch.App.ViewModels;
using SpaceSearch.Core.Hotkey;
using SpaceSearch.Core.Search;
using SpaceSearch.Core.Startup;
using SpaceSearch.Core.Updates;

namespace SpaceSearch.App;

/// <summary>The launcher application.</summary>
public partial class App : Application
{

    private AppSettings? _settings;
    private SearchService? _service;
    private UpdateService? _updateService;
    private UpdateRelease? _latestRelease;
    private SearchViewModel? _viewModel;
    private MainWindow? _searchWindow;
    private SettingsWindow? _settingsWindow;
    private SettingsViewModel? _settingsViewModel;
    private HotkeyManager? _hotkeyManager;
    private bool _hotkeyRegistered;
    private DispatcherTimer? _testTimer;
    private CancellationTokenSource? _pipeCancellation;
    private TrayIcon? _trayIcon;
    private bool _backgroundStart;
    private bool _quitting;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Dispatcher.UIThread.UnhandledException += OnUiThreadException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainException;

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var arguments = desktop.Args ?? [];

            // Windows starts the launcher with "--background", in that case the
            // launcher must stay in the background and never steal the focus.
            _backgroundStart = arguments.Contains("--background", StringComparer.OrdinalIgnoreCase);

            _settings = new AppSettings();
            ThemeCatalog.Apply(this, _settings.Theme);

            _service = new SearchService();
            _updateService = new UpdateService();
            _viewModel = new SearchViewModel(_service, _settings);

            _searchWindow = new MainWindow { DataContext = _viewModel };
            _searchWindow.SettingsRequested += ShowSettings;
            _viewModel.ItemActivated += OnItemActivated;
            _searchWindow.Closing += OnSearchWindowClosing;

            SetupTrayIcon();

            _hotkeyManager = new HotkeyManager();
            _hotkeyManager.Pressed += OnHotkeyPressed;
            ApplyHotkey(showPanelOnFailure: !_backgroundStart);

            StartInstanceListener();

            var queryArgument = arguments.FirstOrDefault(argument => argument.StartsWith("--query=", StringComparison.OrdinalIgnoreCase));
            var initialQuery = queryArgument?["--query=".Length..];

            if (arguments.Contains("--settings", StringComparer.OrdinalIgnoreCase))
            {
                Dispatcher.UIThread.Post(ShowSettings);
            }
            else if (arguments.Contains("--show", StringComparer.OrdinalIgnoreCase) || !_backgroundStart)
            {
                Dispatcher.UIThread.Post(() => _searchWindow?.ShowPanel(initialQuery));
            }
            else if (initialQuery is not null)
            {
                // In background mode, apply the query without stealing focus.
                if (_viewModel is not null)
                {
                    _viewModel.Query = initialQuery;
                }
            }

            StartBackgroundWork();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void StartInstanceListener()
    {
        _pipeCancellation = new CancellationTokenSource();

        var thread = new Thread(() => ListenForCommands(_pipeCancellation.Token))
        {
            IsBackground = true,
            Name = "SpaceSearch.InstanceListener",
        };

        thread.Start();
    }

    private void ListenForCommands(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(
                    SingleInstance.PipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                server.WaitForConnectionAsync(cancellationToken).GetAwaiter().GetResult();

                using var reader = new StreamReader(server, Encoding.UTF8);
                var command = reader.ReadToEnd();

                Dispatcher.UIThread.Post(() => RunCommand(command));
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception)
            {
                // A broken pipe is not fatal, the listener simply starts over.
            }
        }
    }

    /// <summary>Runs a command that another instance has sent.</summary>
    private void RunCommand(string command)
    {
        var arguments = command.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var queryArgument = arguments.FirstOrDefault(argument => argument.StartsWith("--query=", StringComparison.OrdinalIgnoreCase));
        var initialQuery = queryArgument?["--query=".Length..];

        if (arguments.Contains("--settings", StringComparer.OrdinalIgnoreCase))
        {
            ShowSettings();
            return;
        }

        _searchWindow?.ShowPanel(initialQuery);
    }

    private void StartBackgroundWork()
    {
        // Probe Everything immediately so the search footer knows its status right away.
        _ = Task.Run(async () =>
        {
            try
            {
                await (_service?.ProbeEverythingAsync() ?? Task.FromResult(false)).ConfigureAwait(false);
                Dispatcher.UIThread.Post(() => _viewModel?.SyncEverythingStatus());
            }
            catch (Exception)
            {
                // Ignore transient probe errors.
            }
        });

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(2500).ConfigureAwait(false);
                await (_service?.RefreshAsync() ?? Task.CompletedTask).ConfigureAwait(false);

                // Re-probe Everything so that the status stays current after startup settles.
                await (_service?.ProbeEverythingAsync() ?? Task.FromResult(false)).ConfigureAwait(false);
                Dispatcher.UIThread.Post(() => _viewModel?.SyncEverythingStatus());

                // The application list is only complete now, so the current query has to run again on the UI thread.
                if (_viewModel is not null)
                {
                    await Dispatcher.UIThread.InvokeAsync(() => _viewModel.SearchAsync()).ConfigureAwait(false);
                }

                _service?.StartBackgroundIndex();
            }
            catch (Exception)
            {
                // The background refresh is optional.
            }
        });

        // Quietly check GitHub Releases once per 24h when automatic update checks are enabled.
        _ = Task.Run(async () =>
        {
            try
            {
                if (_settings is null || !_settings.AutoCheckUpdates || _updateService is null)
                {
                    return;
                }

                var lastCheck = _settings.LastUpdateCheckUtc;
                if (lastCheck is not null && DateTime.UtcNow - lastCheck.Value < TimeSpan.FromHours(24))
                {
                    return;
                }

                await Task.Delay(TimeSpan.FromSeconds(12)).ConfigureAwait(false);
                var result = await _updateService.CheckForUpdateAsync().ConfigureAwait(false);
                _settings.LastUpdateCheckUtc = DateTime.UtcNow;

                if (result.Status == UpdateCheckStatus.UpdateAvailable && result.Release is not null)
                {
                    _latestRelease = result.Release;
                    Dispatcher.UIThread.Post(() =>
                    {
                        _viewModel?.SetAvailableUpdate(result.Release.TagName);
                        UpdateTrayTooltip($"SpaceSearch（发现新版本 {result.Release.TagName}）");
                    });
                }
            }
            catch (Exception)
            {
                // Background update check is best-effort.
            }
        });
    }

    private void SetupTrayIcon()
    {
        try
        {
            var menu = new NativeMenu();
            menu.Items.Add(new NativeMenuItem("打开搜索框") { Command = new RelayCommand(() => Dispatcher.UIThread.Post(() => _searchWindow?.ShowPanel())) });
            menu.Items.Add(new NativeMenuItem("设置…") { Command = new RelayCommand(() => Dispatcher.UIThread.Post(() => ShowSettings(checkUpdates: false))) });
            menu.Items.Add(new NativeMenuItem("检查更新…") { Command = new RelayCommand(() => Dispatcher.UIThread.Post(() => ShowSettings(checkUpdates: true))) });
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(new NativeMenuItem("退出") { Command = new RelayCommand(Quit) });

            _trayIcon = new TrayIcon
            {
                Icon = LoadIcon(),
                ToolTipText = "SpaceSearch",
                IsVisible = true,
                Menu = menu,
            };

            TrayIcon.SetIcons(this, new TrayIcons { _trayIcon });
        }
        catch (Exception)
        {
            // Without a tray icon the launcher is still usable through the hotkey.
        }
    }

    private static WindowIcon? LoadIcon()
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://SpaceSearch/Assets/SpaceSearch.ico"));
            return new WindowIcon(stream);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private bool ApplyHotkey(bool showPanelOnFailure = true)
    {
        if (_hotkeyManager is null || _settings is null)
        {
            return false;
        }

        if (!HotkeySpec.TryParse(_settings.Hotkey, out var spec))
        {
            spec = HotkeySpec.Default;
        }

        _hotkeyRegistered = _hotkeyManager.Register(spec, () => Dispatcher.UIThread.Post(() => _searchWindow?.TogglePanel()));

        if (!_hotkeyRegistered)
        {
            // The shortcut is already used by another program. Show the panel once so that
            // the user notices the problem and can pick a different shortcut.
            _viewModel?.ShowNotice($"快捷键 {spec} 已被其他程序占用，可从托盘菜单打开“设置”更换快捷键，或直接在此搜索。");

            if (_backgroundStart)
            {
                // Started by Windows: no window is opened, the problem is only
                // reported in the log and in the tooltip of the tray icon.
                AppLog.Write($"The shortcut {spec} is already used by another program.");
                UpdateTrayTooltip($"SpaceSearch（快捷键 {spec} 未生效）");
            }
            else if (showPanelOnFailure)
            {
                Dispatcher.UIThread.Post(() => _searchWindow?.ShowPanel());
            }
        }
        else
        {
            _viewModel?.ShowNotice(null);
            UpdateTrayTooltip("SpaceSearch");
        }

        return _hotkeyRegistered;
    }

    /// <summary>Shows a hint in the tooltip of the tray icon.</summary>
    private void UpdateTrayTooltip(string text)
    {
        try
        {
            if (_trayIcon is not null)
            {
                _trayIcon.ToolTipText = text;
            }
        }
        catch (Exception)
        {
            // The tooltip is only a hint, it must never break anything.
        }
    }

    private void OnUiThreadException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.Write("An unhandled exception occurred on the UI thread.", e.Exception);
        e.Handled = true;
    }

    private void OnDomainException(object? sender, UnhandledExceptionEventArgs e)
    {
        AppLog.Write("An unhandled exception occurred.", e.ExceptionObject as Exception);
    }

    private void ShowSettings() => ShowSettings(checkUpdates: false);

    private void ShowSettings(bool checkUpdates)
    {
        if (_settingsWindow is not null)
        {
            try
            {
                _settingsWindow.Activate();
                if (checkUpdates && _settingsViewModel is not null)
                {
                    _ = _settingsViewModel.CheckForUpdatesAsync();
                }
                return;
            }
            catch (Exception)
            {
                _settingsWindow = null;
            }
        }

        if (_settings is null)
        {
            return;
        }

        try
        {
            var viewModel = new SettingsViewModel(
                _settings,
                _service?.IsEverythingAvailable ?? false,
                _service?.IsEverythingRunning ?? false,
                _hotkeyRegistered,
                _updateService,
                _latestRelease);

            viewModel.ReleaseDiscovered += release =>
            {
                _latestRelease = release;
                _viewModel?.SetAvailableUpdate(release?.TagName);
            };
            viewModel.UpgradeReadyToLaunch += installerPath =>
            {
                if (UpdateService.LaunchSilentUpgrade(installerPath))
                {
                    Quit();
                }
            };

            _settingsViewModel = viewModel;
            _settingsWindow = new SettingsWindow { DataContext = viewModel };
            _settingsWindow.SettingsSaved += OnSettingsSaved;
            _settingsWindow.ThemePreviewRequested += OnThemePreviewRequested;
            _settingsWindow.TestRequested += OnTestRequested;
            _settingsWindow.ClearHistoryRequested += OnClearHistoryRequested;
            _settingsWindow.Closed += OnSettingsWindowClosed;
            _settingsWindow.Show();

            // Ask Everything whether it answers, the answer arrives a moment later.
            ProbeEverything(viewModel);

            if (checkUpdates)
            {
                _ = viewModel.CheckForUpdatesAsync();
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("The settings window could not be opened.", ex);
            _settingsWindow = null;
        }
    }

    private void ProbeEverything(SettingsViewModel viewModel)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var running = await (_service?.ProbeEverythingAsync() ?? Task.FromResult(false)).ConfigureAwait(false);
                var loaded = _service?.IsEverythingAvailable ?? false;

                Dispatcher.UIThread.Post(() => viewModel.UpdateEverythingStatus(loaded, running));
            }
            catch (Exception)
            {
                // The status line simply keeps its previous value.
            }
        });
    }

    /// <summary>Called when the user wants to try out the shortcut.</summary>
    private void OnTestRequested()
    {
        if (_settingsViewModel is null)
        {
            return;
        }

        _settingsViewModel.StartTest();

        _testTimer?.Stop();
        _testTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _testTimer.Tick += OnTestTimerTick;
        _testTimer.Start();
    }

    private void OnTestTimerTick(object? sender, EventArgs e)
    {
        _testTimer?.Stop();
        _settingsViewModel?.NotifyHotkeyFailed();
    }

    private void OnHotkeyPressed()
    {
        Dispatcher.UIThread.Post(() => _settingsViewModel?.NotifyHotkeyPressed());
    }

    private void OnThemePreviewRequested(string themeId)
    {
        ThemeCatalog.Apply(this, themeId);
    }

    private void OnSettingsWindowClosed(object? sender, EventArgs e)
    {
        _settingsWindow = null;
        if (_settings is not null)
        {
            // Restore persisted theme if the user closed without saving.
            ThemeCatalog.Apply(this, _settings.Theme);
        }
    }

    private void OnClearHistoryRequested()
    {
        _viewModel?.ClearAllHistory();
        _settingsViewModel?.NotifyHistoryCleared();
    }

    private void OnSettingsSaved()
    {
        if (_settings is null)
        {
            return;
        }

        // The check box is the source of truth, the registry entry is written from it.
        if (_settingsViewModel is not null)
        {
            StartupManager.SetEnabled(_settingsViewModel.AutoStart);
        }
        else
        {
            StartupManager.SetEnabled(_settings.AutoStart);
        }

        var registered = ApplyHotkey(showPanelOnFailure: false);
        _settingsViewModel?.SetHotkeyRegistered(registered);

        ThemeCatalog.Apply(this, _settings.Theme);

        if (_viewModel is not null)
        {
            _viewModel.SyncEverythingStatus();
            _ = _viewModel.SearchAsync(immediate: true);
        }
    }

    private void OnItemActivated(SearchItem item)
    {
        if (item.Target is null)
        {
            return;
        }

        if (Launcher.Open(item.Target))
        {
            _service?.Recent.Record(item.Target);
        }

        _searchWindow?.HidePanel();
    }

    private void OnSearchWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_quitting)
        {
            return;
        }

        e.Cancel = true;
        _searchWindow?.HidePanel();
    }

    private void ShowTrayMessage(string message)
    {
        try
        {
            _searchWindow?.Title = message;
        }
        catch (Exception)
        {
            // Ignore.
        }
    }

    private void Quit()
    {
        _quitting = true;

        try
        {
            _pipeCancellation?.Cancel();
        }
        catch (Exception)
        {
            // Ignore.
        }

        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }

    private sealed class RelayCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => execute();

        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}


