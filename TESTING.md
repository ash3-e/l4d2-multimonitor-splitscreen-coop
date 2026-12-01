# Hands-on test checklist

Run this on a new setup, with the controller in hand and the keyboard and mouse at the first monitor. Write results in the right-hand column; paste relevant lines of `launcher.log` (after removing your LAN address, account id and monitor names) into an issue if something fails. What has already been verified is in [docs/test-log.md](docs/test-log.md).

"Keyboard monitor" = the monitor the keyboard player sits at. "Second screen" = the TV/CRT/monitor showing the controller player.

## Before starting
- [ ] After installing or updating the Steam Input layout, turn the Switch Pro off and on again (or restart Steam) so Steam reads the new layout assignment for L4D2. Without this Steam keeps L4D2's own layout and the keyboard jumps; the safety net then puts it back within about a quarter second.
- [ ] Switch Pro on and connected (Steam shows a "Controller connected" toast).
- [ ] Steam → Settings → Controller: Switch Pro configuration support is **on**.
- [ ] `splitscreen.ini` has `KeyboardSide=second` (the default).

## 1. Start
| Step | Expected | Result |
|---|---|---|
| Run `L4D2 Co-Op Mod.exe` | The campaign picker opens (all 14 campaigns, posters) | |
| Click a campaign | The survivor step opens (section 1b); after both confirm, the campaign loads and the keyboard monitor shows a full 1920x1080 view | |
| Wait about 10 s after the map appears | The map reloads once with 2 players; the second screen shows the second view, filling the screen | |
| Click the mouse | The keyboard player stops being IDLE | |
| Press **ZR** (if the controller player's view says IDLE) | The controller player stops being IDLE | |

## 1b. Survivor picks
Turn the Switch Pro on **before** starting the launcher.

| Step | Expected | Result |
|---|---|---|
| Click a campaign | Two cards: PLAYER 1 (keyboard) and PLAYER 2 (Switch Pro); the second screen shows player 2's card full screen | |
| Switch Pro: d-pad ◀ ▶, then the left stick | Only player 2's pick moves (on the keyboard monitor and on the second screen); player 1's doesn't | |
| Player 2's card, second line | Says "CONTROLLER HEARD (…)" once you've pressed something (write down what's in the brackets) | |
| Keyboard: ← → and A / D | Only player 1's pick moves | |
| Player 1: Enter (or the Confirm button) | Player 1's card turns green, CONFIRMED; that survivor shows TAKEN on player 2's card | |
| Switch Pro: move onto the TAKEN survivor | It's skipped | |
| Player 1: pick another survivor | The confirmation is cancelled | |
| Switch Pro: A (or B) | Player 2 confirms | |
| Both confirmed | "PROCEED TO EVACUATION ROUTE" with both names, then the game starts | |
| About 12 s after both players are in | Each player is the survivor they picked (look at the HUD portrait); `launcher.log`: "Survivors on …: keyboard player X, controller player Y" | |
| Next chapter, and after an auto-continue (section 7) | Still your survivors; after an L4D1 ↔ L4D2 switch: Nick = Bill, Rochelle = Zoey, Coach = Louis, Ellis = Francis | |
| The whole time | Nobody drops out of splitscreen | |

If the controller does nothing on the survivor step, the mouse works on player 2's card. `SurvivorPick=no` turns the step off.

## 2. Which input drives which screen
| Step | Expected | Result |
|---|---|---|
| Move the left stick | Only the **second screen's** view moves | |
| Move the right stick | Only the second screen's view turns | |
| W/A/S/D and mouse | Only the **keyboard monitor's** view moves or turns | |
| Fire with ZR many times while moving the mouse | The mouse never turns the controller player, not even briefly | |
| Esc menu open/close, a player going idle, then the keyboard | The keyboard is still on its own player | |
| After playing, look in `launcher.log` | No "The keyboard had jumped" line (if there is one, Steam isn't using the launcher's layout yet: turn the controller off/on) | |
| Mouse click (fire) | The keyboard player fires, the controller player doesn't | |

If the controller still drives the keyboard player, set `KeyboardSide=first`, run once, and note what happens. Also check Steam → Big Picture → Settings → Controller → Controller order.

## 3. Buttons (L4D2's Xbox defaults by position; the HUD shows the Switch Pro's labels)
| Button | Action | Result |
|---|---|---|
| bottom face (**B**) | jump / menu accept; HUD hints say **B** | |
| right face (**A**) | reload; HUD hints say **A** | |
| left face (**Y**) | use / pick up; HUD hints say **Y** (e.g. "Hold Y to heal") | |
| top face (**X**) | recenter gyro | |
| An idle controller player's prompt | says **ZR** to take over | |
| ZR / ZL | fire / shove | |
| R | look around 180° | |
| L | crouch (toggle) | |
| L3 | flashlight on/off | |
| R3 | primary ⇄ secondary weapon | |
| d-pad up | zoom | |
| Right stick | looks 1.33x faster than stock; gyro speed unchanged | |
| minus | scoreboard | |
| plus | pause menu (the keyboard monitor switches to the whole-window view while it's open) | |
| d-pad left / right / down | grenade / pills / slot 5 | |
| Chat at the start of each level | The Left 4 Meow command list, in colour | |

## 4. Gyro aim
| Check | Result |
|---|---|
| Tilting or turning the controller turns the controller player's view, never the keyboard player's | |
| Smooth and even: no surge when turning far, slow movements aren't lost | |
| Speed feels right (too slow / right / too fast) | |
| Haptic ticks while aiming are weak | |
| Drift when the controller sits still on a table | |
| Gyro and right stick together feel OK | |
| Top face button recentres the gyro | |

To tune: press the **Steam/Home** button → *Controller layout* → *Edit* → gyro. Steam saves your change and the launcher won't overwrite it.

## 5. Screens and HUD
| Check | Result |
|---|---|
| Second screen: the crosshair is clearly thicker than the game's; the keyboard monitor's is unchanged | |
| **Ctrl+Alt+Plus / Minus** make it thicker / thinner (0 = off) | |
| The crosshair disappears in the pause menu and comes back | |
| The whole taskbar (including the Start button) is visible on the second screen before starting | |
| Health bars at the bottom and weapon icons at the right are fully visible on every TV | |
| **Ctrl+Alt+arrows** (move) and **PageDown/PageUp** (shrink/grow) tune the picture and are saved | |
| Both screens: wider view (FOV 100) | |
| A black band with tearing along the bottom? If yes: press PrtScn and paste into Paint. Is the band in the screenshot too? (Yes = Windows draws it; no = it happens on the way to the screen) | |
| No subtitles when characters talk; chat messages are visible | |
| Only the configured add-ons are active (F10 lists them in `left4dead2\console.log`) | |
| Keyboard monitor: picture sharp, no black bars during gameplay | |
| Esc on the keyboard: the keyboard monitor shows the whole window with the menu; clicking items works | |

## 6. Third player (same network, their own Steam account with L4D2)
| Step | Expected | Result |
|---|---|---|
| Open the console (`~`) about 15 s after both players are in | The last lines are a blank line and `connect <your LAN address>` | |
| Other player: subscribe to the same add-ons first | | |
| Other player: Launch Options `+connect <address>` (or the console), start the game after both PC players are in | They load into the same map and take over a bot | |
| Play to the next chapter | They come along | |
| Splitscreen still fine for both local players | | |

If they can't connect, note the message and whether both machines are on the same network.

## 6b. Sound
| Check | Result |
|---|---|
| Game sound plays on the default output AND on every `AudioOnBoth` device at the same time | |
| The copy isn't noticeably behind (it can run up to ~70 ms behind) | |
| Windows sounds and music players are NOT copied (only the game) | |

## 7. Auto-continue
| Step | Expected | Result |
|---|---|---|
| Win a finale (Crash Course is the shortest: 2 maps) | Console: "Crash Course complete. Next campaign: Death Toll ... in 12 seconds" | |
| 12 s later | Both players (and any LAN player) are on the next campaign's first map; nobody had to rejoin | |

## 8. Quit
| Check | Result |
|---|---|
| Quit from the menu: the launcher closes, desktops look normal (same main display as before) | |
| Start L4D2 normally from Steam: subtitles, chat and add-ons are as they were before | |
