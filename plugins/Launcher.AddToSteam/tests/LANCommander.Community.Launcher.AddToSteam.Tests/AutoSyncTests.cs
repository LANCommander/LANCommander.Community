using System.Diagnostics;
using LANCommander.Community.Launcher.AddToSteam.Steam;
using LANCommander.SDK.Plugins;
using LANCommander.SDK.Plugins.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LANCommander.Community.Launcher.AddToSteam.Tests;

/// <summary>Games follow installs and uninstalls into Steam, but only while it is closed, and only when asked to.</summary>
public sealed class AutoSyncTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lancommander-steam-sync-" + Guid.NewGuid().ToString("N"));
    private readonly ServiceProvider _services = new ServiceCollection().BuildServiceProvider();
    private readonly PluginEventBus _events = new(NullLogger<PluginEventBus>.Instance);
    private readonly MemorySettings _settings = new();
    private readonly HashSet<Guid> _addons = [];
    private readonly AutoSync _sync;
    private readonly Guid _game = Guid.NewGuid();

    private volatile bool _steamRunning;

    private string Config => Path.Combine(_root, "userdata", "271", "config");
    private string Shortcuts => Path.Combine(Config, "shortcuts.vdf");

    public AutoSyncTests()
    {
        Directory.CreateDirectory(Config);

        _sync = Create();
        _sync.Enabled = true;
        _sync.Start();
    }

    public void Dispose()
    {
        // Lets a wait still under way end before its folder goes
        _sync.Enabled = false;
        _services.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task Games_are_added_and_removed_as_they_are_installed_and_uninstalled()
    {
        await InstallAsync(_game);
        await SettledAsync();
        Assert.Equal([_game.ToString()], Names());

        await UninstallAsync(_game);
        await SettledAsync();
        Assert.Empty(Names());
    }

    [Fact]
    public async Task Changes_wait_for_Steam_to_close()
    {
        _steamRunning = true;

        await InstallAsync(_game);
        await Task.Delay(200);

        Assert.Equal(1, _sync.PendingCount);
        Assert.False(File.Exists(Shortcuts));

        _steamRunning = false;
        await SettledAsync();

        Assert.Equal([_game.ToString()], Names());
    }

    [Fact]
    public async Task Waiting_changes_are_saved_and_made_by_the_next_launcher()
    {
        _steamRunning = true;

        await InstallAsync(_game);

        Assert.Equal([_game.ToString()], _settings.Saved.PendingAdd);

        var next = Create();
        next.IsSteamRunning = _ => false;
        next.Start();
        await SettledAsync();

        Assert.Equal([_game.ToString()], Names());
    }

    [Fact]
    public async Task The_latest_change_to_a_game_wins()
    {
        _steamRunning = true;

        await InstallAsync(_game);
        await UninstallAsync(_game);

        Assert.Empty(_settings.Current.PendingAdd);
        Assert.Equal([_game.ToString()], _settings.Current.PendingRemove);
    }

    [Fact]
    public async Task Nothing_happens_when_it_is_off()
    {
        _steamRunning = true;
        await InstallAsync(_game);

        _sync.Enabled = false;
        Assert.Equal(0, _sync.PendingCount);

        await InstallAsync(_game);
        Assert.Equal(0, _sync.PendingCount);
    }

    [Fact]
    public async Task An_addon_is_not_added_on_its_own()
    {
        _addons.Add(_game);

        await InstallAsync(_game);

        Assert.Equal(0, _sync.PendingCount);
    }

    [Fact]
    public async Task A_file_in_use_is_tried_again()
    {
        await using (File.Create(Shortcuts + ".lancommander.tmp"))
        {
            await InstallAsync(_game);
            await Task.Delay(100);

            // Only Windows refuses to write to a file another process has open
            if (OperatingSystem.IsWindows())
                Assert.Equal(1, _sync.PendingCount);
        }

        await SettledAsync();
        Assert.Equal([_game.ToString()], Names());
    }

    private AutoSync Create() => new(_services, _events, _settings, NullLogger<AutoSync>.Instance)
    {
        FindSteam = () => new SteamInstallation(_root),
        IsSteamRunning = _ => _steamRunning,
        ReadIsPlayable = id => Task.FromResult(!_addons.Contains(id)),
        ReadGame = id => Task.FromResult<SteamGame?>(new SteamGame(id, id.ToString())),
        HasWindow = () => true,
        PollInterval = TimeSpan.FromMilliseconds(50),
    };

    private Task InstallAsync(Guid id) => _events.PublishAsync(new GameInstalledEvent(id, string.Empty));
    private Task UninstallAsync(Guid id) => _events.PublishAsync(new GameUninstalledEvent(id));

    private async Task SettledAsync()
    {
        var waited = Stopwatch.StartNew();

        while (_sync.PendingCount > 0)
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(10), "The changes were never made");
            await Task.Delay(20);
        }
    }

    private IEnumerable<string> Names() => SteamShortcutsFile.Load(Shortcuts).Shortcuts.Select(s => s.Name);

    /// <summary>The host's settings without the file, which the loader tests cover.</summary>
    private sealed class MemorySettings : IPluginSettings<AutoSyncSettings>
    {
        public event Action? Changed;

        public AutoSyncSettings Current { get; } = new();

        /// <summary>What a launcher closed right now would find when it starts again.</summary>
        public AutoSyncSettings Saved { get; private set; } = new();

        public void Update(Action<AutoSyncSettings> mutator)
        {
            mutator(Current);
            Changed?.Invoke();
        }

        public Task FlushAsync(CancellationToken cancellationToken = default)
        {
            Saved = new() { Enabled = Current.Enabled, PendingAdd = [.. Current.PendingAdd], PendingRemove = [.. Current.PendingRemove] };

            return Task.CompletedTask;
        }
    }
}
