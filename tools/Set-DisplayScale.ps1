# Shows or sets Windows display scaling (the "Scale" setting) for ONE display, instantly,
# using the same API as the Settings app.
#   Show all:   powershell -File Set-DisplayScale.ps1
#   Set:        powershell -File Set-DisplayScale.ps1 -Display '\\.\DISPLAY1' -Percent 125
param([string]$Display, [int]$Percent = 0)

Add-Type @'
using System; using System.Runtime.InteropServices; using System.Text; using System.Collections.Generic;
public static class DisplayScale {
  [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint f, out uint np, out uint nm);
  [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint f, ref uint np, byte[] p, ref uint nm, byte[] m, IntPtr t);
  [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] p);
  [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(byte[] p);
  public static readonly int[] Steps = {100,125,150,175,200,225,250,300,350,400,450,500};
  static byte[] Hdr(int type, int size, uint lo, int hi, uint id) {
    var b = new byte[size];
    BitConverter.GetBytes(type).CopyTo(b,0); BitConverter.GetBytes(size).CopyTo(b,4);
    BitConverter.GetBytes(lo).CopyTo(b,8);   BitConverter.GetBytes(hi).CopyTo(b,12);
    BitConverter.GetBytes(id).CopyTo(b,16);  return b;
  }
  public static List<object[]> Sources() {
    uint np, nm; GetDisplayConfigBufferSizes(2, out np, out nm);
    var p = new byte[np*72]; var m = new byte[nm*64];
    QueryDisplayConfig(2, ref np, p, ref nm, m, IntPtr.Zero);
    var r = new List<object[]>();
    for (int i = 0; i < np; i++) {
      uint lo = BitConverter.ToUInt32(p,i*72); int hi = BitConverter.ToInt32(p,i*72+4); uint id = BitConverter.ToUInt32(p,i*72+8);
      var n = Hdr(1,84,lo,hi,id); DisplayConfigGetDeviceInfo(n);
      r.Add(new object[]{ Encoding.Unicode.GetString(n,20,64).TrimEnd('\0'), lo, hi, id });
    }
    return r;
  }
  // returns {recommended, current, max} in percent
  public static int[] Get(object[] s) {
    var g = Hdr(-3,32,(uint)s[1],(int)s[2],(uint)s[3]); DisplayConfigGetDeviceInfo(g);
    int rec = Math.Abs(BitConverter.ToInt32(g,20));
    return new int[]{ Steps[rec], Steps[rec + BitConverter.ToInt32(g,24)], Steps[Math.Min(Steps.Length-1, rec + BitConverter.ToInt32(g,28))] };
  }
  public static int Set(object[] s, int pct) {
    var g = Hdr(-3,32,(uint)s[1],(int)s[2],(uint)s[3]); DisplayConfigGetDeviceInfo(g);
    int rec = Math.Abs(BitConverter.ToInt32(g,20));
    var st = Hdr(-4,24,(uint)s[1],(int)s[2],(uint)s[3]);
    BitConverter.GetBytes(Array.IndexOf(Steps,pct) - rec).CopyTo(st,20);
    return DisplayConfigSetDeviceInfo(st);
  }
}
'@

foreach ($s in [DisplayScale]::Sources()) {
    if ($Display -and $Percent -gt 0 -and $s[0] -eq $Display) {
        $v = [DisplayScale]::Get($s)
        if ($Percent -gt $v[2]) { Write-Warning "$Display allows up to $($v[2])%; using that."; $Percent = $v[2] }
        $rc = [DisplayScale]::Set($s, $Percent)
        Write-Host "Set $Display to $Percent% (rc=$rc)"
    }
    $v = [DisplayScale]::Get($s)
    Write-Host ("{0}: current {1}%  (recommended {2}%, max {3}%)" -f $s[0], $v[1], $v[0], $v[2])
}
