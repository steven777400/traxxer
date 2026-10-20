namespace Traxxer2.Core.Abstractions;

public interface IScreenWakeService
{
    /// <summary>When true, the device screen is prevented from turning off.</summary>
    bool KeepScreenOn { get; set; }
}
