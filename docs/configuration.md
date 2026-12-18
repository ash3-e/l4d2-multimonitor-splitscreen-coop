# Configuration reference

Every setting lives in `splitscreen.ini` in the launcher's folder. `build.ps1` creates it from [`splitscreen.example.ini`](../splitscreen.example.ini) the first time. It is **yours**: git ignores it, so pulling updates never overwrites it. The launcher rereads it on every start, and writes a few keys back as you use it (the `Overscan*` margins, `CrtCrosshair*`, `LastCampaign`, `Difficulty`, `StartMap`, `Survivor*`).

A blank value means "auto-detect" or "off", as each entry says. This page is generated from the comments in the example file; if the two ever disagree, the example file is authoritative.

| Key | Default |
|---|---|
| [`RenderMode`](#rendermode) | `virtual` |
| [`SplitMode`](#splitmode) | `2` |
| [`PlayerView`](#playerview) | `full` |
| [`PlayerFov`](#playerfov) | `100` |
| [`ViewmodelFovSurvivor`](#viewmodelfovsurvivor) | `50` |
| [`ViewmodelFovInfected`](#viewmodelfovinfected) | `50` |
| [`KeyboardSide`](#keyboardside) | `second` |
| [`MenuView`](#menuview) | `whole` |
| [`KeyboardMonitor`](#keyboardmonitor) | *(blank)* |
| [`ControllerMonitor`](#controllermonitor) | *(blank)* |
| [`ControllerScreenFit`](#controllerscreenfit) | `stretch` |
| [`OverscanLeft`](#overscanleft) | `0` |
| [`OverscanRight`](#overscanright) | `0` |
| [`OverscanTop`](#overscantop) | `0` |
| [`OverscanBottom`](#overscanbottom) | `0` |
| [`CrtCrosshairThickness`](#crtcrosshairthickness) | `3` |
| [`CrtCrosshairOpacity`](#crtcrosshairopacity) | *(blank)* |
| [`SessionAddons`](#sessionaddons) | `394563548,395091611,398550131,398574648,400952970,400953779,400955573,400967056,400967562,403687394,406270780,563723247,563729342,745353066,2319317021,3829022697,3847588927,3847688777,3847732454,2257961887,3135451698,3135458590,3135460406,2274787444,2621559814,128424524,128425775,128426961,180925247,1575673903,122444796,122447941,122449170,122450201,122451125,122452134,122453134,123678867,123685403,123737442,123744116,123746596,123755624` |
| [`HideSubtitles`](#hidesubtitles) | `yes` |
| [`HideChat`](#hidechat) | `no` |
| [`ChatInfo`](#chatinfo) | `yes` |
| [`CatsPerCampaign`](#catspercampaign) | `no` |
| [`HidePlayer2OnKeyboardScreen`](#hideplayer2onkeyboardscreen) | `yes` |
| [`SingleMonitorFallback`](#singlemonitorfallback) | `ask` |
| [`CampaignPicker`](#campaignpicker) | `yes` |
| [`LastCampaign`](#lastcampaign) | *(blank)* |
| [`SurvivorPick`](#survivorpick) | `yes` |
| [`SurvivorKeyboard`](#survivorkeyboard) | *(blank)* |
| [`SurvivorController`](#survivorcontroller) | *(blank)* |
| [`NativeSteamController`](#nativesteamcontroller) | `off` |
| [`SteamInputLayout`](#steaminputlayout) | `launcher` |
| [`SwitchButtonGlyphs`](#switchbuttonglyphs) | `yes` |
| [`LanServer`](#lanserver) | `yes` |
| [`LanAddress`](#lanaddress) | *(blank)* |
| [`AudioOnBoth`](#audioonboth) | *(blank)* |
| [`AutoStartMap`](#autostartmap) | `yes` |
| [`AutoAddPlayer2`](#autoaddplayer2) | `yes` |
| [`AutoNextCampaign`](#autonextcampaign) | `yes` |
| [`StartMap`](#startmap) | `c1m1_hotel` |
| [`Difficulty`](#difficulty) | `Normal` |
| [`Player2Name`](#player2name) | `Player2` |
| [`ExtraLaunchOptions`](#extralaunchoptions) | `-novid -condebug` |
| [`SteamPath`](#steampath) | *(blank)* |
| [`GamePath`](#gamepath) | *(blank)* |

---

### `RenderMode`

Default: `virtual`

```text
virtual = render on an invisible SudoVDA (Apollo) display (3840x1080 with
          PlayerView=full), then show each player's view on their own screen
          (the keyboard player pixel-for-pixel on the desktop monitor). Recommended.
compact = no virtual display: render on the desktop monitor itself, hide
          player 2's half there with a black panel.
```

### `SplitMode`

Default: `2`

```text
L4D2 ss_splitmode. 2 = side-by-side. This is the only split that gives a
correctly sized HUD (tested: top/bottom (1) on a tall window gives
letterboxed strips with a double-size HUD).
```

### `PlayerView`

Default: `full`

```text
full   = each player gets a full 16:9 view (1920x1080 each, on a 3840x1080
         virtual display). The game's splitscreen_config.txt says "8 by 9" for
         side-by-side; the launcher patches those bytes inside
         left4dead2\pak01_000.vpk for the session and writes the original bytes
         back when the game exits (the method from the Steam guide "Local
         multiplayer/coop with splitscreen on two monitors"). Recommended.
native = the game's own 8:9 view per player (960x1080), no game files touched.
```

### `PlayerFov`

Default: `100`

```text
Field of view used for full 16:9 views (both players). 90 = the game's normal single-screen FOV.
```

### `ViewmodelFovSurvivor`

Default: `50`

```text
Weapon (viewmodel) FOV for full views; the game's 8:9 setting uses 58 for survivors.
```

### `ViewmodelFovInfected`

Default: `50`

```text
(see the neighbouring settings)
```

### `KeyboardSide`

Default: `second`

```text
Which splitscreen player the keyboard+mouse drives. L4D2 always gives the
first controller to splitscreen player 1 (left half).
second = keyboard drives player 2 (right half, shown on the keyboard monitor),
         the controller drives player 1 (left half, shown on the CRT output).
         The layout the Steam guides recommend. Sets "sv_cheats 1;
         in_forceuser 1" (in_forceuser is a cheat cvar, so no achievements in
         splitscreen sessions) and puts the controller binds on player 1.
         Tested: keyboard/mouse drive only the right half; the
         controller gets player 1 (its idle prompt shows "ZR").
first  = keyboard drives player 1. Tested by hand: the controller then ALSO
         drives player 1 (the keyboard monitor's view), not the CRT player.
```

### `MenuView`

Default: `whole`

```text
What the keyboard monitor shows while a menu or the console is open (mouse
pointer visible). L4D2 draws menus across the whole game window, mostly in the
left half (the CRT player's half), so:
whole = show the whole game window (both halves, scaled to fit) until the
        menu closes (default)
half  = always show only the keyboard player's half
```

### `KeyboardMonitor`

Default: *blank*

```text
Force monitors, e.g. \\.\DISPLAY2 (blank = keyboard gets the 1920x1080 one,
controller gets the other).
```

### `ControllerMonitor`

Default: *blank*

```text
(see the neighbouring settings)
```

### `ControllerScreenFit`

Default: `stretch`

```text
How the controller player's 16:9 view is fitted on the CRT output:
stretch   = fill the whole output (with the CRT output at 16:9, e.g. 1176x664 or
            1280x720, nothing is squeezed).
letterbox = keep its exact shape (black bars if the output isn't 16:9).
```

### `OverscanLeft`

Default: `0`

```text
The second screen is often a TV or CRT that crops the edges of the picture (overscan). One way to
keep the desktop and taskbar visible is a slightly smaller desktop inside the TV's signal; see
docs/display-and-crt.md and tools\Set-CrtMode.ps1.

Extra margin (percent of each edge) kept black around the controller player's view,
on top of any border from the display mode. If the HUD is cut off at the bottom or right, try something like left 1, right 2, top 1, bottom 4.
Tune live while playing, saved here automatically:
  Ctrl+Alt+Up / Down / Left / Right   move the CRT picture 1%
                                      (at an edge, that edge moves in instead)
  Ctrl+Alt+PageDown / PageUp          shrink / grow the picture 1% on all sides
  Ctrl+Alt+Home                       no margins
(At 1024x768 these were 3/3/3/6.)
```

### `OverscanRight`

Default: `0`

```text
(see the neighbouring settings)
```

### `OverscanTop`

Default: `0`

```text
(see the neighbouring settings)
```

### `OverscanBottom`

Default: `0`

```text
(see the neighbouring settings)
```

### `CrtCrosshairThickness`

Default: `3`

```text
Thicker crosshair for the controller player (CRT output only). L4D2's crosshair
settings are shared by both players, and on the CRT the game's 2-pixel lines shrink
to about 1 pixel. The launcher finds the game's own crosshair in the CRT player's
view and draws it again over the CRT picture with lines this many CRT pixels thick,
in your crosshair colour (cl_crosshair_red/green/blue). It hides whenever the game
shows no crosshair (e.g. the pause menu). 0 = off (the game's crosshair only).
Ctrl+Alt+Plus / Ctrl+Alt+Minus change it while playing (saved here).
```

### `CrtCrosshairOpacity`

Default: *blank*

```text
Opacity 0-255. Blank = your game setting (cl_crosshair_alpha, your own crosshair alpha).
```

### `SessionAddons`

Default: `394563548,395091611,398550131,398574648,400952970,400953779,400955573,400967056,400967562,403687394,406270780,563723247,563729342,745353066,2319317021,3829022697,3847588927,3847688777,3847732454,2257961887,3135451698,3135458590,3135460406,2274787444,2621559814,128424524,128425775,128426961,180925247,1575673903,122444796,122447941,122449170,122450201,122451125,122452134,122453134,123678867,123685403,123737442,123744116,123746596,123755624`

```text
Add-ons loaded during splitscreen sessions (Workshop IDs). For the session,
every Workshop add-on is switched off in left4dead2\addonlist.txt and each one
listed here is hard-linked into left4dead2\addons\ as l4d2dual_<id>.vpk (same
file, no extra space) so the game loads it at startup. Afterwards the links
are deleted and your normal add-on list is put back. Tested: exactly these
load, and no Workshop add-on comes back later in the session.
In-game, F10 writes the loaded add-ons to left4dead2\console.log.
Blank = leave add-ons as they are (note: when the game starts straight into a
map, Workshop add-ons only appear once the game's own Workshop sync runs).
Default: the L4D1 viewmodel animation packs - SMG, Rifle, Autoshotgun (x2),
Silenced SMG, Pump shotgun (x2), Pistol, Chrome shotgun, First Aid Kit,
Autoshotgun (Spas), Desert SCAR, AK-47, Deagle - plus "MP5 on 'L4D 1+2'
Remixed Animations", Left 4 Meow (3829022697: a cat companion; non-host players type !cat in chat),
and the Skramz Castle Slaughterpark music mods (3847588927 concert finale,
3847688777 jukebox, 3847732454 finale escape), plus the custom campaigns
from the "maps for meowmeows" collection (Time to Die, Cold Front, Buried Deep,
Suicide Blitz 2, Day Break, Dark Carnival Remix, Back To School, Dead before
Dawn DC). Pick those campaigns from the game's own menu or the console, since
the launcher's campaign picker lists only the official campaigns.
```

### `HideSubtitles`

Default: `yes`

```text
yes = no subtitles / no chat window during sessions. Done by moving those HUD
panels off-screen in the game's HUD layout files for the session (restored on
exit), NOT with closecaption / cl_chatfilters: L4D2 saves those to its Steam
Cloud config, so they would stay changed for normal play.
```

### `HideChat`

Default: `no`

```text
(see the neighbouring settings)
```

### `ChatInfo`

Default: `yes`

```text
Chat stays visible so the Left 4 Meow menus and the command list below can be read.
Printed in chat at the start of every level (also after a campaign change): cfg\l4d2dual_chatinfo.txt
(now the Left 4 Meow commands). no = off.
```

### `CatsPerCampaign`

Default: `no`

```text
yes = Left 4 Meow: both local players get a cat with a random look at the start of every campaign,
kept until the campaign ends (the launcher says !cat / !catlook N as each player).
Off by default: in testing, the keyboard player was dropped from the game right after the launcher typed !catlook as them.
```

### `HidePlayer2OnKeyboardScreen`

Default: `yes`

```text
Compact mode only: black out player 2's half on the keyboard monitor.
```

### `SingleMonitorFallback`

Default: `ask`

```text
If only one monitor is connected: ask = offer side-by-side on that monitor, never = refuse.
```

### `CampaignPicker`

Default: `yes`

```text
yes = "L4D2 Co-Op Mod.exe" opens the campaign picker (every L4D1 and L4D2
campaign, in order); clicking one starts it. no = start StartMap directly.
Skipped when started with --campaign l4d2-dark-carnival or --map c2m1_highway.
```

### `LastCampaign`

Default: *blank*

```text
Picker remembers these (written automatically).
```

### `SurvivorPick`

Default: `yes`

```text
Survivor step, after the route (map) and threat level (difficulty): each player picks one of the
campaign's four survivors and confirms it; the game starts once both have confirmed. Two players can't
have the same survivor: one the other player has confirmed shows as TAKEN. Changing a confirmed pick
cancels the confirmation. Player 1 (keyboard) uses the mouse or the arrow keys / A D + Enter; player 2
uses the Switch Pro (d-pad or left stick, A or B confirms), and the mouse also works on their card,
which is shown full screen on the CRTs too.
In game, each player is moved onto their survivor about 12 s after both are on a map, on every map
(the game's own sb_takecontrol, sent as that player). After an auto-continue between Left 4 Dead and
Left 4 Dead 2 campaigns the same place is kept: Nick = Bill, Rochelle = Zoey, Coach = Louis, Ellis = Francis.
yes  = show the step (default)
last = no step: use the last confirmed survivors again
no   = no step and no survivor changes: the game hands out the survivors itself
```

### `SurvivorKeyboard`

Default: *blank*

```text
The last confirmed survivors (written automatically; any of the 8 names). Also used when the picker is
skipped (--campaign / --map / CampaignPicker=no). Blank = none yet: the step starts at keyboard
Coach/Louis and controller Nick/Bill, and without the step the game hands out the survivors.
```

### `SurvivorController`

Default: *blank*

```text
(see the neighbouring settings)
```

### `NativeSteamController`

Default: `off`

```text
L4D2's built-in Steam Controller support during sessions (sc_enable /
sc_enable2). off (default) = the game reads the Switch Pro only as Steam
Input's emulated Xbox pad. With it on, the keyboard/mouse jumped to the
controller's player as soon as the controller was used (found by hand). Your
normal value is put back in the Steam Cloud config.cfg after the game exits.
```

### `SteamInputLayout`

Default: `launcher`

```text
Switch Pro layout in Steam Input for L4D2. game = L4D2's own layout (its gyro feels right; the keyboard
jumps it causes are put back by the launcher within about a quarter second). launcher = the Xbox-pad
layout in steam-input\ (no keyboard jumps, but its gyro felt unresponsive). Steam switches layouts when the
controller reconnects or Steam restarts.
```

### `SwitchButtonGlyphs`

Default: `yes`

```text
yes = the controller button hints on the HUD show the Switch Pro's labels: Steam Input hands the
game the Switch Pro's buttons by position (bottom = Xbox A, right = B, left = X, top = Y), so the
Xbox glyphs are redrawn as B (bottom), A (right), Y (left), X (top), ZL/ZR, L/R, - and +.
Session-only edit of materials/vgui/fonts/buttons_32.vtf, restored after the game exits.
```

### `LanServer`

Default: `yes`

```text
yes = a third player on this network (e.g. a Steam Deck on the same Wi-Fi) can join
the session: in their game's console, "connect <this PC's address>". The picker shows
the exact line. The game is bound to the LAN adapter (left alone it picked a VMware
adapter's address), and direct joins are allowed for the session
(sv_allow_lobby_connect_only 0; not saved by the game). no = local players only.
```

### `LanAddress`

Default: *blank*

```text
Blank = auto-detect (the Wi-Fi/Ethernet address with a router, e.g. 192.168.1.50).
```

### `AudioOnBoth`

Default: *blank*

```text
Game sound on both screens' speakers. L4D2 mixes BOTH splitscreen players into one sound stream
(its only setting for this, snd_mergemethod, picks how the two players' hearing is combined), so a
separate sound per player isn't possible from one game. Instead the game plays on Windows' default
output and the launcher plays a live copy of only the game's sound (Windows' per-app capture) on each
device listed here that isn't the default. Blank = off.
```

### `AutoStartMap`

Default: `yes`

```text
yes = launch straight into StartMap (key binds don't work on the main menu).
no = stop at the main menu.
```

### `AutoAddPlayer2`

Default: `yes`

```text
yes = player 2 joins by itself: whenever a map has loaded with one player, the
launcher brings the game to the front and presses F9 for you (also after F8 or
starting another campaign). L4D2 can't load a map with two local players
directly (ss_map loads one - tested). no = press F9 yourself.
```

### `AutoNextCampaign`

Default: `yes`

```text
yes = when a campaign's finale is won, both players continue straight into the next campaign
(picker order: L4D1 campaigns, then L4D2; after Cold Stream it starts again at No Mercy), about
12 seconds after the rescue, without anyone having to rejoin. no = the game's normal ending.
```

### `StartMap`

Default: `c1m1_hotel`

```text
Used when the picker is off (the picker sets both for its session).
In-game, F8 restarts the campaign on this map; F9 adds player 2.
Difficulty: Easy, Normal, Hard (Advanced) or Impossible (Expert).
```

### `Difficulty`

Default: `Normal`

```text
(see the neighbouring settings)
```

### `Player2Name`

Default: `Player2`

```text
(see the neighbouring settings)
```

### `ExtraLaunchOptions`

Default: `-novid -condebug`

```text
Extra L4D2 launch options for this mode only.
-condebug writes the in-game console to left4dead2\console.log (troubleshooting).
```

### `SteamPath`

Default: *blank*

```text
Blank = auto-detect.
```

### `GamePath`

Default: *blank*

```text
(see the neighbouring settings)
```
