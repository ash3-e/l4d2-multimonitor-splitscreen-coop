// Remote console of the running game (L4D2's -netconport / -netconpassword, tested 2026-11-28).
// The launcher uses it to print the LAN connect line, to hook the finale (auto-continue to the next
// campaign) and as a safety net that keeps the keyboard on its own player.
// The game listens on every network adapter, so each session gets a random password; a client
// without it is refused ("This server is password protected for console access").
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

sealed class GameConsole : IDisposable
{
    public readonly int Port;
    public readonly string Password;
    public event Action<string> Line;          // every console line (called on a background thread)
    readonly object gate = new object();
    StreamWriter w; TcpClient tcp; volatile bool closed;
    readonly Thread worker;

    public GameConsole()
    {
        Port = FreePort();
        var b = new byte[12];
        using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
        Password = BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
        worker = new Thread(Work) { IsBackground = true, Name = "game console" };
    }

    public string LaunchOptions { get { return " -netconport " + Port + " -netconpassword " + Password; } }
    public bool Connected { get { lock (gate) return w != null; } }

    public void Start() { worker.Start(); }

    public bool Send(string command)
    {
        lock (gate)
        {
            if (w == null) return false;
            try { w.WriteLine(command); return true; } catch { w = null; return false; }
        }
    }

    void Work()
    {
        while (!closed)
        {
            TcpClient c = null;
            try
            {
                c = new TcpClient();
                c.Connect(IPAddress.Loopback, Port);
                var s = c.GetStream();
                var sw = new StreamWriter(s, new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };
                sw.WriteLine("PASS " + Password);
                lock (gate) { tcp = c; w = sw; }
                var r = new StreamReader(s, Encoding.UTF8);
                string line;
                while (!closed && (line = r.ReadLine()) != null)
                {
                    var h = Line;
                    if (h != null) try { h(line); } catch { }
                }
            }
            catch { }
            lock (gate) { w = null; tcp = null; }
            try { if (c != null) c.Close(); } catch { }
            for (int i = 0; i < 20 && !closed; i++) Thread.Sleep(100);   // game not up yet / restarting: retry
        }
    }

    // A TCP port nothing listens on, from a small fixed range (easy to recognise in netstat).
    static int FreePort()
    {
        for (int p = 27950; p < 28000; p++)
        {
            try { var l = new TcpListener(IPAddress.Any, p); l.Start(); l.Stop(); return p; } catch { }
        }
        return 27950;
    }

    public void Dispose()
    {
        closed = true;
        lock (gate) { try { if (tcp != null) tcp.Close(); } catch { } w = null; }
    }
}
