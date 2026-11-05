using Traxxer2.Core.History;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.History;

[TestClass]
public class WalkCalendarBuilderTests
{
    static WalkHistoryRow Row(int year, int month, int day, double meters = 100) =>
        WalkHistoryRow.From(WalkListEntry.From(
            WalkBuilder.Create(distanceMeters: meters, startedAt: new DateTimeOffset(year, month, day, 9, 0, 0, TimeSpan.Zero))));

    [TestMethod]
    public void Build_SundayStart_PadsToWholeWeeks()
    {
        var days = WalkCalendarBuilder.Build([], 2025, 3, DayOfWeek.Sunday);

        Assert.HasCount(42, days);
        Assert.AreEqual(new DateOnly(2025, 2, 23), days[0].Date);
        Assert.AreEqual(new DateOnly(2025, 4, 5), days[^1].Date);
        Assert.IsFalse(days[0].IsInMonth);
        Assert.IsTrue(days[6].IsInMonth);
        Assert.AreEqual(31, days.Count(day => day.IsInMonth));
    }

    [TestMethod]
    public void Build_MondayStart_PadsToWholeWeeks()
    {
        var days = WalkCalendarBuilder.Build([], 2025, 3, DayOfWeek.Monday);

        Assert.AreEqual(new DateOnly(2025, 2, 24), days[0].Date);
        Assert.AreEqual(new DateOnly(2025, 4, 6), days[^1].Date);
        Assert.AreEqual(DayOfWeek.Monday, days[0].Date.DayOfWeek);
    }

    [TestMethod]
    public void Build_MonthFillingWholeWeeks_HasNoPadding()
    {
        var days = WalkCalendarBuilder.Build([], 2026, 2, DayOfWeek.Sunday);

        Assert.HasCount(28, days);
        Assert.IsTrue(days.All(day => day.IsInMonth));
    }

    [TestMethod]
    public void Build_SumsWalksPerDay_AndShadesRelativeToBusiestDay()
    {
        var days = WalkCalendarBuilder.Build(
            [Row(2025, 3, 5, 1000), Row(2025, 3, 5, 3000), Row(2025, 3, 6, 1000), Row(2025, 3, 7, 2000), Row(2025, 4, 1, 9000)],
            2025, 3, DayOfWeek.Sunday);

        var fifth = days.Single(day => day.Date == new DateOnly(2025, 3, 5));
        Assert.AreEqual(4000, fifth.TotalMeters);
        Assert.AreEqual(2, fifth.WalkCount);
        Assert.AreEqual(4, fifth.ShadeLevel);
        Assert.AreEqual(1, days.Single(day => day.Date == new DateOnly(2025, 3, 6)).ShadeLevel);
        Assert.AreEqual(2, days.Single(day => day.Date == new DateOnly(2025, 3, 7)).ShadeLevel);
        Assert.AreEqual(0, days.Single(day => day.Date == new DateOnly(2025, 3, 8)).ShadeLevel);

        // A padding day from the next month still shows its total, but the busiest in-month day sets the scale.
        var april = days.Single(day => day.Date == new DateOnly(2025, 4, 1));
        Assert.AreEqual(9000, april.TotalMeters);
        Assert.AreEqual(4, april.ShadeLevel);
    }

    [TestMethod]
    public void AvailableYears_IncludesCurrentYear_NewestFirst()
    {
        var years = WalkCalendarBuilder.AvailableYears([Row(2023, 1, 1), Row(2025, 1, 1), Row(2023, 5, 5)], 2026);

        CollectionAssert.AreEqual(new[] { 2026, 2025, 2023 }, years.ToArray());
    }
}
