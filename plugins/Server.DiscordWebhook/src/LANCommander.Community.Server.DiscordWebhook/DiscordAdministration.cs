using LANCommander.Server.Plugins;
using Microsoft.AspNetCore.Components.Authorization;

namespace LANCommander.Community.Server.DiscordWebhook;

public sealed class DiscordAdministration(DiscordStore store, AuthenticationStateProvider authentication)
{
    private async Task AuthorizeAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var state = await authentication.GetAuthenticationStateAsync().WaitAsync(token);
        if (!PluginAccessPolicy.Administrator.IsSatisfiedBy(state.User))
            throw new UnauthorizedAccessException("LANCommander administrator access is required.");
    }

    public async Task<DiscordSnapshot> GetAsync(CancellationToken token = default)
    {
        await AuthorizeAsync(token);
        return await store.GetAsync(token);
    }

    public async Task<Guid> SaveAsync(DiscordSubscriptionEdit edit, long? expectedRevision, CancellationToken token = default)
    {
        await AuthorizeAsync(token);
        return await store.SaveAsync(edit, expectedRevision, token);
    }

    public async Task DeleteAsync(Guid id, long revision, CancellationToken token = default)
    {
        await AuthorizeAsync(token);
        await store.DeleteAsync(id, revision, token);
    }

    public async Task TestAsync(Guid id, CancellationToken token = default)
    {
        await AuthorizeAsync(token);
        await store.QueueTestAsync(id, token);
    }

    public async Task TestExampleAsync(Guid id, string eventType, CancellationToken token = default)
    {
        await AuthorizeAsync(token);
        await store.QueueExampleAsync(id, eventType, token);
    }

    public async Task<DiscordMessage> PreviewAsync(string eventType, string? content, string? messageTemplate,
        CancellationToken token = default)
    {
        await AuthorizeAsync(token);
        if (content?.Length > 1000)
            throw new ArgumentException("Optional message content must not exceed 1000 characters.");
        var example = DiscordTemplates.Example(eventType);
        var message = DiscordEventMessage.Create(example.Event, string.IsNullOrEmpty(content) ? null : content,
            messageTemplate, example.Names);
        DiscordPayload.Serialize(message);
        return message;
    }
}
