using Traxxer2.Core.History;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.History;

[TestClass]
public class WalkCalendarSummaryTests
{
    static WalkHistoryRow Row(int year, int month, int day, double meters) =>
        WalkHistoryRow.From(WalkListEntry.From(
            WalkBuilder.Create(distanceMeters: meters, startedAt: new DateTimeOffset(year, month, day, 9, 0, 0, TimeSpan.Zero))));

    static WalkCalendarSummary Summarize(IEnumerable<WalkHistoryRow> walks, int year, int month, DateOnly today) =>
        WalkCalendarSummary.Create(WalkCalendarBuilder.Build(walks, year, month, DayOfWeek.Sunday), year, month, today);

    [TestMethod]
    public void Create_PastMonth_UsesEveryDayOfTheMonth()
    {
        var summary = Summarize([Row(2025, 1, 10, 3100)], 2025, 1, new DateOnly(2025, 3, 20));

        Assert.AreEqual(31, summary.ElapsedDays);
        Assert.AreEqual(3100, summary.TotalMeters);
        Assert.AreEqual(100, summary.AverageMetersPerDay);
    }

    [TestMethod]
    public void Create_CurrentMonth_UsesDaysUpToAndIncludingToday()
    {
        var summary = Summarize([Row(2025, 3, 1, 500), Row(2025, 3, 20, 1500)], 2025, 3, new DateOnly(2025, 3, 20));

        Assert.AreEqual(20, summary.ElapsedDays);
        Assert.AreEqual(2000, summary.TotalMeters);
        Assert.AreEqual(100, summary.AverageMetersPerDay);
    }

    [TestMethod]
    public void Create_FirstDayOfCurrentMonth_UsesOneDay()
    {
        var summary = Summarize([Row(2025, 3, 1, 800)], 2025, 3, new DateOnly(2025, 3, 1));

        Assert.AreEqual(1, summary.ElapsedDays);
        Assert.AreEqual(800, summary.AverageMetersPerDay);
    }

    [TestMethod]
    public void Create_FutureMonth_HasNoElapsedDays()
    {
        var summary = Summarize([], 2025, 4, new DateOnly(2025, 3, 31));

        Assert.IsFalse(summary.HasElapsedDays);
        Assert.AreEqual(0, summary.ElapsedDays);
        Assert.AreEqual(0, summary.AverageMetersPerDay);
    }

    [TestMethod]
    public void Create_IgnoresPaddingDaysOfNeighbouringMonths()
    {
        // With Sunday-first weeks, March 2025 is padded with 23 February at the start and 1-5 April at the end.
        var walks = new[] { Row(2025, 2, 23, 9000), Row(2025, 3, 10, 1000), Row(2025, 4, 1, 9000) };

        var summary = Summarize(walks, 2025, 3, new DateOnly(2025, 6, 1));

        Assert.AreEqual(1000, summary.TotalMeters);
        Assert.AreEqual(31, summary.ElapsedDays);
    }

    [TestMethod]
    public void Create_DaysWithoutWalksStillCount()
    {
        var summary = Summarize([Row(2025, 6, 15, 3000)], 2025, 6, new DateOnly(2025, 6, 30));

        Assert.AreEqual(30, summary.ElapsedDays);
        Assert.AreEqual(100, summary.AverageMetersPerDay);
    }
}
