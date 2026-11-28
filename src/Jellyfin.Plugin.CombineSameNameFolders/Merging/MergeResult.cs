namespace Jellyfin.Plugin.CombineSameNameFolders.Merging;

/// <summary>
/// Outcome of merging one group.
/// </summary>
public sealed class MergeResult
{
    private readonly int _maxItems;

    /// <summary>
    /// Initializes a new instance of the <see cref="MergeResult"/> class.
    /// </summary>
    /// <param name="groupName">Group name.</param>
    /// <param name="targetPath">Target path.</param>
    /// <param name="dryRun">Whether this was a preview.</param>
    /// <param name="maxItems">Max entries kept per list.</param>
    public MergeResult(string groupName, string targetPath, bool dryRun, int maxItems = 200)
    {
        GroupName = groupName;
        TargetPath = targetPath;
        DryRun = dryRun;
        _maxItems = maxItems;
    }

    /// <summary>Gets the group name.</summary>
    public string GroupName { get; }

    /// <summary>Gets the target path.</summary>
    public string TargetPath { get; }

    /// <summary>Gets a value indicating whether this was a preview.</summary>
    public bool DryRun { get; }

    /// <summary>Gets or sets a value indicating whether the run completed.</summary>
    public bool Success { get; set; }

    /// <summary>Gets or sets the error that stopped the run, if any.</summary>
    public string? Error { get; set; }

    /// <summary>Gets or sets the duration in seconds.</summary>
    public double DurationSeconds { get; set; }

    /// <summary>Gets or sets the number of symlinks created.</summary>
    public int LinksCreated { get; set; }

    /// <summary>Gets or sets the number of symlinks re-pointed.</summary>
    public int LinksUpdated { get; set; }

    /// <summary>Gets or sets the number of symlinks removed.</summary>
    public int LinksRemoved { get; set; }

    /// <summary>Gets or sets the number of directories created.</summary>
    public int DirectoriesCreated { get; set; }

    /// <summary>Gets or sets the number of directories removed.</summary>
    public int DirectoriesRemoved { get; set; }

    /// <summary>Gets or sets the total number of conflicts.</summary>
    public int ConflictCount { get; set; }

    /// <summary>Gets the reported conflicts (capped).</summary>
    public List<string> Conflicts { get; } = [];

    /// <summary>Gets the warnings (capped).</summary>
    public List<string> Warnings { get; } = [];

    /// <summary>Gets the reported changes (capped).</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Gets the source folders skipped because of a <c>.ignore</c> file (capped).</summary>
    public List<string> Skipped { get; } = [];

    /// <summary>Gets a value indicating whether anything was (or would be) changed.</summary>
    public bool HasChanges => LinksCreated + LinksUpdated + LinksRemoved + DirectoriesCreated + DirectoriesRemoved > 0;

    internal void AddConflict(string message)
    {
        ConflictCount++;
        AddCapped(Conflicts, message);
    }

    internal void AddWarning(string message) => AddCapped(Warnings, message);

    internal void AddChange(string message) => AddCapped(Changes, message);

    internal void AddSkipped(string path) => AddCapped(Skipped, path);

    private void AddCapped(List<string> list, string message)
    {
        if (list.Count < _maxItems)
        {
            list.Add(message);
        }
    }
}
