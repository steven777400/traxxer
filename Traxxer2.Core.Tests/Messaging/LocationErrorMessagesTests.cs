using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Messaging;

namespace Traxxer2.Core.Tests.Messaging;

[TestClass]
public class LocationErrorMessagesTests
{
    const string NotSupportedBody = "This device does not support location services.";
    const string TurnOnAndRetryBody = "Turn on location services and try again.";

    static Exception CreateException(Type type) => (Exception)Activator.CreateInstance(type, "boom")!;

    // ---------------------------------------------------------------- Static messages

    [TestMethod]
    public void PermissionRequired_HasOriginalWording()
    {
        Assert.AreEqual("Location needed", LocationErrorMessages.PermissionRequired.Title);
        Assert.AreEqual("Location permission is required to track your walk.", LocationErrorMessages.PermissionRequired.Body);
    }

    [TestMethod]
    public void LocationNotDetermined_HasOriginalWording()
    {
        Assert.AreEqual("Location unavailable", LocationErrorMessages.LocationNotDetermined.Title);
        Assert.AreEqual("Your current location could not be determined.", LocationErrorMessages.LocationNotDetermined.Body);
    }

    [TestMethod]
    public void GpsNotConfirmed_HasOriginalWording()
    {
        Assert.AreEqual("Waiting for GPS", LocationErrorMessages.GpsNotConfirmed.Title);
        Assert.AreEqual(
            "An accurate location could not be confirmed. Move to an open area and try again.",
            LocationErrorMessages.GpsNotConfirmed.Body);
    }

    [TestMethod]
    public void UpdatesNotStarted_HasOriginalWording()
    {
        Assert.AreEqual("Tracking failed", LocationErrorMessages.UpdatesNotStarted.Title);
        Assert.AreEqual("Location updates could not be started.", LocationErrorMessages.UpdatesNotStarted.Body);
    }

    [TestMethod]
    [DataRow(GeolocationError.PositionUnavailable)]
    [DataRow(GeolocationError.Unauthorized)]
    public void TrackingStopped_IncludesTheError(GeolocationError error)
    {
        var message = LocationErrorMessages.TrackingStopped(error);

        Assert.AreEqual("Tracking stopped", message.Title);
        Assert.AreEqual($"Location updates failed: {error}.", message.Body);
    }

    // ---------------------------------------------------------------- IsLocationException

    [TestMethod]
    [DataRow(typeof(FeatureNotSupportedException))]
    [DataRow(typeof(FeatureNotEnabledException))]
    [DataRow(typeof(PermissionException))]
    public void IsLocationException_PlatformLocationExceptions_ReturnsTrue(Type exceptionType) =>
        Assert.IsTrue(LocationErrorMessages.IsLocationException(CreateException(exceptionType)));

    [TestMethod]
    [DataRow(typeof(InvalidOperationException))]
    [DataRow(typeof(ArgumentException))]
    [DataRow(typeof(TimeoutException))]
    [DataRow(typeof(OperationCanceledException))]
    public void IsLocationException_OtherExceptions_ReturnsFalse(Type exceptionType) =>
        Assert.IsFalse(LocationErrorMessages.IsLocationException(CreateException(exceptionType)));

    // ---------------------------------------------------------------- ForException

    [TestMethod]
    [DataRow(typeof(FeatureNotSupportedException), LocationOperation.Initialize, "Location not supported", NotSupportedBody)]
    [DataRow(typeof(FeatureNotEnabledException), LocationOperation.Initialize, "Location is off", "Turn on location services and reopen the app.")]
    [DataRow(typeof(PermissionException), LocationOperation.Initialize, "Location needed", "Location permission is required to track your walk.")]
    [DataRow(typeof(FeatureNotSupportedException), LocationOperation.Recenter, "Location unavailable", NotSupportedBody)]
    [DataRow(typeof(FeatureNotEnabledException), LocationOperation.Recenter, "Location unavailable", TurnOnAndRetryBody)]
    [DataRow(typeof(PermissionException), LocationOperation.Recenter, "Location unavailable", "Location permission is required to find your position.")]
    [DataRow(typeof(FeatureNotSupportedException), LocationOperation.Track, "Tracking failed", NotSupportedBody)]
    [DataRow(typeof(FeatureNotEnabledException), LocationOperation.Track, "Tracking failed", TurnOnAndRetryBody)]
    [DataRow(typeof(PermissionException), LocationOperation.Track, "Tracking failed", "Location permission is required to track your walk.")]
    public void ForException_MapsEachExceptionAndOperationToItsMessage(
        Type exceptionType, LocationOperation operation, string expectedTitle, string expectedBody)
    {
        var message = LocationErrorMessages.ForException(CreateException(exceptionType), operation);

        Assert.AreEqual(expectedTitle, message.Title);
        Assert.AreEqual(expectedBody, message.Body);
    }

    [TestMethod]
    public void ForException_InitializePermissionException_ReusesPermissionRequiredMessage()
    {
        var message = LocationErrorMessages.ForException(new PermissionException("denied"), LocationOperation.Initialize);

        Assert.AreEqual(LocationErrorMessages.PermissionRequired, message);
    }

    [TestMethod]
    [DataRow(LocationOperation.Initialize)]
    [DataRow(LocationOperation.Recenter)]
    [DataRow(LocationOperation.Track)]
    public void ForException_NotALocationException_Throws(LocationOperation operation) =>
        Assert.ThrowsExactly<ArgumentException>(
            () => LocationErrorMessages.ForException(new InvalidOperationException("boom"), operation));

    [TestMethod]
    public void ForException_NullException_Throws() =>
        Assert.Throws<ArgumentNullException>(
            () => LocationErrorMessages.ForException(null!, LocationOperation.Track));

    [TestMethod]
    public void ForException_UnknownOperation_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => LocationErrorMessages.ForException(new PermissionException("denied"), (LocationOperation)99));
}
