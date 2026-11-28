using Jellyfin.Plugin.CombineSameNameFolders.Merging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.CombineSameNameFolders.Tests;

public sealed class FolderMergerTests : IDisposable
{
    private readonly string _root;
    private readonly FolderMerger _merger = new(NullLogger.Instance);

    public FolderMergerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "csnf-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    private string Hdd1 => Path.Combine(_root, "HDD1", "data");

    private string Hdd2 => Path.Combine(_root, "HDD2", "data");

    private string Hdd3 => Path.Combine(_root, "HDD3", "data");

    private string Target => Path.Combine(_root, "merged");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void ExampleFromReadme_MergesSameNameFolders()
    {
        CreateUserExample();

        var result = Merge();

        Assert.True(result.Success, result.Error);
        Assert.Equal(new[] { "Anime", "Hundevideos", "YT" }, TopLevel());

        // Anime exists on three disks -> real directory with merged content.
        var anime = Path.Combine(Target, "Anime");
        Assert.False(IsLink(anime));
        Assert.Equal(new[] { "Bleach", "Naruto", "One Piece" }, Names(anime));

        // Unique folders are linked as a whole.
        Assert.Equal(Path.Combine(Hdd1, "Hundevideos"), LinkTarget(Path.Combine(Target, "Hundevideos")));
        Assert.Equal(Path.Combine(Hdd3, "YT"), LinkTarget(Path.Combine(Target, "YT")));

        // Content is reachable through the merged tree.
        Assert.True(File.Exists(Path.Combine(Target, "Hundevideos", "bello.mp4")));
        Assert.True(File.Exists(Path.Combine(Target, "Anime", "Bleach", "S01E01.mkv")));
    }

    [Fact]
    public void NestedFolders_AreMergedOnEveryLevel()
    {
        Touch(Hdd1, "Anime", "Naruto", "Season 1", "E01.mkv");
        Touch(Hdd2, "Anime", "Naruto", "Season 1", "E02.mkv");
        Touch(Hdd2, "Anime", "Naruto", "Season 2", "E01.mkv");

        var result = Merge(Hdd1, Hdd2);

        Assert.True(result.Success, result.Error);
        var naruto = Path.Combine(Target, "Anime", "Naruto");
        Assert.False(IsLink(naruto));
        Assert.False(IsLink(Path.Combine(naruto, "Season 1")));
        Assert.Equal(new[] { "E01.mkv", "E02.mkv" }, Names(Path.Combine(naruto, "Season 1")));
        Assert.Equal(Path.Combine(Hdd2, "Anime", "Naruto", "Season 2"), LinkTarget(Path.Combine(naruto, "Season 2")));
    }

    [Fact]
    public void WithoutUniqueDirectoryLinks_OnlyFilesAreLinked()
    {
        CreateUserExample();

        var result = Merge(new MergeOptions { LinkUniqueDirectories = false });

        Assert.True(result.Success, result.Error);
        var dogs = Path.Combine(Target, "Hundevideos");
        Assert.False(IsLink(dogs));
        Assert.Equal(Path.Combine(Hdd1, "Hundevideos", "bello.mp4"), LinkTarget(Path.Combine(dogs, "bello.mp4")));
    }

    [Fact]
    public void SecondRun_ChangesNothing()
    {
        CreateUserExample();
        Merge();

        var second = Merge();

        Assert.True(second.Success, second.Error);
        Assert.False(second.HasChanges);
    }

    [Fact]
    public void DuplicateFile_FirstSourceWins_AndIsReported()
    {
        Touch(Hdd1, "Anime", "same.mkv");
        Touch(Hdd2, "Anime", "same.mkv");

        var result = Merge(Hdd1, Hdd2);

        Assert.Equal(1, result.ConflictCount);
        Assert.Equal(Path.Combine(Hdd1, "Anime", "same.mkv"), LinkTarget(Path.Combine(Target, "Anime", "same.mkv")));
    }

