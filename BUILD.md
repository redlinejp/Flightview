# Building Flightview 0.5.7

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

[FlightviewPlugin](src/FlightviewPlugin.cs) is the entry point. [HudLayout](src/HudLayout.cs), [ScopeRange](src/ScopeRange.cs) and [ChaseMotion](src/ChaseMotion.cs) cover instruments, zoom and camera motion. [PhysicalLayer](src/PhysicalLayer.cs) hides duplicate instruments while leaving the game in charge of weapon sights. [AceTargetingLink](src/AceTargetingLink.cs) reads multi-lock status. [TracerCamLink](src/TracerCamLink.cs) reads whether TracerCam is managing or showing its inset. TracerCam owns the picture-in-picture feed and camera controls. Flightview hosts the shared Options menu and positions the inset on the grid. The [practice flight script](tools/Start-TestFlight.ps1) is an optional helper to put beside the installed plugin.

[ControlCatalog](src/ControlCatalog.cs) lists this mod's commands and defaults. [ControlSheet](src/ControlSheet.cs) draws the editor, [ShortcutEditor](src/ShortcutEditor.cs) checks pending changes and [FlightShortcuts](src/FlightShortcuts.cs) reads the saved buttons. Each plugin includes these files so it can run alone. [OptionsHub](src/OptionsHub.cs) manages tabs and saving. [MenuKit](src/MenuKit.cs) lays out the settings, and [MenuGuard](src/MenuGuard.cs) asks about unsaved changes before leaving Options. Each mod owns its data. The optional Flightview connection passes callbacks at runtime without a build dependency.

[FlightviewOptions](src/FlightviewOptions.cs) runs the layout editor. [RadarPage](src/RadarPage.cs) demonstrates zoom using the same ranges as the flight instruments.

[PluginLifecycle](src/PluginLifecycle.cs) owns patch installation, rollback and camera cleanup. [HudFrames](src/HudFrames.cs) coordinates the visible layers with [CameraHudLink](src/CameraHudLink.cs). [RadarContacts](src/RadarContacts.cs) reads contacts and [RadarDrawing](src/RadarDrawing.cs) draws the scope and maps. [FireControl](src/FireControl.cs) reads the optional multi-lock ready count. [NativeHud](src/NativeHud.cs) and [PhysicalLayer](src/PhysicalLayer.cs) observe weapon state for contact colors. Nuclear Option renders every sight. [ChaseRingSize](src/ChaseRingSize.cs) compensates for the chase camera’s field of view when displaying AGR rings. It restores the game’s scale before the next update. [DamageSchematic](src/DamageSchematic.cs), [PylonDisplay](src/PylonDisplay.cs) and [StoreIcon](src/StoreIcon.cs) handle the lower-right view. [GlyphDrawing](src/GlyphDrawing.cs) renders fallback artwork.
