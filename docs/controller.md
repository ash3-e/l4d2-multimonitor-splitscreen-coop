# Controller (Switch Pro)

Steam Input hands the Switch Pro to the game as an emulated Xbox pad, **by position**: bottom face button = Xbox A, right = B, left = X, top = Y. So L4D2's default Xbox controls land on the same physical places. For the session the HUD's button hints are redrawn with the Switch Pro's own labels for those places (`SwitchButtonGlyphs=yes`).

| Action (L4D2 Xbox default) | Xbox button | Switch Pro button (same place) | HUD shows |
|---|---|---|---|
| Jump / menu accept | A (bottom) | B | B |
| Reload | B (right) | A | A |
| Use / pick up | X (left) | Y | Y |
| Recenter gyro (`+resetcamera`) | Y (top) | X | X |
| Fire / shove | RT / LT | ZR / ZL | ZR / ZL |
| Look around 180° / crouch (toggle) | RB / LB | R / L | R / L |
| Scoreboard / pause menu | Back / Start | − / + | − / + |
| Flashlight on/off | left stick click | L3 | |
| Primary ⇄ secondary weapon | right stick click | R3 | |
| Zoom | d-pad up | d-pad up | |
| Grenade / pills / slot 5 | d-pad left / right / down | same | |

R3 alternates primary and secondary. After another weapon change (d-pad slots) one press may select the weapon already in hand; the next press switches.

**Right stick** looks 1.33× faster than L4D2's stock (`joy_yawsensitivity -2.0`, `joy_pitchsensitivity 1.33`). This does not affect the gyro.

The binds are in [`cfg/l4d2dual_p2_switchpro.cfg`](../cfg/l4d2dual_p2_switchpro.cfg). They are written as `cmd2 ...` for "splitscreen player 2"; with the default `KeyboardSide=second` the launcher rewrites them to the controller's real player. They are based on the game's own `360controller.cfg` **without** its `unbindall`, which would wipe the keyboard binds.

## The Steam Input layout

[`steam-input/controller_switch_pro.vdf`](../steam-input/controller_switch_pro.vdf) is a hybrid:

- **Buttons and sticks:** an Xbox pad, using the game binds above. There are **no Steam Input game actions on buttons**: those are exactly what moved the keyboard to the controller player ([why](how-it-works.md#why-the-keyboard-jumps-to-the-controller-player)).
- **Gyro:** copied from L4D2's official Switch Pro layout (Workshop item 2237961735): an absolute mouse (sensitivity 91, acceleration 2) feeding the game's own **Camera** action, with low haptics. This is the one thing in the layout that is not an Xbox-pad output.
- **Y / top face** is bound to `+resetcamera` to recenter the gyro, as in the official layout.

`controller_switch_pro.xbox-only.vdf` is an earlier variant that turns the gyro into right-stick movement. It felt unresponsive (or kept spinning), which is why the hybrid exists. It is kept for comparison.

### Installation

On start, with `SteamInputLayout=launcher` the launcher copies the layout to `<Steam>\steamapps\common\Steam Controller Configs\<account id>\config\550\controller_switch_pro.vdf` and assigns it to L4D2 in `configset_controller_switch_pro.vdf`. It leaves an existing personal layout alone, and only replaces its own when the copy in this repo is newer, so changes you save in Steam's controller editor are kept. `SteamInputLayout=game` removes the assignment and uses L4D2's own layout (the keyboard will jump).

Steam reloads a changed layout when the controller reconnects or Steam restarts.

### Tuning the gyro

Press the **Steam/Home** button → *Controller layout* → *Edit* → gyro. Steam saves your change and the launcher won't overwrite it. Avoid editing the gyro group in the `.vdf` by hand; it is a copy of the official one and reproducing it exactly is the point. In-game stick sensitivity is in `cfg\l4d2dual_p2_switchpro.cfg`.

## Keyboard binds

[`cfg/l4d2dual_keys.cfg`](../cfg/l4d2dual_keys.cfg) holds the keyboard and mouse binds. The game's `360controller.cfg` runs `unbindall` the first time it sees an Xbox-style pad, which wipes the keyboard binds from your Steam Cloud config. So the session cfg executes this file, and the launcher executes it again on every map. Edit it if your keyboard binds differ from the defaults.

## Pairing the Pro Controller over Bluetooth

Pairing goes through Windows: Settings → Bluetooth & devices → Add device → Bluetooth (or run `DevicePairingWizard.exe`). Hold the sync button on top until the lights sweep, then pick *Pro Controller*.

If it pairs, shows *Connected* for a second, then *Not connected*:

- Make sure no Nintendo Switch nearby is on or docked; the controller jumps back to it.
- Disable "Allow the computer to turn off this device" on the Bluetooth adapter, its Wi-Fi half (for combo sticks) and their USB hub; disable USB selective suspend in the power plan.
- Remove stale *Pro Controller* entries from Settings → Bluetooth & devices and pair again.
- Update the Bluetooth driver (old combo-stick drivers are a common cause).
- A USB-C cable works with Steam immediately.

## Hotkeys while playing

| Keys | Effect |
|---|---|
| F8 | Restart the campaign (player 2 rejoins automatically) |
| F9 | Add the second local player |
| F10 | Write `in_forceuser`, `sv_cheats`, `sc_enable` and the loaded add-ons to `left4dead2\console.log` |
| F11 | Put the keyboard back on its player |
| Ctrl+Alt+Up / Down / Left / Right | Move the second screen's picture 1% (at an edge, that edge moves in) |
| Ctrl+Alt+PageDown / PageUp | Shrink / grow the picture 1% on every side |
| Ctrl+Alt+Home | Remove all margins |
| Ctrl+Alt+Plus / Minus | Thicker / thinner crosshair on the second screen (0 = off) |

Margin and crosshair changes are saved to `splitscreen.ini`.
