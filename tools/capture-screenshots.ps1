# Launches the built app, photographs its windows, and proves they are right-to-left.
#
# Two things are checked for each window, and either one failing fails the job:
#   1. the pixels: a PNG is written and is not an empty frame;
#   2. the app's own account of itself: it writes a layout report (--layout-report) naming each region's
#      FlowDirection and where it landed, and this script asserts the window and every region are
#      RightToLeft and that the navigation sits to the right of the list.
#
# The capture itself is GDI. A window laid out right-to-left can be captured mirrored when the device
# context carries the layout bit, so SetLayout(0) is called on the target DC before PrintWindow: without
# it a correct window photographs as a left-to-right one with reversed text, which is a false alarm
# nobody can tell from a real defect.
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
    [DllImport("gdi32.dll")] public static extern int SetLayout(IntPtr hdc, int layout);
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
    # LAYOUT_LTR (0): never photograph a right-to-left window through a mirrored device context.
    [void][NativeShot]::SetLayout($hdc, 0)
    $ok = [NativeShot]::PrintWindow($hwnd, $hdc, 2)
    [void][NativeShot]::SetLayout($hdc, 0)
    $graphics.ReleaseHdc($hdc)
    $graphics.Dispose()
    if (-not $ok) {
        $bitmap.Dispose()
        return 'PrintWindow returned false'
    }
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()

    if (-not (Test-Path $path)) { return 'the screenshot was not written' }
    $bytes = (Get-Item $path).Length
    if ($bytes -lt 4096) { return "the screenshot is empty ($bytes bytes)" }
    return "ok ($width x $height, $bytes bytes)"
}

function Test-Direction([string]$reportPath) {
    if (-not (Test-Path $reportPath)) { return 'the app wrote no layout report' }

    $layout = Get-Content $reportPath -Raw | ConvertFrom-Json

    if ($layout.flowDirection -ne 'RightToLeft') {
        return "the window is laid out $($layout.flowDirection), not RightToLeft"
    }
    if ($layout.language -ne 'ar-SY') {
        return "the window language is '$($layout.language)', not ar-SY"
    }
    foreach ($region in $layout.regions) {
        if ($region.flowDirection -ne 'RightToLeft') {
            return "region $($region.name) is laid out $($region.flowDirection)"
        }
    }

    $sidebar = $layout.regions | Where-Object { $_.name -eq 'SidebarRegion' }
    $list = $layout.regions | Where-Object { $_.name -eq 'ListRegion' }
    $detail = $layout.regions | Where-Object { $_.name -eq 'DetailRegion' }

    if ($null -eq $sidebar -or $null -eq $list) { return 'the shell regions are missing from the report' }
    if ($sidebar.left -le $list.left) {
        return "the navigation is not on the right: sidebar left $($sidebar.left), list left $($list.left)"
    }
    if ($null -ne $detail -and $list.left -le $detail.left) {
        return "the regions are not in right-to-left order: list left $($list.left), detail left $($detail.left)"
    }

    return 'ok'
}

function Shoot([string[]]$arguments, [string]$path) {
    $reportPath = Join-Path $out ((Split-Path -Leaf $path) -replace '\.png$', '.layout.json')
    if (Test-Path $reportPath) { Remove-Item $reportPath }

    $full = $arguments + @('--layout-report', $reportPath)
    $process = Start-Process -FilePath $exe -ArgumentList $full -PassThru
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
    $shot = Save-Window $process.MainWindowHandle $path
    $process.Kill()
    $process.WaitForExit()

    if (-not $shot.StartsWith('ok')) { return $shot }

    $direction = Test-Direction $reportPath
    if (-not $direction.StartsWith('ok')) { return "screenshot ok, direction wrong: $direction" }
    return $shot
}

$failures = 0
$shots = @(
    @(@(), '01-sign-in.png'),
    @(@('--demo'), '02-shell.png')
)
foreach ($shot in $shots) {
    $result = Shoot $shot[0] (Join-Path $out $shot[1])
    "$($shot[1]): $result" | Out-File $report -Append
    if (-not $result.StartsWith('ok')) { $failures++ }
}

"capture finished with $failures failure(s)" | Out-File $report -Append
Get-Content $report

if ($failures -gt 0) {
    Write-Error "the screenshot step failed: $failures window(s) were not captured right-to-left"
    exit 1
}

exit 0
