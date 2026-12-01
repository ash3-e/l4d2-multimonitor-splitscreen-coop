# How it works

## Overview

```mermaid
flowchart LR
    P[Campaign picker<br/>+ survivor step] --> L[Launcher session]
    L -->|SudoVDA| V[(Invisible 3840x1080<br/>virtual display)]
    L -->|session-only edits| G[L4D2 files<br/>VPK bytes, cfg, scripts]
    L -->|launch options| E[left4dead2.exe<br/>side-by-side splitscreen]
    E --> V
    V -->|DWM thumbnail, 1:1| K[Keyboard monitor<br/>player 2]
    V -->|DWM thumbnail, scaled| C[Second screen / CRT<br/>player 1, controller]
    L <-->|netcon + password| E
    L -->|WASAPI loopback| A[Other audio device]
```

1. The launcher creates an invisible **3840x1080 virtual display** with the SudoVDA driver and runs the game there (`-adapter N`) in L4D2's own side-by-side splitscreen. The driver removes the display itself if the launcher stops. The launcher also puts your real monitors back where you had them, because Windows sometimes re-applies an old layout ([details](display-and-crt.md#windows-re-applying-an-old-layout)).
2. The game's `splitscreen_config.txt` gives each side-by-side view `"8 by 9"`. For the session only, the launcher changes that to `"16 by 9"` with a field of view of 100 (`PlayerFov`), so each half becomes a full 1920x1080 view. This is the method from the Steam guide *"Local multiplayer/coop with splitscreen on two monitors"*.
3. The keyboard player's half is shown **pixel-for-pixel on the keyboard monitor** while the game has focus. Alt-Tab away and that monitor shows your desktop again. While a menu or the console is open it shows the **whole game window**, because L4D2 draws its menus across both halves.
4. The controller player's half is **stretched to fill the second screen**, inside an adjustable overscan margin so the HUD isn't cut off by TVs.
5. The mouse is kept inside the game window, and a copy of the pointer is drawn on the keyboard monitor so menus can be clicked.
6. The views are copied with DWM thumbnails, which adds about one frame of delay.

A thicker crosshair is drawn on the second screen only: L4D2 has one set of crosshair settings for both players, and on a small screen the game's 2-pixel lines shrink to about 1 pixel. About 20 times a second the launcher looks at the middle of the controller player's view, finds the game's own crosshair and draws it again over the picture with thicker lines (`CrtCrosshairThickness`). `CrtCrosshairThickness=0` turns the overlay and the screen reads off.

## Why the keyboard is player 2

L4D2 always gives the first controller to splitscreen player 1. With the keyboard on player 1 too, the controller moved the keyboard player. So the keyboard is moved to player 2 with `in_forceuser 1`, as the Steam guides recommend. `in_forceuser` is a cheat cvar, so sessions run with `sv_cheats 1` and earn no achievements.

## Why the keyboard jumps to the controller player

*(Found by watching `in_forceuser` live through the remote console while firing the controller.)*

L4D2 has its own Steam Input support with button *actions* (fire, jump, ...). Whenever it runs one of those actions it first sets `in_forceuser` to the controller's player so the command goes to them, and never sets it back. That moves the keyboard and mouse to the controller player on every trigger press. The value flipped from 1 to 0 the moment the trigger was pulled, 23 times in 30 seconds. It doesn't depend on `sc_enable`. The code is in `client.dll`, in the loop that reads the Steam Input actions, and it only runs when Steam applies an *action-based* layout.

- **The cause:** Steam was never using this project's layout for L4D2. Steam only uses a personal layout when the controller type's config set (`configset_controller_switch_pro.vdf`) points the game at it. Without that, Steam applies L4D2's own action-based layout.
- **The fix:** the launcher adds that entry (`"550" { "autosave" "1" }`, the same thing Steam writes when you pick a layout). The bundled layout outputs only an Xbox pad, with no actions, so the loop never runs. Steam reads the file when a controller connects or Steam starts, so after the first install turn the controller off and on once (or restart Steam).
- **Safety net:** 4 times a second the launcher silently checks `in_forceuser` through the game's remote console and puts it back if it's wrong. If Steam ever applies another layout the keyboard is back within about a quarter second, and `launcher.log` says so.
- A virtual Xbox pad doesn't trigger this (no actions), which is why an emulated pad can pass a test that the real pad fails.
- **F11** puts `in_forceuser` back by hand; **F10** writes `in_forceuser`, `sv_cheats`, `sc_enable` and the loaded add-ons to `left4dead2\console.log`.

L4D2's own Steam Controller support is switched off for sessions (`sc_enable 0; sc_enable2 0`). The game reads the Switch Pro as Steam Input's emulated Xbox pad, and Steam Input does the gyro. These two settings are saved in your Steam Cloud config, so the launcher writes your normal values back there after the game exits.

## Remote console (netcon)

Each session starts the game with `-netconport` (first free port from 27950) and a new random `-netconpassword`. The game listens on every adapter; a client without the password is refused. The launcher uses the console to:

- print the LAN connect line,
- hook the finale for auto-continue,
- apply survivor picks,
- run the keyboard safety net.

The password is masked in `launcher.log`.

Facts that shaped the design (all found by testing):

- Console commands run as the splitscreen player who owns the keyboard (player 2). The game only takes server commands (`script`, `changelevel`, `sb_takecontrol`) from the host, so the launcher sends those as player 1: `cmd1 <command>`.
- `cmd1` makes the game switch the command's player, which **releases held keys**. It's used for one-off commands, never polled. The keyboard safety net is sent plainly for that reason.
- The console splits commands on `;`, even inside `script`. Multi-statement VScript therefore goes into `.nut` files under `left4dead2\scripts\vscripts\` (loose files load) and is run with `script_execute`. See [session changes](session-changes.md#game-scripts).
- Typing in the console doesn't work in this layout, because the keyboard belongs to player 2. F-keys, chat and menus work.

## Auto-continue

When a finale is won the console says which campaign is next. About 12 seconds later both players (and any LAN player) move straight into it with `changelevel`, so nobody has to rejoin. The order is the picker's: Left 4 Dead campaigns, then Left 4 Dead 2, and after Cold Stream it starts again at No Mercy. A small game script (`l4d2dual_launcher.nut`, deleted after the session) reports the `finale_win` event to the launcher. Turn it off with `AutoNextCampaign=no`.

## Joining the second player

L4D2 can't start a map with two local players. The launcher watches the game console and presses **F9** (the key bound to add the second local player) a few seconds after the map has loaded; the map reloads once. It does this again after every map restart (**F8**) or new campaign. `AutoAddPlayer2=no` if you'd rather press F9 yourself.

## Code map

| File | Responsibility |
|---|---|
| `src/L4D2Splitscreen.cs` | The session: display setup, VPK patches, add-on mounting, game launch, DWM thumbnails, hotkeys, remote console handling, auto-continue, survivor application, restore on exit |
| `src/CampaignPicker.cs` | The picker window, the survivor step, game-art loading |
| `src/PadInput.cs` | Controller input for the picker (before the game runs) |
| `src/GameConsole.cs` | TCP client for the game's remote console |
| `src/CrtCrosshair.cs` | Crosshair overlay for the second screen |
| `src/SwitchGlyphs.cs` | Redraws the HUD button glyph sheet |
| `src/AudioMirror.cs` | Copies the game's audio to another device |
| `src/Vtf.cs` | Decodes the game's VTF textures (picker art) |
