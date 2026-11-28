using Jellyfin.Plugin.CombineSameNameFolders.Merging;
using Jellyfin.Plugin.CombineSameNameFolders.Watching;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.CombineSameNameFolders;

/// <summary>
/// Registers the plugin services.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<MergeService>();
        serviceCollection.AddHostedService<SourceWatcherService>();
    }
}
