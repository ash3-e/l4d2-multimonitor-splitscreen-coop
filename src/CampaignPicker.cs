// Campaign picker shown when "L4D2 Co-Op Mod.exe" starts: every official L4D1 and L4D2 campaign,
// in order, styled like the game's menus with the game's own posters and title art (read from the
// installed game's VPK files at runtime). Clicking a campaign (or one of its chapters) picks the map;
// then each player picks and confirms a survivor (SurvivorPick=yes), and the launcher starts the
// splitscreen session there.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

sealed class Campaign
{
    public string Id, Name, Game, Thumb, Poster, Logo;
    public string[] Maps, Chapters;
    public volatile Bitmap ThumbImg, PosterImg, LogoImg;
}

// KbSurvivor / PadSurvivor: survivor index 0-3 (see Survivors) of the keyboard player and the controller player, -1 = none.
sealed class PickResult { public Campaign Campaign; public string Map, Chapter, Difficulty; public int KbSurvivor = -1, PadSurvivor = -1; }

// The four survivors of a campaign. L4D2 swaps the whole set by position when the survivor set changes
// (Nick <-> Bill, Rochelle <-> Zoey, Coach <-> Louis, Ellis <-> Francis), and so does the launcher: a pick is an
// index 0-3. In game the same index is m_survivorCharacter (tested 2026-11-29 on both sets).
static class Survivors
{
    public static readonly string[] L4D2 = { "Nick", "Rochelle", "Coach", "Ellis" };
    public static readonly string[] L4D1 = { "Bill", "Zoey", "Louis", "Francis" };
    // Character-select art from the game: L4D2's lobby portraits and L4D1's select cards (256x256 each).
    public static readonly string[] Art2 = { "s_panel_lobby_gambler", "s_panel_lobby_producer", "s_panel_lobby_coach", "s_panel_lobby_mechanic" };
    public static readonly string[] Art1 = { "select_bill", "select_zoey", "select_louis", "select_francis" };

    public static bool IsL4D1(Campaign c) { return c != null && c.Game == "LEFT 4 DEAD"; }
    public static string Name(Campaign c, int i) { return i < 0 || i > 3 ? "?" : (IsL4D1(c) ? L4D1 : L4D2)[i]; }
    public static string Both(int i) { return i < 0 || i > 3 ? "none" : L4D2[i] + "/" + L4D1[i]; }

    // "Coach", "louis", "2" -> 2; anything else -> -1.
    public static int Parse(string s)
    {
        if (string.IsNullOrEmpty(s)) return -1;
        s = s.Trim();
        for (int i = 0; i < 4; i++)
            if (s.Equals(L4D2[i], StringComparison.OrdinalIgnoreCase) || s.Equals(L4D1[i], StringComparison.OrdinalIgnoreCase)) return i;
        int n;
        return int.TryParse(s, out n) && n >= 0 && n <= 3 ? n : -1;
    }
}

static class Campaigns
{
    static Campaign C(string id, string name, string game, string thumb, string poster, string logo, string maps, string chapters)
    {
        return new Campaign { Id = id, Name = name, Game = game, Thumb = thumb, Poster = poster, Logo = logo, Maps = maps.Split(','), Chapters = chapters.Split(',') };
    }

    // In order: Left 4 Dead campaigns (story order, as numbered in L4D2), then Left 4 Dead 2.
    public static readonly Campaign[] All =
    {
        C("l4d1-no-mercy", "No Mercy", "LEFT 4 DEAD", "c8", "nomercy", "nomercy",
          "c8m1_apartment,c8m2_subway,c8m3_sewers,c8m4_interior,c8m5_rooftop", "The Apartments,The Subway,The Sewer,The Hospital,Rooftop Finale"),
        C("l4d1-crash-course", "Crash Course", "LEFT 4 DEAD", "c9", "crashcourse", "crashcourse",
          "c9m1_alleys,c9m2_lots", "The Alleys,The Truck Depot Finale"),
        C("l4d1-death-toll", "Death Toll", "LEFT 4 DEAD", "c10", "deathtoll", "deathtoll",
          "c10m1_caves,c10m2_drainage,c10m3_ranchhouse,c10m4_mainstreet,c10m5_houseboat", "The Turnpike,The Drains,The Church,The Town,Boathouse Finale"),
        C("l4d1-dead-air", "Dead Air", "LEFT 4 DEAD", "c11", "deadair", "deadair",
          "c11m1_greenhouse,c11m2_offices,c11m3_garage,c11m4_terminal,c11m5_runway", "The Greenhouse,The Crane,The Construction Site,The Terminal,Runway Finale"),
        C("l4d1-blood-harvest", "Blood Harvest", "LEFT 4 DEAD", "c12", "bloodharvest", "bloodharvest",
          "c12m1_hilltop,c12m2_traintunnel,c12m3_bridge,c12m4_barn,c12m5_cornfield", "The Woods,The Tunnel,The Bridge,The Train Station,Farmhouse Finale"),
        C("l4d1-the-sacrifice", "The Sacrifice", "LEFT 4 DEAD", "c7", "the_sacrifice", "sacrifice",
          "c7m1_docks,c7m2_barge,c7m3_port", "The Docks,The Barge,Port Finale"),
        C("l4d1-the-last-stand", "The Last Stand", "LEFT 4 DEAD", "c14", "laststand", "lighthouse",
          "c14m1_junkyard,c14m2_lighthouse", "The Junkyard,Lighthouse Finale"),
        C("l4d2-dead-center", "Dead Center", "LEFT 4 DEAD 2", "c1", "campaign1", "deadcenter",
          "c1m1_hotel,c1m2_streets,c1m3_mall,c1m4_atrium", "Hotel,Streets,Mall,Atrium Finale"),
        C("l4d2-dark-carnival", "Dark Carnival", "LEFT 4 DEAD 2", "c2", "darkcarnival", "darkcarnival",
          "c2m1_highway,c2m2_fairground,c2m3_coaster,c2m4_barns,c2m5_concert", "Highway,Fairground,Coaster,Barns,Concert Finale"),
        C("l4d2-swamp-fever", "Swamp Fever", "LEFT 4 DEAD 2", "c3", "swampfever", "swampfever",
          "c3m1_plankcountry,c3m2_swamp,c3m3_shantytown,c3m4_plantation", "Plank Country,Swamp,Shanty Town,Plantation Finale"),
        C("l4d2-hard-rain", "Hard Rain", "LEFT 4 DEAD 2", "c4", "campaign4", "hardrain",
          "c4m1_milltown_a,c4m2_sugarmill_a,c4m3_sugarmill_b,c4m4_milltown_b,c4m5_milltown_escape", "Milltown,Sugar Mill,Mill Escape,Return to Town,Town Escape Finale"),
        C("l4d2-the-parish", "The Parish", "LEFT 4 DEAD 2", "c5", "theparish", "theparish",
          "c5m1_waterfront,c5m2_park,c5m3_cemetery,c5m4_quarter,c5m5_bridge", "Waterfront,Park,Cemetery,Quarter,Bridge Finale"),
        C("l4d2-the-passing", "The Passing", "LEFT 4 DEAD 2", "c6", "thepassing", "thepassing",
          "c6m1_riverbank,c6m2_bedlam,c6m3_port", "Riverbank,Underground,Port Finale"),
        C("l4d2-cold-stream", "Cold Stream", "LEFT 4 DEAD 2", "c13", "coldstream", "coldstream",
          "c13m1_alpinecreek,c13m2_southpinestream,c13m3_memorialbridge,c13m4_cutthroatcreek", "Alpine Creek,South Pine Stream,Memorial Bridge,Cut-throat Creek Finale"),
    };

    // Finds a campaign by id ("l4d2-dark-carnival"), by exe-style name, or by one of its map names.
    public static Campaign Find(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        key = Path.GetFileNameWithoutExtension(key.Trim()).ToLowerInvariant();
        return All.FirstOrDefault(c => c.Id == key) ?? All.FirstOrDefault(c => c.Maps.Contains(key));
    }
}

// Reads files from the game's VPK archives in the game's own search order (update, DLCs, base).
static class GameArt
{
    struct Entry { public string Dir; public byte[] Pre; public int Idx; public uint Off, Len; public long DataBase; }
    // Texture folders the picker uses: menu art, CEDA signs and tarp, the biohazard decal, the CEDA suit (logo).
    static readonly string[] ArtDirs = { "materials/vgui", "materials/signs", "materials/plastic", "materials/decals", "materials/models/infected/common/l4d2" };
    static readonly List<Dictionary<string, Entry>> Sets = new List<Dictionary<string, Entry>>();

    public static void Index(string game)
    {
        foreach (var d in new[] { "update", "left4dead2_dlc3", "left4dead2_dlc2", "left4dead2_dlc1", "left4dead2" })
        {
            string dir = Path.Combine(game, d, "pak01_dir.vpk");
            var map = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            try { Parse(dir, map); } catch { }
            Sets.Add(map);
        }
    }

    static string Z(BinaryReader r) { var sb = new StringBuilder(); int c; while ((c = r.ReadByte()) != 0) sb.Append((char)c); return sb.ToString(); }

