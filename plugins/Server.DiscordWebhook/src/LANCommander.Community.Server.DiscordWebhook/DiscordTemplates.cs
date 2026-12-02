using System.Globalization;
using System.Text;
using System.Text.Json;
using LANCommander.SDK.Events;

namespace LANCommander.Community.Server.DiscordWebhook;

public sealed record DiscordEventNames(
    string? GameTitle = null, string? UserName = null, string? ServerName = null, string? ResourceName = null);

internal static class DiscordTemplates
{
    public static IReadOnlyList<string> Tokens { get; } =
        ["game.title", "user.name", "server.name", "resource.name", "event.type", "event.status", "event.time", "target.id"];

    public static string Default(string eventType) => eventType switch
    {
        ServerEventTypes.GameCreated => "{game.title} was added to the server.",
        ServerEventTypes.GameUpdated => "{game.title} was updated.",
        ServerEventTypes.GameDeleted => "{game.title} was removed from the server.",
        ServerEventTypes.ArchiveUploaded => "A new archive is available for {game.title}.",
        ServerEventTypes.ServerStarted => "{server.name} has started.",
        ServerEventTypes.ServerStopped => "{server.name} has stopped.",
        ServerEventTypes.PlayStarted => "{user.name} launched {game.title}.",
        ServerEventTypes.PlayEnded => "{user.name} stopped playing {game.title}.",
        ServerEventTypes.GameInstalled => "{user.name} installed {game.title}.",
        ServerEventTypes.GameInstallFailed => "{user.name} could not install {game.title}.",
        ServerEventTypes.GameUninstalled => "{user.name} uninstalled {game.title}.",
        ServerEventTypes.SaveUploaded => "{user.name} uploaded a save for {game.title}.",
        ServerEventTypes.UserCreated => "{user.name} joined the community.",
        ServerEventTypes.UserApproved => "{user.name} was approved.",
        ServerEventTypes.UserDeleted => "{user.name} was removed.",
        ServerEventTypes.UserLogin => "{user.name} signed in.",
        ServerEventTypes.UserLogout => "{user.name} signed out.",
        ServerEventTypes.IssueCreated => "{user.name} reported an issue with {game.title}.",
        ServerEventTypes.IssueResolved => "{user.name} resolved an issue with {game.title}.",
        ServerEventTypes.MatchCreated => "A match was created for {game.title}.",
        ServerEventTypes.MatchEnded => "A match ended for {game.title}.",
        ServerEventTypes.ToolInstalled => "{user.name} installed {resource.name}.",
        ServerEventTypes.RedistributableInstalled => "{user.name} installed {resource.name}.",
        ServerEventTypes.Test => "LANCommander Discord webhook test.",
        _ => "{event.type}: {resource.name} ({event.status})."
    };

    public static void Validate(string? template)
    {
        if (template is null) return;
        if (template.Length > 1000)
            throw new ArgumentException("Message templates must not exceed 1000 characters.");
        _ = Expand(template, _ => "", validate: true);
    }

    public static string Render(ServerEvent value, string template, DiscordEventNames names)
    {
        Validate(template);
        return Expand(string.IsNullOrWhiteSpace(template) ? Default(value.EventType) : template, token => token switch
        {
            "game.title" => Escape(names.GameTitle, "Unknown game"),
            "user.name" => Escape(names.UserName, "Unknown player"),
            "server.name" => Escape(names.ServerName, "Unknown server"),
            "resource.name" => Escape(names.ResourceName, "Unknown resource"),
            "event.type" => Escape(value.EventType, "Unknown event"),
            "event.status" => Escape(value.Status, "unknown"),
            "event.time" => value.OccurredAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            "target.id" => value.TargetId.ToString("D"),
            _ => throw new ArgumentException("Unsupported message template token.")
        });
    }

    private static string Expand(string template, Func<string, string> resolve, bool validate = false)
    {
        var result = new StringBuilder();
        var count = 0;
        for (var i = 0; i < template.Length; i++)
        {
            var c = template[i];
            if (c is '{' or '}' && i + 1 < template.Length && template[i + 1] == c)
            {
                result.Append(c);
                i++;
            }
            else if (c == '{')
            {
                var end = template.IndexOf('}', i + 1);
                if (end < 0)
                    throw new ArgumentException("Close each template token with '}'. Use '{{' and '}}' for literal braces.");
                var token = template[(i + 1)..end];
                if (!Tokens.Contains(token, StringComparer.Ordinal))
                    throw new ArgumentException("Unsupported message template token. Use the tokens listed in the editor.");
                if (++count > 20)
                    throw new ArgumentException("Use at most 20 tokens in a message template.");
                if (!validate) result.Append(resolve(token));
                i = end;
            }
            else if (c == '}')
                throw new ArgumentException("Use '}}' for a literal closing brace.");
            else
                result.Append(c);
        }
        return result.ToString();
    }

    // At most 128 UTF-16 units per expansion, including escapes. With 20 tokens
    // and a 1000-character template the embed description stays below 4096.
    internal static string Escape(string? text, string fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        var result = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                continue;
            var part = rune.Value switch
            {
                '@' => "@\u200B",
                '<' => "\u2039",
                '>' => "\u203A",
                _ when rune.IsAscii && char.IsPunctuation((char)rune.Value) => "\\" + rune,
                _ => rune.ToString()
            };
            if (result.Length + part.Length > 125)
            {
                result.Append("...");
                break;
            }
            result.Append(part);
        }
        return string.IsNullOrWhiteSpace(result.ToString()) ? fallback : result.ToString();
    }

    public static (ServerEvent Event, DiscordEventNames Names) Example(string eventType, Guid subscriptionId = default)
    {
        if (!ServerEventTypes.All.Contains(eventType))
            throw new ArgumentException("Select a supported preview event.");
        var target = eventType switch
        {
            ServerEventTypes.ServerStarted or ServerEventTypes.ServerStopped => "server",
            ServerEventTypes.UserCreated or ServerEventTypes.UserApproved or ServerEventTypes.UserDeleted or
                ServerEventTypes.UserLogin or ServerEventTypes.UserLogout => "user",
            ServerEventTypes.ToolInstalled => "tool",
            ServerEventTypes.RedistributableInstalled => "redistributable",
            ServerEventTypes.Test => "webhook",
            _ => "game"
        };
        var names = new DiscordEventNames("Example game", "Example player", "Example server", target switch
        {
            "server" => "Example server", "user" => "Example player",
            "tool" => "Example tool", "redistributable" => "Example redistributable",
            "webhook" => "Example webhook", _ => "Example game"
        });
        return (new(Guid.NewGuid(), eventType, DateTime.UtcNow, ServerEventTypes.GetSource(eventType),
            null, target, subscriptionId == Guid.Empty ? Guid.NewGuid() : subscriptionId,
            eventType == ServerEventTypes.GameInstallFailed ? "failed" : "completed", null,
            JsonSerializer.SerializeToElement(new { })), names);
    }
}
