$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class TestWindow {
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect rect);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out Rect rect);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int width, int height, uint flags);
}
"@
$area = [Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$width = [Math]::Min(1280, [int][Math]::Floor($area.Width / 2) - 32)
$height = [Math]::Min([int]($width * 9 / 16), $area.Height - 64)
$pending = @('Host','Client')
$deadline = (Get-Date).AddSeconds(45)
while ($pending.Count -and (Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 500
    foreach ($role in $pending) {
        $exe = Join-Path $env:WOTR_TEST_ROOT "$role\Wrath.exe"
        $game = Get-Process -Name Wrath -ErrorAction SilentlyContinue | Where-Object Path -eq $exe | Select-Object -First 1
        if (!$game -or !$game.MainWindowHandle -or ((Get-Date) - $game.StartTime).TotalSeconds -lt 22) { continue }
        $handle = $game.MainWindowHandle
        $outer = New-Object TestWindow+Rect
        $inner = New-Object TestWindow+Rect
        if (![TestWindow]::GetWindowRect($handle,[ref]$outer) -or ![TestWindow]::GetClientRect($handle,[ref]$inner)) { continue }
        $w = $width + $outer.Right - $outer.Left - $inner.Right
        $h = $height + $outer.Bottom - $outer.Top - $inner.Bottom
        $x = $area.Left + [int]($area.Width / 2) + 4
        if ($role -eq 'Host') { $x -= $w + 8 }
        $y = $area.Top + [int](($area.Height - $h) / 2)
        if ([TestWindow]::SetWindowPos($handle,[IntPtr]::Zero,$x,$y,$w,$h,0x14)) {
            Write-Host "$role placed at $x,$y"
            $pending = @($pending | Where-Object { $_ -ne $role })
        }
    }
}
if ($pending.Count) { Write-Warning "No window available for $pending" }
