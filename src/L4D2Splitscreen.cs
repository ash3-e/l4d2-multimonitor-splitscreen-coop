// L4D2 Dual-Screen Splitscreen launcher
//
// Player 1 (keyboard+mouse) on the 1080p desktop monitor, Player 2 (Switch Pro via Steam Input)
// on the CRT output, using L4D2's native side-by-side splitscreen.
//
// L4D2 refuses to render a window larger than the display it runs on, so by default the game
// runs on an invisible SudoVDA virtual display that is two 1080p screens wide (3840x1080), and a
// session-only override of the game's splitscreen_config.txt makes each half a full 16:9 view
// (the game's own setting is 8:9). Each player's half is then shown on their real screen with
// live DWM thumbnails: player 1's half pixel-for-pixel on the desktop monitor, player 2's half
// scaled to fit the CRT output.
// Fallbacks: PlayerView=native (1920x1080 virtual display, 8:9 per player), and "compact"
// (render 1920x1080 on the desktop monitor itself, 960x1080 per player).
//
// Build: .\build.ps1   (C# 5 / .NET Framework 4 csc)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

static class L4D2Splitscreen
{
    const string AppTitle = "L4D2 Co-Op Mod";
    // The launcher's home folder (holds splitscreen.ini, cfg\, steam-input\, backup\, launcher.log).
    // Order: %L4D2_SPLITSCREEN_HOME%, the exe's own folder when it has a cfg\ folder, a "<exe>.home" text
    // file next to the exe (build.ps1 writes one beside the copy it puts on the Desktop), else the exe's folder.
    static readonly string BaseDir = ResolveHome();
    static string ResolveHome()
    {
        string exeDir = AppDomain.CurrentDomain.BaseDirectory;
        try
        {
            string env = Environment.GetEnvironmentVariable("L4D2_SPLITSCREEN_HOME");
            if (!string.IsNullOrEmpty(env) && Directory.Exists(env)) return env;
            if (Directory.Exists(Path.Combine(exeDir, "cfg"))) return exeDir;
            string marker = Application.ExecutablePath + ".home";
            if (File.Exists(marker))
            {
                string dir = File.ReadAllText(marker).Trim();
                if (Directory.Exists(dir)) return dir;
            }
        }
        catch { }
        return exeDir;
    }
    static string LogPath;
    static readonly object LogLock = new object();
    static Dictionary<string, string> Ini = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    static string GameDir;
    static int ChatPages;   // pages of the per-level chat printout (l4d2dual_chatinfo<N>.nut), 0 = none

    // ------------------------------------------------------------------ entry
    [STAThread]
    static int Main(string[] args)
    {
        EnableDpiAwareness();
        string baseDir = BaseDir;
        LogPath = Path.Combine(baseDir, "launcher.log");

        bool created;
        using (var mtx = new Mutex(true, "L4D2DualSplitscreenLauncher", out created))
        {
            // Only one session at a time; the running one owns launcher.log.
            if (!created) { Msg("L4D2 Co-Op Mod is already running (a game session is open).", MessageBoxIcon.Information); return 1; }
            try { File.WriteAllText(LogPath, ""); } catch { }
            Log("=== " + AppTitle + " start " + DateTime.Now + "  (" + Application.ExecutablePath + ")");
            try { return Run(baseDir, args); }
            catch (Exception ex)
            {
                Log("FATAL: " + ex);
                Msg("Something went wrong:\n\n" + ex.Message + "\n\nDetails: " + LogPath, MessageBoxIcon.Error);
                return 2;
            }
        }
    }

