param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$OutFile,
    [int]$WaitSeconds = 5,
    [switch]$Maximize
)

Add-Type -AssemblyName System.Drawing

$src = @'
using System;
using System.Runtime.InteropServices;

public static class Win32Shot
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    public const uint WM_SYSCOMMAND = 0x0112;
    public const int SC_MAXIMIZE = 0xF030;
    public const int SC_RESTORE = 0xF120;
}
'@

if (-not ("Win32Shot" -as [type])) {
    Add-Type -TypeDefinition $src -ReferencedAssemblies System.Drawing
}

# 让当前进程感知 DPI，否则 GetWindowRect 返回的是逻辑坐标，截图只拍到左上角一块
[Win32Shot]::SetProcessDpiAwarenessContext([IntPtr]-4) | Out-Null

$proc = Start-Process -FilePath $Exe -ArgumentList "--demo" -PassThru
Start-Sleep -Seconds $WaitSeconds

$proc.Refresh()
$hwnd = $proc.MainWindowHandle
if ($hwnd -eq [IntPtr]::Zero) {
    Write-Output "NO_WINDOW"
    exit 1
}

[Win32Shot]::SetForegroundWindow($hwnd) | Out-Null
Start-Sleep -Milliseconds 400

if ($Maximize) {
    [Win32Shot]::SendMessage($hwnd, [Win32Shot]::WM_SYSCOMMAND, [IntPtr][Win32Shot]::SC_MAXIMIZE, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 900
}

$rect = New-Object Win32Shot+RECT
[Win32Shot]::GetWindowRect($hwnd, [ref]$rect) | Out-Null

$width = $rect.Right - $rect.Left
$height = $rect.Bottom - $rect.Top
Write-Output ("RECT {0}x{1} at {2},{3}" -f $width, $height, $rect.Left, $rect.Top)

$bmp = New-Object System.Drawing.Bitmap($width, $height)
$gfx = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $gfx.GetHdc()
[Win32Shot]::PrintWindow($hwnd, $hdc, 2) | Out-Null
$gfx.ReleaseHdc($hdc)
$gfx.Dispose()

$bmp.Save($OutFile, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()

Write-Output ("SAVED " + $OutFile)
Write-Output ("PID " + $proc.Id)