namespace Traxxer2.Core.Tracking;

/// <summary>
/// Estimated length, walking duration and local clock time of arrival for the way back to the start of a walk.
/// </summary>
public sealed record ReturnEstimate(double Meters, TimeSpan Duration, DateTimeOffset Arrival);
