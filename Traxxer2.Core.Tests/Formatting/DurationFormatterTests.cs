using System.Globalization;
using Traxxer2.Core.Formatting;

namespace Traxxer2.Core.Tests.Formatting;

[TestClass]
public class DurationFormatterTests
{
    static readonly CultureInfo UsCulture = CultureInfo.GetCultureInfo("en-US");
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void Format_Zero_MatchesOriginalInitialLabel()
    {
        Assert.AreEqual("00:00:00", DurationFormatter.Format(TimeSpan.Zero));
    }

    [TestMethod]
    public void Format_HoursMinutesSeconds_AreZeroPadded()
    {
        Assert.AreEqual("01:02:03", DurationFormatter.Format(new TimeSpan(1, 2, 3)));
    }

    [TestMethod]
    public void Format_FractionalSeconds_AreTruncated()
    {
        Assert.AreEqual("00:00:01", DurationFormatter.Format(TimeSpan.FromMilliseconds(1999)));
    }

    [TestMethod]
    public void Format_MoreThanTwentyFourHours_WrapsHours()
    {
        // Pins the original app behavior (hh wraps at 24 h). Change deliberately if multi-day walks matter.
        Assert.AreEqual("01:00:00", DurationFormatter.Format(TimeSpan.FromHours(25)));
    }

    [TestMethod]
    public void FormatApproximate_UnderAMinute_ShowsLessThanOneMinute()
    {
        Assert.AreEqual("< 1 min", DurationFormatter.FormatApproximate(TimeSpan.Zero));
        Assert.AreEqual("< 1 min", DurationFormatter.FormatApproximate(TimeSpan.FromSeconds(59)));
    }

    [TestMethod]
    public void FormatApproximate_Minutes_AreRoundedToTheNearest()
    {
        Assert.AreEqual("1 min", DurationFormatter.FormatApproximate(TimeSpan.FromSeconds(60)));
        Assert.AreEqual("17 min", DurationFormatter.FormatApproximate(TimeSpan.FromMinutes(17).Add(TimeSpan.FromSeconds(20))));
        Assert.AreEqual("18 min", DurationFormatter.FormatApproximate(TimeSpan.FromMinutes(17).Add(TimeSpan.FromSeconds(40))));
        Assert.AreEqual("59 min", DurationFormatter.FormatApproximate(TimeSpan.FromMinutes(59)));
    }

    [TestMethod]
    public void FormatApproximate_AnHourOrMore_ShowsHoursAndPaddedMinutes()
    {
        Assert.AreEqual("1 h 00 min", DurationFormatter.FormatApproximate(TimeSpan.FromHours(1)));
        Assert.AreEqual("1 h 05 min", DurationFormatter.FormatApproximate(TimeSpan.FromMinutes(65)));
        Assert.AreEqual("2 h 30 min", DurationFormatter.FormatApproximate(new TimeSpan(2, 30, 10)));
    }

    [TestMethod]
    public void FormatApproximate_JustUnderAnHour_RoundsUpToTheHour()
    {
        Assert.AreEqual("1 h 00 min", DurationFormatter.FormatApproximate(new TimeSpan(0, 59, 40)));
    }

    [TestMethod]
    public void FormatApproximate_MoreThanTwentyFourHours_DoesNotWrap()
    {
        Assert.AreEqual("25 h 00 min", DurationFormatter.FormatApproximate(TimeSpan.FromHours(25)));
    }

    [TestMethod]
    public void FormatArrivalTime_FormatsUsingCultureShortTimePattern()
    {
        var morning = new DateTimeOffset(2025, 1, 15, 8, 34, 0, TimeSpan.Zero);
        var afternoon = new DateTimeOffset(2025, 1, 15, 13, 5, 0, TimeSpan.Zero);

        Assert.AreEqual("8:34 AM", DurationFormatter.FormatArrivalTime(morning, UsCulture));
        Assert.AreEqual("1:05 PM", DurationFormatter.FormatArrivalTime(afternoon, UsCulture));
        Assert.AreEqual("08:34", DurationFormatter.FormatArrivalTime(morning, Invariant));
        Assert.AreEqual("13:05", DurationFormatter.FormatArrivalTime(afternoon, Invariant));
    }

    [TestMethod]
    public void FormatArrivalTime_RoundsToNearestMinute()
    {
        var beforeHalf = new DateTimeOffset(2025, 1, 15, 8, 34, 29, TimeSpan.Zero);
        var atHalf = new DateTimeOffset(2025, 1, 15, 8, 34, 30, TimeSpan.Zero);
        var afterHalf = new DateTimeOffset(2025, 1, 15, 8, 34, 44, TimeSpan.Zero);

        Assert.AreEqual("8:34 AM", DurationFormatter.FormatArrivalTime(beforeHalf, UsCulture));
        Assert.AreEqual("8:35 AM", DurationFormatter.FormatArrivalTime(atHalf, UsCulture));
        Assert.AreEqual("8:35 AM", DurationFormatter.FormatArrivalTime(afterHalf, UsCulture));
    }

    [TestMethod]
    public void FormatArrivalTime_MidnightRollover_RoundsIntoNextDay()
    {
        var justBeforeMidnight = new DateTimeOffset(2025, 1, 15, 23, 59, 30, TimeSpan.Zero);

        Assert.AreEqual("12:00 AM", DurationFormatter.FormatArrivalTime(justBeforeMidnight, UsCulture));
        Assert.AreEqual("00:00", DurationFormatter.FormatArrivalTime(justBeforeMidnight, Invariant));
    }
}
