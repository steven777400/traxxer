using Traxxer2.Core.Formatting;

namespace Traxxer2.Core.Tests.Formatting;

[TestClass]
public class DurationFormatterTests
{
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
}
