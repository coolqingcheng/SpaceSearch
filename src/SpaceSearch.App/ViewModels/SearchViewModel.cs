using System.Collections.ObjectModel;
using SpaceSearch.App.Services;
using SpaceSearch.Core.Icons;
using SpaceSearch.Core.Search;

namespace SpaceSearch.App.ViewModels;

/// <summary>Drives the search panel.</summary>
public sealed class SearchViewModel : ViewModelBase
{
    private const string EverythingDownloadUrl = "https://www.voidtools.com/";

    private readonly SearchService _service;
    private readonly AppSettings _settings;

    private CancellationTokenSource? _cancellation;
    private CancellationTokenSource? _toastCancellation;
    private string _query = string.Empty;
    private int _selectedIndex = -1;
    private bool _isBusy;
    private string _status = string.Empty;
    private string? _notice;

    private bool _hasProbedEverything;
    private bool _isEverythingRunning;
    private bool _isStartingEverything;

    private string? _toastMessage;
    private Action? _undoAction;
    private string? _availableUpdateTag;

    public SearchViewModel(SearchService service, AppSettings settings)
    {
        _service = service;
        _settings = settings;
    }

    /// <summary>The grouped results.</summary>
    public ObservableCollection<SectionViewModel> Sections { get; } = [];

    /// <summary>All rows in display order, used for the keyboard navigation.</summary>
    public ObservableCollection<RowViewModel> FlatRows { get; } = [];

    /// <summary>True while a search is running.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (_isBusy == value)
            {
                return;
            }

