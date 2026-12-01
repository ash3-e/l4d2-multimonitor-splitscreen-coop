# Session-only changes (and how they're undone)

Everything below is applied when a session starts and reverted when the game exits. If the launcher is killed, it repairs the game files on its next start. Steam's *Verify integrity of game files* also fixes them.

| Change | Where | Undone by |
|---|---|---|
| Each splitscreen view becomes `16 by 9` (the game says `8 by 9`) | Same-length byte edit of `splitscreen_config.txt` inside `left4dead2\pak01_000.vpk` | Original bytes written back (copy kept in `backup\`) |
| Caption (subtitle) panel moved off-screen | Same-length edit of `scripts/hudlayout.res` in the VPKs | Original bytes written back |
| Chat panel layout | Same-length edit of `resource/ui/basechat.res` | Original bytes written back |
| HUD button glyphs relabelled for the Switch Pro (`SwitchButtonGlyphs`) | `materials/vgui/fonts/buttons_32.vtf` (256x256 BGRA8888, 9 mips), same file size | Original bytes written back |
| Only `SessionAddons` load | `left4dead2\addonlist.txt` switched off, kept add-ons hard-linked into `left4dead2\addons\` as `l4d2dual_<id>.vpk` | Links deleted, your add-on list put back |
| Session cfg, controller binds, keyboard binds | `left4dead2\cfg\l4d2dual_*.cfg`, generated from `cfg\` | Harmless left in place for normal play: the `l4d2dual_*.cfg` files, the F8/F9 binds, `joystick 1`, `m_rawinput 1` and the controller binds |
| Game scripts | `left4dead2\scripts\vscripts\l4d2dual_launcher.nut`, `l4d2dual_chatinfo<N>.nut`, `l4d2dual_survivors.nut` | Deleted after the session |
| `sc_enable 0; sc_enable2 0` | Saved in the Steam Cloud `config.cfg` by the game | Your normal values are written back after exit |
| `cfg\video.txt`, per-exe DPI flag | | Restored |
| Virtual display | SudoVDA | Removed by the driver when the launcher ends |
| Monitor layout | Windows display configuration | Re-applied as recorded |
| Steam Input layout assignment for L4D2 | `Steam Controller Configs`, `configset_controller_switch_pro.vdf` | Stays (it's your Switch Pro layout for L4D2); `SteamInputLayout=game` removes it |

Your normal L4D2 settings (the Steam Cloud `config.cfg`) are **not** changed for subtitles, chat or add-ons.

## Why VPK byte edits?

Loose files in `left4dead2\` and `update\` do **not** override VPK content for `splitscreen_config.txt`, so the only reliable way is to patch the archive itself, with a same-length replacement so no offsets change.

## Add-ons

With a direct-to-map launch L4D2 mounts Workshop add-ons only after its own Workshop sync (about a minute in), and `addonlist.txt` alone is unreliable. So the launcher hard-links each kept VPK into `left4dead2\addons\` (same file, no extra space) where the game mounts it at startup, and sets every Workshop entry to `"0"` in `addonlist.txt`.

- The default list is the Left 4 Dead viewmodel animation packs (14), "MP5 on 'L4D 1+2' Remixed Animations" and Left 4 Meow. Left 4 Meow loads only once your account is subscribed to it; `launcher.log` lists what actually loaded.
- Tested: the engine lists exactly the configured add-ons, with no Workshop add-on coming back even minutes into the session.
- Change the list with `SessionAddons`. **F10** in game writes the loaded add-ons to `left4dead2\console.log` (`show_addon_metadata`).

## Subtitles and chat

`HideSubtitles=yes` moves the caption panel off-screen. Chat stays visible (`HideChat=no`) so the Left 4 Meow menus can be read. At the start of every level, including after a campaign change, the chat lists the Left 4 Meow commands from `cfg\l4d2dual_chatinfo.txt` (editable, with colours; `ChatInfo=no` turns it off). The chat box shows about 6 lines, so the list comes in pages of 6, 9 seconds apart; press the chat key to scroll back.

## Game scripts

The game's console splits commands on `;`, so anything multi-statement is a VScript file run with `script_execute`:

- `l4d2dual_launcher.nut` registers a `finale_win` listener (`__CollectEventCallbacks`) that prints `[l4d2dual] FINALE_WIN <map>`, which the launcher reads from the console log to start auto-continue.
- `l4d2dual_chatinfo<N>.nut` prints page N of the chat list with `ClientPrint(null, 3, ...)` and colour characters.
- `l4d2dual_survivors.nut` computes the takeover moves for [survivor picks](survivor-picks.md#how-picks-are-applied-in-game).
