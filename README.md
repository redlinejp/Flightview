# Flightview 0.4.6

**[Download Flightview ZIP](https://github.com/redlinejp/Flightview/releases/latest/download/Flightview.zip)** · [All releases](https://github.com/redlinejp/Flightview/releases) · [Build from source](BUILD.md)

Flightview keeps the cockpit, HUD-only view and third-person chase camera on one instrument layout. It uses Nuclear Option’s HUD font, colors, weapon sights, aircraft status and equipment icons in flight. Nuclear Option draws the markers on vehicles and targets. The plugin needs no separate artwork download. Built against Nuclear Option 0.35.4 and BepInEx 5.4.23.6 x64.

## Screenshots

In-game screenshots from Flightview 0.4.3 with optional TracerCam. The current release adds the shared controls menu. [Jump to installation](#install-or-update).

**Cockpit layout**

Check the radar scale, fuel, throttle and remaining stores while keeping the horizon in view.

[![Cockpit flight instruments with a distance scale above the radar and a loadout diagram on the right](screenshots/cockpit-hud.png)](screenshots/cockpit-hud.png)

**Layout editor**

Drag an instrument onto the grid, nudge it a pixel at a time or resize it around its center.

[![Flightview grid editor with the TracerCam window selected and position and size controls visible](screenshots/layout-grid.jpg)](screenshots/layout-grid.jpg)

## Install or update

1. Quit Nuclear Option and close the mod manager. In Steam open **Nuclear Option → Manage → Browse local files**.
2. For a first mod, install the Windows x64 Mono edition of [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) alongside `NuclearOption.exe`. Keep an existing working BepInEx 5 installation.
3. Move any earlier version of this HUD and camera mod out of `BepInEx/plugins`. Keep the backup outside the game. Two copies can both receive camera and targeting inputs.
4. Copy **Flightview** into `BepInEx/plugins`. Check for `Flightview/Flightview.dll` inside that folder. This gives you the HUD, cameras, radar and maps with Nuclear Option's targeting.
5. Move the old **FlightviewTargeting** companion out of the game, including any disabled copy. Keep the old configuration. For assisted selection, install **AceTargeting 0.4.6** beside **Flightview**. It can also run on its own.
6. In Nuclear Option Mod Manager, enable each mod you want and refresh saved packs. Avoid reapplying a pack with the previous targeting companion.
7. Check `BepInEx/LogOutput.log` for `Flightview 0.4.6 ready` and, when installed, `AceTargeting 0.4.6 ready`. Flightview keeps `local.flightview.cfg`. AceTargeting imports prior targeting choices once and then uses `local.acetargeting.cfg`.

Flightview listens to the actions you assign in Nuclear Option. Keep those bindings, including your joystick setup. If the game update reset them, reassign them in the game's own Controls menu. Flightview does not restore or recalibrate controllers. Use **Options → Flightview → Controls** for Flightview's extra shortcuts.

### Steam Deck with Proton

Use the same ZIP, the Windows game and Windows x64 BepInEx 5. In Desktop Mode use Steam’s **Browse local files** to locate the game. Put this in Steam launch options

```text
WINEDLLOVERRIDES="winhttp.dll=n,b" %command%
```

Preserve your usual options after `%command%`. Start once to generate BepInEx’s configuration, then quit. Under `[Chainloader]` in `BepInEx/config/BepInEx.cfg`, set `HideManagerGameObject = true`. Keep the capitalization of the folders. The mod manager is optional. Physical Deck play remains unverified.

## Bind Flightview commands

Open **Options → Flightview → Controls**. Flightview shows a page for each installed companion. Select **AceTargeting** for Select next target and Toggle multi-lock, or **TracerCam** for its six camera shortcuts. **Follow temporarily** stays on the Flightview page because it moves the camera. All three targeting gestures require AceTargeting in assisted mode. With native targeting, use the game's own Select action.

Each mod saves its own bindings. Without Flightview, the two companions show their own **Controls** buttons under **Options → AceTargeting** and **Options → TracerCam**. CI-22B and GP-06 Crossfire use the game's existing actions.

Each action accepts **Keyboard or mouse** plus two **Gamepad or joystick** buttons. To use both an Xbox controller and a flight stick, select slot **1** and press the Xbox button you want, then select slot **2** and press the stick button. Either slot accepts either device. The numbers identify alternatives for the action, independent of USB port or connection order.

- Use a device assigned to your pilot in Nuclear Option. Select a digital button the game recognizes. Set axes, triggers reported as axes, calibration and native flight actions in the game's own Controls menu.
- Press **Esc** or wait 12 seconds to cancel capture. **Clear** removes one slot. **Reset defaults** previews this page's original bindings. **Revert changes** discards edits. Choose **Save controls** before switching pages. Other settings have separate Save buttons.
- The editor checks for duplicate shortcuts across Flightview, AceTargeting and TracerCam. A warning about a native control means both actions could run. Check other mods separately. Changing shortcuts leaves the game's bindings alone.
- If you see **Check device**, reconnect the controller or select the slot and press a button on the replacement. When no persistent device ID is available, the model must be unique. Two indistinguishable devices cannot share this fallback.

For a key combination, hold the modifiers before pressing the main key. Release a modifier by itself to bind it alone. Mouse 1 is left click, Mouse 2 is right click and Mouse 3 is the wheel button.

### Default Flightview and AceTargeting shortcuts

| Action | Existing gesture | Extra shortcut by default |
| --- | --- | --- |
| Cycle view | Tap Switch View | Left Ctrl + F8 |
| Show / hide cockpit | First person only | Left Ctrl + F6 |
| Enter / leave orbit | Hold Switch View | Unbound |
| Cycle radar and maps | Hold Switch Countermeasure | Left Ctrl + F7 |
| Select next target | Tap Select | Left Ctrl + F9 |
| Follow temporarily | Hold Select | Unbound |
| Toggle target view | Center in chase | Unbound |
| Look at target | Hold in chase | Left Alt |
| Toggle multi-lock | Hold Next Weapon | Unbound |

The extra buttons for orbit, radar and multi-lock work with a single press. **Follow temporarily** starts immediately and returns to the previous view on release. **Look at target** works while held in chase. The original hold gestures stay available. A short press of Switch Countermeasure changes the active system on release. Assign a different button if you want a dedicated map key.

## Customize the HUD

Open **Options → Flightview** beside the game's HUD tab. Click a group in the preview or use the arrows beside the instrument name.

- **Position.** Drag to snap the center to a 10-unit grid. Cycle **Snap** through 5, 10, 20 or off. **Left**, **Up**, **Down** and **Right** nudge one unit. X and Y refer to the group center on a 1920 by 1080 reference canvas.
- **Size.** Drag the blue corner, scroll over the preview or use the slider. The center stays put unless the panel needs to shift to fit on screen. Shrinking it brings it back to the saved center.
- **Text.** Set **All text**, **Group text** and instrument size first. Use the Text arrows to choose a label or value, then use **−** and **+** to match the number in **HUD px**. At 18 HUD px, capital letters are 12 screen pixels tall at 1280×800, 18 at 1920×1080 and 36 at 3840×2160 before fitting. Long text may shrink to fit. **Auto** restores automatic sizing for that item.
- **Readouts.** Toggle AOA, Mach, G, peak G, AGL and V/S individually or together. G, peak G, AGL and V/S are pilot-view instruments. Chase shows digital fuel and throttle. AOA and Mach use the live cockpit instrument values in both views. Flightview hides the original instrument labels and their separate angle and degree symbols.
- **Target list.** **Targets auto** follows the chat, mission messages and kill feed, returning to its saved position when clear. It can move beside a tall panel or show an overflow count. **Targets fixed** keeps the saved position. **Targets off** hides the list. With no targets, there is no heading.
- **Preview.** Switch between **Pilot view** and **Chase view**, **Radar** and **Large map**, or use **Show alerts**. Preview instruments are samples. They do not move your camera or issue flight commands.

Choose **Save layout** to apply the draft across aircraft. Undo, reset and revert operate on the layout separately from shortcuts. The file is `BepInEx/config/local.flightview.layout`. Copy it to the same location on Steam Deck or move it outside the folder with the game closed to return to the standard layout.

### TracerCam in single-player

- **With TracerCam 0.5.1**, open **Options → Flightview → TracerCam**. It starts in **Auto** with **Impact only** on a fresh setup. Turn on **Use Flightview grid**, save the camera settings, move or resize the 3:2 preview and choose **Save layout**. **Right Ctrl + F9** stops the camera. **Right Ctrl + F6** from Off arms Auto. Only one camera draws the inset.
- **With Flightview alone**, switch **TracerCam** on in the layout editor. Position it like any other group and choose **Save layout**. The built-in view shows the available pod between shots and can follow your own tracers and missiles. It is off by default. The separate plugin is optional and is not included in this ZIP.

## Flying

Cycle cockpit → rear chase → HUD-only → cockpit. Tap or hold Switch View again to leave orbit and return to the prior view. In chase and HUD-only, pan and tilt recenter on release. Chase eases bank out after two wheels touch down and blends back into the native crash camera. The cockpit retains its normal camera.

### Contacts and weapons

Flightview uses Nuclear Option's own world markers, selected colors and weapon sights. The optional list at upper left names your targets in order. Pending marks remain green and confirmed locks turn red on the list. The game colors the markers in the world. **SHOOT** counts rounds ready now. A designation can remain selected outside the weapon's range or firing arc. Shooting alone does not clear the marks. No extra ammunition is supplied.

The HUD by itself leaves selection, target order and firing to Nuclear Option. With **AceTargeting** installed, open **Options → Flightview → AceTargeting**. Choose **Nuclear Option** to restore native selection or **AceTargeting** for assisted targeting. Press **Save changes** before leaving Options.

- The first tap favors an eligible contact near the center of your view. Aim at another contact or tap again to cycle. **Prefer attackers** gives aircraft targeting you priority on later taps after deliberate aim.
- **Adaptive** lets an eligible nearby rear threat enter the cycle. **If view is clear** only searches off screen when no eligible contact is visible. **On-screen only** keeps the cycle in view. Aircraft-launched air-to-air missiles are excluded. Selecting a threat behind you leaves weapon limits intact.
- Selections made on the game's tactical map take priority until cleared. Changing the radar view does not select a target.

- **Start with multi-lock** is on by default. Changes apply on the next aircraft. Hold Next Weapon to switch in flight. Eligible stores can add targets after designation, up to available ammunition.
- **Guided rockets** stay manual. Each Select tap adds at most one distinct eligible target inside the native cone and range. Fire passes ready marks to the native weapon manager in order. The game controls launch spacing and laser guidance. An unguided bomb has no lock. Its native impact circle and fall line keep their projected aim point.

### Radar and maps

Hold **Switch Countermeasure** or press **Left Ctrl + F7** to cycle through these three views. If you changed the binding, use your assigned **Cycle radar and maps** control. Distances below are measured from the centerline to either side.

| View | Orientation | Range |
| --- | --- | --- |
| Radar | Heading up, with extra space ahead | 2, 4 or 8 km. It follows your primary, other marked contacts and immediate threats, including threats from behind. With no nearby focus, it searches at 8 km. |
| Regional map | North up, centered on you | 8, 16 or 32 km. It also accounts for visible mission objectives and defaults to 16 km during a search. |
| Full map | North up, centered on the theater | The whole map stays in view at a fixed scale, including on rectangular maps. |

Open **Options → Flightview → Radar and maps**. Set **Near**, **Middle**, **Far** and **Zoom-in delay** separately for radar and regional map. The table shows the defaults. Ranges measure from the center to a side edge. Use the sliders or **−** and **+** for 0.5 km and 0.1 second steps. The limits are 0.5–64 km for radar and 0.5–256 km for the regional map. The three distances stay in ascending order. Each delay can run from immediate to 10 seconds. Choose **Save changes**.

The first two views begin widening right away. Each waits for the selected delay, two seconds by default, before closing in. Changing just the delay or the icons keeps your zoom level. A distant objective can widen the regional map while the radar stays close. The full map always shows the entire area. Zoom leaves sensor range, weapon locks and the game's tactical map alone.

Read the distance **between the two end ticks** above each view. The short tick marks halfway. The bar follows the zoom continuously, using KM or NM from the game's unit setting. To change its text size in the layout editor, select **Distance scale**.

**Contact icons** defaults to **Nuclear Option** in all three views. Flightview reads the game's current map symbol where available. **Flightview** restores the previous clean shapes. Arrowheads show aircraft, squares show ground units and pointed hulls show ships. Thin arrows and open chevrons show missile travel. If a map symbol is missing, the HUD uses the game's available team symbol or a Flightview shape. An unknown direction uses a neutral diamond until a course is available. The layout preview can borrow symbols from the current flight for its fictional positions. Contact and selection colors follow the game's theme. This setting leaves the game's tactical map, sights and markers on vehicles alone.

### Warnings and damage

Flight safety gets space first. Urgent warnings sit above the aim point, with missile guidance underneath the alert. Stall and terrain cues sit below. Speed and gear cues sit by the left and right instruments. Power, fuel and rotor cues stay near their gauges. Flight modes stay by the compass. Threats sit above the radar or map, weapon messages above the stores list and damage messages above the aircraft.

An incoming missile pulses the main readouts, compass, ladder, radar grid and weapon list red. The contact, targeting, low-fuel and damage indications retain their own meanings. The next alert cannot take a flashing alert's place between pulses. AIRBRAKE follows actual brake deployment.

The unbacked lower-right panel uses the aircraft's own damage display. Damaged and detached parts keep their status colors. Aircraft with an incomplete display can use a model silhouette. The panel shows small pylon symbols, a pair of selected stores where applicable and the active countermeasure. A single gun uses only its small mount symbol.

## Practice and removal

For a muted practice session on Windows you can explicitly run `Start-TestFlight.ps1` from the installed folder. The equivalent temporary game arguments are `-disableaudio -flightview-test-flight`. Remove both to return to normal. Ordinary launches do not start a mission or change the volume.

To remove assisted targeting, disable **AceTargeting** in the manager or move its folder outside the game with the game closed. For complete removal, remove both folders and refresh any manager packs that included them. Your configuration file can stay in place.

## Source and compatibility

[Plugin source](src/) · [Build instructions](BUILD.md)

This mod can be installed on its own. The five standalone plugins passed offline loader checks individually and together on Nuclear Option 0.35.4. Controls were checked offline using simulated controller inputs. Physical controllers, gameplay and Steam Deck operation still need in-game verification.

Other Nuclear Option mods — [CI-22B](https://github.com/redlinejp/CI-22B) · [GP-06-Crossfire](https://github.com/redlinejp/GP-06-Crossfire) · [AceTargeting](https://github.com/redlinejp/AceTargeting) · [TracerCam](https://github.com/redlinejp/TracerCam)
