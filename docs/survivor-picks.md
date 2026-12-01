# Survivor picks

After the campaign (and chapter) and the threat level, the picker shows a **survivor step**. Each player has their own card with the campaign's four survivors, using the game's own character-select portraits:

- **Left 4 Dead 2 campaigns** (Dead Center to Cold Stream): Nick, Rochelle, Coach, Ellis.
- **Left 4 Dead campaigns** (No Mercy to The Last Stand): Bill, Zoey, Louis, Francis.

| | Player 1 | Player 2 |
|---|---|---|
| Who | keyboard + mouse | Switch Pro on the second screen |
| Choose | click a survivor, or ← → / A D | d-pad or left stick ◀ ▶ |
| Confirm | Confirm button, or Enter | A or B |
| Cancel a confirmation | Backspace, or pick another survivor | X or Y, or pick another survivor |

## The rules

- The game starts only when **both players have confirmed**.
- Picking another survivor after confirming cancels the confirmation.
- Two players can't have the same survivor. Once one player confirms a survivor, it shows as **TAKEN** on the other card and can't be picked or confirmed there.
- While neither has confirmed, both may point at the same survivor (marked as the other player's pick); whoever confirms first gets it.
- **◀ ROUTES** (or Esc) goes back to the campaign list.

The last confirmed picks are the defaults next time (`SurvivorKeyboard`, `SurvivorController`). `SurvivorPick=last` skips the step and reuses them; `SurvivorPick=no` turns picks off completely. `--campaign` / `--map` on the command line skip the picker and use the last confirmed picks.

While the step is open, player 2's card is also shown full screen on the second screen, so the controller player can pick while looking at their own screen. It doesn't take focus from the picker. The mouse works on it too.

## How the launcher reads the controller before the game runs

Outside the game the Switch Pro isn't an XInput pad. Steam Input owns it and applies Steam's *Desktop Configuration*, which types keys for it: arrows for the d-pad and left stick, and Enter for a face button. The picker therefore listens three ways, and treats all of them as player 2:

1. **The Pro Controller itself.** Windows Raw Input delivers a copy of its HID reports even while Steam has it open. Both report formats are read: `0x30`, which Steam switches the pad to, and `0x3F`, the pad's own mode.
2. **Steam's typed keys.** Windows marks keys typed by software as coming from no device, so the picker can tell them from the real keyboard; arrows and Enter from the pad never move player 1.
3. **XInput**, if an Xbox-style pad is ever there.

The same press arriving by two routes counts once. Until the controller is heard, player 2's card says so, and the mouse works on that card as a fallback. (Code: `src/PadInput.cs`.)

## How picks are applied in game

About 12 seconds after both players are on a map the launcher makes each of them their survivor. This happens on **every** map: the first one, every chapter, F8 restarts and auto-continue.

- **The script.** The launcher runs `l4d2dual_survivors.nut` as the host. It works out who holds which survivor and prints the moves needed, e.g. `pad:Bill kb:Francis pad:Zoey`.
- **The moves.** Each is the game's own `sb_takecontrol <survivor>` ("take control of a bot"), sent as that player: the keyboard player's plainly, the controller player's as `cmd1`. (With `KeyboardSide=first` it would go as `cmd2`; that path is untested.)
- **What the game does.** It swaps the human and the bot itself, inventory included, and gives the new bot the right name.
- **Swaps.** When the two players want each other's survivors, the controller player steps onto a spare bot first.
- **Idle players** are matched through the bot that remembers them.
- **After a chapter change** the game usually keeps the survivors already; the log says "(already)".
- **After an auto-continue** `changelevel`, the second splitscreen player can get the first free bot instead, so the picks are re-applied there too.
- **Switching sets.** A pick is a position, so between Left 4 Dead and Left 4 Dead 2 campaigns: Nick ↔ Bill, Rochelle ↔ Zoey, Coach ↔ Louis, Ellis ↔ Francis.
- **LAN players.** If another player (e.g. on a Steam Deck) already plays a picked survivor, that pick is skipped and the log says who has it.
- **The log.** `launcher.log` shows each map, e.g. `Survivors on c8m1_apartment: keyboard player Francis, controller player Zoey (3 takeovers)`.

`sb_takecontrol` is a cheat command; sessions already run with `sv_cheats 1`. The `connect` line for LAN players still comes last: it waits until the picks are done.
