using Traxxer2.Core.Updates;

namespace Traxxer2.Core.Tests.Updates;

[TestClass]
public class ReleaseTagParserTests
{
    static readonly Uri LatestUri = new("https://github.com/steven777400/traxxer/releases/latest");

    [TestMethod]
    [DataRow("2026.12.11", 2026, 12, 11, 0)]
    [DataRow("v2026.12.11", 2026, 12, 11, 0)]
    [DataRow("V2026.5.4", 2026, 5, 4, 0)]
    [DataRow(" v2026.12.11.2 ", 2026, 12, 11, 2)]
    [DataRow("1.0", 1, 0, 0, 0)]
    public void TryParseVersion_ValidInputs_NormalizesToFourComponents(
        string input,
        int major,
        int minor,
        int build,
        int revision)
    {
        Assert.IsTrue(ReleaseTagParser.TryParseVersion(input, out var version));
        Assert.AreEqual(new Version(major, minor, build, revision), version);
    }

    [TestMethod]
    public void TryParseVersion_ThreeAndFourPartEquivalentVersionsCompareEqual()
    {
        Assert.IsTrue(ReleaseTagParser.TryParseVersion("2026.12.11", out var threePart));
        Assert.IsTrue(ReleaseTagParser.TryParseVersion("v2026.12.11.0", out var fourPartZero));
        Assert.IsTrue(ReleaseTagParser.TryParseVersion("v2026.12.11.1", out var fourPartOne));

        Assert.AreEqual(threePart, fourPartZero);
        Assert.IsGreaterThan(0, fourPartOne.CompareTo(threePart));
    }

    [TestMethod]
    public void TryParseVersion_ComparesNumericallyNotLexicographically()
    {
        Assert.IsTrue(ReleaseTagParser.TryParseVersion("v2026.12.11", out var december));
        Assert.IsTrue(ReleaseTagParser.TryParseVersion("2026.5.14", out var may));

        Assert.IsGreaterThan(0, december.CompareTo(may));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("v")]
    [DataRow("vv2026.12.11")]
    [DataRow("v2026")]
    [DataRow("v2026.12.11-beta1")]
    [DataRow("2026.12.11+build")]
    [DataRow("not-a-version")]
    [DataRow("2026. 12.11")]
    public void TryParseVersion_InvalidInputs_ReturnsFalse(string? input)
    {
        Assert.IsFalse(ReleaseTagParser.TryParseVersion(input, out var version));
        Assert.IsNull(version);
    }

    [TestMethod]
    public void TryParseRedirect_AbsoluteGitHubTagUrl_ExtractsTagVersionAndPageUri()
    {
        var location = new Uri("https://github.com/steven777400/traxxer/releases/tag/v2026.12.11");

        Assert.IsTrue(ReleaseTagParser.TryParseRedirect(LatestUri, location, out var release));
        Assert.AreEqual("v2026.12.11", release.Tag);
        Assert.AreEqual(new Version(2026, 12, 11, 0), release.Version);
        Assert.AreEqual(location, release.ReleasePageUri);
    }

    [TestMethod]
    public void TryParseRedirect_RelativeLocation_ResolvesAgainstRequestUri()
    {
        var location = new Uri("/steven777400/traxxer/releases/tag/v2026.12.12", UriKind.Relative);

        Assert.IsTrue(ReleaseTagParser.TryParseRedirect(LatestUri, location, out var release));
        Assert.AreEqual("v2026.12.12", release.Tag);
        Assert.AreEqual(new Version(2026, 12, 12, 0), release.Version);
        Assert.AreEqual(
            new Uri("https://github.com/steven777400/traxxer/releases/tag/v2026.12.12"),
            release.ReleasePageUri);
    }

    [TestMethod]
    public void TryParseRedirect_StripsQueryAndFragmentFromReleasePageUri()
    {
        var location = new Uri("https://github.com/steven777400/traxxer/releases/tag/v2026.12.12?foo=bar#assets");

        Assert.IsTrue(ReleaseTagParser.TryParseRedirect(LatestUri, location, out var release));
        Assert.AreEqual("v2026.12.12", release.Tag);
        Assert.AreEqual(
            new Uri("https://github.com/steven777400/traxxer/releases/tag/v2026.12.12"),
            release.ReleasePageUri);
    }

    [TestMethod]
    public void TryParseRedirect_NullLocation_ReturnsFalse() =>
        Assert.IsFalse(ReleaseTagParser.TryParseRedirect(LatestUri, null, out _));

    [TestMethod]
    [DataRow("http://github.com/steven777400/traxxer/releases/tag/v2026.12.12")]
    [DataRow("https://evil.example/steven777400/traxxer/releases/tag/v2026.12.12")]
    [DataRow("https://github.com/steven777400/traxxer/releases")]
    [DataRow("https://github.com/steven777400/traxxer/releases/tag/")]
    [DataRow("https://github.com/steven777400/traxxer/releases/tag/v2026.12.12/extra")]
    [DataRow("https://github.com/steven777400/traxxer/releases/tag/nightly")]
    public void TryParseRedirect_UnexpectedOrInvalidTarget_ReturnsFalse(string target)
    {
        Assert.IsFalse(ReleaseTagParser.TryParseRedirect(LatestUri, new Uri(target), out var release));
        Assert.IsNull(release);
    }
}
