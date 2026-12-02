using Avalonia.Media;
using SpaceSearch.App.Services;
using SpaceSearch.Core.Search;
using SpaceSearch.Core.Startup;
using SpaceSearch.Core.Updates;

namespace SpaceSearch.App.ViewModels;

/// <summary>One selectable theme swatch card in the settings window.</summary>
public sealed class ThemeOptionViewModel : ViewModelBase
{
    private bool _isSelected;

    public ThemeOptionViewModel(ThemePreset preset, bool isSelected)
    {
        Id = preset.Id;
        Name = preset.Name;
        ModeLabel = preset.IsDark ? "深色" : "浅色";
        _isSelected = isSelected;

        PreviewPanelBrush = new SolidColorBrush(Color.FromRgb(preset.PanelBgBottom.R, preset.PanelBgBottom.G, preset.PanelBgBottom.B));
        PreviewInputBrush = new SolidColorBrush(preset.SearchWellFocusedBg);
        PreviewAccentBrush = new SolidColorBrush(preset.Accent);
        PreviewRowBrush = new SolidColorBrush(Color.FromArgb(preset.IsDark ? (byte)0x38 : (byte)0x28, preset.Accent.R, preset.Accent.G, preset.Accent.B));
        PreviewBorderBrush = new SolidColorBrush(preset.IsDark ? Color.Parse("#2BFFFFFF") : Color.Parse("#221C1612"));
    }

    public string Id { get; }

    public string Name { get; }

    public string ModeLabel { get; }

    public IBrush PreviewPanelBrush { get; }

    public IBrush PreviewInputBrush { get; }

    public IBrush PreviewAccentBrush { get; }

    public IBrush PreviewRowBrush { get; }

    public IBrush PreviewBorderBrush { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
            {
                return;
            }

            _isSelected = value;
            OnPropertyChanged();
        }
    }
}

/// <summary>Drives the settings window.</summary>
public sealed class SettingsViewModel : ViewModelBase
{
    private readonly AppSettings _settings;
    private readonly UpdateService? _updateService;

    private string _hotkey;
    private bool _autoStart;
    private bool _searchFiles;
    private bool _showRecent;
    private bool _autoCheckUpdates;
    private string _selectedThemeId;
    private bool _isCapturing;
    private bool _isHotkeyRegistered;
    private bool _isEverythingRunning;
    private string _everythingStatus = string.Empty;
    private string _hotkeyStatus = string.Empty;
    private string? _hotkeyError;
    private bool _isTesting;
    private string? _testMessage;
    private bool _isTestSuccess;
    private bool _isTestFailed;
    private string? _clearHistoryMessage;

    private bool _isCheckingUpdate;
    private bool _isDownloadingUpdate;
    private double _downloadProgress;
    private string _updateStatusText;
    private string? _updateNotes;
    private bool _isUpdateError;
    private UpdateRelease? _availableRelease;

