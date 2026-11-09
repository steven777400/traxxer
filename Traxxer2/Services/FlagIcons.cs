namespace Traxxer2.Services;

/// <summary>
/// The start and finish flag icons and the stop and U-turn markers, embedded SVGs from Resources/Flags. All are
/// <see cref="Size"/> square. The flags have the foot of the pole at (<see cref="PoleX"/>, bottom), which is the point
/// placed on the walk; the stop and U-turn markers are round symbols centered on their point.
/// </summary>
public static class FlagIcons
{
    public const string StartResource = "Traxxer2.Flags.flag_start_green.svg";
    public const string FinishResource = "Traxxer2.Flags.flag_finish_checkered.svg";

    /// <summary>The finish flag upside down, with the foot of the pole at the top, for when it is near the start.</summary>
    public const string HangingFinishResource = "Traxxer2.Flags.flag_finish_checkered_hanging.svg";

    /// <summary>The pause icon that marks a place where the user stood still.</summary>
    public const string StopResource = "Traxxer2.Flags.stop_marker.svg";

    /// <summary>The U-turn arrow that marks the far end of an out-and-back, where the user turned back on the same path.</summary>
    public const string UTurnResource = "Traxxer2.Flags.uturn_marker.svg";

    /// <summary>Width and height of the icons, in their own units (device-independent pixels on the map).</summary>
    public const double Size = 32;

    /// <summary>X of the middle of the pole within the icon.</summary>
    public const double PoleX = 4.25;

    public static Stream Open(string resource) =>
        typeof(FlagIcons).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Missing embedded resource {resource}.");
}
