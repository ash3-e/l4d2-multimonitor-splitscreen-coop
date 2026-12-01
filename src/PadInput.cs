// Controller input for the picker's survivor step (CampaignPicker.cs), outside the game.
//
// Before the game starts, the Switch Pro isn't an XInput pad: Steam Input owns it and, on the desktop,
// applies Steam's "Desktop Configuration", which turns the pad into keyboard and mouse input (d-pad and
// left stick = arrow keys, a face button = Enter, right stick = mouse, triggers = clicks). So the
// picker listens to the controller three ways, and treats all of them as the controller player:
//   1. Windows Raw Input from the Pro Controller itself (HID, Nintendo vendor id 057E). Raw Input gets a
//      copy of every report even while Steam has the device open. Both report formats are read: the
//      full 0x30 report (what Steam switches the pad to) and the plain 0x3F report (without Steam).
//   2. Keys that Steam's desktop layout types for the pad. Raw Input tells them apart from the real
//      keyboard: injected keys (SendInput) arrive with no device handle (hDevice = 0).
//   3. XInput, for an Xbox-style pad (e.g. if Steam ever hands the launcher an emulated one).
// The same press can arrive by more than one route (HID report, then Steam's key a few ms later), so a
// repeat of the same action from another route within 250 ms is dropped.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

enum PadAction { Left, Right, Confirm, Cancel }

sealed class PadInput : IDisposable
{
    public event Action<PadAction> Pressed;    // the controller player (UI thread)
    public event Action<Keys> KeyboardKey;      // a real keyboard key went down (UI thread)
    public string Seen;                         // what was heard from the controller so far, for the picker's status line

    readonly Timer xinputTimer;
    readonly Dictionary<IntPtr, int> devKind = new Dictionary<IntPtr, int>();   // 1 = Nintendo pad, 0 = other
    PadAction lastAction; DateTime lastActionAt; string lastSource;
    // Previous state per route, for press edges.
    int hidButtons, xButtons; int hidStick, xStick;     // stick: -1 left, 0 centre, 1 right
    bool xinputOk = true;

