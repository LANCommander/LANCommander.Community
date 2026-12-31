using Avalonia.Controls;
using LANCommander.Community.Launcher.AddToSteam.Steam;
using LANCommander.Launcher.Plugins.Extensions;
using LANCommander.Launcher.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LANCommander.Community.Launcher.AddToSteam;

/// <summary>The <b>Add to Steam</b> item in a game's right-click menu.</summary>
public sealed class AddToSteamMenu(IServiceProvider services, ILogger<AddToSteamMenu> logger) : IContextMenuExtension
{
    public int Order => 0;

    public IEnumerable<Control> BuildMenuItems(Guid gameId)
    {
        // Enabled once the library says the game is installed, so opening the menu never waits for it
        var item = new MenuItem { Header = "Add to Steam", IsEnabled = false };

        item.Click += async (_, _) => await AddToSteamCommand.RunAsync(services, gameId, LauncherCommand.GetArguments(), logger);

        _ = EnableIfInstalledAsync(item, gameId);

        return [item];
    }

    private async Task EnableIfInstalledAsync(MenuItem item, Guid gameId)
    {
        try
        {
            using var scope = services.CreateScope();

            var game = await scope.ServiceProvider.GetRequiredService<GameService>().GetAsync(gameId);

            item.IsEnabled = game is { Installed: true };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not check whether game {GameId} is installed", gameId);
        }
    }
}
