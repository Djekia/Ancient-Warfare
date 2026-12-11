param(
    [ValidateSet('Launch', 'Capture', 'Click', 'Key')][string]$Action,
    [string]$Output,
    [int]$X,
    [int]$Y,
    [switch]$MenuCoordinates,
    [string]$Keys
)

$ErrorActionPreference = 'Stop'
$project = 'C:/Users/user/Desktop/Ancient Warfare/AncientWarfareUnity'
if ($Action -eq 'Launch') {
    $exe = Join-Path $project 'Build/AncientWarfare.exe'
    $log = 'C:/Users/user/Desktop/Ancient Warfare/live_player.log'
    $process = Start-Process -FilePath $exe -ArgumentList "-screen-fullscreen 0 -screen-width 1280 -screen-height 720 -logFile `"$log`"" -PassThru
    $null = $process.WaitForInputIdle(20000)
    $process.Refresh()
    $process | Select-Object Id, MainWindowHandle, MainWindowTitle
    exit
}

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class GameWindow {
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref Point p);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int command);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
}
'@

$null = [GameWindow]::SetProcessDPIAware()
$process = Get-Process -Name AncientWarfare | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (!$process) { throw 'AncientWarfare player window is not available' }
$handle = $process.MainWindowHandle
$null = [GameWindow]::ShowWindow($handle, 9)
$null = [GameWindow]::SetForegroundWindow($handle)
if ([GameWindow]::GetForegroundWindow() -ne $handle) {
    throw 'Player did not gain focus; no input or screenshot was sent'
}
$origin = New-Object GameWindow+Point
$null = [GameWindow]::ClientToScreen($handle, [ref]$origin)
$rect = New-Object GameWindow+Rect
$null = [GameWindow]::GetClientRect($handle, [ref]$rect)

switch ($Action) {
    'Capture' {
        if (!$Output) { throw 'Capture requires Output' }
        $null = [GameWindow]::DwmFlush()
        $bitmap = New-Object System.Drawing.Bitmap($rect.Right, $rect.Bottom)
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.CopyFromScreen($origin.X, $origin.Y, 0, 0, $bitmap.Size)
            $bitmap.Save($Output, [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally { $graphics.Dispose(); $bitmap.Dispose() }
        Get-Item $Output | Select-Object FullName, Length
    }
    'Click' {
        if ($MenuCoordinates) {
            $scale = [Math]::Min($rect.Right / 1920.0, $rect.Bottom / 1080.0)
            $X = [int](($rect.Right - 1920 * $scale) / 2 + $X * $scale)
            $Y = [int](($rect.Bottom - 1080 * $scale) / 2 + $Y * $scale)
        }
        if ($X -lt 0 -or $Y -lt 0 -or $X -ge $rect.Right -or $Y -ge $rect.Bottom) { throw 'Click lies outside player client' }
        $null = [GameWindow]::SetCursorPos($origin.X + $X, $origin.Y + $Y)
        [GameWindow]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero)
        [GameWindow]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
    }
    'Key' {
        [System.Windows.Forms.SendKeys]::SendWait($Keys)
    }
}
