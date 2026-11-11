param(
    [ValidateSet('Launch', 'Capture', 'Click', 'Key')][string]$Action,
    [string]$Output,
    [int]$X,
    [int]$Y,
    [string]$Keys
)

$ErrorActionPreference = 'Stop'
$project = 'C:/Users/user/Desktop/Dev/Total war/AncientWarfareUnity'
if ($Action -eq 'Launch') {
    $exe = Join-Path $project 'Build/AncientWarfare.exe'
    $log = 'C:/Users/user/Desktop/Dev/Total war/live_player.log'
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
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
}
'@

$process = Get-Process -Name AncientWarfare | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (!$process) { throw 'AncientWarfare player window is not available' }
$handle = $process.MainWindowHandle
$null = [GameWindow]::SetForegroundWindow($handle)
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
        if ($X -lt 0 -or $Y -lt 0 -or $X -ge $rect.Right -or $Y -ge $rect.Bottom) { throw 'Click lies outside player client' }
        $null = [GameWindow]::SetCursorPos($origin.X + $X, $origin.Y + $Y)
        [GameWindow]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero)
        [GameWindow]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
    }
    'Key' {
        [System.Windows.Forms.SendKeys]::SendWait($Keys)
    }
}
