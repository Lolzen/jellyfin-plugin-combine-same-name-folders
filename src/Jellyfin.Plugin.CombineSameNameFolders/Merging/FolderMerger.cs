using System.Diagnostics;
using System.IO.Enumeration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.CombineSameNameFolders.Merging;

/// <summary>
/// Builds and maintains a merged folder tree made of real directories and symlinks.
/// </summary>
/// <remarks>
/// <para>For every relative path that exists in at least one source, the target contains:</para>
/// <list type="bullet">
/// <item>a symlink to the file (first source wins on conflicts),</item>
/// <item>a symlink to the directory if it exists in exactly one source (optional), or</item>
/// <item>a real directory whose content is merged recursively.</item>
/// </list>
/// <para>Safety rules: the merger never deletes or modifies anything inside the sources, and inside the
/// target it only ever deletes symlinks and empty directories. Real files in the target (e.g. metadata
/// written by Jellyfin) are left alone.</para>
/// </remarks>
public sealed class FolderMerger
{
    private static readonly EnumerationOptions _enumerationOptions = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false
    };

    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="FolderMerger"/> class.
    /// </summary>
    /// <param name="logger">Logger.</param>
    public FolderMerger(ILogger logger)
    {
        _logger = logger;
    }

    private enum DirectoryState
    {
        Blocked,
        Exists,
        Pending
    }

    /// <summary>
    /// Merges the sources into the target.
    /// </summary>
    /// <param name="groupName">Name used in messages.</param>
    /// <param name="sourcePaths">Source folders, in priority order.</param>
    /// <param name="targetPath">Target folder.</param>
    /// <param name="options">Options.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The result.</returns>
    public MergeResult Merge(
        string groupName,
        IReadOnlyList<string> sourcePaths,
        string targetPath,
        MergeOptions options,
        CancellationToken cancellationToken = default)
    {
        var result = new MergeResult(groupName, targetPath, options.DryRun, options.MaxReportedItems);
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var target = NormalizePath(targetPath, "Zielpfad");
            var sources = PrepareSources(sourcePaths, options, result);
            ValidateLayout(sources, target);

            if (options.RespectDotIgnore)
            {
                foreach (var ignored in sources.Where(HasBlockingDotIgnore).ToList())
                {
                    result.AddSkipped(ignored);
                    sources.Remove(ignored);
                }
            }

            var context = new Context(options, result, target, cancellationToken);
            var state = DirectoryState.Exists;
            if (!Directory.Exists(target))
            {
                if (File.Exists(target))
                {
                    throw new MergeValidationException($"Der Zielpfad '{target}' ist eine Datei und kein Ordner.");
                }

                CreateDirectory(context, target);
                state = options.DryRun ? DirectoryState.Pending : DirectoryState.Exists;
            }

            SyncDirectory(context, sources, target, state == DirectoryState.Exists);
            result.Success = true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (MergeValidationException ex)
        {
            result.Error = ex.Message;
            _logger.LogWarning("Merge group '{Group}' skipped: {Message}", groupName, ex.Message);
        }
        catch (Exception ex)
        {
            result.Error = ex.Message;
            _logger.LogError(ex, "Merge group '{Group}' failed", groupName);
        }

        result.DurationSeconds = stopwatch.Elapsed.TotalSeconds;
        return result;
    }

    internal static string NormalizePath(string path, string label)
    {
        var trimmed = path?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new MergeValidationException($"{label} ist leer.");
        }

        if (!Path.IsPathFullyQualified(trimmed))
        {
            throw new MergeValidationException($"{label} '{trimmed}' muss ein absoluter Pfad sein.");
        }

        var full = Path.GetFullPath(trimmed);
        var root = Path.GetPathRoot(full) ?? string.Empty;
        return full.Length > root.Length ? Path.TrimEndingDirectorySeparator(full) : full;
    }

    internal static bool IsSameOrInside(string path, string parent)
    {
        if (string.Equals(path, parent, StringComparison.Ordinal))
        {
            return true;
        }

        var prefix = parent.EndsWith(Path.DirectorySeparatorChar) ? parent : parent + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.Ordinal);
    }

    private static List<string> PrepareSources(IReadOnlyList<string> sourcePaths, MergeOptions options, MergeResult result)
    {
        var normalized = new List<string>();
        foreach (var raw in sourcePaths)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var path = NormalizePath(raw, "Quellpfad");
            if (!normalized.Contains(path, StringComparer.Ordinal))
            {
                normalized.Add(path);
            }
        }

        if (normalized.Count == 0)
        {
            throw new MergeValidationException("Es ist kein Quellpfad angegeben.");
        }

        var available = new List<string>();
        foreach (var source in normalized)
        {
            string? problem = null;
            if (!Directory.Exists(source))
            {
                problem = $"Quellpfad '{source}' existiert nicht.";
            }
            else if (!Directory.EnumerateFileSystemEntries(source, "*", _enumerationOptions).Any())
            {
                problem = $"Quellpfad '{source}' ist leer (Laufwerk nicht eingehängt?).";
            }

            if (problem is null)
            {
                available.Add(source);
            }
            else if (options.AbortIfSourceMissing)
            {
                throw new MergeValidationException(problem + " Abbruch, damit keine Links entfernt werden.");
            }
            else
            {
                result.AddWarning(problem);
                if (Directory.Exists(source))
                {
                    available.Add(source);
                }
            }
        }

        if (available.Count == 0)
        {
            throw new MergeValidationException("Keiner der Quellpfade ist verfügbar.");
        }

        return available;
    }

    private static void ValidateLayout(List<string> sources, string target)
    {
        // Compare both the configured paths and the real paths (symlinks resolved). On a NAS,
        // "/share/Multimedia" is often a symlink to "/share/CACHEDEV1_DATA/Multimedia".
        var realTarget = ResolveRealPath(target);
        var realSources = sources.Select(ResolveRealPath).ToList();

        for (var i = 0; i < sources.Count; i++)
        {
            var source = sources[i];
            var realSource = realSources[i];

            if (IsSameOrInside(target, source) || IsSameOrInside(realTarget, realSource))
            {
                throw new MergeValidationException($"Der Zielpfad '{target}' darf nicht in der Quelle '{source}' liegen.");
            }

            if (IsSameOrInside(source, target) || IsSameOrInside(realSource, realTarget))
            {
                throw new MergeValidationException($"Die Quelle '{source}' darf nicht im Zielpfad '{target}' liegen.");
            }

            for (var j = 0; j < sources.Count; j++)
            {
                if (i != j && (IsSameOrInside(source, sources[j]) || IsSameOrInside(realSource, realSources[j])))
                {
                    throw new MergeValidationException($"Die Quellen '{source}' und '{sources[j]}' überschneiden sich (gleicher oder verschachtelter Ordner).");
                }
            }
        }
    }

    /// <summary>
    /// Resolves all symlinks in an absolute path (like realpath). Parts that do not exist yet are kept as they are.
    /// </summary>
    internal static string ResolveRealPath(string path)
    {
        var root = Path.GetPathRoot(path) ?? string.Empty;
        var parts = path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        var current = root;
        for (var i = 0; i < parts.Length; i++)
        {
            current = Path.Combine(current, parts[i]);
            try
            {
                var info = new FileInfo(current);
                if (info.LinkTarget is null)
                {
                    if (!info.Exists && !Directory.Exists(current))
                    {
                        // Does not exist (yet): append the rest unchanged.
                        return Path.Combine([current, .. parts[(i + 1)..]]);
                    }

                    continue;
                }

                var final = info.ResolveLinkTarget(returnFinalTarget: true);
                if (final is null)
                {
                    continue;
                }

                // The link target may itself contain symlinked parent folders.
                current = final.FullName == current ? current : ResolveRealPath(Path.GetFullPath(final.FullName));
            }
            catch (IOException)
            {
                // e.g. symlink loop – keep the path as configured.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return current.Length > root.Length ? Path.TrimEndingDirectorySeparator(current) : current;
    }

    private static bool IsSymlink(FileSystemInfo info) => info.LinkTarget is not null;

    /// <summary>
    /// Returns true when the directory contains a <c>.ignore</c> file without rules. Jellyfin hides such a
    /// folder completely. An <c>.ignore</c> file with rules is merged like any other file, so Jellyfin applies
    /// its patterns itself.
    /// </summary>
    internal static bool HasBlockingDotIgnore(string directory)
    {
        var path = Path.Combine(directory, ".ignore");
        try
        {
            return File.Exists(path) && string.IsNullOrWhiteSpace(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Exists but unreadable: treat it like Jellyfin would treat an empty file.
            return true;
        }
    }

    private static IEnumerable<FileSystemInfo> Enumerate(string directory)
        => new DirectoryInfo(directory).EnumerateFileSystemInfos("*", _enumerationOptions);

    private void SyncDirectory(Context ctx, IReadOnlyList<string> sourceDirs, string targetDir, bool targetExists)
    {
        ctx.CancellationToken.ThrowIfCancellationRequested();

        // 1. Collect what the merged directory should contain.
        var desired = new Dictionary<string, DesiredEntry>(ctx.NameComparer);
        var order = new List<DesiredEntry>();
        foreach (var sourceDir in sourceDirs)
        {
            IEnumerable<FileSystemInfo> entries;
            try
            {
                entries = Enumerate(sourceDir).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ctx.Result.AddWarning($"Ordner '{sourceDir}' konnte nicht gelesen werden: {ex.Message}");
                continue;
            }

            foreach (var entry in entries)
            {
                if (ctx.IsIgnored(entry.Name))
                {
                    continue;
                }

                bool isDirectory;
                if (IsSymlink(entry))
                {
                    isDirectory = Directory.Exists(entry.FullName);
                    if (!isDirectory && !File.Exists(entry.FullName))
                    {
                        ctx.Result.AddWarning($"Defekter Symlink in der Quelle übersprungen: '{entry.FullName}'.");
                        continue;
                    }
                }
                else
                {
                    isDirectory = entry is DirectoryInfo;
                }

                if (isDirectory && ctx.Options.RespectDotIgnore && HasBlockingDotIgnore(entry.FullName))
                {
                    ctx.Result.AddSkipped(entry.FullName);
                    continue;
                }

                if (!desired.TryGetValue(entry.Name, out var item))
                {
                    item = new DesiredEntry(entry.Name, isDirectory);
                    desired.Add(entry.Name, item);
                    order.Add(item);
                }
                else if (item.IsDirectory != isDirectory)
                {
                    ctx.Result.AddConflict(
                        $"'{ctx.Relative(Path.Combine(targetDir, item.Name))}' ist in '{item.Sources[0]}' ein {(item.IsDirectory ? "Ordner" : "Datei")}, "
                        + $"in '{entry.FullName}' aber nicht – '{item.Sources[0]}' wird verwendet.");
                    continue;
                }

                item.Sources.Add(entry.FullName);
            }
        }

        // 2. Look at what the target currently contains.
        var existing = new Dictionary<string, FileSystemInfo>(StringComparer.Ordinal);
        if (targetExists)
        {
            foreach (var entry in Enumerate(targetDir))
            {
                existing[entry.Name] = entry;
            }
        }

        // 3. Create / update.
        foreach (var item in order)
        {
            var path = Path.Combine(targetDir, item.Name);
            existing.Remove(item.Name, out var current);

            if (!item.IsDirectory)
            {
                if (item.Sources.Count > 1)
                {
                    ctx.Result.AddConflict(
                        $"Datei '{ctx.Relative(path)}' existiert mehrfach ({string.Join(", ", item.Sources)}) – '{item.Sources[0]}' wird verwendet.");
                }

                EnsureLink(ctx, path, item.Sources[0], current, isDirectoryLink: false);
                continue;
            }

            var linkWhole = item.Sources.Count == 1
                && ctx.Options.LinkUniqueDirectories
                && (current is null || IsSymlink(current) || current is not DirectoryInfo || CanBeReplacedByLink(ctx, current.FullName));

            if (linkWhole)
            {
                EnsureLink(ctx, path, item.Sources[0], current, isDirectoryLink: true);
                continue;
            }

            var state = EnsureRealDirectory(ctx, path, current);
            if (state != DirectoryState.Blocked)
            {
                SyncDirectory(ctx, item.Sources, path, state == DirectoryState.Exists);
            }
        }

        // 4. Remove what no longer belongs here.
        foreach (var stale in existing.Values)
        {
            if (ctx.IsIgnored(stale.Name))
            {
                continue;
            }

            if (IsSymlink(stale))
            {
                DeleteLink(ctx, stale.FullName);
            }
            else if (stale is DirectoryInfo)
            {
                CleanTree(ctx, stale.FullName);
            }

            // Real files are kept on purpose (e.g. metadata/artwork saved by Jellyfin).
        }
    }

    private void EnsureLink(Context ctx, string path, string linkTarget, FileSystemInfo? current, bool isDirectoryLink)
    {
        if (current is null)
        {
            CreateLink(ctx, path, linkTarget, isDirectoryLink);
            return;
        }

        if (IsSymlink(current))
        {
            if (string.Equals(current.LinkTarget, linkTarget, StringComparison.Ordinal))
            {
                return;
            }

            ctx.Result.LinksUpdated++;
            ctx.Result.AddChange($"~ {ctx.Relative(path)} → {linkTarget}");
            if (!ctx.Options.DryRun)
            {
                File.Delete(path);
                CreateSymlink(path, linkTarget, isDirectoryLink);
            }

            return;
        }

        if (current is DirectoryInfo && isDirectoryLink)
        {
            // Only reached when the directory holds nothing but links / empty directories.
            CleanTree(ctx, path);
            CreateLink(ctx, path, linkTarget, isDirectoryLink);
            return;
        }

        ctx.Result.AddConflict(
            $"Im Ziel existiert bereits {(current is DirectoryInfo ? "ein echter Ordner" : "eine echte Datei")} '{ctx.Relative(path)}' – wird nicht ersetzt.");
    }

    private DirectoryState EnsureRealDirectory(Context ctx, string path, FileSystemInfo? current)
    {
        if (current is null)
        {
            CreateDirectory(ctx, path);
            return ctx.Options.DryRun ? DirectoryState.Pending : DirectoryState.Exists;
        }

        if (IsSymlink(current))
        {
            DeleteLink(ctx, path);
            CreateDirectory(ctx, path);
            return ctx.Options.DryRun ? DirectoryState.Pending : DirectoryState.Exists;
        }

        if (current is DirectoryInfo)
        {
            return DirectoryState.Exists;
        }

        ctx.Result.AddConflict($"Im Ziel existiert eine echte Datei '{ctx.Relative(path)}', an deren Stelle ein Ordner gehört – übersprungen.");
        return DirectoryState.Blocked;
    }

    /// <summary>
    /// Returns true when the directory only contains symlinks and (recursively) such directories.
    /// </summary>
    private static bool CanBeReplacedByLink(Context ctx, string directory)
    {
        foreach (var entry in Enumerate(directory))
        {
            if (IsSymlink(entry))
            {
                continue;
            }

            if (ctx.IsIgnored(entry.Name) || entry is not DirectoryInfo || !CanBeReplacedByLink(ctx, entry.FullName))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Removes all symlinks and empty directories below (and including) the directory.
    /// </summary>
    /// <returns>True when the directory was (or would be) removed completely.</returns>
    private bool CleanTree(Context ctx, string directory)
    {
        var empty = true;
        foreach (var entry in Enumerate(directory).ToList())
        {
            if (IsSymlink(entry))
            {
                DeleteLink(ctx, entry.FullName);
            }
            else if (entry is DirectoryInfo && !ctx.IsIgnored(entry.Name))
            {
                empty &= CleanTree(ctx, entry.FullName);
            }
            else
            {
                empty = false;
            }
        }

        if (empty)
        {
            ctx.Result.DirectoriesRemoved++;
            ctx.Result.AddChange($"- {ctx.Relative(directory)}/");
            if (!ctx.Options.DryRun)
            {
                Directory.Delete(directory, recursive: false);
            }
        }

        return empty;
    }

    private static void CreateLink(Context ctx, string path, string linkTarget, bool isDirectoryLink)
    {
        ctx.Result.LinksCreated++;
        ctx.Result.AddChange($"+ {ctx.Relative(path)}{(isDirectoryLink ? "/" : string.Empty)} → {linkTarget}");
        if (!ctx.Options.DryRun)
        {
            CreateSymlink(path, linkTarget, isDirectoryLink);
        }
    }

    private static void CreateSymlink(string path, string linkTarget, bool isDirectoryLink)
    {
        if (isDirectoryLink)
        {
            Directory.CreateSymbolicLink(path, linkTarget);
        }
        else
        {
            File.CreateSymbolicLink(path, linkTarget);
        }
    }

    private static void DeleteLink(Context ctx, string path)
    {
        ctx.Result.LinksRemoved++;
        ctx.Result.AddChange($"- {ctx.Relative(path)}");
        if (!ctx.Options.DryRun)
        {
            // Deleting a symlink removes only the link, never its target.
            File.Delete(path);
        }
    }

    private static void CreateDirectory(Context ctx, string path)
    {
        ctx.Result.DirectoriesCreated++;
        ctx.Result.AddChange($"+ {ctx.Relative(path)}/ (Ordner)");
        if (!ctx.Options.DryRun)
        {
            Directory.CreateDirectory(path);
        }
    }

    private sealed class DesiredEntry
    {
        public DesiredEntry(string name, bool isDirectory)
        {
            Name = name;
            IsDirectory = isDirectory;
        }

        public string Name { get; }

        public bool IsDirectory { get; }

        public List<string> Sources { get; } = [];
    }

    private sealed class Context
    {
        public Context(MergeOptions options, MergeResult result, string targetRoot, CancellationToken cancellationToken)
        {
            Options = options;
            Result = result;
            TargetRoot = targetRoot;
            CancellationToken = cancellationToken;
            NameComparer = options.CaseInsensitiveNames ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        }

        public MergeOptions Options { get; }

        public MergeResult Result { get; }

        public string TargetRoot { get; }

        public CancellationToken CancellationToken { get; }

        public StringComparer NameComparer { get; }

        public bool IsIgnored(string name)
        {
            foreach (var pattern in Options.IgnorePatterns)
            {
                if (!string.IsNullOrWhiteSpace(pattern) && FileSystemName.MatchesSimpleExpression(pattern.Trim(), name, ignoreCase: true))
                {
                    return true;
                }
            }

            return false;
        }

        public string Relative(string path) => Path.GetRelativePath(TargetRoot, path);
    }
}
