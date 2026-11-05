namespace Traxxer2.Core.Mapping;

/// <summary>
/// Decides how the finish flag is drawn. Both flags are icons of the same size anchored at the same point of the icon
/// (the foot of the pole), so they overlap exactly when their anchors are closer than one icon width horizontally and
/// one icon height vertically. When they would overlap, the finish flag is drawn upside down, hanging from the end of
/// the walk, so both flags stay on their exact points and can still be seen.
/// </summary>
public static class FlagPlacement
{
	/// <summary>True when same-sized icons anchored at <paramref name="a"/> and <paramref name="b"/> overlap.</summary>
	public static bool Overlaps((double X, double Y) a, (double X, double Y) b, double iconWidth, double iconHeight) =>
		Math.Abs(a.X - b.X) < iconWidth && Math.Abs(a.Y - b.Y) < iconHeight;
}
