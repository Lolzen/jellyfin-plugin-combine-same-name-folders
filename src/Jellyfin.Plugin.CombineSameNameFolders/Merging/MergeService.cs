using Jellyfin.Plugin.CombineSameNameFolders.Configuration;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.CombineSameNameFolders.Merging;

/// <summary>
/// Runs the configured merge groups. Only one run at a time.
/// </summary>
public sealed class MergeService : IDisposable
{
    private readonly ILogger<MergeService> _logger;
    private readonly ILibraryManager _libraryManager;
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>
    /// Initializes a new instance of the <see cref="MergeService"/> class.
    /// </summary>
    /// <param name="logger">Logger.</param>
    /// <param name="libraryManager">Library manager.</param>
    public MergeService(ILogger<MergeService> logger, ILibraryManager libraryManager)
    {
        _logger = logger;
        _libraryManager = libraryManager;
    }

    /// <summary>
    /// Gets the time of the last real (non-preview) run.
    /// </summary>
    public DateTime? LastRunUtc { get; private set; }

    /// <summary>
    /// Gets the results of the last real (non-preview) run.
    /// </summary>
    public IReadOnlyList<MergeResult> LastResults { get; private set; } = [];

    /// <summary>
    /// Runs all enabled merge groups.
    /// </summary>
    /// <param name="dryRun">Preview only, change nothing.</param>
    /// <param name="progress">Optional progress (0-100).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>One result per group.</returns>
    public async Task<IReadOnlyList<MergeResult>> RunAsync(bool dryRun, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
            var groups = config.MergeGroups.Where(g => g.Enabled).ToList();
            var options = new MergeOptions
            {
                DryRun = dryRun,
                LinkUniqueDirectories = config.LinkUniqueDirectories,
                CaseInsensitiveNames = config.CaseInsensitiveNames,
                AbortIfSourceMissing = config.AbortIfSourceMissing,
                RespectDotIgnore = config.RespectDotIgnore,
                IgnorePatterns = config.IgnorePatterns
            };

            var merger = new FolderMerger(_logger);
            var results = new List<MergeResult>(groups.Count);
            for (var i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                var name = string.IsNullOrWhiteSpace(group.Name) ? $"Gruppe {i + 1}" : group.Name;
                var result = await Task.Run(
                        () => merger.Merge(name, group.SourcePaths, group.TargetPath, options, cancellationToken),
                        cancellationToken)
                    .ConfigureAwait(false);
                results.Add(result);
                progress?.Report(100.0 * (i + 1) / groups.Count);

                _logger.LogInformation(
                    "{Mode} '{Group}': +{Created} ~{Updated} -{Removed} links, +{DirsCreated} -{DirsRemoved} dirs, {Conflicts} conflicts{Error}",
                    dryRun ? "Preview" : "Merge",
                    name,
                    result.LinksCreated,
                    result.LinksUpdated,
                    result.LinksRemoved,
                    result.DirectoriesCreated,
                    result.DirectoriesRemoved,
                    result.ConflictCount,
                    result.Error is null ? string.Empty : $", error: {result.Error}");
            }

            if (!dryRun)
            {
                LastRunUtc = DateTime.UtcNow;
                LastResults = results;

                if (config.TriggerLibraryScan && results.Any(r => r.HasChanges))
                {
                    _logger.LogInformation("Merged folders changed, queueing library scan");
                    _libraryManager.QueueLibraryScan();
                }
            }

            return results;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _lock.Dispose();
}
