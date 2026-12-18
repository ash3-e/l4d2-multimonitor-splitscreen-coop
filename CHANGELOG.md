# Changelog

All notable changes to this project. Dates are when the change was made and verified on the author's setup.

## Unreleased

### Added
- **Survivor select** for both players after campaign and difficulty, with confirmation and valid-pair rules (no duplicates; the right four survivors for the campaign). Picks are applied in game on every map and survive auto-continue across Left 4 Dead / Left 4 Dead 2. Controller input in the picker (`src/PadInput.cs`). Setting: `SurvivorPick`.
- `build.ps1` is portable: it builds next to itself, creates `splitscreen.ini` from `splitscreen.example.ini`, finds the game's icon in any Steam library, and writes a `<exe>.home` file beside the Desktop copy.
- Public repository documentation: README, `docs/`, CONTRIBUTING, SECURITY, issue and PR templates, CI.
- `SessionAddons` default now also loads the Skramz Castle Slaughterpark music mods and seven custom campaigns (Cold Front, Buried Deep, Suicide Blitz 2, Day Break, Dark Carnival Remix, Back To School, Dead before Dawn DC). Matching Workshop collection: "L4D2 Splitscreen Co-Op - Full Mod Set".

### Changed
- The launcher's home folder is resolved at run time (`L4D2_SPLITSCREEN_HOME`, the exe's own folder, or the `<exe>.home` file) instead of a hard-coded path.

## 2026-11-29
- Per-player cats (`CatsPerCampaign`) found to drop the keyboard player from splitscreen; **off by default**.
- Hybrid Steam Input layout final: Xbox-positional buttons and sticks plus L4D2's official gyro group. Top face button recenters the gyro; L3 flashlight; R3 primary/secondary toggle.
- Audio: live per-process copy of the game's sound to other output devices (`AudioOnBoth`).
- Keyboard binds restored after the game's `unbindall` (`cfg/l4d2dual_keys.cfg`).

## 2026-11-28
- **Fixed the keyboard jumping to the controller player**: the cause was Steam applying L4D2's own action-based layout. The launcher now assigns its own layout to L4D2 and adds a remote-console safety net.
- Remote console (`-netconport`/`-netconpassword`, random password per session) for the connect line, auto-continue and the safety net.
- Auto-continue to the next campaign after a finale.
- LAN server mode and the `connect` line; session mod collection for a Steam Deck player.
- Positional Xbox → Switch Pro button mapping, with the HUD glyph sheet redrawn (`SwitchButtonGlyphs`).
- FOV 100 on both screens; gyro and right-stick sensitivity changes.
- TV-safe 1176x664 desktop mode, overscan margins with live hotkeys, thicker CRT crosshair overlay, and a repair for Windows re-applying an old monitor layout.
- Campaign picker redesigned in the CEDA evacuation-notice style.

## Earlier
- First working version: invisible 3840x1080 virtual display, full 16:9 splitscreen views mirrored to two screens, session-only game edits restored on exit.
