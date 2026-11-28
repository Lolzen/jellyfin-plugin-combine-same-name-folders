using Jellyfin.Plugin.CombineSameNameFolders.Merging;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.CombineSameNameFolders.Tasks;

/// <summary>
/// Scheduled task that synchronises the merged folder trees.
/// </summary>
public class MergeFoldersTask : IScheduledTask
{
    private readonly MergeService _mergeService;

    /// <summary>
    /// Initializes a new instance of the <see cref="MergeFoldersTask"/> class.
    /// </summary>
    /// <param name="mergeService">Merge service.</param>
    public MergeFoldersTask(MergeService mergeService)
    {
        _mergeService = mergeService;
    }

    /// <inheritdoc />
    public string Name => "Gleichnamige Ordner zusammenführen";

    /// <inheritdoc />
    public string Key => "CombineSameNameFoldersSync";

    /// <inheritdoc />
    public string Description => "Aktualisiert die zusammengeführten Ordner (Symlinks) aller aktiven Gruppen.";

    /// <inheritdoc />
    public string Category => "Library";

    /// <inheritdoc />
    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
        => _mergeService.RunAsync(dryRun: false, progress, cancellationToken);

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        return
        [
            new TaskTriggerInfo { Type = TaskTriggerInfoType.StartupTrigger },
            new TaskTriggerInfo { Type = TaskTriggerInfoType.IntervalTrigger, IntervalTicks = TimeSpan.FromHours(6).Ticks }
        ];
    }
}