    public PadInput(Control target)
    {
        var rid = new RAWINPUTDEVICE[]
        {
            new RAWINPUTDEVICE { usUsagePage = 1, usUsage = 4, dwFlags = RIDEV_INPUTSINK, hwndTarget = target.Handle },   // joystick
            new RAWINPUTDEVICE { usUsagePage = 1, usUsage = 5, dwFlags = RIDEV_INPUTSINK, hwndTarget = target.Handle },   // gamepad
            new RAWINPUTDEVICE { usUsagePage = 1, usUsage = 6, dwFlags = 0, hwndTarget = target.Handle },                 // keyboard (foreground)
        };
        RegisterRawInputDevices(rid, (uint)rid.Length, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
        xinputTimer = new Timer { Interval = 40 };
        xinputTimer.Tick += (s, e) => PollXInput();
        xinputTimer.Start();
    }

    public void Dispose()
    {
        xinputTimer.Stop(); xinputTimer.Dispose();
        var rid = new RAWINPUTDEVICE[]
        {
            new RAWINPUTDEVICE { usUsagePage = 1, usUsage = 4, dwFlags = RIDEV_REMOVE },
            new RAWINPUTDEVICE { usUsagePage = 1, usUsage = 5, dwFlags = RIDEV_REMOVE },
            new RAWINPUTDEVICE { usUsagePage = 1, usUsage = 6, dwFlags = RIDEV_REMOVE },
        };
        try { RegisterRawInputDevices(rid, (uint)rid.Length, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE))); } catch { }
    }

    void Fire(PadAction a, string source)
    {
        var now = DateTime.UtcNow;
        if (a == lastAction && source != lastSource && (now - lastActionAt).TotalMilliseconds < 250) return;
        lastAction = a; lastActionAt = now; lastSource = source;
        var h = Pressed; if (h != null) h(a);
    }

    // ------------------------------------------------------------------ raw input (WM_INPUT)
    public const int WM_INPUT = 0x00FF;

    public void HandleRawInput(IntPtr lParam)
    {
        uint size = 0, hdr = (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER));
        if (GetRawInputData(lParam, RID_INPUT, IntPtr.Zero, ref size, hdr) != 0 || size == 0) return;
        IntPtr buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputData(lParam, RID_INPUT, buf, ref size, hdr) != size) return;
            var h = (RAWINPUTHEADER)Marshal.PtrToStructure(buf, typeof(RAWINPUTHEADER));
            IntPtr body = IntPtr.Add(buf, (int)hdr);
            if (h.dwType == RIM_TYPEKEYBOARD)
            {
                var k = (RAWKEYBOARD)Marshal.PtrToStructure(body, typeof(RAWKEYBOARD));
                if ((k.Flags & RI_KEY_BREAK) != 0 || k.VKey == 0 || k.VKey == 0xFF) return;
                var key = (Keys)k.VKey;
                if (h.hDevice == IntPtr.Zero) FromSteamKey(key);   // typed by software, i.e. Steam's desktop layout for the pad
                else { var kh = KeyboardKey; if (kh != null) kh(key); }
            }
            else if (h.dwType == RIM_TYPEHID)
            {
                if (Kind(h.hDevice) != 1) return;
                int each = Marshal.ReadInt32(body), count = Marshal.ReadInt32(body, 4);
                var data = new byte[each];
                for (int i = 0; i < count; i++)
                {
                    Marshal.Copy(IntPtr.Add(body, 8 + i * each), data, 0, each);
                    NintendoReport(data);
                }
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    void FromSteamKey(Keys key)
    {
        switch (key)
        {
            case Keys.Left: Fire(PadAction.Left, "steam"); break;
            case Keys.Right: Fire(PadAction.Right, "steam"); break;
            case Keys.Enter: case Keys.Space: Fire(PadAction.Confirm, "steam"); break;
            case Keys.Back: case Keys.Escape: Fire(PadAction.Cancel, "steam"); break;
            default: return;
        }
        if (Seen == null) Seen = "Steam desktop layout";
    }

    int Kind(IntPtr dev)
    {
        int k;
        if (devKind.TryGetValue(dev, out k)) return k;
        uint n = 0;
        GetRawInputDeviceInfo(dev, RIDI_DEVICENAME, IntPtr.Zero, ref n);
        string name = "";
        if (n > 0)
        {
            IntPtr p = Marshal.AllocHGlobal((int)n * 2 + 2);
            try { if (GetRawInputDeviceInfo(dev, RIDI_DEVICENAME, p, ref n) > 0) name = Marshal.PtrToStringUni(p) ?? ""; }
            finally { Marshal.FreeHGlobal(p); }
        }
        name = name.ToLowerInvariant();
        // USB: "vid_057e&pid_2009"; Bluetooth: "_vid&0002057e_pid&2009". Pro Controller 2009, Joy-Con 2006/2007, grip 200e.
        k = name.Contains("057e") && (name.Contains("2009") || name.Contains("2006") || name.Contains("2007") || name.Contains("200e")) ? 1 : 0;
        devKind[dev] = k;
        return k;
    }

    // Nintendo Switch controller input reports. Buttons are mapped to one bit set:
    // 1 = right (d-pad or stick), 2 = left, 4 = confirm (A or B), 8 = cancel (X or Y).
    void NintendoReport(byte[] d)
    {
        if (d.Length < 12) return;
        int b = 0, stick = 0;
        if (d[0] == 0x30 || d[0] == 0x31 || d[0] == 0x21)
        {
            // Full report: [3] = right-side buttons (Y 01, X 02, B 04, A 08), [5] = left side (down 01, up 02, right 04, left 08),
            // [6..8] = left stick, 12-bit x and y.
            if ((d[5] & 0x04) != 0) b |= 1;
            if ((d[5] & 0x08) != 0) b |= 2;
            if ((d[3] & 0x0C) != 0) b |= 4;
            if ((d[3] & 0x03) != 0) b |= 8;
            int x = d[6] | ((d[7] & 0x0F) << 8);
            stick = x > 2048 + 900 ? 1 : x < 2048 - 900 ? -1 : (Math.Abs(x - 2048) < 500 ? 0 : hidStick);
        }
        else if (d[0] == 0x3F)
        {
            // Plain report (no Steam): [1] = B 01, A 02, Y 04, X 08; [3] = hat (2 right, 6 left, 8 centre); [4..5] = stick x, 16-bit.
            if ((d[1] & 0x03) != 0) b |= 4;
            if ((d[1] & 0x0C) != 0) b |= 8;
            int hat = d[3] & 0x0F;
            if (hat >= 1 && hat <= 3) b |= 1;
            if (hat >= 5 && hat <= 7) b |= 2;
            int x = d[4] | (d[5] << 8);
            stick = x > 0x8000 + 0x5000 ? 1 : x < 0x8000 - 0x5000 ? -1 : (Math.Abs(x - 0x8000) < 0x3000 ? 0 : hidStick);
        }
        else return;
        if (Seen == null || Seen.StartsWith("Steam")) Seen = "Switch Pro (direct)";
        int pressed = b & ~hidButtons;
        hidButtons = b;
        if (stick != hidStick) { if (stick == 1) pressed |= 1; else if (stick == -1) pressed |= 2; hidStick = stick; }
        Edges(pressed, "hid");
    }

    void Edges(int pressed, string source)
    {
        if ((pressed & 1) != 0) Fire(PadAction.Right, source);
        if ((pressed & 2) != 0) Fire(PadAction.Left, source);
        if ((pressed & 4) != 0) Fire(PadAction.Confirm, source);
        if ((pressed & 8) != 0) Fire(PadAction.Cancel, source);
    }

    // ------------------------------------------------------------------ XInput
    void PollXInput()
    {
        if (!xinputOk) return;
        int any = 0, stick = 0; bool found = false;
        try
        {
            for (int i = 0; i < 4; i++)
            {
                XINPUT_STATE s;
                if (XInputGetState(i, out s) != 0) continue;
                found = true;
                int w = s.wButtons;
                if ((w & 0x0008) != 0) any |= 1;            // d-pad right
                if ((w & 0x0004) != 0) any |= 2;            // d-pad left
                if ((w & 0x3000) != 0) any |= 4;            // A / B
                if ((w & 0xC000) != 0) any |= 8;            // X / Y
                if (s.sThumbLX > 20000) stick = 1; else if (s.sThumbLX < -20000) stick = -1;
                else if (Math.Abs((int)s.sThumbLX) > 12000 && xStick != 0) stick = xStick;
            }
        }
        catch (DllNotFoundException) { xinputOk = false; return; }
        catch (EntryPointNotFoundException) { xinputOk = false; return; }
        if (found && Seen == null) Seen = "XInput pad";
        int pressed = any & ~xButtons;
        xButtons = any;
        if (stick != xStick) { if (stick == 1) pressed |= 1; else if (stick == -1) pressed |= 2; xStick = stick; }
        Edges(pressed, "xinput");
    }

    // ------------------------------------------------------------------ Win32
    const uint RIDEV_INPUTSINK = 0x100, RIDEV_REMOVE = 0x1, RID_INPUT = 0x10000003, RIDI_DEVICENAME = 0x20000007;
    const uint RIM_TYPEKEYBOARD = 1, RIM_TYPEHID = 2;
    const ushort RI_KEY_BREAK = 1;

    [StructLayout(LayoutKind.Sequential)]
    struct RAWINPUTDEVICE { public ushort usUsagePage, usUsage; public uint dwFlags; public IntPtr hwndTarget; }
    [StructLayout(LayoutKind.Sequential)]
    struct RAWINPUTHEADER { public uint dwType, dwSize; public IntPtr hDevice, wParam; }
    [StructLayout(LayoutKind.Sequential)]
    struct RAWKEYBOARD { public ushort MakeCode, Flags, Reserved, VKey; public uint Message, ExtraInformation; }
    [StructLayout(LayoutKind.Sequential)]
    struct XINPUT_STATE { public uint dwPacketNumber; public ushort wButtons; public byte bLeftTrigger, bRightTrigger; public short sThumbLX, sThumbLY, sThumbRX, sThumbRY; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);
    [DllImport("user32.dll")]
    static extern uint GetRawInputData(IntPtr hRawInput, uint command, IntPtr data, ref uint size, uint headerSize);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, IntPtr data, ref uint size);
    [DllImport("xinput1_4.dll")]
    static extern int XInputGetState(int index, out XINPUT_STATE state);
}
