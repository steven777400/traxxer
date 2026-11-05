using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tests.Naming;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class RoutePreviewTests
{
    const double Tolerance = 0.01;

    static RoutePreview PreviewOf(IReadOnlyList<Location> points)
    {
        var preview = RoutePreview.From(points);
        Assert.IsNotNull(preview);
        return preview;
    }

    /// <summary>A route going east from <see cref="RouteBuilder.Start"/>, then north, in 10 m steps.</summary>
    static IReadOnlyList<Location> EastThenNorth(int eastSteps, int northSteps)
    {
        var points = new List<Location> { RouteBuilder.Start };
        points.AddRange(RouteBuilder.Leg(points[^1], eastSteps, p => p.MetersEastOf(10)));
        points.AddRange(RouteBuilder.Leg(points[^1], northSteps, p => p.MetersNorthOf(10)));
        return points;
    }

    static float Range(IEnumerable<float> values) => values.Max() - values.Min();

    // ---------------------------------------------------------------- From: nothing worth drawing

    [TestMethod]
    public void From_NullPoints_Throws() =>
        Assert.Throws<ArgumentNullException>(() => RoutePreview.From(null!));

    [TestMethod]
    public void From_NoPoints_ReturnsNull() => Assert.IsNull(RoutePreview.From([]));

    [TestMethod]
    public void From_OnePoint_ReturnsNull() => Assert.IsNull(RoutePreview.From([RouteBuilder.Start]));

    [TestMethod]
    public void From_AllPointsAtTheSamePlace_ReturnsNull() =>
        Assert.IsNull(RoutePreview.From([.. Enumerable.Repeat(RouteBuilder.Start, 5)]));

    [TestMethod]
    public void From_RouteShorterThanTheMinimumExtent_ReturnsNull() =>
        Assert.IsNull(RoutePreview.From(RouteBuilder.Straight(RoutePreview.MinExtentMeters / 2, stepMeters: 1)));

    [TestMethod]
    public void From_GpsJitterAroundOnePlace_ReturnsNull()
    {
        // The path itself is long (every hop adds a few meters), but it never gets anywhere.
        var near = RouteBuilder.Start;
        var far = RouteBuilder.Start.MetersNorthOf(3);
        var points = Enumerable.Range(0, 100).Select(i => i % 2 == 0 ? near : far).ToArray();

        Assert.IsNull(RoutePreview.From(points));
    }

    [TestMethod]
    public void From_NonFiniteCoordinates_ReturnsNull()
    {
        var points = new[] { RouteBuilder.Start, LocationBuilder.At(double.NaN, -122.9), RouteBuilder.Start.MetersNorthOf(100) };

        Assert.IsNull(RoutePreview.From(points));
    }

    // ---------------------------------------------------------------- From: the picture

    [TestMethod]
    public void From_ARoute_HasAtLeastTwoPoints() =>
        Assert.IsGreaterThanOrEqualTo(2, PreviewOf(RouteBuilder.Straight(100)).Points.Count);

    [TestMethod]
    public void From_ALongDenseRoute_KeepsAtMostMaxPoints()
    {
        var preview = PreviewOf(RouteBuilder.Straight(5000, stepMeters: 5));

        Assert.IsLessThanOrEqualTo(RoutePreview.MaxPoints, preview.Points.Count);
        Assert.IsGreaterThan(RoutePreview.MaxPoints / 2, preview.Points.Count);
    }

    [TestMethod]
    public void From_AllCoordinates_AreInsideTheUnitSquare()
    {
        var preview = PreviewOf(RouteBuilder.Square(300));

        foreach (var point in preview.Points)
        {
            Assert.IsGreaterThanOrEqualTo(0f, point.X);
            Assert.IsLessThanOrEqualTo(1f, point.X);
            Assert.IsGreaterThanOrEqualTo(0f, point.Y);
            Assert.IsLessThanOrEqualTo(1f, point.Y);
        }
    }

    [TestMethod]
    public void From_ARoute_FillsTheLongerSideOfTheSquare()
    {
        var preview = PreviewOf(EastThenNorth(eastSteps: 30, northSteps: 10));

        Assert.AreEqual(1.0, Range(preview.Points.Select(p => p.X)), Tolerance);
    }

    [TestMethod]
    public void From_ARoute_KeepsItsProportions()
    {
        // 300 m east, then 100 m north: three times as wide as tall.
        var preview = PreviewOf(EastThenNorth(eastSteps: 30, northSteps: 10));

        Assert.AreEqual(1.0 / 3, Range(preview.Points.Select(p => p.Y)), Tolerance);
    }

    [TestMethod]
    public void From_AWideRoute_IsCenteredVertically()
    {
        var preview = PreviewOf(EastThenNorth(eastSteps: 30, northSteps: 10));

        var middle = (preview.Points.Min(p => p.Y) + preview.Points.Max(p => p.Y)) / 2;

        Assert.AreEqual(0.5, middle, Tolerance);
    }

    [TestMethod]
    public void From_ARouteGoingNorth_RunsUpTheSquare()
    {
        var preview = PreviewOf(RouteBuilder.Straight(200));

        Assert.IsGreaterThan(preview.Points[^1].Y, preview.Points[0].Y);
        Assert.AreEqual(0.5, preview.Points[0].X, Tolerance);
    }

    [TestMethod]
    public void From_ARouteGoingEast_RunsToTheRight()
    {
        var points = new List<Location> { RouteBuilder.Start };
        points.AddRange(RouteBuilder.Leg(RouteBuilder.Start, 20, p => p.MetersEastOf(10)));

        var preview = PreviewOf(points);

        Assert.IsLessThan(preview.Points[^1].X, preview.Points[0].X);
        Assert.AreEqual(0.5, preview.Points[0].Y, Tolerance);
    }

    [TestMethod]
    public void From_StartAndEndOfTheRoute_AreTheFirstAndLastPoints()
    {
        var points = RouteBuilder.Straight(200);

        var preview = PreviewOf(points);

        // A straight northbound route spans the whole height, from the bottom (start) to the top (end).
        Assert.AreEqual(1.0, preview.Points[0].Y, Tolerance);
        Assert.AreEqual(0.0, preview.Points[^1].Y, Tolerance);
    }

    [TestMethod]
    public void From_Coordinates_AreRoundedToThreeDecimals()
    {
        var preview = PreviewOf(RouteBuilder.Square(300));

        foreach (var point in preview.Points)
        {
            Assert.AreEqual((float)Math.Round(point.X, 3), point.X);
            Assert.AreEqual((float)Math.Round(point.Y, 3), point.Y);
        }
    }

    // ---------------------------------------------------------------- Equality

    [TestMethod]
    public void Equals_SameRouteBuiltTwice_AreEqualWithTheSameHashCode()
    {
        var first = PreviewOf(RouteBuilder.Square(300));
        var second = PreviewOf(RouteBuilder.Square(300));

        Assert.AreNotSame(first, second);
        Assert.AreEqual(first, second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
    }

    [TestMethod]
    public void Equals_DifferentRoutes_AreNotEqual() =>
        Assert.AreNotEqual(PreviewOf(RouteBuilder.Square(300)), PreviewOf(RouteBuilder.Straight(300)));

    [TestMethod]
    public void Equals_Null_IsFalse() => Assert.IsFalse(PreviewOf(RouteBuilder.Straight(100)).Equals(null));

    // ---------------------------------------------------------------- Flat coordinates

    [TestMethod]
    public void ToCoordinates_ThenFromCoordinates_RoundTrips()
    {
        var preview = PreviewOf(RouteBuilder.Square(300));

        var coordinates = preview.ToCoordinates();
        var rebuilt = RoutePreview.FromCoordinates(coordinates);

        Assert.HasCount(preview.Points.Count * 2, coordinates);
        Assert.AreEqual(preview, rebuilt);
    }

    [TestMethod]
    public void ToCoordinates_ListsXThenYForEachPoint()
    {
        var rebuilt = RoutePreview.FromCoordinates([0f, 0.25f, 1f, 0.75f]);

        Assert.IsNotNull(rebuilt);
        CollectionAssert.AreEqual(new[] { 0f, 0.25f, 1f, 0.75f }, rebuilt.ToCoordinates());
        Assert.AreEqual(new RoutePreviewPoint(1f, 0.75f), rebuilt.Points[1]);
    }

    [TestMethod]
    public void FromCoordinates_Null_ReturnsNull() => Assert.IsNull(RoutePreview.FromCoordinates(null));

    [TestMethod]
    public void FromCoordinates_Empty_ReturnsNull() => Assert.IsNull(RoutePreview.FromCoordinates([]));

    [TestMethod]
    public void FromCoordinates_OddCount_ReturnsNull() =>
        Assert.IsNull(RoutePreview.FromCoordinates([0f, 0f, 1f, 1f, 0.5f]));

    [TestMethod]
    public void FromCoordinates_OnlyOnePoint_ReturnsNull() => Assert.IsNull(RoutePreview.FromCoordinates([0.5f, 0.5f]));

    [TestMethod]
    public void FromCoordinates_MoreThanMaxPoints_ReturnsNull() =>
        Assert.IsNull(RoutePreview.FromCoordinates(new float[(RoutePreview.MaxPoints + 1) * 2]));

    [TestMethod]
    public void FromCoordinates_ValueOutsideTheUnitSquare_ReturnsNull()
    {
        Assert.IsNull(RoutePreview.FromCoordinates([0f, 0f, 1.5f, 1f]));
        Assert.IsNull(RoutePreview.FromCoordinates([0f, -0.1f, 1f, 1f]));
    }

    [TestMethod]
    public void FromCoordinates_NonFiniteValue_ReturnsNull()
    {
        Assert.IsNull(RoutePreview.FromCoordinates([0f, 0f, float.NaN, 1f]));
        Assert.IsNull(RoutePreview.FromCoordinates([0f, 0f, float.PositiveInfinity, 1f]));
    }
}