            _isBusy = value;
            OnPropertyChanged();
            NotifyDisplayStateChanged();
        }
    }

    /// <summary>Status line below the results.</summary>
    public string Status
    {
        get => _status;
        private set
        {
            if (_status == value)
            {
                return;
            }

            _status = value;
            OnPropertyChanged();
        }
    }

    /// <summary>True when the search box has text.</summary>
    public bool HasQuery => !string.IsNullOrEmpty(_query);

    /// <summary>True when there is at least one search result.</summary>
    public bool HasResults => FlatRows.Count > 0;

    /// <summary>True when the user typed a query that yielded no results.</summary>
    public bool ShowEmptyState => !IsBusy && FlatRows.Count == 0 && !string.IsNullOrWhiteSpace(_query);

    /// <summary>True when either the result list or the empty state should be shown.</summary>
    public bool ShowBody => HasResults || ShowEmptyState;

    /// <summary>True when Everything is currently offline while local file search is enabled.</summary>
    public bool IsEverythingOffline => _hasProbedEverything && _settings.SearchFiles && !_isEverythingRunning;

    /// <summary>True while SpaceSearch is launching Everything and waiting for IPC.</summary>
    public bool IsStartingEverything
    {
        get => _isStartingEverything;
        private set
        {
            if (_isStartingEverything == value)
            {
                return;
            }

            _isStartingEverything = value;
            OnPropertyChanged();
            NotifyEverythingChanged();
        }
    }

    /// <summary>Plan A: subtle amber status pill in the footer when Everything is not running (suppressed when empty-state CTA is already visible).</summary>
    public bool ShowEverythingPill => IsEverythingOffline && !HasToast && !ShowEmptyState;

    /// <summary>Shows a thin vertical divider between result count and the Everything footer pill.</summary>
    public bool ShowEverythingDivider => HasResults && ShowEverythingPill;

    /// <summary>Plan C: inline action CTA inside the empty state when a query finds no hits and Everything is offline.</summary>
    public bool ShowEverythingEmptyCta => ShowEmptyState && IsEverythingOffline;

    /// <summary>Compact footer pill text for Plan A.</summary>
    public string EverythingPillText => _isStartingEverything
        ? "正在启动 Everything…"
        : (_service.CanLaunchEverything ? "Everything 未运行 · 一键启动" : "Everything 未安装 · 去下载");

    /// <summary>Primary CTA label inside the empty state for Plan C.</summary>
    public string EverythingCtaButtonText => _isStartingEverything
        ? "正在启动 Everything…"
        : (_service.CanLaunchEverything ? "一键启动 Everything" : "前往下载 Everything");

    /// <summary>Footer visibility: shown whenever results, empty state, undo toast, or Everything pill needs space.</summary>
    public bool ShowFooter => ShowBody || HasToast || ShowEverythingPill;

    /// <summary>Temporary status/undo toast displayed on the left side of the footer.</summary>
    public string? ToastMessage
    {
        get => _toastMessage;
        private set
        {
            if (_toastMessage == value)
            {
                return;
            }

            _toastMessage = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasToast));
            NotifyEverythingChanged();
            NotifyDisplayStateChanged();
        }
    }

    public bool HasToast => !string.IsNullOrEmpty(_toastMessage);

    public bool CanUndo => _undoAction is not null;

    /// <summary>Secondary guidance text for the empty state.</summary>
    public string EmptyHint
    {
        get
        {
            if (!_settings.SearchFiles)
            {
                return "本地文件搜索当前已关闭，可在设置中开启";
            }

            if (IsEverythingOffline)
            {
                return _service.CanLaunchEverything
                    ? "未检测到运行中的 Everything，当前仅搜索应用程序；启动后即可检索全盘文件"
                    : "未检测到 Everything，安装并运行后即可极速检索全盘文件";
            }

            return "试试更换关键词，或输入中文拼音首字母检索";
        }
    }

    /// <summary>
    /// A message that is shown above the search box, for example when the shortcut is
    /// already used by another program.
    /// </summary>
    public string? Notice
    {
        get => _notice;
        set
        {
            if (_notice == value)
            {
                return;
            }

            _notice = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasNotice));
        }
    }

    /// <summary>True when a newer GitHub Release was detected in the background.</summary>
    public bool HasUpdateAvailable => !string.IsNullOrEmpty(_availableUpdateTag);

    /// <summary>Tooltip for the Settings gear icon on the search header.</summary>
    public string SettingsTooltip => HasUpdateAvailable
        ? $"发现新版本 {_availableUpdateTag}，点击打开设置更新"
        : "打开设置";

    public void SetAvailableUpdate(string? tagName)
    {
        if (_availableUpdateTag == tagName)
        {
            return;
        }

        _availableUpdateTag = tagName;
        OnPropertyChanged(nameof(HasUpdateAvailable));
        OnPropertyChanged(nameof(SettingsTooltip));
    }

    /// <summary>True when a notice should be displayed.</summary>
    public bool HasNotice => !string.IsNullOrEmpty(_notice);

    /// <summary>Shows a message above the search box.</summary>
    public void ShowNotice(string? message)
    {
        Notice = string.IsNullOrWhiteSpace(message) ? null : message;
    }

    /// <summary>The search text.</summary>
    public string Query
    {
        get => _query;
        set
        {
            if (_query == value)
            {
                return;
            }

            _query = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasQuery));
            NotifyDisplayStateChanged();
            _ = SearchAsync();
        }
    }

    /// <summary>Clears the current search query.</summary>
    public void ClearQuery() => Query = string.Empty;

    /// <summary>The currently selected row, if any.</summary>
    public RowViewModel? SelectedRow =>
        _selectedIndex >= 0 && _selectedIndex < FlatRows.Count ? FlatRows[_selectedIndex] : null;

    /// <summary>Index of the selected row.</summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            var clamped = FlatRows.Count == 0 ? -1 : Math.Clamp(value, -1, FlatRows.Count - 1);
            if (_selectedIndex == clamped)
            {
                return;
            }

            var old = _selectedIndex;
            _selectedIndex = clamped;

            if (old >= 0 && old < FlatRows.Count)
            {
                FlatRows[old].IsSelected = false;
            }

            if (clamped >= 0 && clamped < FlatRows.Count)
            {
                FlatRows[clamped].IsSelected = true;
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedRow));
        }
    }

    /// <summary>Raised when the user activates a result.</summary>
    public event Action<SearchItem>? ItemActivated;

    /// <summary>Moves the selection up or down with wrap-around.</summary>
    public void MoveSelection(int offset)
    {
        var count = FlatRows.Count;
        if (count == 0)
        {
            return;
        }

        var next = _selectedIndex < 0
            ? (offset > 0 ? 0 : count - 1)
            : ((_selectedIndex + offset) % count + count) % count;

        SelectedIndex = next;
    }

    /// <summary>Activates the currently selected row.</summary>
    public void ActivateSelected()
    {
        if (_selectedIndex >= 0 && _selectedIndex < FlatRows.Count)
        {
            Activate(FlatRows[_selectedIndex]);
        }
        else if (FlatRows.Count > 0)
        {
            Activate(FlatRows[0]);
        }
    }

    /// <summary>Activates a row.</summary>
    public void Activate(RowViewModel row)
    {
        if (row.Item is not null)
        {
            ItemActivated?.Invoke(row.Item);
        }
    }

    /// <summary>Syncs the Everything running status from <see cref="SearchService"/>.</summary>
    public void SyncEverythingStatus(bool probed = true)
    {
        if (probed)
        {
            _hasProbedEverything = true;
        }

        _isEverythingRunning = _service.IsEverythingRunning;
        NotifyEverythingChanged();
    }

    /// <summary>Probes Everything asynchronously and refreshes footer/empty-state prompts.</summary>
    public async Task RefreshEverythingStatusAsync()
    {
        try
        {
            var running = await _service.ProbeEverythingAsync().ConfigureAwait(true);
            _hasProbedEverything = true;
            _isEverythingRunning = running;
            NotifyEverythingChanged();
        }
        catch (Exception)
        {
            // Keep existing status.
        }
    }

    /// <summary>Launches local Everything silently and re-runs the current search once connected.</summary>
    public async Task LaunchEverythingAsync()
    {
        if (_isStartingEverything)
        {
            return;
        }

        if (!_service.CanLaunchEverything)
        {
            Launcher.Open(EverythingDownloadUrl);
            ShowToast("已打开 Everything 官网下载页", undo: null, durationMs: 3500);
            return;
        }

        IsStartingEverything = true;
        try
        {
            var running = await _service.StartEverythingAndWaitAsync().ConfigureAwait(true);
            _hasProbedEverything = true;
            _isEverythingRunning = running;
            NotifyEverythingChanged();

            if (running)
            {
                ShowToast("已启动 Everything，正在刷新结果", undo: null, durationMs: 2800);
                await SearchAsync(immediate: true).ConfigureAwait(true);
            }
            else
            {
                ShowToast("正在后台启动 Everything，请稍候重试", undo: null, durationMs: 4000);
            }
        }
        catch (Exception)
        {
            ShowToast("未能启动 Everything，请手动打开", undo: null, durationMs: 4000);
        }
        finally
        {
            IsStartingEverything = false;
        }
    }

    /// <summary>Enters inline confirmation state for clearing a Frequent or Recent section.</summary>
    public void RequestClearSection(SectionViewModel section)
    {
        if (!section.CanClear)
        {
            return;
        }

        foreach (var item in Sections)
        {
            item.IsConfirmingClear = ReferenceEquals(item, section);
        }
    }

    /// <summary>Cancels inline clear confirmation on a section.</summary>
    public void CancelClearSection(SectionViewModel section)
    {
        section.IsConfirmingClear = false;
    }

    /// <summary>Confirms clearing all entries in a Frequent or Recent section with undo support.</summary>
    public void ConfirmClearSection(SectionViewModel section)
    {
        section.IsConfirmingClear = false;

        if (section.Kind == SearchSectionKind.Frequent)
        {
            var count = section.Rows.Count;
            var snapshot = _service.Recent.Usage.ClearAll();
            ShowToast($"已清空「常用」（{count} 项）", () => _service.Recent.Usage.Restore(snapshot));
            _ = SearchAsync(immediate: true);
        }
        else if (section.Kind == SearchSectionKind.Recent)
        {
            var count = section.Rows.Count;
            var snapshot = _service.Recent.ClearAll();
            ShowToast($"已清空「最近使用」（{count} 项）", () => _service.Recent.Restore(snapshot));
            _ = SearchAsync(immediate: true);
        }
    }

    /// <summary>Removes a single item from Frequent or Recent with undo support.</summary>
    public void RemoveRow(RowViewModel row)
    {
        var target = row.Item?.Target;
        if (string.IsNullOrWhiteSpace(target))
        {
            return;
        }

        if (row.SectionKind == SearchSectionKind.Frequent)
        {
            var previousCount = _service.Recent.Usage.Remove(target);
            if (previousCount > 0)
            {
                ShowToast($"已移出「{row.Title}」", () => _service.Recent.Usage.SetCount(target, previousCount));
                _ = SearchAsync(immediate: true);
            }
        }
        else if (row.SectionKind == SearchSectionKind.Recent)
        {
            var snapshot = _service.Recent.Remove(target);
            ShowToast($"已移除「{row.Title}」", () => _service.Recent.Restore(snapshot));
            _ = SearchAsync(immediate: true);
        }
    }

    /// <summary>Clears both Frequent and Recent records (called from Settings).</summary>
    public void ClearAllHistory()
    {
        _service.Recent.Usage.ClearAll();
        _service.Recent.ClearAll();
        DismissToast();
        _ = SearchAsync(immediate: true);
    }

    /// <summary>Restores the last cleared/removed record or section.</summary>
    public void PerformUndo()
    {
        var action = _undoAction;
        if (action is null)
        {
            return;
        }

        DismissToast();
        action();
        _ = SearchAsync(immediate: true);
    }

    /// <summary>Runs a search for the current query.</summary>
    public async Task SearchAsync(bool immediate = false)
    {
        _cancellation?.Cancel();
        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;

        var query = _query;

        try
        {
            if (!immediate)
            {
                await Task.Delay(90, token).ConfigureAwait(true);
            }

            IsBusy = true;

            var sections = await _service.SearchAsync(query, _settings.SearchFiles, _settings.ShowRecent, token).ConfigureAwait(true);

            if (token.IsCancellationRequested)
            {
                return;
            }

            if (_settings.SearchFiles && !string.IsNullOrWhiteSpace(query))
            {
                _hasProbedEverything = true;
                _isEverythingRunning = _service.IsEverythingRunning;
            }

            var candidates = sections
                .SelectMany(section => section.Results)
                .Select(result => result.Candidate)
                .ToList();

            IconBitmap?[] icons = [];
            if (candidates.Count > 0)
            {
                icons = await Task.Run(
                    () => candidates.Select(candidate => IconExtractor.Extract(candidate.Item.IconPath, 32)).ToArray(),
                    token).ConfigureAwait(true);
            }

            if (token.IsCancellationRequested)
            {
                return;
            }

            Apply(sections, icons);
        }
        catch (OperationCanceledException)
        {
            // A newer search replaced this one.
        }
        catch (Exception)
        {
            Status = "搜索出错";
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsBusy = false;
                NotifyEverythingChanged();
            }
        }
    }

    private void ShowToast(string message, Action? undo, int durationMs = 6000)
    {
        _toastCancellation?.Cancel();
        _toastCancellation = new CancellationTokenSource();
        var token = _toastCancellation.Token;

        _undoAction = undo;
        OnPropertyChanged(nameof(CanUndo));
        ToastMessage = message;

        _ = AutoDismissToastAsync(durationMs, token);
    }

    private async Task AutoDismissToastAsync(int durationMs, CancellationToken token)
    {
        try
        {
            await Task.Delay(durationMs, token).ConfigureAwait(true);
            if (!token.IsCancellationRequested)
            {
                DismissToast();
            }
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer toast or undone manually.
        }
    }

    private void DismissToast()
    {
        _toastCancellation?.Cancel();
        _undoAction = null;
        OnPropertyChanged(nameof(CanUndo));
        ToastMessage = null;
    }

    private void Apply(IReadOnlyList<SearchSection> sections, IconBitmap?[] icons)
    {
        Sections.Clear();
        FlatRows.Clear();

        var index = 0;
        foreach (var section in sections)
        {
            var rows = new List<RowViewModel>(section.Results.Count);

            foreach (var result in section.Results)
            {
                var icon = index < icons.Length ? icons[index] : null;
                index++;

                rows.Add(new RowViewModel
                {
                    Title = result.Candidate.Item.Title,
                    Subtitle = result.Candidate.Item.Subtitle,
                    KindText = KindText(result.Candidate.Item.Kind),
                    Icon = icon is null ? null : IconFactory.Create(icon),
                    Item = result.Candidate.Item,
                    SectionKind = section.Kind,
                    MatchPositions = result.Positions,
                });
            }

            if (rows.Count > 0)
            {
                Sections.Add(new SectionViewModel
                {
                    Title = section.Title,
                    Kind = section.Kind,
                    Rows = rows,
                });

                foreach (var row in rows)
                {
                    FlatRows.Add(row);
                }
            }
        }

        if (FlatRows.Count > 0)
        {
            _selectedIndex = 0;
            FlatRows[0].IsSelected = true;
        }
        else
        {
            _selectedIndex = -1;
        }

        OnPropertyChanged(nameof(SelectedIndex));
        OnPropertyChanged(nameof(SelectedRow));
        OnPropertyChanged(nameof(EmptyHint));
        NotifyEverythingChanged();
        NotifyDisplayStateChanged();

        Status = FlatRows.Count == 0
            ? (_settings.SearchFiles ? "没有匹配的结果" : "没有匹配的结果（文件搜索已关闭）")
            : $"共 {FlatRows.Count} 个结果";
    }

    private void NotifyDisplayStateChanged()
    {
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(ShowBody));
        OnPropertyChanged(nameof(ShowEverythingEmptyCta));
        OnPropertyChanged(nameof(ShowEverythingDivider));
        OnPropertyChanged(nameof(ShowFooter));
    }

    private void NotifyEverythingChanged()
    {
        OnPropertyChanged(nameof(IsEverythingOffline));
        OnPropertyChanged(nameof(ShowEverythingPill));
        OnPropertyChanged(nameof(ShowEverythingDivider));
        OnPropertyChanged(nameof(ShowEverythingEmptyCta));
        OnPropertyChanged(nameof(EverythingPillText));
        OnPropertyChanged(nameof(EverythingCtaButtonText));
        OnPropertyChanged(nameof(EmptyHint));
        OnPropertyChanged(nameof(ShowFooter));
    }

    private static string? KindText(SearchItemKind kind) => kind switch
    {
        SearchItemKind.Application => "应用程序",
        SearchItemKind.Folder => "文件夹",
        SearchItemKind.File => "文件",
        SearchItemKind.Recent => "最近",
        _ => null,
    };
}
