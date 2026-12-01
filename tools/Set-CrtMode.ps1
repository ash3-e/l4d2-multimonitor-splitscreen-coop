# Shows or sets the resolution / refresh rate of the second screen's output (written for an HDMI-to-AV
# box feeding CRTs; -Display picks the output), keeping it where it is: its right edge stays against the
# monitor beside it, top edges stay level. Saved like a change made in Windows Settings.
#   Show:          powershell -File Set-CrtMode.ps1
#   Box's own TV timing (480 lines, 59.94 Hz):   powershell -File Set-CrtMode.ps1 -Mode 720x480@59
#   Back to the usual:                           powershell -File Set-CrtMode.ps1 -Mode 1024x768@60
# Modes that box offers (yours will differ; run without -Mode to see the current one): 640x480@59/60, 720x480@59/60, 720x576@50, 800x600@59/60, 1024x768@60,
# 1176x664@59/60, 1280x720@59/60  (@59 = 59.94 Hz, the TV rate).
param([string]$Mode, [string]$Display = '\\.\DISPLAY1')

Add-Type @'
using System; using System.Runtime.InteropServices;
public static class CrtMode {
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
  public struct DEVMODE { [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string dmDeviceName; public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra; public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput; public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate; [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string dmFormName; public short dmLogPixels; public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency, a, b, c, d, e, f, g, h; }
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string dev, ref DEVMODE dm, IntPtr h, int flags, IntPtr p);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string dev, IntPtr dm, IntPtr h, int flags, IntPtr p);
  public static DEVMODE Current(string dev) { var dm = new DEVMODE(); dm.dmSize = (short)Marshal.SizeOf(dm); EnumDisplaySettings(dev, -1, ref dm); return dm; }
  public static bool Supported(string dev, int w, int h, int hz) {
    var dm = new DEVMODE(); dm.dmSize = (short)Marshal.SizeOf(dm);
    for (int i = 0; EnumDisplaySettings(dev, i, ref dm); i++) if (dm.dmPelsWidth == w && dm.dmPelsHeight == h && dm.dmDisplayFrequency == hz) return true;
    return false; }
  // Saves the new mode + position for the display, then applies.
  public static int Set(string dev, int w, int h, int hz, int x, int y) {
    var dm = Current(dev);
    dm.dmPelsWidth = w; dm.dmPelsHeight = h; dm.dmDisplayFrequency = hz; dm.dmPositionX = x; dm.dmPositionY = y;
    dm.dmFields = 0x80000 | 0x100000 | 0x400000 | 0x20;   // PELSWIDTH | PELSHEIGHT | DISPLAYFREQUENCY | POSITION
    int r = ChangeDisplaySettingsEx(dev, ref dm, IntPtr.Zero, 0x01 | 0x10000000, IntPtr.Zero); // UPDATEREGISTRY | NORESET
    if (r != 0) return r;
    return ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero); }
}
'@

$cur = [CrtMode]::Current($Display)
"{0}: {1}x{2} @ {3} Hz, at {4},{5}" -f $Display, $cur.dmPelsWidth, $cur.dmPelsHeight, $cur.dmDisplayFrequency, $cur.dmPositionX, $cur.dmPositionY
if (-not $Mode) { return }
if ($Mode -notmatch '^(\d+)x(\d+)@(\d+)$') { throw "Mode looks like 720x480@59" }
$w = [int]$Matches[1]; $h = [int]$Matches[2]; $hz = [int]$Matches[3]
if (-not [CrtMode]::Supported($Display, $w, $h, $hz)) { throw "$Display doesn't offer $Mode" }
# Keep the right edge where it is (against the Dell on its right) and the top edge level.
$x = $cur.dmPositionX + $cur.dmPelsWidth - $w
$r = [CrtMode]::Set($Display, $w, $h, $hz, $x, $cur.dmPositionY)
if ($r -ne 0) { throw "Windows refused the change (code $r)" }
Start-Sleep -Milliseconds 1500
$cur = [CrtMode]::Current($Display)
"now:  {0}x{1} @ {2} Hz, at {3},{4}" -f $cur.dmPelsWidth, $cur.dmPelsHeight, $cur.dmDisplayFrequency, $cur.dmPositionX, $cur.dmPositionY
