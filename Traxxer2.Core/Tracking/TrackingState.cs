namespace Traxxer2.Core.Tracking;

public enum TrackingState
{
    /// <summary>Not tracking.</summary>
    Idle,

    /// <summary>Waiting for an accurate starting fix.</summary>
    Locating,

    /// <summary>Recording a walk.</summary>
    Tracking,
}
