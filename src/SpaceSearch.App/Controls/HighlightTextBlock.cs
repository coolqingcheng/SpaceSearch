using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace SpaceSearch.App.Controls;

/// <summary>
/// A text block that paints the matched characters of a search result in a different
/// colour, the way the macOS Spotlight highlights the matching letters.
/// </summary>
public sealed class HighlightTextBlock : TextBlock
{
    /// <summary>The text that is displayed.</summary>
    public static readonly StyledProperty<string?> SourceTextProperty =
        AvaloniaProperty.Register<HighlightTextBlock, string?>(nameof(SourceText), string.Empty);

    /// <summary>The indexes of the characters that matched the query.</summary>
    public static readonly StyledProperty<int[]?> HighlightsProperty =
        AvaloniaProperty.Register<HighlightTextBlock, int[]?>(nameof(Highlights));

    /// <summary>The brush that is used for the matching characters.</summary>
    public static readonly StyledProperty<IBrush?> HighlightBrushProperty =
        AvaloniaProperty.Register<HighlightTextBlock, IBrush?>(nameof(HighlightBrush));

    private bool _rebuilding;

    /// <summary>The text that is displayed.</summary>
    public string? SourceText
    {
        get => GetValue(SourceTextProperty);
        set => SetValue(SourceTextProperty, value);
    }

    /// <summary>The indexes of the characters that matched the query.</summary>
    public int[]? Highlights
    {
        get => GetValue(HighlightsProperty);
        set => SetValue(HighlightsProperty, value);
    }

    /// <summary>The brush that is used for the matching characters.</summary>
    public IBrush? HighlightBrush
    {
        get => GetValue(HighlightBrushProperty);
        set => SetValue(HighlightBrushProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == SourceTextProperty ||
            change.Property == HighlightsProperty ||
            change.Property == HighlightBrushProperty)
        {
            Rebuild();
        }
    }

    private void Rebuild()
    {
        if (_rebuilding)
        {
            return;
        }

        _rebuilding = true;

        try
        {
            var text = SourceText ?? string.Empty;
            var highlights = Highlights;
            var brush = HighlightBrush;
            var inlines = Inlines;

            if (inlines is null)
            {
                return;
            }

            inlines.Clear();

            if (highlights is null || highlights.Length == 0 || text.Length == 0)
            {
                inlines.Add(new Run(text));
                return;
            }

            var marked = new HashSet<int>(highlights);
            var builder = new StringBuilder();
            var inHighlight = false;

            for (var index = 0; index < text.Length; index++)
            {
                var hit = marked.Contains(index);
                if (hit != inHighlight)
                {
                    AddRun(inlines, builder.ToString(), inHighlight, brush);
                    builder.Clear();
                    inHighlight = hit;
                }

                builder.Append(text[index]);
            }

            AddRun(inlines, builder.ToString(), inHighlight, brush);
        }
        finally
        {
            _rebuilding = false;
        }
    }

    private void AddRun(InlineCollection inlines, string text, bool highlighted, IBrush? brush)
    {
        if (text.Length == 0)
        {
            return;
        }

        var run = new Run(text);
        if (highlighted && brush is not null)
        {
            run.Foreground = brush;
            run.FontWeight = FontWeight.SemiBold;
        }

        inlines.Add(run);
    }
}