    public SettingsViewModel(
        AppSettings settings,
        bool everythingSdkLoaded,
        bool everythingRunning,
        bool hotkeyRegistered,
        UpdateService? updateService = null,
        UpdateRelease? cachedRelease = null)
    {
        _settings = settings;
        _updateService = updateService;
        _hotkey = settings.Hotkey;
        _autoStart = StartupManager.IsEnabled || settings.AutoStart;
        _searchFiles = settings.SearchFiles;
        _showRecent = settings.ShowRecent;
        _autoCheckUpdates = settings.AutoCheckUpdates;
        _selectedThemeId = ThemeCatalog.Resolve(settings.Theme).Id;
        _isHotkeyRegistered = hotkeyRegistered;
        _hotkeyStatus = hotkeyRegistered
            ? $"快捷键 {_hotkey} 已生效"
            : $"快捷键 {_hotkey} 被其他程序占用，未能注册";

        CurrentVersionText = UpdateService.FormatVersion(UpdateService.GetCurrentVersion());
        _availableRelease = cachedRelease;
        _updateStatusText = cachedRelease is not null
            ? FormatAvailableSummary(cachedRelease)
            : "点击「检查更新」获取 GitHub 最新版本";
        _updateNotes = cachedRelease?.ReleaseNotes;

        Themes = ThemeCatalog.Presets
            .Select(preset => new ThemeOptionViewModel(preset, preset.Id.Equals(_selectedThemeId, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        UpdateEverythingStatus(everythingSdkLoaded, everythingRunning);
    }

    public string CurrentVersionText { get; }

    public bool AutoCheckUpdates
    {
        get => _autoCheckUpdates;
        set
        {
            if (_autoCheckUpdates == value)
            {
                return;
            }

            _autoCheckUpdates = value;
            OnPropertyChanged();
        }
    }

    public bool IsCheckingUpdate
    {
        get => _isCheckingUpdate;
        private set
        {
            if (_isCheckingUpdate == value)
            {
                return;
            }

            _isCheckingUpdate = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanCheckUpdate));
            OnPropertyChanged(nameof(CheckUpdateButtonText));
        }
    }

    public bool IsDownloadingUpdate
    {
        get => _isDownloadingUpdate;
        private set
        {
            if (_isDownloadingUpdate == value)
            {
                return;
            }

            _isDownloadingUpdate = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanCheckUpdate));
            OnPropertyChanged(nameof(CanDownloadUpdate));
            OnPropertyChanged(nameof(InstallButtonText));
        }
    }

    public double DownloadProgress
    {
        get => _downloadProgress;
        private set
        {
            if (Math.Abs(_downloadProgress - value) < 0.001)
            {
                return;
            }

            _downloadProgress = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DownloadProgressText));
        }
    }

    public string DownloadProgressText => $"{(int)Math.Round(_downloadProgress * 100)}%";

    public bool HasUpdateAvailable => _availableRelease is not null;

    public bool CanCheckUpdate => !_isCheckingUpdate && !_isDownloadingUpdate;

    public bool CanDownloadUpdate => _availableRelease is not null && !_isDownloadingUpdate;

    public string CheckUpdateButtonText => _isCheckingUpdate ? "检查中…" : "检查更新";

    public string InstallButtonText => _isDownloadingUpdate ? $"下载中 {DownloadProgressText}" : "立即下载并安装";

    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set
        {
            if (_updateStatusText == value)
            {
                return;
            }

            _updateStatusText = value;
            OnPropertyChanged();
        }
    }

    public string? UpdateNotes
    {
        get => _updateNotes;
        private set
        {
            if (_updateNotes == value)
            {
                return;
            }

            _updateNotes = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasUpdateNotes));
        }
    }

    public bool HasUpdateNotes => !string.IsNullOrWhiteSpace(_updateNotes);

    public bool IsUpdateError
    {
        get => _isUpdateError;
        private set
        {
            if (_isUpdateError == value)
            {
                return;
            }

            _isUpdateError = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Raised when a newer release is discovered during a manual check.</summary>
    public event Action<UpdateRelease?>? ReleaseDiscovered;

    /// <summary>Raised once the update installer is downloaded and verified, ready for handoff &amp; shutdown.</summary>
    public event Action<string>? UpgradeReadyToLaunch;

    public async Task CheckForUpdatesAsync()
    {
        if (_updateService is null || _isCheckingUpdate || _isDownloadingUpdate)
        {
            return;
        }

        IsCheckingUpdate = true;
        IsUpdateError = false;
        UpdateStatusText = "正在连接 GitHub 检查最新版本…";

        try
        {
            var result = await _updateService.CheckForUpdateAsync().ConfigureAwait(true);
            _settings.LastUpdateCheckUtc = DateTime.UtcNow;

            switch (result.Status)
            {
                case UpdateCheckStatus.UpdateAvailable when result.Release is not null:
                    SetAvailableRelease(result.Release);
                    IsUpdateError = false;
                    UpdateStatusText = FormatAvailableSummary(result.Release);
                    UpdateNotes = result.Release.ReleaseNotes;
                    ReleaseDiscovered?.Invoke(result.Release);
                    break;

                case UpdateCheckStatus.UpToDate:
                    SetAvailableRelease(null);
                    IsUpdateError = false;
                    UpdateStatusText = $"当前已是最新版本（{CurrentVersionText}）";
                    UpdateNotes = null;
                    ReleaseDiscovered?.Invoke(null);
                    break;

                case UpdateCheckStatus.NoReleasesYet:
                    SetAvailableRelease(null);
                    IsUpdateError = false;
                    UpdateStatusText = $"当前版本 {CurrentVersionText}（GitHub 尚未发布更新版本）";
                    UpdateNotes = null;
                    break;

                default:
                    IsUpdateError = true;
                    UpdateStatusText = result.ErrorMessage ?? "检查更新失败，请稍后重试";
                    break;
            }
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    public async Task DownloadAndInstallUpdateAsync()
    {
        if (_updateService is null || _availableRelease is null || _isDownloadingUpdate)
        {
            return;
        }

        IsDownloadingUpdate = true;
        IsUpdateError = false;
        DownloadProgress = 0;
        UpdateStatusText = $"正在下载 {_availableRelease.AssetName}…";

        try
        {
            var progress = new Progress<double>(value =>
            {
                DownloadProgress = value;
                OnPropertyChanged(nameof(InstallButtonText));
            });

            var installerPath = await _updateService.DownloadUpdateAsync(_availableRelease, progress).ConfigureAwait(true);
            UpdateStatusText = "下载并校验完成，正在启动静默升级…";
            UpgradeReadyToLaunch?.Invoke(installerPath);
        }
        catch (Exception ex)
        {
            IsUpdateError = true;
            UpdateStatusText = $"下载更新失败：{ex.Message}";
        }
        finally
        {
            IsDownloadingUpdate = false;
        }
    }

    public void OpenReleasesPage()
    {
        Launcher.Open(_availableRelease?.HtmlUrl ?? UpdateService.ReleasesUrl);
    }

    private void SetAvailableRelease(UpdateRelease? release)
    {
        _availableRelease = release;
        OnPropertyChanged(nameof(HasUpdateAvailable));
        OnPropertyChanged(nameof(CanDownloadUpdate));
    }

    private static string FormatAvailableSummary(UpdateRelease release)
    {
        var sizeText = release.AssetSizeBytes > 0
            ? $"（{release.AssetSizeBytes / (1024.0 * 1024.0):0.0} MB）"
            : string.Empty;
        return $"发现新版本 {release.TagName}{sizeText}";
    }

    /// <summary>Available built-in theme presets.</summary>
    public IReadOnlyList<ThemeOptionViewModel> Themes { get; }

    /// <summary>The shortcut in the "Alt+Space" notation.</summary>
    public string Hotkey
    {
        get => _hotkey;
        set
        {
            if (_hotkey == value)
            {
                return;
            }

            _hotkey = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HotkeyDisplay));
        }
    }

    /// <summary>Formatted display text shown inside the shortcut box.</summary>
    public string HotkeyDisplay => _isCapturing ? "请按下新的组合键…" : _hotkey;

    /// <summary>Label for the capture toggle button.</summary>
    public string CaptureButtonText => _isCapturing ? "取消" : "修改";

    /// <summary>Start with Windows.</summary>
    public bool AutoStart
    {
        get => _autoStart;
        set
        {
            if (_autoStart == value)
            {
                return;
            }

            _autoStart = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Search local files through Everything.</summary>
    public bool SearchFiles
    {
        get => _searchFiles;
        set
        {
            if (_searchFiles == value)
            {
                return;
            }

            _searchFiles = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Show recently used documents.</summary>
    public bool ShowRecent
    {
        get => _showRecent;
        set
        {
            if (_showRecent == value)
            {
                return;
            }

            _showRecent = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Active theme preset id.</summary>
    public string SelectedThemeId
    {
        get => _selectedThemeId;
        set
        {
            var resolved = ThemeCatalog.Resolve(value).Id;
            if (_selectedThemeId == resolved)
            {
                return;
            }

            _selectedThemeId = resolved;
            foreach (var option in Themes)
            {
                option.IsSelected = option.Id.Equals(resolved, StringComparison.OrdinalIgnoreCase);
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(DarkTheme));
        }
    }

    /// <summary>Whether the selected theme is a dark preset.</summary>
    public bool DarkTheme => ThemeCatalog.Resolve(_selectedThemeId).IsDark;

    /// <summary>True while the shortcut is being recorded.</summary>
    public bool IsCapturing
    {
        get => _isCapturing;
        set
        {
            if (_isCapturing == value)
            {
                return;
            }

            _isCapturing = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HotkeyDisplay));
            OnPropertyChanged(nameof(CaptureButtonText));
        }
    }

    /// <summary>True when the current global shortcut is active.</summary>
    public bool IsHotkeyRegistered
    {
        get => _isHotkeyRegistered;
        private set
        {
            if (_isHotkeyRegistered == value)
            {
                return;
            }

            _isHotkeyRegistered = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HotkeyBadgeText));
        }
    }

    public string HotkeyBadgeText => _isHotkeyRegistered ? "已生效" : "未生效";

    /// <summary>True when a running Everything instance answered.</summary>
    public bool IsEverythingRunning
    {
        get => _isEverythingRunning;
        private set
        {
            if (_isEverythingRunning == value)
            {
                return;
            }

            _isEverythingRunning = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(EverythingBadgeText));
        }
    }

    public string EverythingBadgeText => _isEverythingRunning ? "已连接" : "未运行";

    /// <summary>Status of the Everything connection.</summary>
    public string EverythingStatus
    {
        get => _everythingStatus;
        private set
        {
            if (_everythingStatus == value)
            {
                return;
            }

            _everythingStatus = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Status of the global shortcut.</summary>
    public string HotkeyStatus
    {
        get => _hotkeyStatus;
        private set
        {
            if (_hotkeyStatus == value)
            {
                return;
            }

            _hotkeyStatus = value;
            OnPropertyChanged();
        }
    }

    /// <summary>True while the shortcut is being tested.</summary>
    public bool IsTesting
    {
        get => _isTesting;
        private set
        {
            if (_isTesting == value)
            {
                return;
            }

            _isTesting = value;
            OnPropertyChanged();
        }
    }

    public bool IsTestSuccess
    {
        get => _isTestSuccess;
        private set
        {
            if (_isTestSuccess == value)
            {
                return;
            }

            _isTestSuccess = value;
            OnPropertyChanged();
        }
    }

    public bool IsTestFailed
    {
        get => _isTestFailed;
        private set
        {
            if (_isTestFailed == value)
            {
                return;
            }

            _isTestFailed = value;
            OnPropertyChanged();
        }
    }

    /// <summary>The result of the shortcut test.</summary>
    public string? TestMessage
    {
        get => _testMessage;
        private set
        {
            if (_testMessage == value)
            {
                return;
            }

            _testMessage = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasTestMessage));
        }
    }

    /// <summary>True when the test result should be shown.</summary>
    public bool HasTestMessage => !string.IsNullOrEmpty(_testMessage);

    /// <summary>Feedback shown briefly after clearing usage and recent history.</summary>
    public string? ClearHistoryMessage
    {
        get => _clearHistoryMessage;
        private set
        {
            if (_clearHistoryMessage == value)
            {
                return;
            }

            _clearHistoryMessage = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasClearHistoryMessage));
        }
    }

    public bool HasClearHistoryMessage => !string.IsNullOrEmpty(_clearHistoryMessage);

    public void NotifyHistoryCleared()
    {
        ClearHistoryMessage = "已清空全部常用与最近使用记录";
    }

    public void StartTest()
    {
        IsTesting = true;
        IsTestSuccess = false;
        IsTestFailed = false;
        TestMessage = $"请按下 {_hotkey} 进行测试…";
    }

    public void NotifyHotkeyPressed()
    {
        IsTesting = false;
        IsTestSuccess = true;
        IsTestFailed = false;
        TestMessage = $"{_hotkey} 响应正常，可以随时唤起搜索框";
    }

    public void NotifyHotkeyFailed()
    {
        IsTesting = false;
        IsTestSuccess = false;
        IsTestFailed = true;
        TestMessage = $"未收到 {_hotkey}，该组合键可能已被其他程序拦截";
    }

    public string? HotkeyError
    {
        get => _hotkeyError;
        private set
        {
            if (_hotkeyError == value)
            {
                return;
            }

            _hotkeyError = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasHotkeyError));
        }
    }

    public bool HasHotkeyError => !string.IsNullOrEmpty(_hotkeyError);

    public void UpdateEverythingStatus(bool sdkLoaded, bool running)
    {
        IsEverythingRunning = running;
        EverythingStatus = running
            ? "通过 Everything 极速检索全盘文件"
            : sdkLoaded
                ? "未检测到运行中的 Everything，文件搜索暂不可用"
                : "未找到 Everything SDK，文件搜索不可用";
    }

    public void SetHotkeyRegistered(bool registered)
    {
        IsHotkeyRegistered = registered;
        HotkeyError = registered ? null : $"快捷键 {_hotkey} 已被其他程序占用，请更换其他组合键";
        HotkeyStatus = registered
            ? $"快捷键 {_hotkey} 已生效"
            : $"快捷键 {_hotkey} 被其他程序占用，未能注册";
    }

    public void Save()
    {
        _settings.Hotkey = Hotkey;
        _settings.AutoStart = AutoStart;
        _settings.SearchFiles = SearchFiles;
        _settings.ShowRecent = ShowRecent;
        _settings.AutoCheckUpdates = AutoCheckUpdates;
        _settings.Theme = SelectedThemeId;
    }

    public void ResetToDefaults()
    {
        Hotkey = AppSettings.DefaultHotkey;
        AutoStart = false;
        SearchFiles = true;
        ShowRecent = true;
        AutoCheckUpdates = true;
        SelectedThemeId = ThemeCatalog.DefaultThemeId;
    }
}
