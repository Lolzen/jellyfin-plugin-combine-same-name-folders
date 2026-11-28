namespace Jellyfin.Plugin.CombineSameNameFolders.Configuration;

/// <summary>
/// A set of source folders that are merged into one target folder.
/// </summary>
public class MergeGroup
{
    /// <summary>
    /// Gets or sets the display name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether this group is active.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the source folders. On a name conflict the earlier source wins.
    /// </summary>
    public string[] SourcePaths { get; set; } = [];

    /// <summary>
    /// Gets or sets the target folder that will contain the merged tree. Point the Jellyfin library here.
    /// </summary>
    public string TargetPath { get; set; } = string.Empty;
}
