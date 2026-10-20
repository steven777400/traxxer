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
}
