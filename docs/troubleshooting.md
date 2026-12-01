# Troubleshooting

Start with `launcher.log` in the launcher's folder: it records everything the last launch did. **Read it before sharing it** — it can contain your LAN address, Steam account id and monitor names.

| Symptom | Likely cause and fix |
|---|---|
| The game never starts; the launcher says to check Steam | Steam is waiting on a question, e.g. "You are logged in on another computer already playing…". Answer it in Steam yourself (choosing *Continue* ends the other session). |
| Player 2 never appears | Press **F9**. The log says what happened. If the map isn't loaded yet, wait; the launcher joins player 2 a few seconds after the map is up. |
| The keyboard/mouse start steering the controller player | Steam is applying L4D2's own layout. Turn the controller off and on, or restart Steam, then check `launcher.log` for "The keyboard had jumped". **F11** puts it back by hand. See [how it works](how-it-works.md#why-the-keyboard-jumps-to-the-controller-player). |
| Keyboard binds don't work (can look but can't move/shoot) | The game's `360controller.cfg` ran `unbindall`. The launcher re-runs `cfg\l4d2dual_keys.cfg` every map; run it by hand with `exec l4d2dual_keys` from the host console, and edit the file if your binds differ. |
| Gyro is unresponsive or keeps spinning | The layout assigned isn't the hybrid one. Steam's own log says whether the hybrid layout is active ("mapping uses xinput : true"); reconnect the controller or restart Steam, make sure `SteamInputLayout=launcher`. Don't hand-edit the gyro group. |
| Controller doesn't react in the survivor step | Turn it on *before* starting the launcher. The mouse works on player 2's card as a fallback. `SurvivorPick=no` skips the step. |
| HUD or taskbar cut off on the TV | Adjust `Overscan*` live (Ctrl+Alt+arrows), or use a TV-safe desktop size: [displays](display-and-crt.md). |
| Windows keeps putting the second screen back as main display at a low resolution | Normally repaired by the launcher; see [displays](display-and-crt.md#windows-re-applying-an-old-layout). |
| "SudoVDA not available" in the log | The driver isn't installed; the launcher falls back to `compact` mode. Install [Apollo](https://github.com/ClassicOldSong/Apollo) (it installs SudoVDA) for full-size views. |
| No achievements | Expected: sessions use `sv_cheats 1`. |
| Add-ons missing in the session | Check `SessionAddons`, that you're subscribed (Workshop items you aren't subscribed to are never downloaded), and press **F10** to list what loaded. |
| Left 4 Meow chat list not showing | Needs `ChatInfo=yes` and `HideChat=no`; it prints about 12 s after both players are in. |
| A third player can't connect | Same network? Right address (the picker shows it)? `LanServer=yes`? Their own Steam account that owns L4D2? Note the message the game shows. |
| Pro Controller pairs then disconnects | See [controller → Bluetooth](controller.md#pairing-the-pro-controller-over-bluetooth). A USB cable works immediately. |
| The launcher says it is already running | Only one session at a time. Close the other launcher/game, or end its process in Task Manager. |
| Build fails | `csc.exe` must exist at `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\`. It comes with Windows; rebuild with `.\build.ps1 -NoDesktopCopy`. If the exe is in use, close the game and launcher first. |

## Getting the game back to normal

Quit the game from its menu: everything is restored. If something was left behind after a crash, start the launcher once and quit again (it repairs the game files on start), or use Steam's *Verify integrity of game files*.
