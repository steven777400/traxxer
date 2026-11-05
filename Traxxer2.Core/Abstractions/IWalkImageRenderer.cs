using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Abstractions;

/// <summary>Draws a saved walk (map with route, title, elevation and stats) as a PNG image, without any controls.</summary>
public interface IWalkImageRenderer
{
    Task<byte[]> RenderPngAsync(WalkSummary walk, WalkDetailSummary detail, CancellationToken cancellationToken = default);
}
