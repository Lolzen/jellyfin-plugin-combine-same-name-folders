using Jellyfin.Plugin.CombineSameNameFolders.Merging;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.CombineSameNameFolders.Api;

/// <summary>
/// API used by the configuration page.
/// </summary>
[ApiController]
[Route("CombineSameNameFolders")]
[Authorize(Policy = Policies.RequiresElevation)]
public class CombineSameNameFoldersController : ControllerBase
{
    private readonly MergeService _mergeService;
    private readonly ILibraryManager _libraryManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="CombineSameNameFoldersController"/> class.
    /// </summary>
    /// <param name="mergeService">Merge service.</param>
    /// <param name="libraryManager">Library manager.</param>
    public CombineSameNameFoldersController(MergeService mergeService, ILibraryManager libraryManager)
    {
        _mergeService = mergeService;
        _libraryManager = libraryManager;
    }

    /// <summary>
    /// Shows what a sync would change, without changing anything.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Per-group results.</returns>
    [HttpPost("Preview")]
    public async Task<ActionResult<IReadOnlyList<MergeResult>>> Preview(CancellationToken cancellationToken)
        => Ok(await _mergeService.RunAsync(dryRun: true, null, cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Runs a sync now.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Per-group results.</returns>
    [HttpPost("Sync")]
    public async Task<ActionResult<IReadOnlyList<MergeResult>>> Sync(CancellationToken cancellationToken)
        => Ok(await _mergeService.RunAsync(dryRun: false, null, cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Gets the results of the last sync.
    /// </summary>
    /// <returns>Status.</returns>
    [HttpGet("Status")]
    public ActionResult<object> Status()
        => Ok(new { LastRunUtc = _mergeService.LastRunUtc, Results = _mergeService.LastResults });

    /// <summary>
    /// Lists the Jellyfin libraries and their folders (used to prefill a merge group).
    /// </summary>
    /// <returns>Libraries.</returns>
    [HttpGet("Libraries")]
    public ActionResult<object> Libraries()
        => Ok(_libraryManager.GetVirtualFolders()
            .Select(f => new { f.Name, f.Locations, CollectionType = f.CollectionType?.ToString() })
            .ToList());
}
