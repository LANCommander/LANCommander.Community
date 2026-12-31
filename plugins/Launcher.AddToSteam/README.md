# Launcher.AddToSteam

Adds installed LANCommander games to your Steam library, so you can start them from Steam, Big Picture
or a Steam Deck.

- **Add to Steam** in a game's right-click menu adds it as a non-Steam game, with its icon, cover, grid
  image, background, logo and genres. Using it again refreshes the game's artwork, and keeps the name and
  categories you gave it in Steam.
- **Settings > Steam** has an option, off by default, to add games when they are installed and remove them
  when they are uninstalled.

Games started from Steam run through the launcher, so its scripts, saves and updates work as usual.

## Install

Requires the LANCommander launcher 2.2.1 or 2.2.2.

- **From nuget.org:** once a version is released there, open **Settings > Manage Plugins** in the launcher,
  turn on **nuget.org**, and install **Add to Steam**.
- **From a file:** download the `.nupkg` and choose **Install from File** on the same page.

Restart the launcher to finish. Uninstalling the plugin leaves the games it added in Steam. Remove them
there, or turn on the option and uninstall the games first.

## How it changes Steam

Steam keeps non-Steam games in `userdata/<account>/config/shortcuts.vdf` and their artwork in the `grid`
folder beside it. The plugin changes those files for the account that last signed in to Steam.

- **Steam has to be closed.** It writes its own copy of the file while it runs. **Add to Steam** asks before
  it restarts Steam. Automatic changes wait until you exit Steam, even across launcher restarts, and
  **Update Steam Now** in the settings makes them straight away.
- **Your other shortcuts are kept** exactly as they were. The previous file stays beside the new one as
  `shortcuts.vdf.lancommander.bak`, and a file the plugin can't read in full is left alone.
- **Only its own games are removed:** the ones whose shortcut links to that game in LANCommander.

The plugin makes no network requests of its own. It uses artwork the launcher has, and asks the launcher
to download what is missing from your LANCommander server.

## Limitations

- Automatic adding and removing has been tested against a simulated Steam folder, not a running Steam
  client. Steam on Linux and macOS, including Flatpak, is supported but untested.
- Addons that are hidden from your library aren't added on their own.
- Moving the launcher breaks the shortcuts until you add the games again.

## Build and test

From the repository root, with the .NET 10 SDK and PowerShell 7:

```powershell
pwsh ./eng/Validate-Plugin.ps1 -Plugin Launcher.AddToSteam -OutputDirectory ./artifacts/validation-add-to-steam
```

This checks out the pinned LANCommander source, runs the tests, and installs and loads the built package
with the launcher's own plugin code. The tests use temporary folders and never touch a real Steam.

The plugin is compiled against 2.2.1. The plugin interfaces it uses are the same in 2.2.2. Before raising
`MaxHostVersion`, check them against the new launcher version and run the tests with
`LANCOMMANDER_SOURCE_ROOT` pointing at its source.
