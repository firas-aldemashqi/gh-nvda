# Launches the built app and photographs its windows.
# Best effort by design: a runner session that cannot render a WPF window must say so, never pretend.
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'screenshots'
$exe = Join-Path $root 'src/GhNvda.App/bin/Debug/net10.0-windows/GhNvda.App.exe'

New-Item -ItemType Directory -Force -Path $out | Out-Null
$report = Join-Path $out 'screenshots.txt'
"capture started" | Out-File $report -Encoding utf8

if (-not (Test-Path $exe)) {
    "the app was not built at $exe" | Out-File $report -Append
    exit 1
}

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class NativeShot {
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
}
"@

function Save-Window([IntPtr]$hwnd, [string]$path) {
    $rect = New-Object NativeShot+RECT
    if (-not [NativeShot]::GetWindowRect($hwnd, [ref]$rect)) { return 'GetWindowRect failed' }
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    if ($width -le 0 -or $height -le 0) { return "window has no size ($width x $height)" }

    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $hdc = $graphics.GetHdc()
    $ok = [NativeShot]::PrintWindow($hwnd, $hdc, 2)
    $graphics.ReleaseHdc($hdc)
    $graphics.Dispose()
    if (-not $ok) {
        $bitmap.Dispose()
        return 'PrintWindow returned false'
    }
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    return "ok ($width x $height)"
}

function Shoot([string]$arguments, [string]$path) {
    $process = Start-Process -FilePath $exe -ArgumentList $arguments -PassThru
    $deadline = (Get-Date).AddSeconds(40)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 700
        $process.Refresh()
        if ($process.HasExited) { return "the app exited with code $($process.ExitCode) before showing a window" }
        if ($process.MainWindowHandle -ne [IntPtr]::Zero) { break }
    }
    if ($process.MainWindowHandle -eq [IntPtr]::Zero) {
        $process.Kill()
        return 'no main window appeared within 40 seconds'
    }
    Start-Sleep -Seconds 4
    [void][NativeShot]::SetForegroundWindow($process.MainWindowHandle)
    Start-Sleep -Milliseconds 800
    $result = Save-Window $process.MainWindowHandle $path
    $process.Kill()
    return $result
}

$failures = 0
$shots = @(@('', '01-sign-in.png'), @('--demo', '02-shell.png'))
foreach ($shot in $shots) {
    $result = Shoot $shot[0] (Join-Path $out $shot[1])
    "$($shot[1]): $result" | Out-File $report -Append
    if (-not $result.StartsWith('ok')) { $failures++ }
}

"capture finished with $failures failure(s)" | Out-File $report -Append
exit 0
