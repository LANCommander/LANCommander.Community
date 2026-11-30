namespace LANCommander.Community.Server.DiscordWebhook.Components;

internal static class Routes
{
    public const string List = "/Plugins/DiscordWebhooks";
    public const string Add = "/Plugins/DiscordWebhooks/Add";
    public static string General(Guid id) => $"{List}/{id}/General";
    public static string Deliveries(Guid id) => $"{List}/{id}/Deliveries";
}
