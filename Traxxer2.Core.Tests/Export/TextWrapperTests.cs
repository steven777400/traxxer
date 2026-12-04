using System.Globalization;
using Traxxer2.Core.Export;

namespace Traxxer2.Core.Tests.Export;

[TestClass]
public class TextWrapperTests
{
    static float FixedWidth(string value) => value.Length * 10f;

    [TestMethod]
    public void Wrap_ShortText_ReturnsSingleTrimmedLine()
    {
        var lines = TextWrapper.Wrap("  Lakeside Park Loop  ", 300f, FixedWidth);

        CollectionAssert.AreEqual(new[] { "Lakeside Park Loop" }, lines.ToArray());
    }

    [TestMethod]
    public void Wrap_EmptyOrWhitespace_ReturnsEmpty()
    {
        Assert.AreEqual(0, TextWrapper.Wrap("", 100f, FixedWidth).Count);
        Assert.AreEqual(0, TextWrapper.Wrap("   \t\r\n  ", 100f, FixedWidth).Count);
    }

    [TestMethod]
    public void Wrap_LongTrackName_WrapsAtWordBoundariesWithoutTruncating()
    {
        const string title = "Northbound Sammamish River Trail → Southbound Marymoor Park Loop";

        var lines = TextWrapper.Wrap(title, 320f, FixedWidth);

        CollectionAssert.AreEqual(
            new[]
            {
                "Northbound Sammamish River Trail",
                "→ Southbound Marymoor Park Loop",
            },
            lines.ToArray());
    }

    [TestMethod]
    public void Wrap_VeryLongTrackName_WrapsAcrossThreeOrMoreLines()
    {
        const string title = "One Two Three Four Five Six Seven Eight Nine Ten";

        var lines = TextWrapper.Wrap(title, 150f, FixedWidth);

        CollectionAssert.AreEqual(
            new[]
            {
                "One Two Three",
                "Four Five Six",
                "Seven Eight",
                "Nine Ten",
            },
            lines.ToArray());
    }

    [TestMethod]
    public void Wrap_ExactWidthFit_StaysOnSameLine()
    {
        var lines = TextWrapper.Wrap("Alpha Beta", 100f, FixedWidth);

        CollectionAssert.AreEqual(new[] { "Alpha Beta" }, lines.ToArray());
    }

    [TestMethod]
    public void Wrap_OverlongUnspacedWord_SplitsToFitAndContinuesWithNextWord()
    {
        var lines = TextWrapper.Wrap("ABCDE Hi", 40f, FixedWidth);

        CollectionAssert.AreEqual(new[] { "ABCD", "E Hi" }, lines.ToArray());
    }

    [TestMethod]
    public void Wrap_OverlongUnspacedWordFollowedByWordThatDoesNotFit_WrapsNextWordToNewLine()
    {
        var lines = TextWrapper.Wrap("ABCDEFG Hi", 30f, FixedWidth);

        CollectionAssert.AreEqual(new[] { "ABC", "DEF", "G", "Hi" }, lines.ToArray());
    }

    [TestMethod]
    public void Wrap_OverlongWordWithSurrogatePairs_NeverSplitsSurrogatePair()
    {
        var lines = TextWrapper.Wrap("🌲🌲🌲🌲", 20f, s => new StringInfo(s).LengthInTextElements * 10f);

        CollectionAssert.AreEqual(new[] { "🌲🌲", "🌲🌲" }, lines.ToArray());
    }

    [TestMethod]
    public void Wrap_OverlongWordWithCombiningCharacters_NeverSplitsGraphemeCluster()
    {
        const string word = "e\u0301e\u0301e\u0301";
        var lines = TextWrapper.Wrap(word, 20f, s => new StringInfo(s).LengthInTextElements * 10f);

        CollectionAssert.AreEqual(new[] { "e\u0301e\u0301", "e\u0301" }, lines.ToArray());
    }

    [TestMethod]
    public void Wrap_SingleCharacterWiderThanMaxWidth_StillMakesProgress()
    {
        var lines = TextWrapper.Wrap("WW", 5f, FixedWidth);

        CollectionAssert.AreEqual(new[] { "W", "W" }, lines.ToArray());
    }

    [TestMethod]
    public void Wrap_ExplicitLineBreaks_PreservesParagraphBreaksAndWrapsLongLines()
    {
        var lines = TextWrapper.Wrap("First line\r\nSecond very long line\nThird", 120f, FixedWidth);

        CollectionAssert.AreEqual(
            new[]
            {
                "First line",
                "Second very",
                "long line",
                "Third",
            },
            lines.ToArray());
    }

    [TestMethod]
    public void Wrap_ProportionalCharacterWidths_MeasuresCandidateLinesAccurately()
    {
        static float Proportional(string s) => s.Sum(c => c == 'W' ? 20f : 5f);

        var lines = TextWrapper.Wrap("WW ii WW", 40f, Proportional);

        CollectionAssert.AreEqual(new[] { "WW", "ii", "WW" }, lines.ToArray());
    }

    [TestMethod]
    public void Wrap_InvalidArguments_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => TextWrapper.Wrap(null!, 100f, FixedWidth));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextWrapper.Wrap("walk", 100f, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextWrapper.Wrap("walk", 0f, FixedWidth));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextWrapper.Wrap("walk", -10f, FixedWidth));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextWrapper.Wrap("walk", float.NaN, FixedWidth));
    }
}
