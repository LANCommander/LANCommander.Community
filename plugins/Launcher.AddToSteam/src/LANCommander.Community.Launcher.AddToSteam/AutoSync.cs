using Avalonia;
using LANCommander.Community.Launcher.AddToSteam.Steam;
using LANCommander.Launcher.Services;
using LANCommander.SDK.Plugins;
using LANCommander.SDK.Plugins.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LANCommander.Community.Launcher.AddToSteam;

public sealed class AutoSyncSettings
{
    public bool Enabled { get; set; }

    /// <summary>Ids of games to add to Steam, and to remove from it, once it is closed.</summary>
    public List<string> PendingAdd { get; set; } = [];
    public List<string> PendingRemove { get; set; } = [];
}

/// <summary>
/// Adds games to Steam as they are installed and removes them as they are uninstalled. Steam has to be
/// closed for that, so changes wait, across launcher restarts, until it is.
/// </summary>
public sealed class AutoSync(
    IServiceProvider services,
    IPluginEventBus events,
    IPluginSettings<AutoSyncSettings> settings,
    ILogger<AutoSync> logger)
{
    private const int MaxRetries = 10;

    private readonly object _lock = new();
    private bool _waiting;

    // Replaced by tests, which must not touch the real Steam or need a library
    internal Func<SteamInstallation?> FindSteam { get; set; } = SteamInstallation.Find;
    internal Func<SteamInstallation, bool> IsSteamRunning { get; set; } = steam => steam.IsRunning();
    internal Func<Guid, Task<bool>>? ReadIsPlayable { get; set; }
    internal Func<Guid, Task<SteamGame?>>? ReadGame { get; set; }
    internal Func<bool> HasWindow { get; set; } = () => Application.Current != null;
    internal TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Raised, on any thread, when <see cref="Enabled"/> or <see cref="PendingCount"/> may have changed.</summary>
    public event Action? Changed;

    public bool Enabled
    {
        get { lock (_lock) return settings.Current.Enabled; }
        set
        {
            Update(s =>
            {
                s.Enabled = value;

                if (!value)
                {
                    s.PendingAdd.Clear();
                    s.PendingRemove.Clear();
                }
            });
        }
    }

    public int PendingCount
    {
        get { lock (_lock) return settings.Current.PendingAdd.Count + settings.Current.PendingRemove.Count; }
    }

    public void Start()
    {
        events.Subscribe<GameInstalledEvent>((e, _) => QueueAsync(e.GameId, install: true));
        events.Subscribe<GameUninstalledEvent>((e, _) => QueueAsync(e.GameId, install: false));

        ApplyWhenSteamCloses();
    }

    private async Task QueueAsync(Guid gameId, bool install)
    {
        if (!Enabled || install && !await IsPlayableAsync(gameId))
            return;

        var id = gameId.ToString();

        // The latest change wins: a game uninstalled before Steam closed never needs adding
        Update(s =>
        {
            s.PendingAdd.Remove(id);
            s.PendingRemove.Remove(id);
            (install ? s.PendingAdd : s.PendingRemove).Add(id);
        });

        // Kept even if the launcher is closed straight after
        await settings.FlushAsync();

        ApplyWhenSteamCloses();
    }

    /// <summary>False for an addon that only extends another game, which has nothing of its own to play.</summary>
    private async Task<bool> IsPlayableAsync(Guid gameId)
    {
        if (ReadIsPlayable != null)
            return await ReadIsPlayable(gameId);

        using var scope = services.CreateScope();

        var game = await scope.ServiceProvider.GetRequiredService<GameService>().GetAsync(gameId);

        return game != null && (game.BaseGameId == null || game.ShowInLibrary);
    }

    private void ApplyWhenSteamCloses()
    {
        // The launcher also starts without a window, for elevated scripts, beside the one that does this
        if (!HasWindow())
            return;

        lock (_lock)
        {
            if (_waiting || PendingCount == 0)
                return;

            _waiting = true;
        }

        _ = Task.Run(WaitAndApplyAsync);
    }

    private async Task WaitAndApplyAsync()
    {
        var retries = 0;

        try
        {
            while (true)
            {
                lock (_lock)
                {
                    if (PendingCount == 0)
                    {
                        _waiting = false;
                        return;
                    }
                }

                if (FindSteam() is { } steam && !IsSteamRunning(steam))
                {
                    await AddToSteamCommand.Lock.WaitAsync();

                    try
                    {
                        // It may have started again while something else was changing it
                        if (!IsSteamRunning(steam))
                            await ApplyAsync(steam);

                        retries = 0;
                    }
                    catch (IOException ex) when (++retries <= MaxRetries)
                    {
                        // Steam or a virus scanner can hold its files for a moment after it closes
                        logger.LogWarning(ex, "Steam's files are in use, trying again");
                    }
                    finally
                    {
                        AddToSteamCommand.Lock.Release();
                    }
                }

                await Task.Delay(PollInterval);
            }
        }
        catch (Exception ex)
        {
            // Still pending: tried again after the next change, or when the launcher next starts
            logger.LogError(ex, "Could not update Steam's library");

            lock (_lock)
                _waiting = false;
        }
    }

    /// <summary>Applies what is waiting now, restarting Steam if the user agrees.</summary>
    public async Task ApplyNowAsync()
    {
        if (!await AddToSteamCommand.Lock.WaitAsync(0))
            return;

        try
        {
            var steam = FindSteam() ?? throw new InvalidOperationException("Steam isn't installed on this computer.");
            var restart = IsSteamRunning(steam);

            if (restart && !await Dialog.ConfirmAsync("Restart Steam?",
                    "Steam has to close while its library is updated. Quit any game you're playing through Steam first.", "Restart Steam"))
                return;

            if (restart)
                await steam.ShutDownAsync();

            try
            {
                await ApplyAsync(steam);
            }
            finally
            {
                if (restart)
                    steam.Start();
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not update Steam's library");
            await Dialog.ShowAsync("Couldn't Update Steam", ex.Message);
        }
        finally
        {
            AddToSteamCommand.Lock.Release();
        }
    }

    /// <summary>Makes every waiting change. The caller holds <see cref="AddToSteamCommand.Lock"/>, and Steam is closed.</summary>
    private async Task ApplyAsync(SteamInstallation steam)
    {
        var configDirectory = steam.GetUserConfigDirectory()
            ?? throw new InvalidOperationException("Sign in to Steam once, then try again.");

        var writer = new SteamShortcutWriter(configDirectory, LauncherCommand.GetArguments(), logger);

        List<string> add, remove;

        lock (_lock)
        {
            add = [.. settings.Current.PendingAdd];
            remove = [.. settings.Current.PendingRemove];
        }

        foreach (var id in remove)
        {
            if (Guid.TryParse(id, out var gameId) && writer.Remove(gameId))
                logger.LogInformation("Removed game {GameId} from Steam", gameId);

            Update(s => s.PendingRemove.Remove(id));
        }

        foreach (var id in add)
        {
            if (Guid.TryParse(id, out var gameId) && await ReadGameAsync(gameId) is { } game)
            {
                writer.Write(game);
                logger.LogInformation("Added game {GameId} ({Title}) to Steam", gameId, game.Title);
            }

            Update(s => s.PendingAdd.Remove(id));
        }

        await settings.FlushAsync();
    }

    private Task<SteamGame?> ReadGameAsync(Guid gameId)
        => ReadGame?.Invoke(gameId) ?? SteamGameFactory.CreateAsync(services, gameId, logger);

    private void Update(Action<AutoSyncSettings> change)
    {
        lock (_lock)
            settings.Update(change);

        Changed?.Invoke();
    }
}