    [Fact]
    public void RemovedSourceContent_IsRemovedFromTarget()
    {
        CreateUserExample();
        Merge();

        Directory.Delete(Path.Combine(Hdd3, "YT"), recursive: true);
        File.Delete(Path.Combine(Hdd2, "Anime", "Naruto", "S01E02.mkv"));
        var result = Merge();

        Assert.True(result.Success, result.Error);
        Assert.False(Exists(Path.Combine(Target, "YT")));
        Assert.Equal(new[] { "S01E01.mkv" }, Names(Path.Combine(Target, "Anime", "Naruto")));
    }

    [Fact]
    public void FolderAppearingOnSecondDisk_TurnsLinkIntoMergedFolder_AndBack()
    {
        Touch(Hdd1, "Filme", "A.mkv");
        Touch(Hdd2, "Serien", "x.mkv");
        Merge(Hdd1, Hdd2);
        Assert.True(IsLink(Path.Combine(Target, "Filme")));

        Touch(Hdd2, "Filme", "B.mkv");
        Merge(Hdd1, Hdd2);
        var filme = Path.Combine(Target, "Filme");
        Assert.False(IsLink(filme));
        Assert.Equal(new[] { "A.mkv", "B.mkv" }, Names(filme));

        Directory.Delete(Path.Combine(Hdd2, "Filme"), recursive: true);
        Merge(Hdd1, Hdd2);
        Assert.Equal(Path.Combine(Hdd1, "Filme"), LinkTarget(filme));
    }

    [Fact]
    public void RealFilesInTarget_AreNeverDeleted()
    {
        Touch(Hdd1, "Anime", "Naruto", "E01.mkv");
        Touch(Hdd2, "Anime", "Bleach", "E01.mkv");
        Merge(Hdd1, Hdd2);

        // e.g. artwork saved by Jellyfin into the merged folder
        var poster = Path.Combine(Target, "Anime", "folder.jpg");
        File.WriteAllText(poster, "jpg");
        Directory.Delete(Path.Combine(Hdd2, "Anime"), recursive: true);
        Touch(Hdd2, "Other", "x.mkv");

        var result = Merge(Hdd1, Hdd2);

        Assert.True(result.Success, result.Error);
        Assert.True(File.Exists(poster));
        var anime = Path.Combine(Target, "Anime");
        Assert.False(IsLink(anime)); // cannot become a link while it holds real files
        Assert.Equal(new[] { "Naruto", "folder.jpg" }, Names(anime));
    }

    [Fact]
    public void MissingOrEmptySource_AbortsWithoutTouchingTarget()
    {
        CreateUserExample();
        Merge();
        var before = AllEntries();

        // Simulate an unmounted disk: mount point exists but is empty.
        Directory.Delete(Hdd2, recursive: true);
        Directory.CreateDirectory(Hdd2);
        var result = Merge();

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.Equal(before, AllEntries());
    }

    [Fact]
    public void DryRun_ChangesNothing_ButReportsChanges()
    {
        CreateUserExample();

        var result = Merge(new MergeOptions { DryRun = true });

        Assert.True(result.Success, result.Error);
        Assert.True(result.HasChanges);
        Assert.NotEmpty(result.Changes);
        Assert.False(Directory.Exists(Target));
    }

    [Fact]
    public void DryRun_OnExistingTree_MatchesRealRun()
    {
        Touch(Hdd1, "Filme", "A.mkv");
        Touch(Hdd2, "Serien", "x.mkv");
        Merge(Hdd1, Hdd2);
        Touch(Hdd2, "Filme", "B.mkv");

        var preview = Merge(new MergeOptions { DryRun = true }, Hdd1, Hdd2);
        var real = Merge(new MergeOptions(), Hdd1, Hdd2);

        Assert.Equal(real.LinksCreated, preview.LinksCreated);
        Assert.Equal(real.LinksRemoved, preview.LinksRemoved);
        Assert.Equal(real.DirectoriesCreated, preview.DirectoriesCreated);
        Assert.Equal(0, preview.ConflictCount);
    }

