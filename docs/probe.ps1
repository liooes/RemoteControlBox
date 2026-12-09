param(
    [Parameter(Mandatory = $true)][int]$ProcessId,
    [string]$ClickName = "",
    [string]$OutFile = "",
    [switch]$Maximize,
    [switch]$ListOnly
)

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing

$src = @'
using System;
using System.Runtime.InteropServices;

public static class Probe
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
    public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    public const uint WM_SYSCOMMAND = 0x0112;
    public const int SC_MAXIMIZE = 0xF030;
}
'@

if (-not ("Probe" -as [type])) {
    Add-Type -TypeDefinition $src -ReferencedAssemblies System.Drawing
}

[Probe]::SetProcessDpiAwarenessContext([IntPtr]-4) | Out-Null

function Save-Shot([IntPtr]$hwnd, [string]$path) {
    $rect = New-Object Probe+RECT
    [Probe]::GetWindowRect($hwnd, [ref]$rect) | Out-Null
    $w = $rect.Right - $rect.Left
    $h = $rect.Bottom - $rect.Top
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $gfx = [System.Drawing.Graphics]::FromImage($bmp)
    $hdc = $gfx.GetHdc()
    [Probe]::PrintWindow($hwnd, $hdc, 2) | Out-Null
    $gfx.ReleaseHdc($hdc)
    $gfx.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Output ("SHOT {0} {1}x{2}" -f $path, $w, $h)
}

$proc = Get-Process -Id $ProcessId
$hwnd = $proc.MainWindowHandle
if ($hwnd -eq [IntPtr]::Zero) { Write-Output "NO_WINDOW"; exit 1 }

if ($Maximize) {
    [Probe]::SendMessage($hwnd, [Probe]::WM_SYSCOMMAND, [IntPtr][Probe]::SC_MAXIMIZE, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 900
}

$root = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
$cond = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
    [System.Windows.Automation.ControlType]::Button)
$buttons = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
foreach ($b in $buttons) {
    Write-Output ("BTN [{0}]" -f $b.Current.Name)
}

if ($ClickName -ne "") {
    $target = $null
    foreach ($b in $buttons) {
        if ($b.Current.Name -eq $ClickName) { $target = $b; break }
    }
    if ($null -eq $target) { Write-Output "BUTTON_NOT_FOUND"; exit 2 }
    $pattern = $null
    if ($target.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pattern)) {
        $pattern.Invoke()
        Write-Output "INVOKED"
    } else {
        Write-Output "NO_INVOKE_PATTERN"
    }
    Start-Sleep -Milliseconds 1200
}

if ($OutFile -ne "") {
    Save-Shot $hwnd $OutFile
}