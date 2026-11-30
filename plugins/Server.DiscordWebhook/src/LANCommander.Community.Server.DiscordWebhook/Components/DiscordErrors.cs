using Microsoft.Extensions.Logging;

namespace LANCommander.Community.Server.DiscordWebhook.Components;

internal static class DiscordErrors
{
    public const string Unconfirmed = "Discord operation could not be confirmed. Refresh before retrying.";

    // Store/validation messages are written to never contain the webhook URL; anything else is
    // replaced and only its type is logged, because exception text could carry credentials.
    public static string Describe(Exception exception, ILogger logger)
    {
        if (exception is ArgumentException or InvalidOperationException or UnauthorizedAccessException or DiscordStateException)
            return exception.Message;
        logger.LogError("Discord administration failed ({FailureType})", exception.GetType().Name);
        return Unconfirmed;
    }
}
