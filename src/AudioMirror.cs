// Plays the game's sound on a second audio device at the same time (e.g. the CRT output's
// MACROSILICON HDMI audio while the game itself plays on the Dell).
// L4D2 mixes both splitscreen players into ONE sound stream (its only setting for this,
// snd_mergemethod, picks how the two players' hearing is combined), so a per-player split isn't
// possible from one game process; both screens get the same, complete game sound.
// How: Windows' per-process loopback capture (Windows 10 2004+) records only left4dead2.exe's
// audio, and a WASAPI shared-mode stream plays it on the chosen device.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

sealed class AudioMirror : IDisposable
{
    // ---- Core Audio interop -------------------------------------------------------------------
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection { int GetCount(out int n); int Item(int i, out IMMDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        int OpenPropertyStore(int access, out IPropertyStore store);
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore { int GetCount(out int n); int GetAt(int i, out PROPERTYKEY k); int GetValue(ref PROPERTYKEY k, out PROPVARIANT v); }
    [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmtid; public int pid; }
    [StructLayout(LayoutKind.Explicit)] struct PROPVARIANT { [FieldOffset(0)] public short vt; [FieldOffset(8)] public IntPtr p; [FieldOffset(8)] public int cb; [FieldOffset(16)] public IntPtr blob; }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr session);
        int GetBufferSize(out int frames);
        int GetStreamLatency(out long latency);
        int GetCurrentPadding(out int frames);
        int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        int GetMixFormat(out IntPtr format);
        int GetDevicePeriod(out long def, out long min);
        int Start(); int Stop(); int Reset();
        int SetEventHandle(IntPtr h);
        int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        int GetBuffer(out IntPtr data, out int frames, out int flags, out long devPos, out long qpcPos);
        int ReleaseBuffer(int frames);
        int GetNextPacketSize(out int frames);
    }
    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioRenderClient { int GetBuffer(int frames, out IntPtr data); int ReleaseBuffer(int frames, int flags); }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateAudioInterfaceAsyncOperation { int GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object iface); }
    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateAudioInterfaceCompletionHandler { int ActivateCompleted(IActivateAudioInterfaceAsyncOperation op); }
    [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAgileObject { }

    [ClassInterface(ClassInterfaceType.None)]
    sealed class Done : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEvent Ev = new ManualResetEvent(false);
        public int Hr = -1; public object Iface;
        public int ActivateCompleted(IActivateAudioInterfaceAsyncOperation op)
        {
            int hr; object o; op.GetActivateResult(out hr, out o); Hr = hr; Iface = o; Ev.Set(); return 0;
        }
    }

    [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = true)]
    static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid iid, IntPtr activationParams,
        IActivateAudioInterfaceCompletionHandler handler, out IActivateAudioInterfaceAsyncOperation op);

    static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
    static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
    static readonly Guid IID_IAudioRenderClient = new Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");
    static PROPERTYKEY FriendlyNameKey = new PROPERTYKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };

    public struct Endpoint { public string Id, Name; public bool IsDefault; }

    static IMMDeviceEnumerator Enumerator()
    {
        return (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
    }

    // Active playback devices (friendly names, e.g. "DELL S2715H (NVIDIA High Definition Audio)").
    public static List<Endpoint> Outputs()
    {
        var list = new List<Endpoint>();
        var en = Enumerator();
        string defId = null;
        IMMDevice def;
        if (en.GetDefaultAudioEndpoint(0, 0, out def) == 0) def.GetId(out defId);
        IMMDeviceCollection col; en.EnumAudioEndpoints(0, 1, out col);
        int n; col.GetCount(out n);
        for (int i = 0; i < n; i++)
        {
            IMMDevice d; col.Item(i, out d);
            string id; d.GetId(out id);
            list.Add(new Endpoint { Id = id, Name = Name(d), IsDefault = id == defId });
        }
        return list;
    }

    static string Name(IMMDevice d)
    {
        IPropertyStore ps; if (d.OpenPropertyStore(0, out ps) != 0) return "?";
        PROPVARIANT v; var k = FriendlyNameKey;
        if (ps.GetValue(ref k, out v) != 0 || v.vt != 31) return "?";
        return Marshal.PtrToStringUni(v.p);
    }

    static IMMDevice Find(string match)
    {
        var en = Enumerator();
        IMMDeviceCollection col; en.EnumAudioEndpoints(0, 1, out col);
        int n; col.GetCount(out n);
        for (int i = 0; i < n; i++)
        {
            IMMDevice d; col.Item(i, out d);
            if (Name(d).IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0) return d;
        }
        return null;
    }

    // ---- the mirror -------------------------------------------------------------------------
    readonly int pid; readonly string deviceMatch; Thread worker; volatile bool stop;
    public string Status = "not started";
    public string DeviceName;
    public long FramesCopied, FramesWithSound;

    public AudioMirror(int gamePid, string deviceMatch) { pid = gamePid; this.deviceMatch = deviceMatch; }

    public void Start() { worker = new Thread(Run) { IsBackground = true, Name = "audio mirror" }; worker.SetApartmentState(ApartmentState.MTA); worker.Start(); }

    void Run()
    {
        IntPtr fmt = IntPtr.Zero, act = IntPtr.Zero;
        try
        {
            var dev = Find(deviceMatch);
            if (dev == null) { Status = "no playback device named like \"" + deviceMatch + "\""; return; }
            DeviceName = Name(dev);

            // Render side: the device's own shared-mode format.
            object o; var iid = IID_IAudioClient;
            Check(dev.Activate(ref iid, 23, IntPtr.Zero, out o), "activate output");
            var render = (IAudioClient)o;
            Check(render.GetMixFormat(out fmt), "output format");
            int channels = Marshal.ReadInt16(fmt, 2), rate = Marshal.ReadInt32(fmt, 4), blockAlign = Marshal.ReadInt16(fmt, 12), bits = Marshal.ReadInt16(fmt, 14);
            Check(render.Initialize(0, 0, 600000 /* 60 ms */, 0, fmt, IntPtr.Zero), "open output");
            int renderFrames; render.GetBufferSize(out renderFrames);
            iid = IID_IAudioRenderClient; render.GetService(ref iid, out o);
            var renderClient = (IAudioRenderClient)o;

            // Capture side: only the game's process tree, in the same format as the output.
            var ap = new byte[12];
            BitConverter.GetBytes(1).CopyTo(ap, 0);       // AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK
            BitConverter.GetBytes(pid).CopyTo(ap, 4);
            BitConverter.GetBytes(0).CopyTo(ap, 8);       // PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE
            IntPtr apMem = Marshal.AllocHGlobal(ap.Length); Marshal.Copy(ap, 0, apMem, ap.Length);
            act = Marshal.AllocHGlobal(24);
            for (int i = 0; i < 24; i++) Marshal.WriteByte(act, i, 0);
            Marshal.WriteInt16(act, 0, 65);              // VT_BLOB
            Marshal.WriteInt32(act, 8, ap.Length);
            Marshal.WriteIntPtr(act, 16, apMem);
            var done = new Done(); IActivateAudioInterfaceAsyncOperation op; iid = IID_IAudioClient;
            Check(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, act, done, out op), "start game capture");
            if (!done.Ev.WaitOne(5000)) throw new Exception("game capture didn't open");
            Check(done.Hr, "open game capture");
            var capture = (IAudioClient)done.Iface;
            Check(capture.Initialize(0, unchecked((int)(0x00020000u /* LOOPBACK */ | 0x80000000u /* AUTOCONVERTPCM */ | 0x08000000u /* SRC_DEFAULT_QUALITY */)),
                200000 /* 20 ms */, 0, fmt, IntPtr.Zero), "set up game capture");
            iid = IID_IAudioCaptureClient; capture.GetService(ref iid, out o);
            var captureClient = (IAudioCaptureClient)o;

            Check(capture.Start(), "start capture"); Check(render.Start(), "start output");
            Status = "playing the game's sound on " + DeviceName + " (" + rate + " Hz, " + channels + " ch, " + bits + " bit)";
            int maxQueued = rate * 70 / 1000;   // keep the copy at most ~70 ms behind
            while (!stop)
            {
                Thread.Sleep(4);
                int packet;
                while (!stop && captureClient.GetNextPacketSize(out packet) == 0 && packet > 0)
                {
                    IntPtr data; int frames, flags; long a, b;
                    if (captureClient.GetBuffer(out data, out frames, out flags, out a, out b) != 0) break;
                    int padding; render.GetCurrentPadding(out padding);
                    int room = Math.Min(renderFrames - padding, maxQueued - padding);
                    int n = Math.Min(frames, Math.Max(0, room));
                    if (n > 0)
                    {
                        IntPtr dst;
                        if (renderClient.GetBuffer(n, out dst) == 0)
                        {
                            bool silent = (flags & 2) != 0;
                            if (!silent) CopyMemory(dst, data, (uint)(n * blockAlign));
                            renderClient.ReleaseBuffer(n, silent ? 2 : 0);
                            FramesCopied += n; if (!silent) FramesWithSound += n;
                        }
                    }
                    captureClient.ReleaseBuffer(frames);
                }
            }
            capture.Stop(); render.Stop();
            Status = "stopped";
        }
        catch (Exception e) { Status = "failed: " + e.Message; }
        finally { if (fmt != IntPtr.Zero) Marshal.FreeCoTaskMem(fmt); }
    }

    [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] static extern void CopyMemory(IntPtr dst, IntPtr src, uint n);
    static void Check(int hr, string what) { if (hr != 0) throw new Exception(what + " (0x" + hr.ToString("X8") + ")"); }

    public void Dispose() { stop = true; if (worker != null) worker.Join(1000); }
}
