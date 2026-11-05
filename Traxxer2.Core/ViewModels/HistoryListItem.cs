using CommunityToolkit.Mvvm.ComponentModel;

namespace Traxxer2.Core.ViewModels;

/// <summary>How the history list is organized.</summary>
public enum HistoryGrouping
{
    /// <summary>Sections for year, month and day.</summary>
    Date,

    /// <summary>Sections for places, nearest the map center first.</summary>
    Location,

    /// <summary>A monthly calendar with the distance walked on each day.</summary>
    Calendar,
}

/// <summary>
/// One line of the grouped history list: a section heading or a walk. The list is flat; nesting is expressed by
/// <see cref="Level"/>, and an item's descendants are the items after it with a greater level.
/// </summary>
public abstract class HistoryListItem : ObservableObject
{
    /// <summary>Horizontal space per level of nesting, in device-independent units.</summary>
    public const double IndentPerLevel = 16;

    protected HistoryListItem(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        Level = level;
    }

    /// <summary>How deeply the item is nested; 0 for top-level sections.</summary>
    public int Level { get; }

    /// <summary>How far the item is indented, in device-independent units.</summary>
    public double Indent => Level * IndentPerLevel;
}

/// <summary>A collapsible section heading, e.g. a year, a month, a day or a place.</summary>
public sealed partial class HistoryGroupHeader : HistoryListItem
{
    public HistoryGroupHeader(string key, string title, string summaryText, int level, bool isExpanded)
        : base(level)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(summaryText);

        Key = key;
        Title = title;
        SummaryText = summaryText;
        _isExpanded = isExpanded;
    }

    /// <summary>Identifies the section across rebuilds of the list, e.g. "2025-03" or a place's key.</summary>
    public string Key { get; }

    public string Title { get; }

    /// <summary>E.g. "3 walks · 5.20 mi", or with the distance from the map center for places.</summary>
    public string SummaryText { get; }

    /// <summary>True when the section's contents are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExpanderGlyph))]
    [NotifyPropertyChangedFor(nameof(Description))]
    bool _isExpanded;

    public string ExpanderGlyph => IsExpanded ? "\u25BE" : "\u25B8";

    /// <summary>The heading as one sentence, for screen readers.</summary>
    public string Description => $"{Title}, {SummaryText}, {(IsExpanded ? "expanded" : "collapsed")}";
}

/// <summary>A saved walk inside a section.</summary>
public sealed class HistoryWalkItem : HistoryListItem
{
    public HistoryWalkItem(WalkHistoryRow row, int level)
        : base(level)
    {
        ArgumentNullException.ThrowIfNull(row);
        Row = row;
    }

    public WalkHistoryRow Row { get; }
}
