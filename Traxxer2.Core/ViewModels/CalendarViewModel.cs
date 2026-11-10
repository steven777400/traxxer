using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Traxxer2.Core.Formatting;
using Traxxer2.Core.History;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.ViewModels;

/// <summary>One day cell of the history calendar.</summary>
public sealed class CalendarDayCell
{
    public CalendarDayCell(WalkCalendarDay day, bool isToday, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(day);

        Date = day.Date;
        IsInMonth = day.IsInMonth;
        IsToday = isToday;
        WalkCount = day.WalkCount;
        TotalMeters = day.TotalMeters;
        ShadeLevel = day.ShadeLevel;
        DayNumber = day.Date.Day.ToString(provider);
        DistanceText = day.WalkCount > 0
            ? DistanceFormatter.Format(day.TotalMeters, TrackingStatusFormatter.DisplayUnit, provider)
            : string.Empty;
        Description = day.WalkCount > 0
            ? $"{day.Date.ToString("D", provider)}, {WalkHistoryFormatter.FormatGroupSummary(day.WalkCount, day.TotalMeters, provider)}"
            : $"{day.Date.ToString("D", provider)}, no walks";
    }

    public DateOnly Date { get; }

    public bool IsInMonth { get; }

    public bool IsToday { get; }

    public int WalkCount { get; }

    public bool HasWalks => WalkCount > 0;

    public double TotalMeters { get; }

    /// <summary>0 when nothing was walked, otherwise 1 to <see cref="WalkCalendarBuilder.MaxShadeLevel"/>.</summary>
    public int ShadeLevel { get; }

    public string DayNumber { get; }

    /// <summary>The day's total distance, e.g. "1.25 mi", or empty when nothing was walked.</summary>
    public string DistanceText { get; }

    /// <summary>The cell as one sentence, for screen readers.</summary>
    public string Description { get; }
}

/// <summary>
/// A monthly calendar of the saved walks, with the total distance per day. Weeks start on the current culture's first
/// day of the week. The month is changed with <see cref="PreviousMonthCommand"/> / <see cref="NextMonthCommand"/> or by
/// picking a month (<see cref="SelectedMonthIndex"/>) and year (<see cref="SelectedYear"/>).
/// </summary>
public sealed partial class CalendarViewModel : ObservableObject
{
    readonly Func<IReadOnlyCollection<WalkHistoryRow>> _walks;
    readonly TimeProvider _time;
    bool _updating;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MonthTitle))]
    int _selectedYear;

    /// <summary>The shown month, 0 for January.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MonthTitle))]
    int _selectedMonthIndex;

    /// <summary>False for a month that has not started yet, where there is no summary to show.</summary>
    [ObservableProperty]
    bool _hasSummary;

    /// <summary>The shown month's total distance, e.g. "12.34 mi".</summary>
    [ObservableProperty]
    string _totalDistanceText = string.Empty;

    /// <summary>
    /// The shown month's average distance per day, over the days that have happened so far, e.g. "0.62 mi".
    /// </summary>
    [ObservableProperty]
    string _averageDistanceText = string.Empty;

    public CalendarViewModel(Func<IReadOnlyCollection<WalkHistoryRow>> walks, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(walks);

        _walks = walks;
        _time = time ?? TimeProvider.System;

        var format = CultureInfo.CurrentCulture.DateTimeFormat;
        FirstDayOfWeek = format.FirstDayOfWeek;
        MonthNames = Enumerable.Range(0, 12).Select(i => format.GetMonthName(i + 1)).ToArray();
        WeekdayHeaders = Enumerable.Range(0, 7)
            .Select(i => format.GetShortestDayName((DayOfWeek)(((int)FirstDayOfWeek + i) % 7)))
            .ToArray();

        var today = Today;
        _selectedYear = today.Year;
        _selectedMonthIndex = today.Month - 1;
    }

    public DayOfWeek FirstDayOfWeek { get; }

    public IReadOnlyList<string> MonthNames { get; }

    /// <summary>Short weekday names in display order, starting with <see cref="FirstDayOfWeek"/>.</summary>
    public IReadOnlyList<string> WeekdayHeaders { get; }

    /// <summary>The years that have walks plus the current year, newest first.</summary>
    public ObservableCollection<int> Years { get; } = [];

    /// <summary>Whole weeks covering the shown month, in display order.</summary>
    public ObservableCollection<CalendarDayCell> Days { get; } = [];

    public int Month => SelectedMonthIndex + 1;

    public string MonthTitle => new DateTime(SelectedYear, Month, 1).ToString("Y", CultureInfo.CurrentCulture);

    DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    /// <summary>Shows the current month.</summary>
    public void ShowCurrentMonth()
    {
        var today = Today;
        ShowMonth(today.Year, today.Month);
    }

    public void ShowMonth(int year, int month)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(month, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(month, 12);

        _updating = true;
        try
        {
            SelectedYear = year;
            SelectedMonthIndex = month - 1;
        }
        finally
        {
            _updating = false;
        }

        Refresh();
    }

    [RelayCommand]
    void PreviousMonth()
    {
        var date = new DateOnly(SelectedYear, Month, 1).AddMonths(-1);
        ShowMonth(date.Year, date.Month);
    }

    [RelayCommand]
    void NextMonth()
    {
        var date = new DateOnly(SelectedYear, Month, 1).AddMonths(1);
        ShowMonth(date.Year, date.Month);
    }

    partial void OnSelectedYearChanged(int oldValue, int newValue)
    {
        // A picker may clear its selection when its items change; keep the year that was shown.
        if (newValue is < 1 or > 9999)
        {
            SelectedYear = oldValue is >= 1 and <= 9999 ? oldValue : Today.Year;
            return;
        }

        if (!_updating)
            Refresh();
    }

    partial void OnSelectedMonthIndexChanged(int oldValue, int newValue)
    {
        // A picker clears its selection (-1) when its items change; keep the month that was shown.
        if (newValue is < 0 or > 11)
        {
            SelectedMonthIndex = oldValue is >= 0 and <= 11 ? oldValue : 0;
            return;
        }

        if (!_updating)
            Refresh();
    }

    /// <summary>Rebuilds the years and day cells, e.g. after the walks changed.</summary>
    public void Refresh()
    {
        var walks = _walks();
        var today = Today;

        var years = WalkCalendarBuilder.AvailableYears(walks, today.Year);
        if (!years.Contains(SelectedYear))
            years = [.. years.Append(SelectedYear).OrderDescending()];

        if (!years.SequenceEqual(Years))
        {
            var year = SelectedYear;
            _updating = true;
            try
            {
                Years.Clear();
                foreach (var item in years)
                    Years.Add(item);
                SelectedYear = year;
            }
            finally
            {
                _updating = false;
            }

            // Re-raise so a picker bound to the replaced items shows the selection again.
            OnPropertyChanged(nameof(SelectedYear));
        }

        var calendarDays = WalkCalendarBuilder.Build(walks, SelectedYear, Month, FirstDayOfWeek);

        Days.Clear();
        foreach (var day in calendarDays)
            Days.Add(new CalendarDayCell(day, day.Date == today));

        UpdateSummary(WalkCalendarSummary.Create(calendarDays, SelectedYear, Month, today));
    }

    void UpdateSummary(WalkCalendarSummary summary)
    {
        HasSummary = summary.HasElapsedDays;
        TotalDistanceText = DistanceFormatter.Format(summary.TotalMeters, TrackingStatusFormatter.DisplayUnit);
        AverageDistanceText = DistanceFormatter.Format(summary.AverageMetersPerDay, TrackingStatusFormatter.DisplayUnit);
    }
}
