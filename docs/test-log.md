# Test log

What has been verified on the author's setup (Windows 11, NVIDIA GPU, a 1080p monitor as the keyboard screen, an HDMI → AV box feeding CRTs as the second screen, Switch Pro Controller), and what hasn't. ✅ = observed working. For a checklist to run on your own setup, see [TESTING.md](../TESTING.md).

## Verified

**Launcher and display**
- Campaign picker renders with all game art (logo, tarp, map, biohazard label, posters, title art) and lists all 14 campaigns. ✅
- Hands-off launch from the exe: the map loads, player 2 is added automatically on the first try (about 50 s from double-click to two players), and again after F8. ✅
- Full 16:9 views: keyboard monitor 1920x1080 1:1, second screen filled, normal-size HUD, 2 players. ✅
- Pause menu is shown on the keyboard monitor as the whole window while open. ✅
- Display layout repair (`--layout-test`, no game): Windows applied an old layout; the launcher put back the recorded one and saved it; on the next run Windows applied the right layout itself; unchanged after the hidden display was removed. ✅
- 1176x664 inside a 1280x720 59.94 Hz signal is the only smaller desktop size the NVIDIA driver accepted (others refused). ✅
- CRT crosshair overlay finds the game's crosshair in all test captures at the right size; on scenery without a crosshair it fired once in about 8,000 tries; it hides in the pause menu; Ctrl+Alt+Plus/Minus change it live. ✅
- CRT margin hotkeys move the picture live and save to the ini. ✅
- On exit all edited archive files are byte-identical to the originals; `addonlist.txt` and the virtual display are restored. ✅

**Input**
- The keyboard jumping to the controller player was traced live: the game set `in_forceuser` from 1 to 0 on controller presses (Steam Input action code in `client.dll`). Not caused by Esc, going idle or a plain Xbox pad. The safety net put it back every time. ✅
- An emulated Xbox pad on the controller player: mouse and keys stayed on the keyboard player after the pad was used. ✅
- Keyboard and mouse drive only the keyboard player's half; the controller is assigned to the other. ✅ (With the keyboard on player 1 the controller also drove the keyboard player ✗, which is why the keyboard is player 2.)
- The hybrid Steam Input layout: gyro feels right with the official gyro group; buttons stay Xbox-positional with L3 flashlight and R3 weapon toggle. ✅ (confirmed by hand)
- Keyboard binds are restored after the game's `unbindall` (movement verified). ✅

**Session features**
- Add-ons: the engine lists exactly the configured add-ons, no Workshop add-on comes back minutes in; links removed and the add-on list restored on exit. ✅
- Chat: a sent message and the chat box behave as configured; the Left 4 Meow list prints in pages. ✅
- Switch Pro glyph sheet: B/A/Y/X, ZL/ZR, L/R, −/+ drawn in place, same file size, restored on exit. ✅
- Remote console works with a password and refuses clients without it; the `connect` line prints on its own line last. ✅
- Auto-continue: a finale win (simulated) moved both players to the next campaign after 12 s with 2 players still in. ✅
- LAN: the game is bound to the LAN address, `sv_allow_lobby_connect_only` is 0, the firewall allows L4D2. ✅
- Audio copy: 135 s of game sound copied to a second device (48 kHz stereo). ✅
- Survivor step: both campaign sets show the right four survivors; a confirmed survivor shows as TAKEN on the other card; both confirmed starts the launch with both names; picks are saved. ✅
- Keys typed by software (as Steam's desktop layout does for the pad) reach the picker with no device handle and can be told from the real keyboard. ✅
- `sb_takecontrol` sent as each splitscreen player switches survivors (also while idle) and nobody dropped out of splitscreen. ✅
- End to end with picks keyboard Ellis, controller Rochelle: applied on the first map; a simulated finale win auto-continued into the other game's campaign with the matching survivors; a forced swap was fixed in 3 takeovers via a spare bot; a real chapter transition kept both survivors. ✅

## Not verified

- A real **Steam Deck / second PC** joining over the LAN.
- The Switch Pro **driving the picker** in a hand test (the controller was off during that test), and Steam's arrow/Enter keys end to end.
- `KeyboardSide=first` with the survivor takeover (would send the controller's command as `cmd2`).
- The black band along the bottom of some CRTs: not present in any capture; most likely the HDMI → AV box.
- Per-player audio (not possible from one game; see [audio](audio.md)).
- A real finale rescue triggering auto-continue (only a simulated `finale_win` line was used).

## Known limitations

- Sessions use `sv_cheats 1`; no achievements.
- `CatsPerCampaign=yes` (random cat per player per campaign) dropped the keyboard player from splitscreen in testing, so it is off by default.
- After F8 (campaign restart) a LAN player may need to connect again.
- Server-list queries aren't answered by the game's listen server; LAN players must use `connect`.