    static void Parse(string dir, Dictionary<string, Entry> map)
    {
        if (!File.Exists(dir)) return;
        using (var fs = new FileStream(dir, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16))
        {
            var r = new BinaryReader(fs);
            if (r.ReadUInt32() != 0x55aa1234) return;
            uint ver = r.ReadUInt32(), tree = r.ReadUInt32();
            if (ver == 2) r.ReadBytes(16);
            long dataBase = (ver == 2 ? 28 : 12) + tree;
            while (true)
            {
                string e = Z(r); if (e == "") break;
                while (true)
                {
                    string p = Z(r); if (p == "") break;
                    bool keep = e == "vtf" && ArtDirs.Any(d => p.Equals(d, StringComparison.OrdinalIgnoreCase) || p.StartsWith(d + "/", StringComparison.OrdinalIgnoreCase));
                    while (true)
                    {
                        string n = Z(r); if (n == "") break;
                        r.ReadUInt32(); ushort pre = r.ReadUInt16(), idx = r.ReadUInt16();
                        uint off = r.ReadUInt32(), len = r.ReadUInt32(); r.ReadUInt16();
                        byte[] pl = r.ReadBytes(pre);
                        if (keep) map[p + "/" + n + "." + e] = new Entry { Dir = dir, Pre = pl, Idx = idx, Off = off, Len = len, DataBase = dataBase };
                    }
                }
            }
        }
    }

