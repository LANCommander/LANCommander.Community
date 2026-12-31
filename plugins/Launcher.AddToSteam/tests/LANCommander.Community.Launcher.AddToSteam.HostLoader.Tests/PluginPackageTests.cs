using LANCommander.Launcher.Plugins.Extensions;
using LANCommander.PluginManagement;
using LANCommander.SDK.Plugins;
using LANCommander.SDK.Plugins.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NuGet.Frameworks;
using Xunit;

namespace LANCommander.Community.Launcher.AddToSteam.HostLoader.Tests;

/// <summary>
/// Installs and loads the built package with the launcher's own code. Run by eng/Test-Package.ps1,
/// which names the package. The plugin project isn't referenced, so only the packaged assembly can be loaded.
/// </summary>
public sealed class PluginPackageTests : IDisposable
{
    private const string PackageId = "LANCommander.Community.Launcher.AddToSteam";
    private const string PluginId = "bstanwell.add-to-steam";

    private static readonly string PackagePath = Required("LANCOMMANDER_ADDTOSTEAM_PACKAGE_PATH");
    private static readonly string PackageVersion = Required("LANCOMMANDER_ADDTOSTEAM_PACKAGE_VERSION");

    // Loaded assemblies stay locked on Windows until the process ends, so the script removes this
    private string _root = NewRoot();

    private readonly List<ServiceProvider> _hosts = [];

    public void Dispose() => _hosts.ForEach(host => host.Dispose());

    [Fact]
    public async Task Launchers_find_the_package_and_servers_do_not()
    {
        var feeds = Feeds();
        var found = await feeds.SearchAsync("", PluginPackageTypes.Launcher);

        Assert.Empty(found.Errors);

        var package = Assert.Single(found.Packages);

        Assert.Equal(PackageId, package.Id);
        Assert.Equal(PackageVersion, package.Version);
        Assert.Empty((await feeds.SearchAsync("", PluginPackageTypes.Server)).Packages);
    }

    [Theory]
    [InlineData("2.2.1")]
    [InlineData("2.2.2")]
    public async Task The_installed_package_loads_and_adds_its_menu_item_and_settings(string hostVersion)
    {
        await InstallAsync(hostVersion);

        var (plugin, services) = await StartAsync(hostVersion);

        Assert.Equal(PluginId, plugin.Plugin.Id);
        Assert.Equal(PackageVersion, plugin.Plugin.Version);
        Assert.Single(services.GetServices<IContextMenuExtension>());
        Assert.Equal("Steam", Assert.Single(services.GetServices<ISettingsPageExtension>()).Title);
    }

    [Fact]
    public async Task Settings_and_waiting_games_survive_a_restart_and_an_update()
    {
        await InstallAsync("2.2.1");

        var (plugin, services) = await StartAsync("2.2.1");
        var sync = AutoSync(plugin, services);

        // Without a window the plugin only notes changes, so this never reaches a real Steam
        Set(sync, "Enabled", true);
        await services.GetRequiredService<IPluginEventBus>().PublishAsync(new GameUninstalledEvent(Guid.NewGuid()));

        // This process has the first installation's files open, so a copy stands in for it after a restart
        var data = Path.Combine(_root, PackageId, "Data");
        _root = NewRoot();
        await InstallAsync("2.2.1");
        Directory.CreateDirectory(Path.Combine(_root, PackageId, "Data"));

        foreach (var file in Directory.GetFiles(data))
            File.Copy(file, Path.Combine(_root, PackageId, "Data", Path.GetFileName(file)));

        await InstallAsync("2.2.1");
        (plugin, services) = await StartAsync("2.2.1");
        sync = AutoSync(plugin, services);

        Assert.Equal(true, Get(sync, "Enabled"));
        Assert.Equal(1, Get(sync, "PendingCount"));
    }

    [Theory]
    [InlineData(PluginHost.Server, "2.2.1")]
    [InlineData(PluginHost.Launcher, "2.2.0")]
    [InlineData(PluginHost.Launcher, "2.2.1-rc.1")]
    [InlineData(PluginHost.Launcher, "2.3.0-beta.1")]
    [InlineData(PluginHost.Launcher, "2.3.0")]
    public void Other_hosts_and_untested_versions_are_refused(PluginHost host, string version)
    {
        using var stream = File.OpenRead(PackagePath);

        Assert.Throws<PluginPackageException>(() =>
            PluginPackageReader.Unpack(stream, _root, host, version, NuGetFramework.Parse("net10.0")));
    }

    [Fact]
    public async Task Only_the_plugin_itself_is_packaged()
    {
        await InstallAsync("2.2.1");

        Assert.Equal([PackageId + ".dll"], Directory.GetFiles(Path.Combine(_root, PackageId), "*.dll").Select(Path.GetFileName));
    }

    private static string NewRoot() => Directory.CreateDirectory(
        Path.Combine(Required("LANCOMMANDER_ADDTOSTEAM_PACKAGE_TEST_ROOT"), Guid.NewGuid().ToString("N"))).FullName;

    private static PluginFeedClient Feeds() =>
        new(() => [new PluginFeed("Test artifact", Path.GetDirectoryName(PackagePath)!)], () => true, NullLogger.Instance);

    private async Task InstallAsync(string hostVersion)
    {
        var staging = new PluginStaging(_root, Path.Combine(_root, ".staging"));
        var manager = new PluginPackageManager(PluginHost.Launcher, Feeds(), new PluginLoaderService(),
            staging, NullLogger.Instance, hostVersion, NuGetFramework.Parse("net10.0"));

        await using (var stream = File.OpenRead(PackagePath))
            Assert.Equal(PackageId, (await manager.InstallAsync(stream)).Folder);

        staging.ApplyPending(NullLogger.Instance);

        Assert.False(manager.RestartRequired);
    }

    private async Task<(LoadedPlugin Plugin, IServiceProvider Services)> StartAsync(string hostVersion)
    {
        var loader = new PluginLoaderService();
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(loader)
            .AddSingleton<IPluginEventBus, PluginEventBus>();

        loader.DiscoverAndConfigure(services, PluginHost.Launcher, _root, hostVersion, NullLogger.Instance);

        var plugin = Assert.Single(loader.Plugins);
        var provider = services.BuildServiceProvider();

        _hosts.Add(provider);

        Assert.True(await loader.InitializeAsync(plugin, provider));

        return (plugin, provider);
    }

    private static object AutoSync(LoadedPlugin plugin, IServiceProvider services)
        => services.GetRequiredService(plugin.Manifest.Assembly.GetType("LANCommander.Community.Launcher.AddToSteam.AutoSync", throwOnError: true)!);

    private static object? Get(object target, string property) => target.GetType().GetProperty(property)!.GetValue(target);
    private static void Set(object target, string property, object value) => target.GetType().GetProperty(property)!.SetValue(target, value);

    private static string Required(string variable) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"{variable} is not set. Run plugins/Launcher.AddToSteam/eng/Test-Package.ps1 against the built package.");
}
