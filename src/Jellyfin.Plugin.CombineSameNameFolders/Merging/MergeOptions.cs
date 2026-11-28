namespace Jellyfin.Plugin.CombineSameNameFolders.Merging;

/// <summary>
/// Options for a single merge run.
/// </summary>
public sealed class MergeOptions
{
    /// <summary>
    /// Gets a value indicating whether folders that exist in only one source are linked as a whole.
    /// </summary>
    public bool LinkUniqueDirectories { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether names are compared case-insensitively.
    /// </summary>
    public bool CaseInsensitiveNames { get; init; }

    /// <summary>
    /// Gets a value indicating whether the run aborts when a source is missing or empty.
    /// </summary>
    public bool AbortIfSourceMissing { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether folders containing an empty <c>.ignore</c> file are skipped
    /// (same meaning as in a Jellyfin library).
    /// </summary>
    public bool RespectDotIgnore { get; init; } = true;

    /// <summary>
    /// Gets the names (glob patterns) to skip.
    /// </summary>
    public IReadOnlyList<string> IgnorePatterns { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether nothing is changed on disk (preview only).
    /// </summary>
    public bool DryRun { get; init; }

    /// <summary>
    /// Gets the maximum number of change/conflict entries kept in the result.
    /// </summary>
    public int MaxReportedItems { get; init; } = 200;
}
