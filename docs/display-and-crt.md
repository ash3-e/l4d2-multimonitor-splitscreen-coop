# Displays, TVs and CRTs

## The second screen

The controller player's view is stretched to fill the second screen's output inside an adjustable margin (`ControllerScreenFit=stretch|letterbox`, `Overscan*`). Many TVs and CRTs crop the edges of the picture (overscan), which cuts off the HUD and the taskbar. There are two layers of defence:

1. **A slightly smaller desktop inside the signal** (below), so the taskbar and the Start button stay visible.
2. **Margins on the game picture** (`OverscanLeft/Right/Top/Bottom`, percent of each edge) tuned live while playing with **Ctrl+Alt+arrows** (move), **Ctrl+Alt+PageDown/PageUp** (shrink/grow) and **Ctrl+Alt+Home** (reset). Values are saved to `splitscreen.ini`.

## TV-safe desktop size

An example from the author's setup: an HDMI → composite box that advertises 1280x720 as its largest mode, feeding CRTs. Windows runs that screen at **1176x664**, which NVIDIA's driver treats as an underscanned 1280x720: the box still receives a native 1280x720 59.94 Hz signal, and the desktop (taskbar included) is drawn centred inside it with a black border of about 4% per edge (52 px left/right, 28 px top/bottom). It was verified with Windows' display configuration API (desktop 1176x664 → signal 1280x720, centred).

- **Why not an even bigger border:** 1176x664 was the only smaller desktop the NVIDIA driver accepted inside a 1280x720 signal. 1152x648, 1120x630, 1088x612, 1024x576 and others were all refused (error 31 in `SetDisplayConfig` validation). Other GPUs and drivers will differ. NVIDIA Control Panel → *Adjust desktop size and position* → *Size* → *Resize* can shrink the desktop further by hand.
- **Setting a mode:** `tools\Set-CrtMode.ps1` switches the mode of one output (`-Display`, default `\.\DISPLAY1`) and keeps it where it is, against the neighbouring monitor:

  ```powershell
  .\tools\Set-CrtMode.ps1 -Mode 1176x664@59   # TV-safe
  .\tools\Set-CrtMode.ps1 -Mode 1280x720@59   # edge to edge
  ```

  Run it without `-Mode` to show the current mode. The modes it accepts are the ones your output reports (the author's box also offers 720x480, 800x600 and 1024x768, at 59.94 or 60 Hz).
- **Scaling:** Windows scaling on a small screen is 100% (the most Windows allows at that height). `tools\Set-DisplayScale.ps1 -Display '\\.\DISPLAY1' -Percent 100` shows or sets it per display.
- Each display's taskbar shows only the windows open on that display.

## Windows re-applying an old layout

Windows saves a layout for each *combination* of screens. With "keyboard monitor + second screen + the launcher's hidden display" it can have an old saved layout (for example the second screen as the main display at a low resolution) and re-apply it whenever the hidden display appears. The launcher therefore:

1. records the complete display configuration before adding the virtual display (`QueryDisplayConfig`),
2. puts every real screen back exactly that way afterwards (position, resolution, signal, centring, main display) with `SetDisplayConfig`, saving it as the layout for that combination,
3. checks again after the session and re-applies it if needed.

`--layout-test --yes` exercises this without starting the game.

## The thicker crosshair

See [How it works](how-it-works.md). `CrtCrosshairThickness` (default 3 px), `CrtCrosshairOpacity`; Ctrl+Alt+Plus/Minus change it live; `0` turns the overlay and its screen reads off. With a static crosshair (`cl_crosshair_dynamic 0`) it reads only a small square 4 times a second (about 34 ms per read when it reads the full area at 20 Hz).

## A black band with tearing on the second screen

If a black band appears along the bottom: captures of the second screen's output and of the game's own frame showed **no band** in testing, and the GPU had no multiplane overlays (`dxdiag`: MPO MaxPlanes 1), so Windows' output was clean. The band was most likely added downstream, in the HDMI → AV box. Things to try by eye: 60 Hz instead of 59.94 Hz (`-Mode 1176x664@60`), and the crosshair overlay off (Ctrl+Alt+Minus until 0).

## One monitor only

`SingleMonitorFallback` decides what happens when only one real screen is found: `ask` offers side-by-side on that monitor, `never` refuses (see [configuration](configuration.md#singlemonitorfallback)). `RenderMode=compact` renders on the keyboard monitor itself and blacks out player 2's half there.
