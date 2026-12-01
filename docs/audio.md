# Sound on both screens

**Per-player sound isn't possible from one game.** L4D2 mixes both splitscreen players into a single sound stream. Its only setting for this, `snd_mergemethod`, picks how the two players' hearing is combined (sum, loudest or average). Separate audio per player would need two game instances.

So the sound is the same on both screens:

- **Windows' default output** plays the game.
- **The copy.** The launcher plays a live copy of only the game's sound on each other device you list. It uses Windows' per-process loopback capture (WASAPI process loopback, the `VAD\Process_Loopback` virtual device), so system sounds and music players are **not** copied.
- **Delay.** The copy runs at most about 70 ms behind.
- **Setting.** `AudioOnBoth` is a comma-separated list of (parts of) playback device names that should each play the game, e.g. `AudioOnBoth=DELL S2715H,MACROSILICON`. Blank turns the copy off. Find the names under Settings → System → Sound → Output.
- **Log.** `launcher.log` reports which devices were started, how much audio was copied, and how much of it had sound.

Code: `src/AudioMirror.cs`. Requires Windows 10 version 2004 or newer (the process loopback API).

If a device stays silent, check that it isn't muted in the Windows mixer, and that its name in the list matches (it is matched by substring, case-insensitively).
