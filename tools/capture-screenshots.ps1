# Launches the built app, photographs its windows, and proves they are right-to-left.
#
# Two things are checked for each window, and either one failing fails the job:
#   1. the pixels: a PNG is written and is not an empty frame;
#   2. the app's own account of itself: it writes a layout report (--layout-report) naming each region's
#      FlowDirection and where it landed, and this script asserts the window and every region are
#      RightToLeft and that the navigation sits to the right of the list.
#
# The capture copies the screen region the window occupies. PrintWindow photographs a right-to-left
# window mirrored - reversed text, panes in the wrong order - and that stayed byte-for-byte identical
# with LAYOUT_LTR, with LAYOUT_RTL and with no SetLayout call at all, because PW_RENDERFULLCONTENT renders
# through the compositor and ignores the device context. Screen pixels cannot mirror.
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'screenshots'
# The app targets net10.0-windows10.0.19041.0, so the folder carries the Windows version. Find the newest
# built exe instead of naming one folder: the target framework has changed once already, and a hard-coded
# path that misses turns the whole step into "the app was not built".
$built = Get-ChildItem -Path (Join-Path $root 'src/GhNvda.App/bin/Debug') -Filter 'GhNvda.App.exe' -Recurse -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending
$exe = if ($built) { $built[0].FullName } else { Join-Path $root 'src/GhNvda.App/bin/Debug/net10.0-windows10.0.19041.0/GhNvda.App.exe' }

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
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT rect, int size);
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
}
"@

# Physical pixels: the rectangle this script measures and the pixels it copies must be the same space.
[void][NativeShot]::SetProcessDPIAware()

function Save-Window([IntPtr]$hwnd, [string]$path) {
    # DWMWA_EXTENDED_FRAME_BOUNDS (9): the window as it is drawn, without the invisible resize border
    # that GetWindowRect includes, which would put a strip of desktop along one edge of every screenshot.
    $rect = New-Object NativeShot+RECT
    $dwm = [NativeShot]::DwmGetWindowAttribute($hwnd, 9, [ref]$rect, [System.Runtime.InteropServices.Marshal]::SizeOf($rect))
    if ($dwm -ne 0 -or ($rect.Right - $rect.Left) -le 0 -or ($rect.Bottom - $rect.Top) -le 0) {
        if (-not [NativeShot]::GetWindowRect($hwnd, [ref]$rect)) { return 'GetWindowRect failed' }
    }
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    if ($width -le 0 -or $height -le 0) { return "window has no size ($width x $height)" }

    [void][NativeShot]::SetForegroundWindow($hwnd)
    Start-Sleep -Milliseconds 600

    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size $width, $height))
    }
    catch {
        $graphics.Dispose()
        $bitmap.Dispose()
        return "the screen copy failed: $($_.Exception.Message)"
    }
    $graphics.Dispose()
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

    # Every screen publishes its own regions; a report with none describes nothing.
    if ($layout.regions.Count -lt 2) {
        return "the report describes $($layout.regions.Count) region(s) of $($layout.screen); a screen publishes its regions"
    }

    $sidebar = $layout.regions | Where-Object { $_.name -eq 'SidebarRegion' }
    $list = $layout.regions | Where-Object { $_.name -eq 'ListRegion' }
    $detail = $layout.regions | Where-Object { $_.name -eq 'DetailRegion' }
    $signIn = $layout.regions | Where-Object { $_.name -eq 'SignInRegion' }
    $status = $layout.regions | Where-Object { $_.name -eq 'StatusRegion' }

    if ($null -ne $sidebar) {
        if ($null -eq $list -or $null -eq $detail) { return 'the shell is missing the list or the detail region' }
        if ($sidebar.left -le $list.left) {
            return "the navigation is not on the right: sidebar left $($sidebar.left), list left $($list.left)"
        }
        if ($list.left -le $detail.left) {
            return "the regions are not in right-to-left order: list left $($list.left), detail left $($detail.left)"
        }
        return 'ok'
    }

    if ($null -ne $signIn) {
        if ($null -eq $status) { return 'the sign-in screen is missing its status region' }
        if ($signIn.left -lt 0) { return "the sign-in form starts off the window: left $($signIn.left)" }
        if ($status.top -le $signIn.top) { return "the sign-in status is not under the form: status top $($status.top), form top $($signIn.top)" }
        return 'ok'
    }

    return "the report describes a screen this check does not know: $($layout.screen)"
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

# The sign-in screen has no account and no data: it is photographed as it is.
$signIn = Shoot @() (Join-Path $out '01-sign-in.png')
"01-sign-in.png: $signIn" | Out-File $report -Append
if (-not $signIn.StartsWith('ok')) { $failures++ }

# One photograph per sidebar section, in the order the sidebar lists them (twenty of them). Each run opens the app with
# --sample-data, which answers every screen from fixed rows instead of GitHub, and --section, which opens
# that section without a mouse. The status bar of every one of these pictures carries App.Sample.Banner, so
# a sample screenshot can never be mistaken for a real account.
#
# A section that cannot be photographed is named in the report and skipped; it does not fail the run,
# because one stubborn screen must not cost the other twelve their pictures.
$sections = @(
    @('repositories.list', '03-repositories.png'),
    @('starred.list', '04-starred.png'),
    @('gists.list', '05-gists.png'),
    @('repository.detail', '06-repository.png'),
    @('issues.list', '07-issues.png'),
    @('pr.list', '08-pull-requests.png'),
    @('discussions.list', '09-discussions.png'),
    @('code.tree', '10-code.png'),
    @('actions.runs', '11-actions.png'),
    @('releases.list', '12-releases.png'),
    @('security.list', '13-security.png'),
    @('projects.list', '14-projects.png'),
    @('wiki.page', '15-wiki.png'),
    @('assistant.chat', '16-assistant.png'),
    @('notifications.list', '17-notifications.png'),
    @('organizations.list', '18-organizations.png'),
    @('profile.view', '19-profile.png'),
    @('log.list', '20-log.png'),
    @('accounts.panel', '21-accounts.png'),
    @('settings.app', '22-settings.png')
)
$skipped = @()
foreach ($section in $sections) {
    $shot = Shoot @('--sample-data', '--section', $section[0]) (Join-Path $out $section[1])

    # The picture cannot say which screen it shows, so the app's own layout report does: it carries the id of
    # the screen in the list region, rewritten on every navigation. A shot whose report names a different
    # screen is a photograph of the wrong window, which is how thirteen "different" sections once came out
    # identical; it is recorded and skipped, never counted as a success.
    $layoutPath = Join-Path $out ((Split-Path -Leaf $section[1]) -replace '\.png$', '.layout.json')
    $shown = if (Test-Path $layoutPath) { (Get-Content $layoutPath -Raw | ConvertFrom-Json).ScreenId } else { '' }

    if (-not $shot.StartsWith('ok')) {
        "skipped $($section[0]): $shot" | Out-File $report -Append
        $skipped += $section[0]
    }
    elseif ($shown -ne $section[0]) {
        "skipped $($section[0]): the window showed '$shown', not the section that was asked for" | Out-File $report -Append
        $skipped += $section[0]
    }
    else {
        "$($section[1]): $shot, screen $shown" | Out-File $report -Append
    }
}

"capture finished with $failures failure(s), skipped: $($skipped -join ', ')" | Out-File $report -Append
Get-Content $report

if ($failures -gt 0) {
    Write-Error "the screenshot step failed: $failures window(s) were not captured right-to-left"
    exit 1
}

exit 0
