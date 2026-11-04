namespace Traxxer2.Core.Naming;

/// <summary>The overall shape of a walk's route, used to choose how the walk is named.</summary>
public enum RouteShape
{
    /// <summary>Ends somewhere other than where it started.</summary>
    PointToPoint,

    /// <summary>Ends near where it started without retracing its way out.</summary>
    Loop,

    /// <summary>Ends near where it started by coming back the way it went.</summary>
    OutAndBack,
}
