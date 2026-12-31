using LANCommander.SDK;

namespace LANCommander.Community.Launcher.AddToSteam;

internal static class LauncherCommand
{
    /// <summary>The command that starts this launcher on its current data, before a game's link.</summary>
    public static string[] GetArguments()
    {
        // An AppImage runs from a temporary mount, so the shortcut has to name the image
        var appImage = Environment.GetEnvironmentVariable("APPIMAGE");
        var executable = OperatingSystem.IsLinux() && File.Exists(appImage)
            ? appImage
            : Environment.ProcessPath ?? throw new InvalidOperationException("Could not determine the launcher's path.");

        return [executable, "--DataDirectory", Path.TrimEndingDirectorySeparator(AppPaths.GetConfigDirectory())];
    }
}
