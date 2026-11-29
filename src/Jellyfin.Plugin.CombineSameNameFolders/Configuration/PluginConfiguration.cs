using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.CombineSameNameFolders.Configuration;

/// <summary>
/// Plugin configuration.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Default names (glob patterns) that are never merged, e.g. NAS system folders.
    /// </summary>
    public static readonly string[] DefaultIgnorePatterns =
    [
        ".@__thumb",
        ".@__desc",
        ".@__qini",
        "@Recycle",
        "@Recently-Snapshot",
        "@eaDir",
        "#recycle",
        "#snapshot",
        "lost+found",
        "*.fifo",
        ".Trash-*",
        ".DS_Store",
        "Thumbs.db",
        "desktop.ini"
    ];

    /// <summary>
    /// Gets or sets the merge groups. Each group merges several source paths into one target path.
    /// </summary>
    public MergeGroup[] MergeGroups { get; set; } = [];

    /// <summary>
    /// Gets or sets file/folder name patterns (wildcards * and ?) that are skipped.
    /// </summary>
    public string[] IgnorePatterns { get; set; } = DefaultIgnorePatterns;

    /// <summary>
    /// Gets or sets a value indicating whether a folder that exists in only one source
    /// is linked as a whole (one directory symlink) instead of being rebuilt file by file.
    /// </summary>
    public bool LinkUniqueDirectories { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether folders with an empty <c>.ignore</c> file are left out,
    /// like Jellyfin does in a library.
    /// </summary>
    public bool RespectDotIgnore { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether names are compared case-insensitively ("Anime" == "anime").
    /// </summary>
    public bool CaseInsensitiveNames { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a group is skipped when one of its sources is missing or empty
    /// (e.g. a disk is not mounted). Prevents mass removal of links.
    /// </summary>
    public bool AbortIfSourceMissing { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether source folders are watched for changes.
    /// </summary>
    public bool WatchSourceFolders { get; set; } = true;

    /// <summary>
    /// Gets or sets the delay in seconds after the last detected change before a sync runs.
    /// </summary>
    public int WatchDebounceSeconds { get; set; } = 60;

    /// <summary>
    /// Gets or sets a value indicating whether a library scan is queued after a sync that changed something.
    /// </summary>
    public bool TriggerLibraryScan { get; set; } = true;
}
