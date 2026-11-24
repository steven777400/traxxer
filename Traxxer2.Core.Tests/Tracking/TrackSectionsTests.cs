using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class TrackSectionsTests
{
    static Location[] Points(int count) =>
        [.. Enumerable.Range(0, count).Select(i => LocationBuilder.At(40.0 + i * 0.001, -75.0))];

    [TestMethod]
    public void Split_WithoutResumeIndexes_IsOneWalkedSectionAndNoGaps()
    {
        var points = Points(4);

        var sections = TrackSections.Split(points, []);

        Assert.HasCount(1, sections.Walked);
        Assert.AreSame(points, sections.Walked[0]);
        Assert.IsEmpty(sections.Gaps);
    }

    [TestMethod]
    public void Split_NullResumeIndexes_IsOneWalkedSectionAndNoGaps()
    {
        var points = Points(3);

        var sections = TrackSections.Split(points, null);

        Assert.HasCount(1, sections.Walked);
        Assert.IsEmpty(sections.Gaps);
    }

    [TestMethod]
    public void Split_NoPoints_IsOneEmptySectionAndNoGaps()
    {
        var sections = TrackSections.Split([], [1]);

        Assert.HasCount(1, sections.Walked);
        Assert.IsEmpty(sections.Walked[0]);
        Assert.IsEmpty(sections.Gaps);
    }

    [TestMethod]
    public void Split_OneResume_CutsTheTrackIntoTwoSectionsAndJoinsThemWithAGap()
    {
        var points = Points(5);

        var sections = TrackSections.Split(points, [2]);

        Assert.HasCount(2, sections.Walked);
        CollectionAssert.AreEqual(new[] { points[0], points[1] }, sections.Walked[0].ToArray());
        CollectionAssert.AreEqual(new[] { points[2], points[3], points[4] }, sections.Walked[1].ToArray());
        Assert.HasCount(1, sections.Gaps);
        CollectionAssert.AreEqual(new[] { points[1], points[2] }, sections.Gaps[0].ToArray());
    }

    [TestMethod]
    public void Split_SeveralResumes_KeepsEveryGapInOrder()
    {
        var points = Points(7);

        var sections = TrackSections.Split(points, [2, 3, 6]);

        Assert.HasCount(4, sections.Walked);
        CollectionAssert.AreEqual(new[] { 2, 1, 3, 1 }, sections.Walked.Select(section => section.Count).ToArray());
        Assert.HasCount(3, sections.Gaps);
        CollectionAssert.AreEqual(new[] { points[1], points[2] }, sections.Gaps[0].ToArray());
        CollectionAssert.AreEqual(new[] { points[2], points[3] }, sections.Gaps[1].ToArray());
        CollectionAssert.AreEqual(new[] { points[5], points[6] }, sections.Gaps[2].ToArray());
    }

    [TestMethod]
    public void Split_UnorderedAndDuplicateResumeIndexes_AreUsedOnceInOrder()
    {
        var points = Points(6);

        var sections = TrackSections.Split(points, [4, 2, 4, 2]);

        Assert.HasCount(3, sections.Walked);
        Assert.HasCount(2, sections.Gaps);
        CollectionAssert.AreEqual(new[] { points[1], points[2] }, sections.Gaps[0].ToArray());
        CollectionAssert.AreEqual(new[] { points[3], points[4] }, sections.Gaps[1].ToArray());
    }

    [TestMethod]
    public void Split_ResumeIndexesThatJoinNoTwoPoints_AreIgnored()
    {
        var points = Points(3);

        var sections = TrackSections.Split(points, [-2, 0, 3, 10]);

        Assert.HasCount(1, sections.Walked);
        Assert.AreSame(points, sections.Walked[0]);
        Assert.IsEmpty(sections.Gaps);
    }

    [TestMethod]
    public void Split_TheWalkedSectionsAndGapsTogetherCoverEveryPoint()
    {
        var points = Points(6);

        var sections = TrackSections.Split(points, [3]);

        CollectionAssert.AreEqual(points, sections.Walked.SelectMany(section => section).ToArray());
    }

    [TestMethod]
    public void Split_NullPoints_Throws() =>
        Assert.Throws<ArgumentNullException>(() => TrackSections.Split(null!, []));

    [TestMethod]
    public void ValidIndexes_KeepsOnlyIndexesBetweenTwoPointsOldestFirst()
    {
        var valid = TrackSections.ValidIndexes(5, [4, -1, 0, 2, 5, 2, 9]);

        CollectionAssert.AreEqual(new[] { 2, 4 }, valid.ToArray());
    }

    [TestMethod]
    public void ValidIndexes_NoIndexes_ReturnsNone()
    {
        Assert.IsEmpty(TrackSections.ValidIndexes(5, null));
        Assert.IsEmpty(TrackSections.ValidIndexes(5, []));
    }
}
