param(
    [Parameter(Mandatory = $true)][string]$Handle,
    [Parameter(Mandatory = $true)][string]$OutFile
)

# Captures one specific top-level window by HWND (decimal or 0x-prefixed hex).
# Works for WPF windows without a system border, where UI Automation may not
# expose them as direct desktop children.

Add-Type -AssemblyName System.Drawing

$src = @'
using System;
using System.Runtime.InteropServices;

public static class HwndShot
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
}
'@

if (-not ("HwndShot" -as [type])) {
    Add-Type -TypeDefinition $src -ReferencedAssemblies System.Drawing
}

[HwndShot]::SetProcessDpiAwarenessContext([IntPtr]-4) | Out-Null

$hwnd = [IntPtr][int64]$Handle
$rect = New-Object HwndShot+RECT
[HwndShot]::GetWindowRect($hwnd, [ref]$rect) | Out-Null
$w = $rect.Right - $rect.Left
$h = $rect.Bottom - $rect.Top
if ($w -le 0 -or $h -le 0) { Write-Output "BAD_HWND"; exit 1 }

$bmp = New-Object System.Drawing.Bitmap($w, $h)
$gfx = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $gfx.GetHdc()
[HwndShot]::PrintWindow($hwnd, $hdc, 2) | Out-Null
$gfx.ReleaseHdc($hdc)
$gfx.Dispose()
$bmp.Save($OutFile, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()

Write-Output ("SHOT {0} {1}x{2}" -f $OutFile, $w, $h)