# Third player over the LAN (Steam Deck or another PC)

The session also runs as a LAN server, so a Steam Deck (or another PC) on the same network can join as the third survivor. The picker's footer shows the line to use, e.g. `connect 192.168.1.50`; the same line is the **last thing printed in the game's console**, after a blank line, about 12 seconds after both local players are on a map. It prints again on every new map.

> [!NOTE]
> Joining from a second machine has not been tested end to end against a real Steam Deck (no second device was available). The server side (binding, lobby setting, firewall) was verified from the PC. Reports are welcome.

## What the Deck needs

- **Its own Steam account that owns L4D2.** The PC's account is already in the game, and Steam lets one account (or one Family Sharing copy) play only one game at a time.
- **The same add-ons.** Subscribe to the same Workshop items as the session's `SessionAddons` list (the Deck only needs the ones that change gameplay, such as Left 4 Meow). A Steam Workshop *collection* of the list makes this a one-click "Subscribe to all".

## Joining

1. On the PC, start the co-op session as usual. Wait until both local players are in.
2. On the Deck, choose one way to connect:
   - **Launch option (no typing in game):** Library → Left 4 Dead 2 → ⚙ → Properties → *Launch Options*: `+connect <the address from the picker>`. Start the game and it joins straight away. Remove the option afterwards; when the PC isn't hosting, the game simply stays at its main menu.
   - **Console:** in L4D2, Options → Keyboard/Mouse → *Allow Developer Console* → Enabled (once). Open the console with `~` (Steam + X brings up the on-screen keyboard) and type the `connect` line.
3. The Deck player takes over one of the bots and stays connected through chapter changes. After F8 (campaign restart) they may need to connect again.

## How it works

- For the session the launcher binds the game to your LAN adapter with `-ip`. Left alone, the game can pick a virtual adapter's address (VMware, VirtualBox, Hyper-V), which other devices can't reach.
- It sets `sv_allow_lobby_connect_only 0`, because by default the game turns away anyone who doesn't come through a matchmaking lobby. That setting isn't saved, so normal games stay lobby-only.
- Windows Firewall normally already allows L4D2 on your network.
- L4D2's listen server doesn't answer server-list queries, so the session won't show up in a LAN server list; use `connect`.
- `LanServer=no` turns all of this off. The address can change if your router hands out a new one: the picker always shows the current one, or set `LanAddress` and reserve the address in your router.
- The remote-console password is separate and never needed by other players.