    static int Run(string baseDir, string[] args)
    {
        LoadIni(Path.Combine(baseDir, "splitscreen.ini"));
        string statePath = Path.Combine(baseDir, "backup", "restore-state.txt");
        Directory.CreateDirectory(Path.Combine(baseDir, "backup"));
        if (File.Exists(statePath)) { Log("Found stale restore state, restoring first."); RestoreState(statePath); }

        string steam = Get("SteamPath", null);
        if (string.IsNullOrEmpty(steam)) steam = (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string);
        if (string.IsNullOrEmpty(steam)) throw new Exception("Steam install not found (set SteamPath in splitscreen.ini).");
        steam = steam.Replace('/', '\\');
        string steamExe = Path.Combine(steam, "steam.exe");

        string game = Get("GamePath", null);
        if (string.IsNullOrEmpty(game)) game = FindGame(steam);
        if (game == null || !File.Exists(Path.Combine(game, "left4dead2.exe")))
            throw new Exception("Left 4 Dead 2 not found (set GamePath in splitscreen.ini).");
        string gameExe = Path.Combine(game, "left4dead2.exe");
        GameDir = game;
        string cfgDir = Path.Combine(game, "left4dead2", "cfg");
        Log("Steam: " + steamExe + "  Game: " + game);

        if (Process.GetProcessesByName("left4dead2").Length > 0)
        { Msg("Left 4 Dead 2 is already running. Close it first, then start splitscreen again.", MessageBoxIcon.Warning); return 1; }

        bool probe = HasArg(args, "--probe"), yes = HasArg(args, "--yes");

        // LAN server (LanServer=yes): other players on this network, e.g. on a Steam Deck, can join
        // the session with "connect <this PC's address>". The game binds to the LAN adapter (-ip):
        // left alone it picked a VMware adapter's address (a virtual adapter, not the LAN one) and couldn't be reached
        // from the Wi-Fi network (tested).
        string lanIp = Get("LanServer", "yes").Equals("no", StringComparison.OrdinalIgnoreCase) ? null : LanAddress();
        if (lanIp != null) Log("LAN server: players on this network join with  connect " + lanIp);
        else if (!Get("LanServer", "yes").Equals("no", StringComparison.OrdinalIgnoreCase)) Log("LAN server: no network address found (not connected?)");

        // ---------------------------------------------------------- campaign
        // Campaign picker, unless one is given: --campaign l4d2-dark-carnival, --map c2m1_highway,
        // or a copy of this exe named after a campaign (e.g. "l4d2-dark-carnival.exe").
        string mapArg = ArgValue(args, "--map");
        Campaign given = Campaigns.Find(ArgValue(args, "--campaign")) ?? Campaigns.Find(Application.ExecutablePath);
        // Survivor picks (SurvivorPick): yes = each player picks and confirms one in the picker; last = no
        // step, the last confirmed picks again; no = the game hands out the survivors itself. Index 0-3 =
        // Nick/Bill, Rochelle/Zoey, Coach/Louis, Ellis/Francis (Survivors in CampaignPicker.cs).
        string survMode = Get("SurvivorPick", "yes").ToLowerInvariant();
        int kbSurvivor = -1, padSurvivor = -1;
        if (survMode != "no")
        {
            kbSurvivor = Survivors.Parse(Get("SurvivorKeyboard", ""));
            padSurvivor = Survivors.Parse(Get("SurvivorController", ""));
        }
        if (mapArg != null) { Ini["StartMap"] = mapArg; Ini["AutoStartMap"] = "yes"; Log("Map from command line: " + mapArg); }
        else if (given != null) { Ini["StartMap"] = given.Maps[0]; Ini["AutoStartMap"] = "yes"; Log("Campaign " + given.Id + " (" + given.Maps[0] + ")"); }
        else if (!probe && !yes && !Get("CampaignPicker", "yes").Equals("no", StringComparison.OrdinalIgnoreCase))
        {
            var pick = CampaignPicker.Show(game, Get("LastCampaign", ""), Get("Difficulty", "Normal"), lanIp == null ? null : "connect " + lanIp,
                survMode == "yes", kbSurvivor, padSurvivor, Get("ControllerMonitor", ""));
            if (pick == null) { Log("Campaign picker closed; nothing started."); return 0; }
            Ini["StartMap"] = pick.Map; Ini["AutoStartMap"] = "yes"; Ini["Difficulty"] = pick.Difficulty;
            SetIni("LastCampaign", pick.Campaign.Id); SetIni("Difficulty", pick.Difficulty);
            Log("Picked " + pick.Campaign.Id + " - " + pick.Chapter + " (" + pick.Map + "), difficulty " + pick.Difficulty);
            if (pick.KbSurvivor >= 0 && pick.PadSurvivor >= 0)
            {
                kbSurvivor = pick.KbSurvivor; padSurvivor = pick.PadSurvivor;
                SetIni("SurvivorKeyboard", Survivors.Name(pick.Campaign, kbSurvivor)); SetIni("SurvivorController", Survivors.Name(pick.Campaign, padSurvivor));
                Log("Survivors confirmed: keyboard player " + Survivors.Name(pick.Campaign, kbSurvivor) + ", controller player " + Survivors.Name(pick.Campaign, padSurvivor));
            }
            // --picker-test: just the picker (for checking it), no game.
            if (HasArg(args, "--picker-test")) { Log("Picker test: no game started."); return 0; }
        }
        // Without the step (or with last/clashing picks) the picks must still be a valid pair to be used.
        if (kbSurvivor < 0 || padSurvivor < 0 || kbSurvivor == padSurvivor) { kbSurvivor = padSurvivor = -1; }
        if (survMode == "no") Log("Survivor picks off (SurvivorPick=no): the game hands out the survivors.");
        else if (kbSurvivor < 0) Log("No survivor picks yet; the game hands out the survivors.");
        else Log("Survivor picks for this session: keyboard player " + Survivors.Both(kbSurvivor) + ", controller player " + Survivors.Both(padSurvivor));

        // Is player 1 (keyboard) the first half of the split (left / top)? Verified: yes for both splits.
        // Default "second": the game always gives the (first) controller to splitscreen player 1,
        // so the keyboard is moved to player 2 with in_forceuser (tested by hand 2026-11-28).
        string side = Get("KeyboardSide", "second").ToLowerInvariant();
        bool kbFirst = !(side == "right" || side == "bottom" || side == "second");

        // ---------------------------------------------------------- monitors
        var mons = Monitors();
        foreach (var m in mons) Log("Monitor " + m);
        var displaysBefore = QueryDisplays();   // the exact display setup, put back if Windows changes it
        var real = mons.Where(m => !m.IsVirtual).ToList();
        if (real.Count == 0) real = mons;
        // Keyboard/mouse player = the 1920x1080 monitor; controller player = the other one.
        Mon kb = ByDevice(real, Get("KeyboardMonitor", ""));
        if (kb == null) kb = real.OrderByDescending(m => m.W == 1920 && m.H == 1080).ThenByDescending(m => m.Primary).ThenByDescending(m => m.W * m.H).First();
        Mon ctrl = ByDevice(real, Get("ControllerMonitor", ""));
        if (ctrl == null || ctrl == kb) ctrl = real.Where(m => m != kb).OrderByDescending(m => m.Primary).ThenByDescending(m => m.W * m.H).FirstOrDefault();
        Log("Keyboard/mouse monitor: " + kb + "   Controller monitor: " + (ctrl == null ? "(none)" : ctrl.ToString()));

        string mode = null;              // single | virtual | compact
        string splitMode = Get("SplitMode", "2");
        // PlayerView=full: side-by-side on a window twice as wide as the keyboard monitor, with the
        // game's splitscreen_config.txt overridden so each half is a full 16:9 view (game default: 8:9).
        bool fullView = splitMode == "2" && !Get("PlayerView", "full").Equals("native", StringComparison.OrdinalIgnoreCase);
        string pak = Path.Combine(game, "left4dead2", "pak01_dir.vpk");
        VpkPatch splitPatch = null;
        if (fullView)
        {
            string err;
            int g = Gcd(kb.W, kb.H);
            string aspect = (kb.W / g) + " by " + (kb.H / g);
            splitPatch = PrepareVpkPatch(pak, " ", "splitscreen_config", "txt", Path.Combine(baseDir, "backup", "splitscreen_config.original.txt"),
                t => t.Contains(PatchMarker), (string t, out string e) => SplitConfigEdit(t, aspect, out e), out err);
            if (splitPatch == null) { Log("Full 16:9 player views unavailable: " + err + " - using the game's 8:9 views."); fullView = false; }
            else if (splitPatch.Patched == null) Log("splitscreen_config.txt already gives " + aspect + " views; no patch needed.");
            else splitPatch.Info = "side-by-side = " + aspect + " per player";
        }
        int rx = kb.X, ry = kb.Y, rw = kb.W, rh = kb.H;
        int adapter = -1;
        SudoVda vda = null;
        try
        {
            if (ctrl == null)
            {
                if (!probe && !yes && (Get("SingleMonitorFallback", "ask").Equals("never", StringComparison.OrdinalIgnoreCase) ||
                    MessageBox.Show("Only one monitor is connected (" + kb.W + "x" + kb.H + ").\n\nStart side-by-side splitscreen on this single monitor instead?",
                        AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes))
                    return 1;
                mode = "single";
            }
            else if (!Get("RenderMode", "virtual").Equals("compact", StringComparison.OrdinalIgnoreCase))
            {
                // Render on an invisible virtual display, then show player 1's view pixel-for-pixel on
                // the desktop monitor and player 2's view scaled to fit the CRT output.
                // full:   2x keyboard-monitor width (3840x1080), each half a full 16:9 view.
                // native: one 16:9 screen (1920x1080) split the game's way, 8:9 per player.
                // (The game's window can't be larger than the display it runs on, and taller windows
                // scale the HUD up, so side-by-side at the monitor's height is the layout that works.)
                int vw = fullView ? kb.W * 2 : kb.W, vh = kb.H;
                if (probe) { Log("Probe: would create a " + vw + "x" + vh + " virtual display"); mode = "virtual"; rw = vw; rh = vh; }
                else
                {
                    vda = SudoVda.Open();
                    Mon render = vda == null ? null : vda.Create(vw, vh, 60, mons);
                    if (render != null)
                    {
                        // Windows keeps a saved layout per combination of screens, and re-applies it when
                        // the virtual display appears. For "Dell + CRT + virtual display" it had an old one
                        // (CRT output as the main display, at 1024x768), which flipped the main display and
                        // undid the CRT resolution set in Windows. So the real screens are put back exactly
                        // as recorded before (position, resolution, signal, scaling, main display) and that
                        // is saved as this combination's layout; the invisible display is parked beyond
                        // the far-left screen, where the pointer is least likely to wander into it.
                        var before = mons.Where(m => !m.IsVirtual).ToList();
                        var now = Monitors();
                        int parkX = before.Min(m => m.X) - vw, parkY = before.Min(m => m.Y);
                        bool same = before.All(b => { var a = ByDevice(now, b.Device); return a != null && a.SameAs(b); });
                        if (!same || render.X != parkX || render.Y != parkY || render.W != vw || render.H != vh)
                        {
                            foreach (var m in now) Log("Layout Windows applied: " + m);
                            if (!KeepRealScreens(displaysBefore, render.Device, parkX, parkY, vw, vh))
                            {
                                foreach (var b in before.OrderByDescending(m => m.Primary)) SetMonitorPos(b.Device, b.X, b.Y, b.W, b.H, b.Primary, b.Hz);
                                SetMonitorPos(render.Device, parkX, parkY, vw, vh);
                                ApplyDisplayChanges();
                            }
                            Thread.Sleep(2000);
                            now = Monitors();
                            foreach (var m in now) Log("Layout now: " + m);
                            render = ByDevice(now, render.Device) ?? render;
                        }
                        if (render.W != vw || render.H != vh)
                        {
                            Log("Virtual display stuck at " + render.W + "x" + render.H + " - using compact mode.");
                            render = null;
                        }
                    }
                    if (render != null)
                    {
                        var cur = Monitors();
                        kb = ByDevice(cur, kb.Device) ?? kb;
                        ctrl = ByDevice(cur, ctrl.Device) ?? ctrl;
                        mode = "virtual";
                        rx = render.X; ry = render.Y; rw = render.W; rh = render.H;
                        adapter = D3D9AdapterFor(render);
                        Log("Virtual display " + render + " = D3D9 adapter " + adapter);
                    }
                    else
                    {
                        Log("Virtual display unavailable - using compact mode.");
                        if (vda != null) { vda.Dispose(); vda = null; }
                    }
                }
            }
            if (mode == null) mode = "compact";
            if (mode != "virtual") fullView = false;   // a 1920-wide window would only letterbox 16:9 halves
            Log(string.Format("Mode: {0}   game window: {1},{2} {3}x{4}   player view: {5}", mode, rx, ry, rw, rh, fullView ? "full 16:9" : "native 8:9"));
            // Test of the display handling only (no game): --layout-test --yes
            if (HasArg(args, "--layout-test")) { foreach (var m in Monitors()) Log("Layout test, during: " + m); Thread.Sleep(6000); return 0; }

            string extra = Get("ExtraLaunchOptions", "-novid");
            // The automatic "add player 2" reads the game console from console.log (-condebug).
            if (!Get("AutoAddPlayer2", "yes").Equals("no", StringComparison.OrdinalIgnoreCase) && extra.IndexOf("-condebug", StringComparison.OrdinalIgnoreCase) < 0)
                extra += " -condebug";
            // Remote console (GameConsole.cs): connect line, finale hook, keyboard safety net.
            var con = new GameConsole();
            string launch = string.Format("-applaunch 550 -windowed -noborder -w {0} -h {1} -x {2} -y {3}{4}{5}{6} {7} +con_enable 1 +exec l4d2dual_session",
                rw, rh, rx, ry, adapter >= 0 ? " -adapter " + adapter : "", lanIp != null ? " -ip " + lanIp : "", con.LaunchOptions, extra);
            if (!Get("AutoStartMap", "yes").Equals("no", StringComparison.OrdinalIgnoreCase))
                launch += string.Format(" +sv_lan 1 +sv_consistency 0 +mp_gamemode coop +z_difficulty {0} +map {1}",
                    Get("Difficulty", "Normal"), Get("StartMap", "c1m1_hotel"));
            if (probe) { Log("Probe: would run steam.exe " + launch); return 0; }

            // ------------------------------------------------------ game files
            var state = new List<string>();
            string video = Path.Combine(cfgDir, "video.txt");
            string videoBak = Path.Combine(baseDir, "backup", "video.txt.normal");
            if (File.Exists(video)) { File.Copy(video, videoBak, true); state.Add("file|" + videoBak + "|" + video); }

            // Add-ons: only the ones in SessionAddons load during the session.
            // Tested: when the game starts straight into a map, Workshop add-ons are mounted only later,
            // whenever the game's own Workshop sync gets round to it (in one hand-run, ~1 minute in),
            // and then whatever addonlist.txt doesn't switch off comes back. Local add-ons in
            // left4dead2\addons\ are mounted at startup. So for the session:
            //   - every Workshop add-on is switched off in addonlist.txt ("workshop\<id>.vpk" "0"),
            //   - each kept one is hard-linked into addons\ as "l4d2dual_<id>.vpk" (no copy, same file)
            //     and listed as enabled.
            // Afterwards the links are deleted and the normal addonlist.txt is put back.
            string keep = Get("SessionAddons", "");
            if (keep.Length > 0)
            {
                string addonDir = Path.Combine(game, "left4dead2", "addons");
                string addonList = Path.Combine(game, "left4dead2", "addonlist.txt");
                string addonBak = Path.Combine(baseDir, "backup", "addonlist.txt.normal");
                if (File.Exists(addonList)) File.Copy(addonList, addonBak, true);
                else File.WriteAllText(addonBak, "\"AddonList\"\r\n{\r\n}\r\n");
                state.Add("file|" + addonBak + "|" + addonList);
                var keepSet = new HashSet<string>(keep.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
                var sb = new StringBuilder("\"AddonList\"\r\n{\r\n");
                var kept = new List<string>();
                int off = 0;
                if (Directory.Exists(addonDir))
                {
                    // Leftover links from a session that didn't finish cleanly.
                    foreach (var old in Directory.GetFiles(addonDir, "l4d2dual_*.vpk")) { try { File.Delete(old); } catch { } }
                    foreach (var f in Directory.GetFiles(addonDir, "*.vpk", SearchOption.AllDirectories))
                    {
                        string rel = f.Substring(addonDir.Length + 1);
                        string id = Path.GetFileNameWithoutExtension(f);
                        sb.AppendFormat("\t\"{0}\"\t\t\"0\"\r\n", rel);
                        off++;
                        if (!(keepSet.Contains(id) || keepSet.Contains(Path.GetFileName(f)) || keepSet.Contains(rel))) continue;
                        string link = Path.Combine(addonDir, "l4d2dual_" + id + ".vpk");
                        state.Add("delete|" + link);
                        if (!CreateHardLink(link, f, IntPtr.Zero)) File.Copy(f, link, true);
                        sb.AppendFormat("\t\"{0}\"\t\t\"1\"\r\n", Path.GetFileName(link));
                        kept.Add(id);
                    }
                }
                sb.Append("}\r\n");
                File.WriteAllText(addonList, sb.ToString());
                Log("Add-ons for this session: " + kept.Count + " loaded as local add-ons (" + string.Join(", ", kept.ToArray()) + "); all " + off + " Workshop add-ons switched off");
            }

            // Subtitles / chat off for the session by moving their HUD panels off-screen in the game's
            // HUD layout files. Not with cvars: closecaption / cl_chatfilters are saved to the Steam
            // Cloud copy of config.cfg (userdata\<id>\550\remote) and would stay changed for normal
            // play. (cl_chatfilters doesn't hide player chat anyway - tested.)
            var hudPatches = new List<VpkPatch>();
            if (Get("HideChat", "yes").Equals("yes", StringComparison.OrdinalIgnoreCase))
            {
                string err;
                var vp = PrepareVpkPatch(pak, "resource/ui", "basechat", "res", Path.Combine(baseDir, "backup", "basechat.original.res"),
                    ChatIsOurs, ChatEdit, out err);
                if (vp == null) Log("Chat stays visible: " + err);
                else { vp.Info = "chat panel moved off-screen"; hudPatches.Add(vp); }
            }
            if (Get("HideSubtitles", "yes").Equals("yes", StringComparison.OrdinalIgnoreCase))
            {
                // The game has a hudlayout.res in update\ (newer) and in left4dead2\; edit both.
                foreach (var dir in new[] { "update", "left4dead2" })
                {
                    string err;
                    var vp = PrepareVpkPatch(Path.Combine(game, dir, "pak01_dir.vpk"), "scripts", "hudlayout", "res",
                        Path.Combine(baseDir, "backup", "hudlayout." + dir + ".original.res"), CaptionIsOurs, CaptionEdit, out err);
                    if (vp == null) Log("Subtitles (" + dir + "): " + err);
                    else { vp.Info = "subtitle panel moved off-screen"; hudPatches.Add(vp); }
                }
            }

            // Controller button glyphs relabelled for the Switch Pro (SwitchGlyphs.cs): the HUD's "A" hint
            // becomes "B" (the bottom button), and so on, matching where Steam Input puts each button.
            if (Get("SwitchButtonGlyphs", "yes").Equals("yes", StringComparison.OrdinalIgnoreCase))
            {
                string err;
                var vp = PrepareVpkPatch(pak, "materials/vgui/fonts", "buttons_32", "vtf", Path.Combine(baseDir, "backup", "buttons_32.original.vtf"),
                    t => SwitchGlyphs.IsOurs(Latin1.GetBytes(t)),
                    (string t, out string e) => { var p = SwitchGlyphs.Make(Latin1.GetBytes(t), out e); return p == null ? null : Latin1.GetString(p); },
                    out err);
                if (vp == null) Log("Button glyphs stay Xbox: " + err);
                else { vp.Info = "controller glyphs relabelled for the Switch Pro"; hudPatches.Add(vp); }
            }

            // L4D2's own Steam Controller support off for the session (sc_enable / sc_enable2). They are
            // archived cvars, saved by the game into the Steam Cloud config.cfg on exit, so the normal
            // values are recorded here and written back there after Steam has finished with the game.
            bool nativeSc = Get("NativeSteamController", "off").Equals("on", StringComparison.OrdinalIgnoreCase);
            string remoteCfg = RemoteConfigPath(steam, game);
            if (!nativeSc)
            {
                if (remoteCfg != null)
                    foreach (var cv in new[] { "sc_enable", "sc_enable2" })
                        state.Add("cloudcvar|" + remoteCfg + "|" + cv + "|" + (CfgValue(remoteCfg, cv) ?? "1.0"));
                else Log("Steam Cloud config.cfg not found; sc_enable may stay 0 for normal play.");
            }
            // (sv_allow_lobby_connect_only, set to 0 for LAN players, isn't saved by the game - its
            // cvarlist entry has no archive flag - so normal games stay lobby-only.)

            // Thicker crosshair on the CRT only (CrtCrosshair.cs), in the game's own crosshair colour.
            var cross = new CrossSettings();
            int.TryParse(Get("CrtCrosshairThickness", "3"), out cross.Thickness);
            Func<string, int, int> cfgInt = (n, d) =>
            {
                double v; string s = remoteCfg == null ? null : CfgValue(remoteCfg, n);
                return s != null && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? (int)Math.Round(v) : d;
            };
            cross.Color = System.Drawing.Color.FromArgb(Clamp255(cfgInt("cl_crosshair_red", 255)), Clamp255(cfgInt("cl_crosshair_green", 255)), Clamp255(cfgInt("cl_crosshair_blue", 255)));
            cross.Alpha = Clamp255(cfgInt("cl_crosshair_alpha", 255));
            int op; if (int.TryParse(Get("CrtCrosshairOpacity", ""), out op)) cross.Alpha = Clamp255(op);
            cross.GameThickness = cfgInt("cl_crosshair_thickness", 2);
            cross.Dynamic = cfgInt("cl_crosshair_dynamic", 1) != 0;

            // Keyboard player in splitscreen slot 1 (default) or slot 2 (KeyboardSide=second, the
            // layout the Steam guides recommend): in_forceuser picks the keyboard's slot and the
            // controller binds go to the other slot.
            string tpl = File.ReadAllText(Path.Combine(baseDir, "cfg", "l4d2dual_session.template.cfg"));
            tpl = tpl.Replace("{{SPLITMODE}}", splitMode)
                     .Replace("{{FORCEUSER}}", kbFirst ? "" : "sv_cheats 1; in_forceuser 1")
                     .Replace("{{STEAMCONTROLLER}}", nativeSc ? "" : "sc_enable 0; sc_enable2 0")
                     .Replace("{{LAN}}", lanIp != null ? "sv_allow_lobby_connect_only 0" : "")
                     .Replace("{{LANINFO}}", lanIp != null ? "echo \"[l4d2dual] LAN: players on this network join with:  connect " + lanIp + "\"" : "")
                     .Replace("{{STARTMAP}}", Get("StartMap", "c1m1_hotel"))
                     .Replace("{{DIFFICULTY}}", Get("Difficulty", "Normal"))
                     .Replace("{{P2NAME}}", Get("Player2Name", "Player2"));
            File.WriteAllText(Path.Combine(cfgDir, "l4d2dual_session.cfg"), tpl);
            string pad = File.ReadAllText(Path.Combine(baseDir, "cfg", "l4d2dual_p2_switchpro.cfg"));
            if (!kbFirst) pad = Regex.Replace(pad, @"(?m)^(\s*)cmd2 ", "$1cmd1 ");
            File.WriteAllText(Path.Combine(cfgDir, "l4d2dual_p2_switchpro.cfg"), pad);
            string keysCfg = Path.Combine(baseDir, "cfg", "l4d2dual_keys.cfg");
            if (File.Exists(keysCfg)) File.Copy(keysCfg, Path.Combine(cfgDir, "l4d2dual_keys.cfg"), true);

            // Session edits inside the game's archives (applied below, after the restore state is on disk).
            var vpkPatches = new List<VpkPatch>();
            if (fullView && splitPatch != null && splitPatch.Patched != null) vpkPatches.Add(splitPatch);
            vpkPatches.AddRange(hudPatches.Where(p => p.Patched != null));
            foreach (var vp in vpkPatches) state.Add(StateLine(vp));

            const string layers = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
            using (var k = Registry.CurrentUser.CreateSubKey(layers))
            {
                object old = k.GetValue(gameExe);
                state.Add("layer|" + gameExe + "|" + (old == null ? "<none>" : old.ToString()));
                k.SetValue(gameExe, "~ HIGHDPIAWARE");
            }
            // Finale hook for auto-continue (run through the remote console after every map load).
            // A new file (no game file has this name), deleted after the session.
            string vscripts = Path.Combine(game, "left4dead2", "scripts", "vscripts");
            Directory.CreateDirectory(vscripts);
            string hook = Path.Combine(vscripts, "l4d2dual_launcher.nut");
            state.Add("delete|" + hook);
            File.WriteAllText(hook,
                "// Written by \"L4D2 Co-Op Mod.exe\" for its splitscreen sessions and deleted afterwards.\r\n" +
                "// Tells the launcher when a campaign finale is won, so it can continue with the next campaign.\r\n" +
                "::l4d2dual_events <- {\r\n" +
                "\tfunction OnGameEvent_finale_win(params) { printl(\"[l4d2dual] FINALE_WIN \" + Director.GetMapName()); }\r\n" +
                "}\r\n" +
                "__CollectEventCallbacks(::l4d2dual_events, \"OnGameEvent_\", \"GameEventCallbacks\", RegisterScriptGameEventListener);\r\n");
            // Chat printout at the start of every level (cfg\l4d2dual_chatinfo.txt, e.g. the Left 4 Meow
            // commands), as a script of ClientPrint calls: chat colours are control characters, built
            // with tochar() so no escape sequence can swallow the following letters.
            string chatTxt = Path.Combine(baseDir, "cfg", "l4d2dual_chatinfo.txt");
            if (!Get("ChatInfo", "yes").Equals("no", StringComparison.OrdinalIgnoreCase) && File.Exists(chatTxt))
            {
                // The chat box shows about 6 lines, so the list goes out in pages of 6 (one script each),
                // a few seconds apart (Session.ConsoleTick), so every line can be read before it scrolls.
                var lines = new List<string>();
                foreach (var raw in File.ReadAllLines(chatTxt, Encoding.UTF8))
                {
                    if (raw.TrimStart().StartsWith("//") || raw.Trim().Length == 0) continue;
                    string s = raw.Replace("\\", "\\\\").Replace("\"", "\\\"");
                    s = s.Replace("{orange}", "\" + O + \"").Replace("{olive}", "\" + L + \"").Replace("{green}", "\" + G + \"").Replace("{white}", "\" + W + \"");
                    lines.Add("ClientPrint(null, 3, W + \"" + s + "\");\r\n");
                }
                ChatPages = (lines.Count + 5) / 6;
                for (int p = 0; p < ChatPages; p++)
                {
                    var nut = new StringBuilder("// Written by \"L4D2 Co-Op Mod.exe\" from cfg\\l4d2dual_chatinfo.txt; deleted after the session.\r\n" +
                        "local W = (1).tochar(), G = (3).tochar(), O = (4).tochar(), L = (5).tochar();\r\n");
                    foreach (var l in lines.Skip(p * 6).Take(6)) nut.Append(l);
                    string chatNut = Path.Combine(vscripts, "l4d2dual_chatinfo" + (p + 1) + ".nut");
                    state.Add("delete|" + chatNut);
                    File.WriteAllText(chatNut, nut.ToString(), new UTF8Encoding(false));
                }
                Log("Chat printout for every level: " + lines.Count + " lines in " + ChatPages + " pages, from " + chatTxt);
            }
            // Survivor picks: a script that works out who has to take over which survivor (see Session.SurvivorTick).
            if (kbSurvivor >= 0)
            {
                string survNut = Path.Combine(vscripts, "l4d2dual_survivors.nut");
                state.Add("delete|" + survNut);
                File.WriteAllText(survNut, SurvivorScript(kbSurvivor, padSurvivor, kbFirst ? 1 : 2), new UTF8Encoding(false));
            }
            WriteState(statePath, state);
            foreach (var vp in vpkPatches)
            {
                VpkWrite(vp.Entry, vp.Patched);
                Log("Edited " + vp.Path.Trim() + (vp.Path == " " ? "" : "/") + vp.Name + "." + vp.Ext + " for this session (" + vp.Info + ")");
            }
            InstallSteamInput(steam, game, baseDir); AssignSteamInputLayout(steam, game);

            if (!WaitForSteamLogin(steamExe))
            {
                RestoreState(statePath);
                Msg("Steam isn't signed in. Sign in to Steam, then start splitscreen again.", MessageBoxIcon.Warning);
                return 1;
            }

            // ------------------------------------------------------ launch
            // Let Steam finish with a previous run of the game first (it marks the app as not running).
            var idle = Stopwatch.StartNew();
            while (idle.Elapsed.TotalSeconds < 30 && (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\Apps\550", "Running", 0) as int? ?? 0) != 0) Thread.Sleep(500);
            Log("Launch: steam.exe " + launch.Replace(con.Password, "********"));
            Process.Start(steamExe, launch);
            Process gp = null;
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 240 && gp == null)
            {
                Thread.Sleep(1000);
                gp = Process.GetProcessesByName("left4dead2").FirstOrDefault();
            }
            if (gp == null)
            {
                Log("Game never started.");
                RestoreState(statePath);
                // Remove the invisible display now, not after the message box is closed.
                if (vda != null) { vda.Dispose(); vda = null; Log("Virtual display removed."); RestoreMonitorLayout(mons, displaysBefore); }
                Msg("Left 4 Dead 2 didn't start within 4 minutes.\n\nCheck the Steam window for a question it's waiting on " +
                    "(e.g. \"You are logged in on another computer already playing ...\"), then start again.\n\nDetails: " + LogPath, MessageBoxIcon.Warning);
                return 1;
            }
            Log("Game pid " + gp.Id);

            con.Start();
            // Game sound on both screens' speakers (AudioMirror.cs): the game plays on Windows' default
            // output; each AudioOnBoth device that isn't the default gets a live copy of the game's sound.
            var mirrors = new List<AudioMirror>();
            try
            {
                var outs = AudioMirror.Outputs();
                foreach (var want in Get("AudioOnBoth", "DELL S2715H,MACROSILICON").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string w = want.Trim();
                    var match = outs.FirstOrDefault(o => o.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (match.Name == null) { Log("Audio: no playback device named like \"" + w + "\""); continue; }
                    if (match.IsDefault) { Log("Audio: the game plays on " + match.Name + " (Windows' default output)"); continue; }
                    var m = new AudioMirror(gp.Id, w); m.Start(); mirrors.Add(m);
                }
                if (mirrors.Count > 0) new Thread(() => { Thread.Sleep(15000); foreach (var m in mirrors) Log("Audio copy: " + m.Status); }) { IsBackground = true }.Start();
            }
            catch (Exception ex) { Log("Audio copy not started: " + ex.Message); }
            new Session(gp, mode, kb, ctrl, rx, ry, rw, rh, kbFirst, splitMode == "1", cross, con, lanIp,
                !Get("AutoNextCampaign", "yes").Equals("no", StringComparison.OrdinalIgnoreCase), kbSurvivor >= 0).Run();

            gp.WaitForExit();
            con.Dispose();
            foreach (var m in mirrors) { m.Dispose(); Log("Audio copy to " + m.DeviceName + ": about " + (m.FramesWithSound / 48000) + " s of sound copied (" + m.Status + ")"); }
            Log("Game exited.");
            Thread.Sleep(2000);
            RestoreState(statePath);
            Log("Restored. Done.");
            return 0;
        }
        finally
        {
            if (vda != null) { vda.Dispose(); Log("Virtual display removed."); RestoreMonitorLayout(mons, displaysBefore); }
        }
    }

    // Windows sometimes re-applies an older saved layout for the remaining screens when the virtual
    // display goes away (after one session the CRT output had become the main display). Put the real
    // screens back exactly as they were before the session: positions and which one is the main display.
    static void RestoreMonitorLayout(List<Mon> before, DisplaySnapshot displaysBefore)
    {
        try
        {
            var real = before.Where(m => !m.IsVirtual).ToList();
            var sw = Stopwatch.StartNew();
            List<Mon> now = Monitors();
            while (sw.Elapsed.TotalSeconds < 8 && now.Any(m => m.IsVirtual)) { Thread.Sleep(500); now = Monitors(); }
            Thread.Sleep(1000);
            now = Monitors();
            if (real.All(b => { var a = ByDevice(now, b.Device); return a != null && a.SameAs(b); })) return;
            foreach (var m in now) Log("Layout after the session: " + m);
            int r = displaysBefore == null ? -1 : ApplyDisplays(displaysBefore);
            Log("Put the recorded display setup back: result " + r);
            if (r != 0)
            {
                foreach (var b in real.OrderByDescending(m => m.Primary)) SetMonitorPos(b.Device, b.X, b.Y, b.W, b.H, b.Primary, b.Hz);
                ApplyDisplayChanges();
            }
            Thread.Sleep(1500);
            foreach (var m in Monitors()) Log("Layout put back: " + m);
        }
        catch (Exception ex) { Log("Couldn't check the monitor layout: " + ex.Message); }
    }

    // The IPv4 address other devices on the home network reach this PC at: a private address on an
    // active adapter that has a default gateway (VMware, WSL and VPN adapters have none). Wired first.
    static string LanAddress()
    {
        string fixedIp = Get("LanAddress", "");
        if (fixedIp.Length > 0) return fixedIp;
        try
        {
            var found = new List<Tuple<int, string>>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var ip = ni.GetIPProperties();
                if (!ip.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))) continue;
                foreach (var a in ip.UnicastAddresses)
                {
                    if (a.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var b = a.Address.GetAddressBytes();
                    if (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168))
                        found.Add(Tuple.Create(ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? 0 : 1, a.Address.ToString()));
                }
            }
            return found.OrderBy(f => f.Item1).Select(f => f.Item2).FirstOrDefault();
        }
        catch { return null; }
    }

    static int Clamp255(int v) { return Math.Max(0, Math.Min(255, v)); }
    class CrossSettings { public int Thickness = 3, Alpha = 255, GameThickness = 2; public bool Dynamic = true; public System.Drawing.Color Color = System.Drawing.Color.White; }

    // ------------------------------------------------------------------ live session
    // Keeps the game window placed and shows each player's half on their screen.
    class Session
    {
        readonly Process gp; readonly string mode; readonly Mon kb, ctrl; readonly bool kbFirst, topBottom;
        readonly int rx, ry, rw, rh;
        Overlay p1, p2, blind; CursorWin cur;
        IntPtr game, thumb1, thumb2, cursorShape;
        bool clipping, p1Visible, menuView;
        RECT p1Dest, p1Src;
        readonly bool letterbox, menuFull;
        readonly ApplicationContext ctx = new ApplicationContext();
        readonly CrossSettings crossCfg; CrtCrosshair cross;
        readonly GameConsole con; readonly string lanIp; readonly bool autoNext, survivors;

        public Session(Process gp, string mode, Mon kb, Mon ctrl, int rx, int ry, int rw, int rh, bool kbFirst, bool topBottom, CrossSettings crossCfg,
                       GameConsole con, string lanIp, bool autoNext, bool survivors)
        {
            this.gp = gp; this.mode = mode; this.kb = kb; this.ctrl = ctrl; this.kbFirst = kbFirst; this.topBottom = topBottom; this.crossCfg = crossCfg;
            this.con = con; this.lanIp = lanIp; this.autoNext = autoNext; this.survivors = survivors;
            if (con != null) con.Line += OnConsoleLine;
            this.rx = rx; this.ry = ry; this.rw = rw; this.rh = rh;
            letterbox = !Get("ControllerScreenFit", "stretch").Equals("stretch", StringComparison.OrdinalIgnoreCase);
            menuFull = !Get("MenuView", "whole").Equals("half", StringComparison.OrdinalIgnoreCase);
            p1Src = Half(true);
            if (mode != "single" && !Get("AutoAddPlayer2", "yes").Equals("no", StringComparison.OrdinalIgnoreCase))
                conLog = Path.Combine(GameDir, "left4dead2", "console.log");
        }

        RECT Whole() { return new RECT { Left = 0, Top = 0, Right = rw, Bottom = rh }; }

        // Each player's half of the game window, in game-window client coordinates.
        RECT Half(bool player1)
        {
            bool first = player1 == kbFirst;
            if (topBottom)
            {
                int hh = rh / 2;
                return first ? new RECT { Left = 0, Top = 0, Right = rw, Bottom = hh }
                             : new RECT { Left = 0, Top = hh, Right = rw, Bottom = rh };
            }
            int half = rw / 2;
            return first ? new RECT { Left = 0, Top = 0, Right = half, Bottom = rh }
                         : new RECT { Left = half, Top = 0, Right = rw, Bottom = rh };
        }

        public void Run()
        {
            var slow = new System.Windows.Forms.Timer { Interval = 250 };
            slow.Tick += (s, e) => SlowTick();
            slow.Start();
            System.Windows.Forms.Timer fast = null;
            if (mode == "virtual")
            {
                fast = new System.Windows.Forms.Timer { Interval = 10 };
                fast.Tick += (s, e) => FastTick();
                fast.Start();
            }
            var keys = mode == "single" ? null : new Hotkeys(AdjustCrtPicture);
            Application.Run(ctx);
            if (keys != null) keys.Dispose();
            slow.Stop(); if (fast != null) fast.Stop();
            if (clipping) ClipCursor(IntPtr.Zero);
            if (thumb1 != IntPtr.Zero) DwmUnregisterThumbnail(thumb1);
            if (thumb2 != IntPtr.Zero) DwmUnregisterThumbnail(thumb2);
            if (cross != null) Log("CRT crosshair: " + cross.Status);
            foreach (var f in new Form[] { cross, p1, p2, blind, cur }) if (f != null) f.Close();
        }

        // ---- automatic "add player 2" ----------------------------------------------------
        // L4D2 can't start a map with two local players (ss_map loads one - tested), so player 2
        // joins with connect_splitscreen (the F9 bind) once the map is loaded. The launcher watches
        // the game console (-condebug -> left4dead2\console.log): after "Players: 1" it brings the
        // game to the front and presses F9; "Players: 2" / a split screen connection means done.
        // Runs again after every map (re)start, e.g. F8 or a new campaign. AutoAddPlayer2=no turns it off.
        string conLog; long conPos = -1; bool joinPending; DateTime joinDue; int joinTries;
        readonly SortedSet<string> mountedAddons = new SortedSet<string>(StringComparer.OrdinalIgnoreCase); bool addonsLogged;

        void PollConsole(IntPtr h)
        {
            if (conLog == null) return;
            try
            {
                if (!File.Exists(conLog)) { conPos = 0; return; }
                string text;
                using (var f = new FileStream(conLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (conPos < 0 || conPos > f.Length) conPos = conPos < 0 ? f.Length : 0;   // skip old runs; restart if truncated
                    if (f.Length == conPos) text = "";
                    else { f.Position = conPos; var buf = new byte[f.Length - conPos]; int n = f.Read(buf, 0, buf.Length); conPos += n; text = Encoding.UTF8.GetString(buf, 0, n); }
                }
                foreach (var line in text.Split('\n'))
                {
                    string t = line.Trim();
                    if (t.EndsWith(".vpk", StringComparison.OrdinalIgnoreCase) && t.IndexOf("\\addons\\", StringComparison.OrdinalIgnoreCase) >= 0)
                        mountedAddons.Add(t.Substring(t.IndexOf("\\addons\\", StringComparison.OrdinalIgnoreCase) + 8));
                    // "Players: N" is printed when this PC's player(s) arrive on a map. 1 = player 2 is
                    // missing. 2 or more = both local players (plus anyone who joined over the LAN and
                    // was carried over to the new map) - nothing to do.
                    var mm = Regex.Match(t, @"^Map: (\S+)");
                    if (mm.Success) currentMap = mm.Groups[1].Value;
                    var pm = Regex.Match(line, @"^Players: (\d+) ");
                    if (pm.Success && !addonsLogged)
                    {
                        addonsLogged = true;
                        Log("Add-ons mounted by the game: " + (mountedAddons.Count == 0 ? "none" : mountedAddons.Count + " (" + string.Join(", ", mountedAddons.ToArray()) + ")"));
                    }
                    if (pm.Success) inMap = true;
                    else if (t.StartsWith("Dropped ") && t.Contains(" from server")) inMap = false;
                    if (pm.Success && pm.Groups[1].Value == "1") { joinPending = true; joinTries = 0; joinDue = DateTime.Now.AddSeconds(6); Log("Map loaded with 1 player; adding player 2 shortly."); }
                    else if (pm.Success || line.Contains("Processing Split Screen connection packet")) { if (joinPending) Log("Player 2 joined."); joinPending = false; }
                    // Both local players are on the map: hook the finale and print the LAN connect line
                    // a few seconds later, when the map's own console output has settled.
                    if (pm.Success && pm.Groups[1].Value != "1") afterJoinDue = DateTime.Now.AddSeconds(12);
                }
            }
            catch (IOException) { }
            if (!joinPending || DateTime.Now < joinDue || h == IntPtr.Zero) return;
            if (joinTries >= 4) { joinPending = false; Log("Couldn't add player 2 automatically; press F9 in the game."); return; }
            joinTries++;
            joinDue = DateTime.Now.AddSeconds(20);   // retry if nothing happened (e.g. still loading, or not in focus)
            if (PressKey(h, 0x43)) Log("Pressed F9 (add player 2), try " + joinTries);
            else Log("Game window isn't in front; will retry adding player 2.");
        }

        // ---- remote console (GameConsole.cs) -----------------------------------------------
        bool inMap; DateTime afterJoinDue = DateTime.MaxValue, kbCheckDue, nextDue;
        volatile string finaleMap; volatile bool kbWrong; Campaign nextCampaign; int kbFixes;

        void OnConsoleLine(string line)   // background thread
        {
            if (line.StartsWith("[l4d2dual] FINALE_WIN")) finaleMap = line.Substring(21).Trim();
            else if (line.StartsWith("[l4d2dual] KB_WRONG")) kbWrong = true;
            else if (line.StartsWith("[l4d2dual] SURVIVORS ")) survLines.Enqueue(line.Substring(21).Trim());
        }

        // ---- survivor picks (SurvivorPick) ---------------------------------------------------
        // At the same moment as the other host commands (about 12 s after both local players are on a map) the
        // launcher runs l4d2dual_survivors.nut as the host. The script only works out what's needed and prints it:
        //   OK <kb> <pad>                     both players already have their picks (e.g. after a chapter change)
        //   PLAN pad:Nick kb:Coach pad:Ellis  takeovers, in order (a swap goes through a spare bot)
        //   SKIP <why>                        a pick is held by another human, e.g. a LAN player
        //   WAIT                              a local player isn't on the server yet
        // Each step is the game's own "sb_takecontrol <survivor>" (a cheat command; sessions run with sv_cheats 1)
        // sent AS that player: the keyboard player's plainly (remote-console commands run as the keyboard's slot),
        // the controller player's with cmd1 (cmd2 with KeyboardSide=first). The game swaps the two over itself,
        // inventory included, and names the bot that takes the old survivor. Tested 2026-11-29: both players
        // switched, idle or not, and nobody dropped out of splitscreen. The game keeps survivors through chapter
        // changes, but after a changelevel (auto-continue) the second splitscreen player gets the first free bot,
        // so this runs on every map. A pick is an index 0-3, so Coach becomes Louis on an L4D1 campaign and back.
        readonly System.Collections.Concurrent.ConcurrentQueue<string> survLines = new System.Collections.Concurrent.ConcurrentQueue<string>();
        readonly Queue<string> survSteps = new Queue<string>();
        DateTime survStepDue = DateTime.MaxValue, survCheckDue = DateTime.MaxValue, survReplyDue = DateTime.MaxValue;
        int survChecks, survTakeovers; bool survBusy;

        void StartSurvivors(DateTime now)
        {
            string ignore; while (survLines.TryDequeue(out ignore)) { }
            survSteps.Clear(); survChecks = 0; survTakeovers = 0; survBusy = true;
            survStepDue = survCheckDue = DateTime.MaxValue;
            Host("script_execute l4d2dual_survivors");
            survReplyDue = now.AddSeconds(5);
        }

        void SurvivorTick(DateTime now)
        {
            string line;
            while (survLines.TryDequeue(out line))
            {
                if (!survBusy) continue;
                survReplyDue = DateTime.MaxValue;
                var w = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (w[0] == "OK" && w.Length >= 3)
                {
                    Log("Survivors on " + currentMap + ": keyboard player " + w[1] + ", controller player " + w[2] +
                        (survTakeovers == 0 ? " (already)" : " (" + survTakeovers + " takeover" + (survTakeovers == 1 ? "" : "s") + ")"));
                    survBusy = false;
                }
                else if (w[0] == "PLAN")
                {
                    if (survChecks >= 3) { Log("Survivors: still not right after 3 tries on " + currentMap + "; leaving it (" + line + ")"); survBusy = false; continue; }
                    for (int i = 1; i < w.Length; i++) survSteps.Enqueue(w[i]);
                    survStepDue = now;
                    Log("Survivors on " + currentMap + ": " + string.Join(", ", w.Skip(1).ToArray()));
                }
                else if (w[0] == "SKIP")
                {
                    Log("Survivors: " + line.Substring(5));
                    if (survSteps.Count == 0) survBusy = false;
                }
                else if (w[0] == "WAIT")
                {
                    if (survChecks < 4) survCheckDue = now.AddSeconds(3);
                    else { Log("Survivors: a local player never showed up on " + currentMap + "; picks not applied."); survBusy = false; }
                }
            }
            if (survSteps.Count > 0 && now >= survStepDue)
            {
                string st = survSteps.Dequeue();
                int c = st.IndexOf(':');
                if (c > 0)
                {
                    string cmd = "sb_takecontrol " + st.Substring(c + 1);
                    if (st.Substring(0, c) == "kb") con.Send(cmd);
                    else con.Send((kbFirst ? "cmd2 " : "cmd1 ") + cmd);
                    survTakeovers++;
                }
                survStepDue = now.AddSeconds(1.2);
                if (survSteps.Count == 0) survCheckDue = now.AddSeconds(1.5);
            }
            if (now >= survCheckDue)
            {
                survCheckDue = DateTime.MaxValue; survChecks++;
                Host("script_execute l4d2dual_survivors");
                survReplyDue = now.AddSeconds(5);
            }
            if (now >= survReplyDue)
            {
                survReplyDue = DateTime.MaxValue; survBusy = false;
                Log("Survivors: no answer from the game script l4d2dual_survivors.nut on " + currentMap + ".");
            }
        }

        int chatPage; DateTime chatDue;
        string currentMap, catCampaign; DateTime catDue = DateTime.MaxValue; static readonly Random rng = new Random();

        // Left 4 Meow (CatsPerCampaign=yes): when a new campaign starts (or the session's first map), both
        // local players get a cat with a random look, kept until the campaign ends. Uses the mod's own chat
        // commands, said as each player: !cat (the host gets one automatically) and !catlook N (1-10;
        // the mod remembers the look, so it stays the same on the campaign's later maps).
        void CatTick(DateTime now)
        {
            if (now < catDue) return;
            catDue = DateTime.MaxValue;
            int a = rng.Next(1, 11), b = rng.Next(1, 11);
            Host("say !catlook " + a);
            con.Send("cmd2 say !cat");
            con.Send("cmd2 say !catlook " + b);
            Log("Cats for " + catCampaign + ": player 1 look " + a + ", player 2 look " + b);
        }

        // Console commands from the remote console run as whichever splitscreen player the keyboard
        // belongs to (player 2 here), and the game takes server commands (script, changelevel, sv_cheats)
        // only from the host, player 1: such commands silently did nothing (found 2026-11-28). "cmd1"
        // runs them as player 1.
        void Host(string command) { con.Send("cmd1 " + command); }

        void ConsoleTick()
        {
            if (con == null || !con.Connected) return;
            var now = DateTime.Now;
            CatTick(now);
            if (now >= afterJoinDue)
            {
                afterJoinDue = DateTime.MaxValue;
                if (autoNext) Host("script_execute l4d2dual_launcher");
                // Keyboard binds again on every map: the game's controller setup can wipe them ("unbindall").
                Host("exec l4d2dual_keys");
                var camp = currentMap == null ? null : Campaigns.Find(currentMap);
                string cid = camp != null ? camp.Id : currentMap;
                if (cid != null && cid != catCampaign && !Get("CatsPerCampaign", "yes").Equals("no", StringComparison.OrdinalIgnoreCase))
                { catCampaign = cid; catDue = now.AddSeconds(3); }
                if (survivors) StartSurvivors(now);
                chatPage = 1; chatDue = now;
            }
            if (survivors) SurvivorTick(now);
            // Per-level chat printout, a page every 9 seconds; then the connect line for LAN players,
            // last in the console and on its own line, easy to copy and send (so it waits for the survivor picks).
            if (chatPage > 0 && now >= chatDue)
            {
                if (chatPage <= ChatPages) { Host("script_execute l4d2dual_chatinfo" + chatPage); chatPage++; chatDue = now.AddSeconds(9); }
                else if (!survBusy)
                {
                    chatPage = 0;
                    if (lanIp != null) { con.Send("echo \" \""); con.Send("echo \"connect " + lanIp + "\""); }
                }
            }
            // Auto-continue: a few seconds after the finale is won (the stats/credits start), change
            // level to the next campaign's first map. changelevel keeps both local players (and LAN
            // players) on the server, so nobody has to rejoin.
            string fm = finaleMap;
            if (fm != null)
            {
                finaleMap = null;
                var c = Campaigns.Find(fm);
                if (c != null && nextCampaign == null)
                {
                    nextCampaign = Campaigns.All[(Array.IndexOf(Campaigns.All, c) + 1) % Campaigns.All.Length];
                    nextDue = now.AddSeconds(12);
                    con.Send("echo \"[l4d2dual] " + c.Name + " complete. Next campaign: " + nextCampaign.Name + " (" + nextCampaign.Maps[0] + ") in 12 seconds\"");
                    Log("Finale won on " + fm + "; continuing with " + nextCampaign.Id + " (" + nextCampaign.Maps[0] + ")");
                }
            }
            if (nextCampaign != null && now >= nextDue)
            {
                Host("changelevel " + nextCampaign.Maps[0]);
                SetIni("LastCampaign", nextCampaign.Id);
                nextCampaign = null;
            }
            // Safety net for KeyboardSide=second: the keyboard belongs to player 2 (in_forceuser 1).
            // L4D2 sets in_forceuser to the controller's player whenever it runs a Steam Input game
            // action; with the launcher's Switch Pro layout there are none, but if Steam ever applies
            // another layout this puts the keyboard back within about a quarter second. The check is silent.
            if (!kbFirst && inMap && now >= kbCheckDue)
            {
                kbCheckDue = now.AddMilliseconds(240);
                // NOT as player 1 (cmd1): switching the command's player releases held keys, so 4 times a second it
                // stopped the keyboard player moving and shooting. Sent plainly, it runs as the keyboard's player:
                // the host-only "script" is ignored while the keyboard is right (player 2) and runs exactly when
                // it has jumped to player 1, which is when it must report.
                con.Send("script if (Convars.GetFloat(\"in_forceuser\") != 1) printl(\"[l4d2dual] KB_WRONG\")");
            }
            if (kbWrong)
            {
                kbWrong = false;
                con.Send("sv_cheats 1"); con.Send("in_forceuser 1");
                kbFixes++;
                if (kbFixes == 1 || kbFixes % 25 == 0)
                    Log("The keyboard had jumped to the controller's player; put back (" + kbFixes + " time" + (kbFixes == 1 ? "" : "s") + "). Check that Steam uses the \"L4D2 Splitscreen P2\" Switch Pro layout for L4D2.");
            }
        }

        // Brings the game window to the front and presses one key (scan code) in it.
        static bool PressKey(IntPtr h, ushort scan)
        {
            for (int i = 0; i < 15 && GetForegroundWindow() != h; i++)
            {
                keybd_event(0x12, 0, 0, IntPtr.Zero); SetForegroundWindow(h); keybd_event(0x12, 0, 2, IntPtr.Zero);   // Alt tap lets a background app switch focus
                Thread.Sleep(80);
            }
            if (GetForegroundWindow() != h) return false;
            var inp = new INPUT[2];
            inp[0].type = 1; inp[0].k.wScan = scan; inp[0].k.dwFlags = 0x0008;            // KEYEVENTF_SCANCODE
            inp[1] = inp[0]; inp[1].k.dwFlags = 0x0008 | 0x0002;                           // + KEYEVENTF_KEYUP
            SendInput(1, new[] { inp[0] }, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(60);
            SendInput(1, new[] { inp[1] }, Marshal.SizeOf(typeof(INPUT)));
            return true;
        }

        void SlowTick()
        {
            if (gp.HasExited) { ctx.ExitThread(); return; }
            if (conLog != null) PollConsole(FindGameWindow(gp.Id));
            ConsoleTick();
            IntPtr h = FindGameWindow(gp.Id);
            if (h == IntPtr.Zero) return;
            RECT r; GetWindowRect(h, out r);
            if (r.Left != rx || r.Top != ry || r.Right - r.Left != rw || r.Bottom - r.Top != rh)
            {
                int st = GetWindowLong(h, -16);
                SetWindowLong(h, -16, st & ~0x00C00000 & ~0x00040000);
                SetWindowPos(h, IntPtr.Zero, rx, ry, rw, rh, 0x0020 | 0x0004 | 0x0010);
                Log(string.Format("Placed window (was {0},{1} {2}x{3})", r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
            }
            if (mode == "single") return;

            if (p2 == null)
            {
                p2 = Overlay.Create(ctrl.X, ctrl.Y, ctrl.W, ctrl.H, false);
                Log("Player 2 panel on " + ctrl.Device);
            }
            if (mode == "virtual" && p1 == null)
            {
                p1 = Overlay.Create(kb.X, kb.Y, kb.W, kb.H, false);
                ShowWindow(p1.Handle, 0); p1Visible = false;
                cur = new CursorWin();
                Log("Player 1 panel on " + kb.Device);
            }
            if (mode == "compact" && blind == null && !Get("HidePlayer2OnKeyboardScreen", "yes").Equals("no", StringComparison.OrdinalIgnoreCase))
            {
                RECT b = Half(false);
                blind = Overlay.Create(rx + b.Left, ry + b.Top, b.Right - b.Left, b.Bottom - b.Top, true);
                Log("Blind over player 2's half on " + kb.Device);
            }

            if (game != h)
            {
                if (thumb1 != IntPtr.Zero) { DwmUnregisterThumbnail(thumb1); thumb1 = IntPtr.Zero; }
                if (thumb2 != IntPtr.Zero) { DwmUnregisterThumbnail(thumb2); thumb2 = IntPtr.Zero; }
                int hr2 = DwmRegisterThumbnail(p2.Handle, h, out thumb2);
                int hr1 = p1 == null ? 0 : DwmRegisterThumbnail(p1.Handle, h, out thumb1);
                Log("DWM thumbnails hr=0x" + hr1.ToString("X") + "/0x" + hr2.ToString("X"));
                game = h;
            }

            // Player 2 -> CRT output, fitted (inside the overscan-safe area).
            RECT s2 = Half(false), d2 = Fit(s2, ctrl, letterbox, true);
            UpdateThumb(thumb2, s2, d2);
            // Thicker crosshair over the CRT picture (virtual mode: the game's view is captured from
            // the hidden game display, where nothing covers it).
            if (mode == "virtual" && cross == null && crossCfg != null)
            {
                cross = new CrtCrosshair(crossCfg.Color, crossCfg.Alpha, crossCfg.GameThickness, crossCfg.Thickness, crossCfg.Dynamic);
                var unused = cross.Handle;
                cross.Start();
                Log(string.Format("CRT crosshair: {0} px lines (game: {1} px, colour {2},{3},{4}, alpha {5})", crossCfg.Thickness,
                    crossCfg.GameThickness, crossCfg.Color.R, crossCfg.Color.G, crossCfg.Color.B, crossCfg.Alpha));
            }
            if (cross != null)
                cross.SetGeometry(rx + (s2.Left + s2.Right) / 2, ry + (s2.Top + s2.Bottom) / 2, s2.Right - s2.Left, s2.Bottom - s2.Top,
                    new System.Drawing.Rectangle(ctrl.X + d2.Left, ctrl.Y + d2.Top, d2.Right - d2.Left, d2.Bottom - d2.Top));
            // Keyboard player -> desktop monitor: as large as fits without distortion (1:1 for 1920x1080).
            // While a menu/console is open (pointer visible) the whole game window is shown instead,
            // because L4D2 draws its menus across the full window, not inside one player's half.
            p1Src = menuView ? Whole() : Half(true);
            p1Dest = Fit(p1Src, kb, true, false);
            if (thumb1 != IntPtr.Zero) UpdateThumb(thumb1, p1Src, p1Dest);

            SetWindowPos(p2.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            if (cross != null) cross.Raise();
            if (blind != null) SetWindowPos(blind.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }

        // Ctrl+Alt+arrows / PageUp / PageDown / Home: tune the CRT picture live (for TV overscan).
        // Up/Down/Left/Right move it 1% (once it touches an edge, that edge moves in instead),
        // PageDown shrinks / PageUp grows it 1% on every side, Home resets. Saved to splitscreen.ini.
        void AdjustCrtPicture(Keys k)
        {
            // Ctrl+Alt+Plus / Minus: CRT crosshair thickness (0 = off, only the game's own crosshair).
            if (k == Keys.Oemplus || k == Keys.Add || k == Keys.OemMinus || k == Keys.Subtract)
            {
                if (cross == null) return;
                cross.Thickness += k == Keys.Oemplus || k == Keys.Add ? 1 : -1;
                SetIni("CrtCrosshairThickness", cross.Thickness.ToString());
                Log("CRT crosshair thickness now " + cross.Thickness + (cross.Thickness == 0 ? " (off: the game's own crosshair only)" : " px"));
                return;
            }
            double l = Pct("OverscanLeft") * 100, r = Pct("OverscanRight") * 100, t = Pct("OverscanTop") * 100, b = Pct("OverscanBottom") * 100;
            switch (k)
            {
                case Keys.Up:    if (t >= 1) t -= 1; b += 1; break;
                case Keys.Down:  if (b >= 1) b -= 1; t += 1; break;
                case Keys.Left:  if (l >= 1) l -= 1; r += 1; break;
                case Keys.Right: if (r >= 1) r -= 1; l += 1; break;
                case Keys.PageDown: l += 1; r += 1; t += 1; b += 1; break;
                case Keys.PageUp: l = Math.Max(0, l - 1); r = Math.Max(0, r - 1); t = Math.Max(0, t - 1); b = Math.Max(0, b - 1); break;
                case Keys.Home: l = r = t = b = 0; break;
            }
            Func<double, string> f = v => Math.Max(0, Math.Min(25, Math.Round(v))).ToString(System.Globalization.CultureInfo.InvariantCulture);
            SetIni("OverscanLeft", f(l)); SetIni("OverscanRight", f(r)); SetIni("OverscanTop", f(t)); SetIni("OverscanBottom", f(b));
            Log(string.Format("CRT picture margins now L{0} R{1} T{2} B{3} %", f(l), f(r), f(t), f(b)));
            SlowTick();
        }

        // Destination rectangle (panel client coords) for a source rectangle on monitor m.
        // Optional overscan margins (percent of each edge) keep the picture inside what a CRT shows.
        static RECT Fit(RECT src, Mon m, bool keepAspect, bool overscan)
        {
            double ol = 0, or = 0, ot = 0, ob = 0;
            if (overscan)
            {
                ol = Pct("OverscanLeft"); or = Pct("OverscanRight"); ot = Pct("OverscanTop"); ob = Pct("OverscanBottom");
            }
            int ax = (int)Math.Round(m.W * ol), ay = (int)Math.Round(m.H * ot);
            int aw = m.W - ax - (int)Math.Round(m.W * or), ah = m.H - ay - (int)Math.Round(m.H * ob);
            int sw = src.Right - src.Left, sh = src.Bottom - src.Top, dw = aw, dh = ah;
            if (keepAspect)
            {
                double sc = Math.Min((double)aw / sw, (double)ah / sh);
                dw = (int)Math.Round(sw * sc); dh = (int)Math.Round(sh * sc);
            }
            int dx = ax + (aw - dw) / 2, dy = ay + (ah - dh) / 2;
            return new RECT { Left = dx, Top = dy, Right = dx + dw, Bottom = dy + dh };
        }
        static double Pct(string key)
        {
            double v; return double.TryParse(Get(key, "0"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? Math.Max(0, Math.Min(v, 25)) / 100.0 : 0;
        }

        static void UpdateThumb(IntPtr t, RECT src, RECT dst)
        {
            if (t == IntPtr.Zero) return;
            var p = new DWM_THUMBNAIL_PROPERTIES();
            p.dwFlags = 0x1 | 0x2 | 0x4 | 0x8 | 0x10;
            p.rcSource = src; p.rcDestination = dst; p.opacity = 255; p.fVisible = true; p.fSourceClientAreaOnly = true;
            DwmUpdateThumbnailProperties(t, ref p);
        }

        // Virtual mode: the real game window is on an invisible display, so while the game has focus
        // the desktop monitor shows player 1's half, the mouse is kept inside player 1's half, and a
        // copy of the pointer is drawn on the desktop monitor so menus can be clicked.
        void FastTick()
        {
            if (p1 == null || game == IntPtr.Zero) return;
            bool focused = GetForegroundWindow() == game;
            if (focused != p1Visible)
            {
                if (focused) { ShowWindow(p1.Handle, 4); SetWindowPos(p1.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }
                else ShowWindow(p1.Handle, 0);
                p1Visible = focused;
            }
            var ci = new CURSORINFO(); ci.cbSize = Marshal.SizeOf(typeof(CURSORINFO));
            GetCursorInfo(ref ci);
            bool showing = (ci.flags & 1) != 0;
            bool wantMenu = focused && showing && menuFull;
            if (wantMenu != menuView)
            {
                menuView = wantMenu;
                p1Src = menuView ? Whole() : Half(true);
                p1Dest = Fit(p1Src, kb, true, false);
                if (thumb1 != IntPtr.Zero) UpdateThumb(thumb1, p1Src, p1Dest);
            }
            if (focused && showing)
            {
                RECT h1 = p1Src;
                var clip = new RECT { Left = rx + h1.Left, Top = ry + h1.Top, Right = rx + h1.Right, Bottom = ry + h1.Bottom };
                ClipCursor(ref clip); clipping = true;
                if (ci.hCursor != cursorShape) { cursorShape = ci.hCursor; cur.SetShape(ci.hCursor); }
                double sx = (double)(p1Dest.Right - p1Dest.Left) / (h1.Right - h1.Left);
                double sy = (double)(p1Dest.Bottom - p1Dest.Top) / (h1.Bottom - h1.Top);
                cur.MoveTo(kb.X + p1Dest.Left + (int)((ci.ptScreenPos.X - rx - h1.Left) * sx),
                           kb.Y + p1Dest.Top + (int)((ci.ptScreenPos.Y - ry - h1.Top) * sy));
            }
            else
            {
                if (clipping) { ClipCursor(IntPtr.Zero); clipping = false; }
                cur.Hide2();
            }
        }
    }

    // ------------------------------------------------------------------ SudoVDA virtual display
    // Talks to Apollo's SudoVDA driver (protocol 0.2). The driver removes our display by itself if
    // we stop pinging it for 3 seconds, so a crash can never leave an invisible monitor behind.
    class SudoVda : IDisposable
    {
        const string DevicePath = @"\\?\ROOT#DISPLAY#0000#{e5bcc234-1e0c-418a-a0d4-ef8b7501414d}";
        static readonly Guid MonitorGuid = new Guid("4c34d2a1-5e7b-4f3a-9a11-2d4b1c0e5f01");
        SafeFileHandle h; System.Threading.Timer ping; bool added;
        readonly object gate = new object();

        public static SudoVda Open()
        {
            var hh = CreateFile(DevicePath, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (hh.IsInvalid) { Log("SudoVDA not available (error " + Marshal.GetLastWin32Error() + ")"); return null; }
            return new SudoVda { h = hh };
        }

        bool Io(uint fn, byte[] inb, byte[] outb)
        {
            lock (gate)
            {
                if (h == null || h.IsClosed) return false;
                int ret;
                return DeviceIoControl(h, (0x22u << 16) | (fn << 2), inb, inb == null ? 0 : inb.Length, outb, outb == null ? 0 : outb.Length, out ret, IntPtr.Zero);
            }
        }

        public Mon Create(int w, int hgt, int hz, List<Mon> before)
        {
            Io(0x801, MonitorGuid.ToByteArray(), null); // drop a leftover from a previous run, if any
            var b = new byte[56];
            BitConverter.GetBytes((uint)w).CopyTo(b, 0);
            BitConverter.GetBytes((uint)hgt).CopyTo(b, 4);
            BitConverter.GetBytes((uint)hz).CopyTo(b, 8);
            MonitorGuid.ToByteArray().CopyTo(b, 12);
            Encoding.ASCII.GetBytes("L4D2 Split").CopyTo(b, 28);
            Encoding.ASCII.GetBytes("L4D2SS01").CopyTo(b, 42);
            if (!Io(0x800, b, new byte[12])) { Log("SudoVDA add failed (error " + Marshal.GetLastWin32Error() + ")"); return null; }
            added = true;
            ping = new System.Threading.Timer(_ => Io(0x888, null, null), null, 0, 1000);
            // Windows may bring the display back at the size it last had, so accept any new virtual
            // monitor here; the caller sets the size.
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 10)
            {
                Thread.Sleep(250);
                var m = Monitors().FirstOrDefault(x => x.IsVirtual && !before.Any(o => o.Device == x.Device));
                if (m != null) { Thread.Sleep(1500); return ByDevice(Monitors(), m.Device) ?? m; }
            }
            Log("Virtual display never appeared.");
            return null;
        }

        public void Dispose()
        {
            if (ping != null) { ping.Dispose(); ping = null; }
            if (added) { Io(0x801, MonitorGuid.ToByteArray(), null); added = false; }
            lock (gate) { if (h != null) { h.Dispose(); h = null; } }
        }
    }

    // Stage a monitor position change (applied by ApplyDisplayChanges); saved for this monitor combination.
    static bool SetMonitorPos(string device, int x, int y, int w = 0, int h = 0, bool primary = false, int hz = 0)
    {
        var dm = new DEVMODE(); dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
        if (!EnumDisplaySettings(device, -1, ref dm)) return false;
        dm.dmPositionX = x; dm.dmPositionY = y; dm.dmFields = 0x20; // DM_POSITION
        if (w > 0) { dm.dmPelsWidth = w; dm.dmPelsHeight = h; dm.dmFields |= 0x80000 | 0x100000; } // DM_PELSWIDTH|DM_PELSHEIGHT
        if (hz > 0) { dm.dmDisplayFrequency = hz; dm.dmFields |= 0x400000; }                       // DM_DISPLAYFREQUENCY
        int r = ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, 0x01 | 0x10000000 | (primary ? 0x10 : 0), IntPtr.Zero); // UPDATEREGISTRY|NORESET[|SET_PRIMARY]
        Log("SetMonitorPos " + device + " -> " + x + "," + y + (w > 0 ? " " + w + "x" + h : "") + (hz > 0 ? " @" + hz + " Hz" : "") + (primary ? " (main display)" : "") + " result " + r);
        return r == 0;
    }
    static void ApplyDisplayChanges() { ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero); }

    // ---- display setup via Windows' display-configuration API (QueryDisplayConfig / SetDisplayConfig).
    // A snapshot holds every active screen's path and modes: desktop size and position, the signal sent
    // to the screen (e.g. the CRT box gets 1280x720 59.94 Hz while its desktop is 1176x664, centred),
    // scaling and refresh rate. The main display is the one at 0,0.
    class DisplaySnapshot { public byte[] Paths, Modes; public uint PathCount, ModeCount; }
    const int PathSize = 72, ModeSize = 64;

    static DisplaySnapshot QueryDisplays()
    {
        try
        {
            uint np, nm;
            if (GetDisplayConfigBufferSizes(2, out np, out nm) != 0) return null;           // QDC_ONLY_ACTIVE_PATHS
            var s = new DisplaySnapshot { Paths = new byte[np * PathSize], Modes = new byte[nm * ModeSize] };
            if (QueryDisplayConfig(2, ref np, s.Paths, ref nm, s.Modes, IntPtr.Zero) != 0) return null;
            s.PathCount = np; s.ModeCount = nm;
            return s;
        }
        catch { return null; }
    }

    static int ApplyDisplays(DisplaySnapshot s)
    {
        // SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_SAVE_TO_DATABASE | SDC_ALLOW_CHANGES
        return SetDisplayConfig(s.PathCount, s.Paths, s.ModeCount, s.Modes, 0x80 | 0x20 | 0x200 | 0x400);
    }

    // The screen a path drives: graphics adapter + output.
    static string TargetKey(byte[] p, int i) { int o = i * PathSize; return BitConverter.ToUInt32(p, o + 20) + ":" + BitConverter.ToInt32(p, o + 24) + ":" + BitConverter.ToUInt32(p, o + 28); }

    static string SourceName(byte[] p, int i)
    {
        int o = i * PathSize;
        var n = new byte[84];
        BitConverter.GetBytes(1).CopyTo(n, 0); BitConverter.GetBytes(84).CopyTo(n, 4);   // DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME
        Buffer.BlockCopy(p, o, n, 8, 12);                                                // adapter id + source id
        return DisplayConfigGetDeviceInfo(n) == 0 ? Encoding.Unicode.GetString(n, 20, 64).TrimEnd('\0') : "";
    }

    // Current setup with every real screen copied from 'before' and the virtual display parked at
    // parkX,parkY (vw x vh); applied and saved as the layout for this combination of screens.
    static bool KeepRealScreens(DisplaySnapshot before, string vdaDevice, int parkX, int parkY, int vw, int vh)
    {
        try
        {
            var now = QueryDisplays();
            if (now == null || before == null) return false;
            for (int i = 0; i < now.PathCount; i++)
            {
                int o = i * PathSize;
                uint sIdx = BitConverter.ToUInt32(now.Paths, o + 12), tIdx = BitConverter.ToUInt32(now.Paths, o + 32);
                int j = -1;
                for (int k = 0; k < before.PathCount && j < 0; k++) if (TargetKey(before.Paths, k) == TargetKey(now.Paths, i)) j = k;
                if (j >= 0)
                {
                    int ob = j * PathSize;
                    uint bs = BitConverter.ToUInt32(before.Paths, ob + 12), bt = BitConverter.ToUInt32(before.Paths, ob + 32);
                    if (sIdx < now.ModeCount && bs < before.ModeCount)      // desktop size, pixel format, position
                        Buffer.BlockCopy(before.Modes, (int)bs * ModeSize + 16, now.Modes, (int)sIdx * ModeSize + 16, 20);
                    if (tIdx < now.ModeCount && bt < before.ModeCount)      // the signal sent to the screen
                        Buffer.BlockCopy(before.Modes, (int)bt * ModeSize + 16, now.Modes, (int)tIdx * ModeSize + 16, 48);
                    Buffer.BlockCopy(before.Paths, ob + 40, now.Paths, o + 40, 20);   // rotation, scaling, refresh rate, scan order
                }
                else if (sIdx < now.ModeCount && SourceName(now.Paths, i).Equals(vdaDevice, StringComparison.OrdinalIgnoreCase))
                {
                    int mo = (int)sIdx * ModeSize + 16;
                    bool resize = BitConverter.ToInt32(now.Modes, mo) != vw || BitConverter.ToInt32(now.Modes, mo + 4) != vh;
                    BitConverter.GetBytes(vw).CopyTo(now.Modes, mo); BitConverter.GetBytes(vh).CopyTo(now.Modes, mo + 4);
                    BitConverter.GetBytes(parkX).CopyTo(now.Modes, mo + 12); BitConverter.GetBytes(parkY).CopyTo(now.Modes, mo + 16);
                    if (resize) BitConverter.GetBytes(0xFFFFFFFFu).CopyTo(now.Paths, o + 32);   // let Windows pick the signal
                }
            }
            int r = ApplyDisplays(now);
            Log("Real screens put back as recorded, virtual display at " + parkX + "," + parkY + ": result " + r);
            return r == 0;
        }
        catch (Exception ex) { Log("Display setup change failed: " + ex.Message); return false; }
    }

    // D3D9 adapter ordinal for a monitor, so the game can be told "-adapter N".
    delegate uint D3DGetAdapterCount(IntPtr self);
    delegate IntPtr D3DGetAdapterMonitor(IntPtr self, uint adapter);
    delegate uint D3DRelease(IntPtr self);
    static int D3D9AdapterFor(Mon m)
    {
        IntPtr hmon = MonitorFromPoint(new POINT { X = m.X + m.W / 2, Y = m.Y + m.H / 2 }, 0);
        IntPtr d3d = Direct3DCreate9(32);
        if (d3d == IntPtr.Zero) return -1;
        IntPtr vt = Marshal.ReadIntPtr(d3d);
        try
        {
            var count = (D3DGetAdapterCount)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt, 4 * IntPtr.Size), typeof(D3DGetAdapterCount));
            var mon = (D3DGetAdapterMonitor)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt, 15 * IntPtr.Size), typeof(D3DGetAdapterMonitor));
            uint n = count(d3d);
            for (uint i = 0; i < n; i++) if (mon(d3d, i) == hmon) return (int)i;
            return -1;
        }
        finally
        {
            ((D3DRelease)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt, 2 * IntPtr.Size), typeof(D3DRelease)))(d3d);
        }
    }

    // ------------------------------------------------------------------ overlay windows
    // Borderless always-on-top panel that never takes focus.
    class Overlay : Form
    {
        readonly bool clickThrough;
        Overlay(bool clickThrough)
        {
            this.clickThrough = clickThrough;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; BackColor = System.Drawing.Color.Black;
            Text = "L4D2 Splitscreen panel";
        }
        public static Overlay Create(int x, int y, int w, int h, bool clickThrough)
        {
            var o = new Overlay(clickThrough);
            o.Show();
            if (clickThrough) SetLayeredWindowAttributes(o.Handle, 0, 255, 2);
            SetWindowPos(o.Handle, new IntPtr(-1), x, y, w, h, 0x0010 | 0x0040);
            return o;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080;                   // NOACTIVATE | TOOLWINDOW
                if (clickThrough) cp.ExStyle |= 0x00080000 | 0x00000020; // LAYERED | TRANSPARENT
                return cp;
            }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0021) { m.Result = new IntPtr(3); return; } // WM_MOUSEACTIVATE -> MA_NOACTIVATE
            base.WndProc(ref m);
        }
    }

