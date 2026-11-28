namespace Jellyfin.Plugin.CombineSameNameFolders.Merging;

/// <summary>
/// Thrown when a merge group is configured in a way that cannot be processed safely.
/// </summary>
public sealed class MergeValidationException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MergeValidationException"/> class.
    /// </summary>
    /// <param name="message">Message.</param>
    public MergeValidationException(string message)
        : base(message)
    {
    }
}
