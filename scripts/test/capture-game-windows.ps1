<#
.SYNOPSIS
    Saves a PNG of every running Megabonk window (even unfocused or behind others), named by copy.

.DESCRIPTION
    For hands-off sessions (run-local-session.ps1): the logs say what code ran, a capture shows what
    the game is actually doing (which map, whether the host is walking into a wall, a stuck menu).
    Uses PrintWindow, so the windows do not need to be in front.

.EXAMPLE
    pwsh scripts/test/capture-game-windows.ps1 -OutDir artifacts\local-session\captures
#>
[CmdletBinding()]
param(
    [string] $OutDir = "",
    [string] $HostPath = ""
)

if (-not $OutDir) { $OutDir = Join-Path $PSScriptRoot "..\..\artifacts\captures" }
if (-not $HostPath) { $HostPath = (Resolve-Path (Join-Path $PSScriptRoot "..\..\..\dev\game")).Path + "\" }
Add-Type -AssemblyName System.Drawing
if (-not ([System.Management.Automation.PSTypeName]'TeamBonkCapture').Type) {
    Add-Type @"
using System; using System.Runtime.InteropServices;
public static class TeamBonkCapture {
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string type, string title);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint process);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    public struct RECT { public int L, T, R, B; }
}
"@
}

New-Item -ItemType Directory -Force $OutDir | Out-Null
$stamp = Get-Date -Format "HHmmss"
[TeamBonkCapture]::SetProcessDPIAware() | Out-Null
$window = [IntPtr]::Zero
# By the kind of window: the main window of a copy can also be its console.
while (($window = [TeamBonkCapture]::FindWindowEx([IntPtr]::Zero, $window, "UnityWndClass", "Megabonk")) -ne [IntPtr]::Zero) {
    $id = [uint32]0; [TeamBonkCapture]::GetWindowThreadProcessId($window, [ref]$id) | Out-Null
    $p = Get-Process -Id $id
    $r = New-Object TeamBonkCapture+RECT
    [TeamBonkCapture]::GetClientRect($window, [ref]$r) | Out-Null
    if ($r.R -lt 100) { continue }
    $bmp = New-Object System.Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $hdc = $g.GetHdc()
    # 1 = without the title bar, 2 = PW_RENDERFULLCONTENT, needed for a DirectX window.
    [TeamBonkCapture]::PrintWindow($window, $hdc, 3) | Out-Null
    $g.ReleaseHdc($hdc)
    $name = if ($p.Path -like "$HostPath*") { "host" } elseif ($p.Path -like "*3\Megabonk.exe") { "client2" } else { "client" }
    $file = Join-Path $OutDir "$name-$stamp.png"
    $bmp.Save($file)
    $g.Dispose(); $bmp.Dispose()
    $file
}
