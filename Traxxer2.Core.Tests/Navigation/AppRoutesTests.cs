using Traxxer2.Core.Navigation;

namespace Traxxer2.Core.Tests.Navigation;

[TestClass]
public class AppRoutesTests
{
    [TestMethod]
    public void ComingSoonFor_AppendsTheTitleAsAQueryParameter() =>
        Assert.AreEqual("coming-soon?title=History", AppRoutes.ComingSoonFor("History"));

    [TestMethod]
    public void ComingSoonFor_EscapesReservedCharacters() =>
        Assert.AreEqual("coming-soon?title=Walks%20%26%20Rides", AppRoutes.ComingSoonFor("Walks & Rides"));

    [TestMethod]
    public void ComingSoonFor_StartsWithTheComingSoonRoute() =>
        Assert.StartsWith(AppRoutes.ComingSoon, AppRoutes.ComingSoonFor("Settings"));

    [TestMethod]
    public void ComingSoonFor_BlankTitle_Throws() =>
        Assert.ThrowsExactly<ArgumentException>(() => AppRoutes.ComingSoonFor(" "));

    [TestMethod]
    public void ComingSoonFor_NullTitle_Throws() =>
        Assert.Throws<ArgumentNullException>(() => AppRoutes.ComingSoonFor(null!));

    [TestMethod]
    public void Back_IsTheShellRelativeParentRoute() =>
        Assert.AreEqual("..", AppRoutes.Back);
}
