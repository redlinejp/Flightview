# Building Flightview 0.4.6

Use a Windows x64 installation of Nuclear Option 0.35.4 with BepInEx 5.4.23.6 for Mono. The build uses Windows PowerShell 5.1 or PowerShell 7 and the 64-bit .NET Framework C# compiler. No other mod is required.

1. Download the source or clone the repository. Extract it outside the game folder.
2. Open PowerShell in the checkout. In Steam, browse Nuclear Option's local files and copy the game folder path.
3. Run these commands and paste the folder containing `NuclearOption.exe` when prompted.

```powershell
$game = Read-Host 'Nuclear Option folder'
.\Build.ps1 -GameDir $game
```

The script reads managed libraries from `NuclearOption_Data\Managed` and `BepInEx\core`. It writes [the plugin](#using-the-build) to `bin\Flightview.dll`. No game libraries are distributed here. The build runs locally and leaves the installed game unchanged.

## Using the build

With the game closed, follow the [installation instructions](README.md) using the new DLL in place of the one in the release. Keep only one active copy. Restore the release DLL to undo local changes.

## Source guide

[FlightviewPlugin](src/FlightviewPlugin.cs) is the entry point. [HudLayout](src/HudLayout.cs), [ScopeRange](src/ScopeRange.cs) and [ChaseMotion](src/ChaseMotion.cs) cover instruments, zoom and camera motion. [AceTargetingLink](src/AceTargetingLink.cs) and [TracerFeed](src/TracerFeed.cs) handle optional integrations. The [practice flight script](tools/Start-TestFlight.ps1) is an optional helper to put beside the installed plugin.

[ControlCatalog](src/ControlCatalog.cs) lists this mod's commands and defaults. [ControlSheet](src/ControlSheet.cs) draws the editor, [ShortcutEditor](src/ShortcutEditor.cs) checks pending changes and [FlightShortcuts](src/FlightShortcuts.cs) reads the saved buttons. Each plugin includes these files so it can run alone. Optional menu links pass UI callbacks at runtime.
