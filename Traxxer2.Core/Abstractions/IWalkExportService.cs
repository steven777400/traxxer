using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Abstractions;

/// <summary>Shares or saves a saved walk outside the app.</summary>
public interface IWalkExportService
{
    /// <summary>Opens the share sheet with the walk as a GPX file.</summary>
    Task ShareGpxAsync(WalkSummary walk);

    /// <summary>Opens the share sheet with an image of the walk's map and summary.</summary>
    Task ShareImageAsync(WalkSummary walk, WalkDetailSummary detail);

    /// <summary>Saves an image of the walk's map and summary to the device's photo library.</summary>
    Task SaveImageAsync(WalkSummary walk, WalkDetailSummary detail);
}
