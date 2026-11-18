using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Abstractions;

/// <summary>
/// Shows a saved walk on the main page: its track on the map and its summary at the bottom. Implemented by the main
/// view model so other pages (history) can open a walk there without knowing about it.
/// </summary>
public interface IWalkDetailPresenter
{
    /// <summary>
    /// False while a walk is being recorded (or its start is still being confirmed), when the main page must keep showing
    /// the live walk.
    /// </summary>
    bool CanShowWalk { get; }

    /// <summary>
    /// Draws <paramref name="walk"/>'s track, zooms the map to fit it and shows its summary. Replaces any walk already
    /// shown. Does nothing while <see cref="CanShowWalk"/> is false.
    /// </summary>
    void ShowWalk(WalkSummary walk);

    /// <summary>Closes the saved walk on screen if its identifier matches <paramref name="id"/>.</summary>
    void DismissWalk(Guid id);
}
