using Traxxer2.Core.Mapping;

namespace Traxxer2.Core.Tests.Mapping;

[TestClass]
public class FlagPlacementTests
{
    const double Width = 32;
    const double Height = 32;

    [TestMethod]
    public void Overlaps_FarApart_IsFalse() =>
        Assert.IsFalse(FlagPlacement.Overlaps((100, 100), (300, 250), Width, Height));

    [TestMethod]
    public void Overlaps_SamePoint_IsTrue() =>
        Assert.IsTrue(FlagPlacement.Overlaps((100, 100), (100, 100), Width, Height));

    [TestMethod]
    public void Overlaps_PartialOverlap_IsTrue() =>
        Assert.IsTrue(FlagPlacement.Overlaps((100, 100), (90, 120), Width, Height));

    [TestMethod]
    public void Overlaps_JustTouching_IsFalse() =>
        Assert.IsFalse(FlagPlacement.Overlaps((100, 100), (100 + Width, 100), Width, Height));

    [TestMethod]
    public void Overlaps_SeparatedVertically_IsFalse() =>
        Assert.IsFalse(FlagPlacement.Overlaps((100, 100), (105, 100 + Height + 1), Width, Height));
}
