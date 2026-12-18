# L4D2 Multi-Monitor Splitscreen Co-Op

**Two players, one PC, two screens, one copy of Left 4 Dead 2.** A keyboard-and-mouse player on one monitor and a controller player (Switch Pro with gyro aim) on a second screen — a TV, a CRT, a projector — each with a full-size 16:9 view and a normal HUD. A third player can join from a Steam Deck or another PC over the LAN.

[![CI](https://github.com/ash3-e/l4d2-multimonitor-splitscreen-coop/actions/workflows/ci.yml/badge.svg)](https://github.com/ash3-e/l4d2-multimonitor-splitscreen-coop/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
![Windows](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4)
![C#](https://img.shields.io/badge/built%20with-C%23%20(csc%20%E2%80%94%20no%20SDK)-512BD4)

L4D2 has local splitscreen, but it squeezes both players into half of one window and gives each an odd 8:9 slice. This launcher runs the game on an invisible, double-wide virtual display, turns each half into a proper 16:9 view, and mirrors each view live onto the screen its player is sitting at. Everything it changes is **session-only**: when you quit, your game, add-ons, settings and monitor layout are put back.

> [!NOTE]
> Sessions use `sv_cheats 1` (the game needs a cheat command to route the keyboard to the right player), so they earn **no achievements**. Normal L4D2 is untouched.

---

## What it does

- **Full 16:9 view per player.** 1920×1080 each, field of view 100, instead of 8:9 slices. Each view is copied with DWM thumbnails to the screen of its player, pixel-for-pixel on the keyboard player's monitor and scaled to fit the second screen.
- **Campaign picker.** A launcher screen styled as a CEDA evacuation notice, built from the game's own art (read from your install at run time; no game assets are included here). All 14 campaigns, Left 4 Dead and Left 4 Dead 2.
- **Survivor select for both players.** After campaign and difficulty, each player picks and confirms one of the campaign's four survivors. The pair has to be valid (no duplicates), and picks follow you across maps and campaigns. → [Survivor picks](docs/survivor-picks.md)
- **Auto-continue.** Win a finale and both players (and any LAN player) are moved to the next campaign without rejoining.
- **Switch Pro controller with proper gyro.** Xbox-positional buttons, the game's own gyro "Camera" action, L3 flashlight, R3 weapon swap, and HUD button hints redrawn with the Switch Pro's labels. → [Controller](docs/controller.md)
- **Keyboard never jumps to the controller player.** The root cause (a Steam Input action loop inside the game) is fixed, and a safety net watches for it. → [How it works](docs/how-it-works.md#why-the-keyboard-jumps-to-the-controller-player)
- **Display handling for TVs and CRTs.** TV-safe desktop size, overscan margins you can adjust while playing, a thicker crosshair overlay for small screens, and a repair for Windows re-applying an old monitor layout. → [Displays](docs/display-and-crt.md)
- **Third player over the LAN.** The session runs as a LAN server and prints the exact `connect` line to type on a Steam Deck. → [LAN and Steam Deck](docs/lan-and-steam-deck.md)
- **Game sound on both screens' speakers** with a live per-process audio copy. → [Audio](docs/audio.md)
- **Left 4 Meow chat list** (optional mod): the cat commands are printed in colour in the chat at every level.

## Requirements

| | |
|---|---|
| OS | Windows 10 or 11 (64-bit) |
| Game | Left 4 Dead 2 on Steam |
| Screens | Two (a second monitor, TV or CRT). Single-monitor fallback exists but is cramped. |
| Virtual display | The **SudoVDA** virtual display driver, installed with [Apollo](https://github.com/ClassicOldSong/Apollo) (a Sunshine fork). Without it the launcher falls back to `compact` mode (no virtual display; half-width views on the keyboard monitor). |
| Controller | Switch Pro Controller (Bluetooth or USB) through Steam Input. The bundled layout and gyro setup are made for it. |
| To build | Nothing to install: the C# compiler (`csc.exe`) that ships with Windows is used. |

## Quick start

```powershell
git clone https://github.com/ash3-e/l4d2-multimonitor-splitscreen-coop.git
cd l4d2-multimonitor-splitscreen-coop
.\build.ps1
```

`build.ps1` compiles `src\*.cs` into `L4D2 Co-Op Mod.exe`, creates your `splitscreen.ini` from [`splitscreen.example.ini`](splitscreen.example.ini) the first time, and puts a launcher copy on your Desktop. (`-NoDesktopCopy` skips the Desktop; `-IconPath` picks an icon.)

Then:

1. Turn the Switch Pro on (Bluetooth or cable) and make sure Steam is signed in.
2. Double-click **L4D2 Co-Op Mod.exe**, pick a campaign and difficulty, then each player picks a survivor and confirms.
3. The game loads straight into the map. **Player 2 joins by itself** a few seconds later (the map reloads once; L4D2 can't start a map with two local players, so the launcher presses F9 for you).
4. If the keyboard player shows **IDLE**, click the mouse. If the controller player shows IDLE, press **ZR**.
5. Quit the game normally. Everything is restored and the virtual display is removed.

If player 2 doesn't appear, press **F9** yourself and read `launcher.log`.

To skip the picker and reuse your last survivors, run either command in PowerShell from the folder containing the built launcher.

```powershell
& '.\L4D2 Co-Op Mod.exe' --campaign l4d2-dark-carnival
& '.\L4D2 Co-Op Mod.exe' --map c2m1_highway
```

The Desktop copy reads the neighboring `L4D2 Co-Op Mod.exe.home` file to locate the checkout’s configuration and assets. If you move the checkout, rerun `.\build.ps1` in its new folder to refresh that path.

## Configuration

All settings live in `splitscreen.ini` (your private copy; git ignores it), each with its explanation. The full list is in **[docs/configuration.md](docs/configuration.md)**. The ones you're most likely to touch:

| Setting | Default | Meaning |
|---|---|---|
| `PlayerFov` | `100` | Field of view on both screens |
| `SurvivorPick` | `yes` | `yes` = pick survivors each launch, `last` = reuse last picks, `no` = off |
| `AutoNextCampaign` | `yes` | Move to the next campaign after a finale |
| `SessionAddons` | viewmodel packs, Left 4 Meow, Slaughterpark music, custom campaigns | The only Workshop add-ons loaded for a session |
| `Overscan*` | `0` | Margins (%) around the second screen's picture; adjust live with Ctrl+Alt+arrows |
| `AudioOnBoth` | blank | Playback devices that should each play the game's sound |
| `LanServer` | `yes` | Let a third player join over the LAN |
| `RenderMode` | `virtual` | `virtual` (SudoVDA) or `compact` (no virtual display) |

## Documentation

| Guide | What's in it |
|---|---|
| [How it works](docs/how-it-works.md) | Architecture, the virtual display, why the keyboard is player 2, the remote console |
| [Configuration](docs/configuration.md) | Every `splitscreen.ini` setting |
| [Controller](docs/controller.md) | Buttons, gyro layout, stick sensitivity, Bluetooth pairing |
| [Survivor picks](docs/survivor-picks.md) | The select step, validity rules, how picks are applied in game |
| [LAN and Steam Deck](docs/lan-and-steam-deck.md) | Third player setup |
| [Audio](docs/audio.md) | Sound on both screens, and why it can't be per player |
| [Displays and CRTs](docs/display-and-crt.md) | TV-safe modes, overscan, crosshair overlay, layout repair |
| [Session changes](docs/session-changes.md) | Exactly what is changed in the game and restored on exit |
| [Troubleshooting](docs/troubleshooting.md) | Symptoms and fixes |
| [Test log](docs/test-log.md) | What has been verified, and what hasn't |
| [TESTING.md](TESTING.md) | A hands-on checklist for a new setup |

## Project layout

```
src/                         C# launcher source (single exe, no dependencies)
  L4D2Splitscreen.cs           session: display, patches, game launch, console, auto-continue
  CampaignPicker.cs            picker UI and survivor step
  PadInput.cs                  reads the controller before the game runs
  CrtCrosshair.cs              thicker crosshair overlay on the second screen
  GameConsole.cs               remote console (netcon) client
  SwitchGlyphs.cs              redraws the HUD button glyph sheet with Switch Pro labels
  AudioMirror.cs               per-process audio copy to another output device
  Vtf.cs                       decoder for the game's textures (used for picker art)
cfg/                         game config templates (session cfg, controller binds, keyboard binds, chat list)
steam-input/                 Steam Input layout for the Switch Pro (Xbox pad + official gyro)
tools/                       Set-CrtMode.ps1, Set-DisplayScale.ps1
docs/                        guides
splitscreen.example.ini      default settings, every key explained
build.ps1                    builds the exe with the csc.exe in Windows
```

## Contributing

Issues and pull requests are welcome; see [CONTRIBUTING.md](CONTRIBUTING.md). Please read [SECURITY.md](SECURITY.md) before posting logs: they can contain your LAN address and Steam account id.

## Credits and notices

- The side-by-side 16:9 splitscreen method comes from the Steam guide *"Local multiplayer/coop with splitscreen on two monitors"*.
- Virtual display: **SudoVDA** from the [Apollo](https://github.com/ClassicOldSong/Apollo) project.
- The gyro group in the Steam Input layout is copied from L4D2's official Switch Pro layout (Workshop item 2237961735, "L4D2 Switch Pro"), so gyro aim feels the same as the official one. See [docs/controller.md](docs/controller.md#the-steam-input-layout).
- *Left 4 Meow* (Workshop 3829022697) is an optional mod by its own author.
- Left 4 Dead and Left 4 Dead 2 are trademarks of Valve Corporation. This project is unaffiliated and ships no Valve assets.

## License

[MIT](LICENSE)
