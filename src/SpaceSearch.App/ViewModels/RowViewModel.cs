using Avalonia.Media;
using Avalonia.Media.Imaging;
using SpaceSearch.Core.Search;

namespace SpaceSearch.App.ViewModels;

/// <summary>One row of the result list.</summary>
public sealed class RowViewModel : ViewModelBase
{
    private static readonly Geometry AppGlyph = StreamGeometry.Parse(
        "M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z");

    private static readonly Geometry FolderGlyph = StreamGeometry.Parse(
        "M3,6 A2,2 0 0,1 5,4 H9.6 L11.6,6.5 H19 A2,2 0 0,1 21,8.5 V18 A2,2 0 0,1 19,20 H5 A2,2 0 0,1 3,18 Z");

    private static readonly Geometry FileGlyph = StreamGeometry.Parse(
        "M6,2 H14 L20,8 V20 A2,2 0 0,1 18,22 H6 A2,2 0 0,1 4,20 V4 A2,2 0 0,1 6,2 Z M13,3.5 V9 H18.5");

    private static readonly Geometry RecentGlyph = StreamGeometry.Parse(
        "M12,2 A10,10 0 1,0 22,12 A10,10 0 0,0 12,2 Z M12,6 V12.5 L16.2,14.8");

    private bool _isSelected;

    public required string Title { get; init; }

    public string? Subtitle { get; init; }

    /// <summary>Short label on the right side, for example "应用程序".</summary>
    public string? KindText { get; init; }

    public Bitmap? Icon { get; init; }

    public SearchItem? Item { get; init; }

    /// <summary>Section this row belongs to, used to enable per-row removal in Frequent / Recent.</summary>
    public SearchSectionKind SectionKind { get; init; } = SearchSectionKind.Applications;

    /// <summary>The indexes of the title characters that matched the query.</summary>
    public int[]? MatchPositions { get; init; }

    public bool HasIcon => Icon is not null;

    public bool ShowFallbackIcon => Icon is null;

    public bool HasSubtitle => !string.IsNullOrWhiteSpace(Subtitle);

    public bool HasKindText => !string.IsNullOrWhiteSpace(KindText);

    public bool CanRemove => SectionKind is SearchSectionKind.Frequent or SearchSectionKind.Recent;

    public string RemoveTooltip => SectionKind == SearchSectionKind.Frequent ? "移出常用" : "从最近使用移除";

    public Geometry FallbackIconData => (Item?.Kind ?? SearchItemKind.File) switch
    {
        SearchItemKind.Application => AppGlyph,
        SearchItemKind.Folder => FolderGlyph,
        SearchItemKind.Recent => RecentGlyph,
        _ => FileGlyph,
    };

    /// <summary>True when the row is the current selection.</summary>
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

/// <summary>A group of results with a heading and optional inline clear confirmation.</summary>
public sealed class SectionViewModel : ViewModelBase
{
    private bool _isConfirmingClear;

    public required string Title { get; init; }

    public SearchSectionKind Kind { get; init; } = SearchSectionKind.Applications;

    public required IReadOnlyList<RowViewModel> Rows { get; init; }

    public bool CanClear => Kind is SearchSectionKind.Frequent or SearchSectionKind.Recent;

    public bool IsConfirmingClear
    {
        get => _isConfirmingClear;
        set
        {
            if (_isConfirmingClear == value)
            {
                return;
            }

            _isConfirmingClear = value;
            OnPropertyChanged();
        }
    }
}
