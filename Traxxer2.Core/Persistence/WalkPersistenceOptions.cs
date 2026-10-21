namespace Traxxer2.Core.Persistence;

/// <summary>Tunable values for saving finished walks.</summary>
public sealed record WalkPersistenceOptions
{
    /// <summary>Walks shorter than this are discarded instead of saved (e.g. an accidental start/stop).</summary>
    public double MinDistanceMeters { get; init; } = 10;

    /// <summary>How long to wait before retrying a failed save.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);
}