    [Fact]
    public void TargetInsideSource_IsRejected()
    {
        CreateUserExample();

        var result = _merger.Merge("g", new[] { Hdd1, Hdd2 }, Path.Combine(Hdd1, "merged"), new MergeOptions());

        Assert.False(result.Success);
        Assert.Contains("nicht in der Quelle", result.Error);
    }

    [Fact]
    public void TargetInsideSource_ViaSymlinkedShareName_IsRejected()
    {
        CreateUserExample();

        // Like QNAP: /share/Multimedia -> /share/CACHEDEV1_DATA/Multimedia
        var shareAlias = Path.Combine(_root, "share-alias");
        Directory.CreateSymbolicLink(shareAlias, Path.Combine(_root, "HDD1"));

        var result = _merger.Merge("g", new[] { Path.Combine(shareAlias, "data"), Hdd2 }, Path.Combine(Hdd1, "merged"), new MergeOptions());

        Assert.False(result.Success);
        Assert.Contains("nicht in der Quelle", result.Error);
        Assert.False(Directory.Exists(Path.Combine(Hdd1, "merged")));
    }

    [Fact]
    public void SameSourceUnderTwoNames_IsRejected()
    {
        CreateUserExample();
        var alias = Path.Combine(_root, "alias-data");
        Directory.CreateSymbolicLink(alias, Hdd1);

        var result = _merger.Merge("g", new[] { Hdd1, alias }, Target, new MergeOptions());

        Assert.False(result.Success);
        Assert.Contains("überschneiden sich", result.Error);
    }

    [Fact]
    public void ResolveRealPath_ResolvesSymlinkedParents_AndKeepsMissingTail()
    {
        Directory.CreateDirectory(Hdd1);
        var alias = Path.Combine(_root, "alias");
        Directory.CreateSymbolicLink(alias, Path.Combine(_root, "HDD1"));

        Assert.Equal(Path.Combine(Hdd1, "not", "yet"), FolderMerger.ResolveRealPath(Path.Combine(alias, "data", "not", "yet")));
    }

    [Fact]
    public void EmptyDotIgnore_HidesFolder_AndRemovesExistingLink()
    {
        CreateUserExample();
        Merge();
        Assert.True(IsLink(Path.Combine(Target, "YT")));

        File.WriteAllText(Path.Combine(Hdd3, "YT", ".ignore"), string.Empty);
        var result = Merge();

        Assert.True(result.Success, result.Error);
        Assert.False(Exists(Path.Combine(Target, "YT")));
        Assert.Contains(Path.Combine(Hdd3, "YT"), result.Skipped);
    }

    [Fact]
    public void EmptyDotIgnore_OnOneDisk_KeepsSameFolderFromOtherDisks()
    {
        Touch(Hdd1, "twitch", "a.mp4");
        Touch(Hdd2, "twitch", "b.mp4");
        File.WriteAllText(Path.Combine(Hdd1, "twitch", ".ignore"), "\n");

        Merge(Hdd1, Hdd2);

        // Only HDD2 contributes, so the folder is linked to HDD2 and the .ignore is not carried over.
        var twitch = Path.Combine(Target, "twitch");
        Assert.Equal(Path.Combine(Hdd2, "twitch"), LinkTarget(twitch));
        Assert.Equal(new[] { "b.mp4" }, Names(twitch));
    }

    [Fact]
    public void DotIgnoreWithRules_IsLinkedForJellyfinToEvaluate()
    {
        Touch(Hdd1, "Anime", "a.mkv");
        Touch(Hdd2, "Anime", "b.mkv");
        File.WriteAllText(Path.Combine(Hdd1, "Anime", ".ignore"), "*.nfo\n");

        Merge(Hdd1, Hdd2);

        Assert.Equal(new[] { ".ignore", "a.mkv", "b.mkv" }, Names(Path.Combine(Target, "Anime")));
    }

