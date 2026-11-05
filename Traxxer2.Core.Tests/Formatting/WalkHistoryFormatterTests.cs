using System.Globalization;
using Traxxer2.Core.Formatting;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Formatting;

[TestClass]
public class WalkHistoryFormatterTests
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void FormatDate_ShowsTheDateAndTheTime()
    {
        // 2025-01-15 08:30 at UTC-5, a Wednesday.
        var text = WalkHistoryFormatter.FormatDate(WalkBuilder.StartedAt, Invariant);

        Assert.AreEqual("Wed, Jan 15, 2025 · 08:30", text);
    }

    [TestMethod]
    public void FormatDate_ShowsTheWallClockTimeWhereTheWalkWasRecorded()
    {
        // 07:05 at UTC+9 is 22:05 the previous day in UTC; the recorded wall-clock time and date are what the user saw.
        var startedAt = new DateTimeOffset(2025, 3, 2, 7, 5, 0, TimeSpan.FromHours(9));

        var text = WalkHistoryFormatter.FormatDate(startedAt, Invariant);

        Assert.AreEqual("Sun, Mar 2, 2025 · 07:05", text);
    }

    [TestMethod]
    public void FormatDate_UsesTheSuppliedCulture()
    {
        var culture = (CultureInfo)Invariant.Clone();
        culture.DateTimeFormat.ShortTimePattern = "h:mm tt";

        var text = WalkHistoryFormatter.FormatDate(WalkBuilder.StartedAt, culture);

        Assert.AreEqual("Wed, Jan 15, 2025 · 8:30 AM", text);
    }

    [TestMethod]
    public void Describe_ReadsOutTheDateTimeDurationAndDistance()
    {
        var walk = WalkListEntry.From(WalkBuilder.Create(distanceMeters: 1609.344));

        var text = WalkHistoryFormatter.Describe(walk, Invariant);

        Assert.AreEqual("Wednesday, 15 January 2025, 08:30, 00:12:34, 1.00 mi", text);
    }

    [TestMethod]
    public void Describe_NullWalk_Throws() =>
        Assert.Throws<ArgumentNullException>(() => WalkHistoryFormatter.Describe(null!));

    [TestMethod]
    public void SectionHeadings_AreFormatted()
    {
        Assert.AreEqual("2025", WalkHistoryFormatter.FormatYear(2025, Invariant));
        Assert.AreEqual("March", WalkHistoryFormatter.FormatMonth(2025, 3, Invariant));
        Assert.AreEqual("Sat, Mar 1", WalkHistoryFormatter.FormatDay(2025, 3, 1, Invariant));
    }

    [TestMethod]
    public void FormatGroupSummary_CountsWalksAndDistance()
    {
        Assert.AreEqual("1 walk · 1.00 mi", WalkHistoryFormatter.FormatGroupSummary(1, 1609.344, Invariant));
        Assert.AreEqual("3 walks · 2.00 mi", WalkHistoryFormatter.FormatGroupSummary(3, 3218.688, Invariant));
    }

    [TestMethod]
    public void FormatDistanceAway_ZeroIsHere()
    {
        Assert.AreEqual("Here", WalkHistoryFormatter.FormatDistanceAway(0, Invariant));
        Assert.AreEqual("1.00 mi away", WalkHistoryFormatter.FormatDistanceAway(1609.344, Invariant));
    }
}
