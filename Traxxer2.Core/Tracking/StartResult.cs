namespace Traxxer2.Core.Tracking;

public enum StartResult
{
    Started,

    /// <summary>No sufficiently accurate fix was obtained in time.</summary>
    LocationNotConfirmed,

    /// <summary>The platform declined to start location updates.</summary>
    ListeningFailedToStart,
}