    public static byte[] Read(string path)
    {
        foreach (var set in Sets)
        {
            Entry en;
            if (!set.TryGetValue(path, out en)) continue;
            var d = new byte[en.Pre.Length + en.Len];
            en.Pre.CopyTo(d, 0);
            if (en.Len > 0)
            {
                string arc = en.Idx == 0x7fff ? en.Dir : string.Format("{0}_{1:000}.vpk", en.Dir.Substring(0, en.Dir.Length - "_dir.vpk".Length), en.Idx);
                using (var f = new FileStream(arc, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                { f.Position = (en.Idx == 0x7fff ? en.DataBase : 0) + en.Off; f.Read(d, en.Pre.Length, (int)en.Len); }
            }
            return d;
        }
        return null;
    }

    public static Bitmap Load(params string[] paths)
    {
        foreach (var p in paths)
        {
            try { var b = Vtf.Decode(Read(p)); if (b != null) return b; } catch { }
        }
        return null;
    }

    public static Bitmap Scaled(Bitmap src, int w, int h)
    {
        if (src == null) return null;
        var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(src, 0, 0, w, h); }
        return b;
    }

    // Title art without an alpha channel is light text on black: turn brightness into transparency.
    public static Bitmap LumaToAlpha(Bitmap src)
    {
        if (src == null) return null;
        var r = new Rectangle(0, 0, src.Width, src.Height);
        var bd = src.LockBits(r, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        var px = new int[src.Width * src.Height];
        Marshal.Copy(bd.Scan0, px, 0, px.Length);
        bool opaque = true;
        for (int i = 0; i < px.Length && opaque; i += 97) if (((px[i] >> 24) & 0xFF) < 250) opaque = false;
        if (opaque)
            for (int i = 0; i < px.Length; i++)
            {
                int c = px[i], R = (c >> 16) & 255, G = (c >> 8) & 255, B = c & 255;
                int a = Math.Max(R, Math.Max(G, B));
                if (a == 0) { px[i] = 0; continue; }
                px[i] = (a << 24) | (Math.Min(255, R * 255 / a) << 16) | (Math.Min(255, G * 255 / a) << 8) | Math.Min(255, B * 255 / a);
            }
        Marshal.Copy(px, 0, bd.Scan0, px.Length);
        src.UnlockBits(bd);
        return src;
    }
}

// The campaign picker, styled as a CEDA evacuation notice board (the Civil Emergency and Defense
// Agency of Left 4 Dead 2): the game's own CEDA tarp, evacuation-outpost map, biohazard label and
// CEDA logo (from the hazmat suit texture), red "EVACUATION NOTICE" bands, orange quarantine strips
// and off-white paper notices, all read from the game's archives at runtime.
sealed class CampaignPicker : Form
{
    // ---- colours sampled from the game's evacuation / quarantine signs
    static readonly Color Paper = Color.FromArgb(236, 232, 220), Ink = Color.FromArgb(26, 24, 22), InkDim = Color.FromArgb(96, 92, 84);
    static readonly Color CedaRed = Color.FromArgb(188, 30, 36), CedaRedHi = Color.FromArgb(220, 44, 44), Orange = Color.FromArgb(232, 112, 28);
    static readonly Color White = Color.FromArgb(246, 244, 238), Faint = Color.FromArgb(176, 180, 182);
    static readonly string[] DiffNames = { "EASY", "NORMAL", "ADVANCED", "EXPERT" };
    static readonly string[] DiffValues = { "Easy", "Normal", "Hard", "Impossible" };
    static readonly string[] Threat = { "LOW", "ELEVATED", "HIGH", "SEVERE" };
    static readonly Color[] ThreatCol = { Color.FromArgb(52, 128, 64), Color.FromArgb(230, 186, 34), Color.FromArgb(232, 112, 28), Color.FromArgb(188, 30, 36) };
    static readonly bool[] ThreatInk = { false, true, true, false };   // black text on the light chips

    readonly Font fBand, fBandSmall, fStrip, fStripSmall, fGroup, fId, fSmall, fNum, fChapter, fCardHead, fButton, fChip, fChipSub, fFoot, fFootBold, fCode;

    // ---- layout
    const int W = 1360, H = 880, ListX = 36, ListW = 532, RowH = 44, GroupH = 30, PrevX = 612, PrevW = 712, TopY = 146;
    const int PosterH = PrevW * 9 / 16;
    readonly List<Tuple<Rectangle, Campaign>> rows = new List<Tuple<Rectangle, Campaign>>();
    readonly List<Tuple<Rectangle, int>> chapterHits = new List<Tuple<Rectangle, int>>();
    readonly List<Tuple<Rectangle, int>> chipHits = new List<Tuple<Rectangle, int>>();
    Rectangle playBtn, closeBtn;

    Campaign sel;
    int hoverChapter = -1, hoverChip = -1, diff;
    bool hoverPlay, hoverClose, launching;
    Point dragFrom; bool dragging;
    volatile Bitmap background, grain, cedaLogo, biohazard, stamp;
    float grainAvg = 200;
    readonly string game;
    string lanLine;
    public PickResult Result;

    // ---- survivor step (SurvivorPick=yes): after the route and threat level, each player picks a survivor
    // and confirms it. Player 0 = keyboard + mouse (the Dell), player 1 = the Switch Pro (the CRTs).
    static readonly Color Cleared = Color.FromArgb(52, 128, 64), ClearedHi = Color.FromArgb(68, 150, 80), Disabled = Color.FromArgb(120, 116, 108);
    static readonly string[] PlayerTitle = { "PLAYER 1", "PLAYER 2" };
    static readonly string[] PlayerDevice = { "KEYBOARD + MOUSE   ·   SCREEN: THE DELL", "SWITCH PRO   ·   SCREEN: THE CRTs" };
    readonly bool survivorStep;
    bool step2;                                   // the survivor step is showing
    int chapterSel;
    readonly int[] pick = new int[2];
    readonly bool[] confirmed = new bool[2];
    readonly Bitmap[] art2 = new Bitmap[4], art1 = new Bitmap[4];
    readonly PanelFonts pf, pfBig;
    readonly List<SurvivorHit> hits = new List<SurvivorHit>(), mirrorHits = new List<SurvivorHit>();
    SurvivorHit hoverHit;
    Rectangle backBtn; bool hoverBack;
    DateTime step2Since;
    string[] notice = new string[2]; DateTime[] noticeUntil = new DateTime[2];
    PadInput pad;
    SurvivorMirror mirror;
    readonly string ctrlScreen;

    CampaignPicker(string game, string lastId, string difficulty, bool survivorStep, int kbLast, int padLast, string ctrlScreen)
    {
        this.game = game;
        this.survivorStep = survivorStep;
        this.ctrlScreen = ctrlScreen;
        // Last confirmed picks are the defaults. Without them (or if they clash): controller Nick/Bill, keyboard Coach/Louis,
        // which is what the game itself hands out when player 2 joins, so nobody has to switch.
        pick[1] = padLast >= 0 ? padLast : 0;
        pick[0] = kbLast >= 0 && kbLast != pick[1] ? kbLast : (pick[1] != 2 ? 2 : 0);
        Text = "L4D2 Co-Op Mod";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        // On the largest screen (the keyboard player's monitor), not necessarily the main display:
        // the CRT output is too small for the picker.
        var wa = Screen.AllScreens.OrderByDescending(s => s.Bounds.Width * s.Bounds.Height).ThenByDescending(s => s.Primary).First().WorkingArea;
        Bounds = new Rectangle(wa.X + (wa.Width - W) / 2, wa.Y + (wa.Height - H) / 2, W, H);
        BackColor = Color.FromArgb(30, 33, 35);
        KeyPreview = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        string head = Has("Impact") ? "Impact" : "Arial Black";
        string sign = Has("Franklin Gothic Medium") ? "Franklin Gothic Medium" : "Arial";
        string cond = Has("Bahnschrift SemiBold Condensed") ? "Bahnschrift SemiBold Condensed" : "Arial Narrow";
        string condLight = Has("Bahnschrift Condensed") ? "Bahnschrift Condensed" : "Arial Narrow";
        string mono = Has("Consolas") ? "Consolas" : "Courier New";
        fBand = new Font(head, 46f, FontStyle.Regular, GraphicsUnit.Pixel);
        fBandSmall = new Font(cond, 20f, FontStyle.Regular, GraphicsUnit.Pixel);
        fStrip = new Font(sign, 17f, FontStyle.Regular, GraphicsUnit.Pixel);
        fStripSmall = new Font(condLight, 15f, FontStyle.Regular, GraphicsUnit.Pixel);
        fGroup = new Font(cond, 17f, FontStyle.Regular, GraphicsUnit.Pixel);
        fId = new Font(cond, 21f, FontStyle.Regular, GraphicsUnit.Pixel);
        fSmall = new Font(condLight, 14f, FontStyle.Regular, GraphicsUnit.Pixel);
        fNum = new Font(sign, 13f, FontStyle.Regular, GraphicsUnit.Pixel);
        fChapter = new Font(sign, 16f, FontStyle.Regular, GraphicsUnit.Pixel);
        fCardHead = new Font(cond, 16f, FontStyle.Regular, GraphicsUnit.Pixel);
        fButton = new Font(head, 29f, FontStyle.Regular, GraphicsUnit.Pixel);
        fChip = new Font(cond, 16f, FontStyle.Regular, GraphicsUnit.Pixel);
        fChipSub = new Font(condLight, 12f, FontStyle.Regular, GraphicsUnit.Pixel);
        fFoot = new Font(cond, 14f, FontStyle.Regular, GraphicsUnit.Pixel);
        fFootBold = new Font(sign, 14f, FontStyle.Regular, GraphicsUnit.Pixel);
        fCode = new Font(mono, 14f, FontStyle.Bold, GraphicsUnit.Pixel);
        pf = new PanelFonts(head, cond, condLight, 1f);
        pfBig = new PanelFonts(head, cond, condLight, 1.3f);

        diff = Math.Max(0, Array.FindIndex(DiffValues, v => v.Equals(difficulty, StringComparison.OrdinalIgnoreCase)));
        sel = Campaigns.Find(lastId) ?? Campaigns.All[0];
        BuildLayout();

        // Art loads in the background; the list works immediately and fills in as images arrive.
        var t = new Thread(LoadArt) { IsBackground = true };
        t.Start();
    }

    static bool Has(string family) { using (var f = new InstalledFontCollection()) return f.Families.Any(x => x.Name == family); }

    // ------------------------------------------------------------------ art
    void LoadArt()
    {
        try
        {
            GameArt.Index(game);
            using (var g0 = GameArt.Load("materials/plastic/plastic_ceda_01.vtf")) grain = MakeGrain(g0);
            using (var tarp = GameArt.Load("materials/plastic/plastic_ceda_00.vtf"))
            using (var map = GameArt.Load("materials/signs/evac_outpost_map.vtf"))
                background = MakeBackground(tarp, map);
            using (var suit = GameArt.Load("materials/models/infected/common/l4d2/cim_ceda_full.vtf")) cedaLogo = CedaLogo(suit);
            using (var bio = GameArt.Load("materials/decals/sign_biohazard_00.vtf")) biohazard = Sticker(bio);
            stamp = MakeStamp();
            Repaint();
            foreach (var c in Campaigns.All)
                c.ThumbImg = GameArt.Scaled(GameArt.Load("materials/vgui/maps/" + c.Thumb + ".vtf"), 84, 42);
            Repaint();
            if (survivorStep)
                for (int i = 0; i < 4; i++)
                {
                    art2[i] = GameArt.Load("materials/vgui/" + Survivors.Art2[i] + ".vtf");
                    art1[i] = GameArt.Load("materials/vgui/" + Survivors.Art1[i] + ".vtf");
                }
            // Selected campaign first, then the rest in order.
            foreach (var c in new[] { sel }.Concat(Campaigns.All.Where(x => x != sel)))
            {
                var poster = GameArt.Load("materials/vgui/loadingscreen_" + c.Poster + "_widescreen.vtf", "materials/vgui/loadingscreen_" + c.Poster + ".vtf");
                c.PosterImg = GameArt.Scaled(poster, PrevW, PosterH);
                if (poster != null) poster.Dispose();
                var logo = GameArt.Load("materials/vgui/outrotitle_" + c.Logo + ".vtf");
                if (logo != null) { GameArt.LumaToAlpha(logo); c.LogoImg = Trim(logo, 380, 70); }
                if (c == sel) Repaint();
            }
            Repaint();
        }
        catch { }
    }

    // Paper/tarp grain: the light CEDA tarp texture, stretched to the window, contrast reduced to
    // +-15% around its average. Drawn tinted (see Grained) for paper, red bands and orange strips.
    Bitmap MakeGrain(Bitmap src)
    {
        if (src == null) return null;
        var b = GameArt.Scaled(src, W, H);
        var bd = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        var px = new int[W * H]; Marshal.Copy(bd.Scan0, px, 0, px.Length);
        double sum = 0; for (int i = 0; i < px.Length; i += 7) sum += px[i] & 255;
        double avg = Math.Max(1, sum / (px.Length / 7.0));
        for (int i = 0; i < px.Length; i++)
        {
            int v = (int)(200 + ((px[i] & 255) - avg) * 100.0 / avg);   // about +-12% grain around 200
            v = Math.Max(160, Math.Min(240, v));
            px[i] = unchecked((int)0xFF000000) | (v << 16) | (v << 8) | v;
        }
        Marshal.Copy(px, 0, bd.Scan0, px.Length); b.UnlockBits(bd);
        grainAvg = 200;
        return b;
    }

    // The dark CEDA tarp with the military evacuation-outpost map faintly showing through, vignetted.
    Bitmap MakeBackground(Bitmap tarp, Bitmap map)
    {
        var b = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b))
        {
            g.Clear(Color.FromArgb(30, 33, 35));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (tarp != null) DrawTinted(g, tarp, new Rectangle(0, 0, W, H), new Rectangle(0, 0, tarp.Width, tarp.Height), 0.33f, 0.36f, 0.38f, 1f);
            if (map != null) DrawTinted(g, map, new Rectangle(W - 940, H - 760, 900, 900), new Rectangle(0, 0, map.Width, map.Height), 0.9f, 0.9f, 0.9f, 0.10f);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(-W / 3, -H / 3, W * 5 / 3, H * 5 / 3);
                using (var vg = new PathGradientBrush(path) { CenterColor = Color.FromArgb(0, 0, 0, 0), SurroundColors = new[] { Color.FromArgb(220, 4, 5, 6) } })
                    g.FillRectangle(vg, 0, 0, W, H);
            }
        }
        return b;
    }

    static void DrawTinted(Graphics g, Image img, Rectangle dst, Rectangle src, float r, float gr, float bl, float a)
    {
        var cm = new ColorMatrix(new[] {
            new float[] { r, 0, 0, 0, 0 }, new float[] { 0, gr, 0, 0, 0 }, new float[] { 0, 0, bl, 0, 0 },
            new float[] { 0, 0, 0, a, 0 }, new float[] { 0, 0, 0, 0, 1 } });
        using (var ia = new ImageAttributes()) { ia.SetColorMatrix(cm); g.DrawImage(img, dst, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia); }
    }

    // The CEDA logo (emblem, "CEDA", "CIVIL EMERGENCY AND DEFENSE AGENCY") from the back of the CEDA
    // hazmat suit texture, where it's printed upside down in light grey on olive: light grey has blue,
    // the olive cloth has almost none, so the blue channel separates the logo. Returned white + alpha.
    static Bitmap CedaLogo(Bitmap suit)
    {
        if (suit == null) return null;
        double k = suit.Width / 2048.0;
        var crop = new Rectangle((int)(1604 * k), (int)(446 * k), (int)(322 * k), (int)(124 * k));
        var b = new Bitmap(crop.Width, crop.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b)) g.DrawImage(suit, new Rectangle(0, 0, crop.Width, crop.Height), crop, GraphicsUnit.Pixel);
        b.RotateFlip(RotateFlipType.Rotate180FlipNone);
        var bd = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        var px = new int[b.Width * b.Height]; Marshal.Copy(bd.Scan0, px, 0, px.Length);
        for (int i = 0; i < px.Length; i++)
        {
            int blue = px[i] & 255, a = Math.Max(0, Math.Min(255, (blue - 40) * 255 / 110));
            px[i] = (a << 24) | 0xFFFFFF;
        }
        Marshal.Copy(px, 0, bd.Scan0, px.Length); b.UnlockBits(bd);
        return Trim(b, 1000, 1000);
    }

    // The yellow "BIOHAZARD - INFECTIOUS SUBSTANCE" label (top of the game's biohazard decal).
    static Bitmap Sticker(Bitmap decal)
    {
        if (decal == null) return null;
        var top = new Rectangle(0, 0, decal.Width, decal.Height * 180 / 256);
        var b = new Bitmap(top.Width, top.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b)) g.DrawImage(decal, new Rectangle(0, 0, top.Width, top.Height), top, GraphicsUnit.Pixel);
        return Trim(b, 76, 104);
    }

    // Red rubber stamp, slightly patchy like real ink.
    Bitmap MakeStamp()
    {
        var b = new Bitmap(250, 86, PixelFormat.Format32bppArgb);
        // Own fonts: this runs on the loading thread while the window paints with the others.
        using (var fBig = new Font(fButton.FontFamily, 29f, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var fSm = new Font(fChip.FontFamily, 16f, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var red = Color.FromArgb(205, 196, 28, 34);
            using (var p = new Pen(red, 4)) g.DrawRectangle(p, 4, 4, 241, 77);
            using (var p = new Pen(red, 1.5f)) g.DrawRectangle(p, 10, 10, 229, 65);
            using (var br = new SolidBrush(red))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center })
            {
                g.DrawString("EVACUATION ROUTE", fBig, br, new RectangleF(0, 12, 250, 40), sf);
                g.DrawString("APPROVED  ·  C.E.D.A.", fSm, br, new RectangleF(0, 50, 250, 24), sf);
            }
        }
        // Ink patchiness from the tarp grain plus random specks.
        var rnd = new Random(7);
        var bd = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        var px = new int[b.Width * b.Height]; Marshal.Copy(bd.Scan0, px, 0, px.Length);
        for (int i = 0; i < px.Length; i++)
        {
            int a = (px[i] >> 24) & 255; if (a == 0) continue;
            double f = 0.62 + 0.38 * rnd.NextDouble(); if (rnd.Next(18) == 0) f *= 0.3;
            px[i] = ((int)(a * f) << 24) | (px[i] & 0xFFFFFF);
        }
        Marshal.Copy(px, 0, bd.Scan0, px.Length); b.UnlockBits(bd);
        return b;
    }

    // Crops transparent margins and scales down to fit maxW x maxH.
    static Bitmap Trim(Bitmap b, int maxW, int maxH)
    {
        int minX = b.Width, minY = b.Height, maxX = -1, maxY = -1;
        var bd = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var px = new int[b.Width * b.Height]; Marshal.Copy(bd.Scan0, px, 0, px.Length); b.UnlockBits(bd);
        for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++)
                if (((px[y * b.Width + x] >> 24) & 255) > 40) { if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y; }
        if (maxX < 0) return b;
        var crop = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
        double s = Math.Min(1.0, Math.Min((double)maxW / crop.Width, (double)maxH / crop.Height));
        int w = Math.Max(1, (int)(crop.Width * s)), h = Math.Max(1, (int)(crop.Height * s));
        var o = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(o)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(b, new Rectangle(0, 0, w, h), crop, GraphicsUnit.Pixel); }
        b.Dispose();
        return o;
    }

    void Repaint() { try { if (IsHandleCreated) BeginInvoke((Action)(() => Invalidate())); } catch { } }

    void BuildLayout()
    {
        rows.Clear();
        int y = TopY;
        string group = null;
        foreach (var c in Campaigns.All)
        {
            if (c.Game != group) { group = c.Game; y += GroupH; }
            rows.Add(Tuple.Create(new Rectangle(ListX, y, ListW, RowH - 4), c));
            y += RowH;
        }
        closeBtn = new Rectangle(W - 62, 26, 34, 34);
    }

    // ------------------------------------------------------------------ painting helpers
    // Paper / painted surface: the grain texture tinted to a colour (falls back to a flat fill).
    void Grained(Graphics g, Rectangle r, Color c, bool shadow = true)
    {
        if (shadow) using (var b = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillRectangle(b, r.X + 4, r.Y + 5, r.Width, r.Height);
        var gr = grain;
        if (gr == null) { using (var b = new SolidBrush(c)) g.FillRectangle(b, r); return; }
        var src = new Rectangle(Math.Max(0, Math.Min(W - r.Width, r.X)), Math.Max(0, Math.Min(H - r.Height, r.Y)), Math.Min(W, r.Width), Math.Min(H, r.Height));
        DrawTinted(g, gr, r, src, c.R / grainAvg, c.G / grainAvg, c.B / grainAvg, 1f);
    }

    static void Tape(Graphics g, float cx, float cy, float angle)
    {
        var st = g.Save();
        g.TranslateTransform(cx, cy); g.RotateTransform(angle);
        using (var b = new SolidBrush(Color.FromArgb(150, 228, 218, 186))) g.FillRectangle(b, -38, -11, 76, 22);
        using (var p = new Pen(Color.FromArgb(60, 120, 110, 80))) g.DrawRectangle(p, -38, -11, 76, 22);
        g.Restore(st);
    }

    static void Centered(Graphics g, string s, Font f, Color c, RectangleF r)
    {
        using (var b = new SolidBrush(c))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(s, f, b, r, sf);
    }

    static void Say(Graphics g, string s, Font f, Color c, float x, float y)
    {
        using (var b = new SolidBrush(c)) g.DrawString(s, f, b, x, y);
    }

    static void Badge(Graphics g, int n, Font f, Color fill, Color ink, float x, float y, float d)
    {
        using (var b = new SolidBrush(fill)) g.FillEllipse(b, x, y, d, d);
        Centered(g, n.ToString(), f, ink, new RectangleF(x, y + 1, d, d));
    }

    void Logo(Graphics g, Color c, float x, float y, float h)
    {
        var l = cedaLogo; if (l == null) return;
        float w = l.Width * h / l.Height;
        DrawTinted(g, l, new Rectangle((int)x, (int)y, (int)w, (int)h), new Rectangle(0, 0, l.Width, l.Height), c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);
    }
    float LogoWidth(float h) { var l = cedaLogo; return l == null ? 0 : l.Width * h / l.Height; }

    // ------------------------------------------------------------------ painting
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        if (background != null) g.DrawImage(background, 0, 0, W, H); else g.Clear(BackColor);

        // ---- header: an "EVACUATION NOTICE" sign
        var band = new Rectangle(20, 16, W - 40, 62);
        Grained(g, band, CedaRed);
        Say(g, "EVACUATION NOTICE", fBand, White, 34, 20);
        float tw = g.MeasureString("EVACUATION NOTICE", fBand).Width;
        Say(g, "LEFT 4 DEAD  ·  CO-OP SPLITSCREEN", fBandSmall, Color.FromArgb(255, 226, 214), 34 + tw + 6, 44);
        float lw = LogoWidth(44);
        Logo(g, White, closeBtn.X - 18 - lw, 25, 44);
        Centered(g, "✕", fBandSmall, hoverClose ? Ink : White, closeBtn);
        var strip = new Rectangle(20, 78, W - 40, 34);
        Grained(g, strip, Paper);
        Say(g, step2 ? "SURVIVOR IDENTIFICATION: EACH EVACUEE PICKS ONE SURVIVOR AND CONFIRMS IT:" : "PLEASE PROCEED TO THE FOLLOWING DESIGNATED EVACUATION ROUTE:", fStrip, Ink, 34, 86);
        const string who = "KEYBOARD + MOUSE: THE DELL   ·   SWITCH PRO + GYRO: THE CRTs";
        Say(g, who, fStripSmall, InkDim, W - 34 - g.MeasureString(who, fStripSmall).Width, 88);

        if (step2)
        {
            PaintStep2(g);
            PaintFooter(g, "CEDA ADVISORY:  EVERY EVACUEE CONFIRMS THEIR OWN SURVIVOR   ·   NO TWO EVACUEES MAY SHARE ONE   ·   ESC = BACK TO ROUTES");
            PaintLaunching(g);
            return;
        }

        // ---- the route list, a paper notice
        var last = rows[rows.Count - 1].Item1;
        var listPaper = new Rectangle(ListX - 16, TopY - 10, ListW + 32, last.Bottom - TopY + 22);
        Grained(g, listPaper, Paper);
        string group = null; int n = 0;
        foreach (var r in rows)
        {
            var c = r.Item2; var rc = r.Item1; n++;
            if (c.Game != group)
            {
                group = c.Game;
                var lab = new Rectangle(ListX - 4, rc.Y - GroupH + 3, ListW + 8, GroupH - 8);
                Grained(g, lab, Orange, false);
                int count = Campaigns.All.Count(x => x.Game == group);
                Say(g, "QUARANTINE ZONE:  " + group + "    ·    " + count + " ROUTES", fGroup, Ink, lab.X + 8, lab.Y + 1);
            }
            bool on = c == sel;
            if (on) Grained(g, new Rectangle(rc.X - 4, rc.Y, rc.Width + 8, rc.Height), CedaRed, false);
            else using (var p = new Pen(Color.FromArgb(55, Ink)) { DashStyle = DashStyle.Dot }) g.DrawLine(p, rc.X + 4, rc.Bottom + 1, rc.Right - 4, rc.Bottom + 1);
            Badge(g, n, fNum, on ? White : Ink, on ? CedaRed : White, rc.X + 2, rc.Y + 9, 22);
            var thumb = new Rectangle(rc.X + 32, rc.Y - 1, 84, 42);
            if (c.ThumbImg != null) g.DrawImage(c.ThumbImg, thumb);
            else using (var b = new SolidBrush(Color.FromArgb(60, Ink))) g.FillRectangle(b, thumb);
            using (var p = new Pen(on ? White : Ink)) g.DrawRectangle(p, thumb);
            Say(g, c.Id, fId, on ? White : Ink, rc.X + 126, rc.Y - 2);
            Say(g, c.Name.ToUpperInvariant() + "   ·   " + c.Maps.Length + " CHECKPOINTS", fSmall, on ? Color.FromArgb(255, 222, 210) : InkDim, rc.X + 128, rc.Y + 21);
            if (on) Say(g, "▶", fId, White, rc.Right - 24, rc.Y + 6);
        }
        if (biohazard != null)
        {
            var st = g.Save();
            g.TranslateTransform(listPaper.Right - 30, listPaper.Y + 6); g.RotateTransform(9);
            g.DrawImage(biohazard, -biohazard.Width / 2, -14, biohazard.Width, biohazard.Height);
            g.Restore(st);
        }

        // ---- the selected route: its poster pinned up, stamped
        var poster = new Rectangle(PrevX, TopY, PrevW, PosterH);
        Grained(g, Rectangle.Inflate(poster, 8, 8), Paper);
        if (sel.PosterImg != null) g.DrawImage(sel.PosterImg, poster);
        else if (sel.ThumbImg != null) g.DrawImage(sel.ThumbImg, poster);
        else using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(b, poster);
        using (var b = new SolidBrush(Color.FromArgb(205, 12, 12, 12))) g.FillRectangle(b, poster.X, poster.Bottom - 30, poster.Width, 30);
        int idx = Array.IndexOf(Campaigns.All, sel) + 1;
        Say(g, "ROUTE " + idx.ToString("00") + "   " + sel.Id, fCode, White, poster.X + 12, poster.Bottom - 24);
        string gm = sel.Game + "  ·  " + sel.Maps.Length + " CHECKPOINTS";
        Say(g, gm, fChipSub, Faint, poster.Right - 12 - g.MeasureString(gm, fChipSub).Width, poster.Bottom - 22);
        if (stamp != null)
        {
            var st = g.Save();
            g.TranslateTransform(poster.Right - 150, poster.Y + 70); g.RotateTransform(-9);
            g.DrawImage(stamp, -stamp.Width / 2, -stamp.Height / 2, stamp.Width, stamp.Height);
            g.Restore(st);
        }
        Tape(g, poster.X + 26, poster.Y - 4, -32);
        Tape(g, poster.Right - 26, poster.Y - 4, 32);

        // title art
        int ty = poster.Bottom + 18;
        if (sel.LogoImg != null) g.DrawImage(sel.LogoImg, PrevX, ty);
        else Say(g, sel.Name.ToUpperInvariant(), fBand, White, PrevX - 2, ty);

        // checkpoints (chapters) card - click one to start there
        chapterHits.Clear();
        var card = new Rectangle(PrevX - 6, ty + 82, 380, 34 + sel.Chapters.Length * 26);
        Grained(g, card, Paper);
        Say(g, "DESIGNATED CHECKPOINTS", fCardHead, Ink, card.X + 12, card.Y + 6);
        Logo(g, Ink, card.Right - 12 - LogoWidth(20), card.Y + 5, 20);
        using (var p = new Pen(CedaRed, 2)) g.DrawLine(p, card.X + 12, card.Y + 28, card.Right - 12, card.Y + 28);
        for (int i = 0; i < sel.Chapters.Length; i++)
        {
            var rc = new Rectangle(card.X + 6, card.Y + 32 + i * 26, card.Width - 12, 25);
            chapterHits.Add(Tuple.Create(rc, i));
            bool hv = i == hoverChapter;
            if (hv) Grained(g, rc, CedaRed, false);
            Badge(g, i + 1, fNum, hv ? White : Ink, hv ? CedaRed : White, rc.X + 6, rc.Y + 2, 20);
            Say(g, sel.Chapters[i].ToUpperInvariant(), fChapter, hv ? White : Ink, rc.X + 34, rc.Y + 3);
            if (hv) Say(g, "START HERE ▶", fChipSub, White, rc.Right - 84, rc.Y + 6);
        }

        // begin evacuation (or, with the survivor step, go on to it)
        playBtn = new Rectangle(PrevX + PrevW - 306, ty + 88, 306, 64);
        Grained(g, playBtn, hoverPlay ? CedaRedHi : CedaRed);
        using (var p = new Pen(Color.FromArgb(hoverPlay ? 255 : 200, White), 2)) g.DrawRectangle(p, Rectangle.Inflate(playBtn, -5, -5));
        Centered(g, survivorStep ? "CHOOSE SURVIVORS  ▶" : "BEGIN EVACUATION  ▶", fButton, White, playBtn);

        // threat level (difficulty), colour-coded like an emergency advisory
        chipHits.Clear();
        int chipW = 72, cx = playBtn.Right - (chipW * 4 + 6 * 3), chipY = playBtn.Bottom + 34;
        Say(g, "THREAT LEVEL  (DIFFICULTY)", fChipSub, Faint, cx, chipY - 18);
        for (int i = 0; i < 4; i++)
        {
            var rc = new Rectangle(cx + i * (chipW + 6), chipY, chipW, 42);
            chipHits.Add(Tuple.Create(rc, i));
            bool on = i == diff, hv = i == hoverChip;
            var col = ThreatCol[i];
            if (on) Grained(g, rc, col);
            else using (var b = new SolidBrush(Color.FromArgb(hv ? 150 : 95, col.R / 2, col.G / 2, col.B / 2))) g.FillRectangle(b, rc);
            using (var p = new Pen(on ? White : Color.FromArgb(hv ? 200 : 90, col), on ? 2 : 1)) g.DrawRectangle(p, rc);
            Color ink = on ? (ThreatInk[i] ? Ink : White) : Color.FromArgb(hv ? 240 : 190, White);
            Centered(g, Threat[i], fChip, ink, new RectangleF(rc.X, rc.Y + 2, rc.Width, 22));
            Centered(g, DiffNames[i], fChipSub, ink, new RectangleF(rc.X, rc.Y + 21, rc.Width, 18));
        }

        // ---- footer: an orange quarantine strip
        PaintFooter(g, survivorStep
            ? "CEDA ADVISORY:  CLEAN HANDS SAVE LIVES   ·   CLICK A ROUTE (OR A CHECKPOINT), THEN CHOOSE SURVIVORS   ·   ↑ ↓ CHOOSE   ENTER NEXT   ESC CLOSES"
            : "CEDA ADVISORY:  CLEAN HANDS SAVE LIVES   ·   CLICK A ROUTE TO BEGIN   ·   CLICK A CHECKPOINT TO START THERE   ·   ↑ ↓ CHOOSE   ENTER STARTS   ESC CLOSES");
        PaintLaunching(g);
    }

    void PaintFooter(Graphics g, string text)
    {
        var foot = new Rectangle(20, H - 34, W - 40, 26);
        Grained(g, foot, Orange);
        Say(g, text, fFoot, Ink, foot.X + 10, foot.Y + 4);
        if (lanLine != null)
        {
            // Third survivor over the LAN (e.g. a Steam Deck on the same Wi-Fi): what to type in its console.
            float cw = g.MeasureString(lanLine, fCode).Width;
            float x = foot.Right - 10 - cw;
            Say(g, lanLine, fCode, Ink, x, foot.Y + 4);
            const string label = "3RD SURVIVOR (STEAM DECK):";
            Say(g, label, fFoot, Ink, x - 6 - g.MeasureString(label, fFoot).Width, foot.Y + 4);
        }
    }

    void PaintLaunching(Graphics g)
    {
        if (!launching) return;
        using (var b = new SolidBrush(Color.FromArgb(205, 0, 0, 0))) g.FillRectangle(b, 0, 0, W, H);
        var lb = new Rectangle(160, H / 2 - 70, W - 320, 140);
        Grained(g, lb, CedaRed);
        using (var p = new Pen(White, 2)) g.DrawRectangle(p, Rectangle.Inflate(lb, -7, -7));
        Centered(g, "PROCEED TO EVACUATION ROUTE", fBandSmall, Color.FromArgb(255, 226, 214), new RectangleF(lb.X, lb.Y + 14, lb.Width, 30));
        Centered(g, sel.Name.ToUpperInvariant(), fBand, White, new RectangleF(lb.X, lb.Y + 44, lb.Width, 60));
        string sub = "STARTING CO-OP SPLITSCREEN…";
        if (Result != null && Result.KbSurvivor >= 0)
            sub = "PLAYER 1: " + Survivors.Name(sel, Result.KbSurvivor).ToUpperInvariant() + "   ·   PLAYER 2: " +
                  Survivors.Name(sel, Result.PadSurvivor).ToUpperInvariant() + "   ·   " + sub;
        Centered(g, sub, fChipSub, Color.FromArgb(255, 226, 214), new RectangleF(lb.X, lb.Y + 104, lb.Width, 24));
    }

    // ------------------------------------------------------------------ survivor step
    Bitmap Portrait(int i) { return (Survivors.IsL4D1(sel) ? art1 : art2)[i]; }
    int Other(int p) { return 1 - p; }
    bool TakenFor(int p, int i) { return confirmed[Other(p)] && pick[Other(p)] == i; }   // the other player has confirmed it

    void PaintStep2(Graphics g)
    {
        // the chosen route, threat level and a way back
        var rec = new Rectangle(20, 124, W - 40, 62);
        Grained(g, rec, Paper);
        var thumb = new Rectangle(rec.X + 12, rec.Y + 10, 84, 42);
        if (sel.ThumbImg != null) g.DrawImage(sel.ThumbImg, thumb);
        else using (var b = new SolidBrush(Color.FromArgb(60, Ink))) g.FillRectangle(b, thumb);
        using (var p = new Pen(Ink)) g.DrawRectangle(p, thumb);
        int idx = Array.IndexOf(Campaigns.All, sel) + 1;
        Say(g, "ROUTE " + idx.ToString("00") + "   " + sel.Id, fId, Ink, thumb.Right + 12, rec.Y + 6);
        Say(g, "CHECKPOINT " + (chapterSel + 1) + " OF " + sel.Maps.Length + ":  " + sel.Chapters[chapterSel].ToUpperInvariant() + "   ·   " + sel.Game + " SURVIVORS",
            fSmall, InkDim, thumb.Right + 14, rec.Y + 34);

        backBtn = new Rectangle(rec.Right - 12 - 150, rec.Y + 10, 150, 42);
        Grained(g, backBtn, hoverBack ? CedaRed : Ink, false);
        Centered(g, "◀  ROUTES", fChip, White, backBtn);
        var chip = new Rectangle(backBtn.X - 14 - 112, rec.Y + 10, 112, 42);
        Grained(g, chip, ThreatCol[diff], false);
        Color ci = ThreatInk[diff] ? Ink : White;
        Centered(g, "THREAT: " + Threat[diff], fChip, ci, new RectangleF(chip.X, chip.Y + 2, chip.Width, 22));
        Centered(g, DiffNames[diff], fChipSub, ci, new RectangleF(chip.X, chip.Y + 21, chip.Width, 18));

        string status = confirmed[0] && confirmed[1] ? "BOTH CONFIRMED  ·  STARTING"
            : confirmed[0] ? "WAITING FOR PLAYER 2 (SWITCH PRO)"
            : confirmed[1] ? "WAITING FOR PLAYER 1 (KEYBOARD)" : "WAITING FOR BOTH PLAYERS";
        var sz = g.MeasureString(status, fCardHead);
        Say(g, status, fCardHead, confirmed[0] && confirmed[1] ? Cleared : CedaRed, chip.X - 18 - sz.Width, rec.Y + 20);

        int top = rec.Bottom + 22, bottom = H - 34 - 16, pw = (W - 40 - 28) / 2;
        hits.Clear();
        DrawPlayerPanel(g, new Rectangle(20, top, pw, bottom - top), 0, pf, true, hits);
        DrawPlayerPanel(g, new Rectangle(20 + pw + 28, top, pw, bottom - top), 1, pf, true, hits);
    }

    // One player's survivor card: a red notice band with who it is, the four portraits, the pick and the
    // Confirm button. Drawn on the picker (both players) and, larger, on the CRTs (player 2 only).
    void DrawPlayerPanel(Graphics g, Rectangle r, int p, PanelFonts f, bool identity, List<SurvivorHit> into)
    {
        bool conf = confirmed[p];
        int cur = pick[p];
        string curName = Survivors.Name(sel, cur).ToUpperInvariant();
        bool curTaken = TakenFor(p, cur);
        float k = f.K;

        // band
        int bandH = (int)(60 * k);
        var band = new Rectangle(r.X, r.Y, r.Width, bandH);
        Grained(g, band, conf ? Cleared : CedaRed);
        Say(g, PlayerTitle[p], f.Title, White, band.X + 14 * k, band.Y + (bandH - f.Title.Height) / 2f);
        float tw = g.MeasureString(PlayerTitle[p], f.Title).Width;
        Say(g, PlayerDevice[p], f.Sub, Color.FromArgb(255, 226, 214), band.X + 14 * k + tw + 4, band.Y + (bandH - f.Sub.Height) / 2f + 3 * k);
        string state = conf ? "CONFIRMED ✓" : "CHOOSING";
        var ssz = g.MeasureString(state, f.Name);
        Say(g, state, f.Name, White, band.Right - 14 * k - ssz.Width, band.Y + (bandH - f.Name.Height) / 2f);

        // body
        var body = new Rectangle(r.X, band.Bottom, r.Width, r.Height - bandH);
        Grained(g, body, Paper);
        int mg = (int)(18 * k), gap = (int)(12 * k);
        int cw = (body.Width - 2 * mg - 3 * gap) / 4;
        int nameH = (int)(f.Name.Height + 12 * k);
        int idH = identity ? (int)(f.Big.Height + f.Small.Height + 18 * k) : 0;
        int btnH = (int)(62 * k);
        int hintLines = identity ? 2 : 1;
        int hintH = (int)(hintLines * (f.Small.Height + 2) + 4 * k);
        int fixedH = mg + nameH + gap + idH + btnH + gap + hintH + mg;
        int avail = body.Height - fixedH;
        int ch = Math.Max(Math.Min(avail, (int)(cw * 1.5)), (int)(cw * 0.9));
        int extra = Math.Max(0, avail - ch);
        int y = body.Y + mg + extra / 4;

        for (int i = 0; i < 4; i++)
        {
            var card = new Rectangle(body.X + mg + i * (cw + gap), y, cw, ch);
            var plate = new Rectangle(card.X, card.Bottom, cw, nameH);
            bool selHere = cur == i, taken = TakenFor(p, i), otherHere = !taken && pick[Other(p)] == i;
            bool hv = into == hits && hoverHit != null && hoverHit.Kind == 0 && hoverHit.Player == p && hoverHit.Index == i;
            into.Add(new SurvivorHit { Rect = Rectangle.Union(card, plate), Kind = 0, Player = p, Index = i });

            // portrait, cropped from the 256x256 art to the card's shape (keeping the head in view)
            var art = Portrait(i);
            if (art != null)
            {
                float a = (float)ch / cw;
                RectangleF src = a >= 1 ? new RectangleF((art.Width - art.Width / a) / 2, 0, art.Width / a, art.Height)
                                        : new RectangleF(0, 0, art.Width, art.Height * a);
                g.DrawImage(art, card, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel);
            }
            else using (var b = new SolidBrush(Color.FromArgb(70, Ink))) g.FillRectangle(b, card);
            if (taken)
            {
                using (var b = new SolidBrush(Color.FromArgb(185, 12, 12, 12))) g.FillRectangle(b, card);
                Centered(g, "TAKEN", f.Title, Color.FromArgb(230, White), new RectangleF(card.X, card.Y + ch / 2 - f.Title.Height, cw, f.Title.Height + 4));
                Centered(g, "BY " + PlayerTitle[Other(p)], f.Tag, Faint, new RectangleF(card.X, card.Y + ch / 2 + 2, cw, f.Tag.Height + 4));
            }
            else if (hv && !selHere) using (var b = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillRectangle(b, card);
            if (otherHere)
            {
                // the other player is looking at this one too (not confirmed yet): whoever confirms first gets it
                string tag = PlayerTitle[Other(p)] + "'S PICK";
                var tsz = g.MeasureString(tag, f.Tag);
                var tr = new RectangleF(card.Right - tsz.Width - 8 * k, card.Y + 6 * k, tsz.Width + 4, tsz.Height);
                using (var b = new SolidBrush(Color.FromArgb(215, Ink))) g.FillRectangle(b, tr);
                Say(g, tag, f.Tag, White, tr.X + 2, tr.Y);
            }
            Color frame = selHere ? (conf ? Cleared : CedaRed) : Ink;
            using (var pen = new Pen(frame, selHere ? 5 * k : 1)) g.DrawRectangle(pen, card);

            // name plate
            if (selHere) Grained(g, plate, conf ? Cleared : CedaRed, false);
            string nm = Survivors.Name(sel, i).ToUpperInvariant();
            Centered(g, (selHere ? "▶ " : "") + nm + (selHere ? " ◀" : ""), f.Name, selHere ? White : taken ? Disabled : Ink, plate);

            if (selHere && conf)
            {
                // rubber stamp over the confirmed survivor
                var st = g.Save();
                g.TranslateTransform(card.X + cw / 2f, card.Y + ch * 0.62f); g.RotateTransform(-12);
                var sr = new RectangleF(-cw * 0.46f, -f.Name.Height * 0.9f, cw * 0.92f, f.Name.Height * 1.8f);
                using (var b = new SolidBrush(Color.FromArgb(170, 236, 232, 220))) g.FillRectangle(b, sr);
                using (var pen = new Pen(Cleared, 3 * k)) g.DrawRectangle(pen, sr.X, sr.Y, sr.Width, sr.Height);
                Centered(g, "CONFIRMED", f.Name, Cleared, sr);
                g.Restore(st);
            }
        }
        y += ch + nameH + gap + extra / 4;

        // identity line: the pick, big, and what it needs
        if (identity)
        {
            Say(g, curName, f.Big, conf ? Cleared : curTaken ? Disabled : Ink, body.X + mg - 2, y);
            float nw = g.MeasureString(curName, f.Big).Width;
            string sub = conf ? "IDENTITY CONFIRMED.  CHANGE THE PICK TO CANCEL IT."
                : curTaken ? curName + " IS TAKEN BY " + PlayerTitle[Other(p)] + ".  CHOOSE ANOTHER SURVIVOR."
                : "AWAITING CONFIRMATION.";
            Say(g, sub, f.Small, curTaken && !conf ? CedaRed : InkDim, body.X + mg + nw + 6 * k, y + f.Big.Height - f.Small.Height - 8 * k);
            y += idH;
        }

        // confirm button
        var btn = new Rectangle(body.X + mg, y, body.Width - 2 * mg, btnH);
        bool bh = into == hits && hoverHit != null && hoverHit.Kind == 1 && hoverHit.Player == p;
        into.Add(new SurvivorHit { Rect = btn, Kind = 1, Player = p });
        string label;
        if (conf) { Grained(g, btn, bh ? ClearedHi : Cleared, false); label = "✓  CONFIRMED: " + curName; }
        else if (curTaken) { Grained(g, btn, Disabled, false); label = curName + " IS TAKEN"; }
        else { Grained(g, btn, bh ? CedaRedHi : CedaRed, false); label = "CONFIRM " + curName + "  ✓"; }
        using (var pen = new Pen(Color.FromArgb(curTaken && !conf ? 110 : bh ? 255 : 200, White), 2)) g.DrawRectangle(pen, Rectangle.Inflate(btn, -5, -5));
        Centered(g, label, f.Button, curTaken && !conf ? Color.FromArgb(200, White) : White, btn);
        y += btnH + gap + extra / 4;

        // controls
        string n = notice[p] != null && DateTime.Now < noticeUntil[p] ? notice[p] : null;
        if (p == 0)
        {
            Say(g, n ?? "MOUSE: CLICK A SURVIVOR, THEN CONFIRM   ·   KEYS: ← → OR A / D CHOOSE   ·   ENTER CONFIRMS", f.Small, n != null ? CedaRed : InkDim, body.X + mg, y);
            if (hintLines > 1) Say(g, "BACKSPACE CANCELS THE CONFIRMATION   ·   ESC GOES BACK TO THE ROUTES", f.Small, InkDim, body.X + mg, y + f.Small.Height + 2);
        }
        else
        {
            Say(g, n ?? "SWITCH PRO: ◀ ▶ (D-PAD OR LEFT STICK) CHOOSE   ·   A OR B CONFIRMS   ·   X OR Y CANCELS", f.Small, n != null ? CedaRed : InkDim, body.X + mg, y);
            if (hintLines > 1)
            {
                string seen = this.pad == null ? null : this.pad.Seen;
                Say(g, seen != null ? "CONTROLLER HEARD (" + seen.ToUpperInvariant() + ")   ·   THE MOUSE WORKS HERE TOO"
                                   : "NO CONTROLLER INPUT YET: TURN THE SWITCH PRO ON, OR USE THE MOUSE ON THIS CARD",
                    f.Small, seen != null ? Cleared : InkDim, body.X + mg, y + f.Small.Height + 2);
            }
        }
    }

    void Changed()
    {
        Invalidate();
        if (mirror != null && mirror.Visible) mirror.Invalidate();
    }

    void Notice(int p, string text) { notice[p] = text; noticeUntil[p] = DateTime.Now.AddSeconds(3); Changed(); }

    // Pick survivor i for player p. A survivor the other player has confirmed can't be picked; changing a
    // confirmed pick cancels the confirmation.
    void Choose(int p, int i)
    {
        if (TakenFor(p, i)) { Notice(p, Survivors.Name(sel, i).ToUpperInvariant() + " IS TAKEN BY " + PlayerTitle[Other(p)] + ". CHOOSE ANOTHER."); return; }
        if (pick[p] == i) return;
        pick[p] = i; confirmed[p] = false;
        Changed();
    }

    void MovePick(int p, int dir)
    {
        int i = pick[p];
        for (int n = 0; n < 4; n++)
        {
            i = (i + dir + 4) % 4;
            if (!TakenFor(p, i)) { Choose(p, i); return; }
        }
    }

    void Confirm(int p)
    {
        if (confirmed[p]) return;
        if (TakenFor(p, pick[p])) { Notice(p, Survivors.Name(sel, pick[p]).ToUpperInvariant() + " IS TAKEN BY " + PlayerTitle[Other(p)] + ". CHOOSE ANOTHER."); return; }
        confirmed[p] = true;
        Changed();
        if (confirmed[0] && confirmed[1] && pick[0] != pick[1]) Go(chapterSel);
    }

    void Unconfirm(int p) { if (!confirmed[p]) return; confirmed[p] = false; Changed(); }

    void EnterStep2(int chapter)
    {
        chapterSel = chapter;
        confirmed[0] = confirmed[1] = false;
        if (pick[0] == pick[1]) pick[0] = (pick[1] + 2) % 4;
        step2 = true; step2Since = DateTime.Now;
        hoverHit = null; hoverBack = false;
        Cursor = Cursors.Default;
        ShowMirror(true);
        Changed();
    }

    void LeaveStep2()
    {
        step2 = false; confirmed[0] = confirmed[1] = false;
        ShowMirror(false);
        Invalidate();
    }

    // Input that arrives right after the step opens is the same key/button press that opened it.
    bool Settled() { return step2 && !launching && (DateTime.Now - step2Since).TotalMilliseconds > 350; }

    void OnPad(PadAction a)
    {
        if (!Settled()) return;
        switch (a)
        {
            case PadAction.Left: MovePick(1, -1); break;
            case PadAction.Right: MovePick(1, 1); break;
            case PadAction.Confirm: Confirm(1); break;
            case PadAction.Cancel: Unconfirm(1); break;
        }
    }

    void OnKeyboard(Keys k)
    {
        if (!Settled()) return;
        switch (k)
        {
            case Keys.Left: case Keys.A: MovePick(0, -1); break;
            case Keys.Right: case Keys.D: MovePick(0, 1); break;
            case Keys.Enter: case Keys.Space: Confirm(0); break;
            case Keys.Back: Unconfirm(0); break;
            case Keys.Escape: if (confirmed[0]) Unconfirm(0); else LeaveStep2(); break;
        }
    }

    void HitClicked(SurvivorHit h)
    {
        if (h.Kind == 0) Choose(h.Player, h.Index);
        else if (confirmed[h.Player]) Unconfirm(h.Player);
        else Confirm(h.Player);
    }

    // ---- the CRT copy of player 2's card
    void ShowMirror(bool on)
    {
        if (!on) { if (mirror != null) mirror.Hide(); return; }
        if (mirror == null)
        {
            var mine = Screen.FromRectangle(Bounds);
            var others = Screen.AllScreens.Where(s => s.DeviceName != mine.DeviceName).ToList();
            var crt = others.FirstOrDefault(s => !string.IsNullOrEmpty(ctrlScreen) && s.DeviceName.Equals(ctrlScreen, StringComparison.OrdinalIgnoreCase))
                   ?? others.OrderByDescending(s => s.Bounds.Width * s.Bounds.Height).FirstOrDefault();
            if (crt == null) return;
            mirror = new SurvivorMirror(this, crt.Bounds);
        }
        mirror.Show();
        mirror.Invalidate();
    }

    public void PaintMirror(Graphics g, Size size)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (background != null) g.DrawImage(background, 0, 0, size.Width, size.Height); else g.Clear(BackColor);
        // Kept inside the TVs' visible area.
        int mx = size.Width * 4 / 100, my = size.Height * 5 / 100;
        var top = new Rectangle(mx, my, size.Width - 2 * mx, (int)(40 * pfBig.K));
        Grained(g, top, Paper);
        Say(g, "SURVIVOR IDENTIFICATION   ·   " + sel.Name.ToUpperInvariant() + "   ·   " + sel.Chapters[chapterSel].ToUpperInvariant(),
            pfBig.Sub, Ink, top.X + 12, top.Y + (top.Height - pfBig.Sub.Height) / 2f);
        string other = confirmed[0] ? "PLAYER 1: " + Survivors.Name(sel, pick[0]).ToUpperInvariant() + " ✓" : "PLAYER 1 IS CHOOSING";
        var osz = g.MeasureString(other, pfBig.Sub);
        Say(g, other, pfBig.Sub, confirmed[0] ? Cleared : InkDim, top.Right - 12 - osz.Width, top.Y + (top.Height - pfBig.Sub.Height) / 2f);
        mirrorHits.Clear();
        DrawPlayerPanel(g, new Rectangle(mx, top.Bottom + 10, size.Width - 2 * mx, size.Height - my - top.Bottom - 10), 1, pfBig, false, mirrorHits);
        if (launching)
        {
            using (var b = new SolidBrush(Color.FromArgb(205, 0, 0, 0))) g.FillRectangle(b, 0, 0, size.Width, size.Height);
            Centered(g, "STARTING CO-OP SPLITSCREEN…", pfBig.Title, White, new RectangleF(0, 0, size.Width, size.Height));
        }
    }

    public void MirrorClick(Point pt)
    {
        if (!Settled()) return;
        var h = mirrorHits.FirstOrDefault(x => x.Rect.Contains(pt));
        if (h != null) HitClicked(h);
    }

    // ------------------------------------------------------------------ input
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging) { Location = new Point(Location.X + e.X - dragFrom.X, Location.Y + e.Y - dragFrom.Y); return; }
        if (step2)
        {
            var h = hits.FirstOrDefault(x => x.Rect.Contains(e.Location) && !(x.Kind == 0 && TakenFor(x.Player, x.Index)));
            bool bk = backBtn.Contains(e.Location), cl2 = closeBtn.Contains(e.Location);
            if (!SameHit(h, hoverHit) || bk != hoverBack || cl2 != hoverClose) { hoverHit = h; hoverBack = bk; hoverClose = cl2; Invalidate(); }
            Cursor = h != null || bk || cl2 ? Cursors.Hand : Cursors.Default;
            return;
        }
        bool repaint = false;
        var row = rows.FirstOrDefault(r => r.Item1.Contains(e.Location));
        if (row != null && row.Item2 != sel) { sel = row.Item2; hoverChapter = -1; repaint = true; }
        int hc = chapterHits.Where(h => h.Item1.Contains(e.Location)).Select(h => h.Item2).DefaultIfEmpty(-1).First();
        int hp = chipHits.Where(h => h.Item1.Contains(e.Location)).Select(h => h.Item2).DefaultIfEmpty(-1).First();
        bool pl = playBtn.Contains(e.Location), cl = closeBtn.Contains(e.Location);
        if (hc != hoverChapter || hp != hoverChip || pl != hoverPlay || cl != hoverClose) { hoverChapter = hc; hoverChip = hp; hoverPlay = pl; hoverClose = cl; repaint = true; }
        Cursor = row != null || hc >= 0 || hp >= 0 || pl || cl ? Cursors.Hand : Cursors.Default;
        if (repaint) Invalidate();
    }

    static bool SameHit(SurvivorHit a, SurvivorHit b)
    {
        if (a == null || b == null) return a == b;
        return a.Kind == b.Kind && a.Player == b.Player && a.Index == b.Index;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || launching) return;
        if (closeBtn.Contains(e.Location)) { Close(); return; }
        if (step2)
        {
            if (backBtn.Contains(e.Location)) { LeaveStep2(); return; }
            var h = hits.FirstOrDefault(x => x.Rect.Contains(e.Location));
            if (h != null) { if (Settled()) HitClicked(h); return; }
            if (e.Y < 112) { dragging = true; dragFrom = e.Location; }
            return;
        }
        var row = rows.FirstOrDefault(r => r.Item1.Contains(e.Location));
        if (row != null) { sel = row.Item2; Launch(0); return; }
        var ch = chapterHits.FirstOrDefault(h => h.Item1.Contains(e.Location));
        if (ch != null) { Launch(ch.Item2); return; }
        if (playBtn.Contains(e.Location)) { Launch(0); return; }
        var chip = chipHits.FirstOrDefault(h => h.Item1.Contains(e.Location));
        if (chip != null) { diff = chip.Item2; Invalidate(); return; }
        if (e.Y < 112) { dragging = true; dragFrom = e.Location; }
    }

    protected override void OnMouseUp(MouseEventArgs e) { dragging = false; }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // In the survivor step the keys come from Raw Input instead (PadInput), which can tell the real
        // keyboard (player 1) from the keys Steam types for the controller (player 2).
        if (launching || step2) return;
        int i = Array.IndexOf(Campaigns.All, sel);
        switch (e.KeyCode)
        {
            case Keys.Escape: Close(); break;
            case Keys.Up: sel = Campaigns.All[(i + Campaigns.All.Length - 1) % Campaigns.All.Length]; Invalidate(); break;
            case Keys.Down: sel = Campaigns.All[(i + 1) % Campaigns.All.Length]; Invalidate(); break;
            case Keys.Left: diff = Math.Max(0, diff - 1); Invalidate(); break;
            case Keys.Right: diff = Math.Min(3, diff + 1); Invalidate(); break;
            case Keys.Enter: case Keys.Space: Launch(0); break;
        }
    }

    // Raw Input (WM_INPUT) for PadInput.
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == PadInput.WM_INPUT && pad != null) { try { pad.HandleRawInput(m.LParam); } catch { } }
        base.WndProc(ref m);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!survivorStep || pad != null) return;
        try
        {
            pad = new PadInput(this);
            pad.Pressed += OnPad;
            pad.KeyboardKey += OnKeyboard;
        }
        catch { pad = null; }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (pad != null) { pad.Dispose(); pad = null; }
        if (mirror != null) { mirror.Close(); mirror.Dispose(); mirror = null; }
        base.OnFormClosed(e);
    }

    // A route (and chapter) was chosen: on to the survivor step, or straight to the game without it.
    void Launch(int chapter)
    {
        if (survivorStep) EnterStep2(chapter);
        else Go(chapter);
    }

    void Go(int chapter)
    {
        launching = true;
        Result = new PickResult { Campaign = sel, Map = sel.Maps[chapter], Chapter = sel.Chapters[chapter], Difficulty = DiffValues[diff] };
        if (survivorStep) { Result.KbSurvivor = pick[0]; Result.PadSurvivor = pick[1]; }
        Changed(); Update();
        var t = new System.Windows.Forms.Timer { Interval = survivorStep ? 1100 : 650 };
        t.Tick += (s, e) => { t.Stop(); Close(); };
        t.Start();
    }

    // survivorStep: show the survivor step; kbLast / padLast = the last confirmed picks (index 0-3, -1 = none);
    // ctrlScreen = the controller player's monitor (\\.\DISPLAYn) for the CRT copy of player 2's card, blank = auto.
    public static PickResult Show(string game, string lastId, string difficulty, string lanLine, bool survivorStep, int kbLast, int padLast, string ctrlScreen)
    {
        using (var f = new CampaignPicker(game, lastId, difficulty, survivorStep, kbLast, padLast, ctrlScreen))
        {
            f.lanLine = lanLine;
            Application.Run(f);
            return f.Result;
        }
    }
}

