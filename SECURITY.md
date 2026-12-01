# Security

## What this program touches

The launcher runs on your PC while you play. To keep the risk understandable, this is everything it does outside its own folder:

- **Game files.** It rewrites a few bytes (same length) inside L4D2's `pak01_*.vpk` archives and a few loose files in `left4dead2\`, and restores the originals when the game exits. See [docs/session-changes.md](docs/session-changes.md).
- **Steam.** It copies a Steam Input layout to `<Steam>\steamapps\common\Steam Controller Configs\<account id>\config\550\` (only if you don't already have a personal one there) and adds an entry for app 550 to `configset_controller_switch_pro.vdf` so Steam uses it for L4D2. The account id is read from your Steam files and stays on your PC. It never restarts Steam; Steam picks the layout up on the next controller reconnect.
- **Display settings.** It adds a virtual monitor through the SudoVDA driver (if installed) and restores your monitor layout afterwards.
- **Network.** While a session runs the game listens on your LAN address (so a Steam Deck can join) and on a **remote-console port** (27950-27999, first free). That console is protected by a **random password generated for every session**; it is only used by the launcher on `127.0.0.1`. The password is masked in `launcher.log`.

It makes no internet connections of its own and sends no data anywhere.

## Reporting a vulnerability

Please use GitHub's private vulnerability reporting ("Security" tab → "Report a vulnerability") instead of a public issue. Include what you found, how to reproduce it and which version or commit you tested.

## Please don't post private data in issues

`launcher.log` and `splitscreen.ini` can contain your LAN address, Steam account id and monitor names. Read them before attaching them, and remove what you don't want public. The remote-console password is masked, but check anyway.
