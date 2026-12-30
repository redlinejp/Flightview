# Flightview 0.5.6

**[Download Flightview ZIP](https://github.com/redlinejp/Flightview/releases/latest/download/Flightview.zip)** · [All releases](https://github.com/redlinejp/Flightview/releases) · [Build from source](BUILD.md)

Flightview keeps the cockpit, HUD-only view and third-person chase camera on one instrument layout. It uses Nuclear Option’s HUD font, colors, weapon sights, aircraft status and equipment icons in flight. Nuclear Option draws the markers on vehicles and targets. The plugin needs no separate artwork download. Built against Nuclear Option 0.35.4 and BepInEx 5.4.23.6 x64.

Disabling Flightview releases its camera and HUD changes. With TracerCam 0.6.5, **Hide HUD in full screen** also hides the instruments during a camera shot. The HUD returns on the next ordinary frame.

## Screenshots

The lock feedback preview is from Flightview 0.5.6 in the game. The cockpit capture shows 0.4.3 with TracerCam. The layout editor is an offline preview of 0.5.0 with substitute lettering. [Jump to installation](#install-or-update).

**Colors and lock effects**

Try the two diamond effects at normal speed or half speed. This in-game preview shows the optional AceTargeting integration.

[![Green unselected, amber selected and red locked markers in Targeting](screenshots/lock-feedback.jpg)](screenshots/lock-feedback.jpg)

**Cockpit layout**

Check the radar scale, fuel, throttle and remaining stores while keeping the horizon in view.

[![Cockpit flight instruments with a distance scale above the radar and a loadout diagram on the right](screenshots/cockpit-hud.png)](screenshots/cockpit-hud.png)

**Layout editor**

Drag an instrument onto the grid, nudge it a pixel at a time or resize it around its center.

[![Flightview grid editor with the TracerCam window selected and position and size controls visible](screenshots/layout-editor.png)](screenshots/layout-editor.png)

## Install or update

1. Quit Nuclear Option and close the mod manager. In Steam open **Nuclear Option → Manage → Browse local files**.
2. For a first mod, install the Windows x64 Mono edition of [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) alongside `NuclearOption.exe`. Keep an existing working BepInEx 5 installation.
3. Move any earlier version of this HUD and camera mod out of `BepInEx/plugins`. Keep the backup outside the game. Two copies can both receive camera and targeting inputs.
4. Copy **Flightview** into `BepInEx/plugins`. Check for `Flightview/Flightview.dll` inside that folder. This gives you the HUD, cameras, radar and maps with Nuclear Option's targeting.
5. Move the old **FlightviewTargeting** companion out of the game, including any disabled copy. Keep the old configuration. For optional missile multi-lock, install **AceTargeting 0.5.5** beside **Flightview**. It can also run on its own.
6. In Nuclear Option Mod Manager, enable each mod you want and refresh saved packs. Avoid reapplying a pack with the previous targeting companion.
7. Check `BepInEx/LogOutput.log` for `Flightview 0.5.6 ready` and, when installed, `AceTargeting 0.5.5 ready`. Flightview keeps `local.flightview.cfg`. AceTargeting imports prior targeting choices once and then uses `local.acetargeting.cfg`.

Flightview listens to the actions you assign in Nuclear Option. Keep those bindings, including your joystick setup. If the game update reset them, reassign them in the game's own Controls menu. Flightview does not restore or recalibrate controllers. Use **Options → Flightview → Controls** for Flightview's extra shortcuts.

### Steam Deck with Proton

Use the same ZIP, the Windows game and Windows x64 BepInEx 5. In Desktop Mode use Steam’s **Browse local files** to locate the game. Put this in Steam launch options

```text
WINEDLLOVERRIDES="winhttp.dll=n,b" %command%
```

Preserve your usual options after `%command%`. Start once to generate BepInEx’s configuration, then quit. Under `[Chainloader]` in `BepInEx/config/BepInEx.cfg`, set `HideManagerGameObject = true`. Keep the capitalization of the folders. The mod manager is optional. Physical Deck play remains unverified.

## Set up your aircraft

**Options → Flightview** opens the HUD editor. Use **Radar** for map zoom and icon shapes. **Targeting** has the contact colors and lock animation. AceTargeting adds **Multi-lock missiles** there. The **TracerCam** tab appears with the camera installed. **Controls** groups shortcuts by mod.

Switch tabs to compare settings. An asterisk marks unsaved changes. The reset button names the section it restores. **Save all changes** applies changes across tabs. **Discard all edits** asks before clearing pending changes across tabs. If a save fails, the affected page opens with your edits intact. Other pages may have saved already.

## Bind Flightview commands

Open **Options → Flightview → Controls**. Choose **Flightview** for camera, radar and map controls. The optional **AceTargeting** page contains two missile controls. **TracerCam** has five camera shortcuts.

Each mod saves its own bindings. Without Flightview, the two companions show their own **Controls** buttons under **Options → AceTargeting** and **Options → TracerCam**. CI-22B and GP-06 Crossfire use the game's existing actions.

Each action has a **Keyboard or mouse** slot and two controller slots. For example, bind an Xbox button in **Controller slot 1** and a joystick button in **Controller slot 2**. Press any one of the assigned buttons or keys to use the action. The slots are independent of connection order.

- Use a device assigned to your pilot in Nuclear Option. Select a digital button the game recognizes. Set axes, triggers reported as axes, calibration and native flight actions in the game's own Controls menu.
- Click a slot, then press your key, mouse button or controller button. Choose **Clear binding** to remove only that slot. Cancel with **Esc**, **Cancel**, or a 12-second timeout.
- An asterisk marks unsaved changes. The reset button names the controls it affects. **Discard all edits** asks before dropping changes across tabs. **Save all changes** writes every edited tab.
- The editor checks for duplicate shortcuts across Flightview, AceTargeting and TracerCam. If a modifier already operates a control on its own, clear or change it before using it in a combination. For example, use Right Alt in a new shortcut if Left Alt controls the camera. A warning about a native control means both actions could run. Check other mods separately. Changing shortcuts leaves the game's bindings alone.
- If you see **Offline**, reconnect the controller or bind a replacement. For **Unassigned**, assign the device to your pilot in the game’s Controls menu. When no persistent device ID is available, the model must be unique. Two indistinguishable devices cannot share this fallback.

For a key combination, hold the modifiers before pressing the main key. Release a modifier by itself to bind it alone. Mouse 1 is left click, Mouse 2 is right click and Mouse 3 is the wheel button.

### Default Flightview and AceTargeting shortcuts

| Action | Existing gesture | Extra shortcut by default |
| --- | --- | --- |
| Cycle view | Tap Switch View | Left Ctrl + F8 |
| Show / hide cockpit | First person only | Left Ctrl + F6 |
| Enter / leave orbit | Hold Switch View | Unbound |
| Cycle radar and maps | Hold Switch Countermeasure | Left Ctrl + F7 |
| Select next target | Tap Select | Left Ctrl + F9 |
| Track target (toggle) | Center in chase | Unbound |
| Track target (hold) | Hold in chase | Left Alt |
| Toggle multi-lock | Hold Next Weapon with a supported missile | Unbound |

The two tracking actions belong to Flightview. **Track target (toggle)** switches tracking on or off. **Track target (hold)** follows the target until you release the button. Both work in chase. Holding Select leaves the camera alone. The old temporary follow binding is ignored.

**Select next target** and **Toggle multi-lock** require AceTargeting. Orbit, radar and multi-lock each have a one-press alternative to their usual hold action. A short press of Switch Countermeasure changes the active system on release.

## Customize the HUD

Open **Options → Flightview** beside the game's HUD tab. Click a group in the preview or use the arrows beside the instrument name.

- **Position.** Drag to snap the center to a 10-unit grid. Set **Snap to grid** to 5, 10 or 20 HUD px, or turn it off. **Left**, **Up**, **Down** and **Right** nudge one unit. X and Y refer to the group center on a 1920 by 1080 reference canvas.
- **Size.** Drag the blue corner, scroll over the preview or use the slider. The center stays put unless the panel needs to shift to fit on screen. Shrinking it brings it back to the saved center.
- **Text.** In **Text size**, set **Global text size** and **Selected instrument text**. Use the arrows to choose a label or value, then use **−** and **+** to match the number in **HUD px**. At 18 HUD px, capital letters are 12 screen pixels tall at 1280×800, 18 at 1920×1080 and 36 at 3840×2160 before fitting. Long text may shrink to fit. **Auto** restores automatic sizing for that item.
- **Readouts.** Toggle AOA, Mach, G, peak G, AGL and V/S individually or together. G, peak G, AGL and V/S are pilot-view instruments. Chase shows digital fuel and throttle. AOA and Mach use the live cockpit instrument values in both views. Flightview hides the original instrument labels and their separate angle and degree symbols.
- **Target list.** In **Readouts**, **Below chat and kills** moves the list below the chat, mission messages and kill feed, returning to its saved position when clear. It can move beside a tall panel or show an overflow count. **Fixed position** keeps the saved position. **Hidden** hides the list. With no targets, there is no heading.
- **Preview.** Switch between **Cockpit** and **Chase**, or between **Radar** and **Map**. **Show sample warnings** and **Hide sample warnings** apply only to the editor.

**Undo** reverses the last layout edit. **Reset selected item** restores a single instrument. Choose **Save all changes** to use the layout across aircraft. The file is `BepInEx/config/local.flightview.layout`. Copy it to the same location on Steam Deck or move it outside the folder with the game closed to return to the standard layout.

### TracerCam in single-player

- **With TracerCam 0.6.5**, open **Options → Flightview → TracerCam**. On a fresh setup, **Auto** follows your shot from release to impact. **Timeline** lets you preview and turn the targeting camera, launch, flight and impact scenes on or off. In **Camera**, select **Position on HUD**, move or resize the frame, then choose **Save all changes**. The inset stays 3:2. Choose **Use corner position** to restore the corner controls. **Right Ctrl + F9** stops the camera. **Right Ctrl + F6** from Off arms Auto. Only one camera draws the inset. In Auto it closes between events. **Timing → Target preview** sets the brief view after a manual target pick. **Camera → Landing camera** controls approach video. Both duplicates are off in the modeled cockpit by default.
- **With Flightview alone**, open **HUD → Readouts** and put the camera inset on the grid. Position it like any other group and choose **Save all changes**. The built-in view follows your own tracers and missiles. In chase and HUD-only it briefly shows a live pod after a manual selection, or the native landing feed on eligible VTOLs and helicopters during approach. It closes between events. It is off by default. The separate plugin is optional and is not included in this ZIP.

## Flying

Flightview replaces the flight readouts as soon as you have control. The aircraft still runs its own cockpit startup sequence.

Cycle cockpit → rear chase → HUD-only → cockpit. Tap or hold Switch View again to leave orbit and return to the prior view. In chase and HUD-only, pan and tilt recenter on release. Chase eases bank out after two wheels touch down and blends back into the native crash camera. The cockpit retains its normal camera.

### Contacts and weapons

Nuclear Option draws the crosshairs, aiming rings, range indicators, release cues and firing hints for every weapon. Flightview leaves their size, color and timing alone. The game decides when to show the bomb impact circle or the release line. The small attitude disc on the visor is hidden while Flightview supplies the compass.

The upper-left list shows selected targets in order. The optional lock colors and diamond animation affect contacts. With multi-lock active, the weapon list shows how many missiles are ready when space permits. A firing prompt still comes from the game.

### Which mod handles targeting?

| Action | Nuclear Option | AceTargeting | Flightview |
| --- | --- | --- | --- |
| Single lock, guns, turrets, bombs and other weapons | Selects targets and fires | Leaves these weapons to the game | Shows selections and weapon status |
| AGR-18 and AGR-24 | Tap Select for one target or hold to paint several. The game controls the rings and launch order. | Leaves AGRs to the game | Shows the game’s aim and firing cues |
| AAM-29, AGM-48 and ATP-1 in multi-lock | Handles detection, the launch, guidance and ammunition | Selects a primary, fills spare slots and sends ready targets to the game on Fire | Shows individual locks and the ready count |
| Tactical map | Selects and clears contacts | Respects manual map selections | Draws its own radar and maps |

To change missile behavior, open **Options → Flightview → Targeting → Multi-lock missiles**. **When you enter an aircraft** sets the starting mode for the next aircraft. Hold **Next Weapon** with a supported missile selected to switch modes in flight. **Primary target order** affects later taps of Select in multi-lock. You can try the rules under **Practice targeting**.

### Radar and maps

Hold **Switch Countermeasure** or press **Left Ctrl + F7** to cycle through these three views. If you changed the binding, use your assigned **Cycle radar and maps** control. Distances below are measured from the centerline to either side.

| View | Orientation | Range |
| --- | --- | --- |
| Radar | Heading up, with extra space ahead | 2, 4 or 8 km. It follows your primary, other marked contacts and immediate threats, including threats from behind. With no nearby focus, it searches at 8 km. |
| Regional map | North up, centered on you | 8, 16 or 32 km. It also accounts for visible mission objectives and defaults to 16 km during a search. |
| Full map | North up, centered on the theater | The whole map stays in view at a fixed scale, including on rectangular maps. |

Open **Options → Flightview → Radar**. Select **Radar** or **Regional map**. Move the sample contact from **Far** to **Near** to watch the zoom delay, then choose **Far** to test the faster return to a wide view. Set **Near**, **Middle**, **Far** and **Wait before zooming in** separately for radar and regional map. The table shows the defaults. Ranges measure from the center to a side edge. Use the sliders or **−** and **+** for 0.5 km and 0.1 second steps. The limits are 0.5–64 km for radar and 0.5–256 km for the regional map. The three distances stay in ascending order. Each delay can run from immediate to 10 seconds. Choose **Save all changes**.

The first two views begin widening right away. Each waits for the selected delay, two seconds by default, before closing in. Changing just the delay or the icons keeps your zoom level. A distant objective can widen the regional map while the radar stays close. The full map always shows the entire area. Zoom leaves sensor range, weapon locks and the game's tactical map alone.

Read the distance **between the two end ticks** above each view. The short tick marks halfway. The bar follows the zoom continuously, using KM or NM from the game's unit setting. To change its text size in the layout editor, select **Distance scale**.

**Contact icons** defaults to **Nuclear Option** in all three views. Flightview reads the game's current map symbol where available. **Flightview** restores the previous clean shapes. Arrowheads show aircraft, squares show ground units and pointed hulls show ships. Thin arrows and open chevrons show missile travel. If a map symbol is missing, the HUD uses the game's available team symbol or a Flightview shape. An unknown direction uses a neutral diamond until a course is available. The layout preview can borrow symbols from the current flight for its fictional positions. Changing icons keeps your color choice.

### Contact colors and lock feedback

Go to **Options → Flightview → Targeting**. With AceTargeting installed, select **Colors and lock effects**.

- **Use alternate enemy colors** starts on. Unselected enemies appear green. Selected enemies appear amber until the weapon confirms their individual locks. Each confirmed contact turns red even with the target list hidden. Firing leaves the marker red while the lock holds. If the lock drops, a still-selected target returns to amber.
- Radar and both Flightview maps show ordinary enemies in white and active destroy objectives in red. Brackets indicate selection. Incoming missile warnings keep their own colors. Choose **Off** and **Save all changes** to restore the game’s contact colors.
- **Lock animation** flashes the steady diamond once per confirmed lock or reacquisition. **Spin** turns the expanding diamond clockwise by a quarter turn over 0.4 seconds. **Expand** expands without turning. **Off** disables both the flash and the pulse. Try **Preview at full speed** or **Preview at half speed** to compare. These controls only change the display.

### Warnings and damage

Flight safety gets space first. Urgent warnings sit above the aim point, with missile guidance underneath the alert. Stall and terrain cues sit below. Speed and gear cues sit by the left and right instruments. Power, fuel and rotor cues stay near their gauges. Flight modes stay by the compass. Threats sit above the radar or map, weapon messages above the stores list and damage messages above the aircraft.

An incoming missile pulses the main readouts, compass, ladder, radar grid and weapon list red. The contact, targeting, low-fuel and damage indications retain their own meanings. The next alert cannot take a flashing alert's place between pulses. AIRBRAKE follows actual brake deployment.

The unbacked lower-right panel uses the aircraft's own damage display. Damaged and detached parts keep their status colors. Aircraft with an incomplete display can use a model silhouette. The panel shows small pylon symbols, a pair of selected stores where applicable and the active countermeasure. A single gun uses only its small mount symbol.

## Practice and removal

For a muted practice session on Windows you can explicitly run `Start-TestFlight.ps1` from the installed folder. The equivalent temporary game arguments are `-disableaudio -flightview-test-flight`. Remove both to return to normal. Ordinary launches do not start a mission or change the volume.

To remove assisted targeting, disable **AceTargeting** in the manager or move its folder outside the game with the game closed. For complete removal, remove both folders and refresh any manager packs that included them. Your configuration file can stay in place.

## Source and compatibility

[Plugin source](src/) · [Build instructions](BUILD.md)

The plugin works alone or with the other four mods. We checked the plugins together and separately on Nuclear Option 0.35.4. The flight trials used an isolated single-player game and simulated inputs. Physical controllers, Steam Deck and multiplayer still need separate testing.

Other Nuclear Option mods — [CI-22B](https://github.com/redlinejp/CI-22B) · [GP-06-Crossfire](https://github.com/redlinejp/GP-06-Crossfire) · [AceTargeting](https://github.com/redlinejp/AceTargeting) · [TracerCam](https://github.com/redlinejp/TracerCam)