    // Click-through window that draws a copy of the mouse pointer on the desktop monitor.
    class CursorWin : Form
    {
        IntPtr shape; int hotX, hotY; bool shown;
        public CursorWin()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = System.Drawing.Color.FromArgb(255, 0, 255); TransparencyKey = BackColor;
            Width = 64; Height = 64; Text = "L4D2 Splitscreen pointer";
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00080000 | 0x00000020; return cp; }
        }
        public void SetShape(IntPtr c)
        {
            shape = c; hotX = 0; hotY = 0;
            ICONINFO ii;
            if (c != IntPtr.Zero && GetIconInfo(c, out ii))
            {
                hotX = ii.xHotspot; hotY = ii.yHotspot;
                if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
            }
            Invalidate();
        }
        public void MoveTo(int x, int y)
        {
            SetWindowPos(Handle, new IntPtr(-1), x - hotX, y - hotY, 64, 64, 0x0010 | (shown ? 0 : 0x0040));
            shown = true;
        }
        public void Hide2() { if (shown) { ShowWindow(Handle, 0); shown = false; } }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (shape == IntPtr.Zero) return;
            IntPtr hdc = e.Graphics.GetHdc();
            DrawIconEx(hdc, 0, 0, shape, 0, 0, 0, IntPtr.Zero, 3);
            e.Graphics.ReleaseHdc(hdc);
        }
    }

    // ------------------------------------------------------------------ steam login
    static int SteamActiveUser()
    {
        object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", 0);
        return v is int ? (int)v : 0;
    }

    static bool WaitForSteamLogin(string steamExe)
    {
        if (Process.GetProcessesByName("steam").Length > 0 && SteamActiveUser() != 0) return true;
        if (Process.GetProcessesByName("steam").Length == 0) { Log("Starting Steam"); Process.Start(steamExe); }
        Log("Waiting for Steam sign-in...");
        var note = new Form { Text = AppTitle, Width = 460, Height = 130, StartPosition = FormStartPosition.CenterScreen,
            TopMost = true, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false };
        note.Controls.Add(new Label { Text = "Waiting for Steam to finish signing in...\nSign in to Steam if it asks; the game starts automatically.\n(Close this box to cancel.)",
            Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleCenter });
        bool cancelled = false;
        note.FormClosed += (s, e) => cancelled = true;
        var sw = Stopwatch.StartNew();
        bool shown = false;
        while (sw.Elapsed.TotalMinutes < 10 && !cancelled)
        {
            if (Process.GetProcessesByName("steam").Length > 0 && SteamActiveUser() != 0) break;
            if (!shown && sw.Elapsed.TotalSeconds > 5) { note.Show(); shown = true; }
            Application.DoEvents();
            Thread.Sleep(250);
        }
        bool ok = !cancelled && SteamActiveUser() != 0;
        if (!cancelled) note.Close();
        if (ok) Thread.Sleep(5000);
        Log("Steam signed in: " + ok);
        return ok;
    }

    // ------------------------------------------------------------------ steam input
    static void InstallSteamInput(string steam, string game, string baseDir)
    {
        string src = Path.Combine(baseDir, "steam-input", "controller_switch_pro.vdf");
        if (!File.Exists(src)) return;
        string acct = SteamAccountId(game);
        if (acct == null) { Log("Steam account id not found; skipping Steam Input install."); return; }
        string dir = Path.Combine(steam, "steamapps", "common", "Steam Controller Configs", acct, "config", "550");
        string dst = Path.Combine(dir, "controller_switch_pro.vdf");
        if (File.Exists(dst))
        {
            string cur = File.ReadAllText(dst);
            if (!cur.Contains("L4D2 Splitscreen P2")) { Log("A personal Switch Pro layout for L4D2 already exists; leaving it alone: " + dst); return; }
            // Update only when this folder's copy is newer, so tweaks saved from Steam's own editor stay.
            if (cur == File.ReadAllText(src) || File.GetLastWriteTimeUtc(dst) >= File.GetLastWriteTimeUtc(src)) { Log("Steam Input layout already installed."); return; }
            File.Copy(src, dst, true);
            Log("Updated Steam Input layout -> " + dst);
            return;
        }
        Directory.CreateDirectory(dir);
        File.Copy(src, dst);
        Log("Installed Steam Input layout -> " + dst);
    }

    // Steam only uses config\550\controller_switch_pro.vdf when the config set for the controller
    // type points app 550 at it ("autosave"). Without that entry Steam silently applies L4D2's own
    // Steam Input API layout, whose button ACTIONS the game runs through code that sets
    // in_forceuser to the controller's player on every press (client.dll; found 2026-11-28), so
    // the keyboard/mouse jumped to the CRT player whenever the controller fired.
    static void AssignSteamInputLayout(string steam, string game)
    {
        try
        {
            string acct = SteamAccountId(game);
            if (acct == null) return;
            string cfgDir = Path.Combine(steam, "steamapps", "common", "Steam Controller Configs", acct, "config");
            if (!File.Exists(Path.Combine(cfgDir, "550", "controller_switch_pro.vdf"))) return;
            string set = Path.Combine(cfgDir, "configset_controller_switch_pro.vdf");
            string txt = File.Exists(set) ? File.ReadAllText(set) : "\"controller_config\"\n{\n}\n";
            var m = Regex.Match(txt, "\"550\"\\s*\\{([^}]*)\\}");
            // SteamInputLayout=game (default since 2026-11-28 evening): L4D2's own Steam Input layout. Its gyro
            // felt right; the launcher's Xbox-pad layout made gyro unresponsive (user test). Its keyboard jumps are
            // caught by the safety net. Remove an "autosave" entry this launcher added earlier.
            if (!Get("SteamInputLayout", "game").Equals("launcher", StringComparison.OrdinalIgnoreCase))
            {
                if (m.Success && m.Groups[1].Value.Contains("\"autosave\""))
                {
                    File.WriteAllText(set, txt.Remove(m.Index, m.Length).Replace("\t\n}", "}"), new UTF8Encoding(false));
                    Log("Steam Input: L4D2's own controller layout restored (Steam applies it when the controller reconnects or Steam restarts).");
                }
                else Log("Steam Input: L4D2 uses its own controller layout.");
                return;
            }
            if (m.Success)
            {
                if (m.Groups[1].Value.Contains("\"autosave\"")) { Log("Steam Input: L4D2 uses this launcher's Switch Pro layout."); return; }
                Log("Steam Input: you picked another Switch Pro layout for L4D2 in Steam (" + Regex.Replace(m.Groups[1].Value, "\\s+", " ").Trim() + "); left as is. If the keyboard jumps to the CRT player, pick the personal layout \"L4D2 Splitscreen P2\" in Steam's controller settings for L4D2.");
                return;
            }
            int end = txt.LastIndexOf('}');
            if (end < 0) return;
            string entry = "\t\"550\"\n\t{\n\t\t\"autosave\"\t\t\"1\"\n\t}\n";
            File.WriteAllText(set, txt.Substring(0, end) + entry + txt.Substring(end), new UTF8Encoding(false));
            Log("Steam Input: assigned the launcher's Switch Pro layout to L4D2 in " + set);
        }
        catch (Exception e) { Log("Steam Input layout assignment failed: " + e.Message); }
    }

    static string SteamAccountId(string game)
    {
        try
        {
            string man = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(game)), "appmanifest_550.acf");
            foreach (var line in File.ReadAllLines(man))
                if (line.Contains("\"LastOwner\""))
                    return (long.Parse(line.Split('"')[3]) - 76561197960265728L).ToString();
        }
        catch { }
        return null;
    }

    static string FindGame(string steam)
    {
        var libs = new List<string> { steam };
        string lf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(lf))
            foreach (var line in File.ReadAllLines(lf))
                if (line.Trim().StartsWith("\"path\""))
                    libs.Add(line.Split('"')[3].Replace(@"\\", @"\"));
        foreach (var l in libs)
        {
            string p = Path.Combine(l, "steamapps", "common", "Left 4 Dead 2");
            if (File.Exists(Path.Combine(p, "left4dead2.exe"))) return p;
        }
        return null;
    }

    // ------------------------------------------------------------------ restore
    static void WriteState(string path, List<string> state) { File.WriteAllLines(path, state.ToArray()); }

    static void RestoreState(string path)
    {
        if (!File.Exists(path)) return;
        foreach (var line in File.ReadAllLines(path).Reverse())
        {
            var p = line.Split('|');
            try
            {
                if (p[0] == "file" && File.Exists(p[1])) { File.Copy(p[1], p[2], true); Log("Restored " + p[2]); }
                else if (p[0] == "vpkfile") RestoreVpkFile(p);
                else if (p[0] == "delete" && File.Exists(p[1])) { File.Delete(p[1]); Log("Removed " + p[1]); }
                else if (p[0] == "cloudcvar") RestoreCloudCvar(p);
                else if (p[0] == "layer")
                    using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers"))
                    {
                        if (p[2] == "<none>") k.DeleteValue(p[1], false); else k.SetValue(p[1], p[2]);
                        Log("Restored DPI flag for " + p[1]);
                    }
            }
            catch (Exception ex) { Log("Restore failed for " + line + ": " + ex.Message); }
        }
        File.Delete(path);
    }

    // ------------------------------------------------------------------ session-only game file edits
    // Some settings live only in files inside the game's VPK archives, and the game reads them from
    // there (tested: loose copies in left4dead2\ or update\ are ignored). For a session the bytes of
    // one file are rewritten in place, same length, and the original bytes are written back when the
    // game exits (or on the next start after a crash). Nothing is added or removed from the archives.
    //   splitscreen_config.txt: side-by-side view shape "8 by 9" -> full 16:9 views (PlayerView=full)
    //   resource/ui/basechat.res: chat panel moved off-screen (HideChat=yes)
    static readonly Encoding Latin1 = Encoding.GetEncoding(28591);   // byte-for-byte round trip

    class VpkSeg { public string File; public long Offset; public int Start, Length; }
    class VpkEntry { public List<VpkSeg> Segs = new List<VpkSeg>(); public byte[] Data; }
    class VpkPatch { public string DirVpk, Path, Name, Ext, BackupPath, Info; public VpkEntry Entry; public byte[] Patched; }
    delegate string TextEdit(string text, out string err);

    // Reads one file from a VPK v1/v2 set. Its bytes can be split between the directory file
    // (preload) and an archive, so the result lists where each part lives.
    static VpkEntry VpkRead(string dirVpk, string path, string name, string ext)
    {
        if (!File.Exists(dirVpk)) return null;
        using (var fs = new FileStream(dirVpk, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            var r = new BinaryReader(fs);
            if (r.ReadUInt32() != 0x55aa1234) return null;
            uint ver = r.ReadUInt32(), tree = r.ReadUInt32();
            if (ver == 2) r.ReadBytes(16);
            long dataBase = (ver == 2 ? 28 : 12) + tree;
            Func<string> z = () => { var sb = new StringBuilder(); int ch; while ((ch = r.ReadByte()) != 0) sb.Append((char)ch); return sb.ToString(); };
            while (true)
            {
                string e = z(); if (e == "") break;
                while (true)
                {
                    string p = z(); if (p == "") break;
                    while (true)
                    {
                        string n = z(); if (n == "") break;
                        r.ReadUInt32(); ushort pre = r.ReadUInt16(), idx = r.ReadUInt16();
                        uint off = r.ReadUInt32(), len = r.ReadUInt32(); r.ReadUInt16();
                        long prePos = fs.Position;
                        byte[] preload = r.ReadBytes(pre);
                        if (!(e.Equals(ext, StringComparison.OrdinalIgnoreCase) && p.Equals(path, StringComparison.OrdinalIgnoreCase) && n.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
                        var ent = new VpkEntry { Data = new byte[pre + len] };
                        preload.CopyTo(ent.Data, 0);
                        if (pre > 0) ent.Segs.Add(new VpkSeg { File = dirVpk, Offset = prePos, Start = 0, Length = pre });
                        if (len > 0)
                        {
                            var seg = new VpkSeg { Start = pre, Length = (int)len };
                            if (idx == 0x7fff) { seg.File = dirVpk; seg.Offset = dataBase + off; }
                            else { seg.File = string.Format("{0}_{1:000}.vpk", dirVpk.Substring(0, dirVpk.Length - "_dir.vpk".Length), idx); seg.Offset = off; }
                            if (!File.Exists(seg.File)) return null;
                            using (var af = new FileStream(seg.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                            { af.Position = seg.Offset; if (af.Read(ent.Data, pre, (int)len) != len) return null; }
                            ent.Segs.Add(seg);
                        }
                        return ent;
                    }
                }
            }
        }
        return null;
    }

    // Writes new bytes (same length) for an entry; only the parts that differ are touched.
    static void VpkWrite(VpkEntry ent, byte[] data)
    {
        if (data.Length != ent.Data.Length) throw new InvalidOperationException("VPK edit must keep the length");
        foreach (var s in ent.Segs)
        {
            bool same = true;
            for (int i = s.Start; i < s.Start + s.Length; i++) if (ent.Data[i] != data[i]) { same = false; break; }
            if (same) continue;
            var part = new byte[s.Length];
            Array.Copy(data, s.Start, part, 0, s.Length);
            WriteAt(s.File, s.Offset, part);
        }
    }

    static void WriteAt(string file, long off, byte[] data)
    {
        using (var f = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) { f.Position = off; f.Write(data, 0, data.Length); }
    }

    // Prepares a session edit. Returns null with err set if it can't be done, or a patch whose
    // Patched is null if the file already says what we want.
    static VpkPatch PrepareVpkPatch(string dirVpk, string path, string name, string ext, string backupPath,
                                    Func<string, bool> isOurs, TextEdit edit, out string err)
    {
        err = null;
        string label = (path == " " ? "" : path + "/") + name + "." + ext;
        var ent = VpkRead(dirVpk, path, name, ext);
        if (ent == null) { err = label + " not found in " + dirVpk; return null; }
        string text = Latin1.GetString(ent.Data);
        if (isOurs(text))
        {
            // A previous session's edit is still there (crash before restore): start from the saved original.
            if (!File.Exists(backupPath) || new FileInfo(backupPath).Length != ent.Data.Length)
            { err = label + " still holds an old edit and the original copy is missing (Steam > Verify integrity of game files fixes it)"; return null; }
            text = Latin1.GetString(File.ReadAllBytes(backupPath));
        }
        string patched = edit(text, out err);
        if (patched == null) { err = label + ": " + err; return null; }
        var vp = new VpkPatch { DirVpk = dirVpk, Path = path, Name = name, Ext = ext, BackupPath = backupPath, Entry = ent };
        if (patched == text && !isOurs(Latin1.GetString(ent.Data))) return vp;
        byte[] bytes = Latin1.GetBytes(patched);
        if (bytes.Length != ent.Data.Length) { err = label + ": length changed"; return null; }
        File.WriteAllBytes(backupPath, Latin1.GetBytes(text));
        vp.Patched = bytes;
        return vp;
    }

    static string StateLine(VpkPatch p) { return "vpkfile|" + p.DirVpk + "|" + p.Path + "|" + p.Name + "|" + p.Ext + "|" + p.BackupPath; }

    static void RestoreVpkFile(string[] p)
    {
        var ent = VpkRead(p[1], p[2], p[3], p[4]);
        if (ent == null || !File.Exists(p[5])) return;
        byte[] orig = File.ReadAllBytes(p[5]);
        if (orig.Length != ent.Data.Length) { Log("Not restoring " + p[3] + "." + p[4] + ": saved copy has a different size"); return; }
        VpkWrite(ent, orig);
        Log("Restored " + p[3] + "." + p[4] + " in the game's archives");
    }

    // --- splitscreen_config.txt: "widescreen_vertical_split" (side-by-side) gets a full view shape.
    const string PatchMarker = "// l4d2dual patch";

    static string SplitConfigEdit(string text, string aspect, out string err)
    {
        err = null;
        int s = text.IndexOf("\"widescreen_vertical_split\"", StringComparison.Ordinal);
        int a = s < 0 ? -1 : text.IndexOf('{', s), b = a < 0 ? -1 : text.IndexOf('}', a);
        if (b < 0) { err = "widescreen_vertical_split section not found"; return null; }
        string sec = text.Substring(a, b - a);
        var asp = Regex.Match(sec, "\"aspect\"\\s+\"([^\"]*)\"");
        if (!asp.Success) { err = "aspect not found"; return null; }
        if (asp.Groups[1].Value == aspect) return text;   // already full views (patched by hand)
        if (asp.Groups[1].Value != "8 by 9") { err = "unexpected side-by-side aspect \"" + asp.Groups[1].Value + "\""; return null; }
        string ns = sec;
        ns = SetKv(ns, "aspect", aspect);
        ns = SetKv(ns, "fov", Get("PlayerFov", "90"));
        ns = SetKv(ns, "viewmodelfovsurvivor", Get("ViewmodelFovSurvivor", "50"));
        foreach (var k in new[] { "viewmodelfovhunter", "viewmodelfovtank", "viewmodelfovboomer", "viewmodelfovsmoker" })
            ns = SetKv(ns, k, Get("ViewmodelFovInfected", "50"));
        // Same total length: the section's first comment line absorbs the difference.
        var cm = Regex.Match(ns, "//[^\r\n]*");
        int clen = cm.Success ? cm.Length - (ns.Length - sec.Length) : -1;
        if (clen < 2) { err = "values too long to fit"; return null; }
        string c = clen >= PatchMarker.Length ? PatchMarker + new string(' ', clen - PatchMarker.Length) : "//" + new string(' ', clen - 2);
        ns = ns.Substring(0, cm.Index) + c + ns.Substring(cm.Index + cm.Length);
        return text.Substring(0, a) + ns + text.Substring(b);
    }

    // --- resource/ui/basechat.res: the "HudChat" panel's PC y position becomes all 9s (e.g.
    // "r205" -> "9999"), which puts the chat panel (and its input line) below the screen.
    static readonly Regex ChatYpos = new Regex("(\"HudChat\"\\s*\\{[^}]*?\"ypos\"\\s+\")([^\"]*)(\"\\s*\\[\\$WIN32\\])");

    static bool ChatIsOurs(string text) { var m = ChatYpos.Match(text); return m.Success && Regex.IsMatch(m.Groups[2].Value, "^9{3,}$"); }

    static string ChatEdit(string text, out string err)
    {
        err = null;
        var m = ChatYpos.Match(text);
        if (!m.Success) { err = "HudChat ypos not found"; return null; }
        if (m.Groups[2].Value.Length < 3) { err = "HudChat ypos too short"; return null; }
        return text.Substring(0, m.Groups[2].Index) + new string('9', m.Groups[2].Length) + text.Substring(m.Groups[2].Index + m.Groups[2].Length);
    }

    // --- scripts/hudlayout.res: every "ypos" in the "HudCloseCaption" panel (including its splitscreen
    // variants) becomes all 9s, which puts the subtitle panel below the screen.
    static bool SectionBounds(string text, string name, out int start, out int end)
    {
        start = end = -1;
        var m = Regex.Match(text, "(?m)^\\s*\"?" + Regex.Escape(name) + "\"?\\s*$");
        if (!m.Success) return false;
        int a = text.IndexOf('{', m.Index + m.Length);
        if (a < 0) return false;
        int depth = 0;
        for (int i = a; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) { start = a; end = i; return true; }
        }
        return false;
    }

    static readonly Regex YposValue = new Regex("(\"ypos\"\\s+\")([^\"]*)(\")");

    static bool CaptionIsOurs(string text)
    {
        int a, b;
        if (!SectionBounds(text, "HudCloseCaption", out a, out b)) return false;
        var m = YposValue.Match(text.Substring(a, b - a));
        return m.Success && Regex.IsMatch(m.Groups[2].Value, "^9{3,}$");
    }

    static string CaptionEdit(string text, out string err)
    {
        err = null;
        int a, b;
        if (!SectionBounds(text, "HudCloseCaption", out a, out b)) { err = "HudCloseCaption panel not found"; return null; }
        string sec = text.Substring(a, b - a);
        int n = 0;
        string ns = YposValue.Replace(sec, m => { if (m.Groups[2].Length < 3) return m.Value; n++; return m.Groups[1].Value + new string('9', m.Groups[2].Length) + m.Groups[3].Value; });
        if (n == 0) { err = "no ypos to move"; return null; }
        return text.Substring(0, a) + ns + text.Substring(b);
    }

    static string SetKv(string section, string key, string value)
    {
        return Regex.Replace(section, "(\"" + key + "\"\\s+\")[^\"]*(\")", m => m.Groups[1].Value + value + m.Groups[2].Value);
    }
    // ------------------------------------------------------------------ helpers
    // left4dead2\scripts\vscripts\l4d2dual_survivors.nut for the session (run by Session.SurvivorTick as the host).
    // It finds the two local splitscreen players: the host is entity 1, and the second splitscreen player is the
    // human without a Steam id of its own ("BOT"; tested 2026-11-29). It reads who holds which survivor (by model,
    // so it works for both survivor sets; an idle player's survivor is the bot that remembers their user id), then
    // works out the takeovers, in order, and prints them for the launcher. It changes nothing itself.
    static string SurvivorScript(int kbPick, int padPick, int kbSlot)
    {
        return (@"// Written by ""L4D2 Co-Op Mod.exe"" for its splitscreen sessions and deleted afterwards.
// Survivor picks from the launcher (index 0-3: Nick/Bill, Rochelle/Zoey, Coach/Louis, Ellis/Francis). Works out
// which survivor bot each local player has to take over and prints it; the launcher sends the takeovers.
local KB_PICK = {{KB}}, PAD_PICK = {{PAD}}, KB_SLOT = {{SLOT}};
local set = Director.GetSurvivorSet();
local names = set == 1 ? [""Bill"", ""Zoey"", ""Louis"", ""Francis""] : [""Nick"", ""Rochelle"", ""Coach"", ""Ellis""];
local models = [""gambler"", 0, ""producer"", 1, ""coach"", 2, ""mechanic"", 3, ""namvet"", 0, ""teenangst"", 1, ""manager"", 2, ""biker"", 3];
local host = null, child = null, owner = [null, null, null, null], held = [false, false, false, false];
local p = null;
while ((p = Entities.FindByClassname(p, ""player"")) != null)
{
	if (!IsPlayerABot(p))
	{
		if (p.GetEntityIndex() == 1) host = p;                          // splitscreen slot 1 (the listen-server host)
		else if (p.GetNetworkIDString() == ""BOT"") child = p;          // splitscreen slot 2
	}
	if (NetProps.GetPropInt(p, ""m_iTeamNum"") != 2) continue;        // survivors only (The Passing's L4D1 cast is team 4)
	local m = p.GetModelName().tolower(), i = -1;
	for (local k = 0; k < models.len(); k += 2) if (m.find(""survivor_"" + models[k]) != null) i = models[k + 1];
	if (i < 0) continue;
	held[i] = true;
	local o = p;
	if (IsPlayerABot(p))
	{
		local spec = NetProps.GetPropInt(p, ""m_humanSpectatorUserID"");  // an idle player's survivor
		o = spec > 0 ? GetPlayerFromUserID(spec) : null;
	}
	owner[i] = o;
}
local kb = KB_SLOT == 1 ? host : child, pad = KB_SLOT == 1 ? child : host;
if (kb == null || pad == null) { printl(""[l4d2dual] SURVIVORS WAIT""); return; }
// who[i]: ""kb"" / ""pad"" (a local player), ""bot"" (free to take over), ""other"" (another human), """" (nobody)
local who = [];
for (local i = 0; i < 4; i++)
{
	local o = owner[i];
	who.append(!held[i] ? """" : o == null ? ""bot"" : o.GetEntityIndex() == kb.GetEntityIndex() ? ""kb"" : o.GetEntityIndex() == pad.GetEntityIndex() ? ""pad"" : ""other"");
}
local want = { kb = KB_PICK, pad = PAD_PICK };
local function Cur(r) { foreach (i, w in who) if (w == r) return i; return -1; }
local plan = """", steps = 0;
while (steps < 4 && !(Cur(""kb"") == KB_PICK && Cur(""pad"") == PAD_PICK))
{
	local r = null, to = -1;
	foreach (c in [""pad"", ""kb""]) if (r == null && Cur(c) != want[c] && who[want[c]] == ""bot"") { r = c; to = want[c]; }
	if (r == null && who[KB_PICK] == ""pad"" && who[PAD_PICK] == ""kb"")
	{
		// a swap: the controller player steps onto a spare survivor first
		foreach (i, w in who) if (to < 0 && w == ""bot"") to = i;
		if (to >= 0) r = ""pad"";
	}
	if (r == null) break;
	local from = Cur(r);
	if (from >= 0) who[from] = ""bot"";
	who[to] = r;
	plan += "" "" + r + "":"" + names[to];
	steps++;
}
if (steps == 0 && Cur(""kb"") == KB_PICK && Cur(""pad"") == PAD_PICK) { printl(""[l4d2dual] SURVIVORS OK "" + names[KB_PICK] + "" "" + names[PAD_PICK]); return; }
if (steps > 0) printl(""[l4d2dual] SURVIVORS PLAN"" + plan);
if (!(Cur(""kb"") == KB_PICK && Cur(""pad"") == PAD_PICK))
{
	local w = Cur(""kb"") != KB_PICK ? KB_PICK : PAD_PICK;
	printl(""[l4d2dual] SURVIVORS SKIP "" + names[w] + "" is "" + (owner[w] != null ? ""played by "" + owner[w].GetPlayerName() : ""not on this map""));
}
").Replace("{{KB}}", kbPick.ToString()).Replace("{{PAD}}", padPick.ToString()).Replace("{{SLOT}}", kbSlot.ToString()).Replace("\r\n", "\n").Replace("\n", "\r\n");
    }

    static bool HasArg(string[] args, string a) { return args.Any(x => x.Equals(a, StringComparison.OrdinalIgnoreCase)); }
    static string ArgValue(string[] args, string name)
    {
        for (int i = 0; i + 1 < args.Length; i++) if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        return null;
    }
    static int Gcd(int a, int b) { while (b != 0) { int t = a % b; a = b; b = t; } return a; }

    // ------------------------------------------------------------------ Steam Cloud config.cfg
    // L4D2 keeps its real config.cfg in Steam's remote storage (userdata\<id>\550\remote\cfg), not
    // in left4dead2\cfg (that's only a copy - tested). Archived cvars changed during a session end
    // up there when the game exits; they're set back here once Steam has finished with the game.
    static string RemoteConfigPath(string steam, string game)
    {
        string acct = SteamAccountId(game);
        if (acct == null) return null;
        string p = Path.Combine(steam, "userdata", acct, "550", "remote", "cfg", "config.cfg");
        return File.Exists(p) ? p : null;
    }

    static string CfgValue(string cfg, string name)
    {
        if (!File.Exists(cfg)) return null;
        foreach (var l in File.ReadAllLines(cfg))
        {
            var m = Regex.Match(l, "^\\s*" + Regex.Escape(name) + "\\s+\"([^\"]*)\"");
            if (m.Success) return m.Groups[1].Value;
        }
        return null;
    }

    static bool waitedForSteam;
    static void RestoreCloudCvar(string[] p)
    {
        if (!waitedForSteam)
        {
            // Steam marks the app as not running once it's done with it (cloud sync included).
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 30 && (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\Apps\550", "Running", 0) as int? ?? 0) != 0) Thread.Sleep(500);
            Thread.Sleep(3000);
            waitedForSteam = true;
        }
        foreach (var file in new[] { p[1], Path.Combine(GameDir ?? "", "left4dead2", "cfg", "config.cfg") })
        {
            if (!File.Exists(file)) continue;
            string text = File.ReadAllText(file);
            var rx = new Regex("(?m)^(\\s*" + Regex.Escape(p[2]) + "\\s+\")[^\"]*(\")");
            if (!rx.IsMatch(text)) continue;
            string fixedText = rx.Replace(text, m => m.Groups[1].Value + p[3] + m.Groups[2].Value, 1);
            if (fixedText != text) { File.WriteAllText(file, fixedText); Log("Restored " + p[2] + " \"" + p[3] + "\" in " + file); }
        }
    }

    static void LoadIni(string path)
    {
        if (!File.Exists(path)) return;
        foreach (var raw in File.ReadAllLines(path))
        {
            string l = raw.Trim();
            if (l.Length == 0 || l[0] == ';' || l[0] == '#' || l[0] == '[') continue;
            int eq = l.IndexOf('=');
            if (eq > 0) Ini[l.Substring(0, eq).Trim()] = l.Substring(eq + 1).Trim();
        }
    }
    static string Get(string k, string def) { string v; return Ini.TryGetValue(k, out v) && v.Length > 0 ? v : def; }

    // Updates one key in memory and in splitscreen.ini (comments and order kept).
    static void SetIni(string key, string value)
    {
        Ini[key] = value;
        string path = Path.Combine(BaseDir, "splitscreen.ini");
        try
        {
            var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
            int i = lines.FindIndex(l => Regex.IsMatch(l, "^\\s*" + Regex.Escape(key) + "\\s*="));
            if (i >= 0) lines[i] = key + "=" + value; else lines.Add(key + "=" + value);
            File.WriteAllLines(path, lines.ToArray());
        }
        catch (Exception ex) { Log("Couldn't save " + key + ": " + ex.Message); }
    }

    // Global hotkeys (Ctrl+Alt+key) delivered to a hidden window on the session's UI thread.
    sealed class Hotkeys : NativeWindow, IDisposable
    {
        static readonly Keys[] All = { Keys.Up, Keys.Down, Keys.Left, Keys.Right, Keys.PageUp, Keys.PageDown, Keys.Home,
                                       Keys.Oemplus, Keys.OemMinus, Keys.Add, Keys.Subtract };
        readonly Action<Keys> onKey;
        public Hotkeys(Action<Keys> onKey)
        {
            this.onKey = onKey;
            CreateHandle(new CreateParams());
            for (int i = 0; i < All.Length; i++)
                if (!RegisterHotKey(Handle, 0x4C44 + i, 0x0001 | 0x0002 | 0x4000, (uint)All[i])) Log("Hotkey Ctrl+Alt+" + All[i] + " is taken by another program.");
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312) { int i = m.WParam.ToInt32() - 0x4C44; if (i >= 0 && i < All.Length) onKey(All[i]); }
            base.WndProc(ref m);
        }
        public void Dispose() { for (int i = 0; i < All.Length; i++) UnregisterHotKey(Handle, 0x4C44 + i); DestroyHandle(); }
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    }
    static void Log(string s) { lock (LogLock) { try { File.AppendAllText(LogPath, s + Environment.NewLine); } catch { } } }
    static void Msg(string s, MessageBoxIcon i) { MessageBox.Show(s, AppTitle, MessageBoxButtons.OK, i); }

    class Mon
    {
        public string Device, Adapter; public int X, Y, W, H, Hz; public bool Primary;
        public bool IsVirtual { get { return Adapter != null && Adapter.IndexOf("Virtual", StringComparison.OrdinalIgnoreCase) >= 0; } }
        public bool SameAs(Mon b) { return X == b.X && Y == b.Y && W == b.W && H == b.H && Primary == b.Primary && (Hz == b.Hz || Hz == 0 || b.Hz == 0); }
        public override string ToString() { return string.Format("{0} {1},{2} {3}x{4}@{7}{5} [{6}]", Device, X, Y, W, H, Primary ? " primary" : "", Adapter, Hz); }
    }

    static Mon ByDevice(List<Mon> mons, string dev)
    {
        if (string.IsNullOrEmpty(dev)) return null;
        return mons.FirstOrDefault(m => m.Device.Equals(dev, StringComparison.OrdinalIgnoreCase));
    }

    static List<Mon> Monitors()
    {
        var adapters = new Dictionary<string, string>();
        var dd = new DISPLAY_DEVICE(); dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
        for (int i = 0; EnumDisplayDevices(null, i, ref dd, 0); i++) adapters[dd.DeviceName] = dd.DeviceString;
        var list = new List<Mon>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref RECT rc, IntPtr d) =>
        {
            var mi = new MONITORINFOEX(); mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (GetMonitorInfo(h, ref mi))
            {
                string ad; adapters.TryGetValue(mi.szDevice, out ad);
                var dm = new DEVMODE(); dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                int hz = EnumDisplaySettings(mi.szDevice, -1, ref dm) ? dm.dmDisplayFrequency : 0;
                list.Add(new Mon { Device = mi.szDevice, Adapter = ad, X = mi.rcMonitor.Left, Y = mi.rcMonitor.Top,
                    W = mi.rcMonitor.Right - mi.rcMonitor.Left, H = mi.rcMonitor.Bottom - mi.rcMonitor.Top, Primary = (mi.dwFlags & 1) != 0, Hz = hz });
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    static IntPtr FindGameWindow(int pid)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) =>
        {
            int wp; GetWindowThreadProcessId(h, out wp);
            if (wp == pid && IsWindowVisible(h))
            {
                var sb = new StringBuilder(64); GetClassName(h, sb, 64);
                if (sb.ToString() == "Valve001") { found = h; return false; }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    static void EnableDpiAwareness()
    {
        try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }
        try { SetProcessDPIAware(); } catch { }
    }

    // ------------------------------------------------------------------ win32
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int cbSize; public int flags; public IntPtr hCursor; public POINT ptScreenPos; }
    [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int cbSize; public RECT rcMonitor; public RECT rcWork; public int dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string dev, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string dev, IntPtr dm, IntPtr hwnd, int flags, IntPtr param);
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint np, out uint nm);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint np, byte[] paths, ref uint nm, byte[] modes, IntPtr topology);
    [DllImport("user32.dll")] static extern int SetDisplayConfig(uint np, byte[] paths, uint nm, byte[] modes, uint flags);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] packet);
    [StructLayout(LayoutKind.Sequential)]
    struct DWM_THUMBNAIL_PROPERTIES
    {
        public int dwFlags; public RECT rcDestination; public RECT rcSource; public byte opacity;
        public bool fVisible; public bool fSourceClientAreaOnly;
    }
    delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref RECT rc, IntPtr data);
    delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFOEX mi);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string dev, int i, ref DISPLAY_DEVICE dd, int flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT pt, int flags);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, int flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLink(string link, string existing, IntPtr sa);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)] struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public KEYBDINPUT k; [FieldOffset(8)] public MOUSEINPUT m; }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO ci);
    [DllImport("user32.dll")] static extern bool ClipCursor(ref RECT r);
    [DllImport("user32.dll")] static extern bool ClipCursor(IntPtr r);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h, out ICONINFO ii);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES p);
    [DllImport("d3d9.dll")] static extern IntPtr Direct3DCreate9(uint sdk);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFile(string n, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inb, int inLen, byte[] outb, int outLen, out int ret, IntPtr ov);
}
