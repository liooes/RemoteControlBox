param(
    [string]$ProcessName = "RemoteControlBox"
)

# Lists visible top-level windows of the target process as:
#   handle | class | title
# Output is written as UTF-8 so Chinese titles survive.

Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public class RcbWins {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
  public static List<string> Dump(uint target) {
    var res = new List<string>();
    EnumWindows((h,l) => {
      uint p; GetWindowThreadProcessId(h, out p);
      if (p == target) {
        var sb = new StringBuilder(512); GetWindowTextW(h, sb, 512);
        var cn = new StringBuilder(256); GetClassNameW(h, cn, 256);
        if (IsWindowVisible(h)) res.Add(h + " | " + cn + " | " + sb);
      }
      return true;
    }, IntPtr.Zero);
    return res;
  }
}
'@

foreach ($proc in Get-Process -Name $ProcessName -ErrorAction SilentlyContinue) {
    "PID $($proc.Id)"
    [RcbWins]::Dump([uint32]$proc.Id) | ForEach-Object { "  $_" }
}