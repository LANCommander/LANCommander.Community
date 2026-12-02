using LANCommander.SDK.Events;
using LANCommander.Server.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace LANCommander.Community.Server.DiscordWebhook;

public interface IDiscordEventNameResolver
{
    Task<DiscordEventNames> ResolveAsync(ServerEvent value, CancellationToken token);
}

internal sealed class DiscordEventNameResolver(IServiceScopeFactory scopes) : IDiscordEventNameResolver
{
    public async Task<DiscordEventNames> ResolveAsync(ServerEvent value, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        string? game = null, user = null, server = null, resource = null;
        switch (value.TargetType)
        {
            case "game":
                game = (await services.GetRequiredService<IGameProvider>().GetAsync(value.TargetId, token))?.Title;
                resource = game;
                break;
            case "server":
                var details = await services.GetRequiredService<IServerProvider>().GetAsync(value.TargetId, token);
                server = details?.Name;
                if (details?.GameId is { } gameId)
                    game = (await services.GetRequiredService<IGameProvider>().GetAsync(gameId, token))?.Title;
                resource = server;
                break;
            case "user":
                user = (await services.GetRequiredService<IUserDirectory>().GetAsync(value.TargetId, token))?.UserName;
                resource = user;
                break;
            case "tool":
                resource = (await services.GetRequiredService<IToolProvider>().GetAsync(value.TargetId, token))?.Name;
                break;
            case "redistributable":
                resource = (await services.GetRequiredService<IRedistributableProvider>().GetAsync(value.TargetId, token))?.Name;
                break;
        }
        token.ThrowIfCancellationRequested();
        if (value.TargetType != "user" && value.ActorId is { } actor)
            user = (await services.GetRequiredService<IUserDirectory>().GetAsync(actor, token))?.UserName;
        token.ThrowIfCancellationRequested();
        return new(game, user, server, resource);
    }
}
