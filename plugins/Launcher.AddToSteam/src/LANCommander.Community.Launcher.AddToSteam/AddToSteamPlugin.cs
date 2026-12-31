using System.Reflection;
using LANCommander.Launcher.Plugins.Extensions;
using LANCommander.SDK.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

[assembly: LANCommanderPlugin(
    typeof(LANCommander.Community.Launcher.AddToSteam.AddToSteamPlugin),
    Id = LANCommander.Community.Launcher.AddToSteam.AddToSteamPlugin.PluginId,
    Hosts = PluginHost.Launcher,
    MinHostVersion = "2.2.1",
    MaxHostVersion = "2.2.2")]

namespace LANCommander.Community.Launcher.AddToSteam;

public sealed class AddToSteamPlugin : IPlugin
{
    public const string PluginId = "bstanwell.add-to-steam";

    public string Id => PluginId;
    public string Name => "Add to Steam";
    public string Version => typeof(AddToSteamPlugin).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
    public string Author => "bstanwell";

    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IContextMenuExtension, AddToSteamMenu>();
        services.AddSingleton<ISettingsPageExtension, AutoSyncSettingsSection>();
        services.AddSingleton<AutoSync>();

        // The server registers this for every plugin, the launcher doesn't
        services.TryAddSingleton<IPluginSettings<AutoSyncSettings>, PluginSettings<AutoSyncSettings>>();
    }

    public Task InitializeAsync(PluginContext context, CancellationToken cancellationToken)
    {
        context.Services.GetRequiredService<AutoSync>().Start();

        return Task.CompletedTask;
    }
}