sealed class SurvivorHit { public Rectangle Rect; public int Kind, Player, Index; }   // Kind 0 = a survivor card, 1 = the Confirm button

// Fonts for a player's survivor card, at a scale (1 on the picker, larger on the CRTs).
sealed class PanelFonts
{
    public readonly float K;
    public readonly Font Title, Sub, Name, Small, Button, Tag, Big;
    public PanelFonts(string head, string cond, string condLight, float k)
    {
        K = k;
        Title = new Font(head, 34f * k, FontStyle.Regular, GraphicsUnit.Pixel);
        Big = new Font(head, 40f * k, FontStyle.Regular, GraphicsUnit.Pixel);
        Button = new Font(head, 25f * k, FontStyle.Regular, GraphicsUnit.Pixel);
        Sub = new Font(cond, 17f * k, FontStyle.Regular, GraphicsUnit.Pixel);
        Name = new Font(cond, 21f * k, FontStyle.Regular, GraphicsUnit.Pixel);
        Tag = new Font(cond, 13f * k, FontStyle.Regular, GraphicsUnit.Pixel);
        Small = new Font(condLight, 14f * k, FontStyle.Regular, GraphicsUnit.Pixel);
    }
}

// Player 2's survivor card, full screen on the CRT output, so the controller player can pick while
// looking at their own screen. It never takes the focus from the picker (the keyboard player's window);
// the mouse works on it too.
sealed class SurvivorMirror : Form
{
    readonly CampaignPicker picker;

    public SurvivorMirror(CampaignPicker picker, Rectangle bounds)
    {
        this.picker = picker;
        Text = "L4D2 Co-Op Mod - Player 2";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(30, 33, 35);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x00000080 /* WS_EX_TOOLWINDOW */ | 0x00000008 /* WS_EX_TOPMOST */;
            return cp;
        }
    }

    protected override void OnPaint(PaintEventArgs e) { picker.PaintMirror(e.Graphics, ClientSize); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) picker.MirrorClick(e.Location); }
}
