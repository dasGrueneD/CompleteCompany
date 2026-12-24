# LethalFlow Launcher

Small Windows program (.NET Framework 4.8, no install) that keeps everyone's mod set identical without Thunderstore or a mod manager.

- Checks `version.json` of the latest GitHub release on every start ("Installed / Latest").
- Downloads only packages whose SHA-256 changed or whose files are missing, verifies every file, then replaces the old ones.
- No internet or a broken release: error message with "Retry" and "Play with installed version".
- BepInEx and all mods live in `%AppData%\LethalFlow`. The game folder only gets the BepInEx start files (`winhttp.dll`, `doorstop_config.ini` with `enabled = false`), so starting the game from Steam stays vanilla.
- "Play" starts the game through Steam with `--doorstop-enabled true --doorstop-target-assembly <AppData>\LethalFlow\BepInEx\core\BepInEx.Preloader.dll`.
- Discord button (next to the language) opens the invite in the browser. "Open poster folder" in the settings opens `%AppData%\LethalFlow\poster`, the images LethalFlow hangs up in the ship.
- Settings: BepInEx log file on/off, console window on/off, optional Jarvis speech files. Own log: `%AppData%\LethalFlow\launcher.log`.

## Build

```
dotnet build launcher/LethalFlowLauncher.csproj -c Release
```

Output: `launcher/bin/Release/net48/LethalFlowLauncher.exe`. Builds on Linux too (reference assemblies come from NuGet).

## version.json

Written by the upload tool. Format is documented at the top of `src/Manifest.cs`. Package modes: `replace` (always like the release; files no longer listed are deleted) and `seed` (only created if missing, used for shared default configs so players keep their own settings).