    [Fact]
    public void DotIgnoreInSourceRoot_SkipsWholeSource()
    {
        CreateUserExample();
        File.WriteAllText(Path.Combine(Hdd3, ".ignore"), string.Empty);

        var result = Merge();

        Assert.True(result.Success, result.Error);
        Assert.Equal(new[] { "Anime", "Hundevideos" }, TopLevel());
        Assert.Equal(new[] { "Naruto", "One Piece" }, Names(Path.Combine(Target, "Anime")));
    }

    [Fact]
    public void DotIgnore_CanBeDisabled()
    {
        CreateUserExample();
        File.WriteAllText(Path.Combine(Hdd3, "YT", ".ignore"), string.Empty);

        Merge(new MergeOptions { RespectDotIgnore = false });

        Assert.True(IsLink(Path.Combine(Target, "YT")));
    }

    [Fact]
    public void IgnoredNames_AreSkipped()
    {
        CreateUserExample();
        Touch(Hdd1, "Anime", ".@__thumb", "t.jpg");
        Touch(Hdd2, "@Recycle", "old.mkv");

        Merge(new MergeOptions { IgnorePatterns = new[] { ".@__thumb", "@Recycle" } });

        Assert.False(Exists(Path.Combine(Target, "Anime", ".@__thumb")));
        Assert.False(Exists(Path.Combine(Target, "@Recycle")));
    }

    [Fact]
    public void CaseInsensitiveNames_MergesDifferentSpelling()
    {
        Touch(Hdd1, "Anime", "a.mkv");
        Touch(Hdd2, "anime", "b.mkv");

        Merge(new MergeOptions { CaseInsensitiveNames = true }, Hdd1, Hdd2);

        Assert.Equal(new[] { "Anime" }, TopLevel());
        Assert.Equal(new[] { "a.mkv", "b.mkv" }, Names(Path.Combine(Target, "Anime")));
    }

    private void CreateUserExample()
    {
        Touch(Hdd1, "Anime", "Naruto", "S01E01.mkv");
        Touch(Hdd1, "Hundevideos", "bello.mp4");
        Touch(Hdd2, "Anime", "Naruto", "S01E02.mkv");
        Touch(Hdd2, "Anime", "One Piece", "E1000.mkv");
        Touch(Hdd3, "Anime", "Bleach", "S01E01.mkv");
        Touch(Hdd3, "YT", "video.webm");
    }

    private MergeResult Merge(MergeOptions? options = null)
        => Merge(options ?? new MergeOptions(), Hdd1, Hdd2, Hdd3);

    private MergeResult Merge(params string[] sources) => Merge(new MergeOptions(), sources);

    private MergeResult Merge(MergeOptions options, params string[] sources)
        => _merger.Merge("test", sources, Target, options);

    private static void Touch(string root, params string[] parts)
    {
        var path = Path.Combine(new[] { root }.Concat(parts).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, path);
    }

    private string[] TopLevel() => Names(Target);

    private static string[] Names(string dir)
        => Directory.EnumerateFileSystemEntries(dir).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray()!;

    private static bool IsLink(string path) => new FileInfo(path).LinkTarget is not null;

    private static string? LinkTarget(string path) => new FileInfo(path).LinkTarget;

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path) || IsLink(path);

    private string[] AllEntries()
        => Directory.EnumerateFileSystemEntries(Target, "*", new EnumerationOptions { RecurseSubdirectories = false, AttributesToSkip = 0 })
            .SelectMany(e => IsLink(e) ? new[] { e + " -> " + LinkTarget(e) } : new[] { e }.Concat(Directory.Exists(e) ? Directory.EnumerateFileSystemEntries(e) : Array.Empty<string>()))
            .OrderBy(e => e, StringComparer.Ordinal)
            .ToArray();
}
