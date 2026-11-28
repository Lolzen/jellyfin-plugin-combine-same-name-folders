using Jellyfin.Plugin.CombineSameNameFolders.Configuration;
using Jellyfin.Plugin.CombineSameNameFolders.Merging;
using MediaBrowser.Model.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.CombineSameNameFolders.Watching;

/// <summary>
/// Watches the source folders and triggers a (debounced) sync when files are added, removed or renamed.
/// </summary>
public sealed class SourceWatcherService : IHostedService, IDisposable
{
    private readonly MergeService _mergeService;
    private readonly ILogger<SourceWatcherService> _logger;
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly object _sync = new();
    private readonly CancellationTokenSource _stopping = new();
    private readonly Timer _debounceTimer;
    private TimeSpan _debounce = TimeSpan.FromSeconds(60);
    private string[] _ignorePatterns = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="SourceWatcherService"/> class.
    /// </summary>
    /// <param name="mergeService">Merge service.</param>
    /// <param name="logger">Logger.</param>
    public SourceWatcherService(MergeService mergeService, ILogger<SourceWatcherService> logger)
    {
        _mergeService = mergeService;
        _logger = logger;
        _debounceTimer = new Timer(_ => OnDebounceElapsed(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // The plugin instance may be created after hosted services start, so attach in the background.
        _ = AttachAsync();
        return Task.CompletedTask;
    }

    private async Task AttachAsync()
    {
        try
        {
            while (Plugin.Instance is null)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), _stopping.Token).ConfigureAwait(false);
            }

            var plugin = Plugin.Instance;
            plugin.ConfigurationChanged += OnConfigurationChanged;
            Rebuild(plugin.Configuration);
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not start source folder watcher");
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (Plugin.Instance is { } plugin)
        {
            plugin.ConfigurationChanged -= OnConfigurationChanged;
        }

        _stopping.Cancel();
        _debounceTimer.Change(Timeout.Infinite, Timeout.Infinite);
        DisposeWatchers();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        DisposeWatchers();
        _debounceTimer.Dispose();
        _stopping.Dispose();
    }

    private void OnConfigurationChanged(object? sender, BasePluginConfiguration configuration)
    {
        if (configuration is PluginConfiguration config)
        {
            Rebuild(config);
        }
    }

    private void Rebuild(PluginConfiguration config)
    {
        lock (_sync)
        {
            DisposeWatchers();
            _debounce = TimeSpan.FromSeconds(Math.Clamp(config.WatchDebounceSeconds, 5, 3600));
            _ignorePatterns = config.IgnorePatterns;

            if (!config.WatchSourceFolders)
            {
                return;
            }

            var sources = config.MergeGroups
                .Where(g => g.Enabled)
                .SelectMany(g => g.SourcePaths)
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .Distinct(StringComparer.Ordinal);

            foreach (var source in sources)
            {
                if (!Directory.Exists(source))
                {
                    continue;
                }

                try
                {
                    var watcher = new FileSystemWatcher(source)
                    {
                        IncludeSubdirectories = true,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                        InternalBufferSize = 64 * 1024
                    };
                    watcher.Created += OnChanged;
                    watcher.Deleted += OnChanged;
                    watcher.Renamed += OnChanged;
                    watcher.Error += OnError;
                    watcher.EnableRaisingEvents = true;
                    _watchers.Add(watcher);
                    _logger.LogInformation("Watching {Path} for changes", source);
                }
                catch (Exception ex)
                {
                    // e.g. inotify watch limit reached on very large trees – the scheduled task still works.
                    _logger.LogWarning(ex, "Could not watch {Path}; changes will be picked up by the scheduled task", source);
                }
            }
        }
    }

    private void OnChanged(object sender, FileSystemEventArgs e)
    {
        if (IsIgnoredPath(e.Name) || (e is RenamedEventArgs r && IsIgnoredPath(r.OldName) && IsIgnoredPath(e.Name)))
        {
            return;
        }

        _debounceTimer.Change(_debounce, Timeout.InfiniteTimeSpan);
    }

    private void OnError(object sender, ErrorEventArgs e)
    {
        _logger.LogWarning(e.GetException(), "File system watcher error, scheduling a full sync");
        _debounceTimer.Change(_debounce, Timeout.InfiniteTimeSpan);
    }

    private bool IsIgnoredPath(string? relativePath)
    {
        if (string.IsNullOrEmpty(relativePath))
        {
            return false;
        }

        foreach (var segment in relativePath.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var pattern in _ignorePatterns)
            {
                if (!string.IsNullOrWhiteSpace(pattern)
                    && System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(pattern.Trim(), segment, ignoreCase: true))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private async void OnDebounceElapsed()
    {
        try
        {
            _logger.LogInformation("Changes detected in source folders, running merge");
            await _mergeService.RunAsync(dryRun: false, progress: null, _stopping.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Merge after file system change failed");
        }
    }

    private void DisposeWatchers()
    {
        lock (_sync)
        {
            foreach (var watcher in _watchers)
            {
                watcher.EnableRaisingEvents = false;
                watcher.Dispose();
            }

            _watchers.Clear();
        }
    }
}
