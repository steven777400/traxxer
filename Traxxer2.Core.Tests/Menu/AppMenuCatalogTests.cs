using Traxxer2.Core.Menu;
using Traxxer2.Core.Navigation;

namespace Traxxer2.Core.Tests.Menu;

[TestClass]
public class AppMenuCatalogTests
{
    [TestMethod]
    public void Default_ListsCalendarSettingsAndAboutInOrder()
    {
        var titles = AppMenuCatalog.Default.Select(item => item.Title).ToArray();

        CollectionAssert.AreEqual(new[] { "Calendar", "Settings", "About" }, titles);
    }

    [TestMethod]
    public void Default_CalendarOpensTheCalendarPage()
    {
        var calendar = AppMenuCatalog.Default.Single(item => item.Id == "calendar");

        Assert.AreEqual(AppRoutes.Calendar, calendar.Route);
    }

    [TestMethod]
    public void Default_AboutOpensTheAboutPage()
    {
        var about = AppMenuCatalog.Default.Single(item => item.Id == "about");

        Assert.AreEqual(AppRoutes.About, about.Route);
    }

    [TestMethod]
    public void Default_IdsAreUnique()
    {
        var ids = AppMenuCatalog.Default.Select(item => item.Id).ToArray();

        Assert.HasCount(ids.Length, ids.Distinct());
    }

    [TestMethod]
    public void Default_EveryEntryHasAnIdTitleIconAndRoute()
    {
        foreach (var item in AppMenuCatalog.Default)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(item.Id), "Id");
            Assert.IsFalse(string.IsNullOrWhiteSpace(item.Title), $"Title of '{item.Id}'");
            Assert.IsFalse(string.IsNullOrWhiteSpace(item.Icon), $"Icon of '{item.Id}'");
            Assert.IsFalse(string.IsNullOrWhiteSpace(item.Route), $"Route of '{item.Id}'");
        }
    }

    [TestMethod]
    public void Default_HasNoHistoryEntry_BecauseTheHistoryListIsShownInTheDrawer()
    {
        Assert.IsFalse(AppMenuCatalog.Default.Any(item => item.Id == "history"));
    }

    [TestMethod]
    public void Default_EntriesWithoutAPageOpenTheComingSoonPageWithTheirTitle()
    {
        var placeholders = AppMenuCatalog.Default.Where(item => item.Id is not ("calendar" or "about")).ToArray();

        Assert.IsNotEmpty(placeholders);
        foreach (var item in placeholders)
            Assert.AreEqual(AppRoutes.ComingSoonFor(item.Title), item.Route, $"Route of '{item.Id}'");
    }
}
