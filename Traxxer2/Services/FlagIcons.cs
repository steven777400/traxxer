namespace Traxxer2.Services;

/// <summary>
/// The start and finish flag icons, embedded SVGs from Resources/Flags. Both are <see cref="Size"/> square with the
/// foot of the pole at (<see cref="PoleX"/>, bottom), which is the point placed on the walk.
/// </summary>
public static class FlagIcons
{
    public const string StartResource = "Traxxer2.Flags.flag_start_green.svg";
    public const string FinishResource = "Traxxer2.Flags.flag_finish_checkered.svg";

    /// <summary>The finish flag upside down, with the foot of the pole at the top, for when it is near the start.</summary>
    public const string HangingFinishResource = "Traxxer2.Flags.flag_finish_checkered_hanging.svg";

    /// <summary>Width and height of the icons, in their own units (device-independent pixels on the map).</summary>
    public const double Size = 32;

    /// <summary>X of the middle of the pole within the icon.</summary>
    public const double PoleX = 4.25;

    public static Stream Open(string resource) =>
        typeof(FlagIcons).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Missing embedded resource {resource}.");
}
